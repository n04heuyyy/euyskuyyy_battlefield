// AttackRangeCalculator.cs
// Letakkan di: Assets/Scripts/Map/AttackRangeCalculator.cs (folder mana pun di luar "Editor")
//
// Jarak dihitung pakai Manhattan distance (|dx| + |dy|), konsisten dengan pergerakan yang
// hanya ortogonal. Kalau desainnya ternyata mau jarak serang dihitung Chebyshev (termasuk
// diagonal dihitung 1 langkah), tinggal ganti rumus distance di GetAttackableTiles.

using System.Collections.Generic;
using UnityEngine;

namespace Game.Map
{
    public static class AttackRangeCalculator
    {
        /// <summary>Sel-sel yang bisa diserang dari satu posisi tertentu, dalam rentang [minRange, maxRange].</summary>
        public static HashSet<Vector2Int> GetAttackableTiles(Vector2Int fromCell, int minRange, int maxRange, int mapWidth, int mapHeight)
        {
            var result = new HashSet<Vector2Int>();
            for (int dx = -maxRange; dx <= maxRange; dx++)
            {
                for (int dy = -maxRange; dy <= maxRange; dy++)
                {
                    if (dx == 0 && dy == 0) continue;

                    int distance = Mathf.Abs(dx) + Mathf.Abs(dy);
                    if (distance < minRange || distance > maxRange) continue;

                    Vector2Int cell = fromCell + new Vector2Int(dx, dy);
                    if (cell.x < 0 || cell.x >= mapWidth || cell.y < 0 || cell.y >= mapHeight) continue;

                    result.Add(cell);
                }
            }
            return result;
        }

        /// <summary>
        /// Gabungan area serang dari setiap sel yang bisa dicapai unit (hasil MovementRangeCalculator),
        /// dipakai untuk menandai "threat range" - sel mana saja yang bisa diserang setelah unit bergerak.
        /// </summary>
        public static HashSet<Vector2Int> GetAttackableTilesFromReachable(
            IEnumerable<Vector2Int> reachableCells, int minRange, int maxRange, int mapWidth, int mapHeight)
        {
            var result = new HashSet<Vector2Int>();
            foreach (Vector2Int cell in reachableCells)
            {
                result.UnionWith(GetAttackableTiles(cell, minRange, maxRange, mapWidth, mapHeight));
            }
            return result;
        }
    }
}