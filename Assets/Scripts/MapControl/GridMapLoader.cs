// GridMapLoader.cs
// Letakkan di: Assets/Scripts/Map/GridMapLoader.cs (folder mana pun di luar "Editor")
//
// SETUP HIERARCHY YANG DISARANKAN DI SCENE:
//
// MapRoot (punya komponen Grid)
//  |- BaseTerrainTilemap   (punya Tilemap + TilemapRenderer)
//  |- TerrainObjectsTilemap (punya Tilemap + TilemapRenderer, Order in Layer > BaseTerrain)
//  |- Units    (Transform kosong, parent untuk instance unit)
//  |- Buildings (Transform kosong, parent untuk instance building)
//
// Field "grid" pada komponen ini WAJIB diisi dengan komponen Grid di MapRoot, supaya posisi
// tile dan posisi GameObject unit/building selalu selaras (satu sumber kebenaran untuk
// cell size & konversi grid<->world).
//
// KONVENSI KOORDINAT:
// Data JSON menyimpan baris index 0 sebagai baris PALING ATAS pada peta (mengikuti urutan
// data mentah Tiled, top-to-bottom). Sumbu Y Unity naik ke ATAS, jadi baris data ke-y perlu
// dipetakan ke cell Unity dengan Y = (mapHeight - 1 - y). Method DataToCell() di bawah
// melakukan ini secara konsisten untuk tile maupun unit/building.

using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Tilemaps;
using MapTools;

namespace Game.Map
{
    public class GridMapLoader : MonoBehaviour
    {
        [Header("Referensi Grid & Tilemap")]
        [Tooltip("Komponen Grid yang menaungi kedua Tilemap di bawah. Dipakai sebagai sumber kebenaran untuk cell size dan konversi grid<->world.")]
        public Grid grid;
        public Tilemap baseTerrainTilemap;
        public Tilemap terrainObjectsTilemap;

        [Header("Parent untuk Instance Unit/Building")]
        public Transform unitsParent;
        public Transform buildingsParent;

        [Header("Prefab")]
        [Tooltip("Prefab dengan komponen UnitView + SpriteRenderer.")]
        public GameObject unitPrefab;
        [Tooltip("Prefab dengan komponen BuildingView + SpriteRenderer.")]
        public GameObject buildingPrefab;

        [Header("Data")]
        public GameDatabase database;

        [Tooltip("Jika true, cellSize dari Grid akan disamakan dengan nilai \"cellSize\" pada file map JSON saat memuat.")]
        public bool syncGridCellSizeFromMapData = true;

        [Tooltip("Faktor skala tambahan untuk sprite unit, DI ATAS ukuran 1-sel dasar (mengikuti pola auto-scale tile terrain). 1 = pas 1 sel, 1.5 = 50% lebih besar dari 1 sel (unit sedikit \"meluber\" keluar sel-nya, gaya umum di game strategi supaya unit tidak tenggelam di terrain).")]
        public float unitVisualScale = 1.5f;
        [Tooltip("Kalau true, ukuran sprite unit dideteksi otomatis dari rect/PPU tiap sprite lalu di-fit ke 1 sel. MATIKAN (default false) kalau semua sprite unit kamu sudah didesain dengan canvas seragam (misal semua 64x64px) - deteksi otomatis bisa menghasilkan ukuran yang tidak konsisten kalau rect/PPU antar sprite kebetulan beda walau canvas aslinya sama.")]
        public bool autoFitUnitsToCell = false;
        [Tooltip("Sama seperti unitVisualScale tapi untuk building (default 1.5 = sama besar dengan unit). Field baru: nilai 1 lama di scene tidak ikut terbawa.")]
        public float buildingSpriteScale = 1.5f;
        [Tooltip("Sama seperti autoFitUnitsToCell tapi untuk building.")]
        public bool autoFitBuildingsToCell = false;

        [Tooltip("Opsional: assign file JSON hasil converter di sini untuk otomatis dimuat saat Start().")]
        public TextAsset mapJsonAsset;

        private readonly Dictionary<string, TileBase> _tileCache = new Dictionary<string, TileBase>();
        private readonly List<GameObject> _spawnedUnits = new List<GameObject>();
        private readonly List<GameObject> _spawnedBuildings = new List<GameObject>();

        // Registry posisi (key = koordinat data JSON, BUKAN cell Unity) supaya sistem lain
        // (klik-seleksi, kalkulasi combat) bisa cepat cari "siapa yang ada di sel ini" tanpa
        // harus loop semua unit tiap kali. Diupdate lewat SetUnitCell/RemoveUnit saat unit
        // bergerak/mati - lihat UnitInteractionController & CombatExecutor.
        private readonly Dictionary<Vector2Int, UnitView> _unitsByCell = new Dictionary<Vector2Int, UnitView>();
        private readonly Dictionary<Vector2Int, BuildingView> _buildingsByCell = new Dictionary<Vector2Int, BuildingView>();

        private GameMapData _currentMapData;
        public GameMapData CurrentMapData => _currentMapData;

        /// <summary>Dipanggil setiap kali map selesai dimuat sepenuhnya (tilemap + unit + building).</summary>
        public event System.Action<GameMapData> OnMapLoaded;

