// UnitListPanelUI.cs
// Letakkan di: Assets/Scripts/Map/UnitListPanelUI.cs (folder mana pun di luar "Editor")
//
// Panel daftar unit yang dipakai bersama untuk:
//   - Kamus Unit (menu): OpenDictionary() - daftar semua unit & teknologi.
//   - Pemilih produksi (bangunan produksi): OpenPicker(judul, daftar, onPick) - klik unit = pilih & tutup.
// Hover (atau klik di mode kamus) sebuah unit menampilkan detail statnya di detailText.
//
// Setup (susun sendiri di Canvas, lalu drag):
//   panelRoot (+ Image latar penuh layar agar klik tidak tembus), closeButton,
//   entryContainer (Layout Group), entryPrefab = Button berisi: 1 Image icon (selain Image tombol itu sendiri)
//   dan 1 TMP_Text nama. Opsional: detailText, tombol ganti daftar (switchListButton) dan tombol filter (factionButton / categoryButton).

using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Game.Map
{
    public class UnitListPanelUI : MonoBehaviour
    {
        public GameDatabase database;
        public GameObject panelRoot;
        public Button closeButton;

        public Transform entryContainer;
        [Tooltip("Button: 1 Image icon (bukan Image tombolnya sendiri) + 1 TMP_Text nama.")]
        public Button entryPrefab;
        public float iconSize = 40f;

        [Tooltip("Opsional: KLIK KANAN pada unit di daftar membuka panel info lengkap dengan stat ASLI definisinya.")]
        public UnitFullInfoPanelUI fullInfoPanel;

        [Tooltip("Opsional: detail unit yang sedang di-hover/dipilih.")]
        public TMP_Text detailText;

        public string researchTurnsFormat = "{0} giliran";
        public string unitTurnsFormat = "{0}";
        [Tooltip("Teks di bawah nama unit: peningkatan yang tersedia. {0} = nama teknologi upgrade.")]
        public string upgradeFormat = "Upgrade: {0}";
        [Tooltip("Teks di bawah nama unit/teknologi yang belum bisa dipakai. {0} = teknologi yang kurang.")]
        public string requireFormat = "Butuh: {0}";
        [Tooltip("Warna teks syarat / alasan yang belum terpenuhi (di bawah nama).")]
        public Color requirementColor = new Color(0.85f, 0.15f, 0.15f);
        public string researchingText = "Already in progress";

        [Header("Tampilan icon saja")]
        [Tooltip("Tombol untuk berganti antara daftar lengkap dan daftar icon saja.")]
        public Button iconOnlyToggleButton;
        [Tooltip("Area daftar yang terlihat (RectTransform, mis. sampai batas abu-abu). Entry container dijadikan anak area ini dan digeser lewat kode; area ini otomatis diberi RectMask2D.")]
        public RectTransform viewportArea;
        [Tooltip("Scrollbar vertikal bawaan (tanpa ScrollRect). Roda mouse juga menggulir daftar saat kursor di atas area.")]
        public Scrollbar scrollbar;
        public float wheelStep = 60f;
        [Tooltip("Opsional: satu tombol untuk berganti Unit <-> Teknologi (di bagian paling bawah panel). Labelnya menampilkan tujuan pergantian.")]
        public Button switchListButton;
        public TMP_Text switchListLabel;
        public string showTechsLabel = "Techs";
        public string showUnitsLabel = "Units";
        [Tooltip("Ukuran tiap entri di mode icon saja (GridLayoutGroup.cellSize / LayoutElement diubah otomatis).")]
        public Vector2 iconOnlyEntrySize = new Vector2(64, 64);
        [Tooltip("Opsional: prefab tombol KHUSUS mode icon saja (1 Button + 1 Image icon anak; gambar tombolnya bisa beda dari daftar biasa). Kosong = memakai entryPrefab yang disederhanakan.")]
        public Button iconOnlyEntryPrefab;
        [Header("Tooltip hover (mode icon saja)")]
        [Tooltip("Opsional: objek tooltip buatanmu (di Canvas). Kosong = dibuat otomatis.")]
        public GameObject tooltipRoot;
        public TMP_Text tooltipText;
        public Vector2 tooltipOffset = new Vector2(16f, -16f);
        public string tooltipTurnsFormat = "{0} giliran";
        public float iconOnlyIconSize = 48f;

        private struct Entry
        {
            public UnitDefinition unit;
            public TechnologyDefinition tech;
            public BuildingDefinition building; // hanya mode kamus
        }

        /// <summary>Tombol filter kamus: hanya icon (teks "All" kalau tidak ada filter).</summary>
        [Serializable]
        public class FilterButton
        {
            public Button button;
            [Tooltip("Image icon pilihan aktif (disembunyikan saat \"All\").")] public Image icon;
            [Tooltip("Teks \"All\" (hanya tampil saat tidak ada filter).")] public TMP_Text label;
        }

        private struct FilterOption { public string name; public Sprite icon; }

        [Header("Filter kamus (2 tombol, 1 panel dropdown bersama yang membuka ke atas)")]
        public FilterButton factionButton;
        public FilterButton categoryButton;
        [Tooltip("Panel dropdown SATU untuk kedua tombol (diletakkan di atas tombol; posisinya disejajarkan otomatis dengan tombol yang ditekan).")]
        public GameObject dropdownRoot;
        [Tooltip("Tempat opsi dibuat (kosong = dropdownRoot). Beri Vertical Layout Group; kalau belum ada, dibuat otomatis.")]
        public Transform dropdownContainer;
        [Tooltip("Button opsi: 1 TMP_Text anak (nama) + 1 Image icon anak.")]
        public Button dropdownOptionPrefab;
        public bool alignDropdownToButton = true;
        [Tooltip("Jarak (satuan dunia/piksel Canvas Overlay) antara dasar dropdown dan sisi atas tombol filter.")]
        public float dropdownGap = 4f;
        [Tooltip("Icon tiap kategori, urutan: Infantry, Tanks, AA & Artillery, Buildings, Others.")]
        public Sprite[] categoryIcons = new Sprite[5];
        public string allLabel = "All";
        public string allFactionsLabel = "All";
        public string allCategoriesLabel = "All";
        private FactionDefinition _factionFilter;
        private bool _dictionary;

        private readonly List<Button> _entries = new List<Button>();
        private readonly List<Entry> _entryDefs = new List<Entry>();
        private List<UnitDefinition> _source = new List<UnitDefinition>();
        private List<TechnologyDefinition> _techSource = new List<TechnologyDefinition>();
        private Action<UnitDefinition> _onPick;
        private Action<TechnologyDefinition> _onPickTech;
        private Func<TechnologyDefinition, bool> _techPickable;
        private Func<UnitDefinition, bool> _unitPickable;
        private UnitDefinition _blinkUnit; // unit pilihan terakhir pemain: berkedip lembut di daftar (null = tidak ada, mis. kamus)
        private Func<TechnologyDefinition, string> _techNote;
        private int _pressIndex = -1;
        private Vector2 _pressPos;
        private bool _showTechs;
        private UnitGroup? _filter;
        private int _owner;
        private bool _iconOnly;
        [Tooltip("Gelapkan & blokir UI lain saat panel terbuka. Matikan di menu utama supaya tombol sidebar tetap bisa ditekan.")]
        public bool blockOtherInput = true;
        [Tooltip("Teks pengganti sub-judul unit unik (Unique unit) yang sudah ada.")]
        public string alreadyProducedText = "Already produced";
        [Tooltip("Unit unik sedang diproduksi di bangunan lain.")]
        public string alreadyInProgressText = "Already in progress";
        private readonly ModalBlocker _blocker = new ModalBlocker();
        private bool _layoutCaptured;
        private Button _poolPrefab;
        private Vector2 _normalCell;
        private Vector2 _normalEntrySize;

        public bool IsOpen => panelRoot != null && panelRoot.activeSelf;
        private bool _wantOpen;
        /// <summary>Panel root (untuk animasi geser dari luar).</summary>
        public GameObject PanelRoot => panelRoot;

        private void Awake()
        {
            if (panelRoot != null)
            {
                if (panelRoot.GetComponent<UIBlocksWorldClicks>() == null) panelRoot.AddComponent<UIBlocksWorldClicks>();
                if (!_wantOpen) panelRoot.SetActive(false); // Awake bisa berjalan SAAT panel baru diaktifkan pertama kali: jangan langsung dimatikan lagi
            }
            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (scrollbar != null) scrollbar.onValueChanged.AddListener(OnScrollbarChanged);
            if (iconOnlyToggleButton != null) iconOnlyToggleButton.onClick.AddListener(() => { _iconOnly = !_iconOnly; Rebuild(); });
            if (switchListButton != null) switchListButton.onClick.AddListener(() => ShowTab(_showTechs));
        }

        /// <summary>Kamus (menu): semua unit + tab teknologi (semua teknologi, hanya info).</summary>
        public void OpenDictionary(int owner = 0)
        {
            if (database == null) { Debug.LogWarning("[UnitListPanelUI] database belum diisi."); return; }
            Open("", database.GetUnits(), null, owner, database.technologies, null, null, false, true);
        }

        /// <summary>Pemilih produksi unit; kalau techs diisi, tombol tab bawah bisa berganti ke daftar riset bangunan itu.</summary>
        public void OpenPicker(string title, List<UnitDefinition> units, Action<UnitDefinition> onPick, int owner,
                               List<TechnologyDefinition> techs = null, Action<TechnologyDefinition> onPickTech = null,
                               Func<TechnologyDefinition, bool> techPickable = null, bool startOnTechs = false,
                               Func<UnitDefinition, bool> unitPickable = null,
                               Func<TechnologyDefinition, string> techNote = null,
                               UnitDefinition blinkUnit = null)
        {
            _blinkUnit = blinkUnit;
            _unitPickable = unitPickable;
            _techNote = techNote;
            Open(title, units, onPick, owner, techs, onPickTech, techPickable, startOnTechs, false);
        }

        /// <summary>Daftar teknologi yang sudah selesai milik pemain (tombol Techs). Hanya info, tanpa tab.</summary>
        public void OpenTechList(List<TechnologyDefinition> techs, int owner)
        {
            Open("", new List<UnitDefinition>(), null, owner, techs, null, null, true, false, techOnly: true);
        }

        private void Open(string title, List<UnitDefinition> units, Action<UnitDefinition> onPick, int owner,
                          List<TechnologyDefinition> techs, Action<TechnologyDefinition> onPickTech,
                          Func<TechnologyDefinition, bool> techPickable, bool startOnTechs, bool dictionary, bool techOnly = false)
        {
            _dictionary = dictionary;
            if (dictionary || onPick == null) _blinkUnit = null;
            _factionFilter = null;
            SetupFilterMenus();
            _source = units ?? new List<UnitDefinition>();
            _techSource = techs ?? new List<TechnologyDefinition>();
            _onPick = onPick;
            _onPickTech = onPickTech;
            _techPickable = techPickable;
            _owner = owner;
            _filter = null;
            _wantOpen = true;
            if (panelRoot != null) { panelRoot.SetActive(true); if (blockOtherInput) _blocker.Show(panelRoot); }

            bool showTabs = !techOnly && (dictionary || (_techSource.Count > 0 && (onPick != null || onPickTech != null)));
            PrepareScrollbar();
            if (switchListButton != null) switchListButton.gameObject.SetActive(showTabs);
            if (detailText != null) detailText.text = "";
            ShowTab(!startOnTechs);
        }

        // ---- Dropdown filter bersama ----
        private bool _menusWired;
        private int _openMenu;      // 0 = tertutup, 1 = faksi, 2 = kategori
        private int _menuKind;      // menu terakhir yang dibuka (tetap ada sesaat setelah ditutup)
        private int _factionSel, _categorySel;
        private readonly List<FilterOption> _factionOpts = new List<FilterOption>();
        private readonly List<FilterOption> _categoryOpts = new List<FilterOption>();
        private readonly List<Button> _ddButtons = new List<Button>();

        private void SetupFilterMenus()
        {
            if (!_menusWired)
            {
                _menusWired = true;
                if (factionButton != null && factionButton.button != null) factionButton.button.onClick.AddListener(() => ToggleMenu(1));
                if (categoryButton != null && categoryButton.button != null) categoryButton.button.onClick.AddListener(() => ToggleMenu(2));
            }
            if (dropdownRoot != null) dropdownRoot.SetActive(false);
            _openMenu = 0;

            _factionOpts.Clear();
            _factionOpts.Add(new FilterOption { name = allFactionsLabel, icon = null });
            if (database != null && database.factions != null)
                foreach (FactionDefinition f in database.factions) _factionOpts.Add(new FilterOption { name = f != null ? f.GetDisplayName() : "-", icon = f != null ? f.icon : null });
            _categoryOpts.Clear();
            _categoryOpts.Add(new FilterOption { name = allCategoriesLabel, icon = null });
            for (int i = 0; i < UnitGroups.All.Length; i++)
                _categoryOpts.Add(new FilterOption { name = UnitGroups.GetLabel(UnitGroups.All[i]), icon = categoryIcons != null && i < categoryIcons.Length ? categoryIcons[i] : null });
            _factionSel = _categorySel = 0;
            RefreshFilterButton(factionButton, _factionOpts, 0);
            RefreshFilterButton(categoryButton, _categoryOpts, 0);
        }

        // Tombol: icon saja; "All" (atau opsi tanpa icon) ditulis sebagai teks.
        private void RefreshFilterButton(FilterButton fb, List<FilterOption> opts, int sel)
        {
            if (fb == null) return;
            FilterOption o = opts[Mathf.Clamp(sel, 0, opts.Count - 1)];
            bool showIcon = sel > 0 && o.icon != null;
            if (fb.icon != null) { fb.icon.sprite = o.icon; fb.icon.enabled = showIcon; fb.icon.raycastTarget = false; }
            if (fb.label != null) { fb.label.gameObject.SetActive(!showIcon); fb.label.text = sel <= 0 ? allLabel : o.name; }
        }

        private void ToggleMenu(int which)
        {
            if (_openMenu == which) { CloseMenu(); return; }
            OpenMenu(which);
        }

        private void OpenMenu(int which)
        {
            Transform parent = dropdownContainer != null ? dropdownContainer : (dropdownRoot != null ? dropdownRoot.transform : null);
            if (parent == null || dropdownOptionPrefab == null) { Debug.LogWarning("[UnitListPanelUI] dropdownRoot / dropdownOptionPrefab belum diisi."); return; }
            if (parent.GetComponent<LayoutGroup>() == null)
            {
                var v = parent.gameObject.AddComponent<VerticalLayoutGroup>();
                v.childControlWidth = true; v.childControlHeight = false; v.childForceExpandWidth = true; v.childForceExpandHeight = false; // tinggi opsi = tinggi prefab
            }
            _openMenu = which; _menuKind = which;
            List<FilterOption> opts = which == 1 ? _factionOpts : _categoryOpts;
            while (_ddButtons.Count < opts.Count)
            {
                Button b = Instantiate(dropdownOptionPrefab, parent);
                int index = _ddButtons.Count;
                if (b.targetGraphic != null) b.targetGraphic.raycastTarget = true;
                // Pertahankan tinggi prefab walau parent punya layout group yang mengontrol tinggi.
                var le = b.GetComponent<LayoutElement>();
                if (le == null) le = b.gameObject.AddComponent<LayoutElement>();
                float ph = ((RectTransform)dropdownOptionPrefab.transform).rect.height;
                if (ph <= 0f) ph = ((RectTransform)dropdownOptionPrefab.transform).sizeDelta.y;
                if (ph > 0f) { le.minHeight = ph; le.preferredHeight = ph; }
                b.onClick.AddListener(() => OnOptionClicked(index));
                _ddButtons.Add(b);
            }
            for (int i = 0; i < _ddButtons.Count; i++)
            {
                bool on = i < opts.Count;
                _ddButtons[i].gameObject.SetActive(on);
                if (!on) continue;
                TMP_Text t = _ddButtons[i].GetComponentInChildren<TMP_Text>(true);
                if (t != null) t.text = opts[i].name;
                Image icon = UnitIconUtility.FindIconImage(_ddButtons[i].transform, _ddButtons[i].targetGraphic, false);
                if (icon != null) { icon.sprite = opts[i].icon; icon.enabled = opts[i].icon != null; icon.raycastTarget = false; }
            }

            dropdownRoot.SetActive(true);
            dropdownRoot.transform.SetAsLastSibling();
            FilterButton fb = which == 1 ? factionButton : categoryButton;
            // Tinggi panel disesuaikan jumlah opsi supaya tumbuh ke ATAS dari tombol (pivot bawah); urutan opsi tetap atas -> bawah.
            var lg = parent.GetComponent<VerticalLayoutGroup>();
            float optH = ((RectTransform)dropdownOptionPrefab.transform).rect.height;
            if (optH <= 0f) optH = ((RectTransform)dropdownOptionPrefab.transform).sizeDelta.y;
            float spacing = lg != null ? lg.spacing : 0f;
            float padV = lg != null ? lg.padding.top + lg.padding.bottom : 0f;
            float total = opts.Count * optH + Mathf.Max(0, opts.Count - 1) * spacing + padV;
            if (lg != null) lg.childAlignment = TextAnchor.UpperCenter;
            var rootRt = (RectTransform)dropdownRoot.transform;
            if (rootRt.anchorMin.y == rootRt.anchorMax.y) rootRt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, total);
            if (parent is RectTransform prt)
            {
                if (prt != rootRt && prt.anchorMin.y == prt.anchorMax.y) prt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, total);
                LayoutRebuilder.ForceRebuildLayoutImmediate(prt);
            }

            _liftFilterButton = fb;
            // Posisi dropdown TIDAK diubah skrip: atur sendiri posisi container/root di Inspector (kedua filter memakai posisi tengah yang sama).
        }

        private bool _ddBaseSaved;
        private Vector2 _ddBaseAnchored, _ddBaseSize;
        private Vector3 _ddBaseLocalPos;
        private Vector2 _ddBasePivot;

        // Posisi/ukuran dropdown dari Inspector disimpan SEKALI dan dipulihkan tiap kali dibuka, supaya koreksi tidak menumpuk (naik terus).
        private void RestoreDropdownBase()
        {
            var rt = (RectTransform)dropdownRoot.transform;
            if (!_ddBaseSaved)
            {
                _ddBaseSaved = true;
                _ddBaseAnchored = rt.anchoredPosition; _ddBaseSize = rt.sizeDelta; _ddBaseLocalPos = rt.localPosition; _ddBasePivot = rt.pivot;
            }
            else
            {
                rt.pivot = _ddBasePivot; rt.sizeDelta = _ddBaseSize; rt.anchoredPosition = _ddBaseAnchored; rt.localPosition = _ddBaseLocalPos;
            }
        }

        private FilterButton _liftFilterButton;
        private int _liftPending;
        private Vector3 _ddBase;

        private void ApplyDropdownLift()
        {
            FilterButton fb = _liftFilterButton;
            return; // dinonaktifkan: posisi dropdown diatur manual di Inspector
#pragma warning disable CS0162
            if (!alignDropdownToButton || fb == null || fb.button == null || dropdownRoot == null || !dropdownRoot.activeInHierarchy) return;
            dropdownRoot.transform.position = _ddBase; // reset dulu supaya idempotent
            var cs = new Vector3[4];
            float lowest = float.MaxValue;
            foreach (RectTransform r in dropdownRoot.GetComponentsInChildren<RectTransform>(false))
            {
                r.GetWorldCorners(cs);
                lowest = Mathf.Min(lowest, cs[0].y);
            }
            ((RectTransform)fb.button.transform).GetWorldCorners(cs);
            float buttonTop = cs[1].y;
            float lift = buttonTop + dropdownGap - lowest;
            // Absolut (dua arah): sisi terbawah isi dropdown selalu persis dropdownGap di atas tombol filter - tidak menumpuk & gap berpengaruh.
            if (Mathf.Abs(lift) > 0.001f) dropdownRoot.transform.position += new Vector3(0f, lift, 0f);
#pragma warning restore CS0162
        }

        private bool OverDropdownViaRaycast(Vector2 mouse)
        {
            if (UnityEngine.EventSystems.EventSystem.current == null || dropdownRoot == null) return false;
            var ped = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current) { position = mouse };
            var results = new List<UnityEngine.EventSystems.RaycastResult>();
            UnityEngine.EventSystems.EventSystem.current.RaycastAll(ped, results);
            foreach (var r in results)
                if (r.gameObject != null && (r.gameObject.transform.IsChildOf(dropdownRoot.transform) || (dropdownContainer != null && r.gameObject.transform.IsChildOf(dropdownContainer)))) return true;
            return false;
        }

        private void CloseMenu()
        {
            _openMenu = 0;
            foreach (Button b in _ddButtons) if (b != null) b.gameObject.SetActive(false);
            if (dropdownRoot != null) dropdownRoot.SetActive(false);
        }

        private void OnOptionClicked(int index)
        {
            if (_menuKind == 1)
            {
                _factionSel = index;
                _factionFilter = index <= 0 || database == null || database.factions == null || index - 1 >= database.factions.Count ? null : database.factions[index - 1];
                RefreshFilterButton(factionButton, _factionOpts, index);
            }
            else if (_menuKind == 2)
            {
                _categorySel = index;
                _filter = index <= 0 ? (UnitGroup?)null : UnitGroups.All[index - 1];
                RefreshFilterButton(categoryButton, _categoryOpts, index);
            }
            CloseMenu();
            Rebuild();
        }

        private bool PointInRect(RectTransform rt, Vector2 mouse)
        {
            if (rt == null || !rt.gameObject.activeInHierarchy) return false;
            Canvas c = rt.GetComponentInParent<Canvas>();
            Camera cam = c != null && c.renderMode != RenderMode.ScreenSpaceOverlay ? c.worldCamera : null;
            return RectTransformUtility.RectangleContainsScreenPoint(rt, mouse, cam);
        }

        private bool OverFilterUi(Vector2 mouse)
        {
            return PointInRect(dropdownRoot != null ? (RectTransform)dropdownRoot.transform : null, mouse)
                || PointInRect(factionButton != null && factionButton.button != null ? (RectTransform)factionButton.button.transform : null, mouse)
                || PointInRect(categoryButton != null && categoryButton.button != null ? (RectTransform)categoryButton.button.transform : null, mouse);
        }

        public void Close()
        {
            CloseMenu();
            _onPick = null;
            _onPickTech = null;
            _techPickable = null;
            _unitPickable = null;
            _techNote = null;
            _blocker.Hide();
            _wantOpen = false;
            if (tooltipRoot != null && _tooltipShown) { _tooltipShown = false; tooltipRoot.SetActive(false); }
            if (panelRoot != null) panelRoot.SetActive(false);
        }

        private void ShowTab(bool units)
        {
            _showTechs = !units;
            if (switchListLabel != null) switchListLabel.text = _showTechs ? showUnitsLabel : showTechsLabel;
            bool showFilters = _dictionary; // tombol filter hanya di mode kamus
            if (factionButton != null && factionButton.button != null) factionButton.button.gameObject.SetActive(showFilters);
            if (categoryButton != null && categoryButton.button != null) categoryButton.button.gameObject.SetActive(showFilters && units); // teknologi: hanya filter faksi
            CloseMenu();
            if (entryContainer != null) entryContainer.gameObject.SetActive(true);
            Rebuild();
        }

        // Teknologi lolos filter faksi bila ada unit faksi itu yang membutuhkannya atau di-upgrade olehnya.
        private static int EntryRank(Entry e)
        {
            if (e.building != null) return 4;
            if (e.unit == null) return 5;
            switch (e.unit.GetGroup())
            {
                case UnitGroup.Infantry: return 0;
                case UnitGroup.Tanks: return 1;
                case UnitGroup.ArtilleryAA: return 2;
                case UnitGroup.Buildings: return 4;
                default: return 3; // kendaraan lain
            }
        }

        private bool TechMatchesFilter(TechnologyDefinition t)
        {
            if (_factionFilter == null) return true; // teknologi hanya difilter per faksi
            return _factionFilter.OwnsTechnology(t, database);
        }

        private void Rebuild()
        {
            _entryDefs.Clear();
            if (iconOnlyToggleButton != null) iconOnlyToggleButton.gameObject.SetActive(true);
            if (_showTechs)
            {
                foreach (TechnologyDefinition t in _techSource)
                {
                    if (t == null) continue;
                    if (_onPickTech != null && Done(t)) continue; // yang sudah diriset ada di panel Techs (yang sedang diriset tetap tampil)
                    if (!TechMatchesFilter(t)) continue;
                    _entryDefs.Add(new Entry { tech = t });
                }
            }
            else
            {
                foreach (UnitDefinition u in _source)
                    if (u != null && (!_filter.HasValue || u.GetGroup() == _filter.Value) && (_factionFilter == null || _factionFilter.HasUnit(u)) && ShouldListUnit(u)) _entryDefs.Add(new Entry { unit = u });
                if (_dictionary && database != null)
                    foreach (BuildingDefinition b in database.GetBuildings(_filter, _factionFilter)) _entryDefs.Add(new Entry { building = b });
            }

            // Urutan tetap: infantry, tank, artileri, kendaraan lain, bangunan - semua faksi per kategori dulu sebelum kategori berikutnya.
            // Stabil (urutan di database dipertahankan dalam satu kategori), jadi tidak berubah walau isi database bertambah tidak berurutan.
            if (!_showTechs)
            {
                var sorted = new List<Entry>(System.Linq.Enumerable.OrderBy(_entryDefs, e => EntryRank(e)));
                _entryDefs.Clear();
                _entryDefs.AddRange(sorted);
            }

            if (entryContainer == null || entryPrefab == null) return;

            Button prefab = _iconOnly && iconOnlyEntryPrefab != null ? iconOnlyEntryPrefab : entryPrefab;
            if (_poolPrefab != prefab)
            {
                foreach (Button old in _entries) if (old != null) Destroy(old.gameObject);
                _entries.Clear();
                _poolPrefab = prefab;
            }
            while (_entries.Count < _entryDefs.Count)
            {
                Button b = Instantiate(prefab, entryContainer);
                if (b.targetGraphic != null) b.targetGraphic.raycastTarget = true;
                _entries.Add(b); // klik ditangani manual di Update (hit-test kursor) supaya tidak terhalang ScrollRect / Image lain
            }

            CaptureLayout();
            GridLayoutGroup grid = EnsureGridLayout();
            EnsureScroll(grid, _entryDefs.Count);

            for (int i = 0; i < _entries.Count; i++)
            {
                bool active = i < _entryDefs.Count;
                _entries[i].gameObject.SetActive(active);
                if (!active) continue;

                Entry e = _entryDefs[i];
                ListEntryView view = ListEntryView.Ensure(_entries[i]);
                var rt = (RectTransform)_entries[i].transform;
                var le = _entries[i].GetComponent<LayoutElement>();
                if (_iconOnly)
                {
                    if (le != null) { le.preferredWidth = iconOnlyEntrySize.x; le.preferredHeight = iconOnlyEntrySize.y; le.minWidth = iconOnlyEntrySize.x; le.minHeight = iconOnlyEntrySize.y; }
                    else if (grid == null) rt.sizeDelta = iconOnlyEntrySize;
                }
                else
                {
                    if (le != null) { le.preferredWidth = _normalEntrySize.x; le.preferredHeight = _normalEntrySize.y; le.minWidth = -1; le.minHeight = -1; }
                    else if (grid == null) rt.sizeDelta = _normalEntrySize;
                }

                Sprite sprite;
                string name, sub, turns;
                bool warn = false;
                if (e.unit != null)
                {
                    _entries[i].interactable = _onPick == null || ((_unitPickable == null || _unitPickable(e.unit)) && ResearchManager.IsUnitUnlocked(e.unit, _owner));
                    sprite = e.unit.GetSpriteForOwner(_owner);
                    name = e.unit.GetDisplayName();
                    sub = BuildUnitSub(e.unit, out warn);
                    turns = string.Format(unitTurnsFormat, Mathf.Max(1, e.unit.cost));
                }
                else if (e.building != null)
                {
                    _entries[i].interactable = true;
                    sprite = e.building.GetSpriteForOwner(_owner);
                    name = e.building.GetDisplayName();
                    sub = "";
                    turns = string.Format(unitTurnsFormat, Mathf.Max(1, e.building.cost));
                }
                else
                {
                    bool pickable = _onPickTech == null || _techPickable == null || _techPickable(e.tech);
                    _entries[i].interactable = pickable;
                    sprite = e.tech.icon;
                    name = e.tech.GetDisplayName();
                    string note = _onPickTech != null && !pickable ? GetTechNote(e.tech, out warn) : "";
                    sub = !string.IsNullOrEmpty(note) ? note : (e.tech.description ?? "");
                    turns = string.Format(researchTurnsFormat, Mathf.Max(1, e.tech.researchTurns));
                }

                view.SetIconOnlyLayout(_iconOnly, iconOnlyEntryPrefab == null);
                if (view.icon != null)
                {
                    view.icon.sprite = sprite;
                    view.icon.enabled = sprite != null;
                    view.icon.raycastTarget = false;
                    UnitIconUtility.ApplyIconSize(view.icon, _iconOnly ? iconOnlyIconSize : iconSize);
                }
                view.SetTexts(name, sub, turns);
                view.SetSubWarning(warn, requirementColor);
                view.SetTextsVisible(!_iconOnly);
            }
        }

        // Pastikan scrollbar tampil: aktif, tidak di dalam viewport (tertutup mask / daftar), di urutan paling depan,
        // semua Graphic-nya aktif, dan punya handle (dibuat otomatis kalau Handle Rect belum diisi).
        private void PrepareScrollbar()
        {
            if (scrollbar == null) return;
            var sbRt = (RectTransform)scrollbar.transform;
            if (viewportArea != null && sbRt.IsChildOf(viewportArea)) sbRt.SetParent(viewportArea.parent, true);
            scrollbar.gameObject.SetActive(true);
            sbRt.SetAsLastSibling();
            foreach (Graphic g in scrollbar.GetComponentsInChildren<Graphic>(true)) { g.enabled = true; g.gameObject.SetActive(true); }

            if (scrollbar.handleRect == null)
            {
                var area = new GameObject("Sliding Area", typeof(RectTransform)).GetComponent<RectTransform>();
                area.SetParent(sbRt, false);
                area.anchorMin = Vector2.zero; area.anchorMax = Vector2.one; area.offsetMin = area.offsetMax = Vector2.zero;
                var handle = new GameObject("Handle", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
                handle.SetParent(area, false);
                handle.anchorMin = Vector2.zero; handle.anchorMax = Vector2.one; handle.offsetMin = handle.offsetMax = Vector2.zero;
                var img = handle.GetComponent<Image>(); img.color = new Color(0.8f, 0.8f, 0.8f, 1f);
                scrollbar.handleRect = handle;
                scrollbar.targetGraphic = img;
                if (sbRt.GetComponent<Image>() == null) sbRt.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.35f);
            }
            if (scrollbar.targetGraphic == null && scrollbar.handleRect != null) scrollbar.targetGraphic = scrollbar.handleRect.GetComponent<Graphic>();
            scrollbar.interactable = true;
        }

        // ---------------- Scroll (Scrollbar bawaan, tanpa ScrollRect) ----------------
        private float _scrollOffset;     // piksel yang sudah tergulir dari atas
        private float _contentHeight;

        private float MaxScroll => viewportArea != null ? Mathf.Max(0f, _contentHeight - viewportArea.rect.height) : 0f;

        private void EnsureScroll(GridLayoutGroup grid, int count)
        {
            if (viewportArea == null || grid == null) return;

            if (viewportArea.GetComponent<RectMask2D>() == null && viewportArea.GetComponent<Mask>() == null) viewportArea.gameObject.AddComponent<RectMask2D>();
            var ec = (RectTransform)entryContainer;
            if (!ec.IsChildOf(viewportArea)) ec.SetParent(viewportArea, false);
            foreach (ContentSizeFitter f in entryContainer.GetComponents<ContentSizeFitter>()) f.enabled = false;
            foreach (ScrollRect sr in entryContainer.GetComponentsInParent<ScrollRect>(true)) sr.enabled = false; // tidak dipakai

            float width = Mathf.Max(1f, viewportArea.rect.width);
            int rows = count;
            if (_iconOnly)
            {
                int cols = Mathf.Max(1, Mathf.FloorToInt((width - grid.padding.horizontal + grid.spacing.x) / Mathf.Max(1f, grid.cellSize.x + grid.spacing.x)));
                rows = Mathf.CeilToInt(count / (float)cols);
            }
            _contentHeight = (rows > 0 ? rows * grid.cellSize.y + (rows - 1) * grid.spacing.y : 0f) + grid.padding.vertical;

            ec.anchorMin = new Vector2(0f, 1f);
            ec.anchorMax = new Vector2(1f, 1f);
            ec.pivot = new Vector2(0.5f, 1f);
            ec.sizeDelta = new Vector2(0f, _contentHeight);
            float target = 0f;
            if (_blinkUnit != null && !_dictionary) // arahkan daftar ke unit pilihan terakhir (di tengah area tampil)
            {
                int idx = _entryDefs.FindIndex(e => e.unit == _blinkUnit);
                if (idx >= 0)
                {
                    int cols = 1;
                    if (_iconOnly) cols = Mathf.Max(1, Mathf.FloorToInt((width - grid.padding.horizontal + grid.spacing.x) / Mathf.Max(1f, grid.cellSize.x + grid.spacing.x)));
                    int row = idx / cols;
                    float rowTop = grid.padding.top + row * (grid.cellSize.y + grid.spacing.y);
                    target = rowTop - (viewportArea.rect.height - grid.cellSize.y) * 0.5f;
                }
            }
            SetScroll(target); // rebuild = kembali ke atas, kecuali ada unit pilihan terakhir
        }

        private void SetScroll(float offset)
        {
            _scrollOffset = Mathf.Clamp(offset, 0f, MaxScroll);
            if (entryContainer != null) ((RectTransform)entryContainer).anchoredPosition = new Vector2(0f, _scrollOffset);

            if (scrollbar != null)
            {
                float max = MaxScroll;
                float h = viewportArea != null ? viewportArea.rect.height : 1f;
                scrollbar.size = _contentHeight > 0f ? Mathf.Clamp01(h / _contentHeight) : 1f;
                scrollbar.interactable = max > 0.5f;
                float t = max > 0f ? _scrollOffset / max : 0f; // 0 = paling atas
                bool topIsOne = scrollbar.direction == Scrollbar.Direction.BottomToTop || scrollbar.direction == Scrollbar.Direction.RightToLeft;
                scrollbar.SetValueWithoutNotify(topIsOne ? 1f - t : t);
            }
        }

        private void OnScrollbarChanged(float value)
        {
            if (viewportArea == null) return;
            bool topIsOne = scrollbar.direction == Scrollbar.Direction.BottomToTop || scrollbar.direction == Scrollbar.Direction.RightToLeft;
            float t = topIsOne ? 1f - value : value;
            _scrollOffset = Mathf.Clamp(t * MaxScroll, 0f, MaxScroll);
            ((RectTransform)entryContainer).anchoredPosition = new Vector2(0f, _scrollOffset);
        }

        private void HandleWheel(Vector2 mouse)
        {
            if (viewportArea == null || MaxScroll <= 0f) return;
            float wheel = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) < 0.01f) return;
            SetScroll(_scrollOffset - Mathf.Sign(wheel) * wheelStep);
        }

        private bool MouseInsideViewport(Vector2 mouse)
        {
            if (viewportArea == null) return true;
            Canvas canvas = viewportArea.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            return RectTransformUtility.RectangleContainsScreenPoint(viewportArea, mouse, cam);
        }

        private void CaptureLayout()
        {
            if (_layoutCaptured || entryContainer == null || entryPrefab == null) return;
            _layoutCaptured = true;
            var grid = entryContainer.GetComponent<GridLayoutGroup>();
            _normalCell = grid != null ? grid.cellSize : Vector2.zero;
            var prt = (RectTransform)entryPrefab.transform;
            var le = entryPrefab.GetComponent<LayoutElement>();
            Vector2 size = le != null && le.preferredWidth > 0 ? new Vector2(le.preferredWidth, le.preferredHeight) : prt.rect.size;
            if (size.y <= 1f) size.y = prt.sizeDelta.y > 1f ? prt.sizeDelta.y : 80f;
            if (size.x <= 1f) size.x = prt.sizeDelta.x > 1f ? prt.sizeDelta.x : 300f;
            _normalEntrySize = size;
        }

        // ---------------- Filter & teks bawah nama ----------------
        private bool Done(TechnologyDefinition t) => ResearchManager.Instance != null && ResearchManager.Instance.Has(_owner, t);

        /// <summary>
        /// Di mode pemilih produksi: satu lini upgrade (a -> b -> c) hanya menampilkan versi yang berlaku sekarang, dan unit yang
        /// butuh teknologi Industry Level yang belum dimiliki disembunyikan. Mode kamus menampilkan semua.
        /// </summary>
        private bool ShouldListUnit(UnitDefinition u)
        {
            if (_onPick == null) return true;
            if (database != null && database.technologies != null)
            {
                foreach (TechnologyDefinition t in database.technologies)
                {
                    if (t == null || t.unitUpgrades == null) continue;
                    foreach (UnitUpgradeRule r in t.unitUpgrades)
                    {
                        if (r == null) continue;
                        bool done = Done(t);
                        if (r.from == u && done) return false;  // sudah di-upgrade ke versi berikutnya
                        if (r.to == u && !done) return false;   // versi ini belum dibuka upgrade
                    }
                }
            }
            if (u.requiredTechnologies != null)
                foreach (TechnologyDefinition t in u.requiredTechnologies)
                    if (t != null && t.isIndustryLevel && !Done(t)) return false;
            return true;
        }

        private string BuildUnitSub(UnitDefinition u, out bool warning)
        {
            warning = false;
            if (_dictionary) return ""; // kamus: tanpa tag / "Upgrade to" di bawah nama
            if (_onPick != null && u.uniqueUnit && GameRules.Current != null && GameRules.Current.IsUniqueLocked(_owner, u)) { warning = true; return alreadyProducedText; }
            if (_onPick != null && u.uniqueUnit && GameRules.Current != null && GameRules.Current.IsUniqueInProduction(_owner, u)) { warning = true; return alreadyInProgressText; }
            // Kurang teknologi (non-industri): tulis teknologi yang kurang.
            if (_onPick != null && u.requiredTechnologies != null)
            {
                var missing = new List<string>();
                foreach (TechnologyDefinition t in u.requiredTechnologies) if (t != null && !Done(t)) missing.Add(t.GetDisplayName());
                if (missing.Count > 0) { warning = true; return string.Format(requireFormat, string.Join(", ", missing)); }
            }
            return BuildUpgradeNames(u);
        }

        private string GetTechNote(TechnologyDefinition t, out bool warning)
        {
            warning = false;
            if (Done(t)) return ""; // sudah diriset: tanpa catatan (deskripsi teknologi yang tampil)
            if (ResearchManager.Instance != null && ResearchManager.Instance.IsBeingResearched(_owner, t)) { warning = true; return alreadyInProgressText; }
            warning = true;
            if (t.prerequisiteTechnologies != null)
            {
                var missing = new List<string>();
                foreach (TechnologyDefinition p in t.prerequisiteTechnologies) if (p != null && !Done(p)) missing.Add(p.GetDisplayName());
                if (missing.Count > 0) return string.Format(requireFormat, string.Join(", ", missing));
            }
            string n = _techNote != null ? _techNote(t) : "";
            return string.IsNullOrEmpty(n) ? "Tidak bisa diriset sekarang" : n;
        }

        /// <summary>Nama peningkatan (teknologi upgrade) yang BELUM diriset untuk unit ini; kosong kalau tidak ada.</summary>
        private string BuildUpgradeNames(UnitDefinition u)
        {
            if (u.upgradeTo == null || u.upgradeTo.Count == 0) return "";
            var names = new List<string>();
            foreach (TechnologyDefinition t in u.upgradeTo) if (t != null && !Done(t)) names.Add(t.GetDisplayName());
            return names.Count == 0 ? "" : string.Format(upgradeFormat, string.Join(", ", names));
        }

        // ---------------- Layout otomatis ----------------
        // Normal: 1 kolom menurun ke bawah (lebar = area terlihat). Icon saja: grid. Konten diperpanjang otomatis agar bisa di-scroll.
        private GridLayoutGroup EnsureGridLayout()
        {
            if (viewportArea != null) Canvas.ForceUpdateCanvases();
            foreach (HorizontalOrVerticalLayoutGroup other in entryContainer.GetComponents<HorizontalOrVerticalLayoutGroup>())
                other.enabled = false;
            var grid = entryContainer.GetComponent<GridLayoutGroup>();
            if (grid == null)
            {
                grid = entryContainer.gameObject.AddComponent<GridLayoutGroup>();
                grid.spacing = new Vector2(4f, 4f);
                grid.childAlignment = TextAnchor.UpperLeft;
            }
            grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
            grid.startAxis = GridLayoutGroup.Axis.Horizontal;

            if (_iconOnly)
            {
                grid.constraint = GridLayoutGroup.Constraint.Flexible;
                grid.cellSize = iconOnlyEntrySize;
            }
            else
            {
                grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                grid.constraintCount = 1;
                float width = _normalEntrySize.x;
                RectTransform area = viewportArea != null ? viewportArea : (RectTransform)entryContainer;
                if (area != null && area.rect.width > 1f) width = area.rect.width - grid.padding.horizontal;
                grid.cellSize = new Vector2(Mathf.Max(1f, width), Mathf.Max(1f, _normalEntrySize.y));
            }

            return grid;
        }

        private void OnEntryClicked(int index)
        {
            if (index < 0 || index >= _entryDefs.Count) return;
            Entry e = _entryDefs[index];
            if (_dictionary && fullInfoPanel != null && (e.unit != null || e.building != null))
            {
                // Kamus: klik kiri (seperti klik kanan) membuka full info panel.
                if (e.unit != null) fullInfoPanel.ShowDefinition(e.unit, _owner); else fullInfoPanel.ShowBuildingDefinition(e.building, _owner);
                return;
            }
            if (e.building != null)
            {
                if (detailText != null) detailText.text = BuildBuildingDetails(e.building);
            }
            else if (e.unit != null)
            {
                if (_onPick != null)
                {
                    _onPick(e.unit); // panel TIDAK ditutup di sini: pemanggil menutupnya (setelah konfirmasi, kalau ada)
                }
                else if (detailText != null) detailText.text = BuildDetails(e.unit);
            }
            else
            {
                if (_onPickTech != null)
                {
                    _onPickTech(e.tech);
                }
                else if (detailText != null) detailText.text = BuildTechDetails(e.tech);
            }
        }

        // Hover -> detail (hit-test manual, tidak bergantung EventSystem).
        private void UpdateTooltip()
        {
            bool show = false;
            if (IsOpen && _iconOnly && Mouse.current != null && !(dropdownRoot != null && dropdownRoot.activeInHierarchy) && !UIPointerUtility.IsTopMostModal(panelRoot.transform))
            {
                Vector2 mouse = Mouse.current.position.ReadValue();
                if (MouseInsideViewport(mouse))
                    for (int i = 0; i < _entryDefs.Count && i < _entries.Count; i++)
                    {
                        if (!_entries[i].gameObject.activeInHierarchy) continue;
                        Canvas canvas = _entries[i].GetComponentInParent<Canvas>();
                        Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
                        if (!RectTransformUtility.RectangleContainsScreenPoint((RectTransform)_entries[i].transform, mouse, cam)) continue;
                        Entry e = _entryDefs[i];
                        string name = e.building != null ? e.building.GetDisplayName() : (e.unit != null ? e.unit.GetDisplayName() : e.tech.GetDisplayName());
                        int turns = e.building != null ? Mathf.Max(1, e.building.cost) : (e.unit != null ? Mathf.Max(1, e.unit.productionTurns) : Mathf.Max(1, e.tech.researchTurns));
                        EnsureTooltip();
                        if (tooltipText != null)
                        {
                            tooltipText.text = turns > 0 ? name + "\n" + string.Format(tooltipTurnsFormat, turns) : name;
                            UnitIconUtility.FitTooltip(tooltipRoot, tooltipText);
                            tooltipRoot.transform.SetAsLastSibling(); ModalBlocker.RaiseTooltip(tooltipRoot);
                            ((RectTransform)tooltipRoot.transform).position = (Vector3)(mouse + tooltipOffset);
                            show = true;
                        }
                        break;
                    }
            }
            // Tooltip boleh dipakai bersama panel lain (mis. info panel): hanya matikan kalau KITA yang menyalakannya.
            if (tooltipRoot == null) return;
            if (show) { if (!tooltipRoot.activeSelf) tooltipRoot.SetActive(true); _tooltipShown = true; }
            else if (_tooltipShown) { _tooltipShown = false; tooltipRoot.SetActive(false); }
        }
        private bool _tooltipShown;

        private void EnsureTooltip()
        {
            if (tooltipRoot != null && tooltipText != null)
            {
                if (tooltipRoot.GetComponent<CanvasGroup>() == null) tooltipRoot.AddComponent<CanvasGroup>().blocksRaycasts = false;
                if (tooltipRoot.transform.parent != panelRoot.GetComponentInParent<Canvas>().rootCanvas.transform)
                    tooltipRoot.transform.SetParent(panelRoot.GetComponentInParent<Canvas>().rootCanvas.transform, false);
                return;
            }
            Canvas root = panelRoot.GetComponentInParent<Canvas>().rootCanvas;
            var go = new GameObject("ListTooltip", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            go.transform.SetParent(root.transform, false);
            go.GetComponent<CanvasGroup>().blocksRaycasts = false;
            go.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.85f);
            go.GetComponent<Image>().raycastTarget = false;
            var rt = (RectTransform)go.transform;
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(200f, 60f); // ukuran akhir diatur UnitIconUtility.FitTooltip (jumlah baris & baris terpanjang)
            var tgo = new GameObject("Text", typeof(RectTransform));
            tgo.transform.SetParent(go.transform, false);
            var t = tgo.AddComponent<TextMeshProUGUI>();
            t.fontSize = 22; t.color = Color.white; t.raycastTarget = false;
            t.alignment = TextAlignmentOptions.Center;
            var trt = (RectTransform)tgo.transform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = new Vector2(10f, 6f); trt.offsetMax = new Vector2(-10f, -6f);
            tooltipRoot = go; tooltipText = t;
        }

        private bool _blinkApplied;

        private void BlinkLastPick()
        {
            if (_blinkUnit == null || _dictionary || !IsOpen)
            {
                if (_blinkApplied) // berhenti berkedip: kembalikan semua entri ke alpha 1 supaya tidak macet di tengah kedipan
                {
                    _blinkApplied = false;
                    foreach (var e in _entries) { if (e == null) continue; var g = e.GetComponent<CanvasGroup>(); if (g != null) g.alpha = 1f; }
                }
                return;
            }
            _blinkApplied = true;
            float a = 0.55f + 0.45f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f)); // kedip lembut
            for (int i = 0; i < _entries.Count && i < _entryDefs.Count; i++)
            {
                if (_entries[i] == null || !_entries[i].gameObject.activeSelf) continue;
                CanvasGroup cg = _entries[i].GetComponent<CanvasGroup>();
                bool isLast = _entryDefs[i].unit == _blinkUnit;
                if (!isLast) { if (cg != null && cg.alpha != 1f) cg.alpha = 1f; continue; }
                if (cg == null) cg = _entries[i].gameObject.AddComponent<CanvasGroup>();
                cg.alpha = a;
            }
        }

        private void Update()
        {
            BlinkLastPick();
            if (_liftPending > 0 && _openMenu != 0) { _liftPending--; ApplyDropdownLift(); }
            UpdateTooltip();
            if (!IsOpen || Mouse.current == null) return;
            if (fullInfoPanel != null && fullInfoPanel.IsOpen) return; // panel info modal sedang terbuka

            Vector2 mouse = Mouse.current.position.ReadValue();

            // Dropdown filter terbuka: klik di luarnya menutup; selama terbuka entri di belakangnya tidak merespons.
            if (_openMenu != 0)
            {
                if (Mouse.current.leftButton.wasPressedThisFrame)
                {
                    // Hit-test manual opsi (tidak bergantung raycast EventSystem).
                    for (int i = 0; i < _ddButtons.Count; i++)
                    {
                        if (_ddButtons[i] == null || !_ddButtons[i].gameObject.activeInHierarchy) continue;
                        if (PointInRect((RectTransform)_ddButtons[i].transform, mouse)) { BottomPanelUI.ClickConsumedFrame = Time.frameCount; OnOptionClicked(i); return; }
                    }
                    if (!OverFilterUi(mouse) && !OverDropdownViaRaycast(mouse)) CloseMenu();
                }
                return;
            }
            if (OverFilterUi(mouse)) return; // di atas tombol filter

            if (!MouseInsideViewport(mouse)) return;
            HandleWheel(mouse); // di luar area scroll: entri yang tersembunyi tidak boleh merespons
            bool rightClick = Mouse.current.rightButton.wasPressedThisFrame;
            bool leftPress = Mouse.current.leftButton.wasPressedThisFrame;
            bool leftRelease = Mouse.current.leftButton.wasReleasedThisFrame;
            for (int i = 0; i < _entryDefs.Count && i < _entries.Count; i++)
            {
                if (!_entries[i].gameObject.activeInHierarchy) continue;
                var rt = (RectTransform)_entries[i].transform;
                Canvas canvas = _entries[i].GetComponentInParent<Canvas>();
                Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
                if (RectTransformUtility.RectangleContainsScreenPoint(rt, mouse, cam))
                {
                    // Klik = tekan dan lepas di entri yang sama tanpa menggeser kursor jauh (geser = scroll, bukan klik).
                    if (leftPress) { _pressIndex = i; _pressPos = mouse; }
                    if (leftRelease && _pressIndex == i && (mouse - _pressPos).sqrMagnitude < 64f)
                    {
                        _pressIndex = -1;
                        if (_entries[i].interactable && !UIPointerUtility.IsTopMostModal(panelRoot.transform)) { OnEntryClicked(i); return; }
                    }
                    Entry e = _entryDefs[i];
                    if (detailText != null) detailText.text = e.building != null ? BuildBuildingDetails(e.building) : (e.unit != null ? BuildDetails(e.unit) : BuildTechDetails(e.tech));
                    if (rightClick && fullInfoPanel != null)
                    {
                        if (e.unit != null) fullInfoPanel.ShowDefinition(e.unit, _owner);
                        else if (e.building != null) fullInfoPanel.ShowBuildingDefinition(e.building, _owner);
                    }
                    return;
                }
            }
        }

        public static string BuildBuildingDetails(BuildingDefinition d)
        {
            var sb = new StringBuilder();
            sb.AppendLine(d.GetDisplayName());
            sb.AppendLine(UnitIconUtility.GetCategoryLabel(d.targetClass));
            sb.AppendLine($"Biaya: {d.cost}");
            sb.AppendLine($"HP: {d.maxHp}");
            if (d.CanAttack) sb.AppendLine($"Kekuatan: {d.power.damagePerHit:0.##}   Jarak: {d.power.maxAttackRange}");
            sb.AppendLine($"Zirah: {d.armor.vsNormal}/{d.armor.vsExplosive}");
            if (d.garrisonCapacity > 0) sb.AppendLine($"Kapasitas: {d.garrisonCapacity}");
            return sb.ToString();
        }

        public static string BuildTechDetails(TechnologyDefinition t)
        {
            var sb = new StringBuilder();
            sb.AppendLine(t.GetDisplayName());
            if (!string.IsNullOrEmpty(t.description)) sb.AppendLine(t.description);
            sb.AppendLine($"Riset: {Mathf.Max(1, t.researchTurns)} giliran");
            if (t.prerequisiteTechnologies != null && t.prerequisiteTechnologies.Count > 0)
            {
                var names = new List<string>();
                foreach (TechnologyDefinition p in t.prerequisiteTechnologies) if (p != null) names.Add(p.GetDisplayName());
                sb.AppendLine("Syarat: " + string.Join(", ", names));
            }
            if (t.unitUpgrades != null)
                foreach (UnitUpgradeRule r in t.unitUpgrades)
                    if (r != null && r.from != null && r.to != null) sb.AppendLine($"{r.from.GetDisplayName()} -> {r.to.GetDisplayName()}");
            return sb.ToString().TrimEnd();
        }

        public static string BuildDetails(UnitDefinition d)
        {
            var sb = new StringBuilder();
            sb.AppendLine(d.GetDisplayName());
            sb.AppendLine(UnitIconUtility.GetCategoryLabel(d.targetClass));
            sb.AppendLine($"Biaya: {d.cost}   Produksi: {Mathf.Max(1, d.productionTurns)} giliran");
            sb.AppendLine($"HP: {d.maxHp}");
            sb.AppendLine($"Kekuatan: {d.power.damagePerHit} x{Mathf.Max(1, d.power.attackCount)}   Jarak: {d.power.maxAttackRange}");
            sb.AppendLine($"Zirah: {d.armor.vsNormal}/{d.armor.vsExplosive}");
            sb.AppendLine($"Kecepatan: {d.speed}   Pandangan: {d.visionRange}");
            var tags = d.GetRoleTags();
            if (tags.Count > 0)
            {
                var names = new List<string>();
                foreach (UnitRoleTag t in tags) names.Add(UnitIconUtility.GetRoleTagLabel(t));
                sb.AppendLine(string.Join(", ", names));
            }
            return sb.ToString();
        }
    }
}