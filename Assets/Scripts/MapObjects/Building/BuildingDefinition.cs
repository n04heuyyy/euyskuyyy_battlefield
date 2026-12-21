// BuildingDefinition.cs
// Letakkan di: Assets/Scripts/Map/BuildingDefinition.cs (folder mana pun di luar "Editor")

using System.Collections.Generic;
using UnityEngine;

namespace Game.Map
{
    [CreateAssetMenu(fileName = "Building_", menuName = "Map/Building Definition")]
    public class BuildingDefinition : ScriptableObject
    {
        [Tooltip("ID unik, harus sama persis dengan \"type\" pada object Buildings di Tiled / file map JSON.")]
        public string id;

        [Tooltip("Nama yang ditampilkan di UI. Kosong = pakai id.")]
        public string displayName;
        public string GetDisplayName() => !string.IsNullOrWhiteSpace(displayName) ? displayName : id;

        [Tooltip("Varian sprite per pemilik/tim. Index array = nilai \"owner\" (0, 1, 2, ...).")]
        public Sprite[] teamSprites;
        [Tooltip("Opsional: varian sprite per pemilik saat unit ini ADA ISINYA (garrison/muatan). Kosong = sprite biasa dipakai terus.")]
        public Sprite[] teamSpritesLoaded;

        [Tooltip("Kelas target untuk keperluan bonus damage senjata (lihat WeaponDefinition). Building biasa -> Building; bangunan besar/penting -> MegaBuilding.")]
        public TargetClass targetClass = TargetClass.Building;

        public int maxHp = 20;

        [Tooltip("Opsional: suara saat bangunan ini dipilih (kosong = default bangunan di GameAudioSettings).")]
        public AudioClip selectSound;

        [Header("Konstruksi")]
        [Tooltip("Jumlah AKSI yang dibutuhkan untuk membangun ini dengan unit builder biasa (riflemen), termasuk 1 aksi untuk memulai. Diisi manual: = 1 + ceil((maxHp - 1) / (daya buat riflemen x constructAffinity/100)). Contoh: HP 60, affinity 400%, daya buat 5 -> 1 + 3 = 4. Nilai <= 1 = langsung jadi saat diletakkan (tanpa tahap konstruksi).")]
        public int cost = 1;

        [Tooltip("Construct affinity: HP yang didapat per aksi membangun = daya buat unit (repairPower) x persen ini. Bangunan yang sedang dibangun juga menerima damage sebesar persen ini / 100 kali lebih banyak (setelah armor). 100 = normal.")]
        public float constructAffinityPercent = 100f;

        [Tooltip("Mend affinity: efektivitas bangunan ini menerima PERBAIKAN (setelah selesai dibangun). HP pulih = daya buat unit x persen ini.")]
        public float mendAffinityPercent = 100f;

        [Header("Pemulihan unit di dalam (garrison)")]
        [Tooltip("HP yang disembuhkan per giliran pemilik untuk unit NON-kendaraan (infanteri dll) di dalam bangunan ini. Dikali mend affinity unit. 0 = tidak ada.")]
        public int healRate = 0;
        [Tooltip("HP yang diperbaiki per giliran pemilik untuk unit KENDARAAN (tank, artileri, dll) di dalam bangunan ini. Dikali mend affinity unit. 0 = tidak ada.")]
        public int mendRate = 0;

        [Tooltip("Opsional: sprite per pemilik saat bangunan masih DALAM konstruksi. Kosong = sprite biasa dibuat agak transparan.")]
        public Sprite[] teamSpritesUnderConstruction;

        [Header("Serangan & Pandangan (bangunan tertentu bisa menyerang)")]
        [Tooltip("Damage dasar 0 = bangunan ini tidak menyerang. Pengisian sama seperti unit.")]
        public PowerProfile power = new PowerProfile { damagePerHit = 0 };
        public int visionRange = 1;
        public bool CanAttack => power != null && power.damagePerHit > 0;

