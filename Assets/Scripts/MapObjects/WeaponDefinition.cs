// WeaponDefinition.cs
// Letakkan di: Assets/Scripts/Map/WeaponDefinition.cs (folder mana pun di luar "Editor")
//
// Satu asset WeaponDefinition = satu tipe senjata (Machinegun, Autocannon, L/M/H Main Gun,
// L/H Antitank, dst). Banyak UnitDefinition bisa mereferensikan asset senjata yang sama lewat
// PowerProfile.weapon pada UnitDefinition.power, supaya kalau butuh rebalance cukup ubah di 1
// tempat. Status "Anti Tank" TIDAK disimpan di senjata - itu tag peran di UnitDefinition.roleTags.
//
// PERSEN BONUS: 100 berarti +100% (damage dikali 2), 25 berarti +25% (damage dikali 1.25).
// Target class yang TIDAK didaftarkan di "bonuses" dianggap 0% (tidak ada bonus).
//
// CONTOH PENGISIAN SESUAI SPESIFIKASI:
//
// Machinegun         : Infantry +100, Vehicle +25
// Autocannon         : Infantry +75, Vehicle +50, VehicleNoncombat +100
// L Main Gun         : Infantry +50, Vehicle +50, Building +50,
//                       TankLight +20, TankMedium +20, TankHeavy +75, MegaBuilding +100
// M Main Gun         : Infantry +20, Vehicle +20,
//                       TankLight +10, TankMedium +25, Building +25, TankHeavy +50, MegaBuilding +100
// H Main Gun         : TankLight +5, TankMedium +10, TankHeavy +20, MegaBuilding +100
// L Antitank         : Vehicle +40, TankLight +80, TankMedium +80, TankHeavy +60,
//                       Building +30, MegaBuilding +20
// H Antitank         : Vehicle +90, TankLight +160, TankMedium +160, TankHeavy +120,
//                       Building +50, MegaBuilding +70
//
// CATATAN: untuk weapon yang menyamakan "tank ringan & medium" jadi satu ("tank yang bukan
// tank berat"), isi TargetBonusEntry untuk TankLight DAN TankMedium dengan angka yang SAMA
// (seperti contoh L Main Gun/L Antitank/H Antitank di atas) - tidak ada mekanisme "grup"
// otomatis, cukup didata dua kali dengan nilai sama.
//
// ATURAN FALLBACK: kalau targetClass tidak punya entry spesifik di "bonuses", dicoba fallback
// ke kategori parent-nya (lihat TargetClass.cs / TargetClassHierarchy.GetParent): VehicleLight/
// VehicleHeavy/VehicleNoncombat -> Vehicle, TankLight/TankMedium/TankHeavy -> Tank. Entry
// spesifik (kalau ada) selalu menang dibanding fallback ini. Vehicle dan Tank adalah 2 parent
// yang TERPISAH (tank tidak ikut fallback ke Vehicle, begitu juga sebaliknya).

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Map
{
    [Serializable]
    public class TargetBonusEntry
    {
        public TargetClass targetClass;

        [Tooltip("Persentase bonus damage. 100 = +100% (damage dikali 2), 25 = +25% (damage dikali 1.25).")]
        public float bonusPercent;
    }

    [CreateAssetMenu(fileName = "Weapon_", menuName = "Map/Weapon Definition")]
    public class WeaponDefinition : ScriptableObject
    {
        [Tooltip("ID unik senjata, contoh: \"machinegun\", \"autocannon\", \"l_maingun\", \"m_maingun\", \"h_maingun\", \"l_antitank\", \"h_antitank\".")]
        public string id;

        [Tooltip("Tipe damage senjata ini (menentukan dipotong armor vsNormal atau vsExplosive target).")]
        public DamageType damageType = DamageType.Normal;

        public List<TargetBonusEntry> bonuses = new List<TargetBonusEntry>();

        [Header("Audio")]
        [Tooltip("Suara tembakan: diputar DULU, sebelum damage muncul. Selalu terdengar penuh (tidak dipotong), juga kalau penyerang di balik kabut.")]
        public AudioClip fireSound;
        [Range(0f, 1f)] public float fireVolume = 1f;
        [Tooltip("Jeda (detik) antara tembakan dan saat kena, HANYA kalau tidak ada gerakan/proyektil di 'Animasi serangan' (kalau ada, waktu kena mengikuti animasi).")]
        [Min(0f)] public float fireLeadSeconds = 0.35f;
        [Tooltip("Suara saat kena (diputar bersamaan dengan damage muncul). Selalu terdengar, juga kalau targetnya di balik kabut.")]
        public AudioClip impactSound;
        [Range(0f, 1f)] public float impactVolume = 1f;

        [Header("Animasi serangan (lunge / sprite serang / sprite kena / lengkung)")]
        public AttackVisual visual = new AttackVisual();

        [Tooltip("Efek status yang ditempelkan ke unit yang TERKENA senjata ini (mis. Fear pada Mortar). Hanya unit yang cocok dengan affectedClasses efek yang kena.")]
        public List<StatusEffectData> appliedEffects = new List<StatusEffectData>();

        /// <summary>
        /// Persentase bonus damage senjata ini terhadap sebuah TargetClass. Kalau ada entry
        /// spesifik untuk targetClass tsb, dipakai apa adanya. Kalau tidak ada, fallback ke
        /// kategori parent-nya lewat TargetClassHierarchy.GetParent (Vehicle untuk sub-tipe
        /// kendaraan, Tank untuk sub-tipe tank). 0 kalau tidak ketemu di keduanya.
        /// </summary>
        public float GetBonusPercent(TargetClass targetClass, TargetClass? secondaryClass = null)
        {
            // Urutan: secondary spesifik -> primary spesifik -> parent primary -> parent secondary.
            // Secondary = kategori yang LEBIH SPESIFIK (infantri: AT/Machinegunner/Sniper -> bonus granat;
            // self-propelled artillery: Tank*), jadi entry-nya didahulukan atas entry primary.
            if (secondaryClass.HasValue)
            {
                float? sec = FindBonus(secondaryClass.Value);
                if (sec.HasValue) return sec.Value;
            }

            float? direct = FindBonus(targetClass);
            if (direct.HasValue) return direct.Value;

            TargetClass? parent = TargetClassHierarchy.GetParent(targetClass);
            if (parent.HasValue)
            {
                float? parentBonus = FindBonus(parent.Value);
                if (parentBonus.HasValue) return parentBonus.Value;
            }

            if (secondaryClass.HasValue)
            {
                TargetClass? secParent = TargetClassHierarchy.GetParent(secondaryClass.Value);
                if (secParent.HasValue)
                {
                    float? secParentBonus = FindBonus(secParent.Value);
                    if (secParentBonus.HasValue) return secParentBonus.Value;
                }
            }

            return 0f;
        }

        private float? FindBonus(TargetClass targetClass)
        {
            if (bonuses == null) return null;
            foreach (TargetBonusEntry entry in bonuses)
            {
                if (entry.targetClass == targetClass) return entry.bonusPercent;
            }
            return null;
        }
    }
}