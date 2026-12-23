// UnitInfoPanelUI.cs
// Letakkan di: Assets/Scripts/Map/UnitInfoPanelUI.cs (folder mana pun di luar "Editor")
//
// SETUP DI EDITOR (script ini TIDAK membuat UI dari kode - kamu yang layout manual di Canvas,
// ini cuma "otak" yang mengisi elemen UI yang sudah kamu buat):
// 1. Buat Panel UI di Canvas kamu (Image latar + child TextMeshPro - Text (UI) untuk nama/HP/jarak/armor).
// 2. Buat 1 GameObject kosong dengan Image component sebagai "template" icon power (jangan
//    dihapus/di-disable, biarkan sebagai prefab-in-scene atau jadikan prefab asli) - drag ke
//    field "powerIconPrefab". Buat 1 parent kosong (idealnya pakai Horizontal Layout Group)
//    untuk menampung icon-icon itu, drag ke "powerIconContainer".
// 3. Drag semua referensi TMP_Text/Image ke field di bawah, drag GameObject root panel ke
//    "panelRoot", drag UnitInteractionController ke "interactionController".
// 4. ICON KATEGORI & TAG (baris icon di ruang sisa): buat 1 parent kosong (Horizontal Layout Group)
//    -> "categoryIconContainer", dan 1 Image template -> "categoryIconPrefab" (Raycast Target
//    harus aktif supaya bisa di-hover). Icon pertama = sub-class unit (Light/Medium/Heavy Tank,
//    Towed/Self-Propelled Artillery, Building, dst), sisanya tag peran (Anti Tank, dst).
//    Sprite asli diisi lewat daftar "categoryIcons" / "roleTagIcons"; yang tidak diisi: icon tidak tampil.
//    Tooltip hover: buat 1 Panel kecil berisi TMP_Text -> "tooltipRoot"
//    + "tooltipText" (otomatis mengikuti kursor; cocok untuk Canvas Screen Space - Overlay).
// 5. ACTIVE EFFECTS (Fear, dst): buat 1 parent kosong (Horizontal Layout Group) DI ANTARA nama dan
//    HP -> "statusEffectContainer", dan 1 Image template -> "statusEffectPrefab". Icon berkedip
//    saat giliran terakhir efek; hover = nama efek + modifiernya.
// 6. HP/Power/Jarak/Zirah hanya TEKS dengan label di depan angka ("HP: 45/45", "Kekuatan: 33",
//    "Jarak: 1", "Zirah: 9/6" - label bisa diganti di Inspector). Satu-satunya icon di baris stat adalah
//    icon power (peluru/ledakan = tipe serangan, jumlahnya = jumlah aksi).
// 7. bulletIconSprite/explosiveIconSprite: isi dengan sprite asli (kalau kosong, icon power tidak tampil).
//
// Panel otomatis show/hide mengikuti event OnSelectionChanged dari UnitInteractionController.
// HP dan icon action di-refresh tiap frame (bukan cuma sekali saat select) supaya otomatis
// update begitu unit kena damage atau menyerang (actionsRemaining berkurang), tanpa perlu
// event terpisah untuk tiap kemungkinan perubahan stat.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.InputSystem;

namespace Game.Map
{
    [System.Serializable]
    public class CategoryIconEntry
    {
        public TargetClass targetClass;
        public Sprite sprite;
    }

    [System.Serializable]
    public class RoleTagIconEntry
    {
        public UnitRoleTag tag;
        public Sprite sprite;
    }

    public class UnitInfoPanelUI : MonoBehaviour
    {
        [Header("Dependensi")]
        public UnitInteractionController interactionController;

        [Header("Referensi UI (drag dari Canvas kamu)")]
        public GameObject panelRoot;
        public TMP_Text nameText;
        [SerializeField] private TMP_Text hpText;
        [Tooltip("Angka kekuatan (damage dasar per serangan, mis. \"33\"). Ditaruh di sebelah icon power (bullet/explosive) yang menunjukkan jumlah serangan.")]
        [SerializeField] private TMP_Text powerText;
        [SerializeField] private TMP_Text rangeText;
        [SerializeField] private TMP_Text armorText;

