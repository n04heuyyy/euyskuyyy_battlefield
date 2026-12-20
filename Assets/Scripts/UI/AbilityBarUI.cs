// AbilityBarUI.cs
// Letakkan di: Assets/Scripts/Map/AbilityBarUI.cs (folder mana pun di luar "Editor")
//
// Bar special ability di KANAN area bawah (maks 4 ikon). Muncul untuk unit milik pemain aktif yang sedang dipilih.
// Susun sendiri di Canvas: root, container (Horizontal/Grid Layout Group), dan template tombol:
//   abilityButtonPrefab = Button berisi 1 Image icon (selain Image tombolnya) + opsional 1 TMP_Text (angka cooldown).
// Klik ikon = mode pilih target (UnitInteractionController.BeginAbilityTargeting); klik lagi / klik di luar = batal.
// Klik kanan ikon = buka panel info ability (AbilityInfoPanelUI).

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Game.Map
{
    public class AbilityBarUI : MonoBehaviour
    {
        public UnitInteractionController interactionController;

        public GameObject barRoot;
        [SerializeField] private Transform container;
        [SerializeField] private Button abilityButtonPrefab;
        [SerializeField] private float iconSize = 50f;
        [SerializeField] private int maxAbilities = 4;

        [Tooltip("Opsional: kosong = dicari otomatis di scene. Klik KANAN ikon ability membuka info ability ini.")]
        public AbilityInfoPanelUI abilityInfoPanel;
        [Tooltip("Teks kalau ability dalam cooldown. {0} = sisa giliran.")]
        [SerializeField] private string cooldownFormat = "Cooldown: {0} turns";
        [SerializeField] private string noActionText = "No remaining actions";
        [SerializeField] private string mustExitText = "Exit first to use this";
        [SerializeField] private string lockedText = "Technology not researched yet";

        [Header("Teks ability terpilih")]
        [Tooltip("Teks di layout (mis. \"Ability Text\"), rata kanan. Muncul saat tombol ability ditekan (terpilih): nama ability, atau alasan kalau belum bisa dipakai. Hilang saat pilihan dibatalkan.")]
        public TMP_Text selectedText;

        [Header("Susunan grid (2x2, baris berikutnya muncul DI BAWAH)")]
        public int columns = 2;
        [SerializeField] private Vector2 cellSpacing = new Vector2(8f, 8f);

        [Header("Tombol")]
        [Tooltip("Transparansi tombol ability milik pemain aktif yang belum bisa dipakai (cooldown, tidak ada aksi, harus keluar, teknologi belum ada). Tombol tetap bisa ditekan untuk melihat jangkauannya. 1 = tidak dibedakan.")]
        [Range(0.1f, 1f)] public float unusableAlpha = 0.5f;

        private UnitView _unit;
        private readonly List<Button> _buttons = new List<Button>();
        private readonly List<AbilityDefinition> _shown = new List<AbilityDefinition>();
        private float _nextRefresh;
        private int _rightDownIndex = -1;

        private void Awake()
        {
            SetupGrid();
            if (barRoot != null) barRoot.SetActive(false);
            if (abilityButtonPrefab != null) abilityButtonPrefab.gameObject.SetActive(false);
            if (selectedText != null) selectedText.gameObject.SetActive(false);
        }

        // Tombol disusun manual dari pojok KIRI-ATAS container: kolom ke kanan, baris berikutnya DI BAWAH (layout group di container dimatikan).
        private void SetupGrid()
        {
            if (container == null) return;
            foreach (LayoutGroup lg in container.GetComponents<LayoutGroup>()) lg.enabled = false;
            var fit = container.GetComponent<ContentSizeFitter>();
            if (fit != null) fit.enabled = false;
        }

        private void LayoutButtons()
        {
            if (container == null || abilityButtonPrefab == null) return;
            Vector2 size = ((RectTransform)abilityButtonPrefab.transform).rect.size;
            if (size.x <= 1f || size.y <= 1f) size = ((RectTransform)abilityButtonPrefab.transform).sizeDelta;
            if (size.x <= 1f || size.y <= 1f) size = new Vector2(iconSize, iconSize);
            int cols = Mathf.Max(1, columns);
            int n = 0;
            for (int i = 0; i < _buttons.Count; i++)
            {
                if (_buttons[i] == null || !_buttons[i].gameObject.activeSelf) continue;
                var rt = (RectTransform)_buttons[i].transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                rt.sizeDelta = size;
                rt.localScale = Vector3.one;
                int col = n % cols, row = n / cols;
                rt.anchoredPosition = new Vector2(col * (size.x + cellSpacing.x), -row * (size.y + cellSpacing.y));
                n++;
            }
        }

        private void OnEnable()
        {
            if (interactionController == null) return;
            interactionController.OnSelectionChanged += HandleSelection;
            interactionController.OnAbilityTargetingChanged += Refresh;
        }

        private void OnDisable()
        {
            if (interactionController == null) return;
            interactionController.OnSelectionChanged -= HandleSelection;
            interactionController.OnAbilityTargetingChanged -= Refresh;
        }

        private void HandleSelection(UnitView unit)
        {
            _unit = unit;
            Refresh();
        }

        private void Refresh()
        {
            _shown.Clear();
            bool has = _unit != null && interactionController != null && _unit.Definition != null;
            bool own = has && _unit.owner == interactionController.activeOwner;
            if (has && _unit.Definition.specialAbilities != null) // unit lawan juga ditampilkan (hanya lihat, tidak bisa dipakai)
            {
                foreach (AbilityDefinition a in _unit.Definition.specialAbilities)
                {
                    if (a == null || _shown.Count >= maxAbilities) continue;
                    _shown.Add(a);
                }
            }

            if (barRoot != null) barRoot.SetActive(_shown.Count > 0);
            RefreshSelectedText();
            if (container == null || abilityButtonPrefab == null) return;

            while (_buttons.Count < _shown.Count)
            {
                Button b = Instantiate(abilityButtonPrefab, container);
                int index = _buttons.Count;
                b.onClick.AddListener(() => OnClicked(index));
                _buttons.Add(b);
            }

            for (int i = 0; i < _buttons.Count; i++)
            {
                bool active = i < _shown.Count;
                _buttons[i].gameObject.SetActive(active);
                if (!active) continue;

                AbilityDefinition a = _shown[i];
                Image icon = FindIcon(_buttons[i]);
                if (icon != null)
                {
                    icon.sprite = a.icon;
                    icon.enabled = a.icon != null;
                    icon.raycastTarget = false;
                    UnitIconUtility.ApplyIconSize(icon, iconSize);
                }
                _buttons[i].interactable = true; // selalu bisa ditekan (preview jangkauan), termasuk unit lawan
                var cg = _buttons[i].GetComponent<CanvasGroup>();
                if (cg == null) cg = _buttons[i].gameObject.AddComponent<CanvasGroup>();
                cg.alpha = AbilityExecutor.GetBlock(_unit, a) != AbilityExecutor.Block.None ? unusableAlpha : 1f;
                TMP_Text cd = _buttons[i].GetComponentInChildren<TMP_Text>(true);
                if (cd != null)
                {
                    int left = _unit.GetAbilityCooldown(a.id);
                    cd.text = left > 0 ? left.ToString() : "";
                }
            }
            LayoutButtons();
        }

        private void RefreshSelectedText()
        {
            if (selectedText == null) return;
            AbilityDefinition active = interactionController != null ? interactionController.ActiveAbility : null;
            bool show = active != null && _shown.Contains(active);
            if (selectedText.gameObject.activeSelf != show) selectedText.gameObject.SetActive(show);
            if (!show) return;
            selectedText.horizontalAlignment = HorizontalAlignmentOptions.Right;
            selectedText.text = BuildTipText(active);
        }

        private static Image FindIcon(Button b)
        {
            foreach (Image img in b.GetComponentsInChildren<Image>(true))
                if (img != b.targetGraphic) return img;
            return null;
        }

        private void OnClicked(int index)
        {
            if (index < 0 || index >= _shown.Count || interactionController == null) return;
            if (_unit == null) return;
            interactionController.BeginAbilityTargeting(_shown[index]); // toggle: tekan lagi = batal
            Refresh();
        }

        private void Update()
        {
            if (_unit != null && Time.unscaledTime >= _nextRefresh)
            {
                _nextRefresh = Time.unscaledTime + 0.2f;
                if (barRoot != null && barRoot.activeSelf) Refresh();
            }
            HandleRightClick();
        }

        private string BuildTipText(AbilityDefinition a)
        {
            if (_unit != null)
            {
                switch (AbilityExecutor.GetBlock(_unit, a))
                {
                    case AbilityExecutor.Block.Locked: return lockedText;
                    case AbilityExecutor.Block.MustExit: return mustExitText;
                    case AbilityExecutor.Block.Cooldown: return string.Format(cooldownFormat, _unit.GetAbilityCooldown(a.id));
                    case AbilityExecutor.Block.NoAction: return noActionText;
                }
            }
            return a.GetDisplayName();
        }

        private int ButtonUnderPointer()
        {
            if (Mouse.current == null || barRoot == null || !barRoot.activeInHierarchy) return -1;
            Vector2 mouse = Mouse.current.position.ReadValue();
            for (int i = 0; i < _shown.Count && i < _buttons.Count; i++)
            {
                if (!_buttons[i].gameObject.activeInHierarchy) continue;
                if (RectTransformUtility.RectangleContainsScreenPoint((RectTransform)_buttons[i].transform, mouse, null)) return i;
            }
            return -1;
        }

        // Klik kanan: tekan + lepas di ikon yang sama membuka info ability (dibuka saat dilepas supaya tidak langsung ditutup oleh klik-kanan-tutup milik panelnya).
        private void HandleRightClick()
        {
            Mouse m = Mouse.current;
            if (m == null) return;
            if (m.rightButton.wasPressedThisFrame) _rightDownIndex = AbilityInfoPanelUI.IsAnyOpen ? -1 : ButtonUnderPointer();
            if (m.rightButton.wasReleasedThisFrame)
            {
                int down = _rightDownIndex; _rightDownIndex = -1;
                if (down < 0 || down >= _shown.Count || AbilityInfoPanelUI.IsAnyOpen || ButtonUnderPointer() != down) return;
                AbilityInfoPanelUI panel = AbilityInfoPanelUI.Resolve(abilityInfoPanel);
                if (panel != null) panel.Show(_shown[down]);
            }
        }
    }
}