        [Tooltip("Hanya untuk targetClass Building: true = dihitung sebagai pabrik (pembuat unit) dan kena batas jumlah building. Isi false untuk bangunan non-pabrik. TC (TownCenter) dan MegaBuilding punya batasnya sendiri.")]
        public bool countsTowardBuildingLimit = true;

        [Tooltip("Cek kalah: pemain kalah kalau kehilangan SEMUA unit dan SEMUA bangunan penting. Hilangkan centang untuk bangunan yang tidak perlu dipertahankan (tembok, dekorasi, dll). Ranjau selalu tidak dihitung.")]
        public bool countsForSurvival = true;
        /// <summary>Bangunan ini ikut menentukan kalah/menang (selesai dibangun, bukan ranjau).</summary>
        public bool IsSurvivalCritical => countsForSurvival && !isMine;

        [Header("Secondary Category")]
        [Tooltip("Centang kalau bangunan punya kategori kedua. Contoh: Fixed Artillery -> targetClass Building + secondary FixedArtillery (kategori khusus artileri tetap, tanpa parent).")]
        public bool useSecondaryTargetClass = false;
        [Tooltip("Isi dengan nilai leaf (bukan parent).")]
        public TargetClass secondaryTargetClass = TargetClass.FixedArtillery;
        public TargetClass? GetSecondaryTargetClass() => useSecondaryTargetClass ? secondaryTargetClass : (TargetClass?)null;

        [Header("Jembatan (bridge)")]
        [Tooltip("True = jembatan: hanya bisa dibangun di tile AIR (TerrainTypeDefinition.isWater), bisa ditempati dan dilewati semua unit (termasuk musuh) seperti terrain, TAPI bisa dihancurkan oleh serangan biasa. Isi garrisonCapacity = 0 dan countsTowardBuildingLimit = false.")]
        public bool isBridge = false;
        /// <summary>Unit boleh menempati/melewati sel bangunan ini (ranjau atau jembatan) - SEMUA unit.</summary>
        public bool IsWalkable => isMine || isBridge;

        [Header("Teknologi (syarat & upgrade) - ditampilkan di full info panel seperti unit")]
        [Tooltip("Teknologi yang harus sudah dimiliki pemain untuk membangun bangunan ini.")]
        public List<TechnologyDefinition> requiredTechnologies = new List<TechnologyDefinition>();
        [Tooltip("Teknologi upgrade yang mempengaruhi bangunan ini (hanya tampilan \"Upgrade to\").")]
        public List<TechnologyDefinition> upgradeTo = new List<TechnologyDefinition>();

        [Header("Terrain clearing (pembersih terrain object)")]
        [Tooltip("True = bangunan ini dibangun DI ATAS terrain object (hutan, dll). Begitu selesai dibangun, bangunan dan terrain object di selnya sama-sama hilang (vanishing saat jadi, tanpa durasi).")]
        public bool clearsTerrainObject = false;

        [Header("Konstruksi terrain object (road, trench, ...)")]
        [Tooltip("Isi dengan terrain object (mis. Road, Trench) kalau bangunan ini adalah TAHAP PEMBANGUNAN-nya: selama dibangun ia bangunan biasa (HP mulai 1, ada stat/armor, memblokir jalan, bisa diserang, ada progress bar). Begitu HP penuh, bangunan lenyap dan berganti menjadi terrain object itu (netral). Isi cost, maxHp, constructAffinityPercent, teamSpritesUnderConstruction seperti bangunan lain; countsTowardBuildingLimit & countsForSurvival = false; garrisonCapacity = 0; daftarkan di GameDatabase.buildings. Terrain object-nya perlu buildable = true agar otomatis muncul di panel builder.")]
        public TerrainObjectDefinition becomesTerrainObject;

        [Tooltip("Khusus jembatan: pengali ukuran terhadap 1 sel (1.0 = pas). Isi sedikit di atas 1 (mis. 1.03) untuk menutup celah antar jembatan.")]
        public float bridgeOverscan = 1.03f;