        [Header("Label Stat (teks sebelum angka)")]
        public string hpLabel = "HP";
        [SerializeField] private string powerLabel = "Power";
        [SerializeField] private string rangeLabel = "Range";
        [SerializeField] private string armorLabel = "Armor";
        [Tooltip("Warna angka stat yang sedang dikurangi efek status (mis. Fear).")]
        [SerializeField] private Color reducedStatColor = UIPalette.StatReduced;
        [Tooltip("Warna angka stat yang sedang dinaikkan efek (buff/aura).")]
        [SerializeField] private Color increasedStatColor = UIPalette.StatIncreased;

        [Header("Active Effects (letakkan di antara nama dan HP)")]
        public Transform statusEffectContainer;
        [Tooltip("Template Image (Raycast Target aktif) yang di-duplicate per efek aktif.")]
        [SerializeField] private Image statusEffectPrefab;
        [Tooltip("Icon efek berkedip saat sisa giliran efek <= nilai ini.")]
        [SerializeField] private int blinkAtRemainingTurns = 1;
        [SerializeField] private float blinkSpeed = 12f;

        [Header("Icon Kategori & Tag (hover = teks makna)")]
        public Transform categoryIconContainer;
        [Tooltip("Template Image (Raycast Target aktif) yang di-duplicate per icon kategori/tag.")]
        [SerializeField] private Image categoryIconPrefab;
        [Tooltip("Sprite asli per sub-class (TargetClass). Yang tidak diisi: icon tidak tampil.")]
        [SerializeField] private List<CategoryIconEntry> categoryIcons = new List<CategoryIconEntry>();
        [Tooltip("Sprite asli per tag peran (Anti Tank, Anti Infantry, Anti Air). Yang tidak diisi: icon tidak tampil.")]
        [SerializeField] private List<RoleTagIconEntry> roleTagIcons = new List<RoleTagIconEntry>();

        [Header("Icon efek di map")]
        [Tooltip("Icon yang tampil di kotak unit pada map kalau unit punya >= 2 efek aktif (dipakai semua unit). Kosong = icon tidak tampil.")]
        public Sprite multiEffectSprite;

        [Header("Tooltip Hover")]
        [Tooltip("Tooltip icon kategori/tag (latar biasanya kecil).")]
        public GameObject tooltipRoot;
        [SerializeField] private TMP_Text tooltipText;
        [Tooltip("Opsional: tooltip efek aktif dengan ukuran latar sendiri (teksnya lebih panjang). Kosong = pakai tooltipRoot di atas.")]
        [SerializeField] private GameObject statusTooltipRoot;
        [SerializeField] private TMP_Text statusTooltipText;
        [SerializeField] private Vector2 tooltipOffset = new Vector2(16f, -16f);

        [Header("Ukuran Icon")]
        [Tooltip("Semua icon (power, kategori, tag, efek) dipaksa muat dalam kotak sebesar ini (piksel UI), berapa pun dimensi file aslinya. 0 = pakai ukuran template.")]
        public float iconSize = 30f;
        [Tooltip("Ukuran icon kategori/tag (lebih besar dari iconSize).")]
        [SerializeField] private float iconSizeLarge = 90f;

        [Header("Power Icons")]
        public Transform powerIconContainer;
        [Tooltip("Opsional: RectTransform pembungkus teks power + container icon action. Dikonfigurasi otomatis supaya teks & icon selalu berdekatan berapa pun jumlah icon.")]
        [SerializeField] private RectTransform powerGroup;
        [SerializeField] private float powerGap = 6f;
        [Tooltip("1 GameObject template dengan Image component, akan di-duplicate sejumlah attackCount.")]
        [SerializeField] private Image powerIconPrefab;
        [Range(0f, 1f)]
        [Tooltip("Alpha icon yang sudah terpakai (actionsRemaining berkurang) - tetap terlihat, cuma memudar, sesuai spesifikasi.")]
        [SerializeField] private float usedIconAlpha = 0.35f;
        [Tooltip("Icon peluru (DamageType.Normal). Kosong = icon tidak tampil.")]
        [SerializeField] private Sprite bulletIconSprite;
        [Tooltip("Icon ledakan (DamageType.Explosive). Kosong = icon tidak tampil.")]
        [SerializeField] private Sprite explosiveIconSprite;

