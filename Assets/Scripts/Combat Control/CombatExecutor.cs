// CombatExecutor.cs
// Letakkan di: Assets/Scripts/Map/CombatExecutor.cs (folder mana pun di luar "Editor")
//
// Menjembatani CombatResolver (murni kalkulasi, tidak tahu soal GameObject) dengan dunia nyata
// di scene (GridMapLoader punya siapa ada di sel mana, UnitView/BuildingView yang perlu di-
// TakeDamage). Dipanggil oleh UnitInteractionController saat pemain menekan ikon target serang.
//
// ATURAN COUNTER ATTACK (balasan serangan):
// - Setiap kali sebuah unit terkena serangan (dampak UTAMA, bukan splash), unit itu membalas
//   penyerang (dan memberi efek status senjata pembalas ke penyerang) dengan SETENGAH damage penuh senjatanya, DENGAN bonus damage (lihat
//   CombatResolver.CalculateCounterDamage). Balasan MEMAKAI bonus damage senjata pembalas
//   terhadap kategori penyerang (sama seperti serangan biasa), lalu dikurangi armor penyerang.
// - Balasan DIABAIKAN kalau: (a) unit yang diserang punya tag noCounterAttack ("tidak ada
//   balasan serangan"), ATAU (b) unit penyerang punya tag cannotBeCountered ("tidak bisa
//   dibalas"), ATAU (c) jarak penyerang ke unit yang kena TIDAK berdekatan (Manhattan > 1) -
//   counter hanya terjadi pada serangan jarak 1 sel, berlaku untuk SEMUA unit, meleset
//   maupun tidak.
// - Yang membalas hanya UNIT yang selamat (HP > 0) dan milik owner BERBEDA dari penyerang
//   (tembakan nyasar yang kena kawan sendiri tidak memicu balasan). Building tidak membalas.
// - FIRST STRIKE (UnitDefinition.firstStrike): unit yang diserang dan punya tag ini membalas LEBIH DULU, sebelum damage
//   penyerang mendarat, meski serangan itu akan membunuhnya. Kalau balasan itu membunuh penyerang, serangannya batal.
//   Kalau penyerang juga punya tag ini, urutan normal berlaku. Penyerang first strike memang sudah menyerang duluan.
// - Balasan tidak memakai jatah aksi (actionsRemaining) unit yang membalas, tidak bisa
//   meleset, dan tidak punya splash.

using UnityEngine;
using MapTools;

namespace Game.Map
{
    public static class CombatExecutor
    {
        /// <summary>
        /// Jalankan SATU aksi serang (satu tembakan = satu "icon" serangan; attacker punya
        /// power.attackCount aksi per giliran lewat actionsRemaining) dari attacker ke
        /// targetCell, terapkan damage ke unit/building yang benar-benar ada di tiap sel yang
        /// kena (termasuk splash AoE), kurangi actionsRemaining attacker, lalu proses balasan
        /// serangan kalau berlaku. TIDAK mengecek apakah targetCell ada di attackableCells -
        /// itu tanggung jawab caller (UnitInteractionController) supaya kalkulasi jangkauan
        /// tidak dobel di sini.
        /// </summary>
        public static void ExecuteAttack(GridMapLoader mapLoader, UnitView attacker, Vector2Int targetCell, ShotPlan plan = null)
        {
            if (mapLoader == null || attacker == null || mapLoader.CurrentMapData == null) return;
            if (attacker.actionsRemaining <= 0) return;

            UnitDefinition attackerDef = attacker.Definition;
            if (attackerDef == null) return;

            plan ??= PlanShot(mapLoader, attackerDef.power, attacker.GetPowerDelta(), targetCell);
            if (plan == null) return;

            // First strike: target yang punya tag ini (dan penyerang tidak) membalas LEBIH DULU, sebelum damage penyerang mendarat,
            // meski serangan itu akan membunuhnya. Kalau balasan itu membunuh penyerang, serangannya tidak pernah terjadi.
            bool victimStrikesFirst = StrikesFirst(attackerDef, plan.originalUnit);
            if (victimStrikesFirst)
            {
                TryCounterAttack(mapLoader, attacker, plan.originalUnit);
                if (attacker.currentHp <= 0) { attacker.actionsRemaining--; return; }
            }

            if (!ApplyShot(mapLoader, plan, attackerDef.power, attacker.owner, attacker.GetPowerDelta(), attacker.typeId)) return;

            attacker.actionsRemaining--;

            // Yang membalas SELALU target asli (kena maupun meleset), sesuai aturan counter. (Sudah dibalas lebih dulu kalau first strike.)
            if (!victimStrikesFirst) TryCounterAttack(mapLoader, attacker, plan.originalUnit);
            TryBuildingCounterAttack(mapLoader, attacker, plan.originalBuilding);
        }