        /// <summary>Instance aktif (dipakai GarrisonContainer / ProductionQueue).</summary>
        public static GridMapLoader Current { get; private set; }
        private void Awake() { Current = this; }

        /// <summary>Daftarkan unit ke registry sel (mis. saat keluar dari garrison).</summary>
        public void RegisterUnit(UnitView view, Vector2Int cell) { _unitsByCell[cell] = view; }

        /// <summary>Spawn unit baru dalam keadaan tersembunyi & belum terdaftar di sel (untuk produksi / garrison). Tetap dihitung di GetAllUnits.</summary>
        public UnitView SpawnUnitHidden(UnitPlacement placement, UnitDefinition def)
        {
            if (unitPrefab == null || def == null || _currentMapData == null) return null;
            Vector3 worldPos = GetWorldPosition(placement.x, placement.y, _currentMapData.mapHeight);
            GameObject instance = Instantiate(unitPrefab, worldPos, Quaternion.identity, unitsParent);
            instance.name = $"Unit_{placement.id}_{placement.type}";
            UnitView view = instance.GetComponent<UnitView>();
            if (view == null) { Destroy(instance); return null; }
            view.Initialize(placement, def);
            view.cellWorldSize = grid != null ? grid.cellSize.x : _currentMapData.cellSize;
            ApplyVisualScale(instance, unitVisualScale, autoFitUnitsToCell);
            _spawnedUnits.Add(instance);
            return view;
        }

        /// <summary>Efek terrain (armor/vision/speed) di sebuah sel untuk kategori unit tertentu (base terrain + terrain object).</summary>
        public TerrainMovementResult GetTerrainEffectAt(Vector2Int cell, UnitCategory category)
        {
            var data = _currentMapData;
            if (data == null || database == null || cell.x < 0 || cell.y < 0 || cell.x >= data.mapWidth || cell.y >= data.mapHeight)
                return new TerrainMovementResult { canEnter = true, moveCost = 1f };
            BuildingView bridge = GetBuildingAt(cell);
            if (bridge != null && bridge.IsBridge && bridge.currentHp > 0 && !bridge.IsUnderConstruction) return new TerrainMovementResult { canEnter = true, moveCost = 1f };
            string baseId = data.baseTerrain[cell.y][cell.x];
            string objId = data.terrainObjects != null && cell.y < data.terrainObjects.Count ? data.terrainObjects[cell.y][cell.x] : "";
            return database.ResolveMovement(baseId, objId, category);
        }

        private static int s_builtCounter;

        /// <summary>Bangun building baru saat game berjalan (hasil builder). Cell = koordinat data. Null kalau gagal.</summary>
        public BuildingView SpawnBuildingRuntime(BuildingDefinition def, int owner, Vector2Int cell)
        {
            if (buildingPrefab == null || def == null || _currentMapData == null) return null;
            s_builtCounter++;
            var placement = new BuildingPlacement { id = $"built_{System.Guid.NewGuid().ToString("N").Substring(0, 8)}", type = def.id, owner = owner, x = cell.x, y = cell.y, garrison = new List<string>() };
            Vector3 worldPos = GetWorldPosition(cell.x, cell.y, _currentMapData.mapHeight);
            GameObject instance = Instantiate(buildingPrefab, worldPos, Quaternion.identity, buildingsParent);
            instance.name = $"Building_{placement.id}_{placement.type}";
            BuildingView view = instance.GetComponent<BuildingView>();
            if (view == null) { Destroy(instance); return null; }
            view.Initialize(placement, def);
            ApplyBuildingVisual(instance, view, def);
            _spawnedBuildings.Add(instance);
            _buildingsByCell[cell] = view;
            return view;
        }

        private void Start()
        {
            if (database != null) AudioManager.PreloadDatabase(database); // muat semua klip suara di awal: tidak ada jeda saat pertama dimainkan
            if (GameSaveSystem.PendingLoad != null)
            {
                GameSave save = GameSaveSystem.PendingLoad;
                GameSaveSystem.PendingLoad = null;
                LoadFromJsonText(GameSaveSystem.BuildMapJson(this, save));
                GameSaveSystem.ApplyState(this, save);
                return;
            }
            if (GameSession.HasPending)
            {
                string json = GameSession.PendingMapJson;
                GameSession.PendingMapJson = null; // dipakai sekali (GameSession.Current tetap untuk pengaturan permainan)
                GameSession.LastMapJson = json;
                LoadFromJsonText(json);
                return;
            }
            if (mapJsonAsset != null)
            {
                LoadFromJsonText(mapJsonAsset.text);
            }
        }

        /// <summary>Muat map dari path absolut/relatif di disk (misal file di StreamingAssets pada PC/Mac/Linux).</summary>
        public void LoadFromFile(string filePath)
        {
            if (!File.Exists(filePath))
            {
                Debug.LogError($"[GridMapLoader] File map tidak ditemukan: {filePath}");
                return;
            }
            LoadFromJsonText(File.ReadAllText(filePath));
        }

