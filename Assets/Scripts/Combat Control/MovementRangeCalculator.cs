// MovementRangeCalculator.cs
// Letakkan di: Assets/Scripts/Map/MovementRangeCalculator.cs (folder mana pun di luar "Editor")
//
// RUMUS (sesuai spesifikasi): biaya untuk melangkah SATU sel dihitung dari terrain sel yang
// SEDANG DITEMPATI unit saat ini (bukan sel tujuan) = TerrainTypeDefinition.moveCost sel itu,
// dikali TerrainObjectDefinition.moveCostMultiplier (hasil ResolveModifier) kalau sel itu punya
// terrain object. Contoh: base terrain grass/sand/snow moveCost = 1 ("plains", 100% speed).
// Forest & Trench sebagai TerrainObjectDefinition diisi defaultMoveCostMultiplier = 2
// (setara 50% speed, 2x lebih lambat). Road diisi defaultMoveCostMultiplier = 0.8
// (setara 125% speed, lebih cepat). Contoh hitungan lengkap ada di percakapan desain awal.
//
// Pergerakan HANYA ortogonal (4 arah), sesuai spesifikasi.
//
// BLOCKING BERBASIS PEMILIK: semua method di bawah menerima parameter opsional
// "isBlockedByOther" - sebuah delegate (Vector2Int cell) -> bool, TRUE kalau sel itu ditempati
// unit/building milik OWNER LAIN (musuh) sehingga tidak bisa DILEWATI SAMA SEKALI (bukan cuma
// tidak valid sebagai tujuan akhir). Sel yang ditempati unit/building MILIK SENDIRI TETAP BISA
// dilewati untuk transit (cuma tidak valid sebagai tujuan akhir - itu dicek terpisah di level
// pemanggil, misal lewat GetUnitAt(cell)==null). Sengaja pakai delegate (bukan referensi
// langsung ke GridMapLoader/UnitView) supaya class ini tetap independen dan gampang dites.
// Kosongkan (null) parameter ini kalau tidak perlu occupancy-aware blocking sama sekali.

using System;
using System.Collections.Generic;
using UnityEngine;
using MapTools;

namespace Game.Map
{
    public static class MovementRangeCalculator
    {
        private static readonly Vector2Int[] OrthogonalDirections =
        {
            new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1)
        };

        /// <summary>
        /// Hitung semua sel yang bisa dicapai dari startCell dengan speed budget tertentu.
        /// Key hasil = koordinat sel (x,y sesuai data JSON, y=0 baris teratas, sama seperti
        /// UnitPlacement.x/y). Value = total biaya yang terpakai untuk sampai ke sel tsb
        /// (bukan sisa speed). startCell sendiri selalu ada di hasil dengan cost 0.
        /// </summary>
        public static Dictionary<Vector2Int, float> CalculateReachable(
            GameMapData mapData, GameDatabase database, Vector2Int startCell, UnitCategory category, float speed,
            Func<Vector2Int, bool> isBlockedByOther = null, bool fixedStepCost = false)
        {
            return CalculateReachableWithPath(mapData, database, startCell, category, speed, out _, isBlockedByOther, fixedStepCost);
        }

        /// <summary>
        /// Sama seperti CalculateReachable, tapi juga mengembalikan cameFrom (parent tiap sel
        /// dalam jalur termurah dari startCell) supaya jalurnya bisa direkonstruksi lewat
        /// ReconstructPath. Dipakai untuk preview arah gerak & animasi jalan unit.
        /// </summary>
        public static Dictionary<Vector2Int, float> CalculateReachableWithPath(
            GameMapData mapData, GameDatabase database, Vector2Int startCell, UnitCategory category, float speed,
            out Dictionary<Vector2Int, Vector2Int> cameFrom, Func<Vector2Int, bool> isBlockedByOther = null, bool fixedStepCost = false)
        {
            var costSoFar = new Dictionary<Vector2Int, float> { [startCell] = 0f };
            cameFrom = new Dictionary<Vector2Int, Vector2Int>();
            var frontier = new List<Vector2Int> { startCell };

            while (frontier.Count > 0)
            {
                // Dijkstra sederhana: ambil node dengan cost terkecil dari frontier.
                // Cukup cepat untuk ukuran peta turn-based strategy biasa (puluhan x puluhan sel);
                // kalau nanti map jadi sangat besar, ganti frontier ini dengan priority queue.
                int bestIndex = 0;
                for (int i = 1; i < frontier.Count; i++)
                {
                    if (costSoFar[frontier[i]] < costSoFar[frontier[bestIndex]]) bestIndex = i;
                }
                Vector2Int current = frontier[bestIndex];
                frontier.RemoveAt(bestIndex);

                float currentCost = costSoFar[current];
                float stepCost = GetLeaveCost(mapData, database, current, category, isBlockedByOther, fixedStepCost);
                if (float.IsPositiveInfinity(stepCost)) continue; // sel ini sendiri tidak bisa dilewati lebih jauh (blocked)

                foreach (Vector2Int dir in OrthogonalDirections)
                {
                    Vector2Int next = current + dir;
                    if (!IsInsideMap(mapData, next)) continue;

                    float newCost = currentCost + stepCost;
                    if (newCost > speed + 0.0001f) continue; // tidak cukup speed untuk melangkah ke sana

                    TerrainMovementResult result = ResolveCell(mapData, database, next, category, isBlockedByOther, fixedStepCost);
                    if (!result.canEnter) continue;

                    if (!costSoFar.TryGetValue(next, out float existingCost) || newCost < existingCost)
                    {
                        costSoFar[next] = newCost;
                        cameFrom[next] = current;
                        frontier.Add(next);
                    }
                }
            }

            return costSoFar;
        }