        /// <summary>Serangan oleh BANGUNAN bersenjata (power > 0): memakai jatah aksi bangunan (actionsRemaining). Target asli (unit/bangunan) membalas dengan aturan yang sama.</summary>
        public static void ExecuteBuildingAttack(GridMapLoader mapLoader, BuildingView attacker, Vector2Int targetCell, ShotPlan plan = null)
        {
            if (mapLoader == null || attacker == null || mapLoader.CurrentMapData == null) return;
            if (attacker.actionsRemaining <= 0 || attacker.IsUnderConstruction || attacker.Definition == null || !attacker.Definition.CanAttack) return;
            plan ??= PlanShot(mapLoader, attacker.Definition.power, 0f, targetCell);
            if (plan == null) return;

            // First strike: unit target membalas lebih dulu (bangunan tidak punya tag ini, jadi tidak ada kasus "sama-sama first strike").
            bool victimStrikesFirst = plan.originalUnit != null && plan.originalUnit.Definition != null && plan.originalUnit.Definition.firstStrike;
            if (victimStrikesFirst)
            {
                TryCounterAgainstBuilding(mapLoader, attacker, plan.originalUnit, null);
                if (attacker.currentHp <= 0) { attacker.actionsRemaining--; return; }
            }

            if (!ApplyShot(mapLoader, plan, attacker.Definition.power, attacker.owner, 0f, attacker.typeId)) return;
            attacker.actionsRemaining--;

            if (!victimStrikesFirst) TryCounterAgainstBuilding(mapLoader, attacker, plan.originalUnit, plan.originalBuilding);
        }

        /// <summary>True kalau yang diserang (victim) punya tag firstStrike sedangkan penyerang tidak. Kalau keduanya punya, urutan normal berlaku.</summary>
        private static bool StrikesFirst(UnitDefinition attackerDef, UnitView victim)
        {
            if (victim == null || victim.Definition == null || !victim.Definition.firstStrike) return false;
            return attackerDef == null || !attackerDef.firstStrike;
        }

        /// <summary>Hasil lemparan satu tembakan yang sudah ditentukan SEBELUM animasi (supaya animasi bisa menuju sel dampak sebenarnya).</summary>
        public class ShotPlan
        {
            public Vector2Int targetCell;
            public AttackOutcome outcome;
            public TargetClass? targetClass;
            public ArmorProfile targetArmor;
            public UnitView originalUnit;         // target asli (unit garnisun TC sudah menggantikan TC)
            public BuildingView originalBuilding; // target asli kalau bangunan
            /// <summary>Sel tujuan animasi: titik dampak (kena = target, meleset = sel di sekitarnya).</summary>
            public Vector2Int ImpactCell => outcome.actualImpactCell;
        }

        /// <summary>Tentukan target & lempar hasil tembakan tanpa efek samping. Null kalau target tidak sah.</summary>
        public static ShotPlan PlanShot(GridMapLoader mapLoader, PowerProfile power, float powerDelta, Vector2Int targetCell)
        {
            if (mapLoader == null || power == null || mapLoader.CurrentMapData == null) return null;

            UnitView targetUnit = mapLoader.GetUnitAt(targetCell);
            BuildingView targetBuilding = targetUnit == null ? mapLoader.GetBuildingAt(targetCell) : null;
            if (targetUnit == null && targetBuilding == null) return null; // tidak ada apa-apa di sel itu, batalkan
            // TC kebal, TAPI kalau ada unit di dalamnya, serangan mengenai unit garnisun (yang pertama).
            UnitView garrisoned = targetBuilding != null && IsTownCenter(targetBuilding) ? GarrisonTarget(targetBuilding) : null;
            if (targetUnit == null && targetBuilding != null && IsTownCenter(targetBuilding) && garrisoned == null) return null; // TC kosong tidak bisa diserang
            if (garrisoned != null) { targetUnit = garrisoned; targetBuilding = null; }
            if (targetUnit == null && targetBuilding != null && targetBuilding.IsMine) return null; // ranjau tidak bisa diserang

            TargetClass? targetClass = targetUnit != null ? targetUnit.GetTargetClass()
                                      : targetBuilding != null ? targetBuilding.GetTargetClass()
                                      : (TargetClass?)null;
            TargetClass? secondaryClass = targetUnit != null ? targetUnit.GetSecondaryTargetClass() : (targetBuilding != null ? targetBuilding.GetSecondaryTargetClass() : null);
            ArmorProfile targetArmor = targetUnit != null ? targetUnit.GetEffectiveArmor()
                                     : targetBuilding != null ? targetBuilding.GetEffectiveArmor()
                                     : null;

            var data = mapLoader.CurrentMapData;
            AttackOutcome outcome = CombatResolver.ResolveSingleShot(
                power, targetCell, targetClass, targetArmor, data.mapWidth, data.mapHeight, null, secondaryClass, powerDelta);

            return new ShotPlan
            {
                targetCell = targetCell, outcome = outcome, targetClass = targetClass, targetArmor = targetArmor,
                originalUnit = targetUnit, originalBuilding = targetBuilding,
            };
        }

