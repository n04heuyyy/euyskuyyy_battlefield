// BottomPanelUI.cs
// Letakkan di: Assets/Scripts/Map/BottomPanelUI.cs (folder mana pun di luar "Editor")
//
// "Otak" panel TENGAH bawah layar (info unit di kiri sudah ada: UnitInfoPanelUI). Hanya menghubungkan
// elemen UI yang kamu susun sendiri di Canvas. centerRoot = SATU panel utama, berisi area-area (section):
//   (Unit builder punya panel sendiri: BuilderPanelUI.)
//   - Area GARRISON (isi pembawa): HANYA muncul kalau ada isinya (bangunan produksi: selalu muncul).
//       Klik slot = pilih unit itu. TAHAN klik kanan pada slot lalu lepaskan di:
//         * slot lain               = ubah urutan (urutan pertama = satu-satunya yang selamat kalau pembawa hancur);
//         * slot unit berkapasitas  = masukkan unit ke unit itu (kalau muat);
//         * area keluar (exitArea)  = keluarkan ke wadah di atasnya (mis. orang di dalam truk yang ada di TC ->
//                                      icon TC). Area keluar hanya muncul kalau pembawa ini sendiri ada di dalam wadah lain.
//   - Area PRODUKSI (building produksi ATAU building dengan teknologi untuk diriset): kotak 1 = yang sedang dikerjakan
//       (unit ATAU riset, + sisa giliran), kotak 2 = produksi unit berikutnya (riset sekali jadi, kotak 2 kosong).
//       Produksi dan riset memakai slot yang sama: tidak bisa berjalan bersamaan di satu bangunan.
// Section yang tidak relevan disembunyikan otomatis; semua field bersifat opsional.

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Game.Map
{
    [DefaultExecutionOrder(-100)] // jalan sebelum UnitInteractionController supaya klik slot bisa "dikonsumsi" lebih dulu
    public partial class BottomPanelUI : MonoBehaviour
    {
        /// <summary>Frame tempat klik kiri sudah dipakai slot garrison (dibaca UnitInteractionController supaya tidak ikut memproses klik map).</summary>
        public static int ClickConsumedFrame = -1;

        public UnitInteractionController interactionController;
        [SerializeField] private GameRules gameRules;
        public GameDatabase database;
        [SerializeField] private UnitListPanelUI unitPicker;

        [Header("Panel tengah")]
        public GameObject centerRoot;
        [SerializeField] private float iconSize = 40f;
        [Tooltip("Ukuran icon kotak produksi 1 (yang sedang dikerjakan) - dibuat lebih besar dari kotak 2.")]
        [SerializeField] private float slot1IconSize = 64f;
        [Tooltip("Ukuran icon kotak produksi 2 (berikutnya). 0 = pakai iconSize.")]
        [SerializeField] private float slot2IconSize = 0f;
        [Tooltip("Opsional: konfirmasi sebelum membatalkan produksi / riset.")]
        [SerializeField] private ConfirmDialogUI confirmDialog;
        [SerializeField] private string cancelProductionMessage = "Cancel this production?";
        [SerializeField] private string cancelResearchMessage = "Cancel this research?";
        [SerializeField] private string replaceInProgressMessage = "The current production / research will be replaced and restarted. Continue?";

        [Header("Section Isi (garrison / muatan)")]
        public GameObject contentsSectionRoot;
        [SerializeField] private Transform contentsContainer;
        [Tooltip("Button: 1 Image icon (selain Image tombol) + opsional 1 TMP_Text (HP).")]
        [SerializeField] private Button contentSlotPrefab;
        [Tooltip("Slot kosong ditampilkan juga (redup) supaya kapasitas terlihat.")]
        [SerializeField] private bool showEmptySlots = true;
        [Tooltip("Transparansi slot kosong (dibuat redup supaya beda dengan slot berisi).")]
        [Range(0f, 1f)] [SerializeField] private float emptySlotAlpha = 0.45f;
        [Tooltip("Tinggi bar HP kecil di dasar slot (hanya tampil kalau HP unit tidak penuh).")]
        [SerializeField] private float slotHpBarHeight = 6f;
        [SerializeField] private Color hpHighColor = UIPalette.HpHigh;
        [SerializeField] private Color hpMidColor = UIPalette.HpMid;
        [SerializeField] private Color hpLowColor = UIPalette.HpLow;
        [Tooltip("Tampilkan angka HP di teks slot (kalau prefab punya TMP_Text). Default: kosongkan teks.")]
        [SerializeField] private bool showSlotHpText = false;
        [Tooltip("Log ke Console tiap isi garrison dibangun ulang (untuk melacak slot yang tidak muncul).")]
        [SerializeField] private bool debugContents = false;

        [Header("Section Produksi")]
        public GameObject productionSectionRoot;
        [SerializeField] private Button slot1Button;
        [SerializeField] private Image slot1Icon;
        [SerializeField] private TMP_Text slot1TurnsText;
        [SerializeField] private Button slot2Button;
        [SerializeField] private Image slot2Icon;
        [Tooltip("Opsional: judul statis, mis. \"Now Producing:\" (teks diatur lewat nowProducingString / nowResearchingString).")]
        [SerializeField] private TMP_Text nowProducingLabel;
        [Tooltip("Nama unit / teknologi yang sedang dikerjakan.")]
        [SerializeField] private TMP_Text producingNameText;
        [Tooltip("Sisa giliran, mis. \"3 turns remaining\".")]
        [SerializeField] private TMP_Text producingTurnsText;
        [SerializeField] private string nowProducingString = "Now Producing:";
        [SerializeField] private string nowResearchingString = "Now Researching:";
        [SerializeField] private string idleNameString = "-";
        [SerializeField] private string remainingFormat = "{0} turns remaining";
        [SerializeField] private string idleTurnsString = "";
        [Tooltip("Tampil (merah) di tempat sisa giliran saat produksi berhenti karena garrison penuh.")]
        [SerializeField] private string completeBuildingFirstText = "Complete building first";
        [SerializeField] private string garrisonFullText = "Garrison full - production halted";
        [SerializeField] private string unitCapText = "Unit limit reached - production halted";
        [SerializeField] private Color blockedColor = new Color(0.9f, 0.15f, 0.15f);
        private bool _turnsColorCaptured;
        private Color _turnsDefaultColor = Color.white;
        [Tooltip("Tombol batal (membatalkan produksi / riset yang sedang berjalan).")]
        [SerializeField] private Button clearProductionButton;
        [SerializeField] private string pickerTitle = "Select Production Unit";
        [SerializeField] private string turnsFormat = "{0} turns";
        [Tooltip("Tampil di kotak 1 saat riset (opsional, mis. kosong).")]
        [SerializeField] private string researchTurnsFormat = "{0} turns";

        [Header("Area keluar (muncul kalau pembawa ada di dalam wadah lain)")]
        public GameObject exitAreaRoot;
        [Tooltip("Icon wadah di atasnya (mis. icon bangunan TC).")]
        [SerializeField] private Image exitAreaIcon;
        [Tooltip("Opsional: Image kecil yang mengikuti kursor saat menyeret unit dengan klik kanan.")]
        [SerializeField] private Image dragGhost;
        [Tooltip("Ukuran icon di area keluar (exitAreaIcon), biasanya lebih kecil dari icon slot garrison. 0 = pakai iconSize.")]
        [SerializeField] private float exitAreaIconSize = 28f;
        [Tooltip("Ukuran icon dragGhost saat menyeret unit. 0 = pakai iconSize.")]
        [SerializeField] private float dragGhostSize = 0f;

        private UnitView _unit;
        private BuildingView _building;
        private GarrisonContainer _container;

        // Unit di dalam bangunan yang sudah terpakai / disabled: icon-nya digelapkan seperti sprite unit di map.
        private static void ApplySpentTint(Image icon, UnitView u)
        {
            if (icon == null) return;
            float v = u != null && u.IsSpentForDisplay ? 0.65f : 1f;
            Color c = icon.color;
            if (!Mathf.Approximately(c.r, v)) icon.color = new Color(v, v, v, c.a);
        }

        private ProductionQueue _queue;

        private readonly List<Button> _slots = new List<Button>();
        private int _dragIndex = -1;
        private bool _ghostDetached;
        private bool _showProd;
        private bool _warnedContents;
        private bool _lastUnderConstruction;
        private float _nextRefresh;

        private void Awake()
        {
            if (slot1Icon == null && slot1Button != null) slot1Icon = UnitIconUtility.EnsureIcon(slot1Button);
            if (slot2Icon == null && slot2Button != null) slot2Icon = UnitIconUtility.EnsureIcon(slot2Button);
            // Tombol produksi (kotak 1, kotak 2, batal) diklik lewat hit-test manual di HandleProductionClick (bukan onClick).
            HideAll();
        }

        private void OnEnable()
        {
            if (interactionController == null) return;
            interactionController.OnSelectionChanged += HandleUnitSelected;
            interactionController.OnBuildingSelectionChanged += HandleBuildingSelected;
        }

        private void OnDisable()
        {
            if (interactionController == null) return;
            interactionController.OnSelectionChanged -= HandleUnitSelected;
            interactionController.OnBuildingSelectionChanged -= HandleBuildingSelected;
            Unsubscribe();
        }

        private void HandleUnitSelected(UnitView unit)
        {
            if (unit == null && interactionController != null && interactionController.SelectedBuilding != null) return; // building dipilih, jangan dikosongkan
            _unit = unit;
            _building = null;
            Rebuild();
        }

        private void HandleBuildingSelected(BuildingView b)
        {
            if (b == null)
            {
                if (interactionController != null && interactionController.SelectedUnit != null) return;
            }
            _building = b;
            _unit = null;
            Rebuild();
        }

        private bool IsOwn()
        {
            if (interactionController == null) return false;
            int owner = _unit != null ? _unit.owner : _building != null ? _building.owner : -1;
            return owner == interactionController.activeOwner;
        }

        private bool IsOwnTurnOwner() => IsOwn();

        private void Unsubscribe()
        {
            if (_container != null) _container.OnChanged -= OnContainerChanged;
            if (_queue != null) _queue.OnChanged -= RefreshProduction;
            if (ResearchManager.Instance != null) ResearchManager.Instance.OnChanged -= RefreshProduction;
            _container = null;
            _queue = null;
        }

        private void HideAll()
        {
            if (centerRoot != null) centerRoot.SetActive(false);
            if (contentsSectionRoot != null) contentsSectionRoot.SetActive(false);
            if (productionSectionRoot != null) productionSectionRoot.SetActive(false);
            if (exitAreaRoot != null) exitAreaRoot.SetActive(false);
            if (dragGhost != null) dragGhost.gameObject.SetActive(false);
            _showProd = false;
        }

        private void Rebuild()
        {
            Unsubscribe();
            HideAll();
            if (_unit == null && _building == null) return;

            // Wadah yang ditampilkan: unit berisi -> isinya sendiri; unit di dalam pembawa -> isi pembawanya (pilih saudaranya);
            // unit berkapasitas lain -> wadahnya; building berkapasitas -> wadahnya.
            if (_unit != null)
            {
                GarrisonContainer own = _unit.Definition != null && _unit.Definition.garrisonCapacity > 0 ? GarrisonContainer.GetOrCreate(_unit.gameObject) : null;
                _container = own; // unit tanpa kapasitas / tanpa isi tidak memakai panel tengah (isi pembawanya tidak ikut ditampilkan)
            }
            else if (_building != null && _building.Definition != null && _building.Definition.garrisonCapacity > 0 && !_building.IsUnderConstruction)
            {
                _container = GarrisonContainer.GetOrCreate(_building.gameObject);
            }
            if (_container != null) _container.OnChanged += OnContainerChanged;

            bool own1 = IsOwn();

            // Produksi / riset (slot yang sama)
            _lastUnderConstruction = _building != null && _building.IsUnderConstruction;
            bool researchable = _building != null && !_building.IsUnderConstruction && !ScenarioRules.ProductionDisabled && database != null && FilterTechs(database.GetResearchableTechnologies(_building.typeId), _building.owner).Count > 0;
            _spyMode = !own1 && _building != null && !_building.IsUnderConstruction && SpyCanInspect();
            _lastSpy = !own1 && SpyCanInspect();
            bool unitsWhileBuilding = own1 && _building != null && _building.IsUnderConstruction && _building.Definition != null && _building.Definition.canProduceUnits && !ScenarioRules.ProductionDisabled; // pilih unit dulu selagi dibangun
            _showProd = unitsWhileBuilding || ((own1 || _spyMode) && _building != null && !_building.IsUnderConstruction && _building.Definition != null && ((_building.Definition.canProduceUnits && !ScenarioRules.ProductionDisabled) || researchable));
            if (productionSectionRoot != null) productionSectionRoot.SetActive(_showProd);
            if (_showProd)
            {
                _queue = ProductionQueue.GetOrCreate(_building.gameObject);
                _queue.OnChanged += RefreshProduction;
                if (ResearchManager.Instance != null) ResearchManager.Instance.OnChanged += RefreshProduction;
                RefreshProduction();
            }

            // Garrison: hanya kalau ada isinya (bangunan produksi selalu)
            RebuildContents();
            UpdateSections();
        }

        [Tooltip("Jarak (sel) maksimum unit mata-mata (canInspectContents) milik pemain aktif untuk melihat isi garrison musuh.")]
        public int spyInspectRange = 1;

        // Isi garrison MUSUH hanya terlihat kalau ada unit milik pemain aktif (bukan di dalam garrison) dengan canInspectContents
        // dalam jarak spyInspectRange dari target.
        // Mode mata-mata: bangunan musuh dengan unit canInspectContents bersebelahan -> isi & produksinya terlihat; tombol silang = sabotase produksi.
        private bool _spyMode, _lastSpy;
        [Tooltip("Pesan konfirmasi sabotase produksi (unit mata-mata terpakai).")]
        [SerializeField] private string sabotageMessage = "Sabotage production? The spy unit will be consumed.";

        private UnitView FindSpy()
        {
            if (interactionController == null || _building == null) return null;
            var loader = GridMapLoader.Current;
            if (loader == null) return null;
            foreach (UnitView u in loader.GetAllUnits())
            {
                if (u == null || u.owner != interactionController.activeOwner || u.IsGarrisoned || u.currentHp <= 0 || u.Definition == null || !u.Definition.canInspectContents) continue;
                if (Mathf.Max(Mathf.Abs(u.gridX - _building.gridX), Mathf.Abs(u.gridY - _building.gridY)) <= spyInspectRange) return u;
            }
            return null;
        }

        private void DoSabotage()
        {
            UnitView spy = FindSpy();
            if (spy == null || _queue == null || !_queue.HasCurrent) return;
            _queue.ResetProgress();
            DamagePopup.SpawnText(_building.transform.position, "Reset", DamagePopup.CounterColor);
            var loader = GridMapLoader.Current;
            if (loader != null) loader.RemoveUnit(spy, new Vector2Int(spy.gridX, spy.gridY));
            spy.Kill();
            Rebuild();
        }

        private bool SpyCanInspect()
        {
            if (interactionController == null) return false;
            var loader = GridMapLoader.Current;
            if (loader == null) return false;
            int tx, ty;
            if (_unit != null) { tx = _unit.gridX; ty = _unit.gridY; }
            else if (_building != null) { tx = _building.gridX; ty = _building.gridY; }
            else return false;
            foreach (UnitView u in loader.GetAllUnits())
            {
                if (u == null || u.owner != interactionController.activeOwner || u.IsGarrisoned || u.Definition == null || !u.Definition.canInspectContents) continue;
                if (Mathf.Max(Mathf.Abs(u.gridX - tx), Mathf.Abs(u.gridY - ty)) <= spyInspectRange) return true;
            }
            return false;
        }

        private bool ContentsVisible()
        {
            if (_container == null || _container.Capacity <= 0) return false;
            if (!IsOwn()) return _container.Contents.Count > 0 && SpyCanInspect(); // musuh: hanya lihat (tanpa drag/klik)
            bool producer = _building != null && _building.Definition != null && _building.Definition.canProduceUnits;
            return producer || _container.Contents.Count > 0;
        }

        private void UpdateSections()
        {
            bool showContents = ContentsVisible();
            if (contentsSectionRoot != null) contentsSectionRoot.SetActive(showContents);

            GarrisonContainer parent = showContents && _container != null ? _container.ParentContainer : null;
            if (exitAreaRoot != null) exitAreaRoot.SetActive(parent != null);
            if (exitAreaIcon != null && parent != null)
            {
                exitAreaIcon.sprite = parent.GetHostSprite();
                exitAreaIcon.enabled = exitAreaIcon.sprite != null;
                exitAreaIcon.raycastTarget = false;
                UnitIconUtility.ApplyIconSize(exitAreaIcon, exitAreaIconSize > 0f ? exitAreaIconSize : iconSize);
            }
            if (centerRoot != null) centerRoot.SetActive(_showProd || showContents);
        }
    }
}