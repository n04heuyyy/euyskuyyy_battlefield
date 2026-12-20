// LimitsHudUI.cs
// Letakkan di: Assets/Scripts/Map/LimitsHudUI.cs (folder mana pun di luar "Editor")
//
// Teks batas Unit / Building / Mega Building di dekat tombol End Turn (pojok kanan atas).
// Menampilkan angka untuk pemain yang sedang AKTIF (turnManager.ActiveOwner). Teks jadi merah
// kalau sudah penuh. Semua TMP_Text opsional - kosongkan yang tidak mau ditampilkan.

using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Game.Map
{
    public class LimitsHudUI : MonoBehaviour
    {
        [SerializeField] private GameRules gameRules;
        [SerializeField] private TurnManager turnManager;
        [Tooltip("Opsional: warna pemain (teamColors) untuk teks giliran.")]
        public GameDatabase database;

        public TMP_Text unitText;
        [SerializeField] private TMP_Text buildingText;
        [SerializeField] private TMP_Text megaBuildingText;
        [Tooltip("Opsional: jumlah TC yang dimiliki (penentu batas building & mega building).")]
        [SerializeField] private TMP_Text townCenterText;
        [Tooltip("Opsional: putaran & giliran pemain aktif, di grup yang sama dengan batas unit/building.")]
        [SerializeField] private TMP_Text turnText;
        [SerializeField] private string turnFormat = "Turn {0} - Player {1}";

        public string unitFormat = "{0}/{1}";
        [SerializeField] private string buildingFormat = "{0}/{1}";
        [SerializeField] private string megaBuildingFormat = "{0}/{1}";
        [SerializeField] private string townCenterFormat = "TC: {0}";

        public Color normalColor = Color.white;
        [SerializeField] private Color fullColor = new Color(1f, 0.4f, 0.4f);
        [Tooltip("Jeda refresh (detik) - hitungan tidak perlu tiap frame.")]
        [SerializeField] private float refreshInterval = 0.25f;

        [Header("Daftar pemain (klik HUD batas)")]
        [Tooltip("Opsional: dialog untuk pemberitahuan pencapaian industri pemain lain. Kosong = dicari otomatis.")]
        public NoticeDialogUI notice;
        [SerializeField] private string industryNoticeFormat = "Player {0} reached Industry Level {1}.";
        [Tooltip("Ukuran huruf & tinggi baris popup daftar pemain.")]
        [SerializeField] private float popupFontSize = 34f;
        [SerializeField] private Color popupDimColor = new Color(0f, 0f, 0f, 0.6f);
        [SerializeField] private Color popupPanelColor = new Color(0.12f, 0.14f, 0.18f, 0.97f);
        [Tooltip("Ukuran ikon faksi (px) & tinggi baris di popup daftar pemain. Nilai lama popupRowSize tidak dipakai lagi.")]
        [SerializeField] private float popupFactionIconSize = 140f;
        [SerializeField] private float popupRowWidth = 1250f;
        private float RowH => Mathf.Max(popupFactionIconSize + 8f, 90f);

        private float _nextRefresh;
        private GameObject _popup;

        private void OnEnable()
        {
            if (gameRules != null) gameRules.OnRulesChanged += Refresh;
        }

        private void OnDisable()
        {
            if (gameRules != null) gameRules.OnRulesChanged -= Refresh;
            if (_subscribed && ResearchManager.Instance != null) ResearchManager.Instance.OnResearchCompleted -= OnResearchDone;
            _subscribed = false;
        }

        private bool HudHit(Vector2 mouse)
        {
            foreach (TMP_Text t in new[] { unitText, buildingText, megaBuildingText, townCenterText, turnText })
            {
                if (t == null || !t.gameObject.activeInHierarchy) continue;
                var rt = t.rectTransform;
                if (RectTransformUtility.RectangleContainsScreenPoint(rt, mouse, CanvasCamera(rt))) return true;
            }
            return false;
        }

        private static Camera CanvasCamera(RectTransform rt)
        {
            Canvas c = rt.GetComponentInParent<Canvas>();
            return c != null && c.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? c.rootCanvas.worldCamera : null;
        }

        private void HandlePlayerListInput()
        {
            Mouse m = Mouse.current;
            if (m == null) return;
            if (_popup != null && _popup.activeSelf)
            {
                bool esc = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
                if (m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame || esc) _popup.SetActive(false);
                return;
            }
            if (m.leftButton.wasPressedThisFrame && HudHit(m.position.ReadValue())) ShowPlayerList();
        }

        /// <summary>Daftar pemain permainan ini: warna, nama, tipe (Human/Bot), faksi, regu, dan status (tersingkir).</summary>
        public void ShowPlayerList()
        {
            if (GameSession.Current == null || GameSession.Current.players.Count == 0) return;
            Canvas cv = (unitText != null ? unitText : turnText) != null ? (unitText != null ? unitText : turnText).GetComponentInParent<Canvas>() : null;
            if (cv == null) cv = FindAnyObjectByType<Canvas>();
            if (cv == null) return;
            TMP_FontAsset font = (unitText != null ? unitText.font : (turnText != null ? turnText.font : null));

            if (_popup != null) Destroy(_popup);
            _popup = new GameObject("PlayerListPopup", typeof(RectTransform), typeof(Image));
            _popup.transform.SetParent(cv.rootCanvas.transform, false);
            var root = (RectTransform)_popup.transform;
            root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one; root.offsetMin = root.offsetMax = Vector2.zero;
            _popup.GetComponent<Image>().color = popupDimColor;
            _popup.transform.SetAsLastSibling();

            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            panel.transform.SetParent(root, false);
            var prt = (RectTransform)panel.transform;
            prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
            panel.GetComponent<Image>().color = popupPanelColor;
            var vlg = panel.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(16, 16, 12, 12); vlg.spacing = 6;
            vlg.childControlWidth = vlg.childControlHeight = true; vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;
            var fit = panel.GetComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize; fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            for (int o = 0; o < GameSession.Current.players.Count; o++)
            {
                PlayerSetup ps = GameSession.Current.players[o];
                bool out_ = turnManager != null && turnManager.IsEliminated(o);
                var row = new GameObject("Row" + o, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
                row.transform.SetParent(panel.transform, false);
                var le = row.GetComponent<LayoutElement>(); le.preferredWidth = popupRowWidth; le.preferredHeight = RowH;
                var h = row.GetComponent<HorizontalLayoutGroup>();
                h.spacing = 12; h.childAlignment = TextAnchor.MiddleLeft;
                h.childControlWidth = h.childControlHeight = true; h.childForceExpandWidth = false; h.childForceExpandHeight = true;

                var sw = new GameObject("Color", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                sw.transform.SetParent(row.transform, false);
                sw.GetComponent<Image>().color = database != null ? database.GetTeamColor(o) : Color.white;
                var sle = sw.GetComponent<LayoutElement>(); sle.preferredWidth = 22f; sle.preferredHeight = RowH;

                FactionDefinition f = database != null && ps != null && !string.IsNullOrEmpty(ps.factionId) ? database.GetFaction(ps.factionId) : null;
                if (f != null && f.icon != null)
                {
                    var ic = new GameObject("Faction", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                    ic.transform.SetParent(row.transform, false);
                    var im = ic.GetComponent<Image>(); im.sprite = f.icon; im.preserveAspect = true;
                    var ile = ic.GetComponent<LayoutElement>(); ile.preferredWidth = popupFactionIconSize; ile.preferredHeight = popupFactionIconSize; ile.minWidth = popupFactionIconSize; ile.minHeight = popupFactionIconSize;
                }

                string name = GameSession.DisplayName(o);
                string type = ps != null && ps.isBot ? "Bot AI" : "Human";
                string team = ps != null && ps.team >= 0 && ps.team < 100 ? "Team " + (ps.team + 1) : "-";
                string status = out_ ? "Eliminated" : (turnManager != null && turnManager.ActiveOwner == o ? "Turn" : "");
                AddCell(row.transform, font, name, 230f, out_, popupFontSize);
                AddCell(row.transform, font, f != null ? f.GetDisplayName() : "-", 220f, out_, popupFontSize);
                AddCell(row.transform, font, type, 110f, out_, popupFontSize);
                AddCell(row.transform, font, team, 130f, out_, popupFontSize);
                TechnologyDefinition ind = HighestIndustry(o);
                AddCell(row.transform, font, "Lv " + Roman(ind != null ? ind.industryLevel : 1), 110f, out_, popupFontSize); // tanpa icon; tidak ada = Lv I
                AddCell(row.transform, font, status, 180f, out_, popupFontSize);
            }
            _popup.SetActive(true);
        }

        private static void AddCell(Transform parent, TMP_FontAsset font, string text, float width, bool dim, float fontSize = 34f)
        {
            var go = new GameObject("Cell", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.text = text; t.fontSize = fontSize; t.overflowMode = TextOverflowModes.Ellipsis;
            t.color = dim ? new Color(1f, 1f, 1f, 0.4f) : Color.white;
            t.alignment = TextAlignmentOptions.MidlineLeft;
            t.raycastTarget = false;
            var le = go.GetComponent<LayoutElement>(); le.preferredWidth = width; le.minWidth = width;
        }

        private static string Roman(int n) { return n >= 3 ? "III" : n == 2 ? "II" : "I"; }

        private TechnologyDefinition HighestIndustry(int owner)
        {
            if (ResearchManager.Instance == null) return null;
            TechnologyDefinition best = null;
            foreach (TechnologyDefinition t in ResearchManager.Instance.GetCompleted(owner))
                if (t != null && t.isIndustryLevel && (best == null || t.industryLevel > best.industryLevel)) best = t;
            return best;
        }

        // ---- Pemberitahuan: pemain lain meraih industry level baru (ditampilkan saat giliran pemain tersebut) ----
        private readonly System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<string>> _pending = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<string>>();
        private bool _subscribed;
        private int _lastActive = -1;

        private void OnResearchDone(int owner, TechnologyDefinition tech, BuildingView building)
        {
            if (tech == null || !tech.isIndustryLevel || GameSession.Current == null) return;
            string msg = string.Format(industryNoticeFormat, GameSession.DisplayName(owner), tech.industryLevel);
            for (int o = 0; o < GameSession.Current.players.Count; o++)
            {
                if (o == owner || GameSession.Current.players[o].isBot) continue;
                if (turnManager != null && turnManager.IsEliminated(o)) continue;
                if (!_pending.TryGetValue(o, out var list)) _pending[o] = list = new System.Collections.Generic.List<string>();
                list.Add(msg);
            }
        }

        private void PumpNotices()
        {
            if (!_subscribed && ResearchManager.Instance != null) { ResearchManager.Instance.OnResearchCompleted += OnResearchDone; _subscribed = true; }
            if (turnManager == null) return;
            int a = turnManager.ActiveOwner;
            if (a == _lastActive) return;
            _lastActive = a;
            if (!_pending.TryGetValue(a, out var list) || list.Count == 0) return;
            if (notice == null) notice = SceneRefs.Notice;
            if (notice != null) foreach (string m in list) notice.Show(m);
            list.Clear();
        }

        private void Update()
        {
            PumpNotices();
            HandlePlayerListInput();
            if (Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + refreshInterval;
            Refresh();
        }

        public void Refresh()
        {
            if (gameRules == null) return;
            int owner = turnManager != null ? turnManager.ActiveOwner : 0;

            int tc = gameRules.CountTownCenters(owner);
            Set(unitText, unitFormat, gameRules.CountUnits(owner), gameRules.UnitCap);
            Set(buildingText, buildingFormat, gameRules.CountFactories(owner), GameRules.GetFactoryLimit(tc));
            Set(megaBuildingText, megaBuildingFormat, gameRules.CountMegaBuildings(owner), GameRules.GetMegaBuildingLimit(tc));
            if (townCenterText != null) townCenterText.text = string.Format(townCenterFormat, tc);
            if (turnText != null && turnManager != null) turnText.text = TurnLabel.Format(turnFormat, turnManager.TurnNumber, owner, database, false); // HUD sempit: nomor pemain saja
        }

        private void Set(TMP_Text text, string format, int count, int limit)
        {
            if (text == null) return;
            text.text = string.Format(format, count, limit);
            text.color = count >= limit ? fullColor : normalColor;
        }
    }
}