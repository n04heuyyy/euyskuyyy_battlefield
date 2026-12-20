// UnitFullInfoPanelUI.cs
// Letakkan di: Assets/Scripts/Map/UnitFullInfoPanelUI.cs (folder mana pun di luar "Editor")
//
// Panel info lengkap unit, dibuka lewat tombol "Info" di UnitActionButtonsUI. Urutan tampilan
// mengikuti referensi yang diberikan:
//  1. Nama + sprite unit
//  2. Kategori (box "Categories" di ATAS - targetClass + tag Anti Tank kalau ada)
//  3. Semua stat: cost, HP, power (+ dropdown AoE kalau ada), jarak, armor (2 baris terpisah
//     dengan icon damage type masing-masing), speed (+ dropdown biaya per terrain), penglihatan,
//     lalu stat KONDISIONAL (baris disembunyikan total kalau tidak relevan): kapasitas muatan,
//     daya buat (repairPower), daya sembuh (healPower), mend affinity, construct affinity.
//  4. Tag karakteristik: 1 baris penuh dipisah koma, PALING BAWAH di dalam statbox.
//
// GAYA 2 KOLOM (seperti info panel): NAMA stat adalah teks statis yang kamu tulis sendiri di
// Canvas (kolom kiri, warna sendiri); script ini hanya mengisi ANGKA (kolom kanan, "valueColor").
//  5. Active Effects (box, disembunyikan otomatis kalau unit tidak punya efek apa pun).
//  6. Bonus Damage (box, disembunyikan otomatis kalau senjata tidak punya bonus).
//
// SETUP: seperti UnitInfoPanelUI, script ini TIDAK membuat UI dari kode - kamu layout manual
// di Canvas (termasuk box "Categories" dan box tag di posisi yang kamu mau), lalu drag semua
// referensi TMP_Text/Image/Button/GameObject ke field di bawah. Field GameObject (xxxRoot) dipakai
// untuk show/hide 1 section utuh (baris/box), biarkan kosong kalau section itu tidak perlu
// pernah disembunyikan.
//
// Dropdown AoE & Speed diimplementasikan sebagai toggle sederhana (klik tombol -> buka/tutup
// GameObject detail) - bukan dropdown UI bawaan Unity, supaya kamu bebas styling sendiri.

