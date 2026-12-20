// MainMenuUI.cs
// Letakkan di: Assets/Scripts/Map/MainMenuUI.cs, pasang pada 1 GameObject di scene MENU UTAMA.
//
// Menu memakai SIDEBAR berisi 7 tombol; sisa layar (contentArea) menampilkan isi tiap tombol:
//   1-3. New SP / New Skirmish / Tutorial dan 4. Saved games memakai SATU panel (gameRoot): kiri = daftar (tombol gambar mini map + nama),
//        kanan = detail. Klik kiri = pilih, klik kanan = preview peta besar.
//        Detail tiap panel berbeda:
//          - New Skirmish : skirmishLayout, 2 halaman (pemain -> opsi game). Pilihan tetap saat berganti halaman; reset saat peta lain dipilih.
//          - New SP / Tutorial : scenarioLayout, 1 halaman: selector terkunci + pemain. Hanya tipe (human/bot), nama & warna
//            yang bisa diubah; faksi & regu diatur peta (MapEntry.scenario).
//          - Saved games : savedLayout, 1 halaman, semua terkunci (read-only).
//        Tombol Mulai/Muat dan Hapus ada DI DALAM tiap layout (teksnya diatur di tombol itu sendiri).
//   5. Dictionary (UnitListPanelUI)   6. Options (MenuOptions)   7. Quit
// Semua panel mati secara default. Klik tombol: panel masuk dari kanan layar; berganti panel bergeser atas-bawah mengikuti urutan tombol;
// klik tombol aktif lagi = keluar. Posisi akhir animasi = posisi panel di editor (bukan 0,0).

using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;


namespace Game.Map
{
    [Serializable]
    public class OptionSelector
    {
        public Button prev;
        public Button next;
        [Tooltip("Teks nilai terpilih.")] public TMP_Text label;

        private List<string> _names = new List<string>();
        private Action<int> _changed;
        private int _index;
        private bool _wired;

        public int Index => _index;

        public void Setup(List<string> names, int index, Action<int> changed)
        {
            _names = names ?? new List<string>();
            _changed = changed;
            if (!_wired)
            {
                _wired = true;
                if (prev != null) prev.onClick.AddListener(() => Step(-1));
                if (next != null) next.onClick.AddListener(() => Step(1));
            }
            Set(index, false);
            SetLocked(changed == null);
        }

        private void Step(int d)
        {
            if (_names.Count == 0 || _changed == null) return;
            Set((_index + d + _names.Count) % _names.Count, true);
        }

        public void Set(int index, bool notify)
        {
            if (_names.Count == 0) { Refresh(); return; }
            _index = Mathf.Clamp(index, 0, _names.Count - 1);
            Refresh();
            if (notify) _changed?.Invoke(_index);
        }

        private void Refresh() { if (label != null) label.text = _index >= 0 && _index < _names.Count ? _names[_index] : ""; }

        /// <summary>Terkunci: tombol prev/next disembunyikan (hanya teks nilai yang tampil).</summary>
        public void SetLocked(bool locked)
        {
            if (prev != null) prev.gameObject.SetActive(!locked);
            if (next != null) next.gameObject.SetActive(!locked);
        }
    }

    /// <summary>Satu baris pemain: nama (input), tipe (human / bot / hapus), faksi, warna, regu. Tiga tombol terakhir berganti pilihan tiap ditekan.</summary>
    [Serializable]
    public class PlayerSlotUI
    {
        public GameObject root;
        [Tooltip("Opsional: nomor pemain.")] public TMP_Text numberText;
        public TMP_InputField nameInput;
        [Tooltip("Tekan = Human -> Bot AI -> Hapus pemain -> Human.")] public Button typeButton;
        public Image typeIcon;
        [Tooltip("Tekan = ganti faksi (termasuk Random). Hover = nama faksi.")] public Button factionButton;
        public Image factionIcon;
        [Tooltip("Tekan = ganti warna (unik antar pemain).")] public Button colorButton;
        public Image colorImage;
        [Tooltip("Tekan = ganti regu.")] public Button teamButton;
        public TMP_Text teamText;
        [NonSerialized] public bool wired;
    }

    /// <summary>Susunan detail di kanan. skirmishLayout: halaman pemain + halaman opsi. scenarioLayout / savedLayout: 1 halaman.</summary>
    [Serializable]
    public class DetailLayout
    {
        public GameObject root;
        [Tooltip("Halaman daftar pemain (kosong = selalu tampil).")] public GameObject playersPage;
        [Tooltip("Halaman opsi game (kosong = tidak ada halaman terpisah).")] public GameObject optionsPage;
        [Tooltip("Di halaman pemain: pindah ke halaman opsi.")] public Button showOptionsButton;
        [Tooltip("Di halaman opsi: kembali ke halaman pemain.")] public Button showPlayersButton;
        public Button resetPlayersButton;
        public Button resetOptionsButton;
        [Tooltip("Mulai (peta baru) / Muat (saved game) - tombol milik layout ini.")] public Button startButton;
        [Tooltip("Hanya di layout saved games.")] public Button deleteButton;
        public PlayerSlotUI[] slots = new PlayerSlotUI[4];
        public OptionSelector fog;
        public OptionSelector tech;
        public OptionSelector unitCap;
        public OptionSelector startingUnits;
        public OptionSelector gameMode;
        [Tooltip("Skirmish: jumlah pemain, dari 2 sampai batas maksimal peta.")] public OptionSelector playerCount;
        [Tooltip("Skirmish: Same as preset / Random (spawn point acak).")] public OptionSelector spawn;
        [NonSerialized] public bool wired;
    }

    public class MainMenuUI : MonoBehaviour
    {
        private enum Section { NewSinglePlayer, NewSkirmish, Tutorial, Saved, Dictionary, Options, Quit }
        private enum DetailMode { Skirmish, Scenario, ReadOnly }

        private class PState { public bool removed; public bool bot; public string name; public int faction; public int color; public int team; }

        [Header("Dependensi")]
        public GameDatabase database;
        public MapCatalog catalog;
        public string gameSceneName = "Game";
        public NoticeDialogUI notice;
        public ConfirmDialogUI confirmDialog;

        [Header("Sidebar (urutan = urutan di layar, atas ke bawah)")]
        public Button newSinglePlayerButton;
        public Button newSkirmishButton;
        public Button tutorialButton;
        public Button savedGamesButton;
        public Button dictionaryButton;
        public Button optionsButton;
        public Button quitButton;
        public Color sidebarSelectedColor = new Color(1f, 0.9f, 0.5f);

        [Header("Area isi")]
        [Tooltip("Area (induk panel) yang memotong panel saat bergeser. Kosong = induk gameRoot.")]
        public RectTransform contentArea;
        [Tooltip("Panel isi New SP / Skirmish / Tutorial / Saved (satu panel yang sama).")]
        public GameObject gameRoot;
        [Tooltip("Panel opsi. Kosong = dicari otomatis dari objek yang memuat MenuOptions.")]
        public GameObject optionsRoot;
        public UnityEvent onOptionsOpened;
        [Tooltip("Kamus unit. Kosong = dicari otomatis.")]
        public UnitListPanelUI unitListPanel;
        [Min(0.05f)] public float slideSeconds = 0.22f;

        [Header("Daftar kiri (peta / saved game): hanya gambar mini map + nama")]
        [Tooltip("Scrollbar vertikal daftar. Tanpa ScrollRect: MainMenuUI menggeser listContainer sendiri (juga dengan roda mouse).")] public Scrollbar listScrollbar;
        [Tooltip("Area terlihat daftar (dipotong RectMask2D). Kosong = induk listContainer.")] public RectTransform listViewport;
        [Tooltip("Isi daftar (tempat entri dibuat). Tinggi mengikuti isi (Vertical Layout Group + Content Size Fitter).")] public Transform listContainer;
        public MapListEntryUI listEntryPrefab;
        [Tooltip("Jumlah kolom entri daftar. Posisi entri dihitung sendiri di dalam listViewport (Layout Group / Content Size Fitter pada listContainer dimatikan).")] public int listColumns = 1;
        [Tooltip("Jarak antar entri (x = horizontal, y = vertikal) dan padding (kiri/atas).")] public Vector2 listSpacing = new Vector2(8f, 8f);
        public Vector2 listPadding = new Vector2(8f, 8f);
        [Tooltip("Satu kolom: lebar entri mengikuti lebar viewport (dikurangi padding). Mati = pakai lebar prefab.")] public bool listStretchWidth = true;
        public GameObject listEmptyText;
        public Color selectedEntryColor = new Color(1f, 0.9f, 0.5f);

