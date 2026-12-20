// UnitActionButtonsUI.cs
// Letakkan di: Assets/Scripts/Map/UnitActionButtonsUI.cs (folder mana pun di luar "Editor")
//
// Tombol aksi yang muncul saat unit ATAU bangunan milik pemain aktif dipilih (info & delete dipakai bersama; waypoint hanya unit)
// - semula 3 tombol saat unit dipilih (biasanya diletakkan "di atas" info panel, sesuai
// deskripsi). Drag 3 Button UI kamu ke field di bawah - onClick-nya di-wire otomatis lewat
// kode (tidak perlu setel manual di Inspector Button > On Click()).
//
// - infoButton   : buka/tutup UnitFullInfoPanelUI (semua stat unit).
// - deleteButton : hapus unit dari game (GridMapLoader.RemoveUnit) lalu batalkan seleksi.
// - waypointButton: mode pasang waypoint (lihat WaypointController).
//
// Tombol hanya aktif untuk unit MILIK PEMAIN AKTIF (activeOwner) - tidak masuk akal menghapus
// atau bikin waypoint untuk unit lawan yang cuma sedang di-preview.

using UnityEngine;
using UnityEngine.UI;

namespace Game.Map
{
    public class UnitActionButtonsUI : MonoBehaviour
    {
        [Header("Dependensi")]
        public UnitInteractionController interactionController;
        [SerializeField] private GridMapLoader mapLoader;
        [Tooltip("Opsional - boleh dikosongkan kalau UnitFullInfoPanelUI belum dibuat.")]
        [SerializeField] private UnitFullInfoPanelUI fullInfoPanel;
        [Tooltip("Dialog konfirmasi (ConfirmDialogUI). Kosong = hapus tanpa konfirmasi.")]
        [SerializeField] private ConfirmDialogUI confirmDialog;
        [SerializeField] private string deleteConfirmMessage = "Delete this unit from the game?";

        [Header("Referensi UI (drag dari Canvas kamu)")]
        public GameObject buttonsRoot;
        [SerializeField] private Button infoButton;
        public Button deleteButton;
        [Tooltip("Unit, dan bangunan yang bisa memproduksi unit (waypoint bangunan diterapkan ke unit yang jadi).")]
        [SerializeField] private Button waypointButton;
        [Tooltip("Opsional: kosong = dicari otomatis di scene.")]
        [SerializeField] private WaypointController waypointController;

        [Header("Bangunan")]
        [Tooltip("Pesan konfirmasi hapus banyak objek. {0} = jumlah.")]
        public string deleteMultiConfirmMessage = "Delete {0} selected units/buildings from the game?";
        [SerializeField] private string deleteBuildingConfirmMessage = "Delete this building from the game?";
        [Tooltip("Kalau false, TC (Town Center) tidak bisa dihapus.")]
        [SerializeField] private bool allowDeleteTownCenter = false;

        private UnitView _currentUnit;
        private BuildingView _currentBuilding;
        // Unit / bangunan LAWAN yang dipilih: hanya tombol info (full info panel) yang tampil.
        private UnitView _enemyUnit;
        private BuildingView _enemyBuilding;

        private void Awake()
        {
            if (buttonsRoot != null) buttonsRoot.SetActive(false);

            if (infoButton != null) infoButton.onClick.AddListener(OnInfoClicked);
            if (deleteButton != null) deleteButton.onClick.AddListener(OnDeleteClicked);
            if (waypointButton != null) waypointButton.onClick.AddListener(OnWaypointClicked);
        }

        private void OnEnable()
        {
            if (interactionController == null) return;
            interactionController.OnSelectionChanged += HandleSelectionChanged;
            interactionController.OnBuildingSelectionChanged += HandleBuildingSelectionChanged;
            interactionController.OnMultiSelectionChanged += Refresh;
        }

        private void OnDisable()
        {
            if (interactionController == null) return;
            interactionController.OnSelectionChanged -= HandleSelectionChanged;
            interactionController.OnBuildingSelectionChanged -= HandleBuildingSelectionChanged;
            interactionController.OnMultiSelectionChanged -= Refresh;
        }

        private void HandleSelectionChanged(UnitView unit)
        {
            bool isOwnUnit = unit != null && interactionController != null && unit.owner == interactionController.activeOwner;
            _currentUnit = isOwnUnit ? unit : null;
            _enemyUnit = unit != null && !isOwnUnit ? unit : null;
            if (unit != null) { _currentBuilding = null; _enemyBuilding = null; }
            Refresh();
        }

        private void HandleBuildingSelectionChanged(BuildingView b)
        {
            bool own = b != null && interactionController != null && b.owner == interactionController.activeOwner;
            _currentBuilding = own ? b : null;
            _enemyBuilding = b != null && !own ? b : null;
            if (b != null) { _currentUnit = null; _enemyUnit = null; }
            Refresh();
        }

        private bool CanDeleteBuilding(BuildingView b) => b != null && (allowDeleteTownCenter || b.Definition == null || !b.Definition.IsTownCenter);

        private void RefreshMulti()
        {
            int units = interactionController.MultiUnits.Count;
            bool anyProducer = false, anyDeletable = units > 0;
            foreach (BuildingView b in interactionController.MultiBuildings)
            {
                if (b == null) continue;
                if (b.Definition != null && b.Definition.canProduceUnits && !b.IsUnderConstruction) anyProducer = true;
                if (CanDeleteBuilding(b)) anyDeletable = true;
            }
            if (buttonsRoot != null) buttonsRoot.SetActive(true);
            if (infoButton != null) infoButton.gameObject.SetActive(false);
            if (waypointButton != null) waypointButton.gameObject.SetActive(units > 0 || anyProducer);
            if (deleteButton != null) deleteButton.gameObject.SetActive(anyDeletable);
            if (fullInfoPanel != null && fullInfoPanel.IsOpen) fullInfoPanel.Hide();
        }

