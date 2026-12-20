// UnitDefinition.cs
// Letakkan di: Assets/Scripts/Map/UnitDefinition.cs (folder mana pun di luar "Editor")
//
// PERINGATAN BREAKING CHANGE dari versi sebelumnya:
//  - "weightClass" (UnitWeightClass) DIHAPUS, digantikan "targetClass" (TargetClass) - lihat
//    TargetClass.cs. ISI DENGAN NILAI LEAF (Infantry/VehicleLight/VehicleHeavy/VehicleNoncombat/
//    TankLight/TankMedium/TankHeavy/Building/MegaBuilding), JANGAN pakai Vehicle/Tank langsung
//    (dua itu kategori parent, cuma dipakai sebagai key fallback di WeaponDefinition).
//  - Sempat ada revisi "weapons" (List<PowerProfile>) untuk mendukung tank ber-senjata ganda -
//    ini DIBATALKAN. "Antitank" ternyata cuma TAG peran (UnitDefinition.roleTags -> UnitRoleTag.AntiTank),
//    bukan senjata kedua - jadi kembali ke SATU "power" (PowerProfile) per unit seperti semula.
//    Kalau nanti ada unit dengan special ability berupa senjata lain di luar senjata utamanya,
//    itu ditangani terpisah (field baru, misal "specialWeapon") saat fiturnya benar-benar dipakai
//    - belum diimplementasikan sekarang karena belum ada tank yang butuh ini.
//
// CONTOH TANK (kategori terrain diturunkan otomatis dari targetClass; targetClass juga menentukan
// kena-bonus-damage):
//  - Tank_Light_1  : targetClass = TankLight,  power.weapon = Autocannon (tank ringan "biasa")
//  - Tank_Light_2  : targetClass = TankLight,  power.weapon = L Antitank (tank ringan varian
//                    antitank - targetClass-nya TETAP TankLight, sama seperti tank ringan
//                    lainnya saat DISERANG; bedanya cuma senjata yang dipakai untuk MENYERANG)
// Boleh ada banyak UnitDefinition dengan targetClass yang sama (misal beberapa varian tank
// ringan/medium dengan stat & senjata berbeda-beda) - tidak ada batasan jumlah per targetClass.

using System.Collections.Generic;
using UnityEngine;

namespace Game.Map
{
    [CreateAssetMenu(fileName = "Unit_", menuName = "Map/Unit Definition")]
    public class UnitDefinition : ScriptableObject
    {
        [Tooltip("ID unik, harus sama persis dengan \"type\" pada object Units di Tiled / file map JSON.")]
        public string id;

        [Tooltip("Nama yang DITAMPILKAN di UI (info panel, dll). BEDA dengan \"id\" di atas - id itu untuk pencocokan data/map dan boleh berupa kode teknis (misal \"tank_medium_1\"), sedangkan displayName ini nama yang enak dibaca pemain (misal \"T-34-85\"). Kalau dikosongkan, UI akan fallback memakai id.")]
        public string displayName;

        [Tooltip("Varian sprite per pemilik/tim. Index array = nilai \"owner\" (0, 1, 2, ...).")]
        public Sprite[] teamSprites;
        [Tooltip("Opsional: varian sprite per pemilik saat unit ini ADA ISINYA (garrison/muatan). Kosong = sprite biasa dipakai terus.")]
        public Sprite[] teamSpritesLoaded;

        [Header("Klasifikasi")]
        [Tooltip("Kelas target untuk keperluan bonus damage senjata (lihat WeaponDefinition & TargetClass.cs). WAJIB isi nilai leaf, bukan Vehicle/Tank (parent). Ini SATU-SATUNYA kategori unit: bonus damage, icon kategori, dan aturan terrain semuanya diturunkan dari sini. Peran seperti Anti Tank ditandai lewat roleTags, bukan lewat targetClass.")]
        public TargetClass targetClass = TargetClass.Infantry;

        /// <summary>
        /// Kategori untuk aturan lintasan terrain (TerrainObjectDefinition/GameDatabase.ResolveMovement),
        /// DITURUNKAN dari targetClass - bukan field lagi: Infantry -> Infantry, selain itu -> Vehicle.
        /// </summary>
        public UnitCategory category => targetClass == TargetClass.Infantry ? UnitCategory.Infantry : UnitCategory.Vehicle;

        [Header("Ekonomi")]
        [Tooltip("Jumlah giliran yang dibutuhkan pabrik untuk menyelesaikan unit ini.")]
        public int cost = 1;

        [Header("Stat Dasar")]
        public int maxHp = 10;

