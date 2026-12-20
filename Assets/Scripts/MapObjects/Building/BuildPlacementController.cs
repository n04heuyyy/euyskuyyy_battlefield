// BuildPlacementController.cs
// Letakkan di: Assets/Scripts/Map/BuildPlacementController.cs (folder mana pun di luar "Editor")
//
// Mode memilih lokasi bangunan oleh unit builder (termasuk tahap pembangunan terrain object road/trench = BuildingDefinition.becomesTerrainObject). Dipanggil panel bawah (BottomPanelUI) saat pemain
// memilih sebuah building dari daftar. Icon bangunan mengikuti kursor (snap ke sel): HIJAU kalau
// valid, MERAH kalau tidak. Syarat valid: sel BERSEBELAHAN (ortogonal) dengan builder, di dalam map,
// belum ditempati unit/building, terrain base bisa dimasuki + terrain object mengizinkan building ini
// (GameDatabase.CanBuildAt), dan batas building faksi/TC lolos (GameRules.CanBuild).
// Klik kiri di sel valid = mulai membangun (1 aksi); selanjutnya klik bangunan itu dengan builder di sebelahnya. Klik kanan / Esc = batal.
// Setup: 1 komponen di scene (mis. GameManager), isi field.

using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Map
{
    public class BuildPlacementController : MonoBehaviour
    {
        [SerializeField] private GridMapLoader mapLoader;
        public GameDatabase database;
        [SerializeField] private GameRules gameRules;
        public Camera targetCamera;
        public UnitInteractionController interactionController;

        public Color validColor = new Color(0.2f, 1f, 0.3f, 0.85f);
        [SerializeField] private Color invalidColor = new Color(1f, 0.2f, 0.2f, 0.85f);
        [Tooltip("Kotak penanda sel di bawah ghost (tetap terlihat walau ada terrain object). Alpha = kekuatan warna.")]
        [Range(0f, 1f)] [SerializeField] private float cellMarkerAlpha = 0.45f;
        [SerializeField] private int ghostSortingOrder = 5000;

        public static bool IsPlacing { get; private set; }
        public event System.Action OnPlacementFinished;

        private UnitView _builder;
        private BuildingDefinition _definition;
        private SpriteRenderer _ghost;
        private SpriteRenderer _cellMarker;   // kotak solid + bingkai di sel yang ditunjuk
        private static Sprite s_squareSprite;
        private bool _skipThisFrame;

        private static Sprite SquareSprite()
        {
            if (s_squareSprite != null) return s_squareSprite;
            const int n = 16;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    bool edge = x < 2 || y < 2 || x >= n - 2 || y >= n - 2;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, edge ? 1f : 0.55f)); // bingkai penuh, isi lebih transparan
                }
            tex.Apply();
            s_squareSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n); // 1 unit dunia
            return s_squareSprite;
        }

        public void BeginPlacement(UnitView builder, BuildingDefinition def)
        {
            if (builder == null || def == null) return;
            Cancel();
            _builder = builder;
            _definition = def;
            IsPlacing = true;
            _skipThisFrame = true; // klik yang memilih tombol jangan langsung dihitung sebagai klik lokasi

            var go = new GameObject("BuildGhost");
            _ghost = go.AddComponent<SpriteRenderer>();
            _ghost.sprite = def.GetSpriteForOwner(builder.owner);
            _ghost.sortingOrder = ghostSortingOrder;
            if (mapLoader != null) mapLoader.ApplyBuildingScaleTo(go);

            var mk = new GameObject("BuildGhostCell");
            _cellMarker = mk.AddComponent<SpriteRenderer>();
            _cellMarker.sprite = SquareSprite();
            _cellMarker.sortingOrder = ghostSortingOrder - 1;
            float cs = mapLoader != null && mapLoader.CurrentMapData != null ? mapLoader.CurrentMapData.cellSize : 1f;
            mk.transform.localScale = new Vector3(cs, cs, 1f);
        }

        public void Cancel()
        {
            if (_ghost != null) Destroy(_ghost.gameObject);
            if (_cellMarker != null) Destroy(_cellMarker.gameObject);
            _ghost = null; _cellMarker = null;
            _builder = null;
            _definition = null;
            if (IsPlacing) { IsPlacing = false; OnPlacementFinished?.Invoke(); }
        }

        private void OnDisable() { if (IsPlacing) Cancel(); }

        private void Update()
        {
            if (!IsPlacing || Mouse.current == null || targetCamera == null || mapLoader == null || mapLoader.CurrentMapData == null) return;

            if (_builder == null || _builder.currentHp <= 0 || (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) || Mouse.current.rightButton.wasPressedThisFrame)
            {
                Cancel();
                return;
            }

            Vector2 screen = Mouse.current.position.ReadValue();
            float z = Mathf.Abs(targetCamera.transform.position.z);
            Vector3 world = targetCamera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, z));
            Vector2Int? cellOpt = mapLoader.WorldToDataCell(world);

            bool overUi = UIPointerUtility.IsPointerOverBlockingUI();
            if (!cellOpt.HasValue || overUi)
            {
                if (_ghost != null) _ghost.enabled = false;
                if (_cellMarker != null) _cellMarker.enabled = false;
                _skipThisFrame = false;
                return;
            }

            Vector2Int cell = cellOpt.Value;
            bool valid = IsValidLocation(cell);
            if (_ghost != null)
            {
                _ghost.enabled = true;
                _ghost.transform.position = mapLoader.GetWorldPosition(cell.x, cell.y, mapLoader.CurrentMapData.mapHeight);
                _ghost.color = valid ? validColor : invalidColor;
                if (_cellMarker != null)
                {
                    _cellMarker.enabled = true;
                    _cellMarker.transform.position = _ghost.transform.position;
                    Color mc = valid ? validColor : invalidColor; mc.a = cellMarkerAlpha;
                    _cellMarker.color = mc;
                }
            }

            if (_skipThisFrame) { _skipThisFrame = false; return; }

            if (Mouse.current.leftButton.wasPressedThisFrame && valid)
            {
                Place(cell);
            }
        }

        public bool IsValidLocation(Vector2Int cell)
        {
            var data = mapLoader.CurrentMapData;
            if (_builder == null || _definition == null || data == null) return false;
            if (_definition.IsTownCenter) return false; // TC tidak bisa dibangun, hanya dari map editor
            if (cell.x < 0 || cell.y < 0 || cell.x >= data.mapWidth || cell.y >= data.mapHeight) return false;

            int dist = Mathf.Abs(cell.x - _builder.gridX) + Mathf.Abs(cell.y - _builder.gridY);
            if (dist != 1) return false;

            if (mapLoader.GetUnitAt(cell) != null || mapLoader.GetBuildingAt(cell) != null) return false;

            string baseId = data.baseTerrain[cell.y][cell.x];
            string objId = data.terrainObjects != null && cell.y < data.terrainObjects.Count ? data.terrainObjects[cell.y][cell.x] : null;
            if (database != null)
            {
                if (_definition.clearsTerrainObject)
                {
                    // Pembersih terrain: wajib ada terrain object di sel; yang dicek hanya terrain dasarnya (bukan objek yang akan dihapus).
                    if (string.IsNullOrEmpty(objId) || !database.ResolveMovement(baseId, null, UnitCategory.Vehicle).canEnter) return false;
                    // Pembersih boleh di terrain object APA PUN (road, trench, dst), tidak tunduk pada daftar allowedBuildingIds objek itu.
                    return gameRules == null || gameRules.CanBuild(_builder.owner, _definition, out _);
                }
                TerrainMovementResult r = database.ResolveMovement(baseId, objId, UnitCategory.Vehicle);
                if (_definition.isBridge)
                {
                    TerrainTypeDefinition bt = database.GetTerrainType(baseId);
                    if (bt == null || !bt.isWater) return false; // jembatan hanya di air
                }
                else if (!r.canEnter) return false; // air / terrain terlarang
                if (!database.CanBuildAt(objId, _definition.id)) return false;
                if (_definition.becomesTerrainObject != null && !string.IsNullOrEmpty(objId)) return false; // road/trench hanya di sel tanpa terrain object
            }

            if (gameRules != null && !gameRules.CanBuild(_builder.owner, _definition, out _)) return false;
            return true;
        }

        private void Place(Vector2Int cell)
        {
            BuildingView built = mapLoader.SpawnBuildingRuntime(_definition, _builder.owner, cell);
            if (built != null)
            {
                // Memulai membangun memakai 1 aksi. Bangunan baru dimulai dengan HP 1 dan dilanjutkan dengan aksi membangun
                // (klik bangunan itu dengan unit builder di sebelahnya). cost <= 1 = langsung jadi.
                if (_definition.cost > 1) built.BeginConstruction(); // ranjau juga dibangun biasa; langsung jadi hanya lewat special ability (Engineer)
                else if (_definition.becomesTerrainObject != null) built.CompleteIntoTerrainObject(); // cost <= 1: langsung menjadi terrain object
                _builder.actionsRemaining = Mathf.Max(0, _builder.actionsRemaining - 1);
                if (interactionController != null)
                {
                    interactionController.PlayBuilderFx(_builder.transform.position, built.transform.position);
                    interactionController.ClearSelection();
                }
            }
            Cancel();
        }
    }
}