        [Header("Preview peta besar (klik kanan entri)")]
        public GameObject previewRoot;
        public Image previewImage;

        [Header("Detail (kanan)")]
        public GameObject detailRoot;
        public TMP_Text mapNameText;
        [Tooltip("Di BAWAH nama: peta = \"{0} pemain - {1} x {2}\"; saved game = giliran ke berapa & siapa.")]
        public TMP_Text mapInfoText;
        [Tooltip("{0} = pemain maksimal, {1} x {2} = ukuran, {3} = tipe peta.")]
        public string mapInfoFormat = "{0} pemain maks  -  {1} x {2}  -  {3}";
        public string[] mapKindNames = { "Preset cities", "Random" };
        public string savedInfoFormat = "Giliran {0}  -  Pemain {1}";
        [Tooltip("New Skirmish: 2 halaman (pemain -> opsi).")] public DetailLayout skirmishLayout = new DetailLayout();
        [Tooltip("New SP & Tutorial: 1 halaman, selector terkunci.")] public DetailLayout scenarioLayout = new DetailLayout();
        [Tooltip("Saved games: 1 halaman, semua terkunci.")] public DetailLayout savedLayout = new DetailLayout();

        [Header("Icon pemain")]
        public Sprite humanIcon;
        public Sprite botIcon;
        public Sprite removeIcon;
        public Sprite randomFactionIcon;

        [Header("Tooltip hover")]
        [Tooltip("Objek tooltip (sama seperti tooltip di gameplay: ukuran menyesuaikan teks). Kosong = dibuat otomatis.")]
        public GameObject tooltipRoot;
        public TMP_Text tooltipText;
        public Vector2 tooltipOffset = new Vector2(16f, -16f);

        [Header("Pesan")]
        public string botUnavailableMessage = "Bot AI belum tersedia.";
        public string minPlayersMessage = "Minimal 2 pemain.";
        public string[] spawnNames = { "Same as preset", "Random" };
        public string noTeamText = "-";
        public string needTwoTeamsMessage = "Minimal ada dua regu yang berbeda.";

        [Header("Teks pilihan")]
        public string[] fogNames = { "Revealed", "Explored", "Fog of war" };
        public string[] startingUnitNames = { "Minimal", "Few", "Many" };
        public string[] startingTechNames = { "None", "Industry level 2", "Industry level 3", "Up to industry level 2", "Up to industry level 3", "Some techs", "Full techs", "Same as preset" };
        public string[] gameModeNames = { "Elimination", "Generals" };
        [TextArea] public string[] gameModeTips =
        {
            "Elimination: kalahkan semua musuh (hancurkan semua unit dan bangunan pentingnya).",
            "Generals: tiap pemain mendapat 1 General (unit khusus faksi) sebagai unit awal tambahan. General bisa diproduksi lagi tapi maksimal 1 per pemain. Jika General gugur, pemain itu langsung kalah.",
        };
        public string randomFactionName = "Random";
        public string teamFormat = "{0}";
        public string playerFormat = "Player {0}";

        private int _sectionIndex = -1;
        private bool _sliding;
        private int _queued = -2;
        private readonly List<Button> _sidebarButtons = new List<Button>();
        private readonly Dictionary<GameObject, Vector2> _rest = new Dictionary<GameObject, Vector2>();

        private readonly List<MapListEntryUI> _entries = new List<MapListEntryUI>();
        private List<MapEntry> _currentMaps = new List<MapEntry>();
        private GameSave _savedSelected;
        private MapEntry _selectedMap;

        private SessionData _session = new SessionData();
        private readonly PState[] _states = new PState[4];
        private DetailLayout _layout;
        private DetailMode _mode;
        private int _rowCount = 2;
        private int _maxPlayers = 4;

        // ---------------- Init ----------------
        private void Awake()
        {
            GameSession.Clear();
            GameSaveSystem.PendingLoad = null;
            GameSaveSystem.CurrentSavePath = null;
            FixButtonTargets();

            if (optionsRoot == null) { var mo = FindAnyObjectByType<MenuOptions>(FindObjectsInactive.Include); if (mo != null) optionsRoot = mo.gameObject; }
            if (unitListPanel == null) unitListPanel = FindAnyObjectByType<UnitListPanelUI>(FindObjectsInactive.Include);

            _sidebarButtons.AddRange(new[] { newSinglePlayerButton, newSkirmishButton, tutorialButton, savedGamesButton, dictionaryButton, optionsButton, quitButton });
            for (int i = 0; i < _sidebarButtons.Count; i++) { int idx = i; Wire(_sidebarButtons[i], () => OnSidebar(idx)); }
            SetupListScroll();
            if (optionsButton == null) Debug.LogWarning("[MainMenu] optionsButton belum diisi.");
            if (optionsRoot == null) Debug.LogWarning("[MainMenu] optionsRoot belum diisi dan MenuOptions tidak ditemukan.");

            RectTransform area = contentArea != null ? contentArea : (gameRoot != null ? gameRoot.transform.parent as RectTransform : null);
            if (area != null)
            {
                contentArea = area;
                if (area.GetComponent<RectMask2D>() == null && area.GetComponent<Mask>() == null) area.gameObject.AddComponent<RectMask2D>();
            }

            // Posisi asli panel (di editor) = posisi akhir animasi masuk.
            CaptureRest(gameRoot); CaptureRest(optionsRoot);
            if (unitListPanel != null) CaptureRest(unitListPanel.PanelRoot);

            if (previewRoot != null)
            {
                var pb = previewRoot.GetComponent<Button>();
                if (pb != null) { pb.onClick.RemoveAllListeners(); pb.interactable = false; } // preview tanpa tombol: geser = klik kiri, tutup = klik kanan / Esc
            }
            if (unitListPanel != null) unitListPanel.blockOtherInput = false; // sidebar tetap bisa ditekan saat kamus terbuka
            var full = FindAnyObjectByType<UnitFullInfoPanelUI>(FindObjectsInactive.Include);
            if (full != null)
            {
                full.blockOtherInput = true; // gelapkan layar seperti di permainan
                if (full.abilityInfoPanel == null) full.abilityInfoPanel = FindAnyObjectByType<AbilityInfoPanelUI>(FindObjectsInactive.Include);
                if (full.abilityInfoPanel == null) Debug.LogWarning("[MainMenu] AbilityInfoPanelUI tidak ada di scene menu: info ability tidak bisa tampil. Tambahkan panelnya ke scene ini.");
            }
            MenuHoverTip.onShow = ShowTip;
            MenuHoverTip.onHide = HideTip;
        }

        private void OnDestroy() { MenuHoverTip.onShow = null; MenuHoverTip.onHide = null; }

        private static void Wire(Button b, UnityAction a) { if (b != null) b.onClick.AddListener(a); }

        private void CaptureRest(GameObject go)
        {
            if (go == null || _rest.ContainsKey(go)) return;
            var rt = go.transform as RectTransform;
            if (rt != null) _rest[go] = rt.anchoredPosition;
        }

        // Tombol hasil salin komponen sering masih menunjuk targetGraphic milik tombol ASLI (efek hover/tekan muncul di tombol lain).
        // Kalau target di luar hierarki tombolnya sendiri, arahkan ke Graphic miliknya.
        private void FixButtonTargets()
        {
            foreach (Button b in GetComponentsInChildren<Button>(true))
            {
                if (b == null) continue;
                Graphic tg = b.targetGraphic;
                if (tg != null && tg.transform.IsChildOf(b.transform)) continue;
                Graphic own = b.GetComponent<Graphic>();
                if (own == null) own = b.GetComponentInChildren<Graphic>(true);
                if (own != null) b.targetGraphic = own;
            }
        }

        private void Start()
        {
            if (listEntryPrefab != null) listEntryPrefab.gameObject.SetActive(false);
            if (gameRoot != null) gameRoot.SetActive(false);
            if (optionsRoot != null) optionsRoot.SetActive(false);
            if (previewRoot != null) previewRoot.SetActive(false);
            if (tooltipRoot != null) tooltipRoot.SetActive(false);
            ShowDetail(false);
            HighlightSidebar();
        }

