// AbilityDefinition.cs
// Letakkan di: Assets/Scripts/Map/AbilityDefinition.cs (folder mana pun di luar "Editor")
//
// Special ability unit. Aset dibuat lewat: klik kanan di Project > Create > Map > Ability Definition (atau Editor tool
// Tools > Map Setup > Create Default Abilities). Daftarkan ke UnitDefinition.specialAbilities (maks 4 tampil).
// Ability BERBEDA per faksi = buat aset terpisah dan pasang di unit faksi itu.
//
// ATURAN UMUM: instan, TIDAK memicu counter attack. Serangan tetap memakai aturan armor kecuali ignoreArmor dicentang.
// Memakai 1 aksi (actionsRemaining) kalau consumesAction dicentang. Cooldown dihitung dalam giliran pemilik.

using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Game.Map
{
    public enum AbilityKind
    {
        Damage,        // serang unit (power + bonus damage seperti serangan biasa)
        Heal,          // pulihkan HP unit target
        ApplyStatus,   // tempelkan efek status ke unit target (penicillin, meth, ...)
        PlaceBuilding, // bangun bangunan (mis. ranjau) LANGSUNG JADI di sel kosong dalam jarak (aturan terrain & batas bangunan sama dengan construct)
        ClearMine,     // beri efek vanishing ke ranjau musuh yang terlihat: hilang setelah durationTurns giliran pemakai (default 1)
        SweepOut,      // sweep out pada bangunan (hanya id di allowedBuildingIds): unit di dalam terbunuh; yang masuk selama efek aktif juga
        SabotageProduction, // reset produksi/riset bangunan MUSUH yang sedang bekerja (progres kembali ke awal); unit pemakai terpakai (hilang)
    }

    public enum AbilityTargetTeam { Enemy, Ally, Any }

    [CreateAssetMenu(fileName = "Ability_", menuName = "Map/Ability Definition")]
    public class AbilityDefinition : ScriptableObject
    {
        public string id;
        public string displayName;
        [TextArea] public string description;
        public Sprite icon;

        [Header("Animasi (icon ability terbang ke target)")]
        [Tooltip("Icon ability terbang dari pemakai ke target sebelum efek diterapkan (butuh sprite icon). Tidak dipakai kalau targetnya pemakai sendiri.")]
        public bool showFlight = true;
        [Min(0f)] public float flightSize = 0.5f;
        [Tooltip("Waktu terbang icon (detik), sama untuk jarak berapa pun. Default 1 detik.")]
        [Min(0.1f)] public float flightSeconds = 1f;
        [Tooltip("Centang untuk kecepatan tetap (sel per detik) menggantikan waktu tetap.")]
        public bool flightConstantSpeed = false;
        [Min(0.5f)] public float flightSpeed = 10f;
        [Tooltip("Lintasan melengkung daripada lurus.")]
        public bool flightArc = false;
        [Min(0f)] public float flightArcHeight = 1f;
        [Tooltip("Animasi yang muncul di target saat efek diterapkan (kosong = tidak ada).")]
        public Sprite[] hitFrames;
        [Min(1f)] public float hitFps = 14f;
        [Min(0f)] public float hitSize = 0.8f;

        [Header("Syarat")]
        [Tooltip("Teknologi yang harus sudah diriset pemilik (kosong = selalu tersedia). Mis. penicillin & meth.")]
        public TechnologyDefinition requiredTechnology;

        [Header("Jarak, durasi, cooldown")]
        public int minRange = 1;
        public int maxRange = 1;
        [Tooltip("Boleh menarget unit pemakai sendiri (sel sendiri).")]
        public bool allowSelf = false;
        [Tooltip("Lama efek (giliran) untuk ApplyStatus; 0 = pakai durationTurns pada efek itu sendiri.")]
        public int durationTurns = 0;
        [Min(0)] public int cooldownTurns = 0;
        public bool consumesAction = true;
        [Tooltip("Unit pemakai terpakai (hilang) setelah ability dipakai. SabotageProduction SELALU begitu.")]
        public bool consumesCaster = false;

        [Header("Target")]
        public AbilityTargetTeam targetTeam = AbilityTargetTeam.Enemy;
        [Tooltip("Kategori yang boleh jadi target (parent seperti Infantry/Tank otomatis mencakup sub-class). Kosong = semua unit.")]
        public List<TargetClass> allowedTargets = new List<TargetClass>();

        [Header("Teks efek ke target (panel info ability, ditulis manual 2 baris)")]
        [Tooltip("Baris 1, mis. \"Normal damage 5, diblokir armor\". Kosongkan baris 1 & 2 untuk teks otomatis.")]
        public string targetEffectLine1;
        [Tooltip("Baris 2, mis. daftar target valid.")]
        public string targetEffectLine2;

        [Header("Efek")]
        public AbilityKind kind = AbilityKind.Damage;

        [Tooltip("PlaceBuilding: bangunan yang dibangun (mis. ranjau).")]
        public BuildingDefinition buildingToPlace;
        [Tooltip("SabotageProduction & SweepOut: id bangunan yang boleh jadi target (mis. bunker, fixed artillery). Kosong = semua bangunan non-TC.")]
        public List<string> allowedBuildingIds = new List<string>();

        [Tooltip("Damage: damagePerHit + weapon (jenis damage & tabel bonus). Jarak di sini tidak dipakai - pakai minRange/maxRange di atas.")]
        public PowerProfile power = new PowerProfile();
        [Tooltip("Damage: abaikan armor target (default: armor tetap berlaku).")]
        public bool ignoreArmor = false;

        [Tooltip("Heal: jumlah HP tetap + persen HP maks (keduanya dijumlah), dikali mend affinity target.")]
        public int healAmount = 0;
        public float healPercentOfMaxHp = 0f;

        [Tooltip("ApplyStatus: efek yang ditempelkan.")]
        public StatusEffectData statusEffect = new StatusEffectData();

        public string GetDisplayName() => !string.IsNullOrWhiteSpace(displayName) ? displayName : id;

        /// <summary>Apakah kategori target cocok (dengan fallback parent, sama seperti StatusEffectData.AppliesTo).</summary>
        public bool AllowsTarget(TargetClass primary, TargetClass? secondary)
        {
            if (allowedTargets == null || allowedTargets.Count == 0) return true;
            if (allowedTargets.Contains(primary)) return true;
            TargetClass? parent = TargetClassHierarchy.GetParent(primary);
            if (parent.HasValue && allowedTargets.Contains(parent.Value)) return true;
            if (secondary.HasValue)
            {
                if (allowedTargets.Contains(secondary.Value)) return true;
                TargetClass? sp = TargetClassHierarchy.GetParent(secondary.Value);
                if (sp.HasValue && allowedTargets.Contains(sp.Value)) return true;
            }
            return false;
        }

        /// <summary>Teks tooltip/hover: nama, deskripsi, jarak, cooldown.</summary>
        public string BuildTooltip()
        {
            var sb = new StringBuilder();
            sb.AppendLine(GetDisplayName());
            if (!string.IsNullOrEmpty(description)) sb.AppendLine(description);
            int rmin = Mathf.Max(1, minRange), rmax = Mathf.Max(rmin, maxRange);
            sb.Append("Range: ").Append(rmin == rmax ? rmax.ToString() : rmin + "-" + rmax);
            sb.Append("   Cooldown: ").Append(cooldownTurns);
            if (kind == AbilityKind.ApplyStatus && statusEffect != null)
                sb.Append("   Duration: ").Append(durationTurns > 0 ? durationTurns : statusEffect.durationTurns);
            else if (kind == AbilityKind.SweepOut || kind == AbilityKind.ClearMine)
                sb.Append("   Duration: ").Append(Mathf.Max(1, durationTurns));
            return sb.ToString();
        }
    }
}