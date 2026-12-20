// UnitInteractionController.cs
// Letakkan di: Assets/Scripts/Map/UnitInteractionController.cs (folder mana pun di luar "Editor")
//
// Pasang di satu GameObject manapun di scene (misal di MapRoot), isi semua field referensi.
// Alur interaksi (klik kiri mouse, lewat Input System baru):
// 1. Klik unit APA SAJA (milik sendiri maupun lawan) -> terpilih. Muncul highlight seleksi
//    (transparan + outline warna tim) di sel unit itu, area gerak putih transparan (selalu
//    ditampilkan untuk unit lawan sebagai info, untuk unit sendiri hanya kalau belum bergerak),
//    dan kotak merah batas terluar jangkauan serang (unit dengan maxAttackRange >= 2).
// 2. Klik sel tujuan yang valid (HANYA untuk unit milik activeOwner) -> muncul preview jalur:
//    titik di tengah (kalau jaraknya > 1 sel) dan panah di sel tujuan menghadap arah datang.
//    Kotak merah jangkauan serang ikut update menunjukkan jangkauan DARI TUJUAN yang di-preview.
// 3. Klik sel tujuan YANG SAMA sekali lagi -> unit pindah ke sana (animasi jalan, durasi tetap).
// 4. Tahan klik kanan + geser mouse -> gambar jalur custom (bisa undo dengan geser mundur).
//    Saat dilepas: kalau valid (cukup speed, tidak lewat unit/building musuh) dipakai apa
//    adanya; kalau tidak valid, fallback ke rute normal hasil pathfinding ke titik yang sama.
// 5. Kalau ada musuh dalam jangkauan serang unit SENDIRI, muncul ikon target transparan di sel
//    musuh itu. Klik ikon itu -> serang lewat CombatExecutor (yang juga memproses balasan
//    serangan / counter attack - lihat header CombatExecutor.cs).
// 6. Klik unit lain (siapa pun pemiliknya) -> langsung pindah pilihan ke situ. Klik unit yang
//    sama lagi, atau klik area kosong yang tidak valid -> batal pilih.
//
// ATURAN PERGERAKAN: unit/building milik OWNER LAIN memblokir total (tidak bisa dilewati sama
// sekali, transit maupun tujuan akhir). Unit/building MILIK SENDIRI bisa dilewati untuk transit,
// tapi tetap tidak bisa dijadikan tujuan akhir (tidak bisa numpuk di satu sel).
//
// SEDERHANA SECARA SENGAJA (simplifikasi, bisa dikembangkan nanti):
// - Jangkauan serang selalu dihitung dari posisi unit SAAT INI atau tujuan yang sedang
//   di-preview (bukan gabungan semua kemungkinan posisi setelah bergerak / "threat range" penuh).
// - Arrow sprite diasumsikan menghadap ATAS secara default lalu dirotasi kode sesuai arah.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Tilemaps;
using MapTools;

namespace Game.Map
{
    public class UnitInteractionController : MonoBehaviour
    {
        [Header("Referensi")]
        public GridMapLoader mapLoader;
        public GameDatabase database;
        public Camera targetCamera;
        [Tooltip("Tilemap khusus untuk highlight area gerak (putih transparan). Buat Tilemap terpisah, jangan pakai BaseTerrain/TerrainObjects.")]
        public Tilemap moveRangeTilemap;
        [Tooltip("Tilemap terpisah untuk menandai SELURUH area jangkauan serang (bukan cuma sel yang ada musuhnya) - hanya dipakai kalau maxAttackRange unit >= 2.")]
        public Tilemap attackRangeTilemap;

        [Header("Animasi Gerak")]
        [Tooltip("Durasi TOTAL animasi jalan unit menuju tujuan, dalam detik - SAMA untuk jarak dekat maupun jauh (lihat catatan di UnitView.MoveAlongPath). Naikkan kalau unit jarak jauh (misal pesawat) terasa terlalu cepat, turunkan kalau terasa lambat.")]
        public float unitMoveDurationSeconds = 1f;

        [Header("Warna & Icon (isi dengan sprite asli; kosong = ikon tidak tampil)")]
        public Color moveRangeColor = new Color(1f, 1f, 1f, 0.35f);
        [Tooltip("Warna kotak batas terluar jangkauan serang maksimal (untuk unit dengan maxAttackRange >= 2).")]
        public Color attackRangeColor = new Color(1f, 0f, 0f, 0.3f);
        [Tooltip("Sprite lingkaran/area transparan di bawah unit terpilih, akan ditinting warna tim. Kosong = lingkaran bawaan.")]
        public Sprite selectionAreaSprite;
        [Tooltip("Sprite outline/ring di sekitar unit terpilih, akan ditinting warna tim. Kosong = ring bawaan.")]
        public Sprite selectionOutlineSprite;
        [Tooltip("Icon titik penanda titik tengah jalur (dipakai kalau jarak tujuan > 1 sel).")]
        public Sprite pathDotSprite;
        [Tooltip("Icon panah, digambar menghadap ATAS secara default - kode akan merotasinya sesuai arah gerak.")]
        public Sprite pathArrowSprite;
        [Tooltip("Icon target serang transparan.")]
        public Sprite attackTargetSprite;

        [Tooltip("Skala icon titik jalur, relatif terhadap 1 sel (1 = sebesar 1 sel penuh). Naikkan kalau sprite custom kamu terlihat kekecilan.")]
        public float dotSizeMultiplier = 0.7f;
        [Tooltip("Skala icon panah jalur, relatif terhadap 1 sel.")]
        public float arrowSizeMultiplier = 1.1f;

        [Header("Ring seleksi unit (elips di tengah-bawah sel)")]
        [Tooltip("Ukuran elips relatif terhadap 1 sel (x = lebar, y = tinggi). Boleh melewati batas sel.")]
        public Vector2 selectionEllipseSize = new Vector2(1.5f, 0.9f);
        [Tooltip("Pergeseran vertikal ring dari tengah sel (negatif = ke bawah), satuan sel.")]
        public float selectionOffsetY = -0.22f;

        [Header("Giliran")]
        [Tooltip("Owner yang sedang gilirannya. Unit dengan owner lain tidak bisa dipilih.")]
        public int activeOwner = 0;

        /// <summary>Dipanggil setiap kali seleksi berubah - unit yang baru terpilih, atau null kalau batal pilih. Dipakai UI (info panel, tombol aksi) supaya tidak perlu polling tiap frame.</summary>
        public event System.Action<UnitView> OnSelectionChanged;
        /// <summary>Building yang sedang dipilih (null kalau tidak ada). Unit dan building tidak pernah terpilih bersamaan.</summary>
        public BuildingView SelectedBuilding { get; private set; }
        public UnitView SelectedUnit => _selectedUnit;
        public event System.Action<BuildingView> OnBuildingSelectionChanged;

        /// <summary>Unit sendiri ini benar-benar punya tempat untuk dituju (belum gerak, punya jatah gerak, ada sel lain yang terjangkau).</summary>
        public bool CanReallyMove(UnitView unit)
        {
            if (unit == null || unit.currentHp <= 0 || unit.supplyLoaded || unit.Definition == null || !unit.CanMoveThisTurn) return false; // unit di dalam bangunan/unit lain ikut dihitung (supply truck yang sengaja di dalam tidak)
            float budget = unit.GetRemainingMoveBudget();
            if (budget <= 0f || mapLoader == null || mapLoader.CurrentMapData == null) return false;
            var start = new Vector2Int(unit.gridX, unit.gridY);
            var reach = MovementRangeCalculator.CalculateReachable(mapLoader.CurrentMapData, database, start, unit.GetCategory(), budget, MakeBlockedByOtherPredicate(unit.owner), unit.Definition.HasFixedStepCost);
            return reach != null && reach.Count > 1;
        }

        /// <summary>Dipanggil UI (mis. klik unit di panel isi) untuk memilih unit tertentu.</summary>
        public void SelectUnitFromUI(UnitView unit)
        {
            if (unit == null) return;
            SelectUnit(unit);
        }

        /// <summary>Dipanggil UI (mis. area keluar garrison) untuk memilih building tertentu.</summary>
        public void SelectBuildingFromUI(BuildingView b)
        {
            if (b == null) return;
            SelectBuilding(b);
        }

        private void SetSelectedBuilding(BuildingView b)
        {
            if (SelectedBuilding == b) return;
            SelectedBuilding = b;
            // Ring seleksi bangunan (sama seperti unit); hanya kalau tidak ada unit terpilih.
            if (_selectedUnit == null)
            {
                if (_selectionAreaInstance != null) Destroy(_selectionAreaInstance);
                if (_selectionOutlineInstance != null) Destroy(_selectionOutlineInstance);
                _selectionAreaInstance = null; _selectionOutlineInstance = null;
                if (b != null && b.currentHp > 0)
                    ShowSelectionHighlightAt(b.gridX, b.gridY, b.owner, b.SpriteRenderer != null ? b.SpriteRenderer.sortingOrder : 5);
            }
            if (_selectedUnit == null) RefreshBuildingAttack();
            OnBuildingSelectionChanged?.Invoke(b);
        }

        // ---------------- Bangunan bersenjata: jangkauan & serangan ----------------
        private void RefreshBuildingAttack()
        {
            foreach (GameObject go in _attackIconInstances) if (go != null) Destroy(go);
            _attackIconInstances.Clear();
            _attackableCells = null;
            if (attackRangeTilemap != null) attackRangeTilemap.ClearAllTiles();
            BuildingView b = SelectedBuilding;
            if (b == null || b.currentHp <= 0 || b.Definition == null || !b.Definition.CanAttack || b.IsUnderConstruction || mapLoader == null || mapLoader.CurrentMapData == null) return;
            bool own = b.owner == activeOwner;
            if (own && b.actionsRemaining <= 0) return;

            PowerProfile pw = b.Definition.power;
            var data = mapLoader.CurrentMapData;
            var from = new Vector2Int(b.gridX, b.gridY);
            HashSet<Vector2Int> range = AttackRangeCalculator.GetAttackableTiles(from, pw.minAttackRange, pw.maxAttackRange, data.mapWidth, data.mapHeight);

            // Batas terluar jangkauan (jarak > 1) ditandai untuk SIAPA PUN yang memilih (informasi), seperti unit.
            if (attackRangeTilemap != null && pw.maxAttackRange >= 2)
            {
                EnsureAttackRangeTile();
                foreach (Vector2Int c in range)
                {
                    if (Mathf.Abs(c.x - from.x) + Mathf.Abs(c.y - from.y) != pw.maxAttackRange) continue;
                    attackRangeTilemap.SetTile(GridMapLoader.DataToCell(c.x, c.y, data.mapHeight), _attackRangeTile);
                }
            }
            if (!own) return;

            _attackableCells = new HashSet<Vector2Int>();
            foreach (Vector2Int cell in range)
            {
                UnitView enemyUnit = VisibleUnitAt(cell, b.owner);
                BuildingView enemyBuilding = enemyUnit == null ? mapLoader.GetBuildingAt(cell) : null;
                if (enemyBuilding != null && enemyBuilding.IsMine) enemyBuilding = null;
                if (enemyBuilding != null && enemyBuilding.Definition != null && enemyBuilding.Definition.IsTownCenter)
                {
                    var tcg = enemyBuilding.GetComponent<GarrisonContainer>();
                    if (tcg == null || tcg.Contents.Count == 0) enemyBuilding = null;
                }
                if (enemyBuilding != null && !enemyBuilding.IsVisibleTo(b.owner)) enemyBuilding = null;
                bool isEnemy = (enemyUnit != null && !GameSession.AreAllies(enemyUnit.owner, b.owner)) ||
                               (enemyBuilding != null && !GameSession.AreAllies(enemyBuilding.owner, b.owner));
                if (!isEnemy) continue;
                _attackableCells.Add(cell);
                _attackIconInstances.Add(CreateIcon("AttackIcon", GetAttackSprite(), mapLoader.GetWorldPosition(cell.x, cell.y, data.mapHeight), 0f, 5, 0.6f));
            }
        }