        private void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (previewRoot != null && previewRoot.activeSelf && kb != null && kb.escapeKey.wasPressedThisFrame) ClosePreview();

            if (tooltipRoot != null && tooltipRoot.activeSelf && UnityEngine.InputSystem.Mouse.current != null)
                tooltipRoot.transform.position = (Vector3)(UnityEngine.InputSystem.Mouse.current.position.ReadValue() + tooltipOffset);

            UpdateListScroll();
            UpdatePreviewZoom();

            // Kamus ditutup dari panelnya sendiri: sinkronkan sidebar.
            if (_sectionIndex == (int)Section.Dictionary && !_sliding && (unitListPanel == null || !unitListPanel.IsOpen))
            {
                _sectionIndex = -1;
                HighlightSidebar();
            }
        }

        // ---------------- Tooltip ----------------
        private void ShowTip(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            EnsureTooltip();
            if (tooltipRoot == null || tooltipText == null) return;
            tooltipText.text = text;
            tooltipRoot.SetActive(true);
            UnitIconUtility.FitTooltip(tooltipRoot, tooltipText); // ukuran adaptif seperti di gameplay
            tooltipRoot.transform.SetAsLastSibling();
            ModalBlocker.RaiseTooltip(tooltipRoot);
            if (UnityEngine.InputSystem.Mouse.current != null)
                tooltipRoot.transform.position = (Vector3)(UnityEngine.InputSystem.Mouse.current.position.ReadValue() + tooltipOffset);
        }

        private void HideTip() { if (tooltipRoot != null) tooltipRoot.SetActive(false); }

        private Canvas RootCanvas()
        {
            Canvas c = contentArea != null ? contentArea.GetComponentInParent<Canvas>() : null;
            if (c == null) c = FindAnyObjectByType<Canvas>();
            return c != null ? c.rootCanvas : null;
        }

        // Sama seperti tooltip di gameplay: dipindah ke root canvas, tidak menangkap klik, ukuran diatur UnitIconUtility.FitTooltip.
        private void EnsureTooltip()
        {
            Canvas root = RootCanvas();
            if (root == null) return;
            if (tooltipRoot != null && tooltipText != null)
            {
                if (tooltipRoot.GetComponent<CanvasGroup>() == null) tooltipRoot.AddComponent<CanvasGroup>().blocksRaycasts = false;
                if (tooltipRoot.transform.parent != root.transform) tooltipRoot.transform.SetParent(root.transform, false);
                return;
            }
            var go = new GameObject("MenuTooltip", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            go.transform.SetParent(root.transform, false);
            go.GetComponent<CanvasGroup>().blocksRaycasts = false;
            go.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.85f);
            go.GetComponent<Image>().raycastTarget = false;
            var rt = (RectTransform)go.transform;
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(200f, 60f);
            var tgo = new GameObject("Text", typeof(RectTransform));
            tgo.transform.SetParent(go.transform, false);
            var t = tgo.AddComponent<TextMeshProUGUI>();
            t.fontSize = 22; t.color = Color.white; t.raycastTarget = false; t.alignment = TextAlignmentOptions.Center;
            var trt = (RectTransform)tgo.transform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = new Vector2(10f, 6f); trt.offsetMax = new Vector2(-10f, -6f);
            tooltipRoot = go; tooltipText = t;
        }

        // ---------------- Sidebar & animasi ----------------
        private GameObject PanelFor(Section s)
        {
            switch (s)
            {
                case Section.NewSinglePlayer:
                case Section.NewSkirmish:
                case Section.Tutorial:
                case Section.Saved: return gameRoot;
                case Section.Options: return optionsRoot;
                case Section.Dictionary: return unitListPanel != null ? unitListPanel.PanelRoot : null;
                default: return null;
            }
        }

        private void OnSidebar(int index)
        {
            if ((Section)index == Section.Quit) { Quit(); return; }
            if (_sliding) { _queued = index; return; }
            StartCoroutine(SwitchRoutine(index == _sectionIndex ? -1 : index)); // klik tombol aktif = keluar
        }

        private Vector2 RestOf(GameObject go) => go != null && _rest.TryGetValue(go, out Vector2 r) ? r : Vector2.zero;

        private IEnumerator SwitchRoutine(int index)
        {
            _sliding = true;
            ClosePreview(); HideTip();
            Canvas root = contentArea != null ? contentArea.GetComponentInParent<Canvas>() : null;
            RectTransform rootRt = root != null ? root.rootCanvas.transform as RectTransform : null;
            float w = rootRt != null && rootRt.rect.width > 1f ? rootRt.rect.width : Screen.width;
            float h = rootRt != null && rootRt.rect.height > 1f ? rootRt.rect.height : Screen.height;

            Section? cur = _sectionIndex >= 0 ? (Section)_sectionIndex : (Section?)null;
            Section? next = index >= 0 ? (Section)index : (Section?)null;
            GameObject from = cur.HasValue ? PanelFor(cur.Value) : null;
            GameObject to = next.HasValue ? PanelFor(next.Value) : null;
            int dir = index > _sectionIndex ? 1 : -1;
            bool vertical = cur.HasValue && next.HasValue; // ganti panel = atas-bawah; masuk/keluar = dari kanan layar

            _sectionIndex = index;
            HighlightSidebar();

            // Keluar
            if (from != null && from.activeSelf)
            {
                Vector2 r = RestOf(from);
                Vector2 target = vertical ? r + new Vector2(0f, dir * h) : r + new Vector2(w, 0f);
                yield return Slide(from, r, target);
            }
            if (cur == Section.Dictionary && unitListPanel != null) unitListPanel.Close();
            if (from != null) { from.SetActive(false); SetPos(from, RestOf(from)); }

            if (next.HasValue)
            {
                ApplySection(next.Value); // untuk kamus: membuka panel (aktif)
                if (to != null)
                {
                    Vector2 r = RestOf(to);
                    Vector2 start = vertical ? r + new Vector2(0f, -dir * h) : r + new Vector2(w, 0f);
                    SetPos(to, start);
                    if (!to.activeSelf) to.SetActive(true);
                    yield return null;
                    if (!to.activeSelf) { Debug.LogWarning("[MainMenu] Panel dimatikan oleh skrip lain tepat setelah dibuka: " + to.name); to.SetActive(true); }
                    yield return Slide(to, start, r);
                }
            }
            _sliding = false;
            if (_queued != -2) { int q = _queued; _queued = -2; OnSidebar(q); }
        }