        [Header("Hedgehog (penghalang anti-kendaraan)")]
        [Tooltip("True = hanya INFANTERI yang bisa menempati/melewati sel bangunan ini (unit lain terhalang). Dibangun di darat (bukan air). Isi garrisonCapacity = 0 dan countsTowardBuildingLimit = false.")]
        public bool infantryOnlyPassable = false;
        /// <summary>Bisa ditempati/dilewati unit berkategori ini? (ranjau, jembatan: semua; hedgehog: infanteri saja).</summary>
        public bool IsWalkableFor(UnitCategory category) => IsWalkable || (infantryOnlyPassable && category == UnitCategory.Infantry);

        [Header("Capture (rebut bangunan)")]
        [Tooltip("True = bangunan ini bisa direbut musuh oleh unit bertag Can Capture Buildings (jembatan selalu bisa direbut). Bangunan tanpa centang ini tidak bisa direbut.")]
        public bool canBeCaptured = false;
        public bool IsCapturable => canBeCaptured || isBridge;

        private PowerProfile _minePower;
        /// <summary>Profil power ranjau untuk tampilan info (damage ledakan = mineDamage, tipe = mineDamageType).</summary>
        public PowerProfile GetMinePowerProfile()
        {
            if (_minePower == null || _minePower.weapon == null || _minePower.weapon.damageType != mineDamageType)
            {
                var w = ScriptableObject.CreateInstance<WeaponDefinition>();
                w.damageType = mineDamageType;
                _minePower = new PowerProfile { damagePerHit = mineDamage, attackCount = 1, weapon = w };
            }
            _minePower.damagePerHit = mineDamage;
            return _minePower;
        }

        [Tooltip("True = building ini bisa memproduksi unit (punya 2 kotak produksi).")]
        public bool canProduceUnits = false;
        [Tooltip("Daftar unit yang BOLEH diproduksi di bangunan ini (mis. Tank Factory: semua tank). Kalau DIISI, hanya unit ini (+ unit yang menyebut bangunan ini di builderBuildingIds) yang muncul. Kosong = pakai aturan lama (builderBuildingIds di tiap unit; unit tanpa builderBuildingIds bisa dibuat di mana saja).")]
        public List<UnitDefinition> producibleUnits = new List<UnitDefinition>();

        [Tooltip("Berapa banyak unit yang bisa digarnisun di dalam building ini (0 = tidak bisa digarnisun sama sekali).")]
        public int garrisonCapacity = 1;

        [Tooltip("Kalau true DAN garrisonCapacity > 0, unit yang digarnisun DI DALAM building ini boleh menyerang dari dalam.")]
        public bool allowAttackFromInside = false;

        [Tooltip("Jenis unit yang boleh masuk ke bangunan ini (berlaku kalau garrisonCapacity > 0). Default semua unit darat; Bunker: Infantry And Transportable; Fixed Artillery: Infantry Only.")]
        public CargoRule cargoRule = CargoRule.AllGroundUnits;

        public ArmorProfile armor = new ArmorProfile();

        [Header("Ranjau (mine)")]
        [Tooltip("True = bangunan ini ranjau: bisa dilewati semua unit; unit musuh yang melangkah di atasnya berhenti di sel itu, terkena damage, ranjau hilang, sisa gerakan masih bisa dipakai. Isi garrisonCapacity = 0 dan countsTowardBuildingLimit = false.")]
        public bool isMine = false;
        [Tooltip("Damage ranjau ke unit yang menginjaknya (dikurangi armor sesuai mineDamageType, minimal 1).")]
        public int mineDamage = 10;
        public DamageType mineDamageType = DamageType.Explosive;