        private System.Collections.IEnumerator BuildingAttackRoutine(BuildingView b, Vector2Int targetCell)
        {
            _attackBusy = true;
            WeaponDefinition w = b.Definition.power.weapon;
            if (b.Definition.faceTargetOnAttack && targetCell.x != b.gridX) b.SpriteRenderer.flipX = !(targetCell.x > b.gridX); // opsional per BuildingDefinition; default: tidak berubah hadap
            if (w != null && w.fireSound != null) AudioManager.PlaySfx(w.fireSound, w.fireVolume);
            Vector3 from = b.transform.position;
            // Hasil (kena/meleset) dilempar SEBELUM animasi: animasi menuju sel dampak sebenarnya.
            CombatExecutor.ShotPlan plan = CombatExecutor.PlanShot(mapLoader, b.Definition.power, 0f, targetCell);
            Vector3 to = CombatExecutor.WorldOfCell(mapLoader, plan != null ? plan.ImpactCell : targetCell);
            float lead = w != null && w.fireSound != null ? w.fireLeadSeconds : 0f;
            yield return AttackAnimator.PlayShot(mapLoader, null, from, to, w != null ? w.visual : null, lead, () =>
            {
                if (b == null || b.currentHp <= 0) return;
                CombatExecutor.ExecuteBuildingAttack(mapLoader, b, targetCell, plan);
                if (SelectedBuilding == b && _selectedUnit == null) RefreshBuildingAttack();
            });
            _attackBusy = false;
        }

        private void SelectBuilding(BuildingView b)
        {
            bool changed = b != null && SelectedBuilding != b && b.owner == activeOwner;
            Deselect();
            if (changed) GameAudioSettings.PlaySelect(b.Definition);
            SetSelectedBuilding(b);
        }

        /// <summary>Cari container tujuan "masuk" di sel ini untuk unit terpilih (unit pembawa / building milik sendiri yang masih muat).</summary>
        private GarrisonContainer GetLoadTarget(Vector2Int cell)
        {
            if (_selectedUnit == null || _selectedUnit.owner != activeOwner) return null;

            UnitView carrierUnit = mapLoader.GetUnitAt(cell);
            if (carrierUnit != null)
            {
                var c = carrierUnit.Definition != null && carrierUnit.Definition.garrisonCapacity > 0
                    ? GarrisonContainer.GetOrCreate(carrierUnit.gameObject)
                    : carrierUnit.GetComponent<GarrisonContainer>();
                if (c != null && carrierUnit != _selectedUnit && c.CanReceive(_selectedUnit, out _)) return c; // CanReceive: unit yang sudah di dalam wadah lain boleh pindah langsung
                return null;
            }
            BuildingView b = mapLoader.GetBuildingAt(cell);
            if (b != null && !BuildingPassable(b, _selectedUnit))
            {
                var c = GarrisonContainer.GetOrCreate(b.gameObject);
                if (c != null && c.CanReceive(_selectedUnit, out _)) return c;
            }
            return null;
        }

        /// <summary>
        /// Membangun / memperbaiki bangunan sendiri yang bersebelahan dengan unit terpilih (1 aksi).
        /// Konstruksi: HP + daya buat (repairPower) x construct affinity. Perbaikan (bangunan selesai & rusak): daya buat x mend affinity.
        /// </summary>
        private bool TryBuilderAction(Vector2Int cell)
        {
            UnitView u = _selectedUnit;
            if (u == null || u.owner != activeOwner || !u.CanActFromInside || u.actionsRemaining <= 0 || u.Definition == null || u.Definition.repairPower <= 0) return false;
            if (Mathf.Abs(cell.x - u.gridX) + Mathf.Abs(cell.y - u.gridY) != 1) return false;
            Vector3 fxFrom = u.transform.position;

            // Perbaiki unit sendiri non-infanteri: HP pulih = daya buat x mend affinity target / 100 (minimal 1).
            UnitView targetUnit = mapLoader.GetUnitAt(cell);
            if (targetUnit != null)
            {
                if (!IsBuildTarget(u, cell)) return false;
                int heal = Mathf.Max(1, Mathf.RoundToInt(u.Definition.repairPower * targetUnit.Definition.mendAffinityPercent / 100f));
                int healed = targetUnit.Heal(heal);
                int cleared = targetUnit.ClearRepairableStatuses(); // immobilize / mobility kill hilang saat diperbaiki
                if (healed <= 0 && cleared <= 0) return false;
                u.actionsRemaining = Mathf.Max(0, u.actionsRemaining - 1);
                PlayBuilderFx(fxFrom, targetUnit.transform.position);
                if (healed > 0) DamagePopup.Spawn(targetUnit.transform.position, healed, DamagePopup.HealColor);
                else DamagePopup.SpawnText(targetUnit.transform.position, "Repaired", DamagePopup.HealColor);
                RefreshAttackIcons();
                ShowAttackRangeHighlight();
                OnSelectionChanged?.Invoke(u);
                return true;
            }

            BuildingView b = mapLoader.GetBuildingAt(cell);
            if (b == null) return false;
            if (b.owner != u.owner || b.Definition == null || b.currentHp <= 0) return false;
            if (b.IsMine && !b.IsUnderConstruction) return false; // ranjau jadi tidak diperbaiki; yang masih dibangun boleh dilanjutkan

            int gained;
            if (b.IsUnderConstruction) gained = b.AddConstruction(u.Definition.repairPower);
            else if (b.currentHp < b.Definition.maxHp || b.burningStacks > 0) gained = b.RepairBy(u.Definition.repairPower);
            else return false;

            u.actionsRemaining = Mathf.Max(0, u.actionsRemaining - 1);
            PlayBuilderFx(fxFrom, b.transform.position);
            DamagePopup.Spawn(b.transform.position, gained, DamagePopup.HealColor);
            RefreshAttackIcons();
            ShowAttackRangeHighlight();
            OnSelectionChanged?.Invoke(u); // segarkan panel/tombol yang bergantung pada jatah aksi
            return true;
        }

        [Header("Animasi membangun")]
        [Tooltip("Sprite (icon palu) yang terbang dari builder ke sel yang dibangun / diperbaiki. Kosong = pakai Build Target Sprite.")]
        public Sprite builderFxSprite;
        [Min(0f)] public float builderFxSize = 0.5f;
        [Tooltip("Waktu terbang (detik), sama untuk jarak berapa pun - sama seperti icon ability. Default 1 detik.")]
        [Min(0.1f)] public float builderFxSeconds = 1f;
        [Tooltip("Centang untuk kecepatan tetap (sel per detik) menggantikan waktu tetap.")]
        public bool builderFxConstantSpeed = false;
        [Min(0.5f)] public float builderFxSpeed = 8f;

        /// <summary>Icon palu terbang dari builder ke target (dipanggil saat memulai / melanjutkan membangun / memperbaiki).</summary>
        public void PlayBuilderFx(Vector3 from, Vector3 to)
        {
            Sprite sp = builderFxSprite != null ? builderFxSprite : buildTargetSprite;
            if (sp == null || mapLoader == null) return;
            AttackAnimator.Run(AttackAnimator.Fly(mapLoader, new[] { sp }, 1f, from, to, builderFxSize, builderFxSpeed, false, 0f, false, 0f, null, builderFxConstantSpeed ? 0f : builderFxSeconds));
        }

        /// <summary>Kalau ada unit yang sedang "mengintip" di depan bangunan ini (baru jadi / dipilih lewat slot), klik bangunan langsung memilih unit itu.</summary>
        private bool TrySelectPeekingUnit(BuildingView b)
        {
            var c = b != null ? b.GetComponent<GarrisonContainer>() : null;
            UnitView peek = c != null ? UnitView.GetPeekingIn(c) : null;
            if (peek == null || peek == _selectedUnit) return false;
            SelectUnit(peek);
            return true;
        }

        private bool IsValidDestinationCell(Vector2Int cell)
        {
            if (IsCellOccupied(cell) && GetLoadTarget(cell) == null) return false;
            // Titik yang tidak terlihat (kabut) tidak boleh jadi tujuan gerak pemain manusia.
            if (!IsBotOwner(activeOwner) && !FogOfWar.CanSeeCell(activeOwner, cell)) return false;
            return true;
        }

        private static bool IsBotOwner(int owner)
        {
            SessionData s = GameSession.Current;
            return s != null && s.players != null && owner >= 0 && owner < s.players.Count && s.players[owner] != null && s.players[owner].isBot;
        }

        private UnitView _selectedUnit;
        private Dictionary<Vector2Int, float> _reachableCells;
        private Dictionary<Vector2Int, Vector2Int> _cameFrom;
        private HashSet<Vector2Int> _attackableCells;
        private Vector2Int? _pendingDestination;

        private TileBase _moveRangeTile;
        private TileBase _attackRangeTile;
        private GameObject _selectionAreaInstance;
        private GameObject _selectionOutlineInstance;
        private readonly List<GameObject> _pathPreviewInstances = new List<GameObject>();
        private readonly List<GameObject> _attackIconInstances = new List<GameObject>();

        private void Update()
        {
            if (Mouse.current == null || targetCamera == null) return;
            if (mapLoader == null || mapLoader.CurrentMapData == null) return;

            if (BuildPlacementController.IsPlacing) { _pressValid = false; _boxActive = false; return; } // mode memilih lokasi bangunan memakai klik sendiri
            if (WaypointController.IsPlacing || WaypointController.ConsumedFrame == Time.frameCount) { _pressValid = false; _boxActive = false; return; } // mode pasang waypoint / klik sudah dipakai waypoint

            HandleRightClickDrag();

            // Klik kiri: tekan + lepas tanpa geser = klik biasa (diproses saat lepas); tekan + geser = kotak pilih banyak unit.
            if (Mouse.current.leftButton.wasPressedThisFrame)
            {
                _pressValid = false; _boxActive = false;
                if (BottomPanelUI.ClickConsumedFrame == Time.frameCount) return; // klik sudah dipakai slot garrison
                if (IsPointerOverUI()) return; // klik tombol/panel UI jangan tembus ke map
                _pressValid = true;
                _pressPos = Mouse.current.position.ReadValue();
                _pressCell = GetCellUnderMouse();
                return;
            }
            if (!_pressValid) return;

            Vector2 mp = Mouse.current.position.ReadValue();
            if (Mouse.current.leftButton.isPressed)
            {
                if (!_boxActive && (mp - _pressPos).sqrMagnitude > BOX_DRAG_THRESHOLD * BOX_DRAG_THRESHOLD) _boxActive = true;
                return;
            }
            if (!Mouse.current.leftButton.wasReleasedThisFrame) { _pressValid = false; _boxActive = false; return; }

            _pressValid = false;
            if (_boxActive) { _boxActive = false; FinishBoxSelect(_pressPos, mp); return; }

            if (!_pressCell.HasValue)
            {
                Deselect();
                return;
            }

            HandleClick(_pressCell.Value);
        }

        // ---------------- Pilih banyak (kotak seret) ----------------
        private const float BOX_DRAG_THRESHOLD = 12f;
        private bool _pressValid, _boxActive;
        private Vector2 _pressPos;
        private Vector2Int? _pressCell;
        private readonly List<UnitView> _multiUnits = new List<UnitView>();
        private readonly List<BuildingView> _multiBuildings = new List<BuildingView>();
        private readonly List<GameObject> _multiMarks = new List<GameObject>();
        private static Texture2D s_boxTex;