        [Tooltip("Jarak pandang unit dalam jumlah sel (dipakai untuk fog of war - area dalam jarak ini terlihat penuh, di luar itu digelapkan tapi terrain-nya tetap terlihat kalau sudah pernah terjelajah).")]
        public int visionRange = 3;

        [Tooltip("Persentase HP yang dipulihkan per titik perbaikan saat direpair unit/bangunan lain (100 = normal, 50 = separuh efektif, dst).")]
        [Range(0f, 200f)]
        public float mendAffinityPercent = 100f;

        [Header("Pergerakan (Speed)")]
        [Tooltip("Total 'speed budget' unit per giliran. Terpakai sesuai biaya terrain yang dilewati - lihat MovementRangeCalculator untuk rumus lengkapnya.")]
        public float speed = 4f;

        [Header("Serangan")]
        [Tooltip("Senjata unit ini. Isi power.weapon dengan salah satu asset WeaponDefinition (Machinegun/Autocannon/L-M-H Main Gun/L-H Antitank, dst).")]
        public PowerProfile power = new PowerProfile();

        [Header("Daya Buat (Repair Power)")]
        [Tooltip("Kemampuan unit ini MEMPERBAIKI unit lain, dalam HP per aksi repair (0 = tidak punya kemampuan ini sama sekali - dipakai UI nanti untuk tahu kapan baris ini perlu ditampilkan). BEDA dengan mendAffinityPercent di atas, yang soal seberapa efektif unit ini MENERIMA perbaikan dari unit lain. HP akhir yang dipulihkan ke target = repairPower x (mendAffinityPercent target / 100).")]
        public int repairPower = 0; // = "daya buat": dipakai juga untuk MEMBANGUN bangunan (HP per aksi x construct affinity bangunan)

        [Tooltip("Daya sembuh: kemampuan unit ini MENYEMBUHKAN unit lain, dalam HP per aksi (0 = tidak punya; baris disembunyikan di full info panel).")]
        public int healPower = 0;

        [Tooltip("Construct affinity: seberapa efektif unit ini menerima proses construction (komponen untuk sistem building nanti). 100 = normal; baris hanya tampil kalau bukan 100.")]
        public float constructAffinityPercent = 100f;

        [Header("Audio")]
        [Tooltip("Suara gerak (diputar berulang selama unit berjalan, mis. langkah kaki / mesin).")]
        public AudioClip moveSound;
        [Tooltip("Opsional: suara gerak kedua; salah satu dari dua suara dipilih acak tiap mulai bergerak. Kosong semua = pakai default kelas (GameAudioSettings).")]
        public AudioClip moveSoundAlt;
        [Range(0f, 1f)] public float moveVolume = 0.8f;
        [Tooltip("Opsional: suara saat unit ini dipilih (kosong = default unit di GameAudioSettings).")]
        public AudioClip selectSound;

        [Header("Builder (Diproduksi di Building Mana)")]
        [Tooltip("Daftar id BuildingDefinition yang bisa memproduksi unit ini (biasanya diisi 1-2 entry). KOSONGKAN list ini untuk berarti \"bisa dibuat di building mana saja\" (tidak ada batasan).")]
        public List<string> builderBuildingIds = new List<string>();

        [Header("Teknologi (placeholder - sistem teknologi menyusul)")]
        [Tooltip("Teknologi yang dibutuhkan untuk memproduksi unit ini. Ditampilkan sebagai sprite di full info panel.")]
        public List<TechnologyDefinition> requiredTechnologies = new List<TechnologyDefinition>();
        [Tooltip("Upgrade tujuan unit ini. Ditampilkan sebagai sprite di full info panel.")]
        public List<TechnologyDefinition> upgradeTo = new List<TechnologyDefinition>();

        /// <summary>Unit Engineer = kategori (secondary) TargetClass.Engineer.</summary>
        public bool IsEngineer => targetClass == TargetClass.Engineer || (useSecondaryTargetClass && secondaryTargetClass == TargetClass.Engineer);
        public bool HasRoleTag(UnitRoleTag tag) => roleTags != null && roleTags.Contains(tag);

        [Tooltip("Special ability unit (AbilityDefinition). Maks 4 tampil di bar ability dan panel info lengkap (kotak kuning 2x2).")]
        public List<AbilityDefinition> specialAbilities = new List<AbilityDefinition>();