        /// <summary>Muat map langsung dari string JSON.</summary>
        public void LoadFromJsonText(string json)
        {
            GameMapData data;
            try
            {
                data = JsonConvert.DeserializeObject<GameMapData>(json);
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[GridMapLoader] Gagal parse JSON map: {ex.Message}");
                return;
            }

            if (data == null)
            {
                Debug.LogError("[GridMapLoader] JSON map kosong/tidak valid.");
                return;
            }
            if (!ValidateMapData(data))
            {
                return;
            }
            if (database == null)
            {
                Debug.LogError("[GridMapLoader] Field \"database\" belum di-assign di komponen GridMapLoader (bukan di asset GameDatabase-nya). Drag asset GameDatabase ke field ini di Inspector.");
                return;
            }

            EnsureUniqueIds(data);
            _currentMapData = data;
            ClearMap();

            if (syncGridCellSizeFromMapData && grid != null)
            {
                Vector3 size = grid.cellSize;
                grid.cellSize = new Vector3(data.cellSize, data.cellSize, size.z);
            }

            BuildTerrainTilemaps(data);
            Dictionary<string, UnitView> spawnedUnitsById = SpawnUnits(data);
            SpawnBuildings(data, spawnedUnitsById);

            OnMapLoaded?.Invoke(data);
        }

        // Save/load mencocokkan unit & bangunan lewat id. Peta (mis. dari Tiled) sering tidak memberi id atau memberi id kembar -> semua state
        // (aksi, HP, produksi, isi garnisun) gagal dipulihkan. Beri id unik pada yang kosong / kembar.
        private static void EnsureUniqueIds(GameMapData data)
        {
            var seen = new HashSet<string>();
            if (data.units != null)
            {
                foreach (UnitPlacement u in data.units) if (u != null && !string.IsNullOrEmpty(u.id)) seen.Add(u.id);
                var used = new HashSet<string>();
                int n = 0;
                foreach (UnitPlacement u in data.units)
                {
                    if (u == null) continue;
                    if (string.IsNullOrEmpty(u.id) || !used.Add(u.id))
                    {
                        string id;
                        do { id = "unit_" + (n++); } while (seen.Contains(id));
                        seen.Add(id); used.Add(id); u.id = id;
                    }
                }
            }
            var seenB = new HashSet<string>();
            if (data.buildings != null)
            {
                foreach (BuildingPlacement b in data.buildings) if (b != null && !string.IsNullOrEmpty(b.id)) seenB.Add(b.id);
                var used = new HashSet<string>();
                int n = 0;
                foreach (BuildingPlacement b in data.buildings)
                {
                    if (b == null) continue;
                    if (string.IsNullOrEmpty(b.id) || !used.Add(b.id))
                    {
                        string id;
                        do { id = "building_" + (n++); } while (seenB.Contains(id));
                        seenB.Add(id); used.Add(id); b.id = id;
                    }
                }
            }
        }

        private bool ValidateMapData(GameMapData data)
        {
            if (data.baseTerrain == null || data.baseTerrain.Count != data.mapHeight)
            {
                Debug.LogError("[GridMapLoader] \"baseTerrain\" kosong atau jumlah barisnya tidak sama dengan mapHeight.");
                return false;
            }
            for (int y = 0; y < data.baseTerrain.Count; y++)
            {
                if (data.baseTerrain[y] == null || data.baseTerrain[y].Count != data.mapWidth)
                {
                    Debug.LogError($"[GridMapLoader] Baris {y} pada \"baseTerrain\" jumlah kolomnya tidak sama dengan mapWidth.");
                    return false;
                }
            }
            if (data.terrainObjects != null)
            {
                for (int y = 0; y < data.terrainObjects.Count; y++)
                {
                    if (data.terrainObjects[y] == null || data.terrainObjects[y].Count != data.mapWidth)
                    {
                        Debug.LogError($"[GridMapLoader] Baris {y} pada \"terrainObjects\" jumlah kolomnya tidak sama dengan mapWidth.");
                        return false;
                    }
                }
            }
            return true;
        }

        /// <summary>Hapus semua tile & instance unit/building yang sebelumnya dimuat, supaya bisa memuat map baru dengan bersih.</summary>
        public void ClearMap()
        {
            if (baseTerrainTilemap != null) baseTerrainTilemap.ClearAllTiles();
            if (terrainObjectsTilemap != null) terrainObjectsTilemap.ClearAllTiles();

            foreach (GameObject go in _spawnedUnits) if (go != null) Destroy(go);
            foreach (GameObject go in _spawnedBuildings) if (go != null) Destroy(go);
            _spawnedUnits.Clear();
            _spawnedBuildings.Clear();
            _tileCache.Clear();
            _unitsByCell.Clear();
            _buildingsByCell.Clear();
        }

        // --------------------------------------------------------------
        // Terrain (Tilemap)
        // --------------------------------------------------------------

        private void BuildTerrainTilemaps(GameMapData data)
        {
            for (int y = 0; y < data.mapHeight; y++)
            {
                for (int x = 0; x < data.mapWidth; x++)
                {
                    Vector3Int cell = DataToCell(x, y, data.mapHeight);

                    string baseId = data.baseTerrain[y][x];
                    PaintBaseTerrainCell(cell, baseId, x, y);

                    string objId = data.terrainObjects != null ? data.terrainObjects[y][x] : "";
                    if (!string.IsNullOrEmpty(objId))
                    {
                        PaintTerrainObjectCell(cell, objId, x, y);
                    }
                }
            }
        }

