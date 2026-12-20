// TechnologyDefinition.cs
// Letakkan di: Assets/Scripts/Map/TechnologyDefinition.cs (folder mana pun di luar "Editor")
//
// Data teknologi. Satu teknologi bisa:
//  - jadi syarat produksi unit / syarat teknologi lain (mis. Industry Level II, Heavy Tank Construction),
//  - meng-UPGRADE unit: semua unit milik pemain bertipe "from" berubah jadi "to" saat riset selesai,
//  - membuka special ability (unlocksAbilityId, mis. "penicillin", "meth").
// Cost = jumlah GILIRAN riset (tidak ada sistem resource). Syarat riset sama seperti syarat produksi unit:
// semua prerequisiteTechnologies harus sudah diriset (Industry Level yang sesuai + upgrade sebelumnya, kalau ada).
// Buat lewat: klik kanan di Project > Create > Map > Technology Definition.

using System.Collections.Generic;
using UnityEngine;

namespace Game.Map
{
    [System.Serializable]
    public class UnitUpgradeRule
    {
        [Tooltip("Unit awal yang akan diupgrade.")]
        public UnitDefinition from;
        [Tooltip("Unit hasil upgrade.")]
        public UnitDefinition to;
    }

    [CreateAssetMenu(fileName = "Tech_", menuName = "Map/Technology Definition")]
    public class TechnologyDefinition : ScriptableObject
    {
        public string id;
        public string displayName;
        [TextArea] public string description;
        public Sprite icon;

        [Header("Riset")]
        [Min(1)] public int researchTurns = 5;
        [Tooltip("Centang untuk teknologi \"Industry Level\": unit yang butuh teknologi ini TIDAK ditampilkan di daftar produksi selama belum dimiliki (teknologi non-industri yang kurang hanya ditulis sebagai syarat).")]
        public bool isIndustryLevel = false;
        [Tooltip("Tingkat industri teknologi ini (1, 2, 3, ...). Dipakai opsi \"starting industry\": mulai di level N = otomatis memiliki semua teknologi industri level <= N. Hanya dipakai kalau isIndustryLevel dicentang.")]
        [Min(1)] public int industryLevel = 1;
        [Tooltip("Teknologi yang harus sudah diriset lebih dulu (Industry Level, upgrade sebelumnya, dst).")]
        public List<TechnologyDefinition> prerequisiteTechnologies = new List<TechnologyDefinition>();

        [Tooltip("ID bangunan tempat teknologi ini bisa diriset (BuildingDefinition.id). WAJIB diisi supaya teknologi bisa diriset (kosong = tidak bisa diriset di bangunan mana pun, mis. teknologi yang hanya sebagai syarat).")]
        public List<string> researchBuildingIds = new List<string>();

        [Header("Efek")]
        [Tooltip("Saat riset selesai: semua unit milik pemain bertipe 'from' menjadi 'to'.")]
        public List<UnitUpgradeRule> unitUpgrades = new List<UnitUpgradeRule>();
        [Tooltip("ID special ability yang dibuka teknologi ini (kosong = tidak ada), mis. \"penicillin\", \"meth\".")]
        public string unlocksAbilityId;
        [Tooltip("Kamuflase: ID terrain object (mis. forest, mountain) tempat INFANTERI pemilik teknologi ini tersembunyi dari penglihatan musuh. Unit musuh bersebelahan (termasuk diagonal) / pendeteksi tetap melihatnya.")]
        public List<string> camouflageTerrainObjectIds = new List<string>();
        [Tooltip("Radio uplink: pemilik teknologi ini melihat apa yang dilihat sekutunya (fog of war dibagi). Tanpa teknologi ini, penglihatan sekutu TIDAK dibagi.")]
        public bool sharesAllyVision;

        public bool CanResearchAt(string buildingId)
        {
            if (researchBuildingIds == null || researchBuildingIds.Count == 0) return false;
            foreach (string id in researchBuildingIds)
                if (string.Equals(id?.Trim(), buildingId?.Trim(), System.StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public string GetDisplayName() => !string.IsNullOrWhiteSpace(displayName) ? displayName : id;
    }
}