        public bool IsMultiSelect => _multiUnits.Count + _multiBuildings.Count > 1;
        public IReadOnlyList<UnitView> MultiUnits => _multiUnits;
        public IReadOnlyList<BuildingView> MultiBuildings => _multiBuildings;
        public event System.Action OnMultiSelectionChanged;

        private void FinishBoxSelect(Vector2 a, Vector2 b)
        {
            Rect r = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            var units = new List<UnitView>();
            var buildings = new List<BuildingView>();
            foreach (UnitView u in mapLoader.GetAllUnits())
            {
                if (u == null || u.owner != activeOwner || u.currentHp <= 0 || u.IsGarrisoned) continue;
                if (r.Contains(targetCamera.WorldToScreenPoint(u.transform.position))) units.Add(u);
            }
            foreach (BuildingView bd in mapLoader.GetAllBuildings())
            {
                if (bd == null || bd.owner != activeOwner || bd.currentHp <= 0) continue;
                if (r.Contains(targetCamera.WorldToScreenPoint(bd.transform.position))) buildings.Add(bd);
            }

            Deselect();
            int total = units.Count + buildings.Count;
            if (total == 0) return;
            if (total == 1)
            {
                if (units.Count == 1) SelectUnit(units[0]); else SelectBuilding(buildings[0]);
                return;
            }
            _multiUnits.AddRange(units);
            _multiBuildings.AddRange(buildings);
            Color col = database != null ? database.GetTeamColor(activeOwner) : Color.white;
            foreach (UnitView u in units) AddMultiMark(u.transform.position + new Vector3(0f, selectionOffsetY * (mapLoader.grid != null ? mapLoader.grid.cellSize.y : 1f), 0f), u.SpriteRenderer != null ? u.SpriteRenderer.sortingOrder : 5, col);
            foreach (BuildingView bd in buildings) AddMultiMark(bd.transform.position, 4, col);
            OnMultiSelectionChanged?.Invoke();
        }

        // Multi-select: klik unit/bangunan milik sendiri = tambah ke pilihan, atau keluarkan kalau sudah terpilih.
        private bool TryToggleMulti(Vector2Int cell)
        {
            UnitView u = mapLoader.GetUnitAt(cell);
            BuildingView b = u == null ? mapLoader.GetBuildingAt(cell) : null;
            bool ownUnit = u != null && u.owner == activeOwner && u.currentHp > 0 && !u.IsGarrisoned;
            bool ownBuilding = b != null && b.owner == activeOwner && b.currentHp > 0 && (!b.IsMine || b.IsVisibleTo(activeOwner));
            if (!ownUnit && !ownBuilding) return false;

            if (ownUnit) { if (!_multiUnits.Remove(u)) _multiUnits.Add(u); }
            else { if (!_multiBuildings.Remove(b)) _multiBuildings.Add(b); }

            int total = _multiUnits.Count + _multiBuildings.Count;
            if (total <= 1)
            {
                UnitView su = _multiUnits.Count == 1 ? _multiUnits[0] : null;
                BuildingView sb = _multiBuildings.Count == 1 ? _multiBuildings[0] : null;
                Deselect();
                if (su != null) SelectUnit(su); else if (sb != null) SelectBuilding(sb);
                return true;
            }
            RebuildMultiMarks();
            OnMultiSelectionChanged?.Invoke();
            return true;
        }

        private void RebuildMultiMarks()
        {
            foreach (GameObject g in _multiMarks) if (g != null) Destroy(g);
            _multiMarks.Clear();
            Color col = database != null ? database.GetTeamColor(activeOwner) : Color.white;
            float oy = selectionOffsetY * (mapLoader.grid != null ? mapLoader.grid.cellSize.y : 1f);
            foreach (UnitView u in _multiUnits) AddMultiMark(u.transform.position + new Vector3(0f, oy, 0f), u.SpriteRenderer != null ? u.SpriteRenderer.sortingOrder : 5, col);
            foreach (BuildingView bd in _multiBuildings) AddMultiMark(bd.transform.position, 4, col);
        }

        private void AddMultiMark(Vector3 pos, int unitOrder, Color col)
        {
            GameObject go = CreateIcon("MultiMark", GetOutlineSprite(), pos, 0f, Mathf.Max(1, unitOrder - 1), 0.95f);
            StretchToEllipse(go, 0.95f);
            go.GetComponent<SpriteRenderer>().color = col;
            _multiMarks.Add(go);
        }

        private void ClearMulti()
        {
            bool had = _multiUnits.Count + _multiBuildings.Count > 0;
            foreach (GameObject g in _multiMarks) if (g != null) Destroy(g);
            _multiMarks.Clear(); _multiUnits.Clear(); _multiBuildings.Clear();
            if (had) OnMultiSelectionChanged?.Invoke();
        }

        private void LateUpdate()
        {
            // Tanda seleksi mengikuti unit yang bergerak.
            if (_multiMarks.Count == 0) return;
            float oy = selectionOffsetY * (mapLoader != null && mapLoader.grid != null ? mapLoader.grid.cellSize.y : 1f);
            int i = 0;
            foreach (UnitView u in _multiUnits) { if (i < _multiMarks.Count && _multiMarks[i] != null && u != null) _multiMarks[i].transform.position = u.transform.position + new Vector3(0f, oy, 0f); i++; }
        }

        private void OnGUI()
        {
            if (!_boxActive || Mouse.current == null) return;
            if (s_boxTex == null) { s_boxTex = new Texture2D(1, 1); s_boxTex.SetPixel(0, 0, Color.white); s_boxTex.Apply(); }
            Vector2 m = Mouse.current.position.ReadValue();
            float x = Mathf.Min(_pressPos.x, m.x), w = Mathf.Abs(m.x - _pressPos.x);
            float yTop = Screen.height - Mathf.Max(_pressPos.y, m.y), h = Mathf.Abs(m.y - _pressPos.y);
            Color old = GUI.color;
            GUI.color = new Color(0.4f, 0.8f, 1f, 0.18f); GUI.DrawTexture(new Rect(x, yTop, w, h), s_boxTex);
            GUI.color = new Color(0.4f, 0.8f, 1f, 0.9f);
            GUI.DrawTexture(new Rect(x, yTop, w, 1.5f), s_boxTex); GUI.DrawTexture(new Rect(x, yTop + h - 1.5f, w, 1.5f), s_boxTex);
            GUI.DrawTexture(new Rect(x, yTop, 1.5f, h), s_boxTex); GUI.DrawTexture(new Rect(x + w - 1.5f, yTop, 1.5f, h), s_boxTex);
            GUI.color = old;
        }

        /// <summary>
        /// Delegate blocking berbasis pemilik untuk MovementRangeCalculator: sel yang ditempati
        /// unit ATAU building milik owner LAIN tidak bisa dilewati sama sekali (transit maupun
        /// tujuan akhir); sel milik ownerId sendiri tetap bisa dilewati untuk transit.
        /// </summary>
        /// <summary>
        /// Sel bangunan ini boleh ditempati/dilewati unit tsb? Ranjau & jembatan: semua unit. Hedgehog (infantryOnlyPassable): hanya INFANTERI sendiri/sekutu;
        /// musuh hanya bisa lewat kalau unit itu bisa capture dan hedgehog-nya bisa direbut (diatur terpisah lewat CanCaptureByEntering).
        /// </summary>
        private static bool BuildingPassable(BuildingView b, UnitView u)
        {
            if (b == null || b.Definition == null) return true;
            if (b.IsWalkable) return true;
            if (b.Definition.infantryOnlyPassable && u != null && u.Definition != null && u.Definition.category == UnitCategory.Infantry && GameSession.AreAllies(b.owner, u.owner)) return true;
            return false;
        }

        private UnitCategory SelectedCategory() => _selectedUnit != null && _selectedUnit.Definition != null ? _selectedUnit.Definition.category : UnitCategory.Infantry;

        /// <summary>Bangunan ini bisa direbut dengan MEMASUKINYA oleh unit ini (tag Can Capture Buildings; bangunan musuh/netral, selesai, hidup, kosong). Non-infanteri: hanya bangunan yang bisa ditempati (TC).</summary>
        private static bool CanCaptureByEntering(BuildingView b, UnitView u)
        {
            if (b == null || u == null || u.Definition == null || !u.Definition.canCaptureBuildings) return false;
            if (b.currentHp <= 0 || b.IsUnderConstruction || !b.IsCapturable || GameSession.AreAllies(b.owner, u.owner)) return false;
            // Kendaraan (non-infanteri) yang bisa capture hanya bisa merebut bangunan yang aslinya bisa DITEMPATI (mis. TC) - bukan hedgehog, jembatan, dll.
            if (u.Definition.category != UnitCategory.Infantry && (b.Definition == null || b.Definition.garrisonCapacity <= 0 || !CargoRules.Allows(b.Definition.cargoRule, u.Definition))) return false;
            var gc = b.GetComponent<GarrisonContainer>();
            return gc == null || gc.Contents.Count == 0;
        }

        private System.Func<Vector2Int, bool> MakeBlockedByOtherPredicate(int ownerId)
        {
            return cell =>
            {
                UnitView occupantUnit = mapLoader.GetUnitAt(cell);
                if (occupantUnit != null && occupantUnit.owner != ownerId) return true;

                BuildingView occupantBuilding = mapLoader.GetBuildingAt(cell);
                if (occupantBuilding != null && !(_selectedUnit != null && _selectedUnit.owner == ownerId && CanCaptureByEntering(occupantBuilding, _selectedUnit)) && !BuildingPassable(occupantBuilding, _selectedUnit) && occupantBuilding.owner != ownerId) return true; // bangunan sendiri (termasuk hedgehog) bisa dilewati unit sendiri // ranjau tidak menghalangi (justru memicu)

                return false;
            };
        }

        /// <summary>Sel ini ditempati unit ATAU building, siapa pun pemiliknya - dipakai untuk cek "boleh jadi tujuan akhir gerak", beda dari MakeBlockedByOtherPredicate yang cuma soal transit.</summary>
        // Tiba di bangunan musuh/netral: direbut otomatis (tanpa aksi), lalu unit masuk ke dalamnya bila bisa.
        private bool CompleteCapture(UnitView unit, BuildingView target)
        {
            if (unit == null || target == null || unit.currentHp <= 0 || !CanCaptureByEntering(target, unit)) return false;
            target.Capture(unit.owner);
            GameAudioSettings.PlayCapture();
            var gc = target.GetComponent<GarrisonContainer>();
            if (gc != null && gc.TryLoad(unit)) { if (_selectedUnit == unit) Deselect(); return true; }
            if (_selectedUnit == unit) { RefreshAttackIcons(); ShowAttackRangeHighlight(); }
            return true;
        }

        private bool IsCellOccupied(Vector2Int cell)
        {
            BuildingView b = mapLoader.GetBuildingAt(cell);
            // Ranjau SENDIRI dilewati seperti unit sendiri: boleh transit, tidak boleh jadi tujuan akhir. Ranjau musuh memicu; jembatan tidak menempati.
            bool ownMine = b != null && b.IsMine && _selectedUnit != null && b.owner == _selectedUnit.owner && b.currentHp > 0;
            bool capturable = b != null && CanCaptureByEntering(b, _selectedUnit);
            return mapLoader.GetUnitAt(cell) != null || (b != null && !capturable && !BuildingPassable(b, _selectedUnit)) || ownMine; // ranjau/jembatan bisa diinjak/dilewati siapa pun
        }