        private void Refresh()
        {
            if (interactionController != null && interactionController.IsMultiSelect) { RefreshMulti(); return; }
            if (infoButton != null) infoButton.gameObject.SetActive(true);
            bool unitMode = _currentUnit != null;
            bool buildingMode = _currentBuilding != null;
            bool enemyMode = _enemyUnit != null || _enemyBuilding != null;
            if (buttonsRoot != null) buttonsRoot.SetActive(unitMode || buildingMode || enemyMode);
            bool producer = buildingMode && _currentBuilding.Definition != null && _currentBuilding.Definition.canProduceUnits && !_currentBuilding.IsUnderConstruction;
            if (waypointButton != null) waypointButton.gameObject.SetActive(unitMode || producer);
            if (deleteButton != null)
            {
                bool deletable = !enemyMode && unitMode || (buildingMode && (allowDeleteTownCenter || _currentBuilding.Definition == null || !_currentBuilding.Definition.IsTownCenter));
                deleteButton.gameObject.SetActive(deletable);
            }

            // Yang sedang dilihat infonya sudah tidak dipilih lagi - tutup panel supaya tidak menampilkan data lama.
            if (!unitMode && !buildingMode && !enemyMode && fullInfoPanel != null && fullInfoPanel.IsOpen) fullInfoPanel.Hide();
        }

        private void OnInfoClicked()
        {
            if (fullInfoPanel == null) { Debug.LogWarning("[UnitActionButtonsUI] fullInfoPanel belum di-assign - tidak ada yang bisa dibuka."); return; }
            if (_currentUnit != null) fullInfoPanel.Toggle(_currentUnit);
            else if (_currentBuilding != null) fullInfoPanel.Toggle(_currentBuilding);
            else if (_enemyUnit != null) fullInfoPanel.Toggle(_enemyUnit);
            else if (_enemyBuilding != null) fullInfoPanel.Toggle(_enemyBuilding);
        }

        private void OnDeleteClicked()
        {
            if (mapLoader == null) return;
            if (interactionController != null && interactionController.IsMultiSelect)
            {
                var us = new System.Collections.Generic.List<UnitView>(interactionController.MultiUnits);
                var bs = new System.Collections.Generic.List<BuildingView>();
                foreach (BuildingView b in interactionController.MultiBuildings) if (CanDeleteBuilding(b)) bs.Add(b);
                string msg = string.Format(deleteMultiConfirmMessage, us.Count + bs.Count);
                if (confirmDialog != null) confirmDialog.Show(msg, () => DoDeleteMulti(us, bs));
                else DoDeleteMulti(us, bs);
                return;
            }
            if (_currentUnit != null)
            {
                UnitView target = _currentUnit;
                if (confirmDialog != null) confirmDialog.Show(deleteConfirmMessage, () => DoDelete(target));
                else DoDelete(target);
            }
            else if (_currentBuilding != null)
            {
                BuildingView target = _currentBuilding;
                if (confirmDialog != null) confirmDialog.Show(deleteBuildingConfirmMessage, () => DoDeleteBuilding(target));
                else DoDeleteBuilding(target);
            }
        }

        private void DoDeleteMulti(System.Collections.Generic.List<UnitView> us, System.Collections.Generic.List<BuildingView> bs)
        {
            interactionController?.ClearSelection();
            foreach (UnitView u in us) DoDelete(u);
            foreach (BuildingView b in bs) DoDeleteBuilding(b);
        }

        private void DoDelete(UnitView unit)
        {
            if (unit == null || mapLoader == null) return;
            if (fullInfoPanel != null) fullInfoPanel.Hide();

            // Unit di dalam garrison: cabut dari isi pembawanya dulu.
            if (unit.IsGarrisoned && unit.Carrier != null) unit.Carrier.RemoveContent(unit);

            mapLoader.RemoveUnit(unit, new Vector2Int(unit.gridX, unit.gridY));
            interactionController?.ClearSelection();
            unit.Kill(); // sprite ikut hilang (memudar lalu dihancurkan)
        }

        private void DoDeleteBuilding(BuildingView b)
        {
            if (b == null || mapLoader == null) return;
            if (fullInfoPanel != null) fullInfoPanel.Hide();
            if (ResearchManager.Instance != null) ResearchManager.Instance.Cancel(b);

            mapLoader.RemoveBuilding(b, new Vector2Int(b.gridX, b.gridY));
            interactionController?.ClearSelection();
            b.Kill(); // isi garrison dilepas seperti saat bangunan hancur
        }

        private void OnWaypointClicked()
        {
            if (waypointController == null) waypointController = WaypointController.Current != null ? WaypointController.Current : FindAnyObjectByType<WaypointController>();
            if (waypointController == null) { Debug.LogWarning("[UnitActionButtonsUI] WaypointController belum ada di scene."); return; }

            if (interactionController != null && interactionController.IsMultiSelect)
            {
                if (waypointController.IsPlacingMulti) waypointController.CancelPlacing();
                else waypointController.BeginPlacingMulti();
                return;
            }

            if (_currentUnit != null)
            {
                if (waypointController.IsPlacingFor(_currentUnit)) waypointController.CancelPlacing();
                else waypointController.BeginPlacing(_currentUnit);
            }
            else if (_currentBuilding != null)
            {
                if (waypointController.IsPlacingFor(_currentBuilding)) waypointController.CancelPlacing();
                else waypointController.BeginPlacing(_currentBuilding);
            }
        }
    }
}