// TutorialMessageUI.cs
// Dialog pesan tutorial (versi besar dari NoticeDialogUI). Dibuat otomatis di scene permainan; TIDAK perlu dipasang di Inspector.
// Isi pesan ada di JSON map (GameMapData.tutorialMessages):
//   {"trigger":"start","title":"Selamat datang","text":"..."}                 -> muncul sekali di awal permainan
//   {"trigger":"selectUnit","target":"infantry","text":"..."}                 -> muncul saat unit bertipe itu dipilih PERTAMA kali
//   {"trigger":"selectBuilding","target":"town_center","text":"..."}           -> sama untuk bangunan
// Tiap pesan hanya muncul sekali (ikut disimpan di save). "\n" di teks = baris baru.

using System.Collections.Generic;
using MapTools;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Map
{
    public class TutorialMessageUI : MonoBehaviour
    {
        public static readonly HashSet<string> Shown = new HashSet<string>();

        public Vector2 panelSize = new Vector2(1200f, 760f);
        public float titleSize = 64f;
        public float bodySize = 40f;
        public string okLabel = "OK";

        private GridMapLoader _loader;
        private UnitInteractionController _ui;
        private GameMapData _data;
        private bool _startQueued;
        private readonly Queue<TutorialMessage> _queue = new Queue<TutorialMessage>();
        private readonly ModalBlocker _blocker = new ModalBlocker { alwaysOverride = true, sortingBoost = 650 };
        private GameObject _canvasGo, _panel;
        private TMP_Text _title, _body;
        private bool _open;

        private static bool s_hooked;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void HookSceneLoaded()
        {
            if (s_hooked) return; s_hooked = true;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (sc, mode) => AutoCreate(); // scene permainan dimuat dari menu: pembuatan otomatis juga harus jalan
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoCreate()
        {
            if (FindAnyObjectByType<GridMapLoader>() == null) return;
            if (FindAnyObjectByType<TutorialMessageUI>() != null) return;
            Shown.Clear();
            new GameObject("TutorialMessageUI (auto)").AddComponent<TutorialMessageUI>();
        }

        private static string Key(TutorialMessage m) => !string.IsNullOrEmpty(m.id) ? m.id : (m.trigger + ":" + m.target + ":" + (m.text != null && m.text.Length > 24 ? m.text.Substring(0, 24) : m.text));

        private void Update()
        {
            if (_loader == null) _loader = GridMapLoader.Current;
            if (_loader == null || _loader.CurrentMapData == null) return;

            if (_data != _loader.CurrentMapData)
            {
                _data = _loader.CurrentMapData;
                _startQueued = false;
            }
            if (_data.tutorialMessages == null || _data.tutorialMessages.Count == 0) return;

            if (_ui == null)
            {
                _ui = FindAnyObjectByType<UnitInteractionController>();
                if (_ui != null)
                {
                    _ui.OnSelectionChanged += OnUnitSelected;
                    _ui.OnBuildingSelectionChanged += OnBuildingSelected;
                }
            }

            if (!_startQueued)
            {
                _startQueued = true;
                bool resumed = GameSession.Current != null && GameSession.Current.resumed;
                if (!resumed) foreach (TutorialMessage m in _data.tutorialMessages) if (m != null && m.trigger == "start") Enqueue(m);
            }
        }

        private void OnDestroy()
        {
            if (_ui != null) { _ui.OnSelectionChanged -= OnUnitSelected; _ui.OnBuildingSelectionChanged -= OnBuildingSelected; }
        }

        private void OnUnitSelected(UnitView u) { if (u != null) Trigger("selectUnit", u.typeId); }
        private void OnBuildingSelected(BuildingView b) { if (b != null) Trigger("selectBuilding", b.typeId); }

        private void Trigger(string trigger, string type)
        {
            if (_data == null || _data.tutorialMessages == null) return;
            foreach (TutorialMessage m in _data.tutorialMessages)
                if (m != null && m.trigger == trigger && string.Equals(m.target, type, System.StringComparison.OrdinalIgnoreCase)) Enqueue(m);
        }

        private void Enqueue(TutorialMessage m)
        {
            if (!Shown.Add(Key(m))) return; // sekali saja
            _queue.Enqueue(m);
            if (!_open) ShowNext();
        }

        private void ShowNext()
        {
            if (_queue.Count == 0) return;
            TutorialMessage m = _queue.Dequeue();
            Build();
            _title.text = m.title ?? "";
            _title.gameObject.SetActive(!string.IsNullOrEmpty(m.title));
            _body.text = (m.text ?? "").Replace("\\n", "\n");
            _open = true;
            _panel.SetActive(true);
            _blocker.Show(_panel);
        }

        private void Close()
        {
            _blocker.Hide();
            _open = false;
            if (_panel != null) _panel.SetActive(false);
            ShowNext();
        }

        private void Build()
        {
            if (_canvasGo != null) return;
            TMP_FontAsset font = null;
            var notice = FindAnyObjectByType<NoticeDialogUI>();
            if (notice != null && notice.messageText != null) font = notice.messageText.font;

            _canvasGo = new GameObject("TutorialCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            _canvasGo.transform.SetParent(transform, false);
            var cv = _canvasGo.GetComponent<Canvas>();
            cv.renderMode = RenderMode.ScreenSpaceOverlay; cv.sortingOrder = 100;
            var sc = _canvasGo.GetComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920f, 1080f); sc.matchWidthOrHeight = 0.5f;

            _panel = new GameObject("Panel", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(UIBlocksWorldClicks));
            _panel.transform.SetParent(_canvasGo.transform, false);
            var prt = (RectTransform)_panel.transform;
            prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
            prt.sizeDelta = panelSize;
            _panel.GetComponent<Image>().color = new Color(0.1f, 0.12f, 0.16f, 0.98f);
            var v = _panel.GetComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(48, 48, 40, 40); v.spacing = 28;
            v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;

            _title = MakeText("Title", titleSize, font, TextAlignmentOptions.Center, FontStyles.Bold, 0f);
            _body = MakeText("Body", bodySize, font, TextAlignmentOptions.TopLeft, FontStyles.Normal, 1f);

            var btnGo = new GameObject("OK", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            btnGo.transform.SetParent(_panel.transform, false);
            btnGo.GetComponent<Image>().color = new Color(0.15f, 0.55f, 0.85f, 1f);
            var ble = btnGo.GetComponent<LayoutElement>(); ble.preferredHeight = 90f; ble.preferredWidth = 320f;
            btnGo.GetComponent<Button>().onClick.AddListener(Close);
            var lbl = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            lbl.transform.SetParent(btnGo.transform, false);
            var lrt = (RectTransform)lbl.transform; lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one; lrt.offsetMin = lrt.offsetMax = Vector2.zero;
            var lt = lbl.GetComponent<TextMeshProUGUI>();
            if (font != null) lt.font = font;
            lt.text = okLabel; lt.fontSize = 44; lt.alignment = TextAlignmentOptions.Center; lt.color = Color.white; lt.raycastTarget = false;
            _panel.SetActive(false);
        }

        private TMP_Text MakeText(string name, float size, TMP_FontAsset font, TextAlignmentOptions align, FontStyles style, float flexH)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            go.transform.SetParent(_panel.transform, false);
            var t = go.GetComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.fontSize = size; t.alignment = align; t.fontStyle = style; t.color = Color.white; t.raycastTarget = false;
            go.GetComponent<LayoutElement>().flexibleHeight = flexH;
            return t;
        }
    }
}