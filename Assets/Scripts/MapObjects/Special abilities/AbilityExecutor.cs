// AbilityExecutor.cs
// Letakkan di: Assets/Scripts/Map/AbilityExecutor.cs (folder mana pun di luar "Editor")
//
// Logika special ability: apakah bisa dipakai, sel target yang valid, dan eksekusi (Damage / Heal / ApplyStatus).
// Semua ability instan dan TIDAK memicu counter attack.

using System.Collections.Generic;
using UnityEngine;

namespace Game.Map
{
    public static class AbilityExecutor
    {
        /// <summary>Ability tersedia untuk pemilik (teknologi syarat sudah diriset).</summary>
        public static bool IsUnlocked(AbilityDefinition ability, int owner)
        {
            if (ability == null) return false;
            if (ability.requiredTechnology == null) return true;
            return ResearchManager.Instance != null && ResearchManager.Instance.Has(owner, ability.requiredTechnology);
        }

        public enum Block { None, Unavailable, Locked, MustExit, Cooldown, NoAction }

        /// <summary>Kenapa ability belum bisa dipakai sekarang (None = bisa). MustExit = di dalam pembawa yang tidak mengizinkan serangan dari dalam.</summary>
        public static Block GetBlock(UnitView unit, AbilityDefinition ability)
        {
            if (unit == null || ability == null || unit.currentHp <= 0) return Block.Unavailable;
            if (!IsUnlocked(ability, unit.owner)) return Block.Locked;
            if (unit.IsGarrisoned && (unit.Carrier == null || !unit.Carrier.AllowsAttackFromInside)) return Block.MustExit;
            if (unit.GetAbilityCooldown(ability.id) > 0) return Block.Cooldown;
            if (ability.consumesAction && unit.actionsRemaining <= 0) return Block.NoAction;
            return Block.None;
        }

        /// <summary>Unit saat ini boleh memakai ability (aksi tersisa, cooldown 0; di dalam pembawa hanya kalau pembawa mengizinkan serangan dari dalam).</summary>
        public static bool CanUse(UnitView unit, AbilityDefinition ability) => GetBlock(unit, ability) == Block.None;

        public static bool IsValidTarget(GridMapLoader mapLoader, UnitView caster, AbilityDefinition ability, Vector2Int cell)
        {
            if (mapLoader == null || caster == null || ability == null) return false;

            switch (ability.kind)
            {
                case AbilityKind.PlaceBuilding: return IsValidPlacement(mapLoader, caster, ability, cell);
                case AbilityKind.ClearMine:
                {
                    BuildingView mine = mapLoader.GetBuildingAt(cell);
                    return mine != null && mine.IsMine && mine.owner != caster.owner && mine.currentHp > 0
                        && mine.vanishTurnsLeft <= 0 && mine.IsVisibleTo(caster.owner);
                }
                case AbilityKind.SabotageProduction:
                {
                    BuildingView sb = mapLoader.GetBuildingAt(cell);
                    if (sb == null || sb.currentHp <= 0 || sb.IsMine || sb.owner == caster.owner || sb.IsUnderConstruction) return false;
                    var sq = sb.GetComponent<ProductionQueue>();
                    if (sq == null || !sq.HasCurrent) return false; // tidak ada yang dikerjakan = tidak ada yang direset
                    if (ability.allowedBuildingIds == null || ability.allowedBuildingIds.Count == 0) return true;
                    foreach (string id in ability.allowedBuildingIds)
                        if (string.Equals(id?.Trim(), sb.typeId?.Trim(), System.StringComparison.OrdinalIgnoreCase)) return true;
                    return false;
                }
                case AbilityKind.SweepOut:
                {
                    BuildingView b = mapLoader.GetBuildingAt(cell);
                    if (b == null || b.currentHp <= 0 || b.Definition == null || b.Definition.IsTownCenter || b.IsSweepOutActive) return false;
                    if (ability.allowedBuildingIds == null || ability.allowedBuildingIds.Count == 0) return true;
                    foreach (string id in ability.allowedBuildingIds)
                        if (string.Equals(id?.Trim(), b.typeId?.Trim(), System.StringComparison.OrdinalIgnoreCase)) return true;
                    return false;
                }
            }

            return ResolveUnitTarget(mapLoader, caster, ability, cell) != null;
        }

