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
    public class BottomPanelUI : MonoBehaviour
    {
        /// <summary>Frame tempat klik kiri sudah dipakai slot garrison (dibaca UnitInteractionController supaya tidak ikut memproses klik map).</summary>
        public static int ClickConsumedFrame = -1;

        public UnitInteractionController interactionController;
        public GameRules gameRules;
        public GameDatabase database;
        public UnitListPanelUI unitPicker;

        [Header("Panel tengah")]
        public GameObject centerRoot;
        public float iconSize = 40f;
        [Tooltip("Ukuran icon kotak produksi 1 (yang sedang dikerjakan) - dibuat lebih besar dari kotak 2.")]
        public float slot1IconSize = 64f;
        [Tooltip("Ukuran icon kotak produksi 2 (berikutnya). 0 = pakai iconSize.")]
        public float slot2IconSize = 0f;
        [Tooltip("Opsional: konfirmasi sebelum membatalkan produksi / riset.")]
        public ConfirmDialogUI confirmDialog;
        public string cancelProductionMessage = "Batalkan produksi ini?";
        public string cancelResearchMessage = "Batalkan riset ini?";
        public string replaceInProgressMessage = "Produksi / riset yang sedang berjalan akan diganti dan dimulai ulang. Lanjutkan?";

        [Header("Section Isi (garrison / muatan)")]
        public GameObject contentsSectionRoot;
        public Transform contentsContainer;
        [Tooltip("Button: 1 Image icon (selain Image tombol) + opsional 1 TMP_Text (HP).")]
        public Button contentSlotPrefab;
        [Tooltip("Slot kosong ditampilkan juga (redup) supaya kapasitas terlihat.")]
        public bool showEmptySlots = true;
        [Tooltip("Transparansi slot kosong (dibuat redup supaya beda dengan slot berisi).")]
        [Range(0f, 1f)] public float emptySlotAlpha = 0.45f;
        [Tooltip("Tinggi bar HP kecil di dasar slot (hanya tampil kalau HP unit tidak penuh).")]
        public float slotHpBarHeight = 6f;
        public Color hpHighColor = new Color(0.2f, 0.85f, 0.2f);
        public Color hpMidColor = new Color(0.95f, 0.85f, 0.15f);
        public Color hpLowColor = new Color(0.9f, 0.2f, 0.2f);
        [Tooltip("Tampilkan angka HP di teks slot (kalau prefab punya TMP_Text). Default: kosongkan teks.")]
        public bool showSlotHpText = false;
        [Tooltip("Log ke Console tiap isi garrison dibangun ulang (untuk melacak slot yang tidak muncul).")]
        public bool debugContents = false;

        [Header("Section Produksi")]
        public GameObject productionSectionRoot;
        public Button slot1Button;
        public Image slot1Icon;
        public TMP_Text slot1TurnsText;
        public Button slot2Button;
        public Image slot2Icon;
        [Tooltip("Opsional: judul statis, mis. \"Now Producing:\" (teks diatur lewat nowProducingString / nowResearchingString).")]
        public TMP_Text nowProducingLabel;
        [Tooltip("Nama unit / teknologi yang sedang dikerjakan.")]
        public TMP_Text producingNameText;
        [Tooltip("Sisa giliran, mis. \"3 turns remaining\".")]
        public TMP_Text producingTurnsText;
        public string nowProducingString = "Now Producing:";
        public string nowResearchingString = "Now Researching:";
        public string idleNameString = "-";
        public string remainingFormat = "{0} turns remaining";
        public string idleTurnsString = "";
        [Tooltip("Tampil (merah) di tempat sisa giliran saat produksi berhenti karena garrison penuh.")]
        public string completeBuildingFirstText = "Complete building first";
        public string garrisonFullText = "Garrison penuh - produksi berhenti";
        public string unitCapText = "Batas unit tercapai - produksi berhenti";
        public Color blockedColor = new Color(0.9f, 0.15f, 0.15f);
        private bool _turnsColorCaptured;
        private Color _turnsDefaultColor = Color.white;
        [Tooltip("Tombol batal (membatalkan produksi / riset yang sedang berjalan).")]
        public Button clearProductionButton;
        public string pickerTitle = "Pilih Unit Produksi";
        public string turnsFormat = "{0} giliran";
        [Tooltip("Tampil di kotak 1 saat riset (opsional, mis. kosong).")]
        public string researchTurnsFormat = "{0} giliran";

        [Header("Area keluar (muncul kalau pembawa ada di dalam wadah lain)")]
        public GameObject exitAreaRoot;
        [Tooltip("Icon wadah di atasnya (mis. icon bangunan TC).")]
        public Image exitAreaIcon;
        [Tooltip("Opsional: Image kecil yang mengikuti kursor saat menyeret unit dengan klik kanan.")]
        public Image dragGhost;
        [Tooltip("Ukuran icon di area keluar (exitAreaIcon), biasanya lebih kecil dari icon slot garrison. 0 = pakai iconSize.")]
        public float exitAreaIconSize = 28f;
        [Tooltip("Ukuran icon dragGhost saat menyeret unit. 0 = pakai iconSize.")]
        public float dragGhostSize = 0f;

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
            bool researchable = _building != null && !_building.IsUnderConstruction && database != null && FilterTechs(database.GetResearchableTechnologies(_building.typeId), _building.owner).Count > 0;
            _spyMode = !own1 && _building != null && !_building.IsUnderConstruction && SpyCanInspect();
            _lastSpy = !own1 && SpyCanInspect();
            bool unitsWhileBuilding = own1 && _building != null && _building.IsUnderConstruction && _building.Definition != null && _building.Definition.canProduceUnits; // pilih unit dulu selagi dibangun
            _showProd = unitsWhileBuilding || ((own1 || _spyMode) && _building != null && !_building.IsUnderConstruction && _building.Definition != null && (_building.Definition.canProduceUnits || researchable));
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
        public string sabotageMessage = "Sabotase produksi? Unit mata-mata akan terpakai.";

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

        // ---- Klik tombol produksi (hit-test manual) ----
        private bool Hit(Button b, Vector2 mouse)
        {
            if (b == null || !b.gameObject.activeInHierarchy) return false;
            Canvas canvas = b.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            return RectTransformUtility.RectangleContainsScreenPoint((RectTransform)b.transform, mouse, cam);
        }

        private float DistToCenter(Button b, Vector2 mouse)
        {
            Canvas canvas = b.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            Vector2 c = RectTransformUtility.WorldToScreenPoint(cam, ((RectTransform)b.transform).TransformPoint(((RectTransform)b.transform).rect.center));
            return (c - mouse).sqrMagnitude;
        }

        private void HandleProductionClick()
        {
            if (Mouse.current == null) return;
            if (_holdSlot >= 0) // sedang menahan tombol slot
            {
                if (Mouse.current.leftButton.isPressed)
                {
                    if (!_holdDone && Time.unscaledTime - _holdStart >= holdSeconds)
                    {
                        _holdDone = true; ClickConsumedFrame = Time.frameCount;
                        if (!TryQuickPick(_holdSlot)) OpenPicker(_holdSlot); // tidak valid: buka daftar seperti biasa
                    }
                    return;
                }
                int s = _holdSlot; _holdSlot = -1;
                if (!_holdDone) { ClickConsumedFrame = Time.frameCount; OpenPicker(s); } // klik singkat = buka daftar
                return;
            }
            if (!Mouse.current.leftButton.wasPressedThisFrame) return;
            if (!_showProd || _building == null || (!IsOwn() && !_spyMode) || productionSectionRoot == null || !productionSectionRoot.activeInHierarchy) return;
            if (UIPointerUtility.IsTopMostModal(productionSectionRoot.transform)) return;

            Vector2 mouse = Mouse.current.position.ReadValue();
            Button best = null; float bestD = float.MaxValue;
            foreach (Button b in new[] { slot1Button, slot2Button, clearProductionButton })
            {
                if (!Hit(b, mouse)) continue;
                float d = DistToCenter(b, mouse);
                if (d < bestD) { bestD = d; best = b; }
            }
            if (best == null) return;
            ClickConsumedFrame = Time.frameCount;
            if (_spyMode)
            {
                if (best == clearProductionButton && _queue != null && _queue.HasCurrent)
                {
                    if (confirmDialog != null) confirmDialog.Show(sabotageMessage, DoSabotage); else DoSabotage();
                }
                return;
            }
            if (best == slot1Button || best == slot2Button) { _holdSlot = best == slot1Button ? 0 : 1; _holdStart = Time.unscaledTime; _holdDone = false; }
            else OnClearProduction();
        }

        private void OnContainerChanged()
        {
            if (_showProd && _building != null) RefreshProducingTexts();
            RebuildContents();
            UpdateSections();
        }

        // ---------------- Isi ----------------
        private void RebuildContents()
        {
            if (_container == null) return;
            if (contentsContainer == null || contentSlotPrefab == null)
            {
                if (!_warnedContents) { _warnedContents = true; Debug.LogWarning("[BottomPanelUI] contentsContainer / contentSlotPrefab belum diisi - isi garrison tidak bisa ditampilkan."); }
                return;
            }

            int capacity = _container.Capacity;
            int shown = showEmptySlots ? Mathf.Max(capacity, _container.Contents.Count) : _container.Contents.Count; // truk yang masuk ke bangunan penuh menambah slot sementara
            while (_slots.Count < shown)
            {
                Button b = Instantiate(contentSlotPrefab, contentsContainer);
                int index = _slots.Count;
                // Tombol harus menangkap klik: latar slot wajib Raycast Target (kalau tidak, klik tembus ke map).
                if (b.targetGraphic == null)
                {
                    var bg = b.GetComponent<Image>();
                    if (bg == null) { bg = b.gameObject.AddComponent<Image>(); bg.color = new Color(1f, 1f, 1f, 0f); }
                    b.targetGraphic = bg;
                }
                b.targetGraphic.raycastTarget = true;
                _slots.Add(b); // klik ditangani manual di HandleSlotClick (hit-test kursor), tidak bergantung raycast EventSystem
            }

            if (debugContents) Debug.Log($"[BottomPanelUI] RebuildContents: isi={_container.Contents.Count}, kapasitas={capacity}, slot={_slots.Count}, tampil={shown}, section aktif={(contentsSectionRoot != null && contentsSectionRoot.activeInHierarchy)}");

            for (int i = 0; i < _slots.Count; i++)
            {
                bool active = i < shown;
                _slots[i].gameObject.SetActive(active);
                if (!active) continue;

                bool filled = i < _container.Contents.Count;
                UnitView u = filled ? _container.Contents[i] : null;
                Image icon = UnitIconUtility.EnsureIcon(_slots[i], 6f, true);
                if (icon != null)
                {
                    icon.sprite = filled && u.Definition != null ? u.Definition.GetSpriteForOwner(u.owner) : null;
                    icon.enabled = filled;
                    if (filled) { icon.gameObject.SetActive(true); Color ic = icon.color; ic.a = 1f; icon.color = ic; }
                    icon.raycastTarget = false;
                    UnitIconUtility.ApplyIconSize(icon, iconSize);
                    ApplySpentTint(icon, u);
                }
                _slots[i].interactable = filled;
                if (debugContents && filled) Debug.Log($"[BottomPanelUI] slot {i}: unit={u.unitId}, sprite={(icon != null && icon.sprite != null ? icon.sprite.name : "NULL")}, icon={(icon != null ? icon.name + " enabled=" + icon.enabled + " size=" + icon.rectTransform.rect.size : "NULL")}, slotAktif={_slots[i].gameObject.activeInHierarchy}");
                TMP_Text label = _slots[i].GetComponentInChildren<TMP_Text>(true);
                if (label != null) label.text = filled && showSlotHpText ? $"{u.currentHp}" : "";

                // Slot kosong redup, slot berisi normal.
                if (_slots[i].targetGraphic != null)
                {
                    Color bgc = _slots[i].targetGraphic.color;
                    bgc.a = filled ? 1f : emptySlotAlpha;
                    _slots[i].targetGraphic.color = bgc;
                }
            }
            RefreshSlotHp();
        }

        // Bar HP kecil di dasar slot (dibuat otomatis lewat kode); hanya tampil kalau HP unit tidak penuh.
        private class SlotBar { public GameObject root; public RectTransform fill; public Image fillImage; }
        private readonly Dictionary<Button, SlotBar> _slotBars = new Dictionary<Button, SlotBar>();

        private SlotBar EnsureSlotBar(Button slot)
        {
            if (_slotBars.TryGetValue(slot, out SlotBar bar) && bar.root != null) return bar;

            var rootGo = new GameObject("HpBar", typeof(RectTransform), typeof(Image));
            rootGo.transform.SetParent(slot.transform, false);
            var rt = (RectTransform)rootGo.transform;
            rt.anchorMin = new Vector2(0f, 0f); rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(-8f, slotHpBarHeight);
            rt.anchoredPosition = new Vector2(0f, 4f);
            var bg = rootGo.GetComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, 0.65f);
            bg.raycastTarget = false;

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(rootGo.transform, false);
            var frt = (RectTransform)fillGo.transform;
            frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero; frt.offsetMax = Vector2.zero;
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.raycastTarget = false;

            bar = new SlotBar { root = rootGo, fill = frt, fillImage = fillImg };
            _slotBars[slot] = bar;
            return bar;
        }

        private void RefreshSlotHp()
        {
            if (_container == null) return;
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i] == null || !_slots[i].gameObject.activeSelf) continue;
                UnitView u = i < _container.Contents.Count ? _container.Contents[i] : null;
                if (u != null) { Image ti = UnitIconUtility.EnsureIcon(_slots[i], 6f, true); ApplySpentTint(ti, u); }
                int max = u != null ? u.GetMaxHp() : 0;
                bool show = u != null && max > 0 && u.currentHp < max;
                if (!show)
                {
                    if (_slotBars.TryGetValue(_slots[i], out SlotBar existing) && existing.root != null) existing.root.SetActive(false);
                    continue;
                }
                SlotBar bar = EnsureSlotBar(_slots[i]);
                bar.root.SetActive(true);
                float pct = Mathf.Clamp01((float)u.currentHp / max);
                bar.fill.anchorMax = new Vector2(pct, 1f);
                bar.fillImage.color = pct > 0.6f ? hpHighColor : (pct > 0.3f ? hpMidColor : hpLowColor);
            }
        }

        private void OnSlotClicked(int index)
        {
            if (debugContents) Debug.Log($"[BottomPanelUI] slot {index} diklik");
            if (_container == null || index < 0 || index >= _container.Contents.Count || interactionController == null) return;
            interactionController.SelectUnitFromUI(_container.Contents[index]);
        }

        // ---------------- Produksi / riset (slot yang sama, antrean ProductionQueue) ----------------
        private void RefreshProduction()
        {
            if (_building == null) return;
            if (_queue != null)
            {
                int owner = _building.owner;
                Sprite s1 = _queue.CurrentTech != null ? _queue.CurrentTech.icon : (_queue.Current != null ? _queue.Current.GetSpriteForOwner(owner) : null);
                string t1 = _queue.HasCurrent ? string.Format(_queue.IsResearching ? researchTurnsFormat : turnsFormat, _queue.TurnsRemaining) : "";
                SetSlot(slot1Icon, slot1TurnsText, s1, t1, slot1IconSize);

                Sprite s2 = _queue.NextTech != null ? _queue.NextTech.icon : (_queue.Next != null ? _queue.Next.GetSpriteForOwner(owner) : null);
                SetSlot(slot2Icon, null, s2, "", slot2IconSize);
                if (slot2Button != null) slot2Button.interactable = true;
            }
            RefreshProducingTexts();
            RebuildContents();
            UpdateSections();
        }

        private void RefreshProducingTexts()
        {
            string name = idleNameString, turns = idleTurnsString, title = nowProducingString;
            bool blocked = false;
            if (_queue != null && _queue.CurrentTech != null)
            {
                name = _queue.CurrentTech.GetDisplayName();
                turns = string.Format(remainingFormat, _queue.TurnsRemaining);
                title = nowResearchingString;
                if (_queue.IsBlocked) { turns = garrisonFullText; blocked = true; }
            }
            else if (_queue != null && _queue.Current != null)
            {
                name = _queue.Current.GetDisplayName();
                turns = string.Format(remainingFormat, _queue.TurnsRemaining);
                if (_building != null && _building.IsUnderConstruction) { turns = completeBuildingFirstText; blocked = true; }
                else if (_queue.ShowsStopped) { turns = _queue.BlockedByFullGarrison ? garrisonFullText : unitCapText; blocked = true; }
            }
            if (nowProducingLabel != null) nowProducingLabel.text = title;
            if (producingNameText != null) producingNameText.text = name;
            if (producingTurnsText != null)
            {
                if (!_turnsColorCaptured) { _turnsColorCaptured = true; _turnsDefaultColor = producingTurnsText.color; }
                producingTurnsText.text = turns;
                producingTurnsText.color = blocked ? blockedColor : _turnsDefaultColor;
            }
            if (clearProductionButton != null) clearProductionButton.interactable = _queue != null && _queue.HasCurrent;
        }

        private void SetSlot(Image icon, TMP_Text turns, Sprite sprite, string turnsString, float size)
        {
            if (icon != null)
            {
                icon.sprite = sprite;
                // Jangan matikan Image kalau itu latar/targetGraphic tombolnya (tombol jadi tak bisa diklik / hilang).
                var owningBtn = icon.GetComponentInParent<Button>();
                bool isTarget = owningBtn != null && owningBtn.targetGraphic == icon;
                icon.enabled = sprite != null || isTarget;
                if (isTarget && sprite == null) icon.color = new Color(icon.color.r, icon.color.g, icon.color.b, 0f);
                else if (isTarget) icon.color = new Color(icon.color.r, icon.color.g, icon.color.b, 1f);
                icon.raycastTarget = false;
                UnitIconUtility.ApplyIconSize(icon, size > 0f ? size : iconSize);
            }
            if (turns != null) turns.text = turnsString;
        }

        private void OnClearProduction()
        {
            if (_building == null || !IsOwn() || _queue == null || !_queue.HasCurrent) return;
            if (confirmDialog != null) confirmDialog.Show(_queue.IsResearching ? cancelResearchMessage : cancelProductionMessage, DoClearProduction);
            else DoClearProduction();
        }

        private void DoClearProduction()
        {
            if (_building == null || _queue == null) return;
            _queue.ClearAll();
        }

        // Mengganti kotak 1 yang sudah berjalan beberapa giliran perlu konfirmasi; kotak 2 (antri) tidak.
        // Daftar pilihan TETAP terbuka sampai pilihan benar-benar diterapkan: kalau perlu konfirmasi (mengganti kotak 1 yang sudah
        // berjalan = progress hilang), panel baru ditutup setelah "Ya"; "Batal" membiarkan daftar tetap tampil.
        private void ApplyPick(ProductionQueue q, int slot, System.Action apply)
        {
            System.Action done = () => { apply(); if (unitPicker != null) unitPicker.Close(); };
            if (slot == 0 && q != null && q.InProgress && confirmDialog != null) confirmDialog.Show(replaceInProgressMessage, done);
            else done();
        }

        private void OpenPicker(int slot)
        {
            if (_building == null || unitPicker == null || !IsOwn()) return;
            _queue = _queue != null ? _queue : ProductionQueue.GetOrCreate(_building.gameObject);

            bool canProduce = _building.Definition != null && _building.Definition.canProduceUnits;
            List<UnitDefinition> options = new List<UnitDefinition>();
            if (canProduce)
                options = gameRules != null
                    ? gameRules.GetProducibleUnits(_building.owner, _building.typeId)
                    : (database != null ? database.GetProducibleUnits(null, _building.typeId) : options);

            ProductionQueue q = _queue;
            BuildingView pb = _building;
            List<TechnologyDefinition> techs = database != null ? FilterTechs(database.GetResearchableTechnologies(pb.typeId), pb.owner) : null;
            System.Func<UnitDefinition, bool> pickable = unit => ResearchManager.IsUnitUnlocked(unit, pb.owner) && (gameRules == null || !gameRules.IsUniqueLocked(pb.owner, unit) && !gameRules.IsUniqueInProduction(pb.owner, unit));
            UnitDefinition last = LastProductionPick.Get(pb.owner, options);
            if (last != null && !pickable(last)) last = null;
            unitPicker.OpenPicker(pickerTitle, options, def => { LastProductionPick.Set(pb.owner, def); ApplyPick(q, slot, () => q.Select(slot, def)); }, pb.owner,
                techs,
                tech => ApplyPick(q, slot, () => q.SelectTech(slot, tech)),
                tech => ResearchManager.Instance != null && ResearchManager.Instance.CanStart(pb, tech),
                options.Count == 0,
                pickable,
                tech => ResearchManager.Instance != null ? ResearchManager.Instance.GetSlotBlockReason(pb, tech) : "",
                last);
        }

        /// <summary>Tahan tombol produksi: pakai unit pilihan terakhir pemain kalau masih valid. False = tidak valid (daftar dibuka seperti biasa).</summary>
        private bool TryQuickPick(int slot)
        {
            if (_building == null || !IsOwn() || _building.Definition == null || !_building.Definition.canProduceUnits) return false;
            _queue = _queue != null ? _queue : ProductionQueue.GetOrCreate(_building.gameObject);
            BuildingView pb = _building;
            List<UnitDefinition> options = gameRules != null ? gameRules.GetProducibleUnits(pb.owner, pb.typeId) : (database != null ? database.GetProducibleUnits(null, pb.typeId) : null);
            UnitDefinition last = LastProductionPick.Get(pb.owner, options);
            if (last == null) return false;
            if (!ResearchManager.IsUnitUnlocked(last, pb.owner)) return false;
            if (gameRules != null && (gameRules.IsUniqueLocked(pb.owner, last) || gameRules.IsUniqueInProduction(pb.owner, last))) return false;
            ProductionQueue q = _queue;
            ApplyPick(q, slot, () => q.Select(slot, last));
            return true;
        }

        private int _holdSlot = -1; private float _holdStart; private bool _holdDone;
        [Tooltip("Lama menahan tombol produksi (detik) untuk memakai unit pilihan terakhir.")]
        public float holdSeconds = 0.45f;

        // Teknologi yang ditampilkan: industry level prasyaratnya sudah dimiliki (seperti unit) dan, kalau teknologi itu upgrade unit,
        // setidaknya satu unitnya milik faksi pemain (teknologi tanpa upgrade unit = umum).
        private List<TechnologyDefinition> FilterTechs(List<TechnologyDefinition> all, int owner)
        {
            var result = new List<TechnologyDefinition>();
            FactionDefinition faction = gameRules != null ? gameRules.GetFaction(owner) : null;
            foreach (TechnologyDefinition t in all)
            {
                if (t == null) continue;
                bool hidden = false;
                if (t.prerequisiteTechnologies != null && ResearchManager.Instance != null)
                    foreach (TechnologyDefinition pre in t.prerequisiteTechnologies)
                        if (pre != null && pre.isIndustryLevel && !ResearchManager.Instance.Has(owner, pre)) { hidden = true; break; }
                if (hidden) continue;
                if (faction != null && !faction.OwnsTechnology(t, gameRules != null ? gameRules.database : null)) continue;
                result.Add(t);
            }
            return result;
        }

        // ---------------- Update: refresh ringan + drag klik-kanan ----------------
        private void Update()
        {
            if (_unit == null && _building == null) return;

            if (Time.unscaledTime >= _nextRefresh)
            {
                _nextRefresh = Time.unscaledTime + 0.2f;
                if (_container != null && contentsSectionRoot != null && contentsSectionRoot.activeInHierarchy) RefreshSlotHp();
                if (_building != null && _building.IsUnderConstruction != _lastUnderConstruction) Rebuild();
                else if (!IsOwn() && SpyCanInspect() != _lastSpy) Rebuild(); // mata-mata mendekat / menjauh // konstruksi selesai: tampilkan produksi/garrison
            }

            HandleExitClick();
            HandleSlotClick();
            HandleProductionClick();
            HandleDrag();
        }

        // Klik kiri pada area keluar = pilih wadah induk (building / unit pembawa).
        private void HandleExitClick()
        {
            if (Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame) return;
            if (_container == null || exitAreaRoot == null || !exitAreaRoot.activeInHierarchy) return;
            if (UIPointerUtility.IsTopMostModal(exitAreaRoot.transform)) return;
            if (!IsOver((RectTransform)exitAreaRoot.transform, Mouse.current.position.ReadValue())) return;

            GarrisonContainer parent = _container.ParentContainer;
            if (parent == null || interactionController == null) return;
            ClickConsumedFrame = Time.frameCount;
            if (parent.HostUnit != null) interactionController.SelectUnitFromUI(parent.HostUnit);
            else if (parent.HostBuilding != null) interactionController.SelectBuildingFromUI(parent.HostBuilding);
        }

        // Klik kiri pada slot berisi = pilih unit itu. Hit-test manual (sama seperti hover/drag) supaya tetap jalan
        // walau ada Image lain di atas slot yang menangkap raycast EventSystem.
        private void HandleSlotClick()
        {
            if (Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame) return;
            if (_container == null || !IsOwn() || contentsSectionRoot == null || !contentsSectionRoot.activeInHierarchy) return;
            if (UIPointerUtility.IsTopMostModal(contentsSectionRoot.transform)) return;

            int idx = SlotUnderMouse(Mouse.current.position.ReadValue());
            if (idx < 0 || idx >= _container.Contents.Count) return;
            ClickConsumedFrame = Time.frameCount;
            OnSlotClicked(idx);
        }

        private void EndDrag()
        {
            _dragIndex = -1;
            if (dragGhost != null) dragGhost.gameObject.SetActive(false);
        }

        private void HandleDrag()
        {
            if (_container == null || Mouse.current == null || !IsOwn() || contentsSectionRoot == null || !contentsSectionRoot.activeInHierarchy)
            {
                if (_dragIndex >= 0) EndDrag();
                return;
            }

            Vector2 mouse = Mouse.current.position.ReadValue();
            if (Mouse.current.rightButton.wasPressedThisFrame)
            {
                int idx = SlotUnderMouse(mouse);
                _dragIndex = idx >= 0 && idx < _container.Contents.Count ? idx : -1;
            }
            if (_dragIndex < 0) return;

            if (_dragIndex >= _container.Contents.Count) { EndDrag(); return; }

            if (dragGhost != null)
            {
                UnitView dragged = _container.Contents[_dragIndex];
                dragGhost.sprite = dragged != null && dragged.Definition != null ? dragged.Definition.GetSpriteForOwner(dragged.owner) : null;
                dragGhost.enabled = dragGhost.sprite != null;
                dragGhost.raycastTarget = false;
                if (!_ghostDetached)
                {
                    // Pindahkan ke root Canvas supaya tidak ikut tersembunyi / ter-layout oleh panel (unit vs bangunan).
                    _ghostDetached = true;
                    Canvas gc = dragGhost.GetComponentInParent<Canvas>(true);
                    if (gc != null && dragGhost.transform.parent != gc.rootCanvas.transform) dragGhost.transform.SetParent(gc.rootCanvas.transform, true);
                    var le = dragGhost.GetComponent<LayoutElement>();
                    if (le != null) le.ignoreLayout = true;
                    var cg = dragGhost.GetComponent<CanvasGroup>();
                    if (cg == null) cg = dragGhost.gameObject.AddComponent<CanvasGroup>();
                    cg.blocksRaycasts = false; cg.interactable = false;
                }
                UnitIconUtility.ApplyIconSize(dragGhost, dragGhostSize > 0f ? dragGhostSize : iconSize);
                dragGhost.transform.SetAsLastSibling();
                dragGhost.transform.position = mouse;
                dragGhost.gameObject.SetActive(true);
            }

            if (Mouse.current.rightButton.wasReleasedThisFrame) { Drop(mouse); EndDrag(); }
            else if (!Mouse.current.rightButton.isPressed) EndDrag();
        }

        private void Drop(Vector2 mouse)
        {
            if (_container == null || _dragIndex < 0 || _dragIndex >= _container.Contents.Count) return;
            UnitView dragged = _container.Contents[_dragIndex];

            // 1) Area keluar: pindah ke wadah di atas pembawa ini.
            if (exitAreaRoot != null && exitAreaRoot.activeInHierarchy && IsOver((RectTransform)exitAreaRoot.transform, mouse))
            {
                GarrisonContainer parent = _container.ParentContainer;
                if (parent != null && _container.TryTransfer(dragged, parent)) AfterTransfer(dragged);
                return;
            }

            int over = SlotUnderMouse(mouse);
            if (over < 0 || over == _dragIndex) return;

            // 2) Slot berisi unit berkapasitas: masukkan ke dalamnya.
            if (over < _container.Contents.Count)
            {
                UnitView target = _container.Contents[over];
                if (target != null && target != dragged && target.Definition != null && target.Definition.garrisonCapacity > 0)
                {
                    GarrisonContainer tc = GarrisonContainer.GetOrCreate(target.gameObject);
                    if (_container.TryTransfer(dragged, tc)) { AfterTransfer(dragged); return; }
                }
            }

            // 3) Selain itu: tukar posisi dengan unit di slot itu (slot kosong diabaikan).
            if (over < _container.Contents.Count) _container.Move(_dragIndex, over);
        }

        // Kalau unit yang dipindah sedang dipilih, panel harus menampilkan wadah barunya.
        private void AfterTransfer(UnitView moved)
        {
            if (_unit == moved) Rebuild();
        }

        private static bool IsOver(RectTransform rt, Vector2 mouse)
        {
            Canvas canvas = rt.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            return RectTransformUtility.RectangleContainsScreenPoint(rt, mouse, cam);
        }

        private int SlotUnderMouse(Vector2 mouse)
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                if (!_slots[i].gameObject.activeInHierarchy) continue;
                Canvas canvas = _slots[i].GetComponentInParent<Canvas>();
                Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
                if (RectTransformUtility.RectangleContainsScreenPoint((RectTransform)_slots[i].transform, mouse, cam)) return i;
            }
            return -1;
        }

        // ---------------- util ----------------
    }
}