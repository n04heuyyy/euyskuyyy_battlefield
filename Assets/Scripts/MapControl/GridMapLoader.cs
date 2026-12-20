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
    public partial class GridMapLoader : MonoBehaviour
    {
        [Header("Referensi Grid & Tilemap")]
        [Tooltip("Komponen Grid yang menaungi kedua Tilemap di bawah. Dipakai sebagai sumber kebenaran untuk cell size dan konversi grid<->world.")]
        public Grid grid;
        [SerializeField] private Tilemap baseTerrainTilemap;
        [SerializeField] private Tilemap terrainObjectsTilemap;

        [Header("Parent untuk Instance Unit/Building")]
        public Transform unitsParent;
        [SerializeField] private Transform buildingsParent;

        [Header("Prefab")]
        [Tooltip("Prefab dengan komponen UnitView + SpriteRenderer.")]
        public GameObject unitPrefab;
        [Tooltip("Prefab dengan komponen BuildingView + SpriteRenderer.")]
        [SerializeField] private GameObject buildingPrefab;

        [Header("Data")]
        public GameDatabase database;

        [Tooltip("Jika true, cellSize dari Grid akan disamakan dengan nilai \"cellSize\" pada file map JSON saat memuat.")]
        public bool syncGridCellSizeFromMapData = true;

        [Tooltip("Faktor skala tambahan untuk sprite unit, DI ATAS ukuran 1-sel dasar (mengikuti pola auto-scale tile terrain). 1 = pas 1 sel, 1.5 = 50% lebih besar dari 1 sel (unit sedikit \"meluber\" keluar sel-nya, gaya umum di game strategi supaya unit tidak tenggelam di terrain).")]
        public float unitVisualScale = 1.5f;
        [Tooltip("Kalau true, ukuran sprite unit dideteksi otomatis dari rect/PPU tiap sprite lalu di-fit ke 1 sel. MATIKAN (default false) kalau semua sprite unit kamu sudah didesain dengan canvas seragam (misal semua 64x64px) - deteksi otomatis bisa menghasilkan ukuran yang tidak konsisten kalau rect/PPU antar sprite kebetulan beda walau canvas aslinya sama.")]
        [SerializeField] private bool autoFitUnitsToCell = false;
        [Tooltip("Sama seperti unitVisualScale tapi untuk building (default 1.5 = sama besar dengan unit). Field baru: nilai 1 lama di scene tidak ikut terbawa.")]
        [SerializeField] private float buildingSpriteScale = 1.5f;
        [Tooltip("Sama seperti autoFitUnitsToCell tapi untuk building.")]
        [SerializeField] private bool autoFitBuildingsToCell = false;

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