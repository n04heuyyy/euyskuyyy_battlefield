// CombatResolver.cs
// Letakkan di: Assets/Scripts/Map/CombatResolver.cs (folder mana pun di luar "Editor")
//
// ASUMSI DESAIN (mohon dikoreksi kalau salah tangkap dari spesifikasi):
// "kalau targetnya memiliki bonus damage maka diabaikan" - saya artikan sebagai: kalau ATTACKER
// punya bonus damage terhadap KATEGORI target, maka miss chance attacker itu SENDIRI diabaikan
// (serangan itu dianggap tidak pernah meleset ke target ini). Kalau yang dimaksud beda - misal
// tetap bisa meleset tapi TIDAK ada redirect ke sel acak - tinggal pindahkan pengecekan
// attackerHasBonus dari bagian "apakah meleset" ke bagian "redirect saat meleset" di bawah.
//
// AREA OF EFFECT: sel yang terkena = semua sel dengan jarak Manhattan 1..areaOfEffectRadius dari titik
// kena (sama seperti pola gerak/serang): radius 1 = 4 sel ortogonal; radius 2 = + 4 sel ortogonal
// yang lebih jauh dan 4 sel diagonal; dst. Damage splash TIDAK final di sini (isSplash = true): amount
// cuma perkiraan - CombatExecutor menghitung ulang per target yang benar-benar ada di sel itu lewat
// CalculateSplashDamage (memakai bonus damage & armor target itu sendiri).
//
// ARMOR: berlaku untuk SEMUA serangan (damage = base x (1 + bonus%) - armor), dengan atau tanpa bonus
// damage. Unit tidak sepenuhnya kebal: kalau damage habis diserap armor, tetap jadi MinimumDamage (1) -
// selama power penyerang > 0 (unit tanpa power tetap tidak bisa melukai).

using System.Collections.Generic;
using UnityEngine;

namespace Game.Map
{
    public struct DamageInstance
    {
        public Vector2Int cell;
        public int amount;
        public bool isSplash; // true = kena karena area of effect (damage final dihitung ulang per target oleh caller)
    }

    public struct AttackOutcome
    {
        public bool hit;
        public Vector2Int actualImpactCell; // sama dengan target kalau hit; sel acak di sekitarnya kalau meleset
        public List<DamageInstance> damageInstances; // damage utama + splash AoE (kalau ada)
    }

    public static class CombatResolver
    {
        /// <summary>Damage minimum pada serangan yang kena kalau seluruh damage diserap armor (berlaku utama, splash, dan counter).</summary>
        public const int MinimumDamage = 1;

        private static readonly Vector2Int[] AllEightDirections =
        {
            new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1),
            new Vector2Int(1, 1), new Vector2Int(1, -1), new Vector2Int(-1, 1), new Vector2Int(-1, -1)
        };

        /// <summary>
        /// Resolusi satu kali tembakan (satu icon serangan) memakai SATU senjata (usedWeapon,
        /// biasanya diisi attacker.power) ke targetCell. Parameter ini sengaja menerima
        /// PowerProfile langsung (bukan UnitDefinition) supaya siap dipakai untuk fitur unit
        /// dengan senjata tambahan/special ability di masa depan. targetClass/targetArmor
        /// mewakili unit/building yang ADA di targetCell saat ini (boleh null kalau menyerang
        /// sel kosong, meski biasanya tidak ada gunanya). mapWidth/mapHeight dipakai membatasi
        /// sel acak saat meleset supaya tidak keluar map. random boleh di-pass supaya hasil bisa
        /// dibuat deterministik (misal untuk unit test/replay).
        /// </summary>
        public static AttackOutcome ResolveSingleShot(
            PowerProfile usedWeapon, Vector2Int targetCell, TargetClass? targetClass, ArmorProfile targetArmor,
            int mapWidth, int mapHeight, System.Random random = null,
            TargetClass? secondaryTargetClass = null, float attackerPowerDelta = 0f)
        {
            random ??= new System.Random();
            var outcome = new AttackOutcome { damageInstances = new List<DamageInstance>() };

            bool attackerHasBonus = targetClass.HasValue && usedWeapon.GetBonusPercent(targetClass.Value, secondaryTargetClass) > 0f;
            bool missed = !attackerHasBonus && random.NextDouble() * 100.0 < usedWeapon.missChancePercent;

            outcome.hit = !missed;
            Vector2Int impactCell = targetCell;

            if (missed)
            {
                var candidates = new List<Vector2Int>();
                foreach (Vector2Int dir in AllEightDirections)
                {
                    Vector2Int candidate = targetCell + dir;
                    if (candidate.x >= 0 && candidate.x < mapWidth && candidate.y >= 0 && candidate.y < mapHeight)
                    {
                        candidates.Add(candidate);
                    }
                }
                if (candidates.Count == 0)
                {
                    // Target di pojok map, tidak ada sel valid di sekitarnya - serangan hilang total tanpa damage.
                    outcome.actualImpactCell = targetCell;
                    return outcome;
                }
                impactCell = candidates[random.Next(candidates.Count)];
            }

            outcome.actualImpactCell = impactCell;

            int mainDamage = CalculateDamage(usedWeapon, targetClass, targetArmor, secondaryTargetClass, attackerPowerDelta);
            outcome.damageInstances.Add(new DamageInstance { cell = impactCell, amount = mainDamage });

            if (usedWeapon.hasAreaOfEffect)
            {
                int radius = Mathf.Max(1, usedWeapon.areaOfEffectRadius);
                int estimate = Mathf.FloorToInt(Mathf.Max(0f, usedWeapon.damagePerHit + attackerPowerDelta) * (usedWeapon.areaOfEffectDamagePercent / 100f));

                // Diamond Manhattan: radius 1 = ortogonal, radius 2 = ortogonal lebih jauh + diagonal, dst.
                for (int dx = -radius; dx <= radius; dx++)
                {
                    for (int dy = -radius; dy <= radius; dy++)
                    {
                        int dist = Mathf.Abs(dx) + Mathf.Abs(dy);
                        if (dist < 1 || dist > radius) continue;

                        Vector2Int splashCell = impactCell + new Vector2Int(dx, dy);
                        if (splashCell.x < 0 || splashCell.x >= mapWidth || splashCell.y < 0 || splashCell.y >= mapHeight) continue;

                        outcome.damageInstances.Add(new DamageInstance { cell = splashCell, amount = estimate, isSplash = true });
                    }
                }
            }

            return outcome;
        }