        [Header("Efek kena ranjau (diputar di sel ranjau saat meledak; ranjau yang masih dibangun tidak)")]
        [Tooltip("Sprite efek ledakan (1 = diam lalu memudar, lebih dari 1 = animasi). Kosong = tidak ada sprite.")]
        public Sprite[] mineHitFrames;
        [Min(1f)] public float mineHitFps = 14f;
        [Tooltip("Ukuran sisi terpanjang efek dalam satuan sel.")]
        [Min(0f)] public float mineHitSize = 0.8f;
        [Tooltip("SEMENTARA: pakai efek kena hasil render kode menggantikan Mine Hit Frames (selagi sprite belum siap).")]
        public bool mineUseRenderedHit = false;
        public Color mineRenderedHitColor = new Color(1f, 0.65f, 0.15f, 1f);
        [Min(0.05f)] public float mineRenderedHitSeconds = 0.35f;
        [Tooltip("Tersembunyi dari musuh kecuali ada unit musuh dengan centang Detects Stealth Units dalam jarak pandangnya.")]
        public bool hiddenFromEnemies = true;
        [Tooltip("Saat bangunan menyerang, sprite ikut menghadap target (kiri/kanan). Default mati = hadap tidak pernah berubah.")]
        public bool faceTargetOnAttack;

        /// <summary>Grup database untuk filter - diturunkan dari targetClass (selalu Buildings untuk Building/MegaBuilding/TownCenter).</summary>
        public UnitGroup GetGroup() => UnitGroups.FromTargetClass(targetClass);

        /// <summary>TC (kota): tidak bisa diserang langsung, jumlahnya menentukan batas building & mega building.</summary>
        [Header("Balasan serangan")]
        [Tooltip("Kalau true, bangunan ini membalas unit yang menyerangnya dari jarak dekat (bersebelahan) memakai power-nya sendiri (perlu power > 0). Default false; ranjau tidak pernah membalas.")]
        public bool canCounterAttack = false;

        public bool IsTownCenter => targetClass == TargetClass.TownCenter;

        /// <summary>Sprite saat ada isinya; null kalau tidak diisi (pemanggil memakai sprite biasa).</summary>
        public Sprite GetLoadedSpriteForOwner(int owner)
        {
            owner = GameSession.ColorOf(owner); // warna pilihan pemain di menu
            if (teamSpritesLoaded == null || teamSpritesLoaded.Length == 0) return null;
            return teamSpritesLoaded[Mathf.Clamp(owner, 0, teamSpritesLoaded.Length - 1)];
        }

        public Sprite GetConstructionSpriteForOwner(int owner)
        {
            owner = GameSession.ColorOf(owner); // warna pilihan pemain di menu
            if (teamSpritesUnderConstruction == null || teamSpritesUnderConstruction.Length == 0) return null;
            return teamSpritesUnderConstruction[Mathf.Clamp(owner, 0, teamSpritesUnderConstruction.Length - 1)];
        }

        /// <summary>HP yang didapat bangunan per aksi membangun oleh unit dengan daya buat ini.</summary>
        public int GetConstructGain(float builderPower) => Mathf.Max(1, Mathf.RoundToInt(builderPower * constructAffinityPercent / 100f));

        /// <summary>Jumlah aksi total (1 memulai + aksi membangun) bagi unit dengan daya buat ini. -1 = unit tidak bisa membangun.</summary>
        public int GetActionsNeeded(float builderPower)
        {
            if (builderPower <= 0f) return -1;
            if (cost <= 1) return 1;
            int gain = GetConstructGain(builderPower);
            return 1 + Mathf.CeilToInt(Mathf.Max(0, maxHp - 1) / (float)gain);
        }

        public int GetActionsNeeded(UnitDefinition builder) => builder != null ? GetActionsNeeded(builder.repairPower) : -1;

        public Sprite GetSpriteForOwner(int owner)
        {
            owner = GameSession.ColorOf(owner); // warna pilihan pemain di menu
            if (teamSprites == null || teamSprites.Length == 0)
            {
                Debug.LogWarning($"[BuildingDefinition] \"{id}\" belum punya sprite sama sekali.");
                return null;
            }
            if (owner >= teamSprites.Length && owner == GameSession.NeutralColorIndex) return teamSprites[teamSprites.Length - 1];
            if (owner < 0 || owner >= teamSprites.Length)
            {
                Debug.LogWarning($"[BuildingDefinition] Building \"{id}\" tidak punya varian sprite untuk owner {owner}, memakai index 0.");
                return teamSprites[0];
            }
            return teamSprites[owner];
        }
    }
}