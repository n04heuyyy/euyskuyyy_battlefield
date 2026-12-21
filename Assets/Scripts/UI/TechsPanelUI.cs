// TechsPanelUI.cs
// Letakkan di: Assets/Scripts/Map/TechsPanelUI.cs (folder mana pun di luar "Editor")
//
// Panel "Researched Technologies" (tombol Techs). Terpisah dari UnitListPanelUI (pemilih produksi): hanya daftar
// teknologi yang SUDAH diriset pemain, tampilan entri sama seperti daftar biasa (icon, nama, deskripsi), bisa digulir
// dengan Scrollbar bawaan (tanpa ScrollRect) + roda mouse. Tidak ada klik / detail lain.
//
// Tombol Techs (di bawah tombol Menu) dan panelnya ada di skrip ini (seperti GameMenuUI): pasang di satu objek, isi techsButton + turnManager.
// Setup (susun sendiri di Canvas): techsButton, panelRoot, titleText, closeButton, viewportArea (area terlihat; otomatis diberi RectMask2D),
// entryContainer (objek kosong; dijadikan anak viewportArea & diposisikan lewat kode - tidak perlu Layout Group),
// entryPrefab (Button yang sama dengan entri daftar unit: icon + nama + deskripsi), scrollbar (di LUAR viewportArea), emptyText (opsional).

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Game.Map
{
    public class TechsPanelUI : MonoBehaviour
    {
        [Header("Tombol Techs")]
        [SerializeField] private Button techsButton;
        [SerializeField] private TurnManager turnManager;

        [Header("Panel")]
        public GameObject panelRoot;
        [SerializeField] private TMP_Text titleText;
        public string title = "Researched Technologies";
        [SerializeField] private Button closeButton;

        public RectTransform viewportArea;
        [SerializeField] private RectTransform entryContainer;
        public Button entryPrefab;
        [SerializeField] private Scrollbar scrollbar;
        [SerializeField] private float wheelStep = 60f;

        [Tooltip("Tinggi tiap entri (0 = ikut tinggi prefab).")]
        public float entryHeight = 0f;
        public float spacing = 4f;
        public float padding = 4f;
        [SerializeField] private float iconSize = 40f;
        [SerializeField] private TMP_Text emptyText;
        [SerializeField] private string emptyMessage = "No technologies have been researched yet";

        private readonly List<Button> _entries = new List<Button>();
        private readonly ModalBlocker _blocker = new ModalBlocker();
        private float _scrollOffset;
        private float _contentHeight;

        public bool IsOpen => panelRoot != null && panelRoot.activeSelf;
        private float MaxScroll => viewportArea != null ? Mathf.Max(0f, _contentHeight - viewportArea.rect.height) : 0f;

        private void Awake()
        {
            if (panelRoot != null)
            {
                if (panelRoot.GetComponent<UIBlocksWorldClicks>() == null) panelRoot.AddComponent<UIBlocksWorldClicks>();
                panelRoot.SetActive(false);
            }
            if (techsButton == null) techsButton = GetComponent<Button>();
            if (techsButton != null) techsButton.onClick.AddListener(OnTechsClicked);
            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (scrollbar != null) scrollbar.onValueChanged.AddListener(OnScrollbarChanged);
        }

        private void OnTechsClicked()
        {
            if (ResearchManager.Instance == null) return;
            int owner = turnManager != null ? turnManager.ActiveOwner : 0;
            List<TechnologyDefinition> all = ResearchManager.Instance.GetCompleted(owner);
            GameRules gr = GameRules.Current;
            FactionDefinition f = gr != null ? gr.GetFaction(owner) : null;
            if (f != null) all = all.FindAll(t => t != null && f.OwnsTechnology(t, gr.database)); // hanya teknologi milik faksi pemain ini
            Open(all);
        }

        public void Open(List<TechnologyDefinition> techs)
        {
            if (titleText != null) titleText.text = title;
            if (panelRoot != null) { panelRoot.SetActive(true); _blocker.Show(panelRoot); }
            PrepareScrollbar();
            Rebuild(techs ?? new List<TechnologyDefinition>());
        }

        public void Close()
        {
            _blocker.Hide();
            if (panelRoot != null) panelRoot.SetActive(false);
        }

        private void Rebuild(List<TechnologyDefinition> techs)
        {
            if (entryContainer == null || entryPrefab == null || viewportArea == null)
            {
                Debug.LogWarning("[TechsPanelUI] viewportArea / entryContainer / entryPrefab belum diisi.");
                return;
            }

            if (viewportArea.GetComponent<RectMask2D>() == null && viewportArea.GetComponent<Mask>() == null) viewportArea.gameObject.AddComponent<RectMask2D>();
            if (!entryContainer.IsChildOf(viewportArea)) entryContainer.SetParent(viewportArea, false);
            foreach (LayoutGroup lg in entryContainer.GetComponents<LayoutGroup>()) lg.enabled = false;
            foreach (ContentSizeFitter f in entryContainer.GetComponents<ContentSizeFitter>()) f.enabled = false;
            foreach (ScrollRect sr in entryContainer.GetComponentsInParent<ScrollRect>(true)) sr.enabled = false;

            float h = entryHeight > 0f ? entryHeight : Mathf.Max(20f, ((RectTransform)entryPrefab.transform).rect.height);

            while (_entries.Count < techs.Count)
            {
                Button b = Instantiate(entryPrefab, entryContainer);
                if (b.targetGraphic != null) b.targetGraphic.raycastTarget = true;
                _entries.Add(b);
            }

            for (int i = 0; i < _entries.Count; i++)
            {
                bool active = i < techs.Count && techs[i] != null;
                _entries[i].gameObject.SetActive(active);
                if (!active) continue;

                var rt = (RectTransform)_entries[i].transform;
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.sizeDelta = new Vector2(0f, h);
                rt.anchoredPosition = new Vector2(0f, -(padding + i * (h + spacing)));
                foreach (LayoutElement le in _entries[i].GetComponents<LayoutElement>()) le.ignoreLayout = true;

                TechnologyDefinition t = techs[i];
                ListEntryView view = ListEntryView.Ensure(_entries[i]);
                view.SetIconOnlyLayout(false);
                if (view.icon != null)
                {
                    view.icon.sprite = t.icon;
                    view.icon.enabled = t.icon != null;
                    UnitIconUtility.ApplyIconSize(view.icon, iconSize);
                }
                view.SetTexts(t.GetDisplayName(), t.description ?? "", "");
                view.SetTextsVisible(true);
                if (view.turnsText != null) view.turnsText.gameObject.SetActive(false);
                _entries[i].interactable = true;
            }

            int count = 0;
            foreach (TechnologyDefinition t in techs) if (t != null) count++;
            _contentHeight = count > 0 ? padding * 2f + count * h + (count - 1) * spacing : 0f;

            entryContainer.anchorMin = new Vector2(0f, 1f);
            entryContainer.anchorMax = new Vector2(1f, 1f);
            entryContainer.pivot = new Vector2(0.5f, 1f);
            entryContainer.offsetMin = new Vector2(0f, entryContainer.offsetMin.y);
            entryContainer.offsetMax = new Vector2(0f, entryContainer.offsetMax.y);
            entryContainer.sizeDelta = new Vector2(0f, _contentHeight);
            if (emptyText != null) { emptyText.text = emptyMessage; emptyText.gameObject.SetActive(count == 0); }
            SetScroll(0f);
        }

        private void PrepareScrollbar()
        {
            if (scrollbar == null) return;
            var sbRt = (RectTransform)scrollbar.transform;
            if (viewportArea != null && sbRt.IsChildOf(viewportArea)) sbRt.SetParent(viewportArea.parent, true);
            scrollbar.gameObject.SetActive(true);
            sbRt.SetAsLastSibling();
            foreach (Graphic g in scrollbar.GetComponentsInChildren<Graphic>(true)) { g.enabled = true; g.gameObject.SetActive(true); }
            if (scrollbar.targetGraphic == null && scrollbar.handleRect != null) scrollbar.targetGraphic = scrollbar.handleRect.GetComponent<Graphic>();
            scrollbar.interactable = true;
        }

        private void SetScroll(float offset)
        {
            _scrollOffset = Mathf.Clamp(offset, 0f, MaxScroll);
            if (entryContainer != null) entryContainer.anchoredPosition = new Vector2(entryContainer.anchoredPosition.x, _scrollOffset);

            if (scrollbar != null)
            {
                float max = MaxScroll;
                float vh = viewportArea != null ? viewportArea.rect.height : 1f;
                scrollbar.size = _contentHeight > 0f ? Mathf.Clamp01(vh / _contentHeight) : 1f;
                scrollbar.interactable = max > 0.5f;
                float t = max > 0f ? _scrollOffset / max : 0f; // 0 = paling atas
                bool topIsOne = scrollbar.direction == Scrollbar.Direction.BottomToTop || scrollbar.direction == Scrollbar.Direction.RightToLeft;
                scrollbar.SetValueWithoutNotify(topIsOne ? 1f - t : t);
            }
        }

        private void OnScrollbarChanged(float value)
        {
            if (scrollbar == null) return;
            bool topIsOne = scrollbar.direction == Scrollbar.Direction.BottomToTop || scrollbar.direction == Scrollbar.Direction.RightToLeft;
            float t = topIsOne ? 1f - value : value;
            _scrollOffset = Mathf.Clamp(t * MaxScroll, 0f, MaxScroll);
            if (entryContainer != null) entryContainer.anchoredPosition = new Vector2(entryContainer.anchoredPosition.x, _scrollOffset);
        }

        private void Update()
        {
            if (!IsOpen || Mouse.current == null || viewportArea == null || MaxScroll <= 0f) return;
            Vector2 mouse = Mouse.current.position.ReadValue();
            Canvas canvas = viewportArea.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (!RectTransformUtility.RectangleContainsScreenPoint(viewportArea, mouse, cam)) return;
            float wheel = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) < 0.01f) return;
            SetScroll(_scrollOffset - Mathf.Sign(wheel) * wheelStep);
        }
    }
}