        /// <summary>Rekonstruksi jalur dari startCell ke destinationCell (urut dari start ke tujuan), pakai hasil cameFrom dari CalculateReachableWithPath. Null kalau destinationCell tidak reachable.</summary>
        public static List<Vector2Int> ReconstructPath(Vector2Int startCell, Vector2Int destinationCell, Dictionary<Vector2Int, Vector2Int> cameFrom)
        {
            if (destinationCell == startCell) return new List<Vector2Int> { startCell };
            if (!cameFrom.ContainsKey(destinationCell)) return null;

            var path = new List<Vector2Int> { destinationCell };
            Vector2Int current = destinationCell;
            while (current != startCell)
            {
                current = cameFrom[current];
                path.Add(current);
            }
            path.Reverse();
            return path;
        }

        /// <summary>
        /// Validasi apakah sebuah jalur (misal hasil drag custom klik kanan, bukan hasil
        /// pathfinding otomatis) benar-benar bisa dilewati unit dengan speedBudget yang
        /// diberikan. Pakai rumus biaya PERSIS SAMA dengan CalculateReachable, supaya hasil
        /// validasi konsisten dengan jangkauan gerak yang sudah dihitung & ditampilkan.
        /// Return false kalau: ada langkah yang tidak ortogonal/tidak persis 1 sel, ada sel di
        /// tengah jalan yang tidak bisa dimasuki/diblokir owner lain, total biaya melebihi
        /// speedBudget, atau sel tujuan akhir diduduki (dicek lewat isOccupied, boleh null kalau
        /// tidak perlu dicek - biasanya beda dari isBlockedByOther karena tujuan akhir harus
        /// benar-benar kosong meski milik sendiri, bukan cuma bukan-musuh).
        /// </summary>
        public static bool ValidatePath(
            GameMapData mapData, GameDatabase database, List<Vector2Int> path, UnitCategory category,
            float speedBudget, Func<Vector2Int, bool> isOccupied = null, Func<Vector2Int, bool> isBlockedByOther = null, bool fixedStepCost = false)
        {
            if (path == null || path.Count < 2) return false;

            float totalCost = 0f;
            for (int i = 0; i < path.Count - 1; i++)
            {
                Vector2Int from = path[i];
                Vector2Int to = path[i + 1];

                if (Mathf.Abs(to.x - from.x) + Mathf.Abs(to.y - from.y) != 1) return false; // harus ortogonal, persis 1 sel

                TerrainMovementResult fromResult = ResolveCell(mapData, database, from, category, isBlockedByOther, fixedStepCost);
                if (!fromResult.canEnter) return false;

                totalCost += fromResult.moveCost;
                if (totalCost > speedBudget + 0.0001f) return false;

                TerrainMovementResult toResult = ResolveCell(mapData, database, to, category, isBlockedByOther, fixedStepCost);
                if (!toResult.canEnter) return false;
            }

            Vector2Int destination = path[path.Count - 1];
            if (isOccupied != null && isOccupied(destination)) return false;

            return true;
        }

        /// <summary>Total biaya jalur (jumlah biaya meninggalkan tiap sel kecuali sel terakhir). Dipakai untuk sisa gerak setelah terputus ranjau.</summary>
        public static float PathCost(GameMapData mapData, GameDatabase database, List<Vector2Int> path, UnitCategory category,
            Func<Vector2Int, bool> isBlockedByOther = null, bool fixedStepCost = false)
        {
            float total = 0f;
            if (path == null) return total;
            for (int i = 0; i < path.Count - 1; i++)
            {
                TerrainMovementResult r = ResolveCell(mapData, database, path[i], category, isBlockedByOther, fixedStepCost);
                if (r.canEnter) total += r.moveCost;
            }
            return total;
        }

        private static float GetLeaveCost(GameMapData mapData, GameDatabase database, Vector2Int cell, UnitCategory category, Func<Vector2Int, bool> isBlockedByOther, bool fixedStepCost)
        {
            TerrainMovementResult result = ResolveCell(mapData, database, cell, category, isBlockedByOther, fixedStepCost);
            return result.canEnter ? result.moveCost : float.PositiveInfinity;
        }

        private static TerrainMovementResult ResolveCell(GameMapData mapData, GameDatabase database, Vector2Int cell, UnitCategory category, Func<Vector2Int, bool> isBlockedByOther, bool fixedStepCost = false)
        {
            if (isBlockedByOther != null && isBlockedByOther(cell)) return TerrainMovementResult.Blocked;

            // Jembatan yang sudah jadi: sel bisa dilewati siapa pun (biaya 1), apa pun terrain di bawahnya.
            BuildingView bridge = GridMapLoader.Current != null ? GridMapLoader.Current.GetBuildingAt(cell) : null;
            if (bridge != null && bridge.IsBridge && bridge.currentHp > 0 && !bridge.IsUnderConstruction)
                return new TerrainMovementResult { canEnter = true, moveCost = 1f };

            string baseId = mapData.baseTerrain[cell.y][cell.x];
            string objId = mapData.terrainObjects != null ? mapData.terrainObjects[cell.y][cell.x] : "";
            TerrainMovementResult resolved = database.ResolveMovement(baseId, objId, category);
            if (fixedStepCost && resolved.canEnter) resolved.moveCost = 1f; // towed artillery: biaya langkah selalu 1
            return resolved;
        }

        private static bool IsInsideMap(GameMapData mapData, Vector2Int cell)
        {
            return cell.x >= 0 && cell.x < mapData.mapWidth && cell.y >= 0 && cell.y < mapData.mapHeight;
        }
    }
}