        private UnitView _currentUnit;
        private BuildingView _currentBuilding;
        private readonly List<Image> _spawnedIcons = new List<Image>();
        private readonly List<Image> _spawnedEffectIcons = new List<Image>();
        private readonly Dictionary<Image, string> _iconTooltips = new Dictionary<Image, string>();
        private Canvas _rootCanvas;
        private readonly List<Image> _spawnedCategoryIcons = new List<Image>();


        [Header("Unit/bangunan terpakai")]
        [Tooltip("Gambar latar panel yang digelapkan saat unit/bangunan terpilih sudah terpakai. Kosongkan = Image pada Panel Root.")]
        public Image panelBackground;
        [Range(0.3f, 1f)] [SerializeField] private float spentPanelBrightness = 0.7f;
        private Color _panelBaseColor = Color.white;
        private bool _panelTinted;

        private void UpdatePanelSpentTint()
        {
            if (panelBackground == null && panelRoot != null) panelBackground = panelRoot.GetComponent<Image>();
            if (panelBackground == null) return;
            // Latar hanya gelap kalau tidak ada aksi tersisa; sprite unit tetap memakai aturan lamanya (IsSpentVisual).
            bool spent = (_currentUnit != null && _currentUnit.HasNoActionsLeft) || (_currentUnit == null && _currentBuilding != null && _currentBuilding.IsSpentVisual);
            if (spent && !_panelTinted)
            {
                _panelBaseColor = panelBackground.color;
                Color c = _panelBaseColor;
                panelBackground.color = new Color(c.r * spentPanelBrightness, c.g * spentPanelBrightness, c.b * spentPanelBrightness, c.a);
                _panelTinted = true;
            }
            else if (!spent && _panelTinted)
            {
                panelBackground.color = _panelBaseColor;
                _panelTinted = false;
            }
        }

        private void Awake()
        {
            if (multiEffectSprite != null) UnitView.SharedMultiEffectSprite = multiEffectSprite;
            if (panelRoot != null) panelRoot.SetActive(false);
            HideTooltip();
        }

        private void OnEnable()
        {
            if (interactionController != null)
            {
                interactionController.OnSelectionChanged += HandleSelectionChanged;
                interactionController.OnBuildingSelectionChanged += HandleBuildingSelected;
            }
        }

        private void OnDisable()
        {
            if (interactionController != null)
            {
                interactionController.OnSelectionChanged -= HandleSelectionChanged;
                interactionController.OnBuildingSelectionChanged -= HandleBuildingSelected;
            }
        }

        // ---- Dipakai BotController: tampilkan info unit/bangunan yang sedang beraksi (panel info saja, tanpa seleksi) ----
        public void ShowForBot(UnitView u) { if (u != null) HandleSelectionChanged(u); }
        public void ShowForBot(BuildingView b) { if (b != null) HandleBuildingSelected(b); }
        public void HideForBot() { HandleBuildingSelected(null); HandleSelectionChanged(null); }

        private void Update()
        {
            // HP & icon action perlu di-refresh terus-menerus (bukan cuma sekali saat select),
            // supaya otomatis ikut berubah begitu unit kena damage / menyerang / dibalas, tanpa
            // perlu event terpisah untuk tiap kemungkinan penyebab perubahan stat.
            if (_currentUnit != null) RefreshDynamicInfo(_currentUnit);
            else if (_currentBuilding != null) RefreshBuildingInfo(_currentBuilding);

            UpdatePanelSpentTint();
            UpdateHoverTooltip();
        }

        // Hit-test manual terhadap icon kategori/tag/efek memakai posisi mouse langsung, jadi tidak
        // bergantung pada EventSystem / Input Module / Raycast Target / urutan UI lain.
        private void UpdateHoverTooltip()
        {
            if (Mouse.current == null) return;

            Vector2 mouse = Mouse.current.position.ReadValue();
            string categoryHover = null, statusHover = null;

            if (panelRoot == null || panelRoot.activeInHierarchy)
            {
                categoryHover = FindHoveredText(_spawnedCategoryIcons, mouse);
                if (categoryHover == null) statusHover = FindHoveredText(_spawnedEffectIcons, mouse);
            }

            GameObject catRoot = tooltipRoot;
            GameObject stRoot = statusTooltipRoot != null ? statusTooltipRoot : tooltipRoot;
            TMP_Text catText = tooltipText;
            TMP_Text stText = statusTooltipRoot != null ? statusTooltipText : tooltipText;

            GameObject wanted = categoryHover != null ? catRoot : statusHover != null ? stRoot : null;
            if (catRoot != null && catRoot != wanted && catRoot.activeSelf) catRoot.SetActive(false);
            if (stRoot != null && stRoot != wanted && stRoot.activeSelf) stRoot.SetActive(false);

            if (categoryHover != null) ShowTip(catRoot, catText, categoryHover, mouse);
            else if (statusHover != null) ShowTip(stRoot, stText, statusHover, mouse);
        }

