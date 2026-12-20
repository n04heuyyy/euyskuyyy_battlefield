// UnitInteractionController.Attacks.cs
// Bagian dari UnitInteractionController (partial): target serang dan animasi serangan.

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
        // Target serang
        // --------------------------------------------------------------

        private void RefreshAttackIcons()
        {
            RefreshAttackIconsCore();
            RefreshBuildIcons();
        }

        [Header("Icon bangun / perbaiki")]
        [Tooltip("Icon di bangunan/unit sendiri yang bisa dilanjutkan dibangun atau diperbaiki builder terpilih (kosong = tidak tampil).")]
        public Sprite buildTargetSprite;

        // Target bangun/perbaiki di sel itu bagi unit builder terpilih: bangunan sendiri (sedang dibangun / rusak / terbakar) atau unit sendiri NON-infanteri yang rusak.
        private bool IsBuildTarget(UnitView builder, Vector2Int cell)
        {
            if (builder == null || builder.owner != activeOwner || !builder.CanActFromInside || builder.actionsRemaining <= 0 || builder.Definition == null || builder.Definition.repairPower <= 0) return false;
            if (Mathf.Abs(cell.x - builder.gridX) + Mathf.Abs(cell.y - builder.gridY) != 1) return false;
            UnitView u = mapLoader.GetUnitAt(cell);
            if (u != null)
                return u != builder && u.owner == builder.owner && u.currentHp > 0 && u.Definition != null && u.Definition.category != UnitCategory.Infantry && (u.currentHp < u.GetMaxHp() || u.HasRepairableStatus);
            BuildingView b = mapLoader.GetBuildingAt(cell);
            if (b == null) return false;
            if (b.owner != builder.owner || b.Definition == null || b.currentHp <= 0) return false;
            if (b.IsMine) return b.IsUnderConstruction; // ranjau: hanya selama masih dibangun
            return b.IsUnderConstruction || b.currentHp < b.Definition.maxHp || b.burningStacks > 0;
        }

        private void RefreshBuildIcons()
        {
            if (_activeAbility != null || _selectedUnit == null || mapLoader == null || mapLoader.CurrentMapData == null) return;
            var data = mapLoader.CurrentMapData;
            Vector2Int[] dirs = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };
            foreach (Vector2Int d in dirs)
            {
                Vector2Int cell = new Vector2Int(_selectedUnit.gridX, _selectedUnit.gridY) + d;
                if (cell.x < 0 || cell.y < 0 || cell.x >= data.mapWidth || cell.y >= data.mapHeight) continue;
                if (!IsBuildTarget(_selectedUnit, cell)) continue;
                Sprite sp = buildTargetSprite;
                GameObject icon = CreateIcon("BuildIcon", sp, mapLoader.GetWorldPosition(cell.x, cell.y, data.mapHeight), 0f, 5, 0.6f);
                var sr = icon != null ? icon.GetComponent<SpriteRenderer>() : null;
                _attackIconInstances.Add(icon);
            }
        }

        private void RefreshAttackIconsCore()
        {
            foreach (GameObject go in _attackIconInstances) if (go != null) Destroy(go);
            _attackIconInstances.Clear();
            _attackableCells = null;

            if (_activeAbility != null) return; // sedang memilih target ability: ikon serang biasa disembunyikan
            if (_selectedUnit == null || _selectedUnit.owner != activeOwner || _selectedUnit.actionsRemaining <= 0 || _selectedUnit.Definition == null) return;
            // Unit di dalam pembawa hanya boleh menyerang kalau pembawanya mengizinkan (allowAttackFromInside).
            if (_selectedUnit.IsGarrisoned && (_selectedUnit.Carrier == null || !_selectedUnit.Carrier.AllowsAttackFromInside)) return;

            var data = mapLoader.CurrentMapData;
            UnitDefinition def = _selectedUnit.Definition;
            HashSet<Vector2Int> candidates = AttackRangeCalculator.GetAttackableTiles(
                new Vector2Int(_selectedUnit.gridX, _selectedUnit.gridY),
                def.power.minAttackRange, def.power.maxAttackRange, data.mapWidth, data.mapHeight);

            _attackableCells = new HashSet<Vector2Int>();
            foreach (Vector2Int cell in candidates)
            {
                UnitView enemyUnit = VisibleUnitAt(cell, _selectedUnit.owner);
                BuildingView enemyBuilding = enemyUnit == null ? mapLoader.GetBuildingAt(cell) : null;
                if (enemyBuilding != null && enemyBuilding.IsMine) enemyBuilding = null; // ranjau tidak bisa diserang (hanya diinjak / dibersihkan lewat ability)
                if (enemyBuilding != null && enemyBuilding.Definition != null && enemyBuilding.Definition.IsTownCenter)
                {
                    var tcg = enemyBuilding.GetComponent<GarrisonContainer>();
                    if (tcg == null || tcg.Contents.Count == 0) enemyBuilding = null; // TC kosong tidak bisa diserang; berisi = serangan mengenai penghuni
                }
                if (enemyBuilding != null && !enemyBuilding.IsVisibleTo(_selectedUnit.owner)) enemyBuilding = null; // ranjau tersembunyi tidak bisa ditarget
                bool isEnemy = (enemyUnit != null && !GameSession.AreAllies(enemyUnit.owner, _selectedUnit.owner)) ||
                               (enemyBuilding != null && !GameSession.AreAllies(enemyBuilding.owner, _selectedUnit.owner));
                if (!isEnemy) continue;

                _attackableCells.Add(cell);
                Vector3 pos = mapLoader.GetWorldPosition(cell.x, cell.y, data.mapHeight);
                _attackIconInstances.Add(CreateIcon("AttackIcon", GetAttackSprite(), pos, 0f, 5, 0.6f));
            }
        }
    }
}