        [Header("Builder (Unit Ini Membangun Building)")]
        [Tooltip("Building yang bisa dibangun unit ini (kosong = bukan unit builder). Muncul di panel tengah bawah saat unit dipilih; lokasi harus bersebelahan dengan unit.")]
        public List<BuildingDefinition> buildableBuildings = new List<BuildingDefinition>();
        /// <summary>Towed artillery: kecepatan SELALU 1 (biaya langkah tetap 1 di semua terrain yang bisa dilalui; gunung tetap tidak bisa).</summary>
        public bool HasFixedStepCost => targetClass == TargetClass.TowedArtillery;
        public bool IsBuilder => buildableBuildings != null && buildableBuildings.Count > 0;

        /// <summary>Giliran produksi = nilai cost unit ini (cost = jumlah giliran, tidak ada resource).</summary>
        public int productionTurns => Mathf.Max(1, cost);

        [Header("Garrison (Unit Ini Membawa Unit Lain)")]
        [Tooltip("Berapa banyak unit lain yang bisa dibawa/ditampung unit ini (0 = tidak bisa membawa unit lain sama sekali, misal kendaraan transport punya nilai > 0).")]
        public int garrisonCapacity = 0;

        [Tooltip("Kalau true DAN garrisonCapacity > 0, unit yang digarnisun DI DALAM unit ini boleh menyerang dari dalam (misal infanteri menembak dari dalam APC).")]
        public bool allowAttackFromInside = false;

        [Tooltip("Jenis unit yang boleh masuk ke unit ini (berlaku kalau garrisonCapacity > 0). Truck & kendaraan angkut: Infantry And Transportable; medtruck: Infantry Only.")]
        public CargoRule cargoRule = CargoRule.InfantryAndTransportable;

        [Header("Secondary Category")]
        [Tooltip("Centang kalau unit punya kategori kedua. Contoh: Self-Propelled Artillery -> targetClass SelfPropelledArtillery + secondary TankLight/Medium/Heavy, karena kebanyakan senjata memakai bonus kategori Tank untuk unit ini.")]
        public bool useSecondaryTargetClass = false;
        [Tooltip("Isi dengan nilai leaf (bukan parent).")]
        public TargetClass secondaryTargetClass = TargetClass.TankMedium;

        [Header("Tag Non-Kategori")]
        [Tooltip("Tag transportable: unit ini boleh dimasukkan ke transport (mis. transport truck, yang membawa Infantry dan unit transportable). Filter muatan: lihat IsLoadableCargo. Mekanik angkut belum diterapkan - baru data flag-nya.")]
        public bool transportable = false;

        [Tooltip("Tag \"Unique unit (1 per player)\": pemain hanya boleh punya 1 unit ini sekaligus. Selama ada yang hidup tidak bisa diproduksi lagi (daftar unit: \"Already produced\"), dan produksi lain unit ini langsung berhenti begitu jadi. Dipakai General.")]
        public bool uniqueUnit = false;

        [Header("Supply truck")]
        [Tooltip("Supply truck: 0 = bukan. 1 / 3 = jumlah giliran yang dipercepat. Truk yang masuk ke bangunan yang sedang memproduksi unit (bukan supply truck) atau meriset (bukan teknologi industri) akan, di AKHIR giliran, mempercepat produksi sebanyak nilai ini lalu hilang. Tidak dipakai kalau sisa giliran produksi <= nilai ini. Tidak terikat kapasitas/cargo rule garnisun bangunan yang sedang berproduksi.")]
        [Min(0)] public int supplyTurns = 0;

        [Tooltip("Bisa menduduki bangunan netral/milik lawan yang kosong (tidak ada isinya) untuk mengambil alih kepemilikannya.")]
        public bool canCaptureBuildings = false;

        [Tooltip("Kalau true, BERGERAK juga memakai 1 dari actionsRemaining unit ini (jatah yang sama dipakai untuk menyerang). Kalau false (default), gerak dan serang punya jatah terpisah seperti sistem saat ini.")]
        public bool movementUsesAction = false;

        [Tooltip("Serangan pertama: unit ini SELALU menyerang duluan dalam sebuah pertarungan (baik sebagai penyerang maupun yang diserang), KECUALI lawannya juga punya tag ini (dalam hal itu urutan normal berlaku). Penyerang yang punya tag ini memang selalu menyerang duluan; yang diserang membalas lebih dulu sebelum damage mendarat, meski serangan itu akan membunuhnya (kalau balasan membunuh penyerang, serangannya batal). Diterapkan di CombatExecutor.")]
        public bool firstStrike = false;

        [Tooltip("Tag \"tidak ada balasan serangan\": kalau true, unit ini TIDAK PERNAH membalas saat diserang (misal truk/jeep tak bersenjata, atau unit yang memang tidak boleh membalas).")]
        public bool noCounterAttack = false;

