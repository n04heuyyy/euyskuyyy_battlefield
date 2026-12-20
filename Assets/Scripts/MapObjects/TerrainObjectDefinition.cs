// TerrainObjectDefinition.cs
// Letakkan di: Assets/Scripts/Map/TerrainObjectDefinition.cs (folder mana pun di luar "Editor")
//
// CONTOH PENGISIAN (base terrain grass/sand/snow diasumsikan TerrainTypeDefinition.moveCost = 1,
// yaitu "plains" 100% speed - lihat MovementRangeCalculator untuk rumus lengkapnya):
//
// Forest (hutan): defaultPassability = AllowAll, defaultMoveCostMultiplier = 2 (setara 50%
//   speed - 2x lebih lambat), defaultArmorModifier = +1, defaultVisionModifier = -1. Kalau
//   sebagian kategori unit mau beda kecepatannya, tambah entry di categoryModifiers (INGAT:
//   entry itu tidak mewarisi nilai default, isi armor/vision-nya manual juga kalau mau sama).
//
// Mountain (gunung): defaultPassability = BlockAll (semua diblokir secara default), lalu
//   tambah 1 entry di categoryModifiers untuk Infantry: canEnter=true, moveCostMultiplier=1.5
//   (satu-satunya kategori yang bisa lewat gunung).
//
// Trench (parit): defaultPassability = AllowAll, defaultMoveCostMultiplier = 2 (setara 50%
//   speed, sama seperti forest), tapi biasanya defaultArmorModifier diisi positif (bonus
//   bertahan di parit) tanpa penalti vision.
//
// Road (jalan): defaultPassability = AllowAll, defaultMoveCostMultiplier = 0.8 (setara 125%
//   speed - lebih cepat), restrictBuildableTypes = false (biarkan default) supaya tetap bisa
//   membangun apa saja di atasnya; buildable = true supaya object ini sendiri bisa dibangun
//   pemain lewat gameplay (bukan cuma lewat editor map). Trench pun buildable = true.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Map
{
    /// <summary>
    /// Aturan lintasan/efek untuk satu kategori unit terhadap sebuah terrain object.
    /// PENTING: kalau sebuah kategori didaftarkan di sini, SELURUH field (canEnter,
    /// moveCostMultiplier, armorModifier, visionModifier) dipakai apa adanya dan TIDAK otomatis
    /// mewarisi nilai default* milik TerrainObjectDefinition - isi semua field secara sadar.
    /// </summary>
    [Serializable]
    public class UnitCategoryModifier
    {
        public UnitCategory category;

        [Tooltip("Kalau false, kategori unit ini sama sekali tidak bisa memasuki sel dengan object ini.")]
        public bool canEnter = true;

        [Tooltip("Dikalikan ke moveCost base terrain di bawahnya. 1 = normal, 2 = dua kali lebih lambat, dst.")]
        public float moveCostMultiplier = 1f;

        [Tooltip("Ditambahkan ke armor NORMAL (vs bullet) unit selama unit berada di sel ini (boleh negatif).")]
        public int armorModifier = 0;

        [Tooltip("Ditambahkan ke armor EXPLOSIVE unit selama unit berada di sel ini (boleh negatif).")]
        public int armorExplosiveModifier = 0;

        [Tooltip("Ditambahkan ke sight range unit selama unit berada di sel ini (biasanya negatif untuk mengurangi penglihatan).")]
        public int visionModifier = 0;
    }

    public enum DefaultPassability { AllowAll, BlockAll }

    [CreateAssetMenu(fileName = "TerrainObject_", menuName = "Map/Terrain Object Definition")]
    public class TerrainObjectDefinition : ScriptableObject
    {
        [Tooltip("ID unik, harus sama persis dengan id di file map JSON / custom property tile di Tiled. Contoh: \"forest\", \"mountain\", \"road\", \"trench\".")]
        public string id;

        [Tooltip("Kategori utama (mis. \"forest\", \"mountain\", \"road\", \"plains\"). Beberapa object dengan sprite berbeda boleh punya id sendiri-sendiri tapi satu kategori. Hanya kategori ini yang tampil di rincian speed. Kosong = pakai id.")]
        public string category;
        /// <summary>Kategori utama untuk tampilan (kategori, atau id kalau kosong).</summary>
        public string MainCategory => string.IsNullOrEmpty(category) ? id : category;

        [Tooltip("Warna object ini di icon/preview peta otomatis. Alpha 0 (belum diisi) = perkiraan dari kategori/id.")]
        public Color previewColor = new Color(0f, 0f, 0f, 0f);

        [Tooltip("Sprite dasar. Untuk objek yang tersambung (road/trench): sprite LURUS yang menghubungkan ATAS-BAWAH (vertikal, dipangkas dari kanvas persegi). Dipakai juga untuk sel tanpa tetangga.")]
        public Sprite sprite;

        [Header("Auto-connect (road, trench, ...): sprite & rotasi dipilih dari tetangga yang sejenis")]
        [Tooltip("Aktifkan agar sprite menyesuaikan posisi tetangga (atas/kanan/bawah/kiri yang memakai id yang sama), diputar otomatis supaya jalur tersambung.")]
        public bool connectToNeighbors = false;
        [Tooltip("BELOKAN: gambar menghubungkan sisi ATAS dan KANAN.")]
        public Sprite cornerSprite;
        [Tooltip("PERTIGAAN: bentuk \"T\" - gambar menghubungkan KIRI, KANAN, dan BAWAH (sisi atas tertutup).")]
        public Sprite teeSprite;
        [Tooltip("PEREMPATAN: gambar menghubungkan keempat sisi (\"┼\").")]
        public Sprite crossSprite;
        [Tooltip("TIDAK DIPAKAI: ujung jalan buntu memakai sprite lurus (base) yang sama.")]
        public Sprite endSprite;
        [Tooltip("TIDAK DIPAKAI LAGI (konvensi gambar kini tetap: lurus ATAS-BAWAH, belokan ATAS+KANAN, pertigaan ATAS+KANAN+KIRI).")]
        [HideInInspector] public int connectRotationOffset = 0;

        [Header("Terrain Clearing")]
        [Tooltip("Jika true, object ini bisa dihilangkan lewat terrain clearing (misal hutan ditebang).")]
        public bool removable = false;

        [Tooltip("TIDAK DIPAKAI LAGI: setelah object dihapus, base terrain di bawahnya tetap apa adanya.")]
        [HideInInspector] public string clearedTerrainId;

        [Header("Konstruksi Object Ini Sendiri")]
        [Tooltip("Jika true, object ini bisa dibangun lewat gameplay (misal road/trench). Pembangunannya memakai sebuah BuildingDefinition sebagai tahap konstruksi: buat BuildingDefinition (HP, cost, armor, sprite konstruksi) lalu isi field \"Becomes Terrain Object\"-nya dengan object ini dan daftarkan di GameDatabase.buildings. Bangunan itu otomatis muncul di panel builder.")]
        public bool buildable = false;

        [Tooltip("Nama tampilan (tooltip panel builder). Kosong = pakai id.")]
        public string displayName;

        [Tooltip("Total poin konstruksi (seperti Max HP bangunan). Dimulai dari 1 saat diletakkan (1 aksi), lalu dilanjutkan builder: tiap aksi menambah daya buat x constructAffinity/100. Nilai <= 1 = langsung jadi saat diletakkan.")]
        [HideInInspector] [Min(1)] public int constructPoints = 1; // TIDAK DIPAKAI: stat konstruksi kini di BuildingDefinition
        [Tooltip("Pengali daya buat builder untuk object ini (100 = daya buat apa adanya, 400 = 4x lebih cepat).")]
        [HideInInspector] public float constructAffinityPercent = 100f; // TIDAK DIPAKAI

        /// <summary>Poin konstruksi yang ditambahkan satu aksi builder dengan daya buat tertentu (minimal 1).</summary>
        public int GetConstructGain(float builderPower) => Mathf.Max(1, Mathf.RoundToInt(builderPower * constructAffinityPercent / 100f));

        /// <summary>Jumlah aksi total (termasuk 1 aksi memulai) untuk membangun object ini oleh builder dengan daya buat tertentu. Sama seperti bangunan.</summary>
        public int GetActionsNeeded(float builderPower)
        {
            if (builderPower <= 0f) return -1;
            if (constructPoints <= 1) return 1;
            return 1 + Mathf.CeilToInt(Mathf.Max(0, constructPoints - 1) / (float)GetConstructGain(builderPower));
        }

        [Header("Aturan Lintasan (Movement) - Default")]
        [Tooltip("Perilaku default untuk kategori unit yang TIDAK didaftarkan secara eksplisit di categoryModifiers. AllowAll cocok untuk forest (semua bisa lewat, efeknya beda-beda per kategori). BlockAll cocok untuk mountain (default diblokir semua, lalu beri pengecualian eksplisit misal untuk Infantry).")]
        public DefaultPassability defaultPassability = DefaultPassability.AllowAll;

        [Tooltip("Move cost multiplier default untuk kategori yang tidak didaftarkan eksplisit.")]
        public float defaultMoveCostMultiplier = 1f;

        [Tooltip("Armor NORMAL modifier default untuk kategori yang tidak didaftarkan eksplisit.")]
        public int defaultArmorModifier = 0;

        [Tooltip("Armor EXPLOSIVE modifier default untuk kategori yang tidak didaftarkan eksplisit.")]
        public int defaultArmorExplosiveModifier = 0;

        [Tooltip("Vision modifier default untuk kategori yang tidak didaftarkan eksplisit.")]
        public int defaultVisionModifier = 0;

        [Header("Aturan Lintasan (Movement) - Override per Kategori")]
        [Tooltip("Override eksplisit per kategori unit. Kosongkan kalau semua kategori memakai nilai default di atas.")]
        public List<UnitCategoryModifier> categoryModifiers = new List<UnitCategoryModifier>();

        [Header("Pembatasan Building yang Bisa Dibangun di Sel Ini")]
        [Tooltip("Kalau true, hanya tipe building di allowedBuildingIds yang boleh dibangun di sel dengan object ini. Kalau false (default), semua tipe building boleh dibangun, sama seperti sel tanpa terrain object sama sekali.")]
        public bool restrictBuildableTypes = false;

        [Tooltip("Daftar id BuildingDefinition yang boleh dibangun di sel ini. Hanya dipakai kalau restrictBuildableTypes = true.")]
        public List<string> allowedBuildingIds = new List<string>();

        /// <summary>
        /// Ambil aturan lintasan efektif untuk sebuah kategori unit terhadap object ini.
        /// Kalau kategori tsb terdaftar eksplisit di categoryModifiers, dipakai apa adanya.
        /// Kalau tidak, dibuatkan modifier baru dari nilai default* di atas.
        /// </summary>
        public UnitCategoryModifier ResolveModifier(UnitCategory category)
        {
            if (categoryModifiers != null)
            {
                foreach (UnitCategoryModifier modifier in categoryModifiers)
                {
                    if (modifier.category == category) return modifier;
                }
            }

            return new UnitCategoryModifier
            {
                category = category,
                canEnter = defaultPassability == DefaultPassability.AllowAll,
                moveCostMultiplier = defaultMoveCostMultiplier,
                armorModifier = defaultArmorModifier,
                armorExplosiveModifier = defaultArmorExplosiveModifier,
                visionModifier = defaultVisionModifier
            };
        }

        /// <summary>Cek apakah sebuah tipe building (by id) boleh dibangun di sel dengan object ini.</summary>
        public bool CanBuild(string buildingTypeId)
        {
            if (!restrictBuildableTypes) return true;
            return allowedBuildingIds != null && allowedBuildingIds.Contains(buildingTypeId);
        }
    }
}