        private void PaintBaseTerrainCell(Vector3Int cell, string id, int x, int y)
        {
            if (baseTerrainTilemap == null) return;

            TerrainTypeDefinition def = database != null ? database.GetTerrainType(id) : null;
            if (def == null)
            {
                Debug.LogWarning($"[GridMapLoader] TerrainTypeDefinition dengan id \"{id}\" tidak ditemukan di database (sel {x},{y}).");
                return;
            }
            TileBase tile = GetOrCreateTile("base_" + id, def.sprite);
            baseTerrainTilemap.SetTile(cell, tile);
        }

        private void PaintTerrainObjectCell(Vector3Int cell, string id, int x, int y)
        {
            if (terrainObjectsTilemap == null) return;

            TerrainObjectDefinition def = database != null ? database.GetTerrainObject(id) : null;
            if (def == null)
            {
                Debug.LogWarning($"[GridMapLoader] TerrainObjectDefinition dengan id \"{id}\" tidak ditemukan di database (sel {x},{y}).");
                return;
            }
            if (def.connectToNeighbors && _currentMapData != null)
            {
                PaintConnectedObject(cell, def, x, y);
                return;
            }
            TileBase tile = GetOrCreateTile("object_" + id, def.sprite);
            terrainObjectsTilemap.SetTile(cell, tile);
        }

        [Header("Debug")]
        [Tooltip("Catat ke Console tetangga & bentuk yang dipilih tiap sel objek tersambung: (x,y) n e s w -> kind rot. Nyalakan hanya untuk mencari kesalahan sambungan.")]
        public bool debugConnections = false;

        // Sejenis = definisi yang SAMA (bukan sekadar string id yang persis sama), jadi alias/huruf besar-kecil tidak membuat perbandingan tidak simetris.
        private bool SameObjectAt(TerrainObjectDefinition def, int x, int y)
        {
            var d = _currentMapData;
            if (d == null || def == null || d.terrainObjects == null || x < 0 || y < 0 || x >= d.mapWidth || y >= d.mapHeight) return false;
            string other = d.terrainObjects[y][x];
            if (string.IsNullOrEmpty(other)) return false;
            if (other == def.id) return true;
            return database != null && database.GetTerrainObject(other) == def;
        }

        // ---------------- Objek tersambung (road, trench, ...) ----------------
        // Konvensi gambar (semua dipangkas dari kanvas persegi yang sama, jalur selalu di tengah dengan tepi kosong di sisi yang TIDAK tersambung):
        //   lurus (field "sprite") = ATAS-BAWAH   | ujung = ATAS | belokan = ATAS+KANAN | pertigaan = ATAS+KANAN+KIRI (bawah tertutup) | perempatan = semua sisi
        // Ukuran kanvas & lebar tepi kosong dihitung dari sprite lurus (sisi panjang = kanvas). Tiap sprite diskalakan SERAGAM (tidak diregangkan per sprite)
        // dan digeser sesuai posisinya di kanvas, jadi sambungan antar sel tepat bertemu.
        private const int CN = 1, CE = 2, CS = 4, CW = 8;

        private void ConnectMetrics(TerrainObjectDefinition def, Sprite sp, int native, out Vector3 scale, out Vector3 offset)
        {
            Vector3 cs = grid != null ? grid.cellSize : Vector3.one * (_currentMapData != null ? _currentMapData.cellSize : 1f);
            Sprite basis = def.sprite != null ? def.sprite : sp;
            float bw = basis.rect.width, bh = basis.rect.height;
            float canvas = Mathf.Max(bw, bh);
            float inset = (canvas - Mathf.Min(bw, bh)) * 0.5f;
            scale = new Vector3(cs.x * sp.pixelsPerUnit / canvas, cs.y * sp.pixelsPerUnit / canvas, 1f);
            bool full = sp.rect.width >= canvas - 0.5f && sp.rect.height >= canvas - 0.5f; // gambar sudah berkanvas penuh (tidak dipangkas)
            Vector2 pivot = sp.pivot;                                                       // piksel dari kiri-bawah rect sprite
            float px, py;
            if (full) { px = pivot.x; py = pivot.y; offset = new Vector3((px - sp.rect.width * 0.5f) / canvas * cs.x, (py - sp.rect.height * 0.5f) / canvas * cs.y, 0f); return; }
            float xmin = (native & CW) != 0 ? 0f : inset, xmax = (native & CE) != 0 ? canvas : canvas - inset;
            float ymin = (native & CS) != 0 ? 0f : inset, ymax = (native & CN) != 0 ? canvas : canvas - inset;
            px = xmin + pivot.x; py = ymin + pivot.y;                                        // posisi pivot sprite di dalam kanvas
            offset = new Vector3((px - canvas * 0.5f) / canvas * cs.x, (py - canvas * 0.5f) / canvas * cs.y, 0f);
        }