        private void ShowTip(GameObject root, TMP_Text label, string text, Vector2 mouse)
        {
            if (root == null) return;
            PrepareTooltip(root);
            if (label != null) label.text = text;
            if (!root.activeSelf) root.SetActive(true);
            UnitIconUtility.FitTooltip(root, label);
            root.transform.position = mouse + tooltipOffset;
        }

        private string FindHoveredText(List<Image> icons, Vector2 mouse)
        {
            for (int i = 0; i < icons.Count; i++)
            {
                Image icon = icons[i];
                if (icon == null || !icon.gameObject.activeInHierarchy) continue;
                if (!_iconTooltips.TryGetValue(icon, out string text) || string.IsNullOrEmpty(text)) continue;

                Canvas canvas = icon.canvas;
                Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
                if (RectTransformUtility.RectangleContainsScreenPoint(icon.rectTransform, mouse, cam)) return text;
            }
            return null;
        }

        // Dijalankan sekali: tooltip dipindah ke Canvas paling luar sebagai sibling terakhir (selalu
        // di atas UI lain) dan dibuat tidak menangkap raycast (tidak menghalangi / membuat kedip).
        private readonly HashSet<GameObject> _preparedTooltips = new HashSet<GameObject>();

        // Dijalankan sekali per tooltip: dipindah ke Canvas paling luar sebagai sibling terakhir (selalu
        // di atas UI lain) dan dibuat tidak menangkap raycast (tidak menghalangi / membuat kedip).
        private void PrepareTooltip(GameObject root)
        {
            if (!_preparedTooltips.Add(root)) return;

            Canvas c = root.GetComponentInParent<Canvas>(true);
            _rootCanvas = c != null ? c.rootCanvas : null;
            if (_rootCanvas != null && root.transform.parent != _rootCanvas.transform)
                root.transform.SetParent(_rootCanvas.transform, true);
            root.transform.SetAsLastSibling();

            CanvasGroup group = root.GetComponent<CanvasGroup>();
            if (group == null) group = root.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
        }

        // Bangunan terpilih: pakai elemen yang sama (nama, HP, zirah, ikon kategori); elemen khusus unit disembunyikan.
        private void HandleBuildingSelected(BuildingView b)
        {
            if (b == null)
            {
                if (_currentBuilding != null)
                {
                    _currentBuilding = null;
                    if (_currentUnit == null)
                    {
                        if (panelRoot != null) panelRoot.SetActive(false);
                        HideTooltip();
                    }
                }
                return;
            }
            if (b.Definition == null) return;

            _currentUnit = null;
            _currentBuilding = b;
            SetUnitMode(false);
            if (panelRoot != null) panelRoot.SetActive(true);
            if (nameText != null) nameText.text = b.Definition.GetDisplayName();
            RebuildBuildingCategoryIcon(b.Definition);
            RefreshBuildingInfo(b);
        }

        [Tooltip("Isi teks power / jarak bangunan yang tidak menyerang.")]
        public string noneStatText = "None:(";

        private void SetUnitMode(bool unit)
        {
            if (powerText != null) powerText.gameObject.SetActive(unit);
            if (rangeText != null) rangeText.gameObject.SetActive(unit);
            if (powerGroup != null) powerGroup.gameObject.SetActive(unit);
            if (powerIconContainer != null) powerIconContainer.gameObject.SetActive(unit);
            if (statusEffectContainer != null) statusEffectContainer.gameObject.SetActive(unit);
            if (unit) return;
            foreach (Image i in _spawnedEffectIcons) if (i != null) i.gameObject.SetActive(false);
        }