        /// <summary>Ability bersifat serangan (musuh / damage): di TC hanya unit PERTAMA di dalam yang boleh jadi sasaran.</summary>
        private static bool IsAttackLike(AbilityDefinition ability) => ability.kind == AbilityKind.Damage || ability.targetTeam == AbilityTargetTeam.Enemy;

        /// <summary>
        /// Unit yang benar-benar terkena ability pada sel ini: unit di sel itu, atau (sel TC berisi) penghuni TC.
        /// Serangan: hanya penghuni pertama. Bukan serangan (diri sendiri/sekutu): penghuni pertama yang VALID (tidak harus urutan pertama).
        /// Null kalau tidak ada yang valid.
        /// </summary>
        public static UnitView ResolveUnitTarget(GridMapLoader mapLoader, UnitView caster, AbilityDefinition ability, Vector2Int cell)
        {
            UnitView direct = mapLoader.GetUnitAt(cell);
            if (direct != null) return IsValidUnitTarget(caster, ability, direct) ? direct : null;

            BuildingView tc = mapLoader.GetBuildingAt(cell);
            if (tc == null || tc.Definition == null || !tc.Definition.IsTownCenter || tc.currentHp <= 0) return null;
            var gc = tc.GetComponent<GarrisonContainer>();
            if (gc == null) return null;
            bool attack = IsAttackLike(ability);
            foreach (UnitView u in gc.Contents)
            {
                if (u == null || u.currentHp <= 0) continue;
                if (IsValidUnitTarget(caster, ability, u, true)) return u;
                if (attack) return null; // serangan: hanya yang pertama, kalau tidak valid batal
            }
            return null;
        }

        private static bool IsValidUnitTarget(UnitView caster, AbilityDefinition ability, UnitView target, bool insideContainer = false)
        {
            if (target == null || target.currentHp <= 0) return false;
            if (!insideContainer && target.IsGarrisoned) return false;
            if (target == caster && !ability.allowSelf) return false;

            bool ally = target.owner == caster.owner;
            if (ability.targetTeam == AbilityTargetTeam.Enemy && ally) return false;
            if (ability.targetTeam == AbilityTargetTeam.Ally && !ally) return false;

            if (!ability.AllowsTarget(target.GetTargetClass(), target.GetSecondaryTargetClass())) return false;
            if (ability.kind == AbilityKind.ApplyStatus && ability.statusEffect != null)
            {
                if (ability.statusEffect.excludeEngineers && target.Definition != null && target.Definition.IsEngineer) return false;
            }
            if (ability.kind == AbilityKind.Heal && target.currentHp >= target.GetMaxHp()) return false; // tidak ada yang disembuhkan
            return true;
        }

        private static bool IsValidPlacement(GridMapLoader mapLoader, UnitView caster, AbilityDefinition ability, Vector2Int cell)
        {
            BuildingDefinition def = ability.buildingToPlace;
            var data = mapLoader.CurrentMapData;
            if (def == null || data == null) return false;
            if (cell.x < 0 || cell.y < 0 || cell.x >= data.mapWidth || cell.y >= data.mapHeight) return false;
            if (mapLoader.GetUnitAt(cell) != null || mapLoader.GetBuildingAt(cell) != null) return false;

            GameDatabase database = mapLoader.database;
            if (database != null)
            {
                string baseId = data.baseTerrain[cell.y][cell.x];
                string objId = data.terrainObjects != null && cell.y < data.terrainObjects.Count ? data.terrainObjects[cell.y][cell.x] : null;
                TerrainMovementResult r = database.ResolveMovement(baseId, objId, UnitCategory.Vehicle);
                if (!r.canEnter) return false;
                if (!database.CanBuildAt(objId, def.id)) return false;
            }
            GameRules rules = GameRules.Current;
            if (rules != null && !rules.CanBuild(caster.owner, def, out _)) return false;
            return true;
        }

        public static HashSet<Vector2Int> GetTargetCells(GridMapLoader mapLoader, UnitView caster, AbilityDefinition ability)
        {
            var result = new HashSet<Vector2Int>();
            if (mapLoader == null || caster == null || ability == null || mapLoader.CurrentMapData == null) return result;
            var data = mapLoader.CurrentMapData;
            Vector2Int from = new Vector2Int(caster.gridX, caster.gridY);

            HashSet<Vector2Int> candidates = AttackRangeCalculator.GetAttackableTiles(from, Mathf.Max(1, ability.minRange), Mathf.Max(1, ability.maxRange), data.mapWidth, data.mapHeight);
            if (ability.allowSelf) candidates.Add(from);
            foreach (Vector2Int c in candidates)
                if (IsValidTarget(mapLoader, caster, ability, c)) result.Add(c);
            return result;
        }

