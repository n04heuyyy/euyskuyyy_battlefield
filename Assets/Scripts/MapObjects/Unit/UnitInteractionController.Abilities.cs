// UnitInteractionController.Abilities.cs
// Bagian dari UnitInteractionController (partial): special ability: mode pilih target.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Tilemaps;
using MapTools;

namespace Game.Map
{
    public partial class UnitInteractionController
    {
        // --------------------------------------------------------------
        // Special ability: mode pilih target
        // --------------------------------------------------------------
        private AbilityDefinition _activeAbility;
        private HashSet<Vector2Int> _abilityCells;
        private readonly List<GameObject> _abilityIcons = new List<GameObject>();

        public AbilityDefinition ActiveAbility => _activeAbility;
        public event System.Action OnAbilityTargetingChanged;

        /// <summary>Mulai mode pilih target untuk ability unit terpilih. Panggil lagi dengan ability yang sama = batal.</summary>
        /// <summary>
        /// Pilih ability (toggle). Selalu bisa, juga untuk unit lawan / ability yang belum bisa dipakai: menampilkan jarak (biru, kalau > 1)
        /// dan sprite (icon ability) di target valid. Target hanya bisa diklik kalau ability benar-benar bisa dipakai (AbilityUsable).
        /// </summary>
        public bool BeginAbilityTargeting(AbilityDefinition ability)
        {
            if (_selectedUnit == null || ability == null) return false;
            if (_activeAbility == ability) { CancelAbilityTargeting(); return false; }

            ClearAbilityTargeting();
            _activeAbility = ability;
            _abilityUsable = _selectedUnit.owner == activeOwner && AbilityExecutor.CanUse(_selectedUnit, ability);
            _abilityCells = AbilityExecutor.GetTargetCells(mapLoader, _selectedUnit, ability);

            foreach (GameObject go in _attackIconInstances) if (go != null) Destroy(go);
            _attackIconInstances.Clear();
            _attackableCells = null;

            var data = mapLoader.CurrentMapData;
            Sprite sprite = ability.icon != null ? ability.icon : GetAttackSprite();
            if (_abilityUsable)
            foreach (Vector2Int c in _abilityCells)
            {
                Vector3 pos = mapLoader.GetWorldPosition(c.x, c.y, data.mapHeight);
                GameObject icon = CreateIcon("AbilityIcon", sprite, pos, 0f, 5, 0.6f);
                if (icon != null && ability.icon != null)
                {
                    // Sprite icon ability bisa berukuran apa saja: skala supaya muat ~0.6 sel.
                    float m = Mathf.Max(sprite.bounds.size.x, sprite.bounds.size.y);
                    Vector3 cs = mapLoader.grid != null ? mapLoader.grid.cellSize : Vector3.one;
                    if (m > 0.0001f) icon.transform.localScale = new Vector3(cs.x * 0.6f / m, cs.y * 0.6f / m, 1f);
                }
                var sr = icon != null ? icon.GetComponent<SpriteRenderer>() : null;
                if (sr != null && ability.icon == null) sr.color = ability.kind == AbilityKind.Damage ? Color.white : new Color(0.4f, 1f, 0.5f, 1f);
                if (sr != null && !_abilityUsable) sr.color = new Color(1f, 1f, 1f, 0.7f);
                _abilityIcons.Add(icon);
            }
            RefreshRangeOverlays();
            OnAbilityTargetingChanged?.Invoke();
            return true;
        }

        private bool _abilityUsable;
        /// <summary>Ability yang sedang dipilih benar-benar bisa dipakai sekarang (bukan sekadar preview).</summary>
        public bool AbilityUsable => _activeAbility != null && _abilityUsable;

        public void CancelAbilityTargeting()
        {
            if (_activeAbility == null) return;
            ClearAbilityTargeting();
            RefreshAttackIcons();
            RefreshRangeOverlays();
            OnAbilityTargetingChanged?.Invoke();
        }

        private void ClearAbilityTargeting()
        {
            _activeAbility = null;
            _abilityUsable = false;
            _abilityCells = null;
            foreach (GameObject go in _abilityIcons) if (go != null) Destroy(go);
            _abilityIcons.Clear();
        }

        private void TryUseAbility(Vector2Int cell)
        {
            AbilityDefinition ability = _activeAbility;
            UnitView caster = _selectedUnit;
            ClearAbilityTargeting();
            // Icon ability terbang ke target dulu (kecuali target = pemakai sendiri / tanpa icon), baru efeknya diterapkan.
            if (caster != null && ability != null && ability.showFlight && ability.icon != null
                && (cell.x != caster.gridX || cell.y != caster.gridY)
                && AbilityExecutor.CanUse(caster, ability) && AbilityExecutor.IsValidTarget(mapLoader, caster, ability, cell))
            {
                StartCoroutine(AbilityRoutine(caster, ability, cell));
                return;
            }
            FinishAbility(caster, ability, cell);
        }

        private System.Collections.IEnumerator AbilityRoutine(UnitView caster, AbilityDefinition ability, Vector2Int cell)
        {
            _attackBusy = true;
            if (!caster.IsGarrisoned && cell.x != caster.gridX) caster.SetFacing(cell.x > caster.gridX);
            // Suara senjata pada ability (power.weapon): tembak di awal, kena saat efek diterapkan. Animasi tetap memakai icon ability.
            WeaponDefinition aw = ability.power != null ? ability.power.weapon : null;
            if (aw != null && aw.fireSound != null) AudioManager.PlaySfx(aw.fireSound, aw.fireVolume);
            yield return AttackAnimator.Fly(mapLoader, new[] { ability.icon }, 1f, FxOrigin(caster), CombatExecutor.WorldOfCell(mapLoader, cell),
                ability.flightSize, ability.flightSpeed, ability.flightArc, ability.flightArcHeight, false, 0f, caster.transform,
                ability.flightConstantSpeed ? 0f : ability.flightSeconds);
            _attackBusy = false;
            if (caster != null && caster.currentHp > 0) FinishAbility(caster, ability, cell);
            else if (_selectedUnit == null || _selectedUnit.currentHp <= 0) Deselect();
        }