        private Vector2Int? GetCellUnderMouse()
        {
            Vector2 screenPos = Mouse.current.position.ReadValue();
            float zDistance = Mathf.Abs(targetCamera.transform.position.z);
            Vector3 worldPos = targetCamera.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, zDistance));
            return mapLoader.WorldToDataCell(worldPos);
        }

        private void HandleClick(Vector2Int cell)
        {
            if (_attackBusy) return;
            if (IsMultiSelect && TryToggleMulti(cell)) return;
            ClearMulti();
            // 1. Belum ada unit terpilih -> pilih unit APA SAJA di sel ini (termasuk milik lawan,
            // untuk sekadar lihat jangkauan geraknya - lihat SelectUnit soal batasannya).
            if (_selectedUnit == null && SelectedBuilding != null && SelectedBuilding.owner == activeOwner && _attackableCells != null && _attackableCells.Contains(cell))
            {
                StartCoroutine(BuildingAttackRoutine(SelectedBuilding, cell));
                return;
            }
            if (_selectedUnit == null)
            {
                UnitView unit = VisibleUnitAt(cell, activeOwner);
                if (unit != null)
                {
                    SelectUnit(unit);
                    return;
                }
                BuildingView clickedBuilding = mapLoader.GetBuildingAt(cell);
                if (clickedBuilding != null && !clickedBuilding.IsVisibleTo(activeOwner)) clickedBuilding = null; // ranjau tersembunyi tidak bisa dipilih
                if (clickedBuilding != null && TrySelectPeekingUnit(clickedBuilding)) return;
                if (clickedBuilding != null) SelectBuilding(clickedBuilding);
                else SetSelectedBuilding(null);
                return;
            }

            Vector2Int selfCell = new Vector2Int(_selectedUnit.gridX, _selectedUnit.gridY);

            bool abilityWasActive = false; // klik yang membatalkan mode ability tidak boleh langsung menjadi serangan biasa (ikon serang tidak sedang tampil)
            // 1b. Mode target special ability: klik sel target valid = pakai ability; klik di tempat lain = batal (lalu klik diproses biasa).
            if (_activeAbility != null)
            {
                if (_abilityCells != null && _abilityCells.Contains(cell))
                {
                    if (_abilityUsable) TryUseAbility(cell); // mode preview (tidak bisa dipakai / unit lawan): klik target tidak berefek
                    return;
                }
                CancelAbilityTargeting();
                abilityWasActive = true;
            }

            // 2. Klik ikon target serang (musuh dalam jangkauan) -> serang. Hanya kalau ikon serang memang sedang tampil.
            if (!abilityWasActive && _attackableCells != null && _attackableCells.Contains(cell))
            {
                TryAttack(cell);
                return;
            }

            // 2b. Builder di sebelah bangunan sendiri yang butuh dibangun / diperbaiki: klik bangunan itu = 1 aksi membangun / memperbaiki.
            if (TryBuilderAction(cell)) return;

            // 3. Klik unit LAIN (siapa pun pemiliknya, termasuk lawan) -> langsung pindah
            // pilihan ke situ (1 klik, tidak perlu deselect dulu). Dicek SEBELUM logika tujuan
            // gerak, supaya urutannya tidak bisa ambigu/tertahan gara-gara interaksi kondisi lain.
            UnitView otherUnit = VisibleUnitAt(cell, activeOwner);
            // Pengecualian: unit/pembawa milik sendiri yang bisa ditempati (masih muat) dan terjangkau = TUJUAN gerak "masuk", bukan ganti pilihan.
            bool isLoadDestination = otherUnit != null && otherUnit != _selectedUnit
                && _selectedUnit.owner == activeOwner && _selectedUnit.CanMoveThisTurn
                && _reachableCells != null && _reachableCells.ContainsKey(cell) && GetLoadTarget(cell) != null;
            if (otherUnit != null && otherUnit != _selectedUnit && !isLoadDestination)
            {
                SelectUnit(otherUnit);
                return;
            }

            // 4. Klik sel tujuan gerak yang valid - HANYA untuk unit milik pemain aktif. Unit
            // lawan yang sedang dipilih (untuk sekadar dilihat jangkauannya) tidak bisa digerakkan
            // dari sini sama sekali, tentunya.
            if (_selectedUnit.owner == activeOwner && _selectedUnit.CanMoveThisTurn && _reachableCells != null && cell != selfCell && _reachableCells.ContainsKey(cell)
                && IsValidDestinationCell(cell))
            {
                if (_pendingDestination.HasValue && _pendingDestination.Value == cell)
                {
                    ConfirmMove(cell);
                }
                else
                {
                    ShowPathPreview(cell);
                }
                return;
            }

            // 4b. Klik building (bukan tujuan gerak / target serang) -> pilih building itu.
            BuildingView otherBuilding = mapLoader.GetBuildingAt(cell);
            if (otherBuilding != null)
            {
                if (TrySelectPeekingUnit(otherBuilding)) return;
                SelectBuilding(otherBuilding);
                return;
            }

            // 5. Klik unit yang sama (dan tidak sedang preview jalur) -> batal pilih.
            // 6. Klik di tempat lain yang tidak valid -> batal pilih juga.
            Deselect();
        }

        // --------------------------------------------------------------
        // Seleksi
        // --------------------------------------------------------------

        /// <summary>Unit di sel itu kalau terlihat oleh viewer (unit stealth lawan yang tersembunyi dianggap tidak ada).</summary>
        private UnitView VisibleUnitAt(Vector2Int cell, int viewer)
        {
            UnitView u = mapLoader.GetUnitAt(cell);
            return u != null && u.IsVisibleTo(viewer) ? u : null;
        }

        private void SelectUnit(UnitView unit)
        {
            if (unit != null && _selectedUnit != unit && unit.owner == activeOwner) GameAudioSettings.PlaySelect(unit.Definition);
            ClearMulti();
            ClearAbilityTargeting();
            SetSelectedBuilding(null);
            ClearAllVisuals();
            UnitView.ClearPeeksExcept(unit);           // unit lain yang tadi mengintip disembunyikan lagi
            if (unit.IsGarrisoned) unit.SetPeek(true); // unit di dalam garrison yang dipilih tampil di depan pembawanya
            _selectedUnit = unit;
            _pendingDestination = null;

            ShowSelectionHighlight(unit);

            bool isOwnUnit = unit.owner == activeOwner;

            // Untuk unit SENDIRI: box gerak cuma muncul kalau BELUM bergerak giliran ini (begitu
            // sudah gerak, jatah gerak giliran ini habis - tidak relevan ditampilkan lagi).
            // Untuk unit LAWAN (dipilih sekadar buat dilihat): box gerak SELALU ditampilkan
            // (jangkauan penuhnya), TIDAK peduli status hasMovedThisTurn mereka - itu status
            // giliran MEREKA sendiri, bukan urusan yang sedang melihat. Box gerak cuma benar-benar
            // tidak muncul kalau unit itu memang tidak punya speed sama sekali.
            float moveBudget = isOwnUnit ? unit.GetRemainingMoveBudget() : unit.GetEffectiveSpeed();
            bool canShowMoveRange = unit.Definition != null && moveBudget > 0f && (!isOwnUnit || unit.CanMoveThisTurn);

            if (canShowMoveRange)
            {
                _reachableCells = MovementRangeCalculator.CalculateReachableWithPath(
                    mapLoader.CurrentMapData, database, new Vector2Int(unit.gridX, unit.gridY), unit.GetCategory(), moveBudget,
                    out _cameFrom, MakeBlockedByOtherPredicate(unit.owner), unit.Definition.HasFixedStepCost);
                ShowMoveRangeHighlight();
            }
            else
            {
                _reachableCells = null;
                _cameFrom = null;
            }

            // Icon serang (interaktif, klik buat menyerang) HANYA untuk unit sendiri - tidak masuk
            // akal menyerang pakai unit lawan. Kotak merah jangkauan serang (murni informasi)
            // ditampilkan untuk SIAPA PUN yang dipilih, termasuk unit lawan, supaya bisa menilai
            // seberapa jauh ancaman mereka.
            if (isOwnUnit)
            {
                RefreshAttackIcons();
            }
            else
            {
                foreach (GameObject go in _attackIconInstances) if (go != null) Destroy(go);
                _attackIconInstances.Clear();
                _attackableCells = null;
            }
            ShowAttackRangeHighlight();
            OnSelectionChanged?.Invoke(unit);
        }

        private void Deselect()
        {
            ClearMulti();
            ClearAbilityTargeting();
            UnitView.ClearPeeksExcept(null);
            _selectedUnit = null;
            _reachableCells = null;
            _attackableCells = null;
            _pendingDestination = null;
            _activeCustomPath = null;
            _customPathDraft = null;
            ClearAllVisuals();
            SetSelectedBuilding(null);
            OnSelectionChanged?.Invoke(null);
        }

        /// <summary>Wrapper publik untuk Deselect(), dipanggil TurnManager saat giliran berpindah supaya seleksi unit dari pemain sebelumnya tidak nyangkut ke giliran berikutnya.</summary>
        public void ClearSelection() => Deselect();

        private void ClearAllVisuals()
        {
            if (moveRangeTilemap != null) moveRangeTilemap.ClearAllTiles();
            if (attackRangeTilemap != null) attackRangeTilemap.ClearAllTiles();
            if (_overlayTilemap != null) _overlayTilemap.ClearAllTiles();

            if (_selectionAreaInstance != null) Destroy(_selectionAreaInstance);
            if (_selectionOutlineInstance != null) Destroy(_selectionOutlineInstance);
            _selectionAreaInstance = null;
            _selectionOutlineInstance = null;

            foreach (GameObject go in _pathPreviewInstances) if (go != null) Destroy(go);
            _pathPreviewInstances.Clear();

            foreach (GameObject go in _attackIconInstances) if (go != null) Destroy(go);
            _attackIconInstances.Clear();
        }

        private void ShowSelectionHighlight(UnitView unit)
        {
            ShowSelectionHighlightAt(unit.gridX, unit.gridY, unit.owner, unit.SpriteRenderer != null ? unit.SpriteRenderer.sortingOrder : 5);
        }

        private void ShowSelectionHighlightAt(int gx, int gy, int owner, int unitOrder)
        {
            Color teamColor = database != null ? database.GetTeamColor(owner) : Color.white;
            Vector3 pos = mapLoader.GetWorldPosition(gx, gy, mapLoader.CurrentMapData.mapHeight);

            pos += new Vector3(0f, selectionOffsetY * (mapLoader.grid != null ? mapLoader.grid.cellSize.y : 1f), 0f);
            // Ring digambar DI BELAKANG sprite unit terpilih (urutan render relatif terhadap unit itu).
            int areaOrder = Mathf.Max(1, unitOrder - 2);
            int outlineOrder = Mathf.Max(1, unitOrder - 1);
            _selectionAreaInstance = CreateIcon("SelectionArea", GetAreaSprite(), pos, 0f, areaOrder, 0.9f);
            StretchToEllipse(_selectionAreaInstance, 0.9f);
            SpriteRenderer areaSr = _selectionAreaInstance.GetComponent<SpriteRenderer>();
            Color fillColor = teamColor;
            fillColor.a = 0.35f; // area transparan
            areaSr.color = fillColor;

            _selectionOutlineInstance = CreateIcon("SelectionOutline", GetOutlineSprite(), pos, 0f, outlineOrder, 0.95f);
            StretchToEllipse(_selectionOutlineInstance, 0.95f);
            _selectionOutlineInstance.GetComponent<SpriteRenderer>().color = teamColor;
        }

        // --------------------------------------------------------------
        // Area gerak
        // --------------------------------------------------------------

        private void ShowMoveRangeHighlight()
        {
            if (moveRangeTilemap == null || _reachableCells == null) return;
            EnsureMoveRangeTile();

            Vector2Int selfCell = new Vector2Int(_selectedUnit.gridX, _selectedUnit.gridY);
            foreach (Vector2Int cell in _reachableCells.Keys)
            {
                if (cell == selfCell) continue;
                if (!IsValidDestinationCell(cell)) continue; // sudah ditempati (unit/building) dan bukan tempat masuk, bukan tujuan valid

                Vector3Int tilemapCell = GridMapLoader.DataToCell(cell.x, cell.y, mapLoader.CurrentMapData.mapHeight);
                moveRangeTilemap.SetTile(tilemapCell, _moveRangeTile);
            }
        }

        private void EnsureMoveRangeTile()
        {
            if (_moveRangeTile != null) return;

            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            Color32 c = moveRangeColor;
            var pixels = new Color32[16];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = c;
            texture.SetPixels32(pixels);
            texture.Apply();

            var sprite = Sprite.Create(texture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4);
            var tile = ScriptableObject.CreateInstance<Tile>();
            tile.sprite = sprite;

            Vector3 cellSize = mapLoader.grid != null ? mapLoader.grid.cellSize : Vector3.one;
            tile.transform = Matrix4x4.Scale(cellSize);
            _moveRangeTile = tile;
        }

        /// <summary>
        /// Kotak MERAH yang menandai BATAS TERLUAR jangkauan serang maksimal saja (sel-sel yang
        /// jaraknya persis maxAttackRange - bagian dalamnya tidak ditandai, dan bukan cuma sel
        /// yang kebetulan ada musuhnya seperti icon target di RefreshAttackIcons) - untuk unit
        /// dengan maxAttackRange >= 2. Ditampilkan untuk SIAPA PUN yang dipilih (termasuk unit
        /// lawan, sekadar informasi jangkauan ancaman), bukan cuma unit sendiri.
        /// overridePosition dipakai saat preview jalur gerak (lihat ShowPathPreview / drag custom
        /// path) - supaya kotak menunjukkan jangkauan DARI TUJUAN yang sedang di-preview, bukan
        /// dari posisi unit saat ini, sesuai "ditandai baik ketika di tempat maupun mau bergerak".
        /// </summary>
        private void ShowAttackRangeHighlight(Vector2Int? overridePosition = null)
        {
            RefreshRangeOverlays(overridePosition);
            if (attackRangeTilemap == null) return;
            attackRangeTilemap.ClearAllTiles();

            if (_selectedUnit == null || _selectedUnit.Definition == null) return;

            bool isOwnUnit = _selectedUnit.owner == activeOwner;
            if (isOwnUnit && _selectedUnit.actionsRemaining <= 0) return; // sudah habis jatah serang giliran ini - jangan tampilkan lagi

            UnitDefinition def = _selectedUnit.Definition;
            if (def.power.maxAttackRange < 2) return;

            EnsureAttackRangeTile();

            var data = mapLoader.CurrentMapData;
            Vector2Int fromCell = overridePosition ?? new Vector2Int(_selectedUnit.gridX, _selectedUnit.gridY);
            HashSet<Vector2Int> fullRange = AttackRangeCalculator.GetAttackableTiles(
                fromCell, def.power.minAttackRange, def.power.maxAttackRange, data.mapWidth, data.mapHeight);

            foreach (Vector2Int cell in fullRange)
            {
                // Hanya batas TERLUAR (jarak Manhattan persis = maxAttackRange) - bagian dalam
                // sengaja tidak ditandai supaya layar tidak penuh warna merah.
                int distance = Mathf.Abs(cell.x - fromCell.x) + Mathf.Abs(cell.y - fromCell.y);
                if (distance != def.power.maxAttackRange) continue;

                Vector3Int tilemapCell = GridMapLoader.DataToCell(cell.x, cell.y, data.mapHeight);
                attackRangeTilemap.SetTile(tilemapCell, _attackRangeTile);
            }
        }

        // ---------------- Overlay jangkauan: aura (kuning) & special ability (biru) ----------------
        [Header("Jangkauan aura & ability")]
        public Color auraRangeColor = new Color(1f, 0.9f, 0.2f, 0.35f);
        public Color abilityRangeColor = new Color(0.3f, 0.6f, 1f, 0.35f);
        private Tilemap _overlayTilemap;
        private TileBase _auraTile, _abilityTile;

        private TileBase MakeColorTile(Color col)
        {
            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            Color32 c = col;
            var pixels = new Color32[16];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = c;
            texture.SetPixels32(pixels);
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4);
            var tile = ScriptableObject.CreateInstance<Tile>();
            tile.sprite = sprite;
            Vector3 cellSize = mapLoader.grid != null ? mapLoader.grid.cellSize : Vector3.one;
            tile.transform = Matrix4x4.Scale(cellSize);
            return tile;
        }

        private void EnsureOverlayTilemap()
        {
            if (_overlayTilemap != null || attackRangeTilemap == null) return;
            var go = new GameObject("RangeOverlayTilemap");
            go.transform.SetParent(attackRangeTilemap.transform.parent, false);
            go.transform.localPosition = attackRangeTilemap.transform.localPosition;
            go.transform.localRotation = attackRangeTilemap.transform.localRotation;
            go.transform.localScale = attackRangeTilemap.transform.localScale;
            _overlayTilemap = go.AddComponent<Tilemap>();
            _overlayTilemap.tileAnchor = attackRangeTilemap.tileAnchor;
            _overlayTilemap.orientation = attackRangeTilemap.orientation;
            var r = go.AddComponent<TilemapRenderer>();
            var src = attackRangeTilemap.GetComponent<TilemapRenderer>();
            if (src != null) { r.sortingLayerID = src.sortingLayerID; r.sortingOrder = src.sortingOrder + 1; }
        }

        private void DrawRing(Vector2Int from, int radius, TileBase tile)
        {
            var data = mapLoader.CurrentMapData;
            for (int dx = -radius; dx <= radius; dx++)
            {
                int dy = radius - Mathf.Abs(dx);
                for (int s = 0; s < 2; s++)
                {
                    if (s == 1 && dy == 0) break;
                    var cell = new Vector2Int(from.x + dx, from.y + (s == 0 ? dy : -dy));
                    if (cell.x < 0 || cell.y < 0 || cell.x >= data.mapWidth || cell.y >= data.mapHeight) continue;
                    _overlayTilemap.SetTile(GridMapLoader.DataToCell(cell.x, cell.y, data.mapHeight), tile);
                }
            }
        }

        /// <summary>Gambar ulang jangkauan aura unit terpilih (kuning) dan ability yang sedang dipilih (biru). Jarak 1 (bersebelahan) tidak digambar.</summary>
        private void RefreshRangeOverlays(Vector2Int? overridePosition = null)
        {
            if (attackRangeTilemap == null || mapLoader == null || mapLoader.CurrentMapData == null) return;
            EnsureOverlayTilemap();
            if (_overlayTilemap == null) return;
            _overlayTilemap.ClearAllTiles();
            if (_selectedUnit == null || _selectedUnit.Definition == null) return;

            Vector2Int from = overridePosition ?? new Vector2Int(_selectedUnit.gridX, _selectedUnit.gridY);
            var auras = _selectedUnit.Definition.activeEffects;
            if (auras != null)
            {
                _auraTile ??= MakeColorTile(auraRangeColor);
                foreach (AuraEffect a in auras)
                    if (a != null && a.radius >= 2) DrawRing(from, a.radius, _auraTile);
            }
            if (_activeAbility != null && _activeAbility.maxRange >= 2)
            {
                _abilityTile ??= MakeColorTile(abilityRangeColor);
                DrawRing(new Vector2Int(_selectedUnit.gridX, _selectedUnit.gridY), _activeAbility.maxRange, _abilityTile);
            }
        }

        private void EnsureAttackRangeTile()
        {
            if (_attackRangeTile != null) return;

            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            Color32 c = attackRangeColor;
            var pixels = new Color32[16];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = c;
            texture.SetPixels32(pixels);
            texture.Apply();

            var sprite = Sprite.Create(texture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4);
            var tile = ScriptableObject.CreateInstance<Tile>();
            tile.sprite = sprite;

            Vector3 cellSize = mapLoader.grid != null ? mapLoader.grid.cellSize : Vector3.one;
            tile.transform = Matrix4x4.Scale(cellSize);
            _attackRangeTile = tile;
        }

        // --------------------------------------------------------------
        // Preview jalur & konfirmasi gerak
        // --------------------------------------------------------------

        private void ShowPathPreview(Vector2Int destination)
        {
            _pendingDestination = destination;
            _activeCustomPath = null; // tujuan lewat klik biasa selalu pakai rute hasil pathfinding, bukan sisa custom path sebelumnya

            Vector2Int from = new Vector2Int(_selectedUnit.gridX, _selectedUnit.gridY);
            List<Vector2Int> path = MovementRangeCalculator.ReconstructPath(from, destination, _cameFrom);
            RenderPathPreview(path);
            ShowAttackRangeHighlight(destination);
        }

        /// <summary>Gambar dot+arrow untuk sebuah path (dipakai baik untuk rute hasil pathfinding normal maupun custom path hasil drag klik kanan).</summary>
        private void RenderPathPreview(List<Vector2Int> path)
        {
            foreach (GameObject go in _pathPreviewInstances) if (go != null) Destroy(go);
            _pathPreviewInstances.Clear();

            if (path == null || path.Count < 2) return; // tidak ada jalur valid

            // Titik di SETIAP sel perantara (semua kecuali sel awal unit & sel tujuan akhir).
            for (int i = 1; i < path.Count - 1; i++)
            {
                Vector3 dotPos = mapLoader.GetWorldPosition(path[i].x, path[i].y, mapLoader.CurrentMapData.mapHeight);
                _pathPreviewInstances.Add(CreateIcon("PathDot", GetDotSprite(), dotPos, 0f, 5, dotSizeMultiplier));
            }

            // Arrow di sel tujuan akhir, arahnya dari LANGKAH TERAKHIR jalur (bukan garis lurus start->tujuan).
            Vector2Int lastStep = path[path.Count - 1] - path[path.Count - 2];
            float angle = DirectionToAngle(lastStep);
            Vector3 destPos = mapLoader.GetWorldPosition(path[path.Count - 1].x, path[path.Count - 1].y, mapLoader.CurrentMapData.mapHeight);
            _pathPreviewInstances.Add(CreateIcon("PathArrow", GetArrowSprite(), destPos, angle, 5, arrowSizeMultiplier));
        }

        // --------------------------------------------------------------
        // Custom path (drag klik kanan)
        // --------------------------------------------------------------

        /// <summary>Path hasil drag klik kanan yang SUDAH tervalidasi. Kalau ada isinya, ConfirmMove pakai ini alih-alih hasil ReconstructPath ulang.</summary>
        private List<Vector2Int> _activeCustomPath;
        private List<Vector2Int> _customPathDraft;

        private static bool IsPointerOverUI()
        {
            return UIPointerUtility.IsPointerOverBlockingUI();
        }

        private void HandleRightClickDrag()
        {
            bool canDrawCustomPath = _selectedUnit != null && _selectedUnit.owner == activeOwner && _selectedUnit.CanMoveThisTurn;

            if (Mouse.current.rightButton.wasPressedThisFrame)
            {
                if (!canDrawCustomPath || IsPointerOverUI()) return;
                _customPathDraft = new List<Vector2Int> { new Vector2Int(_selectedUnit.gridX, _selectedUnit.gridY) };
                return;
            }

            if (_customPathDraft == null) return;

            if (!canDrawCustomPath)
            {
                // Unit yang sedang digambar rutenya berubah/hilang di tengah drag (misal giliran
                // berpindah, atau unit sudah bergerak lewat cara lain) - batalkan draft.
                _customPathDraft = null;
                return;
            }

            if (Mouse.current.rightButton.isPressed)
            {
                Vector2Int? cell = GetCellUnderMouse();
                if (cell.HasValue) TryAppendCustomPathCell(cell.Value);
            }

            if (Mouse.current.rightButton.wasReleasedThisFrame)
            {
                FinalizeCustomPath(_customPathDraft);
                _customPathDraft = null;
            }
        }

        private void TryAppendCustomPathCell(Vector2Int cell)
        {
            if (_customPathDraft.Count == 0) return;
            Vector2Int last = _customPathDraft[_customPathDraft.Count - 1];
            if (cell == last) return;

            // Dukung "undo" langkah terakhir kalau mouse digeser balik ke sel sebelumnya di draft
            // (natural buat drag-path, mirip Advance Wars/Wargroove).
            if (_customPathDraft.Count >= 2 && cell == _customPathDraft[_customPathDraft.Count - 2])
            {
                _customPathDraft.RemoveAt(_customPathDraft.Count - 1);
                RenderPathPreview(_customPathDraft);
                ShowAttackRangeHighlight(_customPathDraft[_customPathDraft.Count - 1]);
                return;
            }

            bool isAdjacent = Mathf.Abs(cell.x - last.x) + Mathf.Abs(cell.y - last.y) == 1;
            if (!isAdjacent) return; // mouse lompat terlalu jauh dalam 1 frame (drag cepat) - diabaikan, bukan diinterpolasi
            if (!IsInsideMap(cell)) return;
            if (_customPathDraft.Contains(cell)) return; // hindari loop balik ke sel yang sudah dilewati

            _customPathDraft.Add(cell);
            // Preview LIVE sambil drag - BELUM divalidasi cost/terrain di sini, validasi penuh
            // baru dilakukan di FinalizeCustomPath saat tombol kanan dilepas.
            RenderPathPreview(_customPathDraft);
            ShowAttackRangeHighlight(cell);
        }

        private void FinalizeCustomPath(List<Vector2Int> customPath)
        {
            if (_selectedUnit == null || customPath == null || customPath.Count < 2) return;

            Vector2Int destination = customPath[customPath.Count - 1];

            if (ValidateCustomPath(customPath))
            {
                _pendingDestination = destination;
                _activeCustomPath = customPath;
                RenderPathPreview(customPath);
                ShowAttackRangeHighlight(destination);
            }
            else if (_reachableCells != null && _reachableCells.ContainsKey(destination) && IsValidDestinationCell(destination))
            {
                // Rute custom TIDAK valid (kehabisan speed / lewat terrain terlarang / dsb) -
                // fallback ke rute ASLI hasil pathfinding normal menuju titik yang sama.
                ShowPathPreview(destination);
            }
            // Kalau destinasi bahkan tidak reachable sama sekali lewat jalur normal, biarkan
            // preview sebelumnya (kalau ada) tetap seperti semula - jangan ubah apa pun.
        }

        /// <summary>Cek apakah sebuah custom path valid: tiap sel bisa dimasuki (tidak diblokir terrain/unit-building MUSUH), sel tujuan akhir tidak ditempati siapa pun, dan total biayanya tidak melebihi speed unit.</summary>
        private bool ValidateCustomPath(List<Vector2Int> path)
        {
            if (_selectedUnit == null || _selectedUnit.Definition == null) return false;

            return MovementRangeCalculator.ValidatePath(
                mapLoader.CurrentMapData, database, path, _selectedUnit.GetCategory(), _selectedUnit.GetRemainingMoveBudget(),
                isOccupied: cell => mapLoader.GetUnitAt(cell) != null && GetLoadTarget(cell) == null,
                isBlockedByOther: MakeBlockedByOtherPredicate(_selectedUnit.owner), fixedStepCost: _selectedUnit.Definition.HasFixedStepCost);
        }

        private bool IsInsideMap(Vector2Int cell)
        {
            var data = mapLoader.CurrentMapData;
            return cell.x >= 0 && cell.x < data.mapWidth && cell.y >= 0 && cell.y < data.mapHeight;
        }

        /// <summary>
        /// Sudut rotasi Z untuk arrow yang default menghadap ATAS (layar). delta di sini dalam
        /// RUANG DATA (y=0 baris teratas, sama seperti GameMapData) - karena DataToCell membalik
        /// sumbu Y ke world space, delta.y > 0 (turun di data) berarti VISUAL turun di layar,
        /// dan delta.y < 0 (naik di data) berarti visual naik di layar.
        /// </summary>
        private float DirectionToAngle(Vector2Int delta)
        {
            if (delta.x > 0) return -90f; // kanan
            if (delta.x < 0) return 90f;  // kiri
            return delta.y > 0 ? 180f : 0f; // bawah (layar) : atas (layar)
        }

        /// <summary>Unit menginjak ranjau musuh: terkena damage, ranjau hilang, sisa gerak (kalau ada) tetap bisa dipakai.</summary>
        private void TriggerMine(UnitView unit, BuildingView mine, float spentCost)
        {
            if (unit == null) return;
            Vector2Int mineCell = new Vector2Int(mine.gridX, mine.gridY);
            BuildingDefinition mdef = mine.Definition;

            int raw = mdef != null ? mdef.mineDamage : 0;
            int armor = mdef != null ? unit.GetEffectiveArmor().GetArmor(mdef.mineDamageType) : 0;
            int damage = raw > 0 ? Mathf.Max(CombatResolver.MinimumDamage, raw - armor) : 0;

            mine.TakeDamage(mine.currentHp);
            mapLoader.RemoveBuilding(mine, mineCell);

            DamagePopup.Spawn(unit.transform.position, damage, damage > 0 ? DamagePopup.NormalColor : DamagePopup.ZeroColor);
            unit.TakeDamage(damage);
            if (unit.currentHp <= 0)
            {
                mapLoader.RemoveUnit(unit, new Vector2Int(unit.gridX, unit.gridY));
                if (_selectedUnit == unit) Deselect();
                return;
            }

            // Gerakan terputus: bukan gerakan penuh, jadi jatah gerak belum habis; hanya biaya yang sudah ditempuh terpakai.
            unit.movementSpentThisTurn += spentCost;
            unit.hasMovedThisTurn = unit.GetRemainingMoveBudget() <= 0.0001f;
            if (unit.Definition != null && unit.Definition.movementUsesAction && !unit.hasMovedThisTurn)
                unit.actionsRemaining++; // aksi gerak baru dikenakan saat gerakan benar-benar selesai
            if (_selectedUnit == unit) SelectUnit(unit);
        }

        /// <summary>
        /// Gerakkan unit otomatis ke arah target (waypoint) sejauh jatah geraknya giliran ini. Rute = pathfinding biasa; kalau target
        /// tidak terjangkau, menuju sel terjangkau terdekat. arrived = unit sudah di target (atau tiba di sana lewat gerakan ini).
        /// Return true kalau unit benar-benar mulai bergerak.
        /// </summary>
        public bool AutoMoveToward(UnitView unit, Vector2Int target, out bool arrived)
        {
            arrived = false;
            if (unit == null || unit.Definition == null || unit.currentHp <= 0 || unit.IsMoving || unit.owner != activeOwner) return false;
            if (mapLoader == null || mapLoader.CurrentMapData == null) return false;

            Vector2Int from = new Vector2Int(unit.gridX, unit.gridY);
            if (from == target) { arrived = true; return false; }
            if (!unit.CanMoveThisTurn) return false;
            float budget = unit.GetRemainingMoveBudget();
            if (budget <= 0.0001f) return false;

            UnitView prev = _selectedUnit;
            _selectedUnit = unit; // GetLoadTarget / ConfirmMove bekerja terhadap unit terpilih
            try
            {
                Dictionary<Vector2Int, Vector2Int> cameFrom;
                Dictionary<Vector2Int, float> all = MovementRangeCalculator.CalculateReachableWithPath(
                    mapLoader.CurrentMapData, database, from, unit.GetCategory(), 500f, out cameFrom,
                    MakeBlockedByOtherPredicate(unit.owner), unit.Definition.HasFixedStepCost);

                Vector2Int goal = target;
                if (!all.ContainsKey(target))
                {
                    // Target tak terjangkau (terhalang / ditempati musuh): menuju sel terjangkau yang paling dekat dengannya.
                    int bestDist = int.MaxValue; float bestCost = float.MaxValue; goal = from;
                    foreach (var kv in all)
                    {
                        int dist = Mathf.Abs(kv.Key.x - target.x) + Mathf.Abs(kv.Key.y - target.y);
                        if (dist < bestDist || (dist == bestDist && kv.Value < bestCost)) { bestDist = dist; bestCost = kv.Value; goal = kv.Key; }
                    }
                }
                if (goal == from) return false;

                List<Vector2Int> path = MovementRangeCalculator.ReconstructPath(from, goal, cameFrom);
                if (path == null || path.Count < 2) return false;

                int best = -1;
                for (int k = path.Count - 1; k >= 1; k--)
                {
                    if (all[path[k]] > budget + 0.0001f) continue;
                    if (!IsValidDestinationCell(path[k])) continue;
                    best = k;
                    break;
                }
                if (best < 1) return false;

                path = path.GetRange(0, best + 1);
                Vector2Int dest = path[best];
                arrived = dest == target;
                _activeCustomPath = path;
                ConfirmMove(dest);
                return true;
            }
            finally
            {
                _selectedUnit = prev;
            }
        }

        private void ConfirmMove(Vector2Int destination)
        {
            Vector2Int oldCell = new Vector2Int(_selectedUnit.gridX, _selectedUnit.gridY);
            List<Vector2Int> path = _activeCustomPath ?? MovementRangeCalculator.ReconstructPath(oldCell, destination, _cameFrom);
            _activeCustomPath = null;

            // Ranjau musuh di jalur: gerakan berhenti TEPAT di sel ranjau pertama (sisa gerak masih bisa dipakai setelahnya).
            BuildingView triggeredMine = null;
            float mineStopCost = 0f;
            if (path != null)
            {
                for (int i = 1; i < path.Count; i++)
                {
                    BuildingView mb = mapLoader.GetBuildingAt(path[i]);
                    if (mb != null && mb.IsMine && !mb.IsUnderConstruction && mb.owner != _selectedUnit.owner && mb.currentHp > 0 && mb.vanishTurnsLeft <= 0)
                    {
                        triggeredMine = mb;
                        path = path.GetRange(0, i + 1);
                        destination = path[path.Count - 1];
                        mineStopCost = MovementRangeCalculator.PathCost(mapLoader.CurrentMapData, database, path, _selectedUnit.GetCategory(),
                            MakeBlockedByOtherPredicate(_selectedUnit.owner), _selectedUnit.Definition.HasFixedStepCost);
                        break;
                    }
                }
            }
            Vector3 destWorldPos = mapLoader.GetWorldPosition(destination.x, destination.y, mapLoader.CurrentMapData.mapHeight);

            UnitView movedUnit = _selectedUnit; // simpan referensi eksplisit untuk closure callback di bawah

            // Keluar dari garrison: unit diaktifkan lagi di posisi pembawa lalu berjalan dari situ.
            if (_selectedUnit.IsGarrisoned && _selectedUnit.Carrier != null)
                _selectedUnit.Carrier.ReleaseForMove(_selectedUnit);

            // Tujuan berupa pembawa / building sendiri: unit masuk begitu tiba (tidak didaftarkan di sel itu).
            GarrisonContainer loadTarget = triggeredMine != null ? null : GetLoadTarget(destination);
            BuildingView captureTarget = triggeredMine == null && loadTarget == null && CanCaptureByEntering(mapLoader.GetBuildingAt(destination), _selectedUnit) ? mapLoader.GetBuildingAt(destination) : null;
            if (loadTarget != null) mapLoader.RemoveUnit(_selectedUnit, oldCell);
            else mapLoader.SetUnitCell(_selectedUnit, oldCell, destination);

            if (path != null && path.Count >= 2)
            {
                // Update posisi LOGIS segera (supaya sistem lain seperti occupancy langsung
                // konsisten dengan tujuan akhir), sementara posisi VISUAL (transform.position)
                // menyusul bertahap lewat coroutine di bawah supaya terlihat berjalan pelan-pelan
                // mengikuti jalur, bukan lompat/teleport instan. Icon serang SENGAJA baru
                // dimunculkan lewat callback onComplete di bawah (setelah animasi benar-benar
                // selesai), bukan langsung di sini - supaya tidak "mendahului" posisi visual unit
                // yang masih di tengah jalan.
                if (destination.x != _selectedUnit.gridX) _selectedUnit.SetFacing(destination.x > _selectedUnit.gridX);
                _selectedUnit.gridX = destination.x;
                _selectedUnit.gridY = destination.y;
                _selectedUnit.hasMovedThisTurn = true;
                // Tag movementUsesAction: bergerak memakai 1 jatah aksi (jatah yang sama dengan serang).
                if (_selectedUnit.Definition != null && _selectedUnit.Definition.movementUsesAction)
                    _selectedUnit.actionsRemaining = Mathf.Max(0, _selectedUnit.actionsRemaining - 1);

                StartCoroutine(_selectedUnit.MoveAlongPath(
                    path,
                    cell => mapLoader.GetWorldPosition(cell.x, cell.y, mapLoader.CurrentMapData.mapHeight),
                    unitMoveDurationSeconds,
                    () =>
                    {
                        if (triggeredMine != null) { TriggerMine(movedUnit, triggeredMine, mineStopCost); return; }
                        if (loadTarget != null) { loadTarget.TryLoad(movedUnit); if (_selectedUnit == movedUnit) Deselect(); return; }
                        if (CompleteCapture(movedUnit, captureTarget)) return;
                        if (_selectedUnit == movedUnit) { RefreshAttackIcons(); ShowAttackRangeHighlight(); }
                    }));
            }
            else
            {
                // Fallback kalau path tidak tersedia (seharusnya tidak terjadi kalau destination
                // reachable) - langsung teleport saja, lebih baik daripada unit diam di tempat.
                // Tidak ada animasi untuk ditunggu, jadi icon serang boleh langsung dimunculkan.
                _selectedUnit.MoveTo(destination.x, destination.y, destWorldPos);
                if (loadTarget != null) { loadTarget.TryLoad(movedUnit); Deselect(); return; }
                if (CompleteCapture(movedUnit, captureTarget)) return;
            }

            foreach (GameObject go in _pathPreviewInstances) if (go != null) Destroy(go);
            _pathPreviewInstances.Clear();
            _pendingDestination = null;

            if (moveRangeTilemap != null) moveRangeTilemap.ClearAllTiles();
            if (attackRangeTilemap != null) attackRangeTilemap.ClearAllTiles();
            if (_overlayTilemap != null) _overlayTilemap.ClearAllTiles();
            _reachableCells = null;
            _cameFrom = null;

            // Ring ikut pergeseran vertikal yang sama seperti saat unit dipilih (bukan tepat di tengah sel).
            Vector3 ringPos = destWorldPos + new Vector3(0f, selectionOffsetY * (mapLoader.grid != null ? mapLoader.grid.cellSize.y : 1f), 0f);
            if (_selectionAreaInstance != null) _selectionAreaInstance.transform.position = ringPos;
            if (_selectionOutlineInstance != null) _selectionOutlineInstance.transform.position = ringPos;

            // Kalau tidak ada animasi (fallback di atas), langsung refresh di sini. Kalau ada
            // animasi, RefreshAttackIcons()/ShowAttackRangeHighlight() dipanggil dari callback
            // onComplete di atas, bukan di sini - jangan panggil dobel.
            if (path == null || path.Count < 2)
            {
                RefreshAttackIcons();
                ShowAttackRangeHighlight();
            }
        }

        // --------------------------------------------------------------
        // Target serang
        // --------------------------------------------------------------

        private void RefreshAttackIcons()
        {
            RefreshAttackIconsCore();
            RefreshBuildIcons();
        }

        [Header("Icon bangun / perbaiki")]
        [Tooltip("Icon di bangunan/unit sendiri yang bisa dilanjutkan dibangun atau diperbaiki builder terpilih (kosong = tidak tampil).")]
        public Sprite buildTargetSprite;

        // Target bangun/perbaiki di sel itu bagi unit builder terpilih: bangunan sendiri (sedang dibangun / rusak / terbakar) atau unit sendiri NON-infanteri yang rusak.
        private bool IsBuildTarget(UnitView builder, Vector2Int cell)
        {
            if (builder == null || builder.owner != activeOwner || !builder.CanActFromInside || builder.actionsRemaining <= 0 || builder.Definition == null || builder.Definition.repairPower <= 0) return false;
            if (Mathf.Abs(cell.x - builder.gridX) + Mathf.Abs(cell.y - builder.gridY) != 1) return false;
            UnitView u = mapLoader.GetUnitAt(cell);
            if (u != null)
                return u != builder && u.owner == builder.owner && u.currentHp > 0 && u.Definition != null && u.Definition.category != UnitCategory.Infantry && (u.currentHp < u.GetMaxHp() || u.HasRepairableStatus);
            BuildingView b = mapLoader.GetBuildingAt(cell);
            if (b == null) return false;
            if (b.owner != builder.owner || b.Definition == null || b.currentHp <= 0) return false;
            if (b.IsMine) return b.IsUnderConstruction; // ranjau: hanya selama masih dibangun
            return b.IsUnderConstruction || b.currentHp < b.Definition.maxHp || b.burningStacks > 0;
        }

        private void RefreshBuildIcons()
        {
            if (_activeAbility != null || _selectedUnit == null || mapLoader == null || mapLoader.CurrentMapData == null) return;
            var data = mapLoader.CurrentMapData;
            Vector2Int[] dirs = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };
            foreach (Vector2Int d in dirs)
            {
                Vector2Int cell = new Vector2Int(_selectedUnit.gridX, _selectedUnit.gridY) + d;
                if (cell.x < 0 || cell.y < 0 || cell.x >= data.mapWidth || cell.y >= data.mapHeight) continue;
                if (!IsBuildTarget(_selectedUnit, cell)) continue;
                Sprite sp = buildTargetSprite;
                GameObject icon = CreateIcon("BuildIcon", sp, mapLoader.GetWorldPosition(cell.x, cell.y, data.mapHeight), 0f, 5, 0.6f);
                var sr = icon != null ? icon.GetComponent<SpriteRenderer>() : null;
                _attackIconInstances.Add(icon);
            }
        }

        private void RefreshAttackIconsCore()
        {
            foreach (GameObject go in _attackIconInstances) if (go != null) Destroy(go);
            _attackIconInstances.Clear();
            _attackableCells = null;

            if (_activeAbility != null) return; // sedang memilih target ability: ikon serang biasa disembunyikan
            if (_selectedUnit == null || _selectedUnit.owner != activeOwner || _selectedUnit.actionsRemaining <= 0 || _selectedUnit.Definition == null) return;
            // Unit di dalam pembawa hanya boleh menyerang kalau pembawanya mengizinkan (allowAttackFromInside).
            if (_selectedUnit.IsGarrisoned && (_selectedUnit.Carrier == null || !_selectedUnit.Carrier.AllowsAttackFromInside)) return;

            var data = mapLoader.CurrentMapData;
            UnitDefinition def = _selectedUnit.Definition;
            HashSet<Vector2Int> candidates = AttackRangeCalculator.GetAttackableTiles(
                new Vector2Int(_selectedUnit.gridX, _selectedUnit.gridY),
                def.power.minAttackRange, def.power.maxAttackRange, data.mapWidth, data.mapHeight);

            _attackableCells = new HashSet<Vector2Int>();
            foreach (Vector2Int cell in candidates)
            {
                UnitView enemyUnit = VisibleUnitAt(cell, _selectedUnit.owner);
                BuildingView enemyBuilding = enemyUnit == null ? mapLoader.GetBuildingAt(cell) : null;
                if (enemyBuilding != null && enemyBuilding.IsMine) enemyBuilding = null; // ranjau tidak bisa diserang (hanya diinjak / dibersihkan lewat ability)
                if (enemyBuilding != null && enemyBuilding.Definition != null && enemyBuilding.Definition.IsTownCenter)
                {
                    var tcg = enemyBuilding.GetComponent<GarrisonContainer>();
                    if (tcg == null || tcg.Contents.Count == 0) enemyBuilding = null; // TC kosong tidak bisa diserang; berisi = serangan mengenai penghuni
                }
                if (enemyBuilding != null && !enemyBuilding.IsVisibleTo(_selectedUnit.owner)) enemyBuilding = null; // ranjau tersembunyi tidak bisa ditarget
                bool isEnemy = (enemyUnit != null && !GameSession.AreAllies(enemyUnit.owner, _selectedUnit.owner)) ||
                               (enemyBuilding != null && !GameSession.AreAllies(enemyBuilding.owner, _selectedUnit.owner));
                if (!isEnemy) continue;

                _attackableCells.Add(cell);
                Vector3 pos = mapLoader.GetWorldPosition(cell.x, cell.y, data.mapHeight);
                _attackIconInstances.Add(CreateIcon("AttackIcon", GetAttackSprite(), pos, 0f, 5, 0.6f));
            }
        }

        // --------------------------------------------------------------
        // Special ability: mode pilih target
        // --------------------------------------------------------------
        private AbilityDefinition _activeAbility;
        private HashSet<Vector2Int> _abilityCells;
        private readonly List<GameObject> _abilityIcons = new List<GameObject>();

        public AbilityDefinition ActiveAbility => _activeAbility;
        public event System.Action OnAbilityTargetingChanged;

        /// <summary>Mulai mode pilih target untuk ability unit terpilih. Panggil lagi dengan ability yang sama = batal.</summary>
        /// <summary>
        /// Pilih ability (toggle). Selalu bisa, juga untuk unit lawan / ability yang belum bisa dipakai: menampilkan jarak (biru, kalau > 1)
        /// dan sprite (icon ability) di target valid. Target hanya bisa diklik kalau ability benar-benar bisa dipakai (AbilityUsable).
        /// </summary>
        public bool BeginAbilityTargeting(AbilityDefinition ability)
        {
            if (_selectedUnit == null || ability == null) return false;
            if (_activeAbility == ability) { CancelAbilityTargeting(); return false; }

            ClearAbilityTargeting();
            _activeAbility = ability;
            _abilityUsable = _selectedUnit.owner == activeOwner && AbilityExecutor.CanUse(_selectedUnit, ability);
            _abilityCells = AbilityExecutor.GetTargetCells(mapLoader, _selectedUnit, ability);

            foreach (GameObject go in _attackIconInstances) if (go != null) Destroy(go);
            _attackIconInstances.Clear();
            _attackableCells = null;

            var data = mapLoader.CurrentMapData;
            Sprite sprite = ability.icon != null ? ability.icon : GetAttackSprite();
            if (_abilityUsable)
            foreach (Vector2Int c in _abilityCells)
            {
                Vector3 pos = mapLoader.GetWorldPosition(c.x, c.y, data.mapHeight);
                GameObject icon = CreateIcon("AbilityIcon", sprite, pos, 0f, 5, 0.6f);
                if (icon != null && ability.icon != null)
                {
                    // Sprite icon ability bisa berukuran apa saja: skala supaya muat ~0.6 sel.
                    float m = Mathf.Max(sprite.bounds.size.x, sprite.bounds.size.y);
                    Vector3 cs = mapLoader.grid != null ? mapLoader.grid.cellSize : Vector3.one;
                    if (m > 0.0001f) icon.transform.localScale = new Vector3(cs.x * 0.6f / m, cs.y * 0.6f / m, 1f);
                }
                var sr = icon != null ? icon.GetComponent<SpriteRenderer>() : null;
                if (sr != null && ability.icon == null) sr.color = ability.kind == AbilityKind.Damage ? Color.white : new Color(0.4f, 1f, 0.5f, 1f);
                if (sr != null && !_abilityUsable) sr.color = new Color(1f, 1f, 1f, 0.7f);
                _abilityIcons.Add(icon);
            }
            RefreshRangeOverlays();
            OnAbilityTargetingChanged?.Invoke();
            return true;
        }

        private bool _abilityUsable;
        /// <summary>Ability yang sedang dipilih benar-benar bisa dipakai sekarang (bukan sekadar preview).</summary>
        public bool AbilityUsable => _activeAbility != null && _abilityUsable;

        public void CancelAbilityTargeting()
        {
            if (_activeAbility == null) return;
            ClearAbilityTargeting();
            RefreshAttackIcons();
            RefreshRangeOverlays();
            OnAbilityTargetingChanged?.Invoke();
        }

        private void ClearAbilityTargeting()
        {
            _activeAbility = null;
            _abilityUsable = false;
            _abilityCells = null;
            foreach (GameObject go in _abilityIcons) if (go != null) Destroy(go);
            _abilityIcons.Clear();
        }

        private void TryUseAbility(Vector2Int cell)
        {
            AbilityDefinition ability = _activeAbility;
            UnitView caster = _selectedUnit;
            ClearAbilityTargeting();
            // Icon ability terbang ke target dulu (kecuali target = pemakai sendiri / tanpa icon), baru efeknya diterapkan.
            if (caster != null && ability != null && ability.showFlight && ability.icon != null
                && (cell.x != caster.gridX || cell.y != caster.gridY)
                && AbilityExecutor.CanUse(caster, ability) && AbilityExecutor.IsValidTarget(mapLoader, caster, ability, cell))
            {
                StartCoroutine(AbilityRoutine(caster, ability, cell));
                return;
            }
            FinishAbility(caster, ability, cell);
        }

        private System.Collections.IEnumerator AbilityRoutine(UnitView caster, AbilityDefinition ability, Vector2Int cell)
        {
            _attackBusy = true;
            if (!caster.IsGarrisoned && cell.x != caster.gridX) caster.SetFacing(cell.x > caster.gridX);
            // Suara senjata pada ability (power.weapon): tembak di awal, kena saat efek diterapkan. Animasi tetap memakai icon ability.
            WeaponDefinition aw = ability.power != null ? ability.power.weapon : null;
            if (aw != null && aw.fireSound != null) AudioManager.PlaySfx(aw.fireSound, aw.fireVolume);
            yield return AttackAnimator.Fly(mapLoader, new[] { ability.icon }, 1f, FxOrigin(caster), CombatExecutor.WorldOfCell(mapLoader, cell),
                ability.flightSize, ability.flightSpeed, ability.flightArc, ability.flightArcHeight, false, 0f, caster.transform,
                ability.flightConstantSpeed ? 0f : ability.flightSeconds);
            _attackBusy = false;
            if (caster != null && caster.currentHp > 0) FinishAbility(caster, ability, cell);
            else if (_selectedUnit == null || _selectedUnit.currentHp <= 0) Deselect();
        }

        private void FinishAbility(UnitView caster, AbilityDefinition ability, Vector2Int cell)
        {
            Vector3 hitPos = caster != null && ability != null ? CombatExecutor.WorldOfCell(mapLoader, cell) : Vector3.zero; // sebelum efek (target bisa hilang)
            bool ok = caster != null && ability != null && AbilityExecutor.Execute(mapLoader, caster, ability, cell);
            WeaponDefinition hw = ok && ability.power != null ? ability.power.weapon : null;
            if (hw != null && hw.impactSound != null) AudioManager.PlaySfx(hw.impactSound, hw.impactVolume);
            if (ok && ability.hitFrames != null && ability.hitFrames.Length > 0) AttackAnimator.PlayHit(mapLoader, hitPos, ability.hitFrames, ability.hitFps, ability.hitSize);

            if (_selectedUnit == null || _selectedUnit.currentHp <= 0) { Deselect(); return; }
            RefreshAttackIcons();
            ShowAttackRangeHighlight();
            OnAbilityTargetingChanged?.Invoke();
        }


        private bool _attackBusy;

        private void TryAttack(Vector2Int targetCell)
        {
            if (_selectedUnit == null || _attackBusy) return;
            WeaponDefinition w = _selectedUnit.Definition != null && _selectedUnit.Definition.power != null ? _selectedUnit.Definition.power.weapon : null;
            if (w != null && _selectedUnit.actionsRemaining > 0 && (w.fireSound != null || (w.visual != null && w.visual.HasMotion)))
            {
                StartCoroutine(AttackRoutine(_selectedUnit, targetCell, w));
                return;
            }
            TryAttackNow(_selectedUnit, targetCell);
        }

        /// <summary>Titik asal animasi: posisi unit, atau posisi pembawa kalau unit sedang di dalamnya.</summary>
        private static Vector3 FxOrigin(UnitView u)
        {
            return u.IsGarrisoned && u.Carrier != null ? u.Carrier.transform.position : u.transform.position;
        }

        // Tembakan: suara tembak (selalu terdengar, penuh) + animasi (lunge / sprite serang / proyektil). Damage, popup, suara & sprite kena
        // diterapkan tepat saat "kena" (proyektil tiba / puncak lunge / setelah fireLeadSeconds).
        private System.Collections.IEnumerator AttackRoutine(UnitView shooter, Vector2Int targetCell, WeaponDefinition w)
        {
            _attackBusy = true;
            if (w.fireSound != null) AudioManager.PlaySfx(w.fireSound, w.fireVolume);
            AttackVisual v = w.visual;
            bool inside = shooter.IsGarrisoned;
            if (v != null && v.HasMotion && !inside && targetCell.x != shooter.gridX) shooter.SetFacing(targetCell.x > shooter.gridX);
            Vector3 from = FxOrigin(shooter);
            // Lempar hasil dulu: kalau meleset animasi menuju sel dampak, bukan target asli.
            CombatExecutor.ShotPlan plan = CombatExecutor.PlanShot(mapLoader, shooter.Definition.power, shooter.GetPowerDelta(), targetCell);
            Vector3 to = CombatExecutor.WorldOfCell(mapLoader, plan != null ? plan.ImpactCell : targetCell);
            // Dari dalam bangunan: sprite unit disembunyikan, jadi lunge dimainkan pada salinan sementara sprite unit di sel bangunan.
            GameObject ghost = null;
            Transform lungeTarget = inside ? null : shooter.transform;
            if (inside && v != null && v.lunge && shooter.Definition != null)
            {
                Sprite sp = shooter.Definition.GetSpriteForOwner(shooter.owner);
                if (sp != null)
                {
                    ghost = new GameObject("LungeGhost");
                    ghost.transform.position = from;
                    ghost.transform.localScale = shooter.transform.localScale;
                    var gsr = ghost.AddComponent<SpriteRenderer>();
                    gsr.sprite = sp;
                    gsr.flipX = to.x < from.x;
                    SpriteRenderer own = shooter.SpriteRenderer;
                    gsr.sortingLayerID = own != null ? own.sortingLayerID : 0;
                    gsr.sortingOrder = (own != null ? own.sortingOrder : 0) + AttackAnimator.BaseSortingOrder;
                    lungeTarget = ghost.transform;
                }
            }
            yield return AttackAnimator.PlayShot(mapLoader, lungeTarget, from, to, v, w.fireLeadSeconds,
                () => { if (shooter != null && shooter.currentHp > 0) TryAttackNow(shooter, targetCell, plan); });
            if (ghost != null) Destroy(ghost);
            _attackBusy = false;
        }

        private void TryAttackNow(UnitView shooter, Vector2Int targetCell, CombatExecutor.ShotPlan plan = null)
        {
            if (shooter == null) return;
            CombatExecutor.ExecuteAttack(mapLoader, shooter, targetCell, plan);

            // Penyerang bisa mati karena balasan serangan (counter attack) - kalau begitu tidak
            // ada lagi yang bisa dikendalikan/ditampilkan jangkauannya, langsung batalkan seleksi.
            if (_selectedUnit == null || _selectedUnit.currentHp <= 0)
            {
                Deselect();
                return;
            }

            RefreshAttackIcons();
            ShowAttackRangeHighlight();
        }

        // --------------------------------------------------------------
        // Util
        // --------------------------------------------------------------

        // Ring seleksi dijadikan elips (lebih lebar dari tinggi) dan diperbesar sesuai selectionEllipseSize.
        private void StretchToEllipse(GameObject go, float baseMultiplier)
        {
            if (go == null) return;
            Vector3 cellSize = mapLoader != null && mapLoader.grid != null ? mapLoader.grid.cellSize : Vector3.one;
            go.transform.localScale = new Vector3(cellSize.x * selectionEllipseSize.x * baseMultiplier, cellSize.y * selectionEllipseSize.y * baseMultiplier, 1f);
        }

        private GameObject CreateIcon(string name, Sprite sprite, Vector3 position, float zAngleDegrees, int sortingOrder, float sizeMultiplier = 1f)
        {
            var go = new GameObject(name);
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(0f, 0f, zAngleDegrees);

            Vector3 cellSize = mapLoader != null && mapLoader.grid != null ? mapLoader.grid.cellSize : Vector3.one;
            go.transform.localScale = cellSize * sizeMultiplier;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = sortingOrder;
            return go;
        }

        // Sprite ikon diisi dari Inspector (tidak ada lagi sprite bawaan hasil render); kosong = ikon itu tidak tampil.
        // Ring seleksi (area + outline) tetap punya bentuk bawaan kalau sprite-nya dikosongkan.
        private Sprite _fallbackAreaSprite, _fallbackOutlineSprite;
        private Sprite GetAreaSprite() => selectionAreaSprite != null ? selectionAreaSprite : (_fallbackAreaSprite ??= BuildFilledCircle(64));
        private Sprite GetOutlineSprite() => selectionOutlineSprite != null ? selectionOutlineSprite : (_fallbackOutlineSprite ??= BuildRingCircle(64, 4));
        private Sprite GetDotSprite() => pathDotSprite;
        private Sprite GetArrowSprite() => pathArrowSprite;
        private Sprite GetAttackSprite() => attackTargetSprite;

        private static Sprite BuildFilledCircle(int res)
        {
            var tex = new Texture2D(res, res, TextureFormat.RGBA32, false);
            Vector2 center = new Vector2(res / 2f, res / 2f);
            float radius = res * 0.45f;
            for (int y = 0; y < res; y++)
                for (int x = 0; x < res; x++)
                    tex.SetPixel(x, y, Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), center) <= radius ? Color.white : Color.clear);
            tex.filterMode = FilterMode.Bilinear;
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, res, res), new Vector2(0.5f, 0.5f), res);
        }

        private static Sprite BuildRingCircle(int res, int thicknessPixels)
        {
            var tex = new Texture2D(res, res, TextureFormat.RGBA32, false);
            Vector2 center = new Vector2(res / 2f, res / 2f);
            float outerRadius = res * 0.48f;
            float innerRadius = outerRadius - thicknessPixels;
            for (int y = 0; y < res; y++)
                for (int x = 0; x < res; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), center);
                    tex.SetPixel(x, y, dist <= outerRadius && dist >= innerRadius ? Color.white : Color.clear);
                }
            tex.filterMode = FilterMode.Bilinear;
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, res, res), new Vector2(0.5f, 0.5f), res);
        }
    }
}