        private IEnumerator Slide(GameObject panel, Vector2 a, Vector2 b)
        {
            float t = 0f, dur = Mathf.Max(0.05f, slideSeconds);
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / dur);
                k = 1f - Mathf.Pow(1f - k, 3f);
                SetPos(panel, Vector2.LerpUnclamped(a, b, k));
                yield return null;
            }
            SetPos(panel, b);
        }

        private static void SetPos(GameObject panel, Vector2 p)
        {
            var rt = panel != null ? panel.transform as RectTransform : null;
            if (rt != null) rt.anchoredPosition = p;
        }

        private void HighlightSidebar()
        {
            for (int i = 0; i < _sidebarButtons.Count; i++)
            {
                if (i == (int)Section.Quit) continue;
                Button b = _sidebarButtons[i];
                if (b != null && b.targetGraphic != null) b.targetGraphic.color = i == _sectionIndex ? sidebarSelectedColor : Color.white;
            }
        }

        private void ApplySection(Section s)
        {
            if (s == Section.Options) { onOptionsOpened?.Invoke(); return; }
            if (s == Section.Dictionary) { OpenDictionary(); return; }
            if (s == Section.Quit) return;
            _savedSelected = null; _selectedMap = null; _layout = null;
            bool saved = s == Section.Saved;
            ShowDetail(false);
            if (saved) RefreshSaved(); else RefreshMaps(MapsFor(s));
        }

        private List<MapEntry> MapsFor(Section s)
        {
            if (catalog == null) return new List<MapEntry>();
            switch (s)
            {
                case Section.NewSinglePlayer: return catalog.scenarioMaps;
                case Section.Tutorial: return catalog.tutorialMaps;
                default: return catalog.skirmishMaps;
            }
        }

        private Section CurrentSection => _sectionIndex >= 0 ? (Section)_sectionIndex : Section.NewSkirmish;

        private void OpenDictionary()
        {
            if (unitListPanel == null) { Debug.LogWarning("[MainMenu] unitListPanel belum diisi."); return; }
            unitListPanel.OpenDictionary(0);
        }

        private void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void ShowNotice(string msg) { if (notice != null) notice.Show(msg); else Debug.Log("[MainMenu] " + msg); }

        private void ShowDetail(bool on)
        {
            if (detailRoot != null) detailRoot.SetActive(on);
            if (!on)
            {
                HideOtherLayouts(null);
                DeactivateForced();
            }
        }

        // Induk layout yang dinyalakan paksa oleh UseLayout (mis. latar detail di luar detailRoot) dimatikan lagi saat detail ditutup / layout lain dipakai,
        // supaya tampilan skirmish tidak tertinggal saat pindah ke skenario / tutorial / saved games.
        // Semua bagian yang dimiliki sebuah layout (halaman, tombol, baris pemain, selector). Layout yang tidak dipakai disembunyikan seluruhnya,
        // termasuk bagian yang letaknya di luar "root" -> skirmish tidak tertinggal di panel lain.
        private static void CollectParts(DetailLayout d, HashSet<GameObject> set)
        {
            if (d == null) return;
            void Add(Component c) { if (c != null) set.Add(c.gameObject); }
            if (d.root != null) set.Add(d.root);
            if (d.playersPage != null) set.Add(d.playersPage);
            if (d.optionsPage != null) set.Add(d.optionsPage);
            Add(d.showOptionsButton); Add(d.showPlayersButton); Add(d.resetPlayersButton); Add(d.resetOptionsButton); Add(d.startButton); Add(d.deleteButton);
            if (d.slots != null) foreach (PlayerSlotUI sl in d.slots) if (sl != null) { if (sl.root != null) set.Add(sl.root); }
            foreach (OptionSelector o in new[] { d.fog, d.tech, d.unitCap, d.startingUnits, d.gameMode, d.playerCount, d.spawn })
                if (o != null) { Add(o.prev); Add(o.next); Add(o.label); }
        }

        private void HideOtherLayouts(DetailLayout keep)
        {
            var keepSet = new HashSet<GameObject>();
            CollectParts(keep, keepSet);
            foreach (DetailLayout d in new[] { skirmishLayout, scenarioLayout, savedLayout })
            {
                if (d == null || d == keep) continue;
                var parts = new HashSet<GameObject>();
                CollectParts(d, parts);
                foreach (GameObject g in parts) if (g != null && !keepSet.Contains(g) && !IsAncestorOfAny(g, keepSet)) g.SetActive(false);
            }
        }
        private static bool IsAncestorOfAny(GameObject g, HashSet<GameObject> set)
        {
            foreach (GameObject o in set) if (o != null && o != g && o.transform.IsChildOf(g.transform)) return true;
            return false;
        }

        private readonly List<GameObject> _forced = new List<GameObject>();
        private void DeactivateForced()
        {
            foreach (GameObject g in _forced) if (g != null) g.SetActive(false);
            _forced.Clear();
        }

        private void OnStartClicked()
        {
            if (CurrentSection == Section.Saved) LoadSelectedSave();
            else StartGame(CurrentSection != Section.NewSkirmish);
        }

        // ---------------- Daftar kiri ----------------
        private void HideEntries() { foreach (MapListEntryUI e in _entries) if (e != null) e.gameObject.SetActive(false); }

        private MapListEntryUI Entry(int i)
        {
            while (_entries.Count <= i) _entries.Add(Instantiate(listEntryPrefab, listContainer));
            MapListEntryUI e = _entries[i];
            e.gameObject.SetActive(true);
            return e;
        }

        // Tata letak manual: entri disusun dalam grid dari pojok kiri-atas listViewport, tinggi isi mengikuti jumlah baris.
        private void LayoutEntries()
        {
            RectTransform content = ListContent;
            if (content == null || listEntryPrefab == null) return;
            if (listViewport == null) listViewport = content.parent as RectTransform;
            foreach (LayoutGroup lg in content.GetComponents<LayoutGroup>()) lg.enabled = false;
            foreach (ContentSizeFitter f in content.GetComponents<ContentSizeFitter>()) f.enabled = false;
            RectTransform pr = listEntryPrefab.transform as RectTransform;
            float viewW = listViewport != null ? listViewport.rect.width : content.rect.width;
            int cols = Mathf.Max(1, listColumns);
            float w = pr.rect.width, h = pr.rect.height;
            if (cols == 1 && listStretchWidth && viewW > 1f) w = Mathf.Max(10f, viewW - listPadding.x * 2f);
            else if (cols > 1 && viewW > 1f) w = Mathf.Max(10f, (viewW - listPadding.x * 2f - listSpacing.x * (cols - 1)) / cols);
            int n = 0;
            for (int i = 0; i < _entries.Count; i++)
            {
                MapListEntryUI e = _entries[i];
                if (e == null || !e.gameObject.activeSelf) continue;
                RectTransform rt = e.transform as RectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                rt.sizeDelta = new Vector2(w, h);
                rt.localScale = Vector3.one;
                int col = n % cols, row = n / cols;
                rt.anchoredPosition = new Vector2(listPadding.x + col * (w + listSpacing.x), -(listPadding.y + row * (h + listSpacing.y)));
                n++;
            }
            int rows = (n + cols - 1) / cols;
            float total = n == 0 ? 0f : listPadding.y * 2f + rows * h + (rows - 1) * listSpacing.y;
            content.anchorMin = new Vector2(0f, 1f); content.anchorMax = new Vector2(1f, 1f); content.pivot = new Vector2(0.5f, 1f);
            content.sizeDelta = new Vector2(0f, total);
            content.anchoredPosition = new Vector2(0f, content.anchoredPosition.y);
        }

        private void SelectEntryVisual(int index)
        {
            for (int i = 0; i < _entries.Count; i++) if (_entries[i] != null) _entries[i].SetSelected(i == index, selectedEntryColor);
        }

        // Preview besar: berbingkai, latar sekelilingnya digelapkan, roda mouse = zoom, geser (drag) = pindah; klik tanpa geser / Esc = tutup.
        private GameObject _previewDim;
        private bool _previewDragged;
        private Vector2 _previewDragLast;
        private bool _previewPressing;
        public Color previewBorderColor = new Color(0.9f, 0.9f, 0.95f, 1f);
        public float previewBorderWidth = 4f;
        public Color previewDimColor = new Color(0f, 0f, 0f, 0.75f);
        public Vector2 previewZoomRange = new Vector2(0.5f, 4f);

        private Vector2 _previewBase;
        private Image[] _previewFrame;

        // Bingkai solid 4 sisi di luar tepi gambar (menggantikan Outline yang tampak bergerigi di sudut).
        private void EnsurePreviewFrame(RectTransform img)
        {
            float w = Mathf.Max(1f, previewBorderWidth);
            if (_previewFrame == null || _previewFrame[0] == null)
            {
                _previewFrame = new Image[4];
                for (int i = 0; i < 4; i++)
                {
                    var go = new GameObject("PreviewFrame" + i, typeof(RectTransform), typeof(Image));
                    go.transform.SetParent(img, false);
                    _previewFrame[i] = go.GetComponent<Image>();
                    _previewFrame[i].raycastTarget = false;
                }
            }
            for (int i = 0; i < 4; i++)
            {
                var r = _previewFrame[i].rectTransform;
                _previewFrame[i].color = previewBorderColor;
                r.anchoredPosition = Vector2.zero;
                switch (i)
                {
                    case 0: r.anchorMin = new Vector2(0, 1); r.anchorMax = new Vector2(1, 1); r.pivot = new Vector2(0.5f, 0f); r.sizeDelta = new Vector2(2 * w, w); break; // atas
                    case 1: r.anchorMin = new Vector2(0, 0); r.anchorMax = new Vector2(1, 0); r.pivot = new Vector2(0.5f, 1f); r.sizeDelta = new Vector2(2 * w, w); break; // bawah
                    case 2: r.anchorMin = new Vector2(0, 0); r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(1f, 0.5f); r.sizeDelta = new Vector2(w, 0); break;     // kiri
                    default: r.anchorMin = new Vector2(1, 0); r.anchorMax = new Vector2(1, 1); r.pivot = new Vector2(0f, 0.5f); r.sizeDelta = new Vector2(w, 0); break;    // kanan
                }
            }
        }

        private void ShowPreview(Sprite sprite, string title)
        {
            if (previewRoot == null || sprite == null) return;
            if (previewImage != null)
            {
                RectTransform prt = previewImage.rectTransform;
                if (_previewBase == Vector2.zero) _previewBase = prt.rect.size;
                previewImage.sprite = sprite; previewImage.preserveAspect = false;
                // Ukuran gambar disesuaikan dengan rasio sprite supaya bingkai solid menempel rapat di tepi gambar (tanpa sisa letterbox).
                float fit = Mathf.Min(_previewBase.x / sprite.rect.width, _previewBase.y / sprite.rect.height);
                prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
                prt.sizeDelta = new Vector2(sprite.rect.width * fit, sprite.rect.height * fit);
                var ol = previewImage.GetComponent<Outline>();
                if (ol != null) ol.enabled = false;
                EnsurePreviewFrame(prt);
                previewImage.rectTransform.localScale = Vector3.one;
                previewImage.rectTransform.anchoredPosition = Vector2.zero;
            }
            EnsurePreviewDim();
            previewRoot.SetActive(true);
            previewRoot.transform.SetAsLastSibling();
            if (_previewDim != null)
            {
                _previewDim.SetActive(true);
                _previewDim.transform.SetSiblingIndex(Mathf.Max(0, previewRoot.transform.GetSiblingIndex() - 1)); // tepat di BAWAH preview: hanya sekelilingnya yang gelap
            }
            foreach (Button bt in previewRoot.GetComponentsInChildren<Button>(true)) // tidak ada tombol di preview besar
                if (bt != null && bt.gameObject != previewRoot) bt.gameObject.SetActive(false);
        }

        // Lapisan gelap seukuran canvas di belakang preview (menghalangi klik ke belakang).
        private void EnsurePreviewDim()
        {
            if (_previewDim != null || previewRoot == null) return;
            Transform parent = previewRoot.transform.parent; // saudara previewRoot supaya urutan render-nya tepat di belakang preview
            _previewDim = new GameObject("PreviewDim", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            _previewDim.GetComponent<LayoutElement>().ignoreLayout = true;
            _previewDim.transform.SetParent(parent, false);
            var rt = (RectTransform)_previewDim.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            var img = _previewDim.GetComponent<Image>();
            img.color = previewDimColor; img.raycastTarget = true;
            _previewDim.SetActive(false);
        }

        private void ClosePreview()
        {
            if (previewRoot != null) previewRoot.SetActive(false);
            if (_previewDim != null) _previewDim.SetActive(false);
        }

        private void UpdatePreviewZoom()
        {
            if (previewRoot == null || !previewRoot.activeSelf || previewImage == null) return;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse == null) return;
            RectTransform rt = previewImage.rectTransform;
            float wheel = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) > 0.01f)
            {
                float z = Mathf.Clamp(rt.localScale.x * (wheel > 0 ? 1.15f : 1f / 1.15f), previewZoomRange.x, previewZoomRange.y);
                rt.localScale = new Vector3(z, z, 1f);
            }
            if (mouse.rightButton.wasPressedThisFrame) { ClosePreview(); return; }
            Vector2 pos = mouse.position.ReadValue();
            if (mouse.leftButton.wasPressedThisFrame) { _previewPressing = true; _previewDragged = false; _previewDragLast = pos; }
            if (_previewPressing && mouse.leftButton.isPressed)
            {
                Vector2 d = pos - _previewDragLast;
                if (d.sqrMagnitude > 0f)
                {
                    if (!_previewDragged && d.magnitude < 4f) return;
                    _previewDragged = true;
                    float ps = rt.parent != null ? rt.parent.lossyScale.x : 1f;
                    rt.anchoredPosition += d / (ps <= 0f ? 1f : ps);
                    _previewDragLast = pos;
                }
            }
            if (mouse.leftButton.wasReleasedThisFrame) { _previewPressing = false; StartCoroutine(ClearDragFlag()); }
        }
        private IEnumerator ClearDragFlag() { yield return null; _previewDragged = false; }

        private MapEntry FindMapById(string id)
        {
            if (catalog == null || string.IsNullOrEmpty(id)) return null;
            foreach (var list in new[] { catalog.skirmishMaps, catalog.scenarioMaps, catalog.tutorialMaps })
                if (list != null) foreach (MapEntry e in list) if (e != null && e.id == id) return e;
            return null;
        }

        private void FillHeader(string title, string info)
        {
            if (mapNameText != null) mapNameText.text = title ?? "";
            if (mapInfoText != null) mapInfoText.text = info ?? "";
        }

        // ---------------- Saved games ----------------
        private void RefreshSaved()
        {
            HideEntries();
            List<GameSaveSystem.SaveFile> saves = GameSaveSystem.ListSaves();
            if (listEmptyText != null) listEmptyText.SetActive(saves.Count == 0);
            if (saves.Count == 0 || listEntryPrefab == null || listContainer == null) return;

            for (int n = 0; n < saves.Count; n++)
            {
                GameSaveSystem.SaveFile sf = saves[n];
                GameSave save = sf.save;
                MapEntry map = FindMapById(save.session != null ? save.session.mapId : null);
                string title = save.session != null && !string.IsNullOrEmpty(save.session.mapName) ? save.session.mapName : (map != null ? map.GetName() : "Skirmish");
                Sprite icon = MapPreview.IconFromSave(save, database); // mengikuti status peta saat disimpan
                if (icon == null) { MapMeta mm = map != null ? MapPreview.Get(map, database) : null; icon = mm != null ? mm.icon : null; }
                MapListEntryUI e = Entry(n);
                int slot = n;
                string path = sf.path;
                e.Setup(icon, title, null);
                e.onSelect = () => { SelectEntryVisual(slot); try { SelectSaved(save, map, null, title); _savedPath = path; } catch (Exception ex) { Debug.LogException(ex); } };
                e.onPreview = () => ShowPreview(icon, title);
                e.SetSelected(false, selectedEntryColor);
            }
            RefreshScroll();
        }
        private string _savedPath;

        private void SelectSaved(GameSave save, MapEntry entry, MapMeta meta, string title)
        {
            _savedSelected = save;
            ShowDetail(true);
            SessionData src = save.session ?? new SessionData();
            string who = (save.activeOwner + 1).ToString();
            if (src.players != null && save.activeOwner >= 0 && save.activeOwner < src.players.Count && !string.IsNullOrWhiteSpace(src.players[save.activeOwner].name))
                who += " (" + src.players[save.activeOwner].name.Trim() + ")";
            FillHeader(title, string.Format(savedInfoFormat, save.turnNumber, who)); // preview besar tidak dipakai untuk saved game

            _mode = DetailMode.ReadOnly;
            UseLayout(savedLayout);
            _rowCount = Mathf.Clamp(src.players != null ? src.players.Count : 2, 2, 4);
            for (int i = 0; i < 4; i++)
            {
                PlayerSetup p = src.players != null && i < src.players.Count ? src.players[i] : new PlayerSetup { team = i, colorIndex = i };
                _states[i] = new PState { removed = false, bot = p.isBot, name = p.name, faction = Mathf.Max(0, FactionIndex(p.factionId)), color = p.colorIndex, team = p.team };
            }
            SetupOptions(src.fog, src.startingTech, src.unitCap, src.startingUnits, src.gameMode, locked: true);
            ShowPage(false);
            RefreshRows();
        }

        private void LoadSelectedSave()
        {
            if (_savedSelected == null) return;
            if (!GameSaveSystem.RequestLoad(_savedPath)) { ShowNotice("Save tidak bisa dibaca."); return; }
            SceneManager.LoadScene(gameSceneName);
        }

        private void DeleteSave()
        {
            if (_savedSelected == null) return;
            Action doDelete = () => { GameSaveSystem.DeleteSave(_savedPath); _savedSelected = null; _savedPath = null; ShowDetail(false); RefreshSaved(); };
            if (confirmDialog != null) confirmDialog.Show("Hapus save ini?", doDelete); else doDelete();
        }

        // ---------------- Peta ----------------
        private void RefreshMaps(List<MapEntry> maps)
        {
            HideEntries();
            _currentMaps = maps ?? new List<MapEntry>();
            if (listEmptyText != null) listEmptyText.SetActive(false);
            if (listEntryPrefab == null || listContainer == null) { Debug.LogWarning("[MainMenu] listEntryPrefab / listContainer belum diisi."); return; }
            int shown = 0;
            for (int i = 0; i < _currentMaps.Count; i++)
            {
                MapEntry m = _currentMaps[i];
                if (m == null || m.mapJson == null) continue;
                bool skirmishList = CurrentSection == Section.NewSkirmish;
                MapMeta meta = MapPreview.Get(m, database, skirmishList);
                MapListEntryUI e = Entry(shown);
                int idx = i, slot = shown;
                e.Setup(meta != null ? (meta.icon != null ? meta.icon : meta.preview) : null, m.GetName(), null);
                e.onSelect = () => { SelectEntryVisual(slot); try { SelectMap(idx); } catch (Exception ex) { Debug.LogException(ex); } };
                e.onPreview = () => ShowPreview(meta != null ? meta.preview : null, m.GetName());
                e.SetSelected(false, selectedEntryColor);
                shown++;
            }
            if (listEmptyText != null) listEmptyText.SetActive(shown == 0);
            RefreshScroll();
        }

        // Scroll daftar tanpa ScrollRect: listContainer digeser menurut nilai scrollbar; roda mouse di atas area daftar juga menggeser.
        private RectTransform ListContent => listContainer as RectTransform;
        private float _lastContentH = -1f, _lastViewH = -1f;
        private bool _scrollTopIsOne = true; // true: value 1 = paling atas; false: value 0 = paling atas
        private float TopValue => _scrollTopIsOne ? 1f : 0f;

        private void SetupListScroll()
        {
            RectTransform content = ListContent;
            if (listScrollbar != null)
            {
                // Scrollbar boleh dirotasi 90 derajat (seperti di unit list): arah dipilih menurut sumbu lokal yang menghadap atas/bawah layar.
                float dy = listScrollbar.transform.right.y;
                if (Mathf.Abs(dy) > 0.5f) { listScrollbar.direction = dy < 0f ? Scrollbar.Direction.LeftToRight : Scrollbar.Direction.RightToLeft; _scrollTopIsOne = false; }
                else { listScrollbar.direction = Scrollbar.Direction.BottomToTop; _scrollTopIsOne = true; }
            }
            if (content == null) return;
            if (listViewport == null) listViewport = content.parent as RectTransform;
            if (listViewport != null && listViewport.GetComponent<RectMask2D>() == null && listViewport.GetComponent<Mask>() == null) listViewport.gameObject.AddComponent<RectMask2D>();
            content.anchorMin = new Vector2(0f, 1f); content.anchorMax = new Vector2(1f, 1f); content.pivot = new Vector2(0.5f, 1f);
            if (listScrollbar != null) listScrollbar.onValueChanged.AddListener(v => ApplyListScroll(v));
        }

        private float ScrollRange()
        {
            RectTransform content = ListContent;
            if (content == null || listViewport == null) return 0f;
            return Mathf.Max(0f, content.rect.height - listViewport.rect.height);
        }

        private void ApplyListScroll(float value)
        {
            RectTransform content = ListContent;
            if (content == null) return;
            float fromTop = _scrollTopIsOne ? 1f - Mathf.Clamp01(value) : Mathf.Clamp01(value);
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, fromTop * ScrollRange());
        }

        private void UpdateListScroll()
        {
            RectTransform content = ListContent;
            if (content == null || listViewport == null || !listViewport.gameObject.activeInHierarchy) return;
            float ch = content.rect.height, vh = listViewport.rect.height;
            if (!Mathf.Approximately(ch, _lastContentH) || !Mathf.Approximately(vh, _lastViewH))
            {
                _lastContentH = ch; _lastViewH = vh;
                if (listScrollbar != null)
                {
                    bool need = ch > vh + 0.5f;
                    listScrollbar.size = need ? Mathf.Clamp01(vh / ch) : 1f;
                    listScrollbar.interactable = need;
                    if (!need) listScrollbar.SetValueWithoutNotify(TopValue);
                }
                ApplyListScroll(listScrollbar != null ? listScrollbar.value : TopValue);
            }
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse != null && listScrollbar != null && ScrollRange() > 0f)
            {
                float wheel = mouse.scroll.ReadValue().y;
                Canvas c = listViewport.GetComponentInParent<Canvas>();
                Camera cam = c != null && c.renderMode != RenderMode.ScreenSpaceOverlay ? c.worldCamera : null;
                if (Mathf.Abs(wheel) > 0.01f && RectTransformUtility.RectangleContainsScreenPoint(listViewport, mouse.position.ReadValue(), cam))
                    listScrollbar.value = Mathf.Clamp01(listScrollbar.value + (_scrollTopIsOne ? 1f : -1f) * Mathf.Sign(wheel) * 60f / ScrollRange());
            }
        }

        private void RefreshScroll()
        {
            LayoutEntries();
            _lastContentH = -1f;
            if (listScrollbar != null) listScrollbar.value = TopValue;
            UpdateListScroll();
        }

        private void SelectMap(int index)
        {
            _selectedMap = _currentMaps[index];
            MapMeta meta = MapPreview.Get(_selectedMap, database, CurrentSection == Section.NewSkirmish);
            ShowDetail(true);

            _maxPlayers = SkirmishBuilder.CountMapPlayers(_selectedMap, database); // jumlah spawn point peta = pemain maksimal
            int kind = (int)_selectedMap.mapKind;
            string info = meta != null ? string.Format(mapInfoFormat, _maxPlayers, meta.width, meta.height, kind >= 0 && kind < mapKindNames.Length ? mapKindNames[kind] : "") : "";
            FillHeader(_selectedMap.GetName(), info);

            _session = new SessionData { mapId = _selectedMap.id, mapName = _selectedMap.GetName() };
            _rowCount = CurrentSection == Section.NewSkirmish ? Mathf.Min(2, _maxPlayers) : _maxPlayers;
            _spawnRandom = false;
            if (CurrentSection == Section.NewSkirmish)
            {
                _mode = DetailMode.Skirmish;
                UseLayout(skirmishLayout);
                DefaultPlayers();
                ResetOptions();
                SetupPlayerOptions();
                ShowPage(true); // peta lain dipilih: kembali ke halaman game options (pertama)
            }
            else
            {
                _mode = DetailMode.Scenario;
                UseLayout(scenarioLayout);
                ScenarioSettings sc = _selectedMap.scenario ?? new ScenarioSettings();
                ScenarioDefaults(sc);
                // Jumlah baris pemain mengikuti pemain yang ditentukan skenario (ScenarioSettings.players); kalau kosong, jumlah pemain peta.
                if (sc.players != null && sc.players.Count > 0) _rowCount = Mathf.Clamp(sc.players.Count, 1, 4);
                int cap = sc.unitCap > 0 ? sc.unitCap : GameRules.DefaultUnitCap;
                SetupOptions(sc.fog, sc.startingTech, cap, StartingUnits.Few, sc.gameMode, locked: true);
                ShowPage(false);
            }
            RefreshRows();
        }

        private void UseLayout(DetailLayout L)
        {
            _layout = L;
            DeactivateForced();
            foreach (DetailLayout d in new[] { skirmishLayout, scenarioLayout, savedLayout }) if (d.root != null) d.root.SetActive(d == L);
            HideOtherLayouts(L);
            // Bagian layout yang dipakai dinyalakan lagi (halaman diatur ShowPage, baris pemain RefreshRows, tombol selector Setup).
            foreach (Component c in new Component[] { L.showOptionsButton, L.showPlayersButton, L.resetPlayersButton, L.resetOptionsButton, L.startButton, L.deleteButton })
                if (c != null) c.gameObject.SetActive(true);
            foreach (OptionSelector o in new[] { L.fog, L.tech, L.unitCap, L.startingUnits, L.gameMode, L.playerCount, L.spawn })
                if (o != null && o.label != null) o.label.gameObject.SetActive(true);
            if (L.root != null && gameRoot != null)
            {
                // Layout hanyalah bagian dari detail: semua induknya (sampai gameRoot) harus aktif.
                for (Transform t = L.root.transform.parent; t != null && t != gameRoot.transform.parent; t = t.parent)
                    if (!t.gameObject.activeSelf) { t.gameObject.SetActive(true); if (t.gameObject != gameRoot) _forced.Add(t.gameObject); }
            }
            if (L.root == null) Debug.LogWarning("[MainMenu] root layout untuk panel ini belum diisi (skirmishLayout / scenarioLayout / savedLayout): detail tidak akan tampil.");
            WireLayout(L);
        }

        // Skirmish: halaman game options tampil DULU, lalu pemain. Layout satu halaman: keduanya tampil bersamaan.
        private void ShowPage(bool options)
        {
            DetailLayout L = _layout;
            if (L == null) return;
            if (L.optionsPage != null) L.optionsPage.SetActive(options);
            if (L.playersPage != null) L.playersPage.SetActive(!options || L.optionsPage == null);
        }

        // ---------------- Pemain ----------------
        private List<Color> Palette()
        {
            var palette = new List<Color>();
            if (database != null && database.teamColors != null) palette.AddRange(database.teamColors);
            while (palette.Count < 4) palette.Add(Color.white);
            return palette;
        }

        private int FactionCount => database != null && database.factions != null ? database.factions.FindAll(f => f != null).Count : 0;

        private FactionDefinition FactionAt(int i)
        {
            if (database == null || database.factions == null || i < 0) return null;
            int n = 0;
            foreach (FactionDefinition f in database.factions) { if (f == null) continue; if (n == i) return f; n++; }
            return null;
        }

        private int FactionIndex(string id)
        {
            int n = 0;
            if (database != null && database.factions != null)
                foreach (FactionDefinition f in database.factions) { if (f == null) continue; if (f.id == id) return n; n++; }
            return -1;
        }

        private string DefaultName(int i) => string.Format(playerFormat, i + 1);

        private void DefaultPlayers()
        {
            int fc = Mathf.Max(1, FactionCount);
            for (int i = 0; i < 4; i++)
                _states[i] = new PState { removed = false, bot = false, name = DefaultName(i), faction = FactionCount > 0 ? i % fc : -1, color = i, team = -1 };
        }

        // Skenario: faksi & regu dari peta; nama bawaan; warna urut (atau dari peta).
        private void ScenarioDefaults(ScenarioSettings sc)
        {
            int fc = Mathf.Max(1, FactionCount);
            for (int i = 0; i < 4; i++)
            {
                ScenarioPlayer sp = sc.players != null && i < sc.players.Count ? sc.players[i] : null;
                int f = sp != null && !string.IsNullOrEmpty(sp.factionId) ? FactionIndex(sp.factionId) : -1;
                if (f < 0) f = FactionCount > 0 ? i % fc : -1;
                _states[i] = new PState
                {
                    name = DefaultName(i), faction = f, team = sp != null ? sp.team : -1,
                    color = sp != null && sp.colorIndex >= 0 ? sp.colorIndex : i,
                };
            }
        }

        private void WireLayout(DetailLayout L)
        {
            if (L == null || L.wired) return;
            L.wired = true;
            Wire(L.showOptionsButton, () => ShowPage(true));
            Wire(L.showPlayersButton, () => ShowPage(false));
            Wire(L.startButton, OnStartClicked);
            Wire(L.deleteButton, DeleteSave);
            Wire(L.resetPlayersButton, ResetPlayers);
            Wire(L.resetOptionsButton, () => { ResetOptions(); });
            for (int i = 0; i < L.slots.Length; i++)
            {
                PlayerSlotUI s = L.slots[i];
                if (s == null || s.wired) continue;
                s.wired = true;
                int slot = i;
                Wire(s.typeButton, () => OnTypeClicked(slot));
                Wire(s.factionButton, () => OnFactionClicked(slot));
                Wire(s.colorButton, () => OnColorClicked(slot));
                Wire(s.teamButton, () => OnTeamClicked(slot));
                if (s.nameInput != null)
                {
                    s.nameInput.onValueChanged.AddListener(t => { if (_states[slot] != null) _states[slot].name = t; });
                    s.nameInput.onEndEdit.AddListener(t =>
                    {
                        if (_states[slot] == null) return;
                        if (string.IsNullOrWhiteSpace(t)) { _states[slot].name = DefaultName(slot); s.nameInput.SetTextWithoutNotify(_states[slot].name); }
                    });
                }
                MenuHoverTip.Attach(s.factionButton != null ? s.factionButton.gameObject : null, () => FactionTip(slot));
            }
            if (L.gameMode != null && L.gameMode.label != null) MenuHoverTip.Attach(L.gameMode.label.gameObject, () => ModeTip(L == skirmishLayout ? (int)_session.gameMode : _shownMode));
        }

        private int _shownMode;

        private string FactionTip(int slot)
        {
            PState st = _states[slot];
            if (st == null || st.removed) return null;
            FactionDefinition f = FactionAt(st.faction);
            return f != null ? f.GetDisplayName() : randomFactionName;
        }

        private string ModeTip(int mode) => gameModeTips != null && mode >= 0 && mode < gameModeTips.Length ? gameModeTips[mode] : null;

        private int ActiveCount() { int n = 0; for (int i = 0; i < _rowCount; i++) if (!_states[i].removed) n++; return n; }

        private void OnTypeClicked(int i)
        {
            if (_mode == DetailMode.ReadOnly) return;
            _states[i].bot = !_states[i].bot; // Human <-> Bot AI (jumlah pemain diatur lewat selector jumlah pemain)
            RefreshRows();
        }

        private void OnFactionClicked(int i)
        {
            if (_mode != DetailMode.Skirmish || _states[i].removed) return;
            int fc = FactionCount;
            if (fc == 0) return;
            int f = _states[i].faction + 1;            // -1 (random) -> 0 -> ... -> fc-1 -> random
            _states[i].faction = f >= fc ? -1 : f;
            RefreshRows();
        }

        private void OnColorClicked(int i)
        {
            if (_mode == DetailMode.ReadOnly || _states[i].removed) return;
            int n = Palette().Count;
            for (int step = 1; step <= n; step++)
            {
                int c = (_states[i].color + step) % n;
                bool used = false;
                for (int j = 0; j < _rowCount; j++) if (j != i && !_states[j].removed && _states[j].color == c) { used = true; break; }
                if (!used) { _states[i].color = c; break; }
            }
            RefreshRows();
        }

        private void OnTeamClicked(int i)
        {
            if (_mode != DetailMode.Skirmish || _states[i].removed) return;
            int t = _states[i].team + 1;               // - (tanpa regu) -> 1 -> 2 -> 3 -> 4 -> -
            _states[i].team = t > 3 ? -1 : t;
            RefreshRows();
        }

        private bool _spawnRandom;

        // Skirmish: jumlah pemain (2..maks peta) dan spawn setup (Same as preset / Random).
        private void SetupPlayerOptions()
        {
            DetailLayout D = _layout;
            if (D == null) return;
            var counts = new List<string>();
            for (int n = 2; n <= Mathf.Max(2, _maxPlayers); n++) counts.Add(n.ToString());
            D.playerCount.Setup(counts, Mathf.Clamp(_rowCount - 2, 0, counts.Count - 1), i => { _rowCount = i + 2; RefreshRows(); });
            D.spawn.Setup(L(spawnNames), _spawnRandom ? 1 : 0, i => _spawnRandom = i == 1);
        }

        private void ResetPlayers()
        {
            if (_mode == DetailMode.Skirmish) { DefaultPlayers(); _rowCount = Mathf.Min(2, _maxPlayers); _spawnRandom = false; SetupPlayerOptions(); }
            else if (_mode == DetailMode.Scenario && _selectedMap != null) ScenarioDefaults(_selectedMap.scenario ?? new ScenarioSettings());
            RefreshRows();
        }

        // Akar baris pemain: s.root bila diisi; kalau kosong dipakai induk bersama komponen-komponen baris supaya baris tetap bisa disembunyikan.
        private GameObject SlotRoot(PlayerSlotUI s)
        {
            if (s == null) return null;
            if (s.root != null) return s.root;
            Transform common = null;
            Component[] parts = { s.nameInput, s.typeButton, s.factionButton, s.colorButton, s.teamButton };
            foreach (Component c in parts)
            {
                if (c == null) continue;
                if (common == null) { common = c.transform.parent; continue; }
                while (common != null && !c.transform.IsChildOf(common)) common = common.parent;
            }
            if (common != null && common != transform && !_warnedSlot) { _warnedSlot = true; Debug.LogWarning("[MainMenu] PlayerSlotUI.root belum diisi; memakai induk komponen baris (" + common.name + "). Isi 'root' dengan objek baris pemain."); }
            s.root = common != null ? common.gameObject : null;
            return s.root;
        }
        private bool _warnedSlot;

        private void RefreshRows()
        {
            DetailLayout L = _layout;
            if (L == null) return;
            bool readOnly = _mode == DetailMode.ReadOnly, skirmish = _mode == DetailMode.Skirmish;
            List<Color> palette = Palette();
            for (int i = 0; i < L.slots.Length; i++)
            {
                PlayerSlotUI s = L.slots[i];
                GameObject rowRoot = SlotRoot(s);
                if (s == null || rowRoot == null) continue;
                bool show = i < _rowCount;
                rowRoot.SetActive(show);
                if (!show) continue;
                PState st = _states[i];
                bool removed = st.removed;

                if (s.numberText != null) s.numberText.text = (i + 1).ToString();
                if (s.nameInput != null)
                {
                    s.nameInput.gameObject.SetActive(!removed);
                    s.nameInput.SetTextWithoutNotify(st.name ?? "");
                    s.nameInput.interactable = !readOnly;
                }
                if (s.typeIcon != null) { s.typeIcon.sprite = removed ? removeIcon : (st.bot ? botIcon : humanIcon); s.typeIcon.enabled = s.typeIcon.sprite != null; }
                if (s.typeButton != null) s.typeButton.interactable = !readOnly;

                FactionDefinition f = FactionAt(st.faction);
                if (s.factionButton != null) { s.factionButton.gameObject.SetActive(!removed); s.factionButton.interactable = skirmish; }
                if (s.factionIcon != null) { s.factionIcon.sprite = f != null ? f.icon : randomFactionIcon; s.factionIcon.enabled = s.factionIcon.sprite != null; }

                if (s.colorButton != null) { s.colorButton.gameObject.SetActive(!removed); s.colorButton.interactable = !readOnly; }
                if (s.colorImage != null) s.colorImage.color = palette[Mathf.Clamp(st.color, 0, palette.Count - 1)];

                if (s.teamButton != null) { s.teamButton.gameObject.SetActive(!removed); s.teamButton.interactable = skirmish; }
                if (s.teamText != null) s.teamText.text = st.team < 0 || st.team >= 100 ? noTeamText : string.Format(teamFormat, st.team + 1);
            }
        }

        // ---------------- Opsi game ----------------
        private static List<string> L(string[] a) => new List<string>(a);

        private void ResetOptions()
        {
            _session.fog = FogMode.Revealed;
            _session.startingUnits = StartingUnits.Minimal; // default skirmish: Minimal, lalu Few & Many
            _session.startingTech = StartingTech.None;
            _session.unitCap = GameRules.DefaultUnitCap;
            _session.gameMode = GameMode.Elimination;
            SetupOptions(_session.fog, _session.startingTech, _session.unitCap, _session.startingUnits, _session.gameMode, locked: false);
        }

        // locked = nilai ditampilkan saja (tanpa tombol prev/next). Tidak terkunci = skirmish (mengubah _session).
        private void SetupOptions(FogMode fog, StartingTech tech, int cap, StartingUnits units, GameMode mode, bool locked)
        {
            DetailLayout D = _layout;
            if (D == null) return;
            _shownMode = (int)mode;
            if (locked)
            {
                Locked(D.fog, Name(fogNames, (int)fog));
                Locked(D.tech, Name(startingTechNames, (int)tech));
                Locked(D.unitCap, cap.ToString());
                Locked(D.startingUnits, Name(startingUnitNames, (int)units));
                Locked(D.gameMode, Name(gameModeNames, (int)mode));
                return;
            }
            D.fog.Setup(L(fogNames), (int)fog, i => _session.fog = (FogMode)i);
            var techNames = L(startingTechNames);
            if (techNames.Count > (int)StartingTech.SamePreset) techNames.RemoveAt((int)StartingTech.SamePreset); // "Same as preset" hanya untuk skenario / tutorial
            D.tech.Setup(techNames, Mathf.Clamp((int)tech, 0, techNames.Count - 1), i => _session.startingTech = (StartingTech)i);
            D.startingUnits.Setup(L(startingUnitNames), (int)units, i => _session.startingUnits = (StartingUnits)i);
            D.gameMode.Setup(L(gameModeNames), (int)mode, i => { _session.gameMode = (GameMode)i; _shownMode = i; });
            var caps = new List<string>();
            int capIndex = 0;
            for (int i = 0; i < GameRules.UnitCapOptions.Length; i++)
            {
                caps.Add(GameRules.UnitCapOptions[i].ToString());
                if (GameRules.UnitCapOptions[i] == cap) capIndex = i;
            }
            _session.unitCap = GameRules.UnitCapOptions[capIndex];
            D.unitCap.Setup(caps, capIndex, i => _session.unitCap = GameRules.UnitCapOptions[i]);
        }

        private static string Name(string[] a, int i) => a != null && i >= 0 && i < a.Length ? a[i] : i.ToString();
        private static void Locked(OptionSelector s, string text) { if (s != null) s.Setup(new List<string> { text }, 0, null); }

        // ---------------- Mulai ----------------
        private void StartGame(bool scenario)
        {
            if (_selectedMap == null || database == null) return;
            var palette = Palette();
            var kept = new List<int>();                 // pemain (baris) yang ikut
            for (int i = 0; i < _rowCount; i++) kept.Add(i);
            if (kept.Count < 2) { ShowNotice(minPlayersMessage); return; }

            // Spawn: preset = pemain i di spawn point i; random = pemain di spawn point acak (sebagian spawn point bisa kosong).
            var owners = new List<int>();
            if (!scenario && _spawnRandom)
            {
                var pool = new List<int>();
                for (int i = 0; i < Mathf.Max(_maxPlayers, kept.Count); i++) pool.Add(i);
                for (int i = pool.Count - 1; i > 0; i--) { int r = UnityEngine.Random.Range(0, i + 1); int tmp = pool[i]; pool[i] = pool[r]; pool[r] = tmp; }
                for (int i = 0; i < kept.Count; i++) owners.Add(pool[i]);
            }
            else owners.AddRange(kept);

            ScenarioSettings sc = _selectedMap.scenario ?? new ScenarioSettings();
            SessionData s = new SessionData { mapId = _session.mapId, mapName = _session.mapName };
            if (scenario)
            {
                s.fog = sc.fog; s.startingTech = sc.startingTech; s.gameMode = sc.gameMode;
                s.unitCap = sc.unitCap > 0 ? sc.unitCap : GameRules.DefaultUnitCap;
            }
            else
            {
                s.fog = _session.fog; s.startingUnits = _session.startingUnits; s.startingTech = _session.startingTech;
                s.unitCap = _session.unitCap; s.gameMode = _session.gameMode;
            }

            var teams = new HashSet<int>();
            foreach (int i in kept)
            {
                PState st = _states[i];
                if (st.bot) { ShowNotice(botUnavailableMessage); return; }
                int fi = st.faction;
                if (fi < 0 && FactionCount > 0) fi = UnityEngine.Random.Range(0, FactionCount); // Random: diundi saat mulai
                FactionDefinition f = FactionAt(fi);
                string nm = string.IsNullOrWhiteSpace(st.name) || st.name.Trim() == DefaultName(i) ? null : st.name.Trim();
                int team = st.team < 0 ? 100 + i : st.team; // tanpa regu = regu sendiri (sama dengan regu berbeda per pemain)
                teams.Add(team);
                s.players.Add(new PlayerSetup { isBot = false, factionId = f != null ? f.id : null, team = team, colorIndex = Mathf.Clamp(st.color, 0, palette.Count - 1), name = nm });
            }
            if (teams.Count < 2) { ShowNotice(needTwoTeamsMessage); return; }

            s.fromScenario = scenario;
            GameSession.Current = s;
            // Skenario / tutorial: peta dimuat apa adanya; skirmish: unit awal dibagikan menurut opsi, pemain yang dihapus dibuang & nomor dipadatkan.
            GameSession.PendingMapJson = scenario ? SkirmishBuilder.BuildScenario(_selectedMap) : SkirmishBuilder.Build(_selectedMap, s, database, owners, _spawnRandom);
            GameSaveSystem.PendingLoad = null;
            GameSaveSystem.CurrentSavePath = null;
            SceneManager.LoadScene(gameSceneName);
        }
    }
}