        /// <summary>Terapkan hasil tembakan (damage, suara & sprite kena, efek senjata). False kalau tidak ada yang terjadi.</summary>
        private static bool ApplyShot(GridMapLoader mapLoader, ShotPlan plan, PowerProfile power, int attackerOwner, float powerDelta, string label)
        {
            AttackOutcome outcome = plan.outcome;
            Vector2Int targetCell = plan.targetCell;
            TargetClass? targetClass = plan.targetClass;
            ArmorProfile targetArmor = plan.targetArmor;

            if (outcome.damageInstances.Count > 0)
            {
                float bonus = targetClass.HasValue ? power.GetBonusPercent(targetClass.Value, null) : 0f;
                GameLog.Info($"[Combat] {label} -> {targetCell}: power {power.damagePerHit}{powerDelta:+0.##;-0.##;0} bonus {bonus}% armor {(targetArmor != null ? targetArmor.GetArmor(power.GetDamageType()) : 0)} meleset={!outcome.hit} => {outcome.damageInstances[0].amount}");
            }

            // Suara & sprite kena: muncul bersamaan dengan damage (suara tembakan sudah diputar lebih dulu oleh pemanggil).
            // Suara SELALU terdengar (tidak dibatasi fog); sprite kena digambar di bawah fog.
            WeaponDefinition shotWeapon = power.weapon;
            if (shotWeapon != null)
            {
                if (shotWeapon.impactSound != null) AudioManager.PlaySfx(shotWeapon.impactSound, shotWeapon.impactVolume);
                if (shotWeapon.visual != null && shotWeapon.visual.HasHitEffect)
                {
                    Vector2Int impactCell = outcome.damageInstances.Count > 0 ? outcome.damageInstances[0].cell : targetCell;
                    Vector3 impactPos = WorldOfCell(mapLoader, impactCell);
                    if (shotWeapon.visual.useRenderedHit) // versi render sementara (sprite kena belum siap)
                        AttackAnimator.PlayRenderedHit(mapLoader, impactPos, shotWeapon.visual.hitSize, shotWeapon.visual.renderedHitColor, shotWeapon.visual.renderedHitSeconds);
                    else
                        AttackAnimator.PlayHit(mapLoader, impactPos, shotWeapon.visual.hitFrames, shotWeapon.visual.hitFps, shotWeapon.visual.hitSize);
                }
            }

            foreach (DamageInstance dmg in outcome.damageInstances)
            {
                // TIDAK ada friendly fire.
                if (IsOwnedBy(mapLoader, dmg.cell, attackerOwner)) continue;

                int amount = dmg.isSplash
                    ? ComputeSplashAmount(mapLoader, power, dmg.cell, powerDelta, dmg.amount)
                    : dmg.amount;
                ApplyDamage(mapLoader, dmg.cell, amount);
            }

            // Efek status senjata (mis. Fear Mortar) SEBELUM balasan supaya power lemah akibat efek ikut mempengaruhi counter.
            ApplyWeaponEffects(mapLoader, power.weapon, attackerOwner, outcome);
            return true;
        }