        /// <summary>Damage akhir satu hit terhadap satu target, setelah bonus damage persen & mitigasi armor (tidak pernah negatif).</summary>
        public static int CalculateDamage(PowerProfile usedWeapon, TargetClass? targetClass, ArmorProfile targetArmor,
            TargetClass? secondaryTargetClass = null, float attackerPowerDelta = 0f)
        {
            float bonusPercent = targetClass.HasValue ? usedWeapon.GetBonusPercent(targetClass.Value, secondaryTargetClass) : 0f;
            float basePower = Mathf.Max(0f, usedWeapon.damagePerHit + attackerPowerDelta); // delta dari efek status (mis. Fear), boleh desimal
            int damageWithBonus = Mathf.FloorToInt(basePower * (1f + bonusPercent / 100f) + 0.5f); // bulatkan .5 ke atas

            int armorValue = targetArmor != null ? targetArmor.GetArmor(usedWeapon.GetDamageType()) : 0;
            return basePower > 0f ? Mathf.Max(MinimumDamage, damageWithBonus - armorValue) : 0;
        }

        /// <summary>
        /// Damage splash (area of effect) terhadap SATU target: damage penuh (base x bonus target itu)
        /// dikali areaOfEffectDamagePercent, lalu dikurangi armor target itu (minimal 0).
        /// </summary>
        public static int CalculateSplashDamage(PowerProfile usedWeapon, TargetClass? targetClass, ArmorProfile targetArmor,
            TargetClass? secondaryTargetClass = null, float attackerPowerDelta = 0f)
        {
            float bonusPercent = targetClass.HasValue ? usedWeapon.GetBonusPercent(targetClass.Value, secondaryTargetClass) : 0f;
            float basePower = Mathf.Max(0f, usedWeapon.damagePerHit + attackerPowerDelta);
            float full = basePower * (1f + bonusPercent / 100f);
            int splash = Mathf.FloorToInt(full * (usedWeapon.areaOfEffectDamagePercent / 100f));

            int armorValue = targetArmor != null ? targetArmor.GetArmor(usedWeapon.GetDamageType()) : 0;
            return basePower > 0f && usedWeapon.areaOfEffectDamagePercent > 0f ? Mathf.Max(MinimumDamage, splash - armorValue) : 0;
        }

        /// <summary>
        /// Damage balasan (counter attack): SETENGAH dari damage penuh senjata yang membalas -
        /// TERMASUK bonus damage persen terhadap kategori penyerang asal (sama seperti serangan
        /// biasa) - lalu dikurangi armor penyerang asal. Setengah dibulatkan ke atas dari .5
        /// (1 -> 1, 3 -> 2, 5 -> 3) supaya damage kecil tidak otomatis jadi 0. Counter tidak punya
        /// miss chance dan tidak punya splash - selalu kena langsung. Tidak pernah negatif.
        /// </summary>
        public static int CalculateCounterDamage(PowerProfile counterWeapon, TargetClass? attackerClass, ArmorProfile attackerArmor,
            TargetClass? attackerSecondaryClass = null, float counterPowerDelta = 0f)
        {
            if (counterWeapon == null) return 0;

            float bonusPercent = attackerClass.HasValue ? counterWeapon.GetBonusPercent(attackerClass.Value, attackerSecondaryClass) : 0f;
            float basePower = Mathf.Max(0f, counterWeapon.damagePerHit + counterPowerDelta);
            float fullDamage = basePower * (1f + bonusPercent / 100f);

            int half = Mathf.FloorToInt(fullDamage * 0.5f + 0.5f);
            int armorValue = attackerArmor != null ? attackerArmor.GetArmor(counterWeapon.GetDamageType()) : 0;
            return basePower > 0f ? Mathf.Max(MinimumDamage, half - armorValue) : 0;
        }
    }
}