// WaypointController.cs
// Letakkan di: Assets/Scripts/Map/WaypointController.cs. Pasang di 1 GameObject di scene (mis. objek TurnManager) dan isi
// mapLoader, interactionController, (opsional) flagSprite.
//
// Sistem waypoint:
//  - Tombol waypoint (UnitActionButtonsUI) pada unit / bangunan produksi milik sendiri -> mode pasang: ikon bendera mengikuti
//    kursor (snap ke sel). Klik kiri = pasang di sel itu. Klik di sel unit/bangunan itu SENDIRI = nonaktifkan waypoint-nya.
//    Klik kanan = batal (waypoint lama tetap).
//  - Unit: begitu giliran pemiliknya DIAKHIRI (TurnManager.EndTurn -> ExecuteForOwner) unit otomatis berjalan ke titik itu sejauh
//    jatah geraknya (rute pathfinding biasa; kalau titik tak terjangkau, ke sel terdekat). Waypoint hilang begitu sampai.
//    Unit yang sudah bergerak giliran itu melanjutkan di akhir giliran berikutnya.
//  - Bangunan: waypoint langsung diterapkan ke tiap unit yang selesai diproduksi (OnUnitProduced).
//  - Tampilan di map: garis lurus tipis dari unit/bangunan ke titik + ikon bendera di ujungnya, HANYA saat unit/bangunan itu dipilih.
// Belum disimpan di save game.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Map
{
    [DefaultExecutionOrder(-90)]
    public class WaypointController : MonoBehaviour
    {
        [SerializeField] private GridMapLoader mapLoader;
        public UnitInteractionController interactionController;
        [Tooltip("Opsional: sprite ikon bendera. Kosong = bendera sederhana dibuat otomatis.")]
        public Sprite flagSprite;
        public Color lineColor = new Color(1f, 1f, 1f, 0.85f);
        public float lineThickness = 0.04f;
        [Tooltip("Skala ikon bendera (1 = ukuran sprite bawaan).")]
        public float flagScale = 0.6f;
        [Tooltip("Harus lebih besar dari FogOfWar.sortingOrder (default 1000) supaya bendera & garis tidak tertutup kabut.")]
        public int sortingOrder = 1100;

        public static WaypointController Current { get; private set; }
        /// <summary>True selama mode pasang aktif - UnitInteractionController mengabaikan klik map.</summary>
        public static bool IsPlacing { get; private set; }
        /// <summary>Frame terakhir saat klik dipakai waypoint (supaya klik yang sama tidak diproses seleksi map).</summary>
        public static int ConsumedFrame { get; private set; } = -1;

        private readonly Dictionary<UnitView, Vector2Int> _unitWps = new Dictionary<UnitView, Vector2Int>();
        private readonly Dictionary<BuildingView, Vector2Int> _buildingWps = new Dictionary<BuildingView, Vector2Int>();
        private readonly Dictionary<UnitView, Visual> _unitVis = new Dictionary<UnitView, Visual>();
        private readonly Dictionary<BuildingView, Visual> _buildingVis = new Dictionary<BuildingView, Visual>();

        private readonly List<UnitView> _placingMultiUnits = new List<UnitView>();
        private readonly List<BuildingView> _placingMultiBuildings = new List<BuildingView>();
        private bool _placingMulti;
        // Snapshot jatah aksi & gerak saat waypoint dipasang / terakhir dijalankan: kalau unit lalu bergerak atau memakai aksi manual, waypoint nonaktif.
        private struct Snap { public int actions; public float moved; public bool hasMoved; }
        private readonly Dictionary<UnitView, Snap> _snaps = new Dictionary<UnitView, Snap>();
        private static Snap TakeSnap(UnitView u) => new Snap { actions = u.actionsRemaining, moved = u.movementSpentThisTurn, hasMoved = u.hasMovedThisTurn };

        private UnitView _placingUnit;
        private BuildingView _placingBuilding;
        private Visual _previewVisual;

        private static Sprite s_pixel, s_flag;

        private void Awake()
        {
            Current = this;
            if (mapLoader == null) mapLoader = SceneRefs.MapLoader;
            if (interactionController == null) interactionController = SceneRefs.Interaction;
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null;
            IsPlacing = false;
        }

        // ---------------- Save/load ----------------
        public List<KeyValuePair<string, Vector2Int>> ExportUnitWaypoints()
        {
            var l = new List<KeyValuePair<string, Vector2Int>>();
            foreach (var kv in _unitWps) if (!ReferenceEquals(kv.Key, null) && kv.Key != null && kv.Key.currentHp > 0) l.Add(new KeyValuePair<string, Vector2Int>(kv.Key.unitId, kv.Value));
            return l;
        }
        public List<KeyValuePair<string, Vector2Int>> ExportBuildingWaypoints()
        {
            var l = new List<KeyValuePair<string, Vector2Int>>();
            foreach (var kv in _buildingWps) if (!ReferenceEquals(kv.Key, null) && kv.Key != null && kv.Key.currentHp > 0) l.Add(new KeyValuePair<string, Vector2Int>(kv.Key.buildingId, kv.Value));
            return l;
        }
        public void RestoreUnitWaypoint(UnitView u, Vector2Int cell)
        {
            if (u == null) return;
            _unitWps[u] = cell;
            _snaps[u] = TakeSnap(u);
        }
        public void RestoreBuildingWaypoint(BuildingView b, Vector2Int cell)
        {
            if (b == null) return;
            _buildingWps[b] = cell;
        }

        // ---------------- Query ----------------
        public bool HasWaypoint(UnitView u) => u != null && _unitWps.ContainsKey(u);
        public bool HasWaypoint(BuildingView b) => b != null && _buildingWps.ContainsKey(b);
        public bool IsPlacingFor(UnitView u) => IsPlacing && _placingUnit == u && u != null;
        public bool IsPlacingFor(BuildingView b) => IsPlacing && _placingBuilding == b && b != null;

        public void Clear(UnitView u)
        {
            if (ReferenceEquals(u, null)) return;
            _unitWps.Remove(u);
            _snaps.Remove(u);
            DestroyVisual(_unitVis, u);
        }
        public void Clear(BuildingView b)
        {
            if (ReferenceEquals(b, null)) return;
            _buildingWps.Remove(b);
            DestroyVisual(_buildingVis, b);
        }

        // ---------------- Mode pasang ----------------
        public void BeginPlacing(UnitView u)
        {
            if (u == null || u.owner != ActiveOwner) return;
            CancelPlacing();
            _placingUnit = u; IsPlacing = true;
        }

        public void BeginPlacing(BuildingView b)
        {
            if (b == null || b.owner != ActiveOwner) return;
            CancelPlacing();
            _placingBuilding = b; IsPlacing = true;
        }

        /// <summary>Pasang 1 titik waypoint untuk semua unit & bangunan produksi yang sedang dipilih (multi-select).</summary>
        public void BeginPlacingMulti()
        {
            if (interactionController == null || !interactionController.IsMultiSelect) return;
            CancelPlacing();
            foreach (UnitView u in interactionController.MultiUnits) if (u != null && u.owner == ActiveOwner) _placingMultiUnits.Add(u);
            foreach (BuildingView b in interactionController.MultiBuildings)
                if (b != null && b.owner == ActiveOwner && b.Definition != null && b.Definition.canProduceUnits && !b.IsUnderConstruction) _placingMultiBuildings.Add(b);
            if (_placingMultiUnits.Count + _placingMultiBuildings.Count == 0) return;
            _placingMulti = true; IsPlacing = true;
        }

        public bool IsPlacingMulti => IsPlacing && _placingMulti;

        public void CancelPlacing()
        {
            _placingUnit = null; _placingBuilding = null; IsPlacing = false;
            _placingMulti = false; _placingMultiUnits.Clear(); _placingMultiBuildings.Clear();
            if (_previewVisual != null) { _previewVisual.Destroy(); _previewVisual = null; }
        }

        private int ActiveOwner => interactionController != null ? interactionController.activeOwner : 0;

        private Vector2Int? CellUnderMouse()
        {
            Camera cam = interactionController != null ? interactionController.targetCamera : Camera.main;
            if (cam == null || mapLoader == null || Mouse.current == null) return null;
            Vector2 sp = Mouse.current.position.ReadValue();
            Vector3 w = cam.ScreenToWorldPoint(new Vector3(sp.x, sp.y, Mathf.Abs(cam.transform.position.z)));
            return mapLoader.WorldToDataCell(w);
        }

        private Vector2Int PlacingCell()
        {
            if (_placingMulti) return new Vector2Int(-9999, -9999); // multi: tidak ada "sel sendiri" tunggal
            if (_placingUnit != null) return new Vector2Int(_placingUnit.gridX, _placingUnit.gridY);
            return new Vector2Int(_placingBuilding.gridX, _placingBuilding.gridY);
        }

        private Vector3 CellWorld(Vector2Int c) => mapLoader.GetWorldPosition(c.x, c.y, mapLoader.CurrentMapData.mapHeight);

        private void Update()
        {
            if (!IsPlacing) return;
            if (mapLoader == null || mapLoader.CurrentMapData == null || Mouse.current == null) { CancelPlacing(); return; }

            // Target berubah (seleksi diganti / mati / giliran ganti) -> batal.
            bool valid = _placingMulti ? (interactionController != null && interactionController.IsMultiSelect) : _placingUnit != null ? (_placingUnit.currentHp > 0 && interactionController != null && interactionController.SelectedUnit == _placingUnit && _placingUnit.owner == ActiveOwner)
                                              : (_placingBuilding != null && _placingBuilding.currentHp > 0 && interactionController != null && interactionController.SelectedBuilding == _placingBuilding && _placingBuilding.owner == ActiveOwner);
            if (!valid) { CancelPlacing(); return; }

            if (Mouse.current.rightButton.wasPressedThisFrame)
            {
                ConsumedFrame = Time.frameCount;
                CancelPlacing();
                return;
            }

            Vector2Int? cell = CellUnderMouse();
            if (_previewVisual == null) _previewVisual = new Visual(this, "WaypointPreview");
            if (cell.HasValue && !UIPointerUtility.IsPointerOverBlockingUI())
            {
                _previewVisual.SetActive(true);
                _previewVisual.Update(StartPosition(), CellWorld(cell.Value), cell.Value == PlacingCell(), true);
            }
            else _previewVisual.SetActive(false);

            if (!Mouse.current.leftButton.wasPressedThisFrame) return;
            if (BottomPanelUI.ClickConsumedFrame == Time.frameCount) return;
            if (UIPointerUtility.IsPointerOverBlockingUI()) return;
            ConsumedFrame = Time.frameCount;
            if (!cell.HasValue) return;

            bool anyOn = false;
            if (_placingMulti)
            {
                foreach (UnitView u in _placingMultiUnits)
                {
                    if (u == null || u.currentHp <= 0) continue;
                    if (u.gridX == cell.Value.x && u.gridY == cell.Value.y) { if (HasWaypoint(u)) GameAudioSettings.PlayWaypoint(false); Clear(u); } else { _unitWps[u] = cell.Value; _snaps[u] = TakeSnap(u); anyOn = true; }
                }
                foreach (BuildingView b in _placingMultiBuildings)
                {
                    if (b == null || b.currentHp <= 0) continue;
                    if (b.gridX == cell.Value.x && b.gridY == cell.Value.y) { if (HasWaypoint(b)) GameAudioSettings.PlayWaypoint(false); Clear(b); } else { _buildingWps[b] = cell.Value; anyOn = true; }
                }
            }
            else if (cell.Value == PlacingCell())
            {
                bool had = _placingUnit != null ? HasWaypoint(_placingUnit) : HasWaypoint(_placingBuilding);
                if (had) GameAudioSettings.PlayWaypoint(false);
                if (_placingUnit != null) Clear(_placingUnit); else Clear(_placingBuilding);
            }
            else if (_placingUnit != null) { _unitWps[_placingUnit] = cell.Value; _snaps[_placingUnit] = TakeSnap(_placingUnit); anyOn = true; }
            else { _buildingWps[_placingBuilding] = cell.Value; anyOn = true; }
            if (anyOn) GameAudioSettings.PlayWaypoint(true);
            CancelPlacing();
        }

        private Vector3 StartPosition()
        {
            if (_placingMulti)
            {
                Vector3 sum = Vector3.zero; int n = 0;
                foreach (UnitView u in _placingMultiUnits) if (u != null) { sum += UnitPos(u); n++; }
                foreach (BuildingView b in _placingMultiBuildings) if (b != null) { sum += b.transform.position; n++; }
                return n > 0 ? sum / n : Vector3.zero;
            }
            if (_placingUnit != null) return UnitPos(_placingUnit);
            return _placingBuilding != null ? _placingBuilding.transform.position : Vector3.zero;
        }

        private static Vector3 UnitPos(UnitView u)
        {
            if (u.IsGarrisoned && !u.IsPeeking && u.Carrier != null) return u.Carrier.transform.position;
            return u.transform.position;
        }

        // ---------------- Eksekusi ----------------
        /// <summary>Dipanggil TurnManager di akhir giliran owner: semua unit miliknya yang punya waypoint berjalan ke titiknya.</summary>
        private readonly List<UnitView> _execMoving = new List<UnitView>();

        public void ExecuteForOwner(int owner)
        {
            CancelPlacing();
            _execMoving.Clear();
            if (interactionController == null) return;
            foreach (UnitView u in new List<UnitView>(_unitWps.Keys))
            {
                if (u == null || u.currentHp <= 0) { _unitWps.Remove(u); DestroyVisual(_unitVis, u); continue; }
                if (u.owner != owner) continue;
                Vector2Int target = _unitWps[u];
                UnitView.SuppressMoveSound = true; // gerak waypoint tanpa suara gerak
                bool moved; bool arrived;
                try { moved = interactionController.AutoMoveToward(u, target, out arrived); } finally { UnitView.SuppressMoveSound = false; }
                if (moved) _execMoving.Add(u);
                if (moved && arrived) Clear(u);
                else if (arrived) Clear(u);
                else if (_unitWps.ContainsKey(u)) _snaps[u] = TakeSnap(u); // gerak otomatis bukan gerak manual
            }
        }

        /// <summary>True selama masih ada unit milik owner yang sedang bergerak (gerak waypoint belum selesai).</summary>
        public bool AnyUnitMoving(int owner)
        {
            foreach (UnitView u in _execMoving) if (u != null && u.currentHp > 0 && u.owner == owner && u.IsMoving) return true;
            return false;
        }

        /// <summary>Unit baru jadi dari bangunan: ikut waypoint bangunan itu (kalau ada).</summary>
        public void OnUnitProduced(BuildingView building, UnitView unit)
        {
            if (building == null || unit == null || !_buildingWps.TryGetValue(building, out Vector2Int target)) return;
            if (target == new Vector2Int(building.gridX, building.gridY)) return;
            _unitWps[unit] = target;
            _snaps[unit] = TakeSnap(unit);
        }

        // ---------------- Tampilan ----------------
        private void LateUpdate()
        {
            if (mapLoader == null || mapLoader.CurrentMapData == null) return;
            SyncMarks();
            int owner = ActiveOwner;
            bool multi = interactionController != null && interactionController.IsMultiSelect; // multi-select: tampilkan SEMUA waypoint milik pemain

            foreach (UnitView u in new List<UnitView>(_unitWps.Keys))
            {
                if (u == null || u.currentHp <= 0) { _unitWps.Remove(u); DestroyVisual(_unitVis, u); continue; }
                Vector2Int t = _unitWps[u];
                // Digerakkan / memakai aksi secara manual -> waypoint nonaktif. (Pulih di awal giliran = jatah naik / gerak turun, bukan manual.)
                if (_snaps.TryGetValue(u, out Snap sn))
                {
                    bool disabled = u.HasStatusEffect(StatusEffectData.DisabledId); // Disabled mengunci aksi/gerak di awal giliran: bukan tindakan manual
                    if (!disabled && (u.actionsRemaining < sn.actions || u.movementSpentThisTurn > sn.moved + 0.0001f || (!sn.hasMoved && u.hasMovedThisTurn))) { Clear(u); continue; }
                    _snaps[u] = TakeSnap(u);
                }
                else _snaps[u] = TakeSnap(u);
                if (!u.IsMoving && u.gridX == t.x && u.gridY == t.y) { Clear(u); continue; } // sudah sampai
                Show(_unitVis, u, u.owner == owner && interactionController != null && (multi || interactionController.SelectedUnit == u), UnitPos(u), t);
            }
            foreach (BuildingView b in new List<BuildingView>(_buildingWps.Keys))
            {
                if (b == null || b.currentHp <= 0) { _buildingWps.Remove(b); DestroyVisual(_buildingVis, b); continue; }
                Show(_buildingVis, b, b.owner == owner && interactionController != null && (multi || interactionController.SelectedBuilding == b), b.transform.position, _buildingWps[b]);
            }
        }

        private void Show<T>(Dictionary<T, Visual> vis, T key, bool visible, Vector3 from, Vector2Int target) where T : Component
        {
            if (!vis.TryGetValue(key, out Visual v) || v == null)
            {
                if (!visible) return; // dibuat hanya saat dipilih
                v = new Visual(this, "Waypoint");
                vis[key] = v;
            }
            v.SetActive(visible);
            if (visible) v.Update(from, CellWorld(target), false, false);
        }

        private static void DestroyVisual<T>(Dictionary<T, Visual> vis, T key) where T : Component
        {
            if (ReferenceEquals(key, null)) return;
            if (vis.TryGetValue(key, out Visual v)) { if (v != null) v.Destroy(); vis.Remove(key); }
        }

        // ---------------- Tanda waypoint aktif di map (kanan atas unit / bangunan, hanya untuk pemain aktif) ----------------
        private readonly Dictionary<Component, SpriteRenderer> _marks = new Dictionary<Component, SpriteRenderer>();
        private readonly List<Component> _markScratch = new List<Component>();
        [Tooltip("Ukuran tanda waypoint di map (satuan dunia).")]
        [SerializeField] private float markSize = 0.2f;

        private void SyncMarks()
        {
            int active = interactionController != null ? interactionController.activeOwner : -1;
            _markScratch.Clear();
            foreach (var kv in _unitWps) if (!ReferenceEquals(kv.Key, null) && kv.Key != null) _markScratch.Add(kv.Key);
            foreach (var kv in _buildingWps) if (!ReferenceEquals(kv.Key, null) && kv.Key != null) _markScratch.Add(kv.Key);

            foreach (Component c in _markScratch)
            {
                bool show; SpriteRenderer host; int owner;
                if (c is UnitView u) { owner = u.owner; host = u.SpriteRenderer; show = u.currentHp > 0 && !u.IsGarrisoned; }
                else { var b = (BuildingView)c; owner = b.owner; host = b.SpriteRenderer; show = b.currentHp > 0; }
                show = show && owner == active && host != null && host.enabled;
                SetMark(c, host, show);
            }
            // Tanda milik unit/bangunan yang waypointnya sudah dihapus.
            List<Component> stale = null;
            foreach (var kv in _marks) if (ReferenceEquals(kv.Key, null) || kv.Key == null || !_markScratch.Contains(kv.Key)) (stale ??= new List<Component>()).Add(kv.Key);
            if (stale != null) foreach (Component c in stale) { if (_marks.TryGetValue(c, out var sr) && sr != null) Destroy(sr.gameObject); _marks.Remove(c); }
        }

        private void SetMark(Component key, SpriteRenderer host, bool show)
        {
            if (!_marks.TryGetValue(key, out SpriteRenderer sr) || sr == null)
            {
                if (!show) return;
                var go = new GameObject("WaypointMark");
                go.transform.SetParent(key.transform, false);
                sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = flagSprite != null ? flagSprite : DefaultFlag();
                _marks[key] = sr;
            }
            sr.gameObject.SetActive(show);
            if (!show) return;
            sr.sortingLayerID = host.sortingLayerID;
            sr.sortingOrder = host.sortingOrder + 5;
            float cell = mapLoader != null && mapLoader.grid != null ? mapLoader.grid.cellSize.x : 1f;
            float parentScale = Mathf.Max(0.0001f, Mathf.Abs(key.transform.lossyScale.x));
            float w = Mathf.Max(0.0001f, sr.sprite.bounds.size.x);
            float k = markSize / w / parentScale;
            sr.transform.localScale = new Vector3(k, k, 1f);
            sr.transform.localPosition = new Vector3((cell * 0.5f - 0.03f - markSize * 0.5f) / parentScale, (cell * 0.5f - 0.14f - markSize * 0.5f) / parentScale, 0f);
        }

        private void OnDisable()
        {
            foreach (var kv in _marks) if (kv.Value != null) Destroy(kv.Value.gameObject);
            _marks.Clear();
            foreach (var kv in _unitVis) if (kv.Value != null) kv.Value.Destroy();
            foreach (var kv in _buildingVis) if (kv.Value != null) kv.Value.Destroy();
            _unitVis.Clear(); _buildingVis.Clear();
            CancelPlacing();
        }

        // ---------------- Sprite & visual ----------------
        private static Sprite Pixel()
        {
            if (s_pixel != null) return s_pixel;
            var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var px = new Color[16]; for (int i = 0; i < 16; i++) px[i] = Color.white;
            tex.SetPixels(px); tex.Apply();
            s_pixel = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f); // 1 x 1 unit
            return s_pixel;
        }

        private static Sprite DefaultFlag()
        {
            if (s_flag != null) return s_flag;
            const int w = 16, h = 24;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var clear = new Color(0, 0, 0, 0);
            var px = new Color[w * h]; for (int i = 0; i < px.Length; i++) px[i] = clear;
            Color pole = new Color(0.25f, 0.18f, 0.1f, 1f), cloth = new Color(0.9f, 0.15f, 0.15f, 1f), edge = new Color(0.45f, 0.05f, 0.05f, 1f);
            for (int y = 0; y < h; y++) { px[y * w + 2] = pole; px[y * w + 3] = pole; }
            for (int y = 12; y < 23; y++)
            {
                int len = 11 - Mathf.Abs(y - 17) ; // segitiga meruncing ke kanan
                for (int x = 4; x < 4 + Mathf.Max(0, len); x++) px[y * w + x] = (y == 12 || y == 22 || x == 4) ? edge : cloth;
            }
            tex.SetPixels(px); tex.Apply();
            s_flag = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(3f / w, 0f), 16f);
            return s_flag;
        }

        private sealed class Visual
        {
            private readonly WaypointController _owner;
            private readonly GameObject _root;
            private readonly SpriteRenderer _line, _flag;

            public Visual(WaypointController owner, string name)
            {
                _owner = owner;
                _root = new GameObject(name);
                _root.transform.SetParent(owner.transform, false);
                _line = Make("Line", Pixel());
                _flag = Make("Flag", owner.flagSprite != null ? owner.flagSprite : DefaultFlag());
                _flag.sortingOrder = _line.sortingOrder + 1;
            }

            private SpriteRenderer Make(string n, Sprite s)
            {
                var go = new GameObject(n);
                go.transform.SetParent(_root.transform, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = s;
                sr.sortingOrder = _owner.sortingOrder;
                FogOfWar fog = SceneRefs.Fog;
                if (fog != null && !string.IsNullOrEmpty(fog.sortingLayerName)) sr.sortingLayerID = SortingLayer.NameToID(fog.sortingLayerName); // satu layer dengan kabut
                if (fog != null && sr.sortingOrder <= fog.sortingOrder) sr.sortingOrder = fog.sortingOrder + 100;
                return sr;
            }

            public void SetActive(bool on)
            {
                if (_root != null && _root.activeSelf != on) _root.SetActive(on);
            }
            public void Destroy() { if (_root != null) Object.Destroy(_root); }
            public static implicit operator bool(Visual v) => v != null && v._root != null;

            /// <param name="onSelf">true = kursor di sel pemilik (pratinjau "nonaktifkan"): bendera dipudarkan.</param>
            public void Update(Vector3 from, Vector3 to, bool onSelf, bool preview)
            {
                float thick = Mathf.Max(0.005f, _owner.lineThickness);
                Vector3 d = to - from; d.z = 0f;
                float len = d.magnitude;
                Vector3 mid = (from + to) * 0.5f;
                _line.color = _owner.lineColor;
                _line.transform.position = mid;
                _line.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                _line.transform.localScale = new Vector3(len, thick, 1f);
                _line.enabled = len > 0.01f && !onSelf;

                _flag.transform.position = to;
                _flag.transform.localScale = Vector3.one * Mathf.Max(0.05f, _owner.flagScale);
                _flag.color = new Color(1f, 1f, 1f, onSelf ? 0.45f : (preview ? 0.85f : 1f));
            }
        }
    }
}