        /// <summary>Balasan terhadap penyerang BANGUNAN: unit/bangunan target asli membalas kalau menempel & aturannya terpenuhi.</summary>
        private static void TryCounterAgainstBuilding(GridMapLoader mapLoader, BuildingView attacker, UnitView victimUnit, BuildingView victimBuilding)
        {
            if (attacker == null || attacker.currentHp <= 0) return;
            PowerProfile counterPower = null; float delta = 0f; Vector2Int vCell; int vOwner;
            if (victimUnit != null)
            {
                UnitDefinition ud = victimUnit.Definition;
                if (ud == null || victimUnit.currentHp <= 0 || ud.noCounterAttack) return;
                counterPower = ud.power; delta = victimUnit.GetPowerDelta(); vOwner = victimUnit.owner;
                vCell = new Vector2Int(victimUnit.gridX, victimUnit.gridY);
            }
            else if (victimBuilding != null)
            {
                BuildingDefinition bd = victimBuilding.Definition;
                if (bd == null || victimBuilding.currentHp <= 0 || !bd.canCounterAttack || bd.isMine || bd.IsTownCenter || !bd.CanAttack || victimBuilding.IsUnderConstruction) return;
                counterPower = bd.power; vOwner = victimBuilding.owner;
                vCell = new Vector2Int(victimBuilding.gridX, victimBuilding.gridY);
            }
            else return;
            if (vOwner == attacker.owner || counterPower == null) return;
            if (Mathf.Abs(attacker.gridX - vCell.x) + Mathf.Abs(attacker.gridY - vCell.y) > 1) return;

            int dmg = CombatResolver.CalculateCounterDamage(counterPower, attacker.GetTargetClass(), attacker.Definition != null ? attacker.Definition.armor : null, attacker.GetSecondaryTargetClass(), delta);
            Vector3 pos = attacker.transform.position;
            if (dmg <= 0) { DamagePopup.Spawn(pos, 0, DamagePopup.ZeroColor); return; }
            DamagePopup.Spawn(pos, dmg, DamagePopup.CounterColor);
            attacker.TakeDamage(dmg);
            if (attacker.currentHp <= 0) mapLoader.RemoveBuilding(attacker, new Vector2Int(attacker.gridX, attacker.gridY));
        }

        /// <summary>Balasan dari BANGUNAN (opsi canCounterAttack): hanya kalau penyerang menempel, bangunan masih hidup & punya power. Ranjau tidak pernah membalas.</summary>
        private static void TryBuildingCounterAttack(GridMapLoader mapLoader, UnitView attacker, BuildingView victim)
        {
            if (attacker == null || victim == null || attacker.currentHp <= 0 || victim.currentHp <= 0) return;
            BuildingDefinition def = victim.Definition;
            if (def == null || !def.canCounterAttack || def.isMine || def.IsTownCenter || !def.CanAttack || victim.IsUnderConstruction) return;
            if (victim.owner == attacker.owner) return;
            if (attacker.Definition != null && attacker.Definition.cannotBeCountered) return;
            int distance = Mathf.Abs(attacker.gridX - victim.gridX) + Mathf.Abs(attacker.gridY - victim.gridY);
            if (distance > 1) return;

            int dmg = CombatResolver.CalculateCounterDamage(def.power, attacker.GetTargetClass(), attacker.GetEffectiveArmor(), attacker.GetSecondaryTargetClass(), 0f);
            Vector3 popPos = AttackAnimator.HomePosition(attacker.transform);
            if (dmg <= 0) { DamagePopup.Spawn(popPos, 0, DamagePopup.ZeroColor); return; }
            DamagePopup.Spawn(popPos, dmg, DamagePopup.CounterColor);
            attacker.TakeDamage(dmg);
            if (attacker.currentHp <= 0) mapLoader.RemoveUnit(attacker, new Vector2Int(attacker.gridX, attacker.gridY));
        }

        private static void ApplyWeaponEffects(GridMapLoader mapLoader, WeaponDefinition weapon, int attackerOwner, AttackOutcome outcome)
        {
            if (weapon == null || weapon.appliedEffects == null || weapon.appliedEffects.Count == 0) return;

            foreach (DamageInstance dmg in outcome.damageInstances)
            {
                if (IsOwnedBy(mapLoader, dmg.cell, attackerOwner)) continue; // tanpa friendly fire

                UnitView unit = mapLoader.GetUnitAt(dmg.cell);
                if (unit != null)
                {
                    ApplyEffectsToUnit(weapon, unit, false);
                    continue;
                }

                // TC berisi: efek (fear, immobilize, dst) juga mengenai penghuni yang menerima damage.
                UnitView inside = GarrisonTargetAt(mapLoader, dmg.cell);
                if (inside != null)
                {
                    ApplyEffectsToUnit(weapon, inside, false);
                    continue;
                }

                // Bangunan (burning flamethrower dst). TC kebal.
                BuildingView building = mapLoader.GetBuildingAt(dmg.cell);
                if (building == null || building.currentHp <= 0 || IsTownCenter(building) || building.IsMine) continue;
                foreach (StatusEffectData effect in weapon.appliedEffects)
                {
                    if (effect != null && effect.burnPercentOfMaxHp > 0f && effect.AppliesTo(building.GetTargetClass(), building.GetSecondaryTargetClass()))
                        building.AddBurning(effect);
                }
            }
        }

