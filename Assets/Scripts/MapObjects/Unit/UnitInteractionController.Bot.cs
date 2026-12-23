// UnitInteractionController.Bot.cs
// Letakkan di: Assets/Scripts/MapObjects/Unit/UnitInteractionController.Bot.cs
//
// Pintu aksi untuk bot (BotController). Bot memakai jalur yang SAMA dengan pemain (AttackRoutine, ConfirmMove lewat
// AutoMoveToward, aturan target serang, aturan capture) - bagian ini hanya membuka private-nya sebagai API tanpa
// ketergantungan pada seleksi / klik / ikon.

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using MapTools;

namespace Game.Map
{
    public partial class UnitInteractionController
    {
        /// <summary>Ada tembakan (animasi serang) yang sedang berjalan.</summary>
        public bool BotBusy => _attackBusy;

        /// <summary>Sel ini berisi target serang sah untuk penyerang milik attackerOwner (musuh terlihat, bukan ranjau, TC kosong tidak). Netral (owner &lt; 0) tidak dianggap musuh bot.</summary>
        public bool BotCanTarget(int attackerOwner, Vector2Int cell)
        {
            if (mapLoader == null) return false;
            UnitView enemyUnit = VisibleUnitAt(cell, attackerOwner);
            BuildingView enemyBuilding = enemyUnit == null ? mapLoader.GetBuildingAt(cell) : null;
            if (enemyBuilding != null && enemyBuilding.IsMine) enemyBuilding = null;
            if (enemyBuilding != null && enemyBuilding.Definition != null && enemyBuilding.Definition.IsTownCenter)
            {
                var g = enemyBuilding.GetComponent<GarrisonContainer>();
                if (g == null || g.Contents.Count == 0) enemyBuilding = null;
            }
            if (enemyBuilding != null && !enemyBuilding.IsVisibleTo(attackerOwner)) enemyBuilding = null;
            if (enemyUnit != null) return enemyUnit.currentHp > 0 && enemyUnit.owner >= 0 && !GameSession.AreAllies(enemyUnit.owner, attackerOwner);
            return enemyBuilding != null && enemyBuilding.currentHp > 0 && enemyBuilding.owner >= 0 && !GameSession.AreAllies(enemyBuilding.owner, attackerOwner);
        }

        /// <summary>Unit ini boleh menembak SEKARANG dari tempatnya (punya aksi, senjata, tidak sedang bergerak, tidak terkunci di dalam pembawa).</summary>
        public bool BotCanShoot(UnitView u)
        {
            if (u == null || u.currentHp <= 0 || u.owner != activeOwner || u.actionsRemaining <= 0 || u.IsMoving) return false;
            if (u.Definition == null || u.Definition.power == null || u.Definition.power.damagePerHit <= 0) return false;
            if (u.HasStatusEffect(StatusEffectData.DisabledId)) return false;
            if (u.IsGarrisoned && (u.Carrier == null || !u.Carrier.AllowsAttackFromInside)) return false;
            return true;
        }

        /// <summary>Bangunan bersenjata milik bot ini boleh menembak sekarang.</summary>
        public bool BotCanShoot(BuildingView b)
        {
            return b != null && b.currentHp > 0 && b.owner == activeOwner && b.Definition != null && b.Definition.CanAttack
                && !b.IsUnderConstruction && !b.IsMine && b.actionsRemaining > 0;
        }

        /// <summary>Tembak dengan unit: animasi lengkap seperti pemain. Selesai setelah animasi berakhir.</summary>
        public IEnumerator BotAttack(UnitView shooter, Vector2Int cell)
        {
            while (_attackBusy) yield return null;
            if (shooter == null || shooter.currentHp <= 0 || shooter.actionsRemaining <= 0 || shooter.Definition == null) yield break;
            WeaponDefinition w = shooter.Definition.power != null ? shooter.Definition.power.weapon : null;
            if (w != null && (w.fireSound != null || (w.visual != null && w.visual.HasMotion)))
                yield return AttackRoutine(shooter, cell, w);
            else
                TryAttackNow(shooter, cell);
            while (_attackBusy) yield return null;
        }

        /// <summary>Tembak dengan bangunan bersenjata (bunker, artileri tetap, dst).</summary>
        public IEnumerator BotAttack(BuildingView b, Vector2Int cell)
        {
            while (_attackBusy) yield return null;
            if (b == null || b.currentHp <= 0 || b.actionsRemaining <= 0 || b.Definition == null || !b.Definition.CanAttack) yield break;
            yield return BuildingAttackRoutine(b, cell);
            while (_attackBusy) yield return null;
        }

