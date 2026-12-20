// CombatDataTypes.cs
// Letakkan di: Assets/Scripts/Map/CombatDataTypes.cs (folder mana pun di luar "Editor")

using System;
using UnityEngine;

namespace Game.Map
{
    public enum DamageType { Normal, Explosive }

    [Serializable]
    public class ArmorProfile
    {
        public int vsNormal = 0;
        public int vsExplosive = 0;

        public int GetArmor(DamageType type) => type == DamageType.Normal ? vsNormal : vsExplosive;
    }

    [Serializable]
    public class PowerProfile
    {
        [Tooltip("Damage dasar per serangan, sebelum bonus damage senjata & sebelum dikurangi armor target.")]
        public float damagePerHit = 1f;

        [Tooltip("Jumlah serangan per giliran. Ditampilkan sebagai jumlah icon di UI.")]
        public int attackCount = 1;

        [Tooltip("Referensi asset senjata (Machinegun, Autocannon, L/M/H Main Gun, L/H Antitank, dst) yang menentukan damage type & tabel bonus damage per kategori target. Kosongkan kalau senjata ini tidak punya bonus damage.")]
        public WeaponDefinition weapon;

        [Tooltip("Jarak serang minimum senjata ini dalam jumlah sel (jarak Manhattan).")]
        public int minAttackRange = 1;

        [Tooltip("Jarak serang maksimum senjata ini.")]
        public int maxAttackRange = 1;

        [Tooltip("Peluang senjata ini meleset (0-100). Kalau meleset, damage mengenai salah satu sel di sekitar target secara acak (ortogonal/diagonal) - KECUALI senjata ini punya bonus damage terhadap targetClass target, di mana serangan dianggap tidak pernah meleset.")]
        [Range(0f, 100f)]
        public float missChancePercent = 0f;

        [Tooltip("Jika true, sel di sekitar titik kena juga terkena damage sebagian (lihat areaOfEffectRadius untuk seberapa jauh).")]
        public bool hasAreaOfEffect = false;

        [Tooltip("Radius AoE dalam jumlah sel dari titik kena (1 = cincin 8 sel di sekelilingnya, 2 = sampai 2 sel keluar, dst). Pola: jarak Manhattan 1..radius dari titik kena (radius 1 = 4 sel ortogonal; radius 2 = + ortogonal lebih jauh & diagonal).")]
        [Min(1)]
        public int areaOfEffectRadius = 1;

        [Tooltip("Persentase dari damagePerHit yang dikenakan ke sel di sekitar titik kena.")]
        [Range(0f, 100f)]
        public float areaOfEffectDamagePercent = 50f;

        /// <summary>Tipe damage senjata ini (Normal secara default kalau weapon kosong).</summary>
        public DamageType GetDamageType() => weapon != null ? weapon.damageType : DamageType.Normal;

        /// <summary>Bonus damage persen dari senjata ini terhadap sebuah kategori target (0 kalau weapon kosong / kategori tidak terdaftar).</summary>
        public float GetBonusPercent(TargetClass targetClass, TargetClass? secondaryClass = null)
        {
            return weapon != null ? weapon.GetBonusPercent(targetClass, secondaryClass) : 0f;
        }
    }

    /// <summary>
    /// Aura: efek aktif yang dipancarkan sebuah unit ke unit MILIK SENDIRI lainnya dalam radius
    /// (jarak Manhattan, default 4). Menambah stat (power/armor/vision/speed) dan/atau memulihkan
    /// HP tiap awal giliran pemilik: "heal" untuk unit non-kendaraan (infanteri dll), "repair"
    /// untuk kendaraan/tank/artileri. Pemulihan dikali mendAffinityPercent target. Pemilik aura
    /// tidak terkena auranya sendiri; bangunan tidak terpengaruh. Aura ber-effectName sama dari
    /// beberapa sumber TIDAK menumpuk (dihitung sekali).
    /// </summary>
    [Serializable]
    public class AuraEffect
    {
        public string effectName;