        /// <summary>Tempelkan semua efek status senjata ke sebuah unit yang kategorinya cocok (dipakai serangan DAN counter).</summary>
        private static void ApplyEffectsToUnit(WeaponDefinition weapon, UnitView unit, bool ownersTurnActive)
        {
            if (weapon == null || weapon.appliedEffects == null || unit == null || unit.currentHp <= 0) return;
            foreach (StatusEffectData effect in weapon.appliedEffects)
            {
                if (effect == null || effect.burnPercentOfMaxHp > 0f) continue; // burning khusus bangunan
                if (effect.AppliesTo(unit.GetTargetClass(), unit.GetSecondaryTargetClass()))
                    unit.ApplyStatusEffect(effect, ownersTurnActive);
            }
        }

        private static bool IsOwnedBy(GridMapLoader mapLoader, Vector2Int cell, int owner)
        {
            UnitView unit = mapLoader.GetUnitAt(cell);
            if (unit != null) return unit.owner == owner;
            BuildingView building = mapLoader.GetBuildingAt(cell);
            return building != null && building.owner == owner;
        }

        /// <summary>Balasan serangan dari victim ke attacker, kalau semua syaratnya terpenuhi (lihat penjelasan di header file).</summary>
        private static void TryCounterAttack(GridMapLoader mapLoader, UnitView attacker, UnitView victim)
        {
            if (attacker == null || victim == null || victim == attacker) return;
            if (victim.owner == attacker.owner) return;                    // tembakan nyasar kena kawan sendiri
            if (victim.currentHp <= 0 || attacker.currentHp <= 0) return;  // yang sudah mati tidak bisa membalas / dibalas

            UnitDefinition attackerDef = attacker.Definition;
            UnitDefinition victimDef = victim.Definition;
            if (attackerDef == null || victimDef == null) return;

            // Counter hanya untuk serangan jarak dekat: penyerang harus menempel (Manhattan = 1) dengan yang diserang.
            int distance = Mathf.Abs(attacker.gridX - victim.gridX) + Mathf.Abs(attacker.gridY - victim.gridY);
            if (distance > 1) return;

            if (victimDef.noCounterAttack) return;      // tag "tidak ada balasan serangan" pada yang diserang
            if (attackerDef.cannotBeCountered) return;  // tag "tidak bisa dibalas" pada yang menyerang

            int counterDamage = CombatResolver.CalculateCounterDamage(
                victimDef.power, attacker.GetTargetClass(), attacker.GetEffectiveArmor(), attacker.GetSecondaryTargetClass(), victim.GetPowerDelta());
            GameLog.Info($"[Combat] {victim.unitId} ({victim.typeId}) membalas {attacker.unitId} ({attacker.typeId}) sebesar {counterDamage} damage.");
            if (counterDamage <= 0)
            {
                DamagePopup.Spawn(AttackAnimator.HomePosition(attacker.transform), 0, DamagePopup.ZeroColor);
                return;
            }

            DamagePopup.Spawn(AttackAnimator.HomePosition(attacker.transform), counterDamage, DamagePopup.CounterColor);
            attacker.TakeDamage(counterDamage);
            if (attacker.currentHp <= 0)
            {
                mapLoader.RemoveUnit(attacker, new Vector2Int(attacker.gridX, attacker.gridY));
                return;
            }

            // Counter juga membawa efek status senjata pembalas (mis. slow infanteri AT) ke penyerang.
            // Penyerang sedang di gilirannya sendiri -> giliran berjalan tidak dihitung (ownersTurnActive).
            ApplyEffectsToUnit(victimDef.power != null ? victimDef.power.weapon : null, attacker, true);
        }