        // Tile membawa transform-nya SENDIRI (skala + geser + putar), jadi tidak tereset saat tile tetangga di-refresh.
        private TileBase GetOrCreateConnectTile(TerrainObjectDefinition def, Sprite sp, int native, string kind, int rot)
        {
            string key = "object_" + def.id + "_" + kind + "_" + rot;
            if (_tileCache.TryGetValue(key, out TileBase cached) && cached != null) return cached;
            ConnectMetrics(def, sp, native, out Vector3 scale, out Vector3 offset);
            var tile = ScriptableObject.CreateInstance<Tile>();
            tile.sprite = sp;
            tile.transform = Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, rot)) * Matrix4x4.TRS(offset, Quaternion.identity, scale);
            _tileCache[key] = tile;
            return tile;
        }

        private void PaintConnectedObject(Vector3Int cell, TerrainObjectDefinition def, int x, int y)
        {
            bool n = SameObjectAt(def, x, y - 1), e = SameObjectAt(def, x + 1, y), s = SameObjectAt(def, x, y + 1), w = SameObjectAt(def, x - 1, y);
            int count = (n ? 1 : 0) + (e ? 1 : 0) + (s ? 1 : 0) + (w ? 1 : 0);
            Sprite sp = def.sprite;
            string kind = "straight";
            int native = CN | CS;
            int rot = 0; // putaran berlawanan arah jarum jam (derajat)
            switch (count)
            {
                case 0: break;
                case 1: // ujung buntu: memakai sprite lurus yang sama (endSprite tidak dipakai), searah tetangganya
                    rot = (n || s) ? 0 : 90;
                    break;
                case 2:
                    if (n && s) rot = 0;
                    else if (e && w) rot = 90;
                    else if (def.cornerSprite != null)
                    {
                        sp = def.cornerSprite; kind = "corner"; native = CN | CE;
                        rot = (n && e) ? 0 : (n && w) ? 90 : (s && w) ? 180 : 270;
                    }
                    else rot = (n || s) ? 0 : 90;
                    break;
                case 3:
                    if (def.teeSprite != null)
                    {
                        sp = def.teeSprite; kind = "tee"; native = CE | CW | CS; // bentuk "T": batang kiri-kanan di atas, kaki ke bawah (sisi ATAS tertutup)
                        rot = !n ? 0 : !w ? 90 : !s ? 180 : 270;
                    }
                    else rot = (n && s) ? 0 : 90;
                    break;
                default:
                    if (def.crossSprite != null) { sp = def.crossSprite; kind = "cross"; native = CN | CE | CS | CW; }
                    break;
            }
            if (sp == null)
            {
                // Sprite lurus kosong: pakai sprite lain yang diisi supaya objek tetap terlihat (dan beri peringatan, bukan diam-diam tidak tampil).
                sp = def.endSprite != null ? def.endSprite : def.cornerSprite != null ? def.cornerSprite : def.teeSprite != null ? def.teeSprite : def.crossSprite;
                kind = "fallback"; native = CN | CS;
                Debug.LogWarning($"[GridMapLoader] Terrain object \"{def.id}\": field Sprite (lurus ATAS-BAWAH) kosong - isi dengan sprite base-nya, kalau tidak sel ini tidak tampil benar.");
                if (sp == null) return;
            }
            TileBase tile = GetOrCreateConnectTile(def, sp, native, kind, rot);
            terrainObjectsTilemap.SetTile(cell, tile);
            terrainObjectsTilemap.SetTransformMatrix(cell, ((Tile)tile).transform); // paksa matriks sel = transform tile (tidak ada sisa matriks lama)
            terrainObjectsTilemap.RefreshTile(cell);
            if (debugConnections) Debug.Log($"[Connect] {def.id} ({x},{y}) n={n} e={e} s={s} w={w} -> {kind} rot={rot}");
        }

        private void RepaintAround(int x, int y)
        {
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    if (dx != 0 || dy != 0) RepaintObjectAt(x + dx, y + dy);
        }

        private void RepaintObjectAt(int x, int y)
        {
            var d = _currentMapData;
            if (d == null || d.terrainObjects == null || x < 0 || y < 0 || x >= d.mapWidth || y >= d.mapHeight) return;
            string id = d.terrainObjects[y][x];
            if (string.IsNullOrEmpty(id)) return;
            TerrainObjectDefinition def = database != null ? database.GetTerrainObject(id) : null;
            if (def != null && def.connectToNeighbors) PaintConnectedObject(DataToCell(x, y, d.mapHeight), def, x, y);
        }

        /// <summary>
        /// Auto-scale sprite unit/building supaya pas mengisi 1 sel Grid dulu (logika sama
        /// seperti GetOrCreateTile untuk tile terrain), lalu dikalikan extraMultiplier supaya
        /// unit/building bisa dibuat sengaja lebih besar dari 1 sel (umum di game strategi
        /// supaya unit tidak "tenggelam" di antara terrain).
        /// </summary>
        /// <summary>
        /// Terapkan skala visual ke instance unit/building.
        /// autoFitToCell=false (default untuk unit): skala = extraMultiplier langsung, TANPA
        /// deteksi ukuran sprite. Cocok kalau semua sprite unit sudah didesain dengan canvas
        /// yang sama persis dengan ukuran tile (misal semua 64x64px), walau area yang benar-benar
        /// dipakai gambar tank di dalam canvas itu tidak sama besar antar sprite - TIDAK perlu
        /// dan TIDAK boleh di-auto-fit lagi, karena sprite.rect/PPU bisa beda-beda antar sprite
        /// (misalnya karena software combine/trim otomatis) dan itu justru bikin ukuran akhirnya
        /// jadi tidak konsisten walau canvas aslinya sama.
        /// autoFitToCell=true (opsional, bisa dipakai untuk building kalau perlu): sprite
        /// diskalakan dulu supaya PAS mengisi 1 sel penuh (fit-to-cell, logika sama seperti
        /// GetOrCreateTile untuk tile terrain), baru dikalikan extraMultiplier.
        /// </summary>
        /// <summary>Skala visual yang sama dengan building asli (dipakai ghost penempatan).</summary>
        public void ApplyBuildingScaleTo(GameObject instance) { if (instance != null) ApplyVisualScale(instance, buildingSpriteScale, autoFitBuildingsToCell); }

        /// <summary>
        /// Skala & urutan gambar bangunan. Jembatan: pas menutup sel (sedikit melebihi supaya tidak ada celah antar jembatan, lihat BuildingDefinition.bridgeOverscan)
        /// dan digambar DI BAWAH unit (tepat di atas tilemap terrain object), jadi unit di jembatan tidak tertutup & ring pilihnya terlihat.
        /// </summary>
        private void ApplyBuildingVisual(GameObject instance, BuildingView view, BuildingDefinition def)
        {
            if (def != null && def.isBridge)
            {
                ApplyVisualScale(instance, Mathf.Max(0.1f, def.bridgeOverscan), true);
                var sr = view.SpriteRenderer;
                var tr = terrainObjectsTilemap != null ? terrainObjectsTilemap.GetComponent<UnityEngine.Tilemaps.TilemapRenderer>() : null;
                if (sr != null && tr != null)
                {
                    sr.sortingLayerID = tr.sortingLayerID;
                    sr.sortingOrder = tr.sortingOrder + 1;
                }
                return;
            }
            ApplyVisualScale(instance, buildingSpriteScale, autoFitBuildingsToCell);
        }

        private void ApplyVisualScale(GameObject instance, float extraMultiplier, bool autoFitToCell)
        {
            if (!autoFitToCell)
            {
                instance.transform.localScale = new Vector3(extraMultiplier, extraMultiplier, 1f);
                return;
            }

            SpriteRenderer spriteRenderer = instance.GetComponentInChildren<SpriteRenderer>();
            if (spriteRenderer == null || spriteRenderer.sprite == null) return;

            Sprite sprite = spriteRenderer.sprite;
            Vector3 cellSize = grid != null ? grid.cellSize : Vector3.one * (_currentMapData != null ? _currentMapData.cellSize : 1f);
            float spriteWidthUnits = sprite.rect.width / sprite.pixelsPerUnit;
            float spriteHeightUnits = sprite.rect.height / sprite.pixelsPerUnit;
            float scaleX = spriteWidthUnits > 0f ? cellSize.x / spriteWidthUnits : 1f;
            float scaleY = spriteHeightUnits > 0f ? cellSize.y / spriteHeightUnits : 1f;

            instance.transform.localScale = new Vector3(scaleX * extraMultiplier, scaleY * extraMultiplier, 1f);
        }

        private TileBase GetOrCreateTile(string cacheKey, Sprite sprite)
        {
            if (_tileCache.TryGetValue(cacheKey, out TileBase cached)) return cached;
            if (sprite == null) return null;

            var tile = ScriptableObject.CreateInstance<Tile>();
            tile.sprite = sprite;

            // Paksa sprite selalu pas mengisi 1 sel Grid, berapa pun nilai Pixels Per Unit
            // pada Import Settings sprite tersebut. Tanpa ini, sprite yang PPU-nya tidak
            // konsisten dengan ukuran cellSize Grid akan tampak lebih kecil/besar dari sel,
            // sehingga terlihat ada jarak (gap) di antar tile.
            Vector3 cellSize = grid != null ? grid.cellSize : Vector3.one * (_currentMapData != null ? _currentMapData.cellSize : 1f);
            float spriteWidthUnits = sprite.rect.width / sprite.pixelsPerUnit;
            float spriteHeightUnits = sprite.rect.height / sprite.pixelsPerUnit;
            float scaleX = spriteWidthUnits > 0f ? cellSize.x / spriteWidthUnits : 1f;
            float scaleY = spriteHeightUnits > 0f ? cellSize.y / spriteHeightUnits : 1f;
            tile.transform = Matrix4x4.Scale(new Vector3(scaleX, scaleY, 1f));

            _tileCache[cacheKey] = tile;
            return tile;
        }

        /// <summary>
        /// Menghapus terrain object pada satu sel (terrain clearing), menyisakan base terrain saja.
        /// Dipanggil oleh sistem gameplay lain saat aksi "clear terrain" dilakukan pemain.
        /// </summary>
        public void ClearTerrainObjectAt(int x, int y)
        {
            if (_currentMapData == null || terrainObjectsTilemap == null) return;
            if (_currentMapData.terrainObjects == null) return;
            if (y < 0 || y >= _currentMapData.mapHeight || x < 0 || x >= _currentMapData.mapWidth) return;

            string objId = _currentMapData.terrainObjects[y][x];
            if (string.IsNullOrEmpty(objId)) return;

            TerrainObjectDefinition def = database.GetTerrainObject(objId);
            Vector3Int cell = DataToCell(x, y, _currentMapData.mapHeight);
            terrainObjectsTilemap.SetTile(cell, null);
            _currentMapData.terrainObjects[y][x] = "";
            terrainObjectsTilemap.SetTransformMatrix(cell, Matrix4x4.identity);
            RepaintAround(x, y); // tetangga menyesuaikan

            // Base terrain di bawahnya dibiarkan apa adanya (satu terrain object bisa berdiri di atas beragam base terrain).
        }

        /// <summary>Pasang terrain object baru pada sel kosong (dibangun pemain): data peta + tile diperbarui, tetangga sejenis menyesuaikan sambungan.</summary>
        public bool PlaceTerrainObjectAt(int x, int y, string id)
        {
            if (_currentMapData == null || terrainObjectsTilemap == null || database == null || string.IsNullOrEmpty(id)) return false;
            if (y < 0 || y >= _currentMapData.mapHeight || x < 0 || x >= _currentMapData.mapWidth) return false;
            if (_currentMapData.terrainObjects == null) return false;
            if (database.GetTerrainObject(id) == null) return false;
            _currentMapData.terrainObjects[y][x] = id;
            Vector3Int placedCell = DataToCell(x, y, _currentMapData.mapHeight);
            PaintTerrainObjectCell(placedCell, id, x, y);
            RepaintAround(x, y);
            if (terrainObjectsTilemap.GetTile(placedCell) == null)
                Debug.LogWarning($"[GridMapLoader] Terrain object \"{id}\" dipasang di ({x},{y}) tapi tidak ada tile yang tergambar - periksa field Sprite / sprite sambungan di TerrainObjectDefinition-nya.");
            return true;
        }

        // --------------------------------------------------------------
        // Unit & Building (GameObject)
        // --------------------------------------------------------------

        private Dictionary<string, UnitView> SpawnUnits(GameMapData data)
        {
            var spawned = new Dictionary<string, UnitView>();
            if (data.units == null || unitPrefab == null) return spawned;

            foreach (UnitPlacement placement in data.units)
            {
                UnitDefinition def = database != null ? database.GetUnit(placement.type) : null;
                if (def == null)
                {
                    string knownIds = database != null ? database.DescribeKnownUnitIds() : "(database kosong)";
                    Debug.LogWarning($"[GridMapLoader] UnitDefinition dengan id \"{placement.type}\" tidak ditemukan (unit \"{placement.id}\"). Id yang terdaftar di database: {knownIds}");
                    continue;
                }

                Vector3 worldPos = GetWorldPosition(placement.x, placement.y, data.mapHeight);
                GameObject instance = Instantiate(unitPrefab, worldPos, Quaternion.identity, unitsParent);
                instance.name = $"Unit_{placement.id}_{placement.type}";

                UnitView view = instance.GetComponent<UnitView>();
                if (view == null)
                {
                    Debug.LogError("[GridMapLoader] unitPrefab tidak punya komponen UnitView.");
                    Destroy(instance);
                    continue;
                }
                if (string.IsNullOrEmpty(placement.id) || spawned.ContainsKey(placement.id)) // id ganda (mis. banyak bangkai "tw") dibuat unik supaya save/garnisun tidak bentrok
                {
                    string baseId = string.IsNullOrEmpty(placement.id) ? "unit" : placement.id; int n = 2;
                    while (spawned.ContainsKey(baseId + "_" + n)) n++;
                    placement.id = baseId + "_" + n;
                }
                def = StartingTechPlan.Upgrade(placement.owner, def); // upgrade teknologi awal skirmish diterapkan langsung saat lahir
                view.Initialize(placement, def);
                view.cellWorldSize = grid != null ? grid.cellSize.x : data.cellSize;
                ApplyVisualScale(instance, unitVisualScale, autoFitUnitsToCell);

                _spawnedUnits.Add(instance);
                spawned[placement.id] = view;
                _unitsByCell[new Vector2Int(placement.x, placement.y)] = view;
            }
            {
                int neutral = 0, neutralSpawned = 0;
                foreach (UnitPlacement up in data.units) if (up != null && up.owner < 0) { neutral++; if (spawned.ContainsKey(up.id ?? "")) neutralSpawned++; }
                Debug.Log($"[GridMapLoader] Unit dimuat: {spawned.Count}/{data.units.Count} (netral: {neutralSpawned}/{neutral}), sumber peta: {(GameSession.LastMapJson != null ? "dari menu/session" : "langsung")}.");
            }
            return spawned;
        }

        private void SpawnBuildings(GameMapData data, Dictionary<string, UnitView> spawnedUnitsById)
        {
            if (data.buildings == null || buildingPrefab == null) return;

            foreach (BuildingPlacement placement in data.buildings)
            {
                BuildingDefinition def = database != null ? database.GetBuilding(placement.type) : null;
                if (def == null)
                {
                    Debug.LogWarning($"[GridMapLoader] BuildingDefinition dengan id \"{placement.type}\" tidak ditemukan (building \"{placement.id}\").");
                    continue;
                }

                Vector3 worldPos = GetWorldPosition(placement.x, placement.y, data.mapHeight);
                GameObject instance = Instantiate(buildingPrefab, worldPos, Quaternion.identity, buildingsParent);
                instance.name = $"Building_{placement.id}_{placement.type}";

                BuildingView view = instance.GetComponent<BuildingView>();
                if (view == null)
                {
                    Debug.LogError("[GridMapLoader] buildingPrefab tidak punya komponen BuildingView.");
                    Destroy(instance);
                    continue;
                }
                view.Initialize(placement, def);
                ApplyBuildingVisual(instance, view, def);
                _spawnedBuildings.Add(instance);
                _buildingsByCell[new Vector2Int(placement.x, placement.y)] = view;

                // Unit yang tercatat sebagai garnisun disembunyikan dari layer utama; nantinya
                // ditampilkan lewat layer ke-4 (unit di dalam building saat dipilih) - menyusul.
                if (view.garrisonedUnitIds != null)
                {
                    foreach (string garrisonedId in view.garrisonedUnitIds)
                    {
                        if (spawnedUnitsById != null && spawnedUnitsById.TryGetValue(garrisonedId, out UnitView unitView))
                        {
                            // Pindahkan dari registry sel ke isi building (urutan = urutan di JSON).
                            RemoveUnit(unitView, new Vector2Int(unitView.gridX, unitView.gridY));
                            GarrisonContainer.GetOrCreate(instance).AddInitial(unitView);
                        }
                    }
                }
            }
        }

        // --------------------------------------------------------------
        // Registry posisi & konversi klik (dipakai UnitInteractionController, CombatExecutor)
        // --------------------------------------------------------------

        public UnitView GetUnitAt(Vector2Int dataCell)
        {
            _unitsByCell.TryGetValue(dataCell, out UnitView view);
            return view != null && view.gameObject.activeSelf ? view : null;
        }

        public BuildingView GetBuildingAt(Vector2Int dataCell)
        {
            _buildingsByCell.TryGetValue(dataCell, out BuildingView view);
            return view;
        }

        /// <summary>Semua unit yang pernah displawn (termasuk yang sedang tersembunyi karena di dalam building), tidak bergantung posisi. Dipakai TurnManager untuk reset state per giliran.</summary>
        public IEnumerable<UnitView> GetAllUnits()
        {
            foreach (GameObject go in _spawnedUnits)
            {
                if (go == null) continue;
                UnitView view = go.GetComponent<UnitView>();
                if (view != null) yield return view;
            }
        }

        /// <summary>Semua building yang pernah displawn (dipakai penghitung batas building/TC).</summary>
        public IEnumerable<BuildingView> GetAllBuildings()
        {
            foreach (GameObject go in _spawnedBuildings)
            {
                if (go == null) continue;
                BuildingView view = go.GetComponent<BuildingView>();
                if (view != null) yield return view;
            }
        }

        /// <summary>Panggil setelah unit selesai berpindah sel, supaya registry tetap akurat.</summary>
        public void SetUnitCell(UnitView view, Vector2Int oldCell, Vector2Int newCell)
        {
            if (_unitsByCell.TryGetValue(oldCell, out UnitView occupant) && occupant == view)
            {
                _unitsByCell.Remove(oldCell);
            }
            _unitsByCell[newCell] = view;
        }

        /// <summary>Panggil saat unit mati/dihapus dari map, supaya tidak jadi hantu di registry.</summary>
        public void RemoveUnit(UnitView view, Vector2Int cell)
        {
            if (_unitsByCell.TryGetValue(cell, out UnitView occupant) && occupant == view)
            {
                _unitsByCell.Remove(cell);
            }
        }

        /// <summary>Panggil saat building hancur, supaya tidak jadi hantu di registry.</summary>
        public void RemoveBuilding(BuildingView view, Vector2Int cell)
        {
            if (_buildingsByCell.TryGetValue(cell, out BuildingView occupant) && occupant == view)
            {
                _buildingsByCell.Remove(cell);
            }
        }

        /// <summary>Konversi posisi world (misal dari klik mouse) ke koordinat data (x,y sesuai JSON). Null kalau di luar area map.</summary>
        public Vector2Int? WorldToDataCell(Vector3 worldPosition)
        {
            if (_currentMapData == null || grid == null) return null;

            Vector3Int cell = grid.WorldToCell(worldPosition);
            int dataX = cell.x;
            int dataY = _currentMapData.mapHeight - 1 - cell.y;
            if (dataX < 0 || dataX >= _currentMapData.mapWidth || dataY < 0 || dataY >= _currentMapData.mapHeight) return null;

            return new Vector2Int(dataX, dataY);
        }

        // --------------------------------------------------------------
        // Konversi koordinat
        // --------------------------------------------------------------

        /// <summary>Konversi koordinat data (x, y dari JSON, y=0 di baris teratas) ke cell Tilemap Unity (Y naik ke atas).</summary>
        public static Vector3Int DataToCell(int x, int y, int mapHeight)
        {
            return new Vector3Int(x, mapHeight - 1 - y, 0);
        }

        /// <summary>Posisi world di titik tengah sel, dipakai untuk menempatkan GameObject unit/building.</summary>
        public Vector3 GetWorldPosition(int x, int y, int mapHeight)
        {
            Vector3Int cell = DataToCell(x, y, mapHeight);
            if (grid != null)
            {
                return grid.GetCellCenterWorld(cell);
            }

            // Fallback jika Grid belum di-assign: asumsikan cellSize seragam dan tidak ada offset.
            float cellSize = _currentMapData != null ? _currentMapData.cellSize : 1f;
            return new Vector3((cell.x + 0.5f) * cellSize, (cell.y + 0.5f) * cellSize, 0f);
        }
    }
}