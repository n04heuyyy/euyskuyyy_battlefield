// GridMapLoader.Terrain.cs
// Bagian dari GridMapLoader (partial): terrain (Tilemap) dan objek tersambung.

using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Tilemaps;
using MapTools;

namespace Game.Map
{
    public partial class GridMapLoader
    {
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
            if (debugConnections) GameLog.Info($"[Connect] {def.id} ({x},{y}) n={n} e={e} s={s} w={w} -> {kind} rot={rot}");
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
        public void ApplyBuildingScaleTo(GameObject instance)
        {
            if (instance != null) ApplyVisualScale(instance, buildingSpriteScale, autoFitBuildingsToCell);
        }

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
    }
}