        /// <summary>Damage splash final untuk target yang benar-benar ada di sel itu (bonus damage & armor target itu sendiri). Sel kosong -> fallbackAmount (tidak berdampak).</summary>
        private static int ComputeSplashAmount(GridMapLoader mapLoader, PowerProfile weapon, Vector2Int cell, float powerDelta, int fallbackAmount)
        {
            UnitView unit = mapLoader.GetUnitAt(cell);
            if (unit != null)
                return CombatResolver.CalculateSplashDamage(weapon, unit.GetTargetClass(), unit.GetEffectiveArmor(), unit.GetSecondaryTargetClass(), powerDelta);

            UnitView garr = GarrisonTargetAt(mapLoader, cell);
            if (garr != null)
                return CombatResolver.CalculateSplashDamage(weapon, garr.GetTargetClass(), garr.GetEffectiveArmor(), garr.GetSecondaryTargetClass(), powerDelta);

            BuildingView building = mapLoader.GetBuildingAt(cell);
            if (building != null && !IsTownCenter(building) && !building.IsMine)
                return CombatResolver.CalculateSplashDamage(weapon, building.GetTargetClass(), building.Definition?.armor, null, powerDelta);

            return fallbackAmount;
        }

        /// <summary>Unit garnisun pertama di dalam TC (target pengganti saat TC diserang); null kalau bukan TC / kosong.</summary>
        private static UnitView GarrisonTarget(BuildingView b)
        {
            if (b == null || !IsTownCenter(b)) return null;
            var gc = b.GetComponent<GarrisonContainer>();
            if (gc == null) return null;
            foreach (UnitView u in gc.Contents) if (u != null && u.currentHp > 0) return u;
            return null;
        }

        private static UnitView GarrisonTargetAt(GridMapLoader mapLoader, Vector2Int cell) => GarrisonTarget(mapLoader.GetBuildingAt(cell));

        /// <summary>Posisi dunia isi sel (unit / bangunan kalau ada, kalau tidak titik tengah sel). Dipakai animasi.</summary>
        public static Vector3 WorldOfCell(GridMapLoader mapLoader, Vector2Int cell)
        {
            UnitView u = mapLoader.GetUnitAt(cell);
            if (u != null) return u.transform.position;
            BuildingView b = mapLoader.GetBuildingAt(cell);
            if (b != null) return b.transform.position;
            return mapLoader.GetWorldPosition(cell.x, cell.y, mapLoader.CurrentMapData.mapHeight);
        }

        private static bool IsTownCenter(BuildingView b) => b != null && b.Definition != null && b.Definition.IsTownCenter;

        /// <summary>Damage yang diterima hanya ditampilkan untuk unit yang terlihat dan tidak berada di dalam bangunan/pembawa (tidak membocorkan isi).</summary>
        private static bool ShowPopupFor(UnitView u)
        {
            if (u == null) return false;
            if (u.IsGarrisoned) return false;
            return u.IsVisibleTo(FogOfWar.CurrentViewer);
        }

        public static void ApplyDamage(GridMapLoader mapLoader, Vector2Int cell, int amount)
        {
            UnitView unit = mapLoader.GetUnitAt(cell);
            UnitView inside = null;
            if (unit == null) { inside = GarrisonTargetAt(mapLoader, cell); unit = inside; } // TC berisi: damage mengenai penghuninya

            if (amount <= 0)
            {
                // Damage habis diserap armor: tetap tampilkan "0" supaya jelas serangannya kena.
                Transform victim = unit != null ? unit.transform : mapLoader.GetBuildingAt(cell)?.transform;
                if (victim != null && (unit == null || ShowPopupFor(unit))) DamagePopup.Spawn(victim.position, 0, DamagePopup.ZeroColor);
                return;
            }

            if (unit != null)
            {
                if (ShowPopupFor(unit)) DamagePopup.Spawn(unit.transform.position, amount, DamagePopup.NormalColor);
                unit.TakeDamage(amount);
                if (unit.currentHp <= 0)
                {
                    if (inside != null) { var gc = mapLoader.GetBuildingAt(cell).GetComponent<GarrisonContainer>(); if (gc != null) gc.RemoveContent(inside); }
                    else mapLoader.RemoveUnit(unit, cell);
                }
                return;
            }

            BuildingView building = mapLoader.GetBuildingAt(cell);
            if (building != null && !IsTownCenter(building) && !building.IsMine) // TC kebal; ranjau tidak bisa dirusak: damage (mis. splash) tidak berpengaruh
            {
                DamagePopup.Spawn(building.transform.position, amount, DamagePopup.NormalColor);
                building.TakeDamage(amount);
                if (building.currentHp <= 0) mapLoader.RemoveBuilding(building, cell);
            }
        }
    }
}