        /// <summary>Jalankan ability pada sel target (caller sudah memastikan sel itu valid). Return true kalau berhasil.</summary>
        public static bool Execute(GridMapLoader mapLoader, UnitView caster, AbilityDefinition ability, Vector2Int targetCell)
        {
            if (!CanUse(caster, ability) || !IsValidTarget(mapLoader, caster, ability, targetCell)) return false;
            UnitView target = ResolveUnitTarget(mapLoader, caster, ability, targetCell);

            switch (ability.kind)
            {
                case AbilityKind.PlaceBuilding:
                    if (mapLoader.SpawnBuildingRuntime(ability.buildingToPlace, caster.owner, targetCell) == null) return false;
                    break;
                case AbilityKind.ClearMine:
                {
                    // Ranjau langsung hilang saat clear mines dipakai (tanpa efek vanishing / durasi).
                    BuildingView mine = mapLoader.GetBuildingAt(targetCell);
                    if (mine == null) return false;
                    mine.TakeDamage(mine.currentHp);
                    mapLoader.RemoveBuilding(mine, targetCell);
                }
                    break;
                case AbilityKind.SabotageProduction:
                {
                    BuildingView sb = mapLoader.GetBuildingAt(targetCell);
                    var sq = sb.GetComponent<ProductionQueue>();
                    if (sq == null) return false;
                    sq.ResetProgress();
                    DamagePopup.SpawnText(sb.transform.position, "Reset", DamagePopup.CounterColor);
                    break;
                }
                case AbilityKind.SweepOut:
                    mapLoader.GetBuildingAt(targetCell).StartSweepOut(Mathf.Max(1, ability.durationTurns), caster.owner, ability.icon, ability.GetDisplayName());
                    break;
                default:
                    if (target == null) return false;
                    break;
            }

            switch (ability.kind)
            {
                case AbilityKind.Damage:
                {
                    if (target == null) return false;
                    ArmorProfile armor = ability.ignoreArmor ? null : target.GetEffectiveArmor();
                    int amount = CombatResolver.CalculateDamage(ability.power, target.GetTargetClass(), armor, target.GetSecondaryTargetClass(), 0);
                    CombatExecutor.ApplyDamage(mapLoader, targetCell, amount); // sel TC berisi: damage otomatis mengenai penghuni pertama
                    break;
                }
                case AbilityKind.Heal:
                {
                    float raw = ability.healAmount + target.GetMaxHp() * ability.healPercentOfMaxHp / 100f;
                    int amount = Mathf.Max(1, Mathf.RoundToInt(raw * (target.Definition != null ? target.Definition.mendAffinityPercent : 100f) / 100f));
                    int healed = target.Heal(amount);
                    if (healed > 0) DamagePopup.SpawnText(target.IsGarrisoned ? mapLoader.GetWorldPosition(targetCell.x, targetCell.y, mapLoader.CurrentMapData.mapHeight) : target.transform.position, "+" + healed, DamagePopup.HealColor);
                    break;
                }
                case AbilityKind.ApplyStatus:
                {
                    StatusEffectData effect = ability.statusEffect;
                    if (effect == null) return false;
                    if (ability.durationTurns > 0)
                    {
                        // Salinan agar durasi ability tidak mengubah aset aslinya.
                        effect = JsonUtility.FromJson<StatusEffectData>(JsonUtility.ToJson(effect));
                        effect.icon = ability.statusEffect.icon;
                        effect.durationTurns = ability.durationTurns;
                    }
                    // Dikenakan saat giliran pemilik target? Kalau target milik pemakai (giliran sedang berjalan), giliran ini tidak dihitung.
                    target.ApplyStatusEffect(effect, target.owner == caster.owner);
                    break;
                }
            }

            if (ability.consumesAction) caster.actionsRemaining = Mathf.Max(0, caster.actionsRemaining - 1);
            caster.SetAbilityCooldown(ability.id, ability.cooldownTurns);

            // Unit pemakai terpakai (hilang): sabotase selalu begitu; ability lain kalau consumesCaster dicentang.
            if (ability.consumesCaster || ability.kind == AbilityKind.SabotageProduction)
            {
                mapLoader.RemoveUnit(caster, new Vector2Int(caster.gridX, caster.gridY));
                caster.Kill();
            }
            return true;
        }
    }
}