        private void RefreshBuildingInfo(BuildingView b)
        {
            BuildingDefinition def = b.Definition;
            if (def == null) return;
            if (hpText != null) hpText.text = $"{hpLabel}: {b.currentHp}/{def.maxHp}";
            if (armorText != null) armorText.text = $"{armorLabel}: {def.armor.vsNormal}/{def.armor.vsExplosive}";
            // Bangunan: power & jarak selalu tampil ("None:(" kalau tidak menyerang); icon power / bonus damage tidak ditampilkan.
            bool attacks = def.CanAttack;
            if (def.isMine) // ranjau: damage ledakan (explosive) ditampilkan sebagai power
            {
                if (powerText != null) { powerText.gameObject.SetActive(true); powerText.text = $"{powerLabel}: {def.mineDamage}"; }
                if (rangeText != null) { rangeText.gameObject.SetActive(true); rangeText.text = $"{rangeLabel}: {noneStatText}"; }
                RefreshBuildingPowerIcons(def.mineDamageType, 1, 1);
                return;
            }
            if (attacks) RefreshBuildingPowerIcons(def.power.GetDamageType(), Mathf.Max(1, def.power.attackCount), b.actionsRemaining);
            else RefreshBuildingPowerIcons(DamageType.Normal, 0, 0);
            if (powerText != null) { powerText.gameObject.SetActive(true); powerText.text = $"{powerLabel}: {(attacks ? def.power.damagePerHit.ToString("0.##") : noneStatText)}"; }
            if (rangeText != null) { rangeText.gameObject.SetActive(true); rangeText.text = $"{rangeLabel}: {(attacks ? def.power.maxAttackRange.ToString() : noneStatText)}"; }
            RefreshBuildingStatusIcon(b);
        }

        // Efek bangunan di container efek: slot 0 = burning (tumpukan & damage), slot 1 = sweep out (selama efek aktif).
        private void RefreshBuildingStatusIcon(BuildingView b)
        {
            if (statusEffectContainer == null || statusEffectPrefab == null) return;
            bool burning = b.burningStacks > 0;
            bool sweep = b.IsSweepOutActive;
            bool vanish = b.IsVanishingStatus;
            statusEffectContainer.gameObject.SetActive(burning || sweep || vanish);
            _spawnedEffectIcons.RemoveAll(i => i == null); // Image yang sudah dihancurkan (mis. saat map dimuat ulang) dibuang
            while (_spawnedEffectIcons.Count < 3)
            {
                Image ic = Instantiate(statusEffectPrefab, statusEffectContainer);
                ic.raycastTarget = false;
                UnitIconUtility.ApplyIconSize(ic, iconSize);
                _spawnedEffectIcons.Add(ic);
            }
            for (int i = 0; i < _spawnedEffectIcons.Count; i++)
                if (_spawnedEffectIcons[i] != null) _spawnedEffectIcons[i].gameObject.SetActive((i == 0 && burning) || (i == 1 && sweep) || (i == 2 && vanish));

            if (burning)
            {
                Image img = _spawnedEffectIcons[0];
                img.sprite = b.GetBurnIcon(); img.enabled = img.sprite != null;
                _iconTooltips[img] = $"Burning x{b.burningStacks}\n-{b.GetBurnDamagePerTurn()} HP/turn until repaired";
                int minTurns = int.MaxValue;
                foreach (int t in b.BurnTurnsRemaining) minTurns = Mathf.Min(minTurns, t);
                Color c = img.color;
                c.a = minTurns <= blinkAtRemainingTurns && Mathf.Sin(Time.time * blinkSpeed) < 0f ? 0.2f : 1f;
                img.color = c;
            }
            if (sweep)
            {
                Image img = _spawnedEffectIcons[1];
                if (b.SweepOutIcon != null) img.sprite = b.SweepOutIcon;
                _iconTooltips[img] = $"{b.SweepOutName} ({b.sweepOutTurnsLeft} turns)\nUnits that enter are killed";
                Color c = img.color; c.a = 1f; img.color = c;
            }
            if (vanish)
            {
                Image img = _spawnedEffectIcons[2];
                GridMapLoader gl = GridMapLoader.Current;
                img.sprite = gl != null && gl.database != null && gl.database.vanishingIcon != null ? gl.database.vanishingIcon : null;
                img.enabled = img.sprite != null;
                _iconTooltips[img] = "Vanishing\nThe terrain object in this cell disappears when clearing finishes";
                Color c = img.color; c.a = Mathf.Sin(Time.time * blinkSpeed) < 0f ? 0.2f : 1f; img.color = c;
            }
        }

        private void RebuildBuildingCategoryIcon(BuildingDefinition def)
        {
            if (categoryIconContainer == null || categoryIconPrefab == null) return;
            var classes = new List<TargetClass> { def.targetClass };
            TargetClass? sec = def.GetSecondaryTargetClass();
            if (sec.HasValue) classes.Add(sec.Value); // kategori kedua (bunker, fixed artillery, ...)
            _spawnedCategoryIcons.RemoveAll(i => i == null); // Image yang sudah dihancurkan (mis. saat map dimuat ulang) dibuang
            while (_spawnedCategoryIcons.Count < classes.Count)
            {
                Image icon = Instantiate(categoryIconPrefab, categoryIconContainer);
                icon.raycastTarget = false;
                UnitIconUtility.ApplyIconSize(icon, iconSizeLarge);
                _spawnedCategoryIcons.Add(icon);
            }
            for (int i = 0; i < _spawnedCategoryIcons.Count; i++)
            {
                bool active = i < classes.Count;
                _spawnedCategoryIcons[i].gameObject.SetActive(active);
                if (!active) continue;
                _spawnedCategoryIcons[i].sprite = ResolveCategorySprite(classes[i]); _spawnedCategoryIcons[i].enabled = _spawnedCategoryIcons[i].sprite != null;
                _iconTooltips[_spawnedCategoryIcons[i]] = UnitIconUtility.GetCategoryLabel(classes[i]);
            }
        }

        private void HandleSelectionChanged(UnitView unit)
        {
            _currentUnit = unit;
            if (unit != null) { _currentBuilding = null; SetUnitMode(true); }
            else if (_currentBuilding != null) return; // bangunan sedang ditampilkan: jangan ditutup oleh deselect unit

            if (unit == null || unit.Definition == null)
            {
                if (panelRoot != null) panelRoot.SetActive(false);
                HideTooltip();
                return;
            }

            if (panelRoot != null) panelRoot.SetActive(true);

            UnitDefinition def = unit.Definition;
            string display = def.GetDisplayName();
            if (nameText != null) nameText.text = !string.IsNullOrEmpty(display) ? display : unit.typeId;

            RebuildCategoryIcons(def);

            RefreshDynamicInfo(unit);
        }

        private void RefreshDynamicInfo(UnitView unit)
        {
            UnitDefinition def = unit.Definition;
            if (def == null) return;

            if (hpText != null) hpText.text = $"{hpLabel}: {unit.currentHp}/{FormatStat(unit.GetMaxHp().ToString(), unit.GetMaxHp() < def.maxHp, unit.GetMaxHp() > def.maxHp)}";

            // Nilai EFEKTIF (sudah termasuk efek status); diberi warna kalau sedang dikurangi.
            float power = unit.GetEffectivePower();
            if (powerText != null) powerText.text = $"{powerLabel}: {FormatStat(power.ToString("0.##"), power < def.power.damagePerHit, power > def.power.damagePerHit)}";

            if (rangeText != null) rangeText.text = $"{rangeLabel}: {def.power.maxAttackRange}"; // jarak minimal selalu 1 -> cukup maksimal

            ArmorProfile armor = unit.GetEffectiveArmor();
            if (armorText != null)
            {
                string n = FormatStat(armor.vsNormal.ToString(), armor.vsNormal < def.armor.vsNormal, armor.vsNormal > def.armor.vsNormal);
                string e = FormatStat(armor.vsExplosive.ToString(), armor.vsExplosive < def.armor.vsExplosive, armor.vsExplosive > def.armor.vsExplosive);
                armorText.text = $"{armorLabel}: {n}/{e}";
            }

            RefreshStatusEffects(unit);
            RefreshPowerIcons(unit, def);
            if (powerGroup != null)
            {
                UnitIconUtility.LayoutPowerGroup(powerGroup, powerText, powerIconContainer, iconSize, powerGap);
            }
        }

        private string FormatStat(string value, bool reduced, bool increased = false)
        {
            if (reduced) return $"<color=#{ColorUtility.ToHtmlStringRGB(reducedStatColor)}>{value}</color>";
            if (increased) return $"<color=#{ColorUtility.ToHtmlStringRGB(increasedStatColor)}>{value}</color>";
            return value;
        }

        // Efek aktif: 1 icon per efek, berkedip saat hampir berakhir. Dibangun ulang tiap frame
        // (jumlahnya kecil) karena daftar efek & sisa waktunya berubah terus.
        private void RefreshStatusEffects(UnitView unit)
        {
            if (statusEffectContainer == null || statusEffectPrefab == null) return;

            var statuses = unit.ActiveStatuses;
            var auras = unit.GetReceivedAuras();
            int total = statuses.Count + auras.Count;

            _spawnedEffectIcons.RemoveAll(i => i == null); // Image yang sudah dihancurkan (mis. saat map dimuat ulang) dibuang

            while (_spawnedEffectIcons.Count < total)
            {
                Image icon = Instantiate(statusEffectPrefab, statusEffectContainer);
                icon.raycastTarget = false; // hover memakai hit-test manual; jangan sampai icon menghalangi tombol lain
                UnitIconUtility.ApplyIconSize(icon, iconSize);
                _spawnedEffectIcons.Add(icon);
            }

            for (int i = 0; i < _spawnedEffectIcons.Count; i++)
            {
                bool active = i < total;
                _spawnedEffectIcons[i].gameObject.SetActive(active);
                if (!active) continue;

                Image img = _spawnedEffectIcons[i];
                bool ending = false;
                if (i < statuses.Count)
                {
                    ActiveStatusEffect status = statuses[i];
                    img.sprite = ResolveEffectSprite(status.data); img.enabled = img.sprite != null;
                    _iconTooltips[img] = status.data.untilRepaired
                        ? $"{status.data.displayName} (until repaired)\n{status.data.BuildSummary()}"
                        : $"{status.data.displayName} ({status.remainingTurns} turns)\n{status.data.BuildSummary()}";
                    ending = !status.data.untilRepaired && status.remainingTurns <= blinkAtRemainingTurns;
                }
                else
                {
                    AuraEffect aura = auras[i - statuses.Count];
                    img.sprite = aura.icon; img.enabled = img.sprite != null;
                    string summary = aura.BuildSummary();
                    _iconTooltips[img] = $"{aura.effectName} (aura)\n{summary}";
                }

                Color c = img.color;
                c.a = ending && Mathf.Sin(Time.time * blinkSpeed) < 0f ? 0.2f : 1f;
                img.color = c;
            }
        }

        private static Sprite ResolveEffectSprite(StatusEffectData data) => data != null ? data.icon : null;

        private void RefreshPowerIcons(UnitView unit, UnitDefinition def)
        {
            if (powerIconContainer == null || powerIconPrefab == null) return;

            int totalIcons = Mathf.Max(1, def.power.attackCount);
            if (unit != null) totalIcons = Mathf.Max(totalIcons, unit.GetMaxActions()); // termasuk tambahan aksi dari efek status
            EnsureIconCount(totalIcons);

            Sprite iconSprite = GetIconSprite(def);
            int usedCount = totalIcons - Mathf.Clamp(unit.actionsRemaining, 0, totalIcons);

            for (int i = 0; i < _spawnedIcons.Count; i++)
            {
                bool active = i < totalIcons;
                _spawnedIcons[i].gameObject.SetActive(active);
                if (!active) continue;

                _spawnedIcons[i].sprite = iconSprite; _spawnedIcons[i].enabled = iconSprite != null;
                Color c = _spawnedIcons[i].color;
                c.a = i >= totalIcons - usedCount ? usedIconAlpha : 1f; // terpakai memudar mulai dari KANAN, tetap terlihat
                _spawnedIcons[i].color = c;
            }
        }

        // Icon power bangunan: ranjau = 1 icon explosive; bangunan bersenjata = 1 icon per jatah serang (terpakai memudar). 0 = disembunyikan.
        private void RefreshBuildingPowerIcons(DamageType type, int total, int remaining)
        {
            if (powerGroup != null) powerGroup.gameObject.SetActive(total > 0);
            if (powerIconContainer != null) powerIconContainer.gameObject.SetActive(total > 0);
            if (powerIconContainer == null || powerIconPrefab == null) return;
            EnsureIconCount(total);
            Sprite sprite = UnitIconUtility.GetDamageTypeIcon(type, bulletIconSprite, explosiveIconSprite);
            int used = total - Mathf.Clamp(remaining, 0, total);
            for (int i = 0; i < _spawnedIcons.Count; i++)
            {
                bool active = i < total;
                _spawnedIcons[i].gameObject.SetActive(active);
                if (!active) continue;
                _spawnedIcons[i].sprite = sprite; _spawnedIcons[i].enabled = sprite != null;
                Color c = _spawnedIcons[i].color;
                c.a = i >= total - used ? usedIconAlpha : 1f;
                _spawnedIcons[i].color = c;
            }
        }

        private void EnsureIconCount(int count)
        {
            _spawnedIcons.RemoveAll(i => i == null); // Image yang sudah dihancurkan (mis. saat map dimuat ulang) dibuang
            while (_spawnedIcons.Count < count)
            {
                Image icon = Instantiate(powerIconPrefab, powerIconContainer);
                UnitIconUtility.ApplyIconSize(icon, iconSize);
                icon.gameObject.SetActive(true);
                _spawnedIcons.Add(icon);
            }
        }

        // Icon pertama = sub-class unit, sisanya tag peran. Dibangun saat seleksi berubah saja
        // (kategori & tag tidak berubah selama unit hidup).
        private void RebuildCategoryIcons(UnitDefinition def)
        {
            if (categoryIconContainer == null || categoryIconPrefab == null) return;

            var entries = new List<(Sprite sprite, string label)>();
            entries.Add((ResolveCategorySprite(def.targetClass), UnitIconUtility.GetCategoryLabel(def.targetClass)));
            TargetClass? secondary = def.GetSecondaryTargetClass();
            if (secondary.HasValue)
                entries.Add((ResolveCategorySprite(secondary.Value), UnitIconUtility.GetCategoryLabel(secondary.Value)));
            foreach (UnitRoleTag tag in def.GetRoleTags())
                entries.Add((ResolveRoleTagSprite(tag), UnitIconUtility.GetRoleTagLabel(tag)));

            _spawnedCategoryIcons.RemoveAll(i => i == null); // Image yang sudah dihancurkan (mis. saat map dimuat ulang) dibuang

            while (_spawnedCategoryIcons.Count < entries.Count)
            {
                Image icon = Instantiate(categoryIconPrefab, categoryIconContainer);
                icon.raycastTarget = false; // hover memakai hit-test manual; jangan sampai icon menghalangi tombol lain
                UnitIconUtility.ApplyIconSize(icon, iconSizeLarge);
                _spawnedCategoryIcons.Add(icon);
            }

            for (int i = 0; i < _spawnedCategoryIcons.Count; i++)
            {
                bool active = i < entries.Count;
                _spawnedCategoryIcons[i].gameObject.SetActive(active);
                if (!active) continue;

                _spawnedCategoryIcons[i].sprite = entries[i].sprite; _spawnedCategoryIcons[i].enabled = entries[i].sprite != null;
                _iconTooltips[_spawnedCategoryIcons[i]] = entries[i].label;
            }
        }

        private Sprite ResolveCategorySprite(TargetClass targetClass)
        {
            foreach (CategoryIconEntry e in categoryIcons)
                if (e != null && e.targetClass == targetClass && e.sprite != null) return e.sprite;
            return null;
        }

        private Sprite ResolveRoleTagSprite(UnitRoleTag tag)
        {
            foreach (RoleTagIconEntry e in roleTagIcons)
                if (e != null && e.tag == tag && e.sprite != null) return e.sprite;
            return null;
        }

        private void HideTooltip()
        {
            if (tooltipRoot != null) tooltipRoot.SetActive(false);
            if (statusTooltipRoot != null) statusTooltipRoot.SetActive(false);
        }

        private Sprite GetIconSprite(UnitDefinition def)
        {
            return UnitIconUtility.GetDamageTypeIcon(def.power.GetDamageType(), bulletIconSprite, explosiveIconSprite);
        }
    }
}