        [Tooltip("Jangkauan aura (jarak Manhattan dalam sel) dari unit pemiliknya.")]
        public int radius = 4;

        [Tooltip("Deskripsi tambahan untuk UI (opsional; ringkasan angka dibuat otomatis).")]
        [TextArea]
        public string description;

        [Tooltip("Kategori unit sekutu yang menerima aura. Boleh parent (Infantry, Vehicle, Tank, ...). Kosong = semua unit sekutu.")]
        public System.Collections.Generic.List<TargetClass> affectedClasses = new System.Collections.Generic.List<TargetClass>();

        [Tooltip("Berlaku untuk SEMUA unit darat sekutu dalam jangkauan (mengabaikan daftar kategori di atas). Bangunan tidak ikut.")]
        public bool allGroundUnits = false;

        [Header("Bonus stat (positif = meningkatkan)")]
        public float powerDelta = 0f;
        public int armorNormalDelta = 0;
        public int armorExplosiveDelta = 0;
        public int visionDelta = 0;
        public float speedDelta = 0f;

        [Header("Pemulihan tiap awal giliran pemilik")]
        [Tooltip("HP dipulihkan per giliran untuk target NON-kendaraan (Infantry dan turunannya).")]
        public int healPerTurn = 0;
        [Tooltip("HP diperbaiki per giliran untuk target kendaraan/tank/artileri.")]
        public int repairPerTurn = 0;

        [Tooltip("Icon aura di info panel..")]
        public Sprite icon;

        public bool AppliesTo(TargetClass primary, TargetClass? secondary)
        {
            if (affectedClasses == null || affectedClasses.Count == 0) return true;
            if (affectedClasses.Contains(primary)) return true;
            TargetClass? parent = TargetClassHierarchy.GetParent(primary);
            if (parent.HasValue && affectedClasses.Contains(parent.Value)) return true;
            if (secondary.HasValue)
            {
                if (affectedClasses.Contains(secondary.Value)) return true;
                TargetClass? sp = TargetClassHierarchy.GetParent(secondary.Value);
                if (sp.HasValue && affectedClasses.Contains(sp.Value)) return true;
            }
            return false;
        }

        /// <summary>Untuk UNIT penerima: semua unit darat kalau allGroundUnits, selain itu menurut kategori.</summary>
        public bool AppliesToUnit(TargetClass primary, TargetClass? secondary) => allGroundUnits || AppliesTo(primary, secondary);

        /// <summary>Untuk BANGUNAN penerima: hanya kalau daftar kategori diisi eksplisit dan cocok (kosong = semua unit, bukan bangunan).</summary>
        public bool AppliesToBuilding(TargetClass primary, TargetClass? secondary)
            => !allGroundUnits && affectedClasses != null && affectedClasses.Count > 0 && AppliesTo(primary, secondary);

        public string BuildSummary()
        {
            var parts = new System.Collections.Generic.List<string>();
            if (visionDelta != 0) parts.Add($"{visionDelta:+#;-#} Vision");
            if (armorNormalDelta != 0 && armorNormalDelta == armorExplosiveDelta) parts.Add($"{armorNormalDelta:+#;-#} Armor");
            else
            {
                if (armorNormalDelta != 0) parts.Add($"{armorNormalDelta:+#;-#} Armor (Normal)");
                if (armorExplosiveDelta != 0) parts.Add($"{armorExplosiveDelta:+#;-#} Armor (Explosive)");
            }
            if (powerDelta != 0) parts.Add($"{powerDelta:+0.##;-0.##} Power");
            if (speedDelta != 0f) parts.Add($"{speedDelta:+0.##;-0.##} Speed");
            if (healPerTurn > 0) parts.Add($"Heal {healPerTurn} HP/giliran");
            if (repairPerTurn > 0) parts.Add($"Repair {repairPerTurn} HP/giliran");
            return string.Join(", ", parts);
        }
    }
}