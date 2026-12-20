// BuilderPanelUI.cs
// Letakkan di: Assets/Scripts/Map/BuilderPanelUI.cs (folder mana pun di luar "Editor")
//
// Panel bawah KHUSUS unit builder (UnitDefinition.buildableBuildings): berisi icon bangunan yang bisa dibangun.
// Muncul otomatis kalau unit builder milik pemain aktif dipilih (di map, bukan di dalam garrison). Hover icon = tooltip nama
// + jumlah aksi yang dibutuhkan unit terpilih (1 aksi memulai + aksi membangun, lihat BuildingDefinition.GetActionsNeeded).
// Klik icon = mode pilih lokasi (BuildPlacementController). TC tidak ditampilkan (hanya bisa dari map editor).
//
// Setup: panelRoot (panel sendiri di Canvas), buttonContainer (Layout Group), buttonPrefab (Button: 1 Image icon selain latar),
// tooltipRoot + tooltipText (panel kecil). Semua dihubungkan lewat drag di Inspector.

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Game.Map
{
    [DefaultExecutionOrder(-100)] // klik tombol harus dipakai SEBELUM UnitInteractionController memproses klik map
    public class BuilderPanelUI : MonoBehaviour
    {
        public UnitInteractionController interactionController;
        [SerializeField] private BuildPlacementController buildController;
        [SerializeField] private GameRules gameRules;

        [Header("UI")]
        public GameObject panelRoot;
        [SerializeField] private Transform buttonContainer;
        [Tooltip("Button: latar + 1 Image icon (anak). Teks di dalamnya (kalau ada) dikosongkan.")]
        [SerializeField] private Button buttonPrefab;
        [SerializeField] private float iconSize = 48f;
        [Header("Susunan grid (9 x 3, seperti ability bar: dari kiri-atas container, baris berikutnya DI BAWAH)")]
        [SerializeField] private int columns = 9;
        [SerializeField] private int maxRows = 3;
        [SerializeField] private Vector2 cellSpacing = new Vector2(6f, 6f);
        [Tooltip("Opsional: klik KANAN icon bangunan membuka panel info lengkapnya.")]
        [SerializeField] private UnitFullInfoPanelUI fullInfoPanel;
        [Range(0f, 1f)] [SerializeField] private float unavailableAlpha = 0.4f;

        [Header("Tooltip hover")]
        public GameObject tooltipRoot;
        [SerializeField] private TMP_Text tooltipText;
        [SerializeField] private Vector2 tooltipOffset = new Vector2(16f, -16f);
        [Tooltip("{0} = nama bangunan, {1} = jumlah aksi.")]
        [SerializeField] private string tooltipFormat = "{0}\\n{1} actions";

        private UnitView _unit;
        private readonly List<Button> _buttons = new List<Button>();
        private readonly List<BuildingDefinition> _defs = new List<BuildingDefinition>();
        private int EntryCount => _defs.Count;
        private readonly List<string> _reasons = new List<string>();
        private float _nextRefresh;
        private bool _tipPrepared;

        private void Awake()
        {
            if (buttonContainer != null)
            {
                foreach (LayoutGroup lg in buttonContainer.GetComponents<LayoutGroup>()) lg.enabled = false;
                var fit = buttonContainer.GetComponent<ContentSizeFitter>();
                if (fit != null) fit.enabled = false;
            }
            if (panelRoot != null) panelRoot.SetActive(false);
            if (tooltipRoot != null) tooltipRoot.SetActive(false);
        }

        private void OnEnable()
        {
            if (interactionController != null) interactionController.OnSelectionChanged += HandleSelection;
        }

        private void OnDisable()
        {
            if (interactionController != null) interactionController.OnSelectionChanged -= HandleSelection;
        }

        /// <summary>
        /// Bangunan yang bisa dibangun unit ini: kalau buildableBuildings diisi, daftar itu (pembatasan khusus unit); kalau KOSONG, semua bangunan
        /// dalam daftar faksi pemain (unit dengan daya buat > 0). Teknologi industri yang belum dimiliki menyembunyikan bangunannya.
        /// </summary>
        public static List<BuildingDefinition> BuildableFor(UnitDefinition def, int owner)
        {
            var result = new List<BuildingDefinition>();
            if (def == null || def.repairPower <= 0f) return result;
            IEnumerable<BuildingDefinition> source = def.buildableBuildings;
            if (def.buildableBuildings == null || def.buildableBuildings.Count == 0)
            {
                GameRules rules = GameRules.Current;
                FactionDefinition f = rules != null ? rules.GetFaction(owner) : null;
                source = f != null ? f.buildings : (rules != null && rules.database != null ? rules.database.buildings : null);
            }
            if (source == null) return result;
            foreach (BuildingDefinition d in source)
            {
                if (d == null || d.IsTownCenter || d.GetActionsNeeded(def) <= 0) continue;
                if (HiddenByIndustry(d, owner)) continue;
                result.Add(d);
            }
            // Tahap pembangunan terrain object (road, trench, ...) yang terrain objectnya buildable: ikut di daftar (setelah bangunan) kalau unit memakai daftar default.
            if (def.buildableBuildings == null || def.buildableBuildings.Count == 0)
            {
                GameRules rules2 = GameRules.Current;
                GameDatabase db = rules2 != null ? rules2.database : null;
                if (db != null && db.buildings != null)
                    foreach (BuildingDefinition d in db.buildings)
                    {
                        if (d == null || d.becomesTerrainObject == null || !d.becomesTerrainObject.buildable || result.Contains(d) || d.GetActionsNeeded(def) <= 0) continue;
                        if (HiddenByIndustry(d, owner)) continue;
                        result.Add(d);
                    }
            }
            return result;
        }

        private static bool HiddenByIndustry(BuildingDefinition d, int owner)
        {
            if (d.requiredTechnologies == null || ResearchManager.Instance == null) return false;
            foreach (TechnologyDefinition t in d.requiredTechnologies)
                if (t != null && t.isIndustryLevel && !ResearchManager.Instance.Has(owner, t)) return true;
            return false;
        }

        private static bool HasBuildable(UnitDefinition def, int owner) => BuildableFor(def, owner).Count > 0;

        private void HandleSelection(UnitView unit)
        {
            bool show = unit != null && interactionController != null && unit.owner == interactionController.activeOwner
                        && unit.CanActFromInside && HasBuildable(unit.Definition, unit.owner);
            _unit = show ? unit : null;

            if (panelRoot != null) panelRoot.SetActive(show);
            if (!show) { HideTip(); return; }
            Rebuild();
        }

        private void Rebuild()
        {
            _defs.Clear();
            _defs.AddRange(BuildableFor(_unit.Definition, _unit.owner));
            int cap = Mathf.Max(1, columns) * Mathf.Max(1, maxRows);
            if (_defs.Count > cap) _defs.RemoveRange(cap, _defs.Count - cap);

            if (buttonContainer == null || buttonPrefab == null)
            {
                Debug.LogWarning("[BuilderPanelUI] buttonContainer / buttonPrefab belum diisi.");
                return;
            }

            while (_buttons.Count < EntryCount)
            {
                Button b = Instantiate(buttonPrefab, buttonContainer);
                if (b.targetGraphic != null) b.targetGraphic.raycastTarget = true;
                _buttons.Add(b); // klik ditangani manual di HandleClick (hit-test kursor), tidak lewat onClick
            }

            for (int i = 0; i < _buttons.Count; i++)
            {
                bool active = i < EntryCount;
                _buttons[i].gameObject.SetActive(active);
                if (!active) continue;

                Image icon = UnitIconUtility.EnsureIcon(_buttons[i]);
                if (icon != null)
                {
                    icon.sprite = _defs[i].GetSpriteForOwner(_unit.owner);
                    icon.enabled = icon.sprite != null;
                    icon.raycastTarget = false;
                    UnitIconUtility.ApplyIconSize(icon, iconSize);
                }
                TMP_Text t = _buttons[i].GetComponentInChildren<TMP_Text>(true);
                if (t != null) t.text = "";
            }
            LayoutButtons();
            RefreshInteractable();
        }

        private void LayoutButtons()
        {
            if (buttonContainer == null || buttonPrefab == null) return;
            Vector2 size = ((RectTransform)buttonPrefab.transform).rect.size;
            if (size.x <= 1f || size.y <= 1f) size = ((RectTransform)buttonPrefab.transform).sizeDelta;
            if (size.x <= 1f || size.y <= 1f) size = new Vector2(iconSize, iconSize);
            int cols = Mathf.Max(1, columns), n = 0;
            for (int i = 0; i < _buttons.Count; i++)
            {
                if (_buttons[i] == null || !_buttons[i].gameObject.activeSelf) continue;
                var rt = (RectTransform)_buttons[i].transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                rt.sizeDelta = size;
                rt.localScale = Vector3.one;
                rt.anchoredPosition = new Vector2((n % cols) * (size.x + cellSpacing.x), -(n / cols) * (size.y + cellSpacing.y));
                n++;
            }
        }

        private void RefreshInteractable()
        {
            if (_unit == null) return;
            bool canAct = _unit.actionsRemaining > 0;
            _reasons.Clear();
            for (int i = 0; i < EntryCount && i < _buttons.Count; i++)
            {
                string reason = null;
                bool allowed = i >= _defs.Count || gameRules == null || gameRules.CanBuild(_unit.owner, _defs[i], out reason);
                bool ok = canAct && allowed;
                _reasons.Add(!canAct ? "No remaining actions" : (allowed ? "" : (string.IsNullOrEmpty(reason) ? "Cannot be built" : reason)));
                _buttons[i].interactable = ok;
                if (_buttons[i].targetGraphic != null)
                {
                    Color c = _buttons[i].targetGraphic.color;
                    c.a = ok ? 1f : unavailableAlpha;
                    _buttons[i].targetGraphic.color = c;
                }
            }
        }

        private void OnClicked(int index)
        {
            if (_unit == null || index < 0 || index >= EntryCount || buildController == null) return;
            if (index < _defs.Count) buildController.BeginPlacement(_unit, _defs[index]);
        }

        private void Update()
        {
            if (_unit == null) return;
            if (Time.unscaledTime >= _nextRefresh)
            {
                _nextRefresh = Time.unscaledTime + 0.2f;
                RefreshInteractable();
            }
            HandleClick();
            UpdateTooltip();
        }

        private int HoveredIndex(Vector2 mouse)
        {
            // Jangan aktif kalau panel lain (full info panel, daftar unit, menu, ...) sedang menutupi icon ini.
            if (fullInfoPanel != null && fullInfoPanel.IsOpen) return -1;
            if (panelRoot != null && !UIPointerUtility.IsTopmostUIUnder(panelRoot.transform)) return -1;
            for (int i = 0; i < EntryCount && i < _buttons.Count; i++)
            {
                if (!_buttons[i].gameObject.activeInHierarchy) continue;
                var rt = (RectTransform)_buttons[i].transform;
                Canvas canvas = _buttons[i].GetComponentInParent<Canvas>();
                Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
                if (RectTransformUtility.RectangleContainsScreenPoint(rt, mouse, cam)) return i;
            }
            return -1;
        }

        private void HandleClick()
        {
            if (Mouse.current == null || panelRoot == null || !panelRoot.activeInHierarchy) return;
            bool left = Mouse.current.leftButton.wasPressedThisFrame, right = Mouse.current.rightButton.wasPressedThisFrame;
            if (!left && !right) return;
            if (UIPointerUtility.IsTopMostModal(panelRoot.transform)) return;
            int i = HoveredIndex(Mouse.current.position.ReadValue());
            if (i < 0) return;
            BottomPanelUI.ClickConsumedFrame = Time.frameCount; // klik tidak tembus ke map
            if (right)
            {
                if (fullInfoPanel != null && _unit != null && i < _defs.Count) fullInfoPanel.ShowBuildingDefinition(_defs[i], _unit.owner);
                return;
            }
            if (_buttons[i].interactable) OnClicked(i);
        }

        private void UpdateTooltip()
        {
            if (tooltipRoot == null || Mouse.current == null) return;
            Vector2 mouse = Mouse.current.position.ReadValue();

            int hover = HoveredIndex(mouse);

            if (hover < 0) { HideTip(); return; }
            if (!_tipPrepared)
            {
                _tipPrepared = true;
                Canvas c = tooltipRoot.GetComponentInParent<Canvas>(true);
                if (c != null && tooltipRoot.transform.parent != c.rootCanvas.transform) tooltipRoot.transform.SetParent(c.rootCanvas.transform, true);
                var g = tooltipRoot.GetComponent<CanvasGroup>();
                if (g == null) g = tooltipRoot.AddComponent<CanvasGroup>();
                g.blocksRaycasts = false; g.interactable = false;
            }

            BuildingDefinition def = _defs[hover];
            int actions = def.GetActionsNeeded(_unit.Definition);
            if (tooltipText != null)
            {
                string reasonTxt = hover < _reasons.Count ? _reasons[hover] : null;
                string txt;
                if (!string.IsNullOrEmpty(reasonTxt)) txt = def.GetDisplayName() + "\n" + reasonTxt; // pesan menggantikan teks jumlah aksi
                else txt = actions > 0 ? string.Format(tooltipFormat.Replace("\\n", "\n"), def.GetDisplayName(), actions) : def.GetDisplayName();
                tooltipText.text = txt; UnitIconUtility.FitTooltip(tooltipRoot, tooltipText);
            }
            if (!tooltipRoot.activeSelf) tooltipRoot.SetActive(true);
            tooltipRoot.transform.SetAsLastSibling();
            tooltipRoot.transform.position = mouse + tooltipOffset;
        }

        private void HideTip()
        {
            if (tooltipRoot != null && tooltipRoot.activeSelf) tooltipRoot.SetActive(false);
        }
    }
}