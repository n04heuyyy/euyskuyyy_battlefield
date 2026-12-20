// AbilityInfoPanelUI.cs
// Letakkan di: Assets/Scripts/Map/AbilityInfoPanelUI.cs. Pasang di 1 GameObject di scene dan isi referensi UI (susun layout sendiri di Canvas).
//
// Panel info lengkap sebuah special ability (dibuka dengan KLIK KIRI ikon ability di UnitFullInfoPanelUI, atau KLIK KANAN ikon di AbilityBarUI):
//   nama, deskripsi, range, duration, cooldown, efek ke target, (prereq setelah efek ke target),
//   kotak bonus damage (kalau ada) dan kotak efek status (kalau ada) - masing-masing disembunyikan kalau tidak ada isinya.
// Modal (menutup input lain) dan tampil DI ATAS full info panel. Tutup: tombol keluar, Escape, atau klik kanan.

using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Game.Map
{
    public class AbilityInfoPanelUI : MonoBehaviour
    {
        public static AbilityInfoPanelUI Instance { get; private set; }
        /// <summary>True selama panel ini terbuka (UI lain di belakangnya mengabaikan klik).</summary>
        public static bool IsAnyOpen => Instance != null && Instance.IsOpen;

        [Header("Panel")]
        public GameObject panelRoot;
        [SerializeField] private Button closeButton;
        [SerializeField] private Image iconImage;

        [Header("Teks")]
        public TMP_Text nameText;
        [SerializeField] private TMP_Text descriptionText;
        [SerializeField] private TMP_Text rangeText;
        [Tooltip("Opsional: baris duration (disembunyikan kalau ability tidak punya durasi).")]
        [SerializeField] private GameObject durationRow;
        [SerializeField] private TMP_Text durationText;
        [SerializeField] private TMP_Text cooldownText;

        [Header("Kotak efek 1: efek utama ke target + target valid (beda tiap jenis ability)")]
        [Tooltip("Opsional: root kotak (kalau kotak dan teks beda objek).")]
        public GameObject targetEffectRoot;
        [Tooltip("Baris 1: efek (mis. \"Normal damage 5, diblokir armor\"); baris berikutnya: target valid.")]
        [SerializeField] private TMP_Text targetEffectText;

        [Header("Requirement (icon teknologi, seperti di full info panel)")]
        public GameObject requirementRoot;
        [SerializeField] private Transform requirementContainer;
        [Tooltip("1 template Image; di-duplicate per teknologi syarat.")]
        [SerializeField] private Image requirementIconPrefab;
        [SerializeField] private float requirementIconSize = 40f;
        [Tooltip("Tooltip nama teknologi saat icon di-hover (opsional).")]
        [SerializeField] private GameObject tooltipRoot;
        [SerializeField] private TMP_Text tooltipText;
        [SerializeField] private Vector2 tooltipOffset = new Vector2(16f, -16f);

        [Header("Kotak bonus damage (hanya kalau ability Damage punya bonus)")]
        public GameObject bonusDamageRoot;
        [SerializeField] private TMP_Text bonusPercentText;
        [SerializeField] private TMP_Text bonusAmountText;
        [SerializeField] private TMP_Text bonusCategoryText;
        [Tooltip("Warna isi kotak bonus (sama dengan valueColor di Unit Full Info Panel).")]
        [SerializeField] private Color bonusValueColor = UIPalette.ValueBlue;

        [Header("Kotak efek 2: efek status yang ditempelkan ke target (seperti efek senjata)")]
        public GameObject effectRoot;
        [SerializeField] private TMP_Text effectText;

        [Header("Label")]
        public string rangeLabel = "Range";
        [SerializeField] private string instantText = "Instant";
        [SerializeField] private string armorBlockedText = "blocked by armor";
        [SerializeField] private string armorIgnoredText = "ignores armor";
        [SerializeField] private string turnsSuffix = "turns";

        private readonly ModalBlocker _blocker = new ModalBlocker { sortingBoost = 400 }; // di atas full info panel

        public bool IsOpen => panelRoot != null && panelRoot.activeSelf;

        private bool _init;

        private void Awake() { InitIfNeeded(); }

        /// <summary>Aman dipanggil berkali-kali. Dipanggil juga dari luar kalau objek ini nonaktif sejak awal sehingga Awake belum jalan.</summary>
        public void InitIfNeeded()
        {
            Instance = this;
            if (_init) return;
            _init = true;
            if (panelRoot != null)
            {
                if (panelRoot.GetComponent<UIBlocksWorldClicks>() == null) panelRoot.AddComponent<UIBlocksWorldClicks>();
                panelRoot.SetActive(false);
            }
            if (closeButton != null) closeButton.onClick.AddListener(Hide);
        }

        /// <summary>Cari panel info ability: Instance, lalu 'hint' (referensi dari panel lain), lalu cari di scene (termasuk yang nonaktif).</summary>
        public static AbilityInfoPanelUI Resolve(AbilityInfoPanelUI hint = null)
        {
            if (Instance != null) return Instance;
            AbilityInfoPanelUI a = hint != null ? hint : FindAnyObjectByType<AbilityInfoPanelUI>(FindObjectsInactive.Include);
            if (a != null) a.InitIfNeeded();
            return a;
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        public void Show(AbilityDefinition a)
        {
            if (a == null || panelRoot == null) return;
            panelRoot.SetActive(true);
            _blocker.Show(panelRoot);

            if (nameText != null) nameText.text = a.GetDisplayName();
            if (iconImage != null) { iconImage.sprite = a.icon; iconImage.enabled = a.icon != null; iconImage.preserveAspect = true; }
            if (descriptionText != null) descriptionText.text = a.description ?? "";

            int min = Mathf.Max(1, a.minRange), max = Mathf.Max(min, a.maxRange); // jarak minimal 1 (allowSelf tetap dihitung 1)
            if (rangeText != null) rangeText.text = min == max ? max.ToString() : min + "-" + max;

            int duration = DurationOf(a);
            if (durationRow != null) durationRow.SetActive(true);
            if (durationText != null) { durationText.gameObject.SetActive(true); durationText.text = duration > 0 ? $"{duration} {turnsSuffix}" : instantText; }
            if (cooldownText != null) cooldownText.text = $"{a.cooldownTurns} {turnsSuffix}";

            if (targetEffectRoot != null) targetEffectRoot.SetActive(true);
            if (targetEffectText != null) targetEffectText.text = BuildTargetEffectManual(a);
            FillRequirements(a);

            // Kotak bonus damage
            bool hasBonus = a.kind == AbilityKind.Damage && a.power != null && a.power.weapon != null && a.power.weapon.bonuses != null && a.power.weapon.bonuses.Count > 0;
            if (bonusDamageRoot != null) bonusDamageRoot.SetActive(hasBonus);
            if (hasBonus) FillBonus(a);

            // Kotak efek
            string effects = BuildEffectsBox(a);
            if (effectRoot != null) effectRoot.SetActive(effects.Length > 0);
            if (effectText != null) effectText.text = effects;
        }

        public void Hide()
        {
            if (panelRoot != null) panelRoot.SetActive(false);
            _blocker.Hide();
        }

        private void Update()
        {
            UpdateRequirementTooltip();
            if (!IsOpen) return;
            if ((Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) || (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame)) Hide();
        }

        private static int DurationOf(AbilityDefinition a)
        {
            if (a.kind == AbilityKind.ApplyStatus && a.statusEffect != null) return a.durationTurns > 0 ? a.durationTurns : a.statusEffect.durationTurns;
            if (a.kind == AbilityKind.SweepOut || a.kind == AbilityKind.ClearMine) return Mathf.Max(1, a.durationTurns);
            return 0;
        }

        private string BuildTargetEffect(AbilityDefinition a)
        {
            switch (a.kind)
            {
                case AbilityKind.Damage:
                    return $"{a.power.GetDamageType()} damage {a.power.damagePerHit:0.##}, {(a.ignoreArmor ? armorIgnoredText : armorBlockedText)}";
                case AbilityKind.Heal:
                {
                    var parts = new List<string>();
                    if (a.healAmount > 0) parts.Add($"+{a.healAmount} HP");
                    if (a.healPercentOfMaxHp > 0f) parts.Add($"+{a.healPercentOfMaxHp:0.##}% max HP");
                    return "Heal " + (parts.Count > 0 ? string.Join(" ", parts) : "0");
                }
                case AbilityKind.ApplyStatus:
                    return a.statusEffect != null ? $"Applies {a.statusEffect.displayName}" : "Applies an effect";
                case AbilityKind.PlaceBuilding:
                    return a.buildingToPlace != null ? $"Builds {a.buildingToPlace.GetDisplayName()}" : "Builds a building";
                case AbilityKind.ClearMine: return "Removes enemy mines";
                case AbilityKind.SweepOut: return "Sweep out: units inside the building are killed";
                case AbilityKind.SabotageProduction: return "Resets the enemy building's production/research (user is consumed)";
            }
            return "";
        }

        // 2 baris ditulis manual di AbilityDefinition (targetEffectLine1/2); kalau keduanya kosong, dibuat otomatis.
        private string BuildTargetEffectManual(AbilityDefinition a)
        {
            bool l1 = !string.IsNullOrWhiteSpace(a.targetEffectLine1), l2 = !string.IsNullOrWhiteSpace(a.targetEffectLine2);
            if (l1 || l2) return (l1 ? a.targetEffectLine1 : "") + "\n" + (l2 ? a.targetEffectLine2 : "");
            return BuildTargetEffect(a) + "\n" + BuildValidTargets(a);
        }

        private string BuildValidTargets(AbilityDefinition a)
        {
            switch (a.kind)
            {
                case AbilityKind.PlaceBuilding: return "empty cell";
                case AbilityKind.ClearMine: return "enemy mine";
                case AbilityKind.SweepOut:
                case AbilityKind.SabotageProduction:
                    return "enemy building" + (a.allowedBuildingIds != null && a.allowedBuildingIds.Count > 0 ? " (" + string.Join(", ", a.allowedBuildingIds) + ")" : "");
            }
            string team = a.targetTeam == AbilityTargetTeam.Enemy ? "enemy" : a.targetTeam == AbilityTargetTeam.Ally ? "ally" : "any";
            string cats = "all units";
            if (a.allowedTargets != null && a.allowedTargets.Count > 0)
            {
                var names = new List<string>();
                foreach (TargetClass t in a.allowedTargets) names.Add(UnitIconUtility.GetCategoryLabel(t));
                cats = string.Join(", ", names);
            }
            return $"{team} - {cats}" + (a.allowSelf ? " (including self)" : "");
        }

        private readonly List<Image> _reqIcons = new List<Image>();
        private readonly Dictionary<Image, string> _reqTips = new Dictionary<Image, string>();

        private void FillRequirements(AbilityDefinition a)
        {
            bool has = a.requiredTechnology != null;
            if (requirementRoot != null) requirementRoot.SetActive(has);
            foreach (Image i in _reqIcons) if (i != null) i.gameObject.SetActive(false);
            if (!has || requirementContainer == null || requirementIconPrefab == null) return;
            requirementIconPrefab.gameObject.SetActive(false);
            Image icon;
            if (_reqIcons.Count > 0 && _reqIcons[0] != null) icon = _reqIcons[0];
            else { icon = Instantiate(requirementIconPrefab, requirementContainer); _reqIcons.Clear(); _reqIcons.Add(icon); }
            icon.gameObject.SetActive(true);
            icon.sprite = a.requiredTechnology.icon;
            icon.enabled = true;
            icon.color = Color.white;
            icon.raycastTarget = false;
            UnitIconUtility.ApplyIconSize(icon, requirementIconSize);
            _reqTips[icon] = a.requiredTechnology.GetDisplayName();
        }

        private void UpdateRequirementTooltip()
        {
            if (tooltipRoot == null || tooltipText == null) return;
            bool show = false;
            if (IsOpen && Mouse.current != null)
            {
                Vector2 pos = Mouse.current.position.ReadValue();
                foreach (Image icon in _reqIcons)
                {
                    if (icon == null || !icon.gameObject.activeInHierarchy) continue;
                    if (!RectTransformUtility.RectangleContainsScreenPoint(icon.rectTransform, pos, null)) continue;
                    if (!_reqTips.TryGetValue(icon, out string tip)) continue;
                    if (!_tipPrepared)
                    {
                        Canvas root = GetComponentInParent<Canvas>();
                        if (root != null) tooltipRoot.transform.SetParent(root.rootCanvas.transform, false);
                        var cg = tooltipRoot.GetComponent<CanvasGroup>() ?? tooltipRoot.AddComponent<CanvasGroup>();
                        cg.blocksRaycasts = false;
                        _tipPrepared = true;
                    }
                    tooltipText.text = tip;
                    UnitIconUtility.FitTooltip(tooltipRoot, tooltipText);
                    tooltipRoot.transform.SetAsLastSibling(); ModalBlocker.RaiseTooltip(tooltipRoot);
                    tooltipRoot.transform.position = pos + tooltipOffset;
                    show = true;
                    break;
                }
            }
            if (tooltipRoot.activeSelf != show) tooltipRoot.SetActive(show);
        }
        private bool _tipPrepared;

        private static string BuildEffectsBox(AbilityDefinition a)
        {
            var sb = new StringBuilder();
            if (a.kind == AbilityKind.ApplyStatus && a.statusEffect != null)
            {
                int turns = a.durationTurns > 0 ? a.durationTurns : a.statusEffect.durationTurns;
                sb.Append($"{a.statusEffect.displayName} ({turns} turns)");
                string sum = a.statusEffect.BuildSummary();
                if (!string.IsNullOrEmpty(sum)) sb.Append('\n').Append(sum);
            }
            else if (a.kind == AbilityKind.Damage && a.power != null && a.power.weapon != null && a.power.weapon.appliedEffects != null)
            {
                foreach (StatusEffectData e in a.power.weapon.appliedEffects)
                {
                    if (e == null) continue;
                    if (sb.Length > 0) sb.Append('\n');
                    sb.Append($"{e.displayName} ({e.durationTurns} turns)");
                    string sum = e.BuildSummary();
                    if (!string.IsNullOrEmpty(sum)) sb.Append('\n').Append(sum);
                }
            }
            return sb.ToString();
        }

        private void FillBonus(AbilityDefinition a)
        {
            var percents = new List<float>();
            var categories = new Dictionary<float, List<string>>();
            foreach (TargetBonusEntry entry in a.power.weapon.bonuses)
            {
                if (entry == null) continue;
                if (!categories.TryGetValue(entry.bonusPercent, out var list)) { categories[entry.bonusPercent] = list = new List<string>(); percents.Add(entry.bonusPercent); }
                list.Add(UnitIconUtility.GetCategoryLabel(entry.targetClass));
            }
            var pct = new StringBuilder(); var amt = new StringBuilder(); var cat = new StringBuilder();
            for (int i = 0; i < percents.Count; i++)
            {
                if (i > 0) { pct.Append('\n'); amt.Append('\n'); cat.Append('\n'); }
                float p = percents[i];
                pct.Append($"+{p:0.#}%");
                amt.Append($"+{Mathf.RoundToInt(a.power.damagePerHit * (p / 100f))}");
                cat.Append(string.Join(", ", categories[p]));
            }
            if (bonusPercentText != null) { bonusPercentText.text = pct.ToString(); bonusPercentText.color = bonusValueColor; }
            if (bonusAmountText != null) { bonusAmountText.text = amt.ToString(); bonusAmountText.color = bonusValueColor; }
            if (bonusCategoryText != null) { bonusCategoryText.text = cat.ToString(); bonusCategoryText.color = bonusValueColor; }
        }
    }
}