        [Tooltip("Tag \"tidak bisa dibalas\": kalau true, serangan unit ini TIDAK PERNAH dibalas oleh target-nya (misal artileri jarak jauh atau pesawat).")]
        public bool cannotBeCountered = false;

        [Tooltip("Unit pengintai: tersembunyi dari pandangan unit lawan di kejauhan, hanya terlihat kalau lawan berada BERDEKATAN. Logika visibility/fog of war belum diterapkan - ini baru data flag-nya.")]
        public bool isStealthUnit = false;

        [Tooltip("Bisa melihat unit pengintai (isStealthUnit) milik lawan selama masih dalam jarak visionRange unit ini (unit pengintai lawan di luar jarak itu tetap tidak terlihat kecuali ada unit lain yang berdekatan).")]
        public bool detectsStealthUnits = false;

        [Tooltip("Spy: bisa MELIHAT isi bangunan/unit berisi (garrison/muatan) yang berdekatan (biasanya hanya milik sendiri). Mekanik baru ada bersama sistem garrison - ini baru data flag-nya.")]
        public bool canInspectContents = false;

        // (Sabotase produksi sekarang special ability: AbilityKind.SabotageProduction.)

        [Header("Active Effects (Aura, dll)")]
        [Tooltip("Daftar efek aktif/aura yang dipancarkan unit ini ke sekitarnya. Murni data deskriptif untuk ditampilkan di UI dulu - mekanisme penerapan efeknya ke unit lain menyusul nanti.")]
        public List<AuraEffect> activeEffects = new List<AuraEffect>();

        [Header("Tag Peran (icon di info panel)")]
        [Tooltip("Tag peran manual (Anti Infantry, Anti Air, ...). Anti Tank juga diisi di sini (satu-satunya sumber icon tag peran di info panel; tidak lagi diturunkan dari senjata).")]
        public List<UnitRoleTag> roleTags = new List<UnitRoleTag>();

        [Header("Pertahanan")]
        public ArmorProfile armor = new ArmorProfile();

        /// <summary>Sprite saat ada isinya; null kalau tidak diisi (pemanggil memakai sprite biasa).</summary>
        public Sprite GetLoadedSpriteForOwner(int owner)
        {
            owner = GameSession.ColorOf(owner); // warna pilihan pemain di menu
            if (teamSpritesLoaded == null || teamSpritesLoaded.Length == 0) return null;
            return teamSpritesLoaded[Mathf.Clamp(owner, 0, teamSpritesLoaded.Length - 1)];
        }

        public Sprite GetSpriteForOwner(int owner)
        {
            owner = GameSession.ColorOf(owner); // warna pilihan pemain di menu
            if (teamSprites == null || teamSprites.Length == 0)
            {
                Debug.LogWarning($"[UnitDefinition] \"{id}\" belum punya sprite sama sekali.");
                return null;
            }
            if (owner >= teamSprites.Length && owner == GameSession.NeutralColorIndex) return teamSprites[teamSprites.Length - 1];
            if (owner < 0 || owner >= teamSprites.Length)
            {
                Debug.LogWarning($"[UnitDefinition] Unit \"{id}\" tidak punya varian sprite untuk owner {owner}, memakai index 0.");
                return teamSprites[0];
            }
            return teamSprites[owner];
        }

        /// <summary>Grup database (Infantry/Tanks/AA & Artillery/Buildings/Others) untuk filter - diturunkan dari targetClass.</summary>
        public UnitGroup GetGroup() => UnitGroups.FromTargetClass(targetClass);

        /// <summary>Kategori kedua unit ini (null kalau tidak dipakai).</summary>
        public TargetClass? GetSecondaryTargetClass() => useSecondaryTargetClass ? secondaryTargetClass : (TargetClass?)null;

        /// <summary>Boleh dimasukkan ke transport: Infantry atau unit bertag transportable.</summary>
        public bool IsLoadableCargo => CargoRules.IsInfantry(this) || transportable;

        /// <summary>Semua tag peran unit ini untuk UI: dari roleTags di UnitDefinition ini (tanpa duplikat).</summary>
        public List<UnitRoleTag> GetRoleTags()
        {
            var result = new List<UnitRoleTag>();
            if (roleTags != null)
            {
                foreach (UnitRoleTag t in roleTags)
                    if (!result.Contains(t)) result.Add(t);
            }
            return result;
        }

        /// <summary>Nama untuk ditampilkan di UI: displayName kalau sudah diisi, fallback ke id kalau kosong.</summary>
        public string GetDisplayName() => !string.IsNullOrWhiteSpace(displayName) ? displayName : id;
    }
}