using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Game.Map
{
    public class UnitFullInfoPanelUI : MonoBehaviour
    {
        [Header("Dependensi")]
        [Tooltip("Dibutuhkan untuk dropdown speed (enumerasi semua terrain type/object yang terdaftar).")]
        public GameDatabase database;

        [Header("Header")]
        public GameObject panelRoot;
        public Button closeButton;
        public TMP_Text nameText;
        public Image unitSpriteImage;

        [Header("Kategori (box di ATAS, sesuai referensi)")]
        [Tooltip("Menampilkan targetClass (format dibikin lebih enak dibaca, misal \"TankMedium\" -> \"Tank Medium\") + \"Anti Tank\" kalau senjatanya antitank - dipisah koma, meniru box \"Categories\" di referensi.")]
        public TMP_Text categoryText;

        [Header("Stat Dasar")]
        public TMP_Text costText;
        public TMP_Text hpText;

        [Header("Power (angka damage + icon action sebanyak jumlah serangan)")]
        [Tooltip("Angka power (damage per serangan, sudah termasuk efek status/aura kalau unit ada di map). Icon action menyusul di sebelahnya.")]
        public TMP_Text powerText;
        public Transform powerIconContainer;
        [Tooltip("1 GameObject template dengan Image component, akan di-duplicate sejumlah attackCount.")]
        public Image powerIconPrefab;
        [Range(0f, 1f)] public float usedIconAlpha = 0.35f;
        [Tooltip("Icon peluru (DamageType.Normal). Kosong = icon tidak tampil.")]
        public Sprite bulletIconSprite;
        [Tooltip("Icon ledakan (DamageType.Explosive). Kosong = icon tidak tampil.")]
        public Sprite explosiveIconSprite;
        [Tooltip("Tombol buka/tutup detail AoE. GameObject tombol ini otomatis disembunyikan kalau senjata tidak punya AoE sama sekali.")]
        public RectTransform powerGroup;
        public float powerGap = 6f;
        public Button aoeToggleButton;
        public GameObject aoeDetailsRoot;
        public TMP_Text aoeDetailsText;

        [Header("Jarak")]
        public TMP_Text rangeText;

        [Header("Armor (2 baris terpisah, masing-masing dengan icon damage type sendiri)")]
        [Tooltip("Semua icon (power, armor) dipaksa muat dalam kotak sebesar ini (piksel UI), berapa pun dimensi file aslinya. 0 = pakai ukuran template.")]
        public float iconSize = 30f;
        public Image armorNormalIcon;
        public TMP_Text armorNormalText;
        public Image armorExplosiveIcon;
        public TMP_Text armorExplosiveText;

        [Header("Speed")]
        public TMP_Text speedText;
        public Button speedToggleButton;
        public GameObject speedDetailsRoot;
        [Tooltip("1 Text multi-baris berisi daftar semua terrain type & terrain object beserta biaya/persentase speed untuk unit ini.")]
        public TMP_Text speedDetailsText;

        [Header("Penglihatan")]
        public TMP_Text visionText;

        [Header("Susunan baris kondisional (opsional)")]
        [Tooltip("RectTransform BARIS vision & BARIS speed (anak dari parent yang sama dengan baris-baris kondisional di bawah). Kalau diisi, baris kondisional yang tampil disusun BERDEKATAN tepat di bawah baris vision, urutan tetap, jarak antar baris = jarak vision-speed. Kosongkan kalau memakai Vertical Layout Group.")]
        public RectTransform visionRowRect;
        public RectTransform speedRowRect;
        [Tooltip("0 = otomatis dari jarak baris speed ke baris vision.")]
        public float conditionalRowSpacing = 0f;

        [Header("Stat Kondisional (tiap baris disembunyikan total kalau tidak relevan)")]
        [Tooltip("Muncul kalau garrisonCapacity > 0. Tombol detail (opsional) menampilkan jenis muatan yang bisa diangkut.")]
        public GameObject capacityRow;
        public TMP_Text capacityText;
        public Button capacityToggleButton;
        public GameObject capacityDetailsRoot;
        public TMP_Text capacityDetailsText;

        [Tooltip("Miss chance senjata (%). Hanya tampil kalau > 0. Unit: ikut disusun bersama baris kondisional lain; bangunan: menggantikan baris speed.")]
        public GameObject missChanceRow;
        public TMP_Text missChanceText;

        [Tooltip("Daya buat = UnitDefinition.repairPower. Muncul kalau > 0.")]
        public GameObject repairPowerRow;
        public TMP_Text repairPowerText;

        [Tooltip("Daya sembuh = UnitDefinition.healPower. Muncul kalau > 0.")]
        public GameObject healPowerRow;
        public TMP_Text healPowerText;

        [Tooltip("Mend affinity (efektivitas MENERIMA heal/repair). Muncul kalau bukan 100% (atau selalu, kalau alwaysShowMendAffinity dicentang).")]
        public GameObject mendAffinityRow;
        public TMP_Text mendAffinityText;
        public bool alwaysShowMendAffinity = true;

        [Tooltip("Construct affinity (komponen proses construction - dipakai nanti bersama sistem building). Muncul kalau bukan 100%.")]
        public GameObject constructAffinityRow;
        public TMP_Text constructAffinityText;

        [Header("Tag Karakteristik (baris PALING BAWAH statbox, 1 baris penuh dipisah koma)")]
        [Tooltip("Cukup teks saja (tanpa root); dikosongkan kalau tidak ada tag.")]
        public TMP_Text tagsText;

        [Header("Warna (gaya 2 kolom)")]
        public Color valueColor = new Color(0.1f, 0.2f, 0.85f);
        [Tooltip("Terapkan valueColor saat start. Matikan kalau mau atur warna manual di Inspector.")]
        public bool applyColors = true;

        [Header("Efek status (warna angka)")]
        [Tooltip("Warna angka yang sedang DINAIKKAN / DITURUNKAN efek (status, aura) pada unit di map.")]
        public Color buffColor = new Color(0.1f, 0.6f, 0.15f);
        public Color debuffColor = new Color(0.85f, 0.15f, 0.15f);

        [Header("Detail toggle (label & ukuran latar)")]
        public string aoeRangeLabel = "AoE range:";
        public string aoeTileLabel = "Tile";
        public string tilesLabel = "tile";
        public string impassableLabel = "Impassable";
        public string canOnlyCarryLabel = "Can only carry:";
        [Tooltip("Latar detail (AoE/speed/muatan) diubah tingginya mengikuti teks. Padding dalam piksel (x kiri-kanan, y atas-bawah). Teks harus di-stretch penuh di dalam root detail.")]
        public Vector2 detailPadding = new Vector2(8f, 6f);

        [Header("Modal")]
        [Tooltip("Selama panel terbuka, semua UI lain & map diblokir sampai tombol keluar ditekan (pakai layar penuh transparan yang dibuat otomatis).")]
        public bool blockOtherInput = true;

        [Header("Active Effects (efek yang DITERAPKAN unit ini: lewat senjata & aura; box disembunyikan kalau tidak ada)")]
        public string weaponLabel = "weapon";
        public string auraLabel = "aura";
        public string turnsLabel = "turns";
        public string auraRangeLabel = "tiles";
        public string appliesLabel = "Applies";
        public string onLabel = "on";
        public string allTargetsLabel = "all units";
        public GameObject activeEffectsRoot;
        public TMP_Text activeEffectsText;

        [Header("Area ikon: special abilities (kuning, 2x2), requirement (merah), upgrade to (biru)")]
        [Tooltip("Tiap bagian disembunyikan sendiri-sendiri kalau tidak ada isinya. Container sebaiknya Grid Layout Group (kuning) / Horizontal Layout Group (merah, biru). Info tiap ikon muncul saat di-hover.")]
        public GameObject specialAbilitiesRoot;
        public Transform specialAbilitiesContainer;
        public GameObject requirementRoot;
        public Transform requirementContainer;
        public GameObject upgradeToRoot;
        public Transform upgradeToContainer;
        [Tooltip("1 template Image; di-duplicate per ikon (template sendiri disembunyikan).")]
        public Image largeIconPrefab;
        public float specialAbilityIconSize = 70f;
        public float techIconSize = 40f;
        public int maxSpecialAbilities = 4;
        [Tooltip("Jarak antar ikon (px) di tiap container.")]
        public float iconSpacing = 10f;
        public string requirementLabel = "Requirement";
        public string upgradeLabel = "Upgrade to";
        [Tooltip("Tooltip ikon (hit-test manual saat hover).")]
        public GameObject techTooltipRoot;
        public TMP_Text techTooltipText;
        public Vector2 techTooltipOffset = new Vector2(16f, -16f);

        [Header("Bangunan: pemulihan unit di dalam")]
        [Tooltip("Teks power / jarak bangunan yang tidak menyerang.")]
        public string noneStatText = "None:(";
        public GameObject healRateRow;
        public TMP_Text healRateText;
        public GameObject mendRateRow;
        public TMP_Text mendRateText;

        [Header("Bonus Damage (box disembunyikan otomatis kalau senjata tidak punya bonus)")]
        public GameObject bonusDamageRoot;
        [Tooltip("Tulisan di kolom persentase kalau senjata tidak punya bonus.")]
        public string noBonusLabel = "None :(";
        [Tooltip("Kolom KIRI: persentase (+xxx%), 1 baris per bonus.")]
        public TMP_Text bonusPercentText;
        [Tooltip("Kolom TENGAH: jumlah tambahan damage (angka).")]
        public TMP_Text bonusAmountText;
        [Tooltip("Kolom KANAN: kategori unit yang terkena bonus.")]
        public TMP_Text bonusCategoryText;

        private readonly List<Image> _spawnedPowerIcons = new List<Image>();
        private bool _aoeExpanded;
        private bool _speedExpanded;

        private void Awake()
        {
            if (panelRoot != null && !_wantOpen) panelRoot.SetActive(false); // Awake bisa berjalan saat panel baru diaktifkan pertama kali
            if (closeButton != null) closeButton.onClick.AddListener(Back);
            if (aoeToggleButton != null) aoeToggleButton.onClick.AddListener(ToggleAoeDetails);
            if (speedToggleButton != null) speedToggleButton.onClick.AddListener(ToggleSpeedDetails);

            if (capacityToggleButton != null) capacityToggleButton.onClick.AddListener(ToggleCapacityDetails);

            if (aoeDetailsRoot != null) aoeDetailsRoot.SetActive(false);
            if (speedDetailsRoot != null) speedDetailsRoot.SetActive(false);
            if (capacityDetailsRoot != null) capacityDetailsRoot.SetActive(false);

            if (applyColors) ApplyColors();
        }

        private void ApplyColors()
        {
            TMP_Text[] values = { costText, hpText, powerText, rangeText, armorNormalText, armorExplosiveText, speedText, visionText,
                                  capacityText, repairPowerText, healPowerText, mendAffinityText, constructAffinityText, missChanceText };
            foreach (TMP_Text t in values) if (t != null) t.color = valueColor;
            if (tagsText != null) tagsText.color = valueColor;
            if (bonusPercentText != null) bonusPercentText.color = valueColor;
            if (bonusAmountText != null) bonusAmountText.color = valueColor;
            if (bonusCategoryText != null) bonusCategoryText.color = valueColor;
        }

        private bool _capacityExpanded;
        private bool _wantOpen;
        private readonly ModalBlocker _modal = new ModalBlocker();
        private readonly List<Image> _techIcons = new List<Image>();
        private readonly Dictionary<Image, string> _techTips = new Dictionary<Image, string>();
        private void ToggleCapacityDetails()
        {
            _capacityExpanded = !_capacityExpanded;
            if (capacityDetailsRoot != null) capacityDetailsRoot.SetActive(_capacityExpanded);
            if (_capacityExpanded) FitDetails(capacityDetailsRoot, capacityDetailsText);
        }

        // Tinggi latar detail mengikuti tinggi teks (+ padding). Sisi ATAS latar tetap; teks rata atas-kiri.
        private void FitDetails(GameObject root, TMP_Text text)
        {
            if (root == null || text == null) return;
            var rt = root.transform as RectTransform;
            if (rt == null) return;

            // Latar: anchor vertikal jadi titik di sisi atas (supaya tinggi bisa diubah bebas), sisi atas tidak bergeser.
            Vector3[] c = new Vector3[4];
            rt.GetWorldCorners(c);
            float topWorldY = c[1].y;
            float aMax = rt.anchorMax.y;
            rt.anchorMin = new Vector2(rt.anchorMin.x, aMax);
            rt.anchorMax = new Vector2(rt.anchorMax.x, aMax);
            rt.pivot = new Vector2(rt.pivot.x, 1f);

            // Teks: stretch penuh dengan padding, rata atas-kiri.
            RectTransform tr = text.rectTransform;
            if (tr != rt)
            {
                tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one;
                tr.offsetMin = new Vector2(detailPadding.x, detailPadding.y);
                tr.offsetMax = new Vector2(-detailPadding.x, -detailPadding.y);
            }
            text.alignment = TextAlignmentOptions.TopLeft;
            text.margin = Vector4.zero;

            float width = rt.rect.width - detailPadding.x * 2f;
            if (width <= 1f) width = 200f;
            Vector2 pref = text.GetPreferredValues(text.text, width, 0f);
            rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, pref.y + detailPadding.y * 2f);

            // Kembalikan sisi atas ke posisi semula.
            rt.GetWorldCorners(c);
            float dy = topWorldY - c[1].y;
            rt.position += new Vector3(0f, dy, 0f);
        }

        // ---- Navigasi: klik ikon "Upgrade to" membuka unit upgrade; tombol keluar kembali ke unit sebelumnya ----
        private struct ViewState { public UnitDefinition def; public UnitView unit; public int owner; }
        private readonly List<ViewState> _stack = new List<ViewState>();
        private readonly List<KeyValuePair<Image, UnitDefinition>> _upgradeTargets = new List<KeyValuePair<Image, UnitDefinition>>();
        private UnitDefinition _curDef;
        private UnitView _curUnit;
        private int _curOwner;

        /// <summary>Tombol keluar: kalau tadi masuk lewat "Upgrade to", kembali ke tampilan sebelumnya; kalau tidak, tutup panel.</summary>
        public void Back()
        {
            if (_stack.Count == 0) { Hide(); return; }
            ViewState v = _stack[_stack.Count - 1];
            _stack.RemoveAt(_stack.Count - 1);
            Open(v.def, v.unit != null ? v.unit : null, v.owner);
        }

        private void HandleUpgradeClick()
        {
            if (!IsOpen || _building != null || _curDef == null || _upgradeTargets.Count == 0) return;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
            Vector2 pos = mouse.position.ReadValue();
            foreach (var kv in _upgradeTargets)
            {
                Image icon = kv.Key;
                if (icon == null || kv.Value == null || !icon.gameObject.activeInHierarchy) continue;
                if (!RectTransformUtility.RectangleContainsScreenPoint(icon.rectTransform, pos, null)) continue;
                _stack.Add(new ViewState { def = _curDef, unit = _curUnit, owner = _curOwner });
                Open(kv.Value, null, _curOwner);
                return;
            }
        }

        private void Update()
        {
            if (AbilityInfoPanelUI.IsAnyOpen) { if (techTooltipRoot != null && techTooltipRoot.activeSelf) techTooltipRoot.SetActive(false); return; }
            HandleAbilityClick();
            HandleUpgradeClick();
            if (IsOpen && _building != null) RefreshBuildingDynamic(_building);
            if (techTooltipRoot == null || techTooltipText == null) return;
            bool show = false;
            if (IsOpen && UnityEngine.InputSystem.Mouse.current != null)
            {
                Vector2 pos = UnityEngine.InputSystem.Mouse.current.position.ReadValue();
                foreach (Image icon in _techIcons)
                {
                    if (icon == null || !icon.gameObject.activeInHierarchy) continue;
                    if (!RectTransformUtility.RectangleContainsScreenPoint(icon.rectTransform, pos, null)) continue;
                    if (!_techTips.TryGetValue(icon, out string tip) || string.IsNullOrEmpty(tip)) continue;

                    if (!_tipPrepared)
                    {
                        Canvas root = GetComponentInParent<Canvas>();
                        if (root != null) techTooltipRoot.transform.SetParent(root.rootCanvas.transform, false);
                        var cg = techTooltipRoot.GetComponent<CanvasGroup>() ?? techTooltipRoot.AddComponent<CanvasGroup>();
                        cg.blocksRaycasts = false;
                        _tipPrepared = true;
                    }
                    techTooltipText.text = tip;
                    UnitIconUtility.FitTooltip(techTooltipRoot, techTooltipText);
                    techTooltipRoot.transform.SetAsLastSibling(); ModalBlocker.RaiseTooltip(techTooltipRoot);
                    techTooltipRoot.transform.position = pos + techTooltipOffset;
                    show = true;
                    break;
                }
            }
            if (techTooltipRoot.activeSelf != show) techTooltipRoot.SetActive(show);
        }
        private bool _tipPrepared;

        public bool IsOpen => panelRoot != null && panelRoot.activeSelf;

        private BuildingView _building;

        /// <summary>Tampilkan info lengkap sebuah BANGUNAN (HP sekarang, zirah, garrison, produksi/riset).</summary>
        public void Show(BuildingView building)
        {
            if (building == null || building.Definition == null) return;
            _stack.Clear();
            _building = building;
            _wantOpen = true; if (panelRoot != null) panelRoot.SetActive(true);
            EnsureBlocker();
            _aoeExpanded = _speedExpanded = _capacityExpanded = false;
            if (aoeDetailsRoot != null) aoeDetailsRoot.SetActive(false);
            if (speedDetailsRoot != null) speedDetailsRoot.SetActive(false);
            if (capacityDetailsRoot != null) capacityDetailsRoot.SetActive(false);
            SetBuildingMode(true);
            PopulateBuilding(building.Definition, building, building.owner);
        }

        /// <summary>Tampilkan stat ASLI definisi bangunan (kamus): HP penuh, tanpa status konstruksi.</summary>
        public void ShowBuildingDefinition(BuildingDefinition def, int owner)
        {
            if (def == null) return;
            _stack.Clear();
            _building = null;
            _wantOpen = true; if (panelRoot != null) panelRoot.SetActive(true);
            EnsureBlocker();
            _aoeExpanded = _speedExpanded = _capacityExpanded = false;
            if (aoeDetailsRoot != null) aoeDetailsRoot.SetActive(false);
            if (speedDetailsRoot != null) speedDetailsRoot.SetActive(false);
            if (capacityDetailsRoot != null) capacityDetailsRoot.SetActive(false);
            SetBuildingMode(true);
            PopulateBuilding(def, null, owner);
        }

        public void Toggle(BuildingView building)
        {
            if (IsOpen) Hide();
            else Show(building);
        }

        private static void Activate(GameObject go, bool on)
        {
            if (go != null && go.activeSelf != on) go.SetActive(on);
        }

        // Mode bangunan: sembunyikan semua elemen khusus unit; mode unit: pulihkan yang tidak diatur Populate sendiri.
        private void SetBuildingMode(bool building)
        {
            bool unit = !building;
            Activate(powerText != null ? powerText.gameObject : null, unit);
            Activate(powerGroup != null ? powerGroup.gameObject : null, unit);
            Activate(rangeText != null ? rangeText.gameObject : null, unit);
            Activate(speedText != null ? speedText.gameObject : null, unit);
            Activate(visionText != null ? visionText.gameObject : null, true); // bangunan juga punya jarak pandang
            Activate(speedRowRect != null ? speedRowRect.gameObject : null, unit);
            Activate(visionRowRect != null ? visionRowRect.gameObject : null, true);
            Activate(bonusDamageRoot, unit);
            if (unit && powerIconContainer != null) powerIconContainer.gameObject.SetActive(true); // mode bangunan menyembunyikannya

            if (!building) { Activate(healRateRow, false); Activate(mendRateRow, false); }
            if (building)
            {
                // Dikendalikan Populate() pada mode unit - di mode bangunan semuanya disembunyikan.
                Activate(aoeToggleButton != null ? aoeToggleButton.gameObject : null, false);
                Activate(speedToggleButton != null ? speedToggleButton.gameObject : null, false);
                Activate(repairPowerRow, false);
                Activate(healPowerRow, false);
                Activate(activeEffectsRoot, false);
                Activate(specialAbilitiesRoot, false);
                if (techTooltipRoot != null) techTooltipRoot.SetActive(false);
            }
        }

        [Header("Tampilan 'None:(' bangunan")]
        [Tooltip("Posisi X teks power saat bangunan tidak menyerang. Kalau rangeText di-assign, anchor/pivot/X-nya disalin dari sana (supaya sejajar dengan nilai lain); angka ini hanya cadangan.")]
        public float noneValueX = 205f;

        private void PopulateBuilding(BuildingDefinition def, BuildingView b, int owner)
        {
            if (nameText != null) nameText.text = def.GetDisplayName();
            if (unitSpriteImage != null)
            {
                Sprite sprite = def.GetSpriteForOwner(owner);
                unitSpriteImage.sprite = sprite;
                unitSpriteImage.enabled = sprite != null;
            }
            if (categoryText != null)
            {
                string cat = UnitIconUtility.GetCategoryLabel(def.targetClass);
                TargetClass? sec = def.GetSecondaryTargetClass();
                categoryText.text = sec.HasValue ? cat + ", " + UnitIconUtility.GetCategoryLabel(sec.Value) : cat;
            }
            if (costText != null) costText.text = def.cost.ToString();

            // Bangunan yang bisa menyerang: tampilkan kekuatan & jarak seperti unit.
            // Power & jarak selalu tampil untuk bangunan; kalau tidak menyerang isinya "None:(" (bonus damage tidak ditampilkan).
            bool canAttack = def.CanAttack;
            Activate(powerText != null ? powerText.gameObject : null, true);
            Activate(powerGroup != null ? powerGroup.gameObject : null, true);
            Activate(rangeText != null ? rangeText.gameObject : null, true);
            bool isMine = def.isMine;
            if (powerIconContainer != null) powerIconContainer.gameObject.SetActive(canAttack || isMine);
            if (isMine)
            {
                // Ranjau: damage ledakan ditampilkan sebagai power (icon sesuai tipe damage, explosive).
                if (powerText != null) powerText.text = def.mineDamage.ToString();
                RefreshPowerIcons(null, def.GetMinePowerProfile());
                if (rangeText != null) rangeText.text = noneStatText;
                canAttack = true; // supaya LayoutPowerGroup memakai tata letak biasa (ada icon)
            }
            else if (canAttack)
            {
                if (powerText != null) powerText.text = def.power.damagePerHit.ToString("0.##");
                RefreshPowerIcons(null, def.power);
                if (rangeText != null) rangeText.text = def.power.maxAttackRange.ToString();
            }
            else
            {
                if (powerText != null) powerText.text = noneStatText;
                if (rangeText != null) rangeText.text = noneStatText;
            }
            if (powerGroup != null) UnitIconUtility.LayoutPowerGroup(powerGroup, powerText, powerIconContainer, iconSize, powerGap, !canAttack, rangeText != null ? rangeText.rectTransform : null, noneValueX);

            // Bonus damage: tampil untuk bangunan yang menyerang (ranjau & bangunan tanpa serangan: disembunyikan).
            bool showBonus = def.CanAttack && !isMine && bonusDamageRoot != null;
            Activate(bonusDamageRoot, showBonus);
            if (showBonus)
            {
                bool hasB = def.power.weapon != null && def.power.weapon.bonuses != null && def.power.weapon.bonuses.Count > 0;
                if (hasB) FillBonusColumns(def.power, def.power.damagePerHit);
                else
                {
                    if (bonusPercentText != null) bonusPercentText.text = noBonusLabel;
                    if (bonusAmountText != null) bonusAmountText.text = "";
                    if (bonusCategoryText != null) bonusCategoryText.text = "";
                }
            }
            float buildingMiss = def.CanAttack && def.power != null ? def.power.missChancePercent : 0f;
            if (visionText != null) visionText.text = def.visionRange.ToString();

            if (armorNormalIcon != null) { UnitIconUtility.ApplyIconSize(armorNormalIcon, iconSize); armorNormalIcon.sprite = GetIcon(DamageType.Normal); armorNormalIcon.enabled = armorNormalIcon.sprite != null; }
            if (armorNormalText != null) armorNormalText.text = def.armor.vsNormal.ToString();
            if (armorExplosiveIcon != null) { UnitIconUtility.ApplyIconSize(armorExplosiveIcon, iconSize); armorExplosiveIcon.sprite = GetIcon(DamageType.Explosive); armorExplosiveIcon.enabled = armorExplosiveIcon.sprite != null; }
            if (armorExplosiveText != null) armorExplosiveText.text = def.armor.vsExplosive.ToString();

            bool hasCapacity = def.garrisonCapacity > 0;
            SetRow(capacityRow, hasCapacity);
            if (hasCapacity && capacityText != null) capacityText.text = def.garrisonCapacity.ToString();
            if (capacityToggleButton != null) capacityToggleButton.gameObject.SetActive(hasCapacity);
            if (!hasCapacity && capacityDetailsRoot != null) capacityDetailsRoot.SetActive(false);
            if (hasCapacity && capacityDetailsText != null)
            {
                capacityDetailsText.text = BuildCargoText(def.cargoRule);
                if (_capacityExpanded) FitDetails(capacityDetailsRoot, capacityDetailsText);
            }
            bool showMend = alwaysShowMendAffinity || !Mathf.Approximately(def.mendAffinityPercent, 100f);
            SetRow(mendAffinityRow, showMend);
            if (showMend && mendAffinityText != null) mendAffinityText.text = $"{def.mendAffinityPercent:0.#}%";
            bool showConstruct = !Mathf.Approximately(def.constructAffinityPercent, 100f);
            SetRow(constructAffinityRow, showConstruct);
            if (showConstruct && constructAffinityText != null) constructAffinityText.text = $"{def.constructAffinityPercent:0.#}%";

            if (tagsText != null)
            {
                var lines = new List<string>();
                if (b != null && b.IsUnderConstruction) lines.Add("Under construction");
                if (def.canProduceUnits) lines.Add("Produces units");
                if (hasCapacity) lines.Add(def.allowAttackFromInside ? "Attack from inside" : "No attack from inside");
                if (def.IsTownCenter) lines.Add("Town Center");
                if (def.isMine) lines.Add("Mines");
                if (def.IsCapturable) lines.Add("Can be captured");
                if (def.CanAttack && !def.isMine && !def.canCounterAttack) lines.Add("No counter attack"); // hanya bangunan yang menyerang tapi tidak membalas
                tagsText.text = string.Join(", ", lines);
            }

            bool hasHeal = def.healRate > 0, hasMend = def.mendRate > 0;
            SetRow(healRateRow, hasHeal);
            if (hasHeal && healRateText != null) healRateText.text = def.healRate.ToString();
            SetRow(mendRateRow, hasMend);
            if (hasMend && mendRateText != null) mendRateText.text = def.mendRate.ToString();
            LayoutConditionalRows(hasCapacity, false, false, showMend, showConstruct, hasHeal && healRateRow != null, hasMend && mendRateRow != null);
            // Miss chance bangunan menggantikan baris speed (posisi baris speed).
            bool showMiss = buildingMiss > 0f && missChanceRow != null;
            SetRow(missChanceRow, showMiss);
            if (showMiss)
            {
                if (missChanceText != null) missChanceText.text = $"{buildingMiss:0.#}%";
                var mrt = missChanceRow.transform as RectTransform;
                if (mrt != null && speedRowRect != null)
                {
                    RememberMissOrigin(mrt);
                    // Sejajarkan sudut kiri-atas baris miss dengan baris speed (pivot / anchor kedua baris bisa berbeda).
                    var c1 = new Vector3[4]; var c2 = new Vector3[4];
                    mrt.GetWorldCorners(c1); speedRowRect.GetWorldCorners(c2);
                    mrt.position += c2[1] - c1[1];
                    var mAp = mrt.anchoredPosition; mAp.x = _missOrigin.x; mrt.anchoredPosition = mAp; // X tetap sama dengan mode unit; hanya Y yang mengikuti baris speed
                }
            }
            FillBuildingExtras(def);

            if (b != null) RefreshBuildingDynamic(b);
            else
            {
                if (hpText != null) hpText.text = $"{def.maxHp}/{def.maxHp}";
            }
        }

        private void RefreshBuildingDynamic(BuildingView b)
        {
            if (b == null || b.Definition == null) return;
            if (hpText != null) hpText.text = $"{b.currentHp}/{b.Definition.maxHp}";
        }

        /// <summary>Tampilkan stat unit DI MAP (HP sekarang, power/armor/speed/vision efektif termasuk efek).</summary>
        public void Show(UnitView unit)
        {
            if (unit == null || unit.Definition == null) return;
            _stack.Clear();
            Open(unit.Definition, unit, unit.owner);
        }

        /// <summary>Tampilkan stat ASLI sebuah definisi (dipakai list unit / kamus lewat klik kanan).</summary>
        public void ShowDefinition(UnitDefinition def, int owner)
        {
            if (def == null) return;
            _stack.Clear();
            Open(def, null, owner);
        }

        private void Open(UnitDefinition def, UnitView unit, int owner)
        {
            _curDef = def; _curUnit = unit; _curOwner = owner;
            _building = null;
            SetBuildingMode(false);
            _wantOpen = true; if (panelRoot != null) panelRoot.SetActive(true);
            EnsureBlocker();

            _aoeExpanded = false;
            _speedExpanded = false;
            _capacityExpanded = false;
            if (aoeDetailsRoot != null) aoeDetailsRoot.SetActive(false);
            if (speedDetailsRoot != null) speedDetailsRoot.SetActive(false);
            if (capacityDetailsRoot != null) capacityDetailsRoot.SetActive(false);

            Populate(def, unit, owner);
        }

        public void Hide()
        {
            _stack.Clear();
            _building = null;
            _wantOpen = false;
            if (panelRoot != null) panelRoot.SetActive(false);
            _modal.Hide();
        }

        public void Toggle(UnitView unit)
        {
            if (IsOpen) Hide();
            else Show(unit);
        }

        // Layar gelap tepat di bawah panel: menangkap semua klik dan tidak tembus ke map (lihat ModalBlocker).
        private void EnsureBlocker()
        {
            if (!blockOtherInput || panelRoot == null) return;
            _modal.Show(panelRoot);
        }

        private void ToggleAoeDetails()
        {
            _aoeExpanded = !_aoeExpanded;
            if (aoeDetailsRoot != null) aoeDetailsRoot.SetActive(_aoeExpanded);
            if (_aoeExpanded) FitDetails(aoeDetailsRoot, aoeDetailsText);
        }

        private void ToggleSpeedDetails()
        {
            _speedExpanded = !_speedExpanded;
            if (speedDetailsRoot != null) speedDetailsRoot.SetActive(_speedExpanded);
            if (_speedExpanded) FitDetails(speedDetailsRoot, speedDetailsText);
        }

        private string Tint(string text, float effective, float baseValue)
        {
            if (Mathf.Approximately(effective, baseValue)) return text;
            Color c = effective > baseValue ? buffColor : debuffColor;
            return $"<color=#{ColorUtility.ToHtmlStringRGB(c)}>{text}</color>";
        }

        private void Populate(UnitDefinition def, UnitView unit, int owner)
        {
            bool live = unit != null;

            if (nameText != null)
            {
                string display = def.GetDisplayName();
                nameText.text = !string.IsNullOrEmpty(display) ? display : def.id;
            }
            if (unitSpriteImage != null)
            {
                Sprite sprite = def.GetSpriteForOwner(owner);
                unitSpriteImage.sprite = sprite;
                unitSpriteImage.enabled = sprite != null;
            }

            if (categoryText != null) categoryText.text = BuildCategoryText(def);

            int hp = live ? unit.currentHp : def.maxHp;
            int maxHpValue = live ? unit.GetMaxHp() : def.maxHp;
            float power = live ? unit.GetEffectivePower() : def.power.damagePerHit;
            ArmorProfile armor = live ? unit.GetEffectiveArmor() : def.armor;
            float speed = live ? unit.GetEffectiveSpeed() : def.speed;
            int vision = live ? unit.GetEffectiveVisionRange() : def.visionRange;

            if (costText != null) costText.text = def.cost.ToString();
            if (hpText != null) hpText.text = $"{hp}/{maxHpValue}";

            if (powerText != null) powerText.text = Tint(power.ToString("0.##"), power, def.power.damagePerHit);
            RefreshPowerIcons(unit, def.power);
            if (powerGroup != null)
            {
                UnitIconUtility.LayoutPowerGroup(powerGroup, powerText, powerIconContainer, iconSize, powerGap);
            }
            bool hasAoe = def.power.hasAreaOfEffect;
            if (aoeToggleButton != null) aoeToggleButton.gameObject.SetActive(hasAoe);
            if (!hasAoe && aoeDetailsRoot != null) aoeDetailsRoot.SetActive(false);
            if (hasAoe && aoeDetailsText != null)
            {
                aoeDetailsText.text = BuildAoeDetailsText(def, power);
                if (_aoeExpanded) FitDetails(aoeDetailsRoot, aoeDetailsText);
            }

            // Jarak minimal selalu 1 di semua unit - cukup tampilkan nilai maksimalnya saja.
            if (rangeText != null) rangeText.text = def.power.maxAttackRange.ToString();

            if (armorNormalIcon != null) { UnitIconUtility.ApplyIconSize(armorNormalIcon, iconSize); armorNormalIcon.sprite = GetIcon(DamageType.Normal); armorNormalIcon.enabled = armorNormalIcon.sprite != null; }
            if (armorNormalText != null) armorNormalText.text = Tint(armor.vsNormal.ToString(), armor.vsNormal, def.armor.vsNormal);
            if (armorExplosiveIcon != null) { UnitIconUtility.ApplyIconSize(armorExplosiveIcon, iconSize); armorExplosiveIcon.sprite = GetIcon(DamageType.Explosive); armorExplosiveIcon.enabled = armorExplosiveIcon.sprite != null; }
            if (armorExplosiveText != null) armorExplosiveText.text = Tint(armor.vsExplosive.ToString(), armor.vsExplosive, def.armor.vsExplosive);

            if (speedText != null) speedText.text = Tint(speed.ToString("0.##"), speed, def.speed);
            bool showSpeedDetail = !def.HasFixedStepCost; // artileri towed: selalu 1, tidak perlu detail
            if (speedToggleButton != null) speedToggleButton.gameObject.SetActive(showSpeedDetail);
            if (!showSpeedDetail && speedDetailsRoot != null) { speedDetailsRoot.SetActive(false); _speedExpanded = false; }
            if (showSpeedDetail && speedDetailsText != null)
            {
                speedDetailsText.text = BuildSpeedDetailsText(def, speed);
                if (_speedExpanded) FitDetails(speedDetailsRoot, speedDetailsText);
            }

            if (visionText != null) visionText.text = Tint(vision.ToString(), vision, def.visionRange);

            // --- Stat kondisional: baris disembunyikan total kalau tidak relevan ---
            bool hasCapacity = def.garrisonCapacity > 0;
            SetRow(capacityRow, hasCapacity);
            if (hasCapacity && capacityText != null) capacityText.text = def.garrisonCapacity.ToString();
            if (capacityToggleButton != null) capacityToggleButton.gameObject.SetActive(hasCapacity);
            if (!hasCapacity && capacityDetailsRoot != null) capacityDetailsRoot.SetActive(false);
            if (hasCapacity && capacityDetailsText != null)
            {
                capacityDetailsText.text = BuildCapacityDetailsText(def);
                if (_capacityExpanded) FitDetails(capacityDetailsRoot, capacityDetailsText);
            }

            bool hasRepair = def.repairPower > 0;
            SetRow(repairPowerRow, hasRepair);
            if (hasRepair && repairPowerText != null) repairPowerText.text = def.repairPower.ToString();

            bool hasHeal = def.healPower > 0;
            SetRow(healPowerRow, hasHeal);
            if (hasHeal && healPowerText != null) healPowerText.text = def.healPower.ToString();

            bool showMend = alwaysShowMendAffinity || !Mathf.Approximately(def.mendAffinityPercent, 100f);
            SetRow(mendAffinityRow, showMend);
            if (showMend && mendAffinityText != null) mendAffinityText.text = $"{def.mendAffinityPercent:0.#}%";

            bool showConstructAff = !Mathf.Approximately(def.constructAffinityPercent, 100f);
            SetRow(constructAffinityRow, showConstructAff);
            if (showConstructAff && constructAffinityText != null) constructAffinityText.text = $"{def.constructAffinityPercent:0.#}%";

            float miss = def.power != null ? def.power.missChancePercent : 0f;
            if (missChanceRow != null) { RememberMissOrigin(missChanceRow.transform as RectTransform); (missChanceRow.transform as RectTransform).anchoredPosition = _missOrigin; } // kembalikan dari posisi mode bangunan
            bool showMissUnit = miss > 0f && missChanceRow != null;
            SetRow(missChanceRow, showMissUnit);
            if (showMissUnit && missChanceText != null) missChanceText.text = $"{miss:0.#}%";
            LayoutConditionalRows(hasCapacity, hasRepair, hasHeal, showMend, showConstructAff, false, false, showMissUnit);

            if (tagsText != null) tagsText.text = BuildTagsText(def);

            FillExtras(def);

            bool hasEffects = HasAppliedEffects(def);
            if (activeEffectsRoot != null) activeEffectsRoot.SetActive(hasEffects);
            if (hasEffects && activeEffectsText != null) activeEffectsText.text = BuildActiveEffectsText(def);

            bool hasBonuses = def.power.weapon != null && def.power.weapon.bonuses != null && def.power.weapon.bonuses.Count > 0;
            if (bonusDamageRoot != null) bonusDamageRoot.SetActive(true); // selalu tampil
            if (hasBonuses) FillBonusColumns(def.power, power);
            else
            {
                if (bonusPercentText != null) bonusPercentText.text = noBonusLabel;
                if (bonusAmountText != null) bonusAmountText.text = "";
                if (bonusCategoryText != null) bonusCategoryText.text = "";
            }
        }

        private Vector2 _missOrigin; private bool _missOriginSet;
        private void RememberMissOrigin(RectTransform rt) { if (_missOriginSet || rt == null) return; _missOrigin = rt.anchoredPosition; _missOriginSet = true; }

        private static void SetRow(GameObject row, bool visible)
        {
            if (row != null && row.activeSelf != visible) row.SetActive(visible);
        }

        // Baris kondisional yang tampil disusun berdekatan tepat di bawah baris vision, urutan tetap.
        private void LayoutConditionalRows(bool capacity, bool repair, bool heal, bool mend, bool constructAff, bool healRate = false, bool mendRate = false, bool missRow = false)
        {
            if (visionRowRect == null) return;
            float spacing = conditionalRowSpacing;
            if (spacing <= 0f && speedRowRect != null)
                spacing = Mathf.Abs(speedRowRect.anchoredPosition.y - visionRowRect.anchoredPosition.y);
            if (spacing <= 0f) return;

            GameObject[] rows = { capacityRow, repairPowerRow, healPowerRow, healRateRow, mendRateRow, mendAffinityRow, constructAffinityRow, missChanceRow };
            bool[] shown = { capacity, repair, heal, healRate, mendRate, mend, constructAff, missRow };
            int n = 0;
            for (int i = 0; i < rows.Length; i++)
            {
                if (rows[i] == null || !shown[i]) continue;
                n++;
                var rt = rows[i].transform as RectTransform;
                if (rt == null) continue;
                Vector2 pos = rt.anchoredPosition;
                pos.y = visionRowRect.anchoredPosition.y - spacing * n;
                rt.anchoredPosition = pos;
            }
        }

        // Tiga bagian ikon, masing-masing disembunyikan kalau kosong.
        private void FillExtras(UnitDefinition def)
        {
            if (largeIconPrefab != null) largeIconPrefab.gameObject.SetActive(false);
            _techIcons.ForEach(i => { if (i != null) i.gameObject.SetActive(false); });
            _iconCursor = 0;

            var special = new List<(Sprite, string)>();
            var specialDefs = new List<AbilityDefinition>();
            _abilityIcons.Clear();
            if (def.specialAbilities != null)
                foreach (AbilityDefinition a in def.specialAbilities)
                {
                    if (a == null || special.Count >= maxSpecialAbilities) continue;
                    special.Add((a.icon, a.GetDisplayName())); // tooltip hanya nama; klik kiri membuka panel info lengkap
                    specialDefs.Add(a);
                }
            var req = new List<(Sprite, string)>();
            if (def.requiredTechnologies != null)
                foreach (TechnologyDefinition t in def.requiredTechnologies)
                    if (t != null) req.Add((t.icon, t.GetDisplayName()));
            var up = new List<(Sprite, string)>();
            var upTargets = new List<UnitDefinition>();
            _upgradeTargets.Clear();
            if (def.upgradeTo != null)
                foreach (TechnologyDefinition t in def.upgradeTo)
                {
                    if (t == null) continue;
                    up.Add((t.icon, t.GetDisplayName()));
                    UnitDefinition target = null;
                    if (t.unitUpgrades != null)
                        foreach (UnitUpgradeRule r in t.unitUpgrades) if (r != null && r.from == def && r.to != null) { target = r.to; break; }
                    upTargets.Add(target);
                }

            int specStart = _iconCursor;
            FillSection(specialAbilitiesRoot, specialAbilitiesContainer, special, specialAbilityIconSize);
            for (int i = 0; i < specialDefs.Count && specStart + i < _techIcons.Count; i++)
                if (_techIcons[specStart + i] != null) _abilityIcons.Add(new KeyValuePair<Image, AbilityDefinition>(_techIcons[specStart + i], specialDefs[i]));
            FillSection(requirementRoot, requirementContainer, req, techIconSize);
            int upStart = _iconCursor;
            FillSection(upgradeToRoot, upgradeToContainer, up, techIconSize);
            for (int i = 0; i < upTargets.Count && upStart + i < _techIcons.Count; i++)
                if (upTargets[i] != null && _techIcons[upStart + i] != null) _upgradeTargets.Add(new KeyValuePair<Image, UnitDefinition>(_techIcons[upStart + i], upTargets[i]));
        }

        // Bangunan: requirement & upgrade (sama seperti unit); special ability bangunan belum ada.
        private void FillBuildingExtras(BuildingDefinition def)
        {
            if (largeIconPrefab != null) largeIconPrefab.gameObject.SetActive(false);
            _techIcons.ForEach(i => { if (i != null) i.gameObject.SetActive(false); });
            _iconCursor = 0;
            _abilityIcons.Clear();
            _upgradeTargets.Clear();
            Activate(specialAbilitiesRoot, false);
            var req = new List<(Sprite, string)>();
            if (def.requiredTechnologies != null)
                foreach (TechnologyDefinition t in def.requiredTechnologies) if (t != null) req.Add((t.icon, t.GetDisplayName()));
            var up = new List<(Sprite, string)>();
            if (def.upgradeTo != null)
                foreach (TechnologyDefinition t in def.upgradeTo) if (t != null) up.Add((t.icon, t.GetDisplayName()));
            FillSection(requirementRoot, requirementContainer, req, techIconSize);
            FillSection(upgradeToRoot, upgradeToContainer, up, techIconSize);
        }

        private int _iconCursor;
        [Header("Special ability")]
        [Tooltip("Panel info ability yang dibuka saat icon ability diklik. Kosong = dicari otomatis di scene.")]
        public AbilityInfoPanelUI abilityInfoPanel;
        private readonly List<KeyValuePair<Image, AbilityDefinition>> _abilityIcons = new List<KeyValuePair<Image, AbilityDefinition>>();

        // Klik kiri ikon special ability = buka panel info lengkap ability itu.
        private void HandleAbilityClick()
        {
            if (!IsOpen || _abilityIcons.Count == 0 || AbilityInfoPanelUI.IsAnyOpen) return;
            AbilityInfoPanelUI infoPanel = AbilityInfoPanelUI.Resolve(abilityInfoPanel);
            if (infoPanel == null) return;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
            Vector2 pos = mouse.position.ReadValue();
            foreach (var kv in _abilityIcons)
            {
                if (kv.Key == null || kv.Value == null || !kv.Key.gameObject.activeInHierarchy) continue;
                if (!RectTransformUtility.RectangleContainsScreenPoint(kv.Key.rectTransform, pos, null)) continue;
                infoPanel.Show(kv.Value);
                return;
            }
        }

        private void FillSection(GameObject root, Transform container, List<(Sprite sprite, string tip)> items, float size)
        {
            if (root != null) root.SetActive(items.Count > 0);
            if (items.Count > 0 && (container == null || largeIconPrefab == null))
            {
                Debug.LogWarning($"[UnitFullInfoPanelUI] Ada {items.Count} ikon untuk \"{(root != null ? root.name : "?")}\" tapi container ({(container == null ? "KOSONG" : "ok")}) atau largeIconPrefab ({(largeIconPrefab == null ? "KOSONG" : "ok")}) belum diisi.");
            }
            if (container == null || largeIconPrefab == null) return;
            var hv = container.GetComponent<HorizontalOrVerticalLayoutGroup>();
            if (hv != null) hv.spacing = iconSpacing;
            var grid = container.GetComponent<GridLayoutGroup>();
            if (grid != null) grid.spacing = new Vector2(iconSpacing, iconSpacing);
            foreach (var item in items)
            {
                Image icon;
                if (_iconCursor < _techIcons.Count && _techIcons[_iconCursor] != null && _techIcons[_iconCursor].transform.parent == container)
                    icon = _techIcons[_iconCursor];
                else
                {
                    icon = Instantiate(largeIconPrefab, container);
                    if (_iconCursor < _techIcons.Count) { if (_techIcons[_iconCursor] != null) Destroy(_techIcons[_iconCursor].gameObject); _techIcons[_iconCursor] = icon; }
                    else _techIcons.Add(icon);
                }
                _iconCursor++;
                icon.gameObject.SetActive(true);
                icon.enabled = true;
                icon.color = Color.white;
                icon.raycastTarget = false;
                UnitIconUtility.ApplyIconSize(icon, size);
                icon.sprite = item.sprite;
                _techTips[icon] = item.tip;
            }
        }

        private Sprite GetIcon(DamageType type)
        {
            return UnitIconUtility.GetDamageTypeIcon(type, bulletIconSprite, explosiveIconSprite);
        }

        private void RefreshPowerIcons(UnitView unit, PowerProfile profile)
        {
            if (powerIconContainer == null || powerIconPrefab == null) return;

            int totalIcons = Mathf.Max(1, profile.attackCount);
            if (unit != null) totalIcons = Mathf.Max(totalIcons, unit.GetMaxActions()); // termasuk tambahan aksi dari efek status
            _spawnedPowerIcons.RemoveAll(i => i == null); // Image yang sudah dihancurkan (mis. saat map dimuat ulang) dibuang
            while (_spawnedPowerIcons.Count < totalIcons)
            {
                Image icon = Instantiate(powerIconPrefab, powerIconContainer);
                UnitIconUtility.ApplyIconSize(icon, iconSize);
                icon.gameObject.SetActive(true);
                _spawnedPowerIcons.Add(icon);
            }

            Sprite iconSprite = GetIcon(profile.GetDamageType());
            int usedCount = unit != null ? totalIcons - Mathf.Clamp(unit.actionsRemaining, 0, totalIcons) : 0;

            for (int i = 0; i < _spawnedPowerIcons.Count; i++)
            {
                bool active = i < totalIcons;
                _spawnedPowerIcons[i].gameObject.SetActive(active);
                if (!active) continue;

                _spawnedPowerIcons[i].sprite = iconSprite; _spawnedPowerIcons[i].enabled = iconSprite != null;
                Color c = _spawnedPowerIcons[i].color;
                c.a = i >= totalIcons - usedCount ? usedIconAlpha : 1f; // terpakai memudar mulai dari KANAN, tetap terlihat
                _spawnedPowerIcons[i].color = c;
            }
        }

        private string BuildCategoryText(UnitDefinition def)
        {
            var parts = new List<string> { UnitIconUtility.GetCategoryLabel(def.targetClass) };
            TargetClass? secondary = def.GetSecondaryTargetClass();
            if (secondary.HasValue) parts.Add(UnitIconUtility.GetCategoryLabel(secondary.Value));
            foreach (UnitRoleTag tag in def.GetRoleTags()) parts.Add(UnitIconUtility.GetRoleTagLabel(tag));
            return string.Join(", ", parts);
        }

        private string BuildAoeDetailsText(UnitDefinition def, float power)
        {
            int radius = Mathf.Max(1, def.power.areaOfEffectRadius);
            float percent = def.power.areaOfEffectDamagePercent;
            int splash = Mathf.FloorToInt(power * (percent / 100f));

            var sb = new StringBuilder();
            sb.AppendLine($"{aoeRangeLabel} {radius}");
            for (int tile = 1; tile <= radius; tile++)
            {
                string line = $"{aoeTileLabel} {tile}: {splash} ({percent:0.#}%)";
                if (tile < radius) sb.AppendLine(line); else sb.Append(line);
            }
            return sb.ToString();
        }

        // Per JENIS terrain akhir: Plains (semua base terrain kecuali water) + tiap terrain object (forest, mountains, roads, trench).
        // Tiap baris: nama, jumlah tile yang bisa dilalui kalau HANYA melewati terrain itu (speed / biaya, dibulatkan ke bawah),
        // lalu persentase kecepatan di terrain itu dalam kurung. Water tidak ditampilkan.
        private string BuildSpeedDetailsText(UnitDefinition def, float speed)
        {
            if (database == null) return "(GameDatabase belum di-assign)";

            // Base "plains": base terrain walkable pertama selain water (grass/sand/snow semuanya moveCost 1).
            string plainsId = null;
            float plainsCost = 1f;
            if (database.terrainTypes != null)
            {
                foreach (TerrainTypeDefinition t in database.terrainTypes)
                {
                    if (t == null || string.IsNullOrEmpty(t.id) || !t.walkable || t.id == "water") continue;
                    plainsId = t.id;
                    plainsCost = t.moveCost > 0f ? t.moveCost : 1f;
                    break;
                }
            }

            var sb = new StringBuilder();
            AppendSpeedLine(sb, "Plains", true, plainsCost, plainsCost, speed, def.HasFixedStepCost);

            if (database.terrainObjects != null && plainsId != null)
            {
                var shownCategories = new System.Collections.Generic.HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
                shownCategories.Add("plains"); shownCategories.Add(plainsId); // baris Plains sudah ada di atas
                foreach (TerrainObjectDefinition obj in database.terrainObjects)
                {
                    if (obj == null || string.IsNullOrEmpty(obj.id)) continue;
                    string cat = obj.MainCategory;
                    if (!shownCategories.Add(cat)) continue; // 1 baris per kategori utama (object lain di kategori yang sama dilewati)
                    if (string.Equals(TerrainDisplayName(cat), "Plains", System.StringComparison.OrdinalIgnoreCase)) continue; // object yang efektif = plains: jangan dobel
                    TerrainMovementResult r = database.ResolveMovement(plainsId, obj.id, def.category);
                    AppendSpeedLine(sb, TerrainDisplayName(cat), r.canEnter, r.moveCost, plainsCost, speed, def.HasFixedStepCost);
                }
            }
            return sb.ToString().TrimEnd();
        }

        private static string TerrainDisplayName(string id)
        {
            switch (id)
            {
                case "forest": return "Forest";
                case "mountain": return "Mountains";
                case "road": return "Roads";
                case "trench": return "Trench";
                default: return char.ToUpper(id[0]) + id.Substring(1);
            }
        }

        private void AppendSpeedLine(StringBuilder sb, string name, bool canEnter, float cost, float plainsCost, float speed, bool fixedStep)
        {
            if (!canEnter || cost <= 0f)
            {
                sb.AppendLine($"{name}: {impassableLabel}");
                return;
            }
            if (fixedStep)
            {
                sb.AppendLine($"{name}: 1 {tilesLabel} (100%)"); // towed artillery: selalu 1
                return;
            }
            int tiles = Mathf.FloorToInt(speed / cost + 0.0001f);
            float percent = 100f * plainsCost / cost;
            sb.AppendLine($"{name}: {tiles} {tilesLabel} ({percent:0}%)");
        }

        private string BuildCapacityDetailsText(UnitDefinition def) => BuildCargoText(def.cargoRule);

        private string BuildCargoText(CargoRule rule)
        {
            var sb = new StringBuilder();
            sb.AppendLine(canOnlyCarryLabel);
            switch (rule)
            {
                case CargoRule.InfantryOnly: sb.Append(UnitIconUtility.GetCategoryLabel(TargetClass.Infantry)); break;
                case CargoRule.InfantryAndTransportable:
                    sb.AppendLine(UnitIconUtility.GetCategoryLabel(TargetClass.Infantry));
                    sb.Append("Transportable");
                    break;
                default: sb.Append("All ground units"); break;
            }
            return sb.ToString();
        }

        private string BuildTagsText(UnitDefinition def)
        {
            var lines = new List<string>();
            if (def.uniqueUnit) lines.Add("Unique unit (1 per player)");
            if (def.supplyTurns > 0) lines.Add("Boosts production (" + def.supplyTurns + (def.supplyTurns == 1 ? " turn)" : " turns)"));
            if (def.canCaptureBuildings) lines.Add("Can capture buildings");
            if (def.transportable) lines.Add("Transportable");
            if (def.movementUsesAction) lines.Add("Movement uses action");
            if (def.firstStrike) lines.Add("First strike");
            if (def.noCounterAttack) lines.Add("No counter attack");
            if (def.cannotBeCountered) lines.Add("Cannot be countered");
            if (def.isStealthUnit) lines.Add("Stealth unit");
            if (def.canInspectContents) lines.Add("Lurks carriers");
            if (def.detectsStealthUnits) lines.Add("Detects stealth units");
            if (def.garrisonCapacity > 0)
            {
                lines.Add(def.allowAttackFromInside ? "Attack from inside" : "No attack from inside");
            }

            return string.Join(", ", lines); // 1 baris penuh dipisah koma
        }

        // Efek yang DITERAPKAN unit ini: dari senjata (appliedEffects) dan aura (activeEffects).
        // Format tiap efek: "Nama - Weapon - N giliran" / "Nama - Aura - N tile", lalu efeknya ke target, lalu kategori target.
        private bool HasAppliedEffects(UnitDefinition def)
        {
            bool weapon = def.power.weapon != null && def.power.weapon.appliedEffects != null && def.power.weapon.appliedEffects.Count > 0;
            bool aura = def.activeEffects != null && def.activeEffects.Count > 0;
            return weapon || aura;
        }

        private string BuildActiveEffectsText(UnitDefinition def)
        {
            var sb = new StringBuilder();

            if (def.power.weapon != null && def.power.weapon.appliedEffects != null)
            {
                foreach (StatusEffectData effect in def.power.weapon.appliedEffects)
                {
                    if (effect == null) continue;
                    string name = !string.IsNullOrEmpty(effect.displayName) ? effect.displayName : effect.id;
                    sb.AppendLine($"{name} {weaponLabel} ({Mathf.Max(1, effect.durationTurns)} {turnsLabel}):");
                    sb.AppendLine($"{appliesLabel} {effect.BuildSummary()} {onLabel} {FormatClasses(effect.affectedClasses)}");
                }
            }

            if (def.activeEffects != null)
            {
                foreach (AuraEffect aura in def.activeEffects)
                {
                    if (aura == null) continue;
                    sb.AppendLine($"{aura.effectName} {auraLabel} ({aura.radius} {auraRangeLabel}):");
                    sb.AppendLine($"{appliesLabel} {aura.BuildSummary()} {onLabel} {FormatClasses(aura.affectedClasses)}");
                }
            }
            return sb.ToString().TrimEnd();
        }

        private string FormatClasses(List<TargetClass> classes)
        {
            if (classes == null || classes.Count == 0) return allTargetsLabel;
            var names = new List<string>();
            foreach (TargetClass c in classes) names.Add(UnitIconUtility.GetCategoryLabel(c));
            return string.Join(", ", names);
        }

        // 3 kolom, 1 baris per bonus: persentase (+xxx%), jumlah tambahan damage, kategori yang terkena.
        // 3 kolom, 1 baris per PERSENTASE: bonus dengan persentase sama digabung (kategorinya dipisah koma).
        private void FillBonusColumns(PowerProfile profile, float power)
        {
            var percents = new List<float>();
            var categories = new Dictionary<float, List<string>>();
            foreach (TargetBonusEntry entry in profile.weapon.bonuses)
            {
                if (entry == null) continue;
                if (!categories.TryGetValue(entry.bonusPercent, out var list))
                {
                    categories[entry.bonusPercent] = list = new List<string>();
                    percents.Add(entry.bonusPercent);
                }
                list.Add(UnitIconUtility.GetCategoryLabel(entry.targetClass));
            }

            var pct = new StringBuilder();
            var amt = new StringBuilder();
            var cat = new StringBuilder();
            for (int i = 0; i < percents.Count; i++)
            {
                if (i > 0) { pct.Append('\n'); amt.Append('\n'); cat.Append('\n'); }
                float p = percents[i];
                int amount = Mathf.RoundToInt(power * (p / 100f));
                pct.Append($"+{p:0.#}%");
                amt.Append($"+{amount}");
                cat.Append(string.Join(", ", categories[p]));
            }
            if (bonusPercentText != null) bonusPercentText.text = pct.ToString();
            if (bonusAmountText != null) bonusAmountText.text = amt.ToString();
            if (bonusCategoryText != null) bonusCategoryText.text = cat.ToString();
        }

        /// <summary>Ubah nama enum PascalCase (misal "TankMedium") jadi lebih enak dibaca ("Tank Medium").</summary>
        private static string FormatEnumLabel(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return raw;

            var sb = new StringBuilder();
            for (int i = 0; i < raw.Length; i++)
            {
                if (i > 0 && char.IsUpper(raw[i])) sb.Append(' ');
                sb.Append(raw[i]);
            }
            return sb.ToString();
        }
    }
}