        /// <summary>Ability ini boleh dipakai unit sekarang (aksi, cooldown, teknologi, tidak Disabled).</summary>
        public bool BotCanUseAbility(UnitView u, AbilityDefinition ability)
        {
            if (u == null || ability == null || u.currentHp <= 0 || u.owner != activeOwner || u.IsMoving) return false;
            if (u.HasStatusEffect(StatusEffectData.DisabledId)) return false;
            return AbilityExecutor.CanUse(u, ability);
        }

        /// <summary>Pakai ability di sel target: animasi terbang icon (kalau ada) lalu efek, seperti jalur pemain tanpa seleksi/UI.</summary>
        public IEnumerator BotUseAbility(UnitView caster, AbilityDefinition ability, Vector2Int cell)
        {
            while (_attackBusy) yield return null;
            if (caster == null || ability == null || !BotCanUseAbility(caster, ability) || !AbilityExecutor.IsValidTarget(mapLoader, caster, ability, cell)) yield break;

            if (ability.showFlight && ability.icon != null && (cell.x != caster.gridX || cell.y != caster.gridY))
            {
                _attackBusy = true;
                if (!caster.IsGarrisoned && cell.x != caster.gridX) caster.SetFacing(cell.x > caster.gridX);
                WeaponDefinition aw = ability.power != null ? ability.power.weapon : null;
                if (aw != null && aw.fireSound != null) AudioManager.PlaySfx(aw.fireSound, aw.fireVolume);
                yield return AttackAnimator.Fly(mapLoader, new[] { ability.icon }, 1f, FxOrigin(caster), CombatExecutor.WorldOfCell(mapLoader, cell),
                    ability.flightSize, ability.flightSpeed, ability.flightArc, ability.flightArcHeight, false, 0f, caster.transform,
                    ability.flightConstantSpeed ? 0f : ability.flightSeconds);
                _attackBusy = false;
                if (caster == null || caster.currentHp <= 0) yield break;
            }

            Vector3 hitPos = CombatExecutor.WorldOfCell(mapLoader, cell); // sebelum efek (target bisa hilang)
            bool ok = AbilityExecutor.Execute(mapLoader, caster, ability, cell);
            WeaponDefinition hw = ok && ability.power != null ? ability.power.weapon : null;
            if (hw != null && hw.impactSound != null) AudioManager.PlaySfx(hw.impactSound, hw.impactVolume);
            if (ok && ability.hitFrames != null && ability.hitFrames.Length > 0) AttackAnimator.PlayHit(mapLoader, hitPos, ability.hitFrames, ability.hitFps, ability.hitSize);
        }

        /// <summary>Sel-sel yang bisa dicapai unit ini giliran ini (selain sel sekarang), sudah disaring sel tujuan yang sah. Null kalau tidak bisa bergerak.</summary>
        public Dictionary<Vector2Int, float> BotReachable(UnitView u)
        {
            if (!CanReallyMove(u) || u.owner != activeOwner) return null;
            UnitView prev = _selectedUnit;
            _selectedUnit = u; // MakeBlockedByOtherPredicate / IsCellOccupied bekerja terhadap unit terpilih
            try
            {
                var start = new Vector2Int(u.gridX, u.gridY);
                var reach = MovementRangeCalculator.CalculateReachable(mapLoader.CurrentMapData, database, start, u.GetCategory(),
                    u.GetRemainingMoveBudget(), MakeBlockedByOtherPredicate(u.owner), u.Definition.HasFixedStepCost);
                var result = new Dictionary<Vector2Int, float>();
                foreach (var kv in reach)
                {
                    if (kv.Key == start || !IsValidDestinationCell(kv.Key)) continue;
                    result[kv.Key] = kv.Value;
                }
                return result;
            }
            finally { _selectedUnit = prev; }
        }

        /// <summary>Gerakkan unit ke arah goal sejauh jatah geraknya (rute pemain biasa; tiba di bangunan yang bisa direbut = direbut). True kalau unit mulai bergerak.</summary>
        public bool BotMove(UnitView u, Vector2Int goal, out bool arrived) => AutoMoveToward(u, goal, out arrived);

        /// <summary>Unit ini bisa merebut bangunan itu dengan memasukinya.</summary>
        public static bool BotCanCapture(UnitView u, BuildingView b) => CanCaptureByEntering(b, u);
    }
}