        private void FinishAbility(UnitView caster, AbilityDefinition ability, Vector2Int cell)
        {
            Vector3 hitPos = caster != null && ability != null ? CombatExecutor.WorldOfCell(mapLoader, cell) : Vector3.zero; // sebelum efek (target bisa hilang)
            bool ok = caster != null && ability != null && AbilityExecutor.Execute(mapLoader, caster, ability, cell);
            WeaponDefinition hw = ok && ability.power != null ? ability.power.weapon : null;
            if (hw != null && hw.impactSound != null) AudioManager.PlaySfx(hw.impactSound, hw.impactVolume);
            if (ok && ability.hitFrames != null && ability.hitFrames.Length > 0) AttackAnimator.PlayHit(mapLoader, hitPos, ability.hitFrames, ability.hitFps, ability.hitSize);

            if (_selectedUnit == null || _selectedUnit.currentHp <= 0) { Deselect(); return; }
            RefreshAttackIcons();
            ShowAttackRangeHighlight();
            OnAbilityTargetingChanged?.Invoke();
        }


        private bool _attackBusy;

        private void TryAttack(Vector2Int targetCell)
        {
            if (_selectedUnit == null || _attackBusy) return;
            WeaponDefinition w = _selectedUnit.Definition != null && _selectedUnit.Definition.power != null ? _selectedUnit.Definition.power.weapon : null;
            if (w != null && _selectedUnit.actionsRemaining > 0 && (w.fireSound != null || (w.visual != null && w.visual.HasMotion)))
            {
                StartCoroutine(AttackRoutine(_selectedUnit, targetCell, w));
                return;
            }
            TryAttackNow(_selectedUnit, targetCell);
        }

        /// <summary>Titik asal animasi: posisi unit, atau posisi pembawa kalau unit sedang di dalamnya.</summary>
        private static Vector3 FxOrigin(UnitView u)
        {
            return u.IsGarrisoned && u.Carrier != null ? u.Carrier.transform.position : u.transform.position;
        }

        // Tembakan: suara tembak (selalu terdengar, penuh) + animasi (lunge / sprite serang / proyektil). Damage, popup, suara & sprite kena
        // diterapkan tepat saat "kena" (proyektil tiba / puncak lunge / setelah fireLeadSeconds).
        private System.Collections.IEnumerator AttackRoutine(UnitView shooter, Vector2Int targetCell, WeaponDefinition w)
        {
            _attackBusy = true;
            if (w.fireSound != null) AudioManager.PlaySfx(w.fireSound, w.fireVolume);
            AttackVisual v = w.visual;
            bool inside = shooter.IsGarrisoned;
            if (v != null && v.HasMotion && !inside && targetCell.x != shooter.gridX) shooter.SetFacing(targetCell.x > shooter.gridX);
            Vector3 from = FxOrigin(shooter);
            // Lempar hasil dulu: kalau meleset animasi menuju sel dampak, bukan target asli.
            CombatExecutor.ShotPlan plan = CombatExecutor.PlanShot(mapLoader, shooter.Definition.power, shooter.GetPowerDelta(), targetCell);
            Vector3 to = CombatExecutor.WorldOfCell(mapLoader, plan != null ? plan.ImpactCell : targetCell);
            // Dari dalam bangunan: sprite unit disembunyikan, jadi lunge dimainkan pada salinan sementara sprite unit di sel bangunan.
            GameObject ghost = null;
            Transform lungeTarget = inside ? null : shooter.transform;
            if (inside && v != null && v.lunge && shooter.Definition != null)
            {
                Sprite sp = shooter.Definition.GetSpriteForOwner(shooter.owner);
                if (sp != null)
                {
                    ghost = new GameObject("LungeGhost");
                    ghost.transform.position = from;
                    ghost.transform.localScale = shooter.transform.localScale;
                    var gsr = ghost.AddComponent<SpriteRenderer>();
                    gsr.sprite = sp;
                    gsr.flipX = to.x < from.x;
                    SpriteRenderer own = shooter.SpriteRenderer;
                    gsr.sortingLayerID = own != null ? own.sortingLayerID : 0;
                    gsr.sortingOrder = (own != null ? own.sortingOrder : 0) + AttackAnimator.BaseSortingOrder;
                    lungeTarget = ghost.transform;
                }
            }
            yield return AttackAnimator.PlayShot(mapLoader, lungeTarget, from, to, v, w.fireLeadSeconds,
                () => { if (shooter != null && shooter.currentHp > 0) TryAttackNow(shooter, targetCell, plan); });
            if (ghost != null) Destroy(ghost);
            _attackBusy = false;
        }

        private void TryAttackNow(UnitView shooter, Vector2Int targetCell, CombatExecutor.ShotPlan plan = null)
        {
            if (shooter == null) return;
            CombatExecutor.ExecuteAttack(mapLoader, shooter, targetCell, plan);

            // Penyerang bisa mati karena balasan serangan (counter attack) - kalau begitu tidak
            // ada lagi yang bisa dikendalikan/ditampilkan jangkauannya, langsung batalkan seleksi.
            if (_selectedUnit == null || _selectedUnit.currentHp <= 0)
            {
                Deselect();
                return;
            }

            RefreshAttackIcons();
            ShowAttackRangeHighlight();
        }
    }
}
