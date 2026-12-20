// StatusEffectData.cs
// Letakkan di: Assets/Scripts/Map/StatusEffectData.cs (folder mana pun di luar "Editor")
//
// Efek status SEMENTARA yang ditempelkan ke unit (contoh: "Fear" dari Mortar: -2 vision, -3 armor
// kedua jenis, -2 power selama 2 giliran). Didefinisikan di WeaponDefinition.appliedEffects, lalu
// dijalankan oleh CombatExecutor saat senjata itu mengenai unit yang kategorinya cocok.
// Efek yang sama tidak menumpuk - kena lagi hanya me-reset durasinya.
// DURASI dihitung dalam GILIRAN MILIK UNIT YANG TERKENA: berkurang 1 tiap giliran pemilik unit itu
// berakhir (lihat UnitView.TickStatusEffects, dipanggil TurnManager.EndTurn). Kalau efek dikenakan
// saat giliran pemilik unit itu sendiri sedang berjalan (mis. kena counter), giliran berjalan itu
// tidak dihitung supaya durasinya tetap utuh.

using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Game.Map
{
    [Serializable]
    public class StatusEffectData
    {
        [Tooltip("ID unik efek, contoh: \"fear\". Efek ber-ID sama pada unit yang sama tidak menumpuk.")]
        public string id = "fear";
        public string displayName = "Fear";
        [TextArea] public string description;

        [Tooltip("Lama efek berlangsung dalam jumlah giliran milik unit yang terkena.")]
        public int durationTurns = 2;

        [Header("Modifier (negatif = mengurangi)")]
        public int visionDelta = 0;
        public int armorNormalDelta = 0;
        public int armorExplosiveDelta = 0;
        [Tooltip("Perubahan power (boleh desimal, mis. +0.5 = power 2 jadi 2.5).")]
        public float powerDelta = 0f;
        [Tooltip("Perubahan speed gerak (negatif = lebih lambat), mis. efek slow infanteri AT.")]
        public float speedDelta = 0f;

        [Header("Efek lanjutan (ability: penicillin, meth, dst)")]
        [Tooltip("Perubahan HP MAKS dalam persen (mis. +25 / -30). Saat naik, HP sekarang ikut naik sebesar selisihnya; saat efek habis HP dipotong ke maks normal (minimal 1).")]
        public float maxHpPercentDelta = 0f;
        [Tooltip("Saat efek PERTAMA kali dikenakan: sembuhkan sekian persen dari HP maks (setelah perubahan HP maks).")]
        public float healPercentOfMaxHpOnApply = 0f;
        [Tooltip("Tambahan jumlah aksi (serangan) per giliran selama efek aktif.")]
        public int extraActions = 0;
        [Tooltip("Tag \"ganas\": kalau damage yang diterima >= HP tersisa, HP jadi 1 (bukan mati) - hanya kalau HP saat itu bukan 1.")]
        public bool survivesLethalAtOne = false;
        [Tooltip("Efek tidak bisa dikenakan ke unit Engineer (kategori Engineer).")]
        public bool excludeEngineers = false;

        [Header("Gerak & perbaikan (immobilize, mobility kill, dst)")]
        [Tooltip("Unit yang terkena TIDAK bisa bergerak selama efek aktif (tetap boleh menyerang / beraksi). Dipakai untuk immobilize dan mobility kill.")]
        public bool blocksMovement = false;
        [Tooltip("Efek PERMANEN sampai unit DIPERBAIKI: tidak berkurang tiap giliran (durationTurns diabaikan), hilang saat unit diperbaiki oleh unit builder/repair (non-infanteri) atau pulih di dalam bangunan yang punya heal/mend rate untuk kategorinya. Efek hilang walau HP unit sudah penuh.")]
        public bool untilRepaired = false;

        [Header("Burning (khusus BANGUNAN)")]
        [Tooltip("> 0 = efek ini membakar bangunan: tiap giliran pemilik bangunan berakhir, HP berkurang sebesar persen ini dari HP MAKS bangunan, PER TUMPUKAN. Menumpuk tiap kena lagi (tidak ada batas), tidak punya durasi, hilang semua kalau bangunan diperbaiki (BuildingView.Repair). Isi affectedClasses dengan Building/MegaBuilding.")]
        public float burnPercentOfMaxHp = 0f;

        [Tooltip("Kategori unit yang kena efek ini. Boleh pakai parent (Infantry, Vehicle, Tank, ...) - sub-class otomatis ikut. Unit dengan secondary class juga dicek lewat secondary-nya.")]
        public List<TargetClass> affectedClasses = new List<TargetClass>();

        [Tooltip("Icon efek di info panel..")]
        public Sprite icon;

        public const string DisabledId = "disabled";

        /// <summary>Efek "Disabled": unit tidak bisa gerak / beraksi selama durasinya (dipakai unit yang selamat saat bangunan pembawanya hancur).</summary>
        public static StatusEffectData CreateDisabled(int turns = 1)
        {
            return new StatusEffectData
            {
                id = DisabledId,
                displayName = "Disabled",
                description = "Unit tidak bisa bergerak atau beraksi.",
                durationTurns = Mathf.Max(1, turns),
            };
        }

        public bool AppliesTo(TargetClass primary, TargetClass? secondary)
        {
            if (affectedClasses == null) return false;
            if (affectedClasses.Contains(primary)) return true;
            TargetClass? parent = TargetClassHierarchy.GetParent(primary);
            if (parent.HasValue && affectedClasses.Contains(parent.Value)) return true;
            if (secondary.HasValue)
            {
                if (affectedClasses.Contains(secondary.Value)) return true;
                TargetClass? sParent = TargetClassHierarchy.GetParent(secondary.Value);
                if (sParent.HasValue && affectedClasses.Contains(sParent.Value)) return true;
            }
            return false;
        }

        /// <summary>Ringkasan modifier, mis. "-2 Vision, -3 Armor, -2 Power".</summary>
        public string BuildSummary()
        {
            var parts = new List<string>();
            if (visionDelta != 0) parts.Add($"{visionDelta:+#;-#} Vision");
            if (armorNormalDelta != 0 && armorNormalDelta == armorExplosiveDelta) parts.Add($"{armorNormalDelta:+#;-#} Armor");
            else
            {
                if (armorNormalDelta != 0) parts.Add($"{armorNormalDelta:+#;-#} Armor (Normal)");
                if (armorExplosiveDelta != 0) parts.Add($"{armorExplosiveDelta:+#;-#} Armor (Explosive)");
            }
            if (powerDelta != 0) parts.Add($"{powerDelta:+0.##;-0.##} Power");
            if (speedDelta != 0f) parts.Add($"{speedDelta:+0.##;-0.##} Speed");
            if (maxHpPercentDelta != 0f) parts.Add($"{maxHpPercentDelta:+0.##;-0.##}% Max HP");
            if (healPercentOfMaxHpOnApply > 0f) parts.Add($"heal {healPercentOfMaxHpOnApply:0.##}% Max HP");
            if (extraActions != 0) parts.Add($"{extraActions:+#;-#} Action");
            if (survivesLethalAtOne) parts.Add("Ferocious");
            if (blocksMovement) parts.Add("Cannot move");
            if (untilRepaired) parts.Add("Until repaired");
            if (burnPercentOfMaxHp > 0f) parts.Add($"-{burnPercentOfMaxHp:0.##}% max HP per stack");
            return string.Join(", ", parts);
        }
    }

    /// <summary>Instans efek yang sedang aktif pada sebuah unit.</summary>
    public class ActiveStatusEffect
    {
        public StatusEffectData data;
        public int remainingTurns;
    }
}