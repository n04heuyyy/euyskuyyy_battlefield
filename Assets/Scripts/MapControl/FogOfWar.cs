// FogOfWar.cs
// Letakkan di: Assets/Scripts/Map/FogOfWar.cs, lalu pasang pada 1 GameObject di scene permainan
// (isi mapLoader & interactionController; kosong = dicari otomatis).
//
// Tiga mode (GameSession.Current.fog, dipilih di menu; tanpa sesi dipakai field "defaultMode"):
//  - Revealed : tanpa fog of war (komponen tidak melakukan apa-apa).
//  - Explored : semua terrain, terrain object, dan TC sudah terlihat; tile di luar jarak pandang diredupkan, dan unit/
//               bangunan LAWAN di sana tersembunyi.
//  - Fog      : sama, tetapi tile gelap total sampai dijelajahi (masuk jarak pandang). Tile yang sudah dijelajahi tetap
//               terlihat (diredupkan); unit lawan hanya terlihat di jarak pandang sekarang. Bangunan lawan yang pernah
//               terlihat tetap digambar (TC: begitu sel-nya dijelajahi).
//
// Sudut pandang = pemain yang sedang aktif (hotseat) + semua sekutu seregu (berbagi penglihatan & hasil penjelajahan).
// Jarak pandang = jarak Manhattan <= visionRange unit (efektif) / bangunan (bangunan yang sedang dibangun: 1).
// Penutup digambar sebagai Tilemap anak dari Grid peta (dibuat otomatis).

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Game.Map
{
    public class FogOfWar : MonoBehaviour
    {
        [SerializeField] private GridMapLoader mapLoader;
        public UnitInteractionController interactionController;
        [Tooltip("Dipakai kalau tidak ada GameSession (mis. tes langsung dari scene permainan).")]
        [SerializeField] private FogMode defaultMode = FogMode.Revealed;
        [Header("Tampilan")]
        [SerializeField] private Color unexploredColor = new Color(0f, 0f, 0f, 1f);
        public Color dimColor = new Color(0f, 0f, 0f, 0.5f);
        public int sortingOrder = 1000;
        [Tooltip("Sorting layer tempat penutup digambar (kosong = Default). Samakan dengan layer unit/bangunan kalau memakai layer sendiri.")]
        public string sortingLayerName = "";
        [Min(0.02f)] [SerializeField] private float refreshInterval = 0.12f;

        private static FogOfWar _instance;
        public static FogOfWar Instance => _instance;
        public static bool Active => _instance != null && _instance.Mode != FogMode.Revealed;
        public static int CurrentViewer => _instance != null && _instance.interactionController != null ? _instance.interactionController.activeOwner : 0;

        public FogMode Mode { get; private set; }

        private readonly HashSet<Vector2Int> _visible = new HashSet<Vector2Int>();
        private readonly Dictionary<int, HashSet<Vector2Int>> _explored = new Dictionary<int, HashSet<Vector2Int>>(); // per regu
        private readonly Dictionary<int, HashSet<BuildingView>> _seenBuildings = new Dictionary<int, HashSet<BuildingView>>(); // per regu
        private readonly Dictionary<Vector2Int, byte> _drawn = new Dictionary<Vector2Int, byte>();
        private int _viewer = -1;
        private float _next;
        private Tilemap _tilemap;
        private Tile _dimTile, _blackTile;
        private int _mapW = -1, _mapH = -1;

        private void Awake()
        {
            _instance = this;
            Mode = GameSession.Current != null ? GameSession.Current.fog : defaultMode;
            if (mapLoader == null) mapLoader = SceneRefs.MapLoader;
            if (interactionController == null) interactionController = SceneRefs.Interaction;
        }

        private void OnDestroy() { if (_instance == this) _instance = null; }

        /// <summary>Hitung ulang sekarang juga untuk pemain yang sedang giliran (dipanggil sebelum save supaya memori jelajahnya
        /// sudah terisi, mis. autosave tepat saat pergantian giliran sebelum Update sempat berjalan).</summary>
        public void RefreshNow()
        {
            if (Mode == FogMode.Revealed || mapLoader == null || mapLoader.CurrentMapData == null) return;
            if (interactionController == null) interactionController = SceneRefs.Interaction;
            _viewer = interactionController != null ? interactionController.activeOwner : 0;
            _next = Time.unscaledTime + refreshInterval;
            Recompute();
        }

        // ---- Save/load: sel yang pernah dijelajahi & bangunan yang pernah terlihat per regu ----
        public Dictionary<int, List<int>> ExportExplored()
        {
            var result = new Dictionary<int, List<int>>();
            int w = mapLoader != null && mapLoader.CurrentMapData != null ? mapLoader.CurrentMapData.mapWidth : 0;
            if (w <= 0) return result;
            foreach (var kv in _explored)
            {
                var list = new List<int>(kv.Value.Count);
                foreach (Vector2Int c in kv.Value) list.Add(c.y * w + c.x);
                result[kv.Key] = list;
            }
            return result;
        }
        public Dictionary<int, List<string>> ExportSeenBuildings()
        {
            var result = new Dictionary<int, List<string>>();
            foreach (var kv in _seenBuildings)
            {
                var list = new List<string>();
                foreach (BuildingView b in kv.Value) if (b != null && !string.IsNullOrEmpty(b.buildingId)) list.Add(b.buildingId);
                result[kv.Key] = list;
            }
            return result;
        }
        public void ImportState(Dictionary<int, List<int>> explored, Dictionary<int, List<string>> seen)
        {
            int w = mapLoader != null && mapLoader.CurrentMapData != null ? mapLoader.CurrentMapData.mapWidth : 0;
            _explored.Clear(); _seenBuildings.Clear();
            if (explored != null && w > 0)
                foreach (var kv in explored)
                {
                    var set = new HashSet<Vector2Int>();
                    foreach (int v in kv.Value) set.Add(new Vector2Int(v % w, v / w));
                    _explored[kv.Key] = set;
                }
            if (seen != null && mapLoader != null)
            {
                var byId = new Dictionary<string, BuildingView>();
                foreach (BuildingView b in mapLoader.GetAllBuildings()) if (b != null && !string.IsNullOrEmpty(b.buildingId)) byId[b.buildingId] = b;
                foreach (var kv in seen)
                {
                    var set = new HashSet<BuildingView>();
                    foreach (string id in kv.Value) if (byId.TryGetValue(id, out BuildingView b)) set.Add(b);
                    _seenBuildings[kv.Key] = set;
                }
            }
            _viewer = -1; _drawn.Clear();
            if (_tilemap != null) _tilemap.ClearAllTiles();
        }

        public void SetMode(FogMode mode)
        {
            Mode = mode;
            _viewer = -1;
            _drawn.Clear();
            if (_tilemap != null) _tilemap.ClearAllTiles();
        }

        /// <summary>Kunci memori jelajah / bangunan terlihat: tanpa radio uplink tiap pemain punya memori sendiri (tidak ikut dilihat sekutu);
        /// dengan radio uplink memori dibagi satu regu. Format kunci pemain tunggal: -1000 - nomor pemain.</summary>
        public const int SoloKeyBase = -1000;
        private readonly Dictionary<int, bool> _uplinkCache = new Dictionary<int, bool>();
        private int Team(int owner)
        {
            if (!_uplinkCache.TryGetValue(owner, out bool up)) _uplinkCache[owner] = up = HasUplink(owner);
            return up ? GameSession.TeamOf(owner) : SoloKeyBase - owner;
        }

        // ---------------- Query ----------------
        public static bool CanSeeCell(int viewer, Vector2Int cell)
        {
            if (!Active) return true;
            return _instance.IsCellVisible(viewer, cell);
        }

        private bool IsCellVisible(int viewer, Vector2Int cell)
        {
            if (viewer == _viewer) return _visible.Contains(cell);
            // viewer lain (jarang): hitung langsung dari sumber penglihatan
            bool uplinkV = HasUplink(viewer);
            foreach (UnitView u in mapLoader.GetAllUnits())
            {
                if (u == null || u.currentHp <= 0 || !SeesFrom(u.owner, viewer, uplinkV)) continue;
                Vector2Int c = u.EffectiveCell;
                if (Mathf.Abs(c.x - cell.x) + Mathf.Abs(c.y - cell.y) <= u.GetEffectiveVisionRange()) return true;
            }
            foreach (BuildingView b in mapLoader.GetAllBuildings())
            {
                if (b == null || b.currentHp <= 0 || !SeesFrom(b.owner, viewer, uplinkV)) continue;
                if (Mathf.Abs(b.gridX - cell.x) + Mathf.Abs(b.gridY - cell.y) <= BuildingVision(b)) return true;
            }
            return false;
        }

        /// <summary>Radio uplink: viewer punya teknologi yang membagi penglihatan sekutu.</summary>
        private static bool HasUplink(int viewer)
        {
            if (ResearchManager.Instance == null) return false;
            foreach (TechnologyDefinition t in ResearchManager.Instance.GetCompleted(viewer))
                if (t != null && t.sharesAllyVision) return true;
            return false;
        }

        /// <summary>Sumber penglihatan milik source dihitung untuk viewer? Milik sendiri selalu; sekutu hanya kalau viewer punya radio uplink.</summary>
        private static bool SeesFrom(int source, int viewer, bool uplink)
        {
            if (source == viewer) return true;
            return uplink && GameSession.AreAllies(source, viewer);
        }

        private static int BuildingVision(BuildingView b) => b.IsUnderConstruction ? 1 : (b.Definition != null ? b.Definition.visionRange : 1);

        public static bool CanSeeUnit(int viewer, UnitView unit)
        {
            if (!Active || unit == null || GameSession.AreAllies(unit.owner, viewer)) return true;
            if (_instance.IsCellVisible(viewer, unit.EffectiveCell)) return true;
            // Unit netral (mis. tank wreck) seperti TC: tampil begitu selnya sudah dijelajahi.
            return unit.owner < 0 && _instance.IsExplored(_instance.Team(viewer), unit.EffectiveCell);
        }

        public static bool CanSeeBuilding(int viewer, BuildingView b)
        {
            if (!Active || b == null || GameSession.AreAllies(b.owner, viewer)) return true;
            var f = _instance;
            var cell = new Vector2Int(b.gridX, b.gridY);
            int team = f.Team(viewer);
            if (f.IsCellVisible(viewer, cell))
            {
                if (!f._seenBuildings.TryGetValue(team, out var seen)) f._seenBuildings[team] = seen = new HashSet<BuildingView>();
                seen.Add(b);
                return true;
            }
            if (b.Definition != null && b.Definition.IsTownCenter)
            {
                // Fog: TC terlihat begitu sel-nya dijelajahi. Explored: hanya TC yang sudah ada sejak awal permainan; selebihnya harus terlihat dulu.
                if (f.Mode == FogMode.Explored ? f._startTCs.Contains(b) : f.IsExplored(team, cell)) return true;
            }
            return f._seenBuildings.TryGetValue(team, out var s2) && s2.Contains(b);
        }

        /// <summary>Bangunan ini sedang terlihat SAAT INI (selnya terlihat), bukan sekadar ingatan.</summary>
        public static bool IsLive(int viewer, BuildingView b)
        {
            if (!Active || b == null) return true;
            return _instance.IsCellVisible(viewer, new Vector2Int(b.gridX, b.gridY));
        }

        /// <summary>Kunci ingatan (per pemain, atau per regu kalau punya radio uplink) - dipakai bangunan untuk menyimpan tampilan terakhir.</summary>
        public static int KeyOf(int viewer) => _instance != null ? _instance.Team(viewer) : viewer;

        public static bool IsStartTownCenter(BuildingView b) => _instance != null && _instance._startTCs.Contains(b);

        // Bayangan bangunan yang hancur saat tertutup fog: tetap tampil sebagai keadaan terakhir sampai selnya terlihat lagi.
        private class Orphan { public int key; public Vector2Int cell; public GameObject go; }
        private readonly List<Orphan> _orphans = new List<Orphan>();

        public static void AddOrphan(int key, Vector2Int cell, Sprite sprite, Color color, bool flipX, Vector3 pos, Vector3 scale, int layerId, int order)
        {
            if (_instance == null || sprite == null) return;
            var go = new GameObject("FogLastSeen");
            go.transform.position = pos; go.transform.localScale = scale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite; sr.color = color; sr.flipX = flipX; sr.sortingLayerID = layerId; sr.sortingOrder = order;
            go.SetActive(false);
            _instance._orphans.Add(new Orphan { key = key, cell = cell, go = go });
        }

        private void UpdateOrphans()
        {
            int key = Team(_viewer);
            for (int i = _orphans.Count - 1; i >= 0; i--)
            {
                Orphan o = _orphans[i];
                if (o.go == null) { _orphans.RemoveAt(i); continue; }
                if (o.key != key) { o.go.SetActive(false); continue; }
                if (_visible.Contains(o.cell)) { Destroy(o.go); _orphans.RemoveAt(i); continue; } // sudah terlihat lagi: bangunan memang tidak ada
                o.go.SetActive(true);
            }
        }

        private readonly HashSet<BuildingView> _startTCs = new HashSet<BuildingView>();
        private bool _startCaptured;

        private bool IsExplored(int team, Vector2Int cell)
        {
            if (Mode == FogMode.Explored) return true;
            return _explored.TryGetValue(team, out var set) && set.Contains(cell);
        }

        // ---------------- Pembaruan ----------------
        private void Update()
        {
            if (Mode == FogMode.Revealed || mapLoader == null || mapLoader.CurrentMapData == null) return;
            if (interactionController == null) interactionController = SceneRefs.Interaction;
            int viewer = interactionController != null ? interactionController.activeOwner : 0;
            if (viewer != _viewer) { _viewer = viewer; _next = 0f; }
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + refreshInterval;
            Recompute();
        }

        private void Recompute()
        {
            var data = mapLoader.CurrentMapData;
            if (_tilemap == null || data.mapWidth != _mapW || data.mapHeight != _mapH) BuildTilemap(data.mapWidth, data.mapHeight);
            if (_tilemap == null) return;

            if (!_startCaptured)
            {
                _startCaptured = true;
                bool resumed = GameSession.Current != null && GameSession.Current.resumed;
                if (!resumed)
                    foreach (BuildingView sb in mapLoader.GetAllBuildings())
                        if (sb != null && sb.Definition != null && sb.Definition.IsTownCenter) _startTCs.Add(sb);
            }
            _visible.Clear();
            _uplinkCache.Clear();
            bool uplink = HasUplink(_viewer);
            foreach (UnitView u in mapLoader.GetAllUnits())
            {
                if (u == null || u.currentHp <= 0 || !SeesFrom(u.owner, _viewer, uplink)) continue;
                AddDiamond(u.EffectiveCell, u.GetEffectiveVisionRange(), data.mapWidth, data.mapHeight);
            }
            foreach (BuildingView b in mapLoader.GetAllBuildings())
            {
                if (b == null || b.currentHp <= 0 || !SeesFrom(b.owner, _viewer, uplink)) continue;
                AddDiamond(new Vector2Int(b.gridX, b.gridY), BuildingVision(b), data.mapWidth, data.mapHeight);
            }

            int team = Team(_viewer);
            if (!_explored.TryGetValue(team, out var explored)) _explored[team] = explored = new HashSet<Vector2Int>();
            foreach (Vector2Int c in _visible) explored.Add(c);

            for (int y = 0; y < data.mapHeight; y++)
                for (int x = 0; x < data.mapWidth; x++)
                {
                    var c = new Vector2Int(x, y);
                    byte state = _visible.Contains(c) ? (byte)0 : (Mode == FogMode.Explored || explored.Contains(c)) ? (byte)1 : (byte)2;
                    if (_drawn.TryGetValue(c, out byte old) && old == state) continue;
                    _drawn[c] = state;
                    Vector3Int tc = GridMapLoader.DataToCell(x, y, data.mapHeight);
                    _tilemap.SetTile(tc, state == 0 ? null : state == 1 ? _dimTile : _blackTile);
                }
            UpdateOrphans();
        }

        private void AddDiamond(Vector2Int center, int range, int w, int h)
        {
            range = Mathf.Max(0, range);
            for (int dy = -range; dy <= range; dy++)
            {
                int rem = range - Mathf.Abs(dy);
                int y = center.y + dy;
                if (y < 0 || y >= h) continue;
                for (int dx = -rem; dx <= rem; dx++)
                {
                    int x = center.x + dx;
                    if (x < 0 || x >= w) continue;
                    _visible.Add(new Vector2Int(x, y));
                }
            }
        }

        private void BuildTilemap(int w, int h)
        {
            _mapW = w; _mapH = h;
            if (mapLoader.grid == null) { Debug.LogWarning("[FogOfWar] GridMapLoader.grid belum di-assign."); return; }
            if (_tilemap != null) Destroy(_tilemap.gameObject);
            var go = new GameObject("FogOfWar");
            go.transform.SetParent(mapLoader.grid.transform, false);
            _tilemap = go.AddComponent<Tilemap>();
            var r = go.AddComponent<TilemapRenderer>();
            r.sortingOrder = sortingOrder;
            if (!string.IsNullOrEmpty(sortingLayerName)) r.sortingLayerName = sortingLayerName;

            var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var px = new Color32[16]; for (int i = 0; i < 16; i++) px[i] = new Color32(255, 255, 255, 255);
            tex.SetPixels32(px); tex.Apply();
            float cell = Mathf.Max(0.0001f, mapLoader.grid.cellSize.x);
            Sprite sp = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f / cell);
            _dimTile = ScriptableObject.CreateInstance<Tile>(); _dimTile.sprite = sp; _dimTile.color = dimColor;
            _blackTile = ScriptableObject.CreateInstance<Tile>(); _blackTile.sprite = sp; _blackTile.color = unexploredColor;
            _drawn.Clear();
        }
    }
}