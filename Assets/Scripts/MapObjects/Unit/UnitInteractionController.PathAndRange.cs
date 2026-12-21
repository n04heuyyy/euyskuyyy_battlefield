// UnitInteractionController.PathAndRange.cs
// Bagian dari UnitInteractionController (partial): area gerak, overlay jangkauan, dan preview jalur.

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
        // Area gerak
        // --------------------------------------------------------------

        private void ShowMoveRangeHighlight()
        {
            if (moveRangeTilemap == null || _reachableCells == null) return;

            Vector2Int selfCell = new Vector2Int(_selectedUnit.gridX, _selectedUnit.gridY);
            var destinations = new List<Vector2Int>();
            foreach (Vector2Int cell in _reachableCells.Keys)
            {
                if (cell == selfCell) continue;
                if (!IsValidDestinationCell(cell)) continue; // sudah ditempati (unit/building) dan bukan tempat masuk, bukan tujuan valid
                destinations.Add(cell);
            }
            Overlay.ShowMove(destinations);
        }

        /// <summary>
        /// Kotak MERAH yang menandai BATAS TERLUAR jangkauan serang maksimal saja (sel-sel yang
        /// jaraknya persis maxAttackRange - bagian dalamnya tidak ditandai, dan bukan cuma sel
        /// yang kebetulan ada musuhnya seperti icon target di RefreshAttackIcons) - untuk unit
        /// dengan maxAttackRange >= 2. Ditampilkan untuk SIAPA PUN yang dipilih (termasuk unit
        /// lawan, sekadar informasi jangkauan ancaman), bukan cuma unit sendiri.
        /// overridePosition dipakai saat preview jalur gerak (lihat ShowPathPreview / drag custom
        /// path) - supaya kotak menunjukkan jangkauan DARI TUJUAN yang sedang di-preview, bukan
        /// dari posisi unit saat ini, sesuai "ditandai baik ketika di tempat maupun mau bergerak".
        /// </summary>
        private void ShowAttackRangeHighlight(Vector2Int? overridePosition = null)
        {
            RefreshRangeOverlays(overridePosition);
            if (attackRangeTilemap == null) return;
            attackRangeTilemap.ClearAllTiles();

            if (_selectedUnit == null || _selectedUnit.Definition == null) return;

            bool isOwnUnit = _selectedUnit.owner == activeOwner;
            if (isOwnUnit && _selectedUnit.actionsRemaining <= 0) return; // sudah habis jatah serang giliran ini - jangan tampilkan lagi

            UnitDefinition def = _selectedUnit.Definition;
            if (def.power.maxAttackRange < 2) return;

            var data = mapLoader.CurrentMapData;
            Vector2Int fromCell = overridePosition ?? new Vector2Int(_selectedUnit.gridX, _selectedUnit.gridY);
            HashSet<Vector2Int> fullRange = AttackRangeCalculator.GetAttackableTiles(
                fromCell, def.power.minAttackRange, def.power.maxAttackRange, data.mapWidth, data.mapHeight);

            // Hanya batas TERLUAR (jarak Manhattan persis = maxAttackRange) - bagian dalam sengaja tidak ditandai supaya layar tidak penuh warna merah.
            Overlay.ShowAttackBorder(fullRange, fromCell, def.power.maxAttackRange);
        }

        // ---------------- Overlay jangkauan: aura (kuning) & special ability (biru) ----------------
        [Header("Jangkauan aura & ability")]
        [SerializeField] private Color auraRangeColor = new Color(1f, 0.9f, 0.2f, 0.35f);
        [SerializeField] private Color abilityRangeColor = new Color(0.3f, 0.6f, 1f, 0.35f);

        /// <summary>Gambar ulang jangkauan aura unit terpilih (kuning) dan ability yang sedang dipilih (biru). Jarak 1 (bersebelahan) tidak digambar.</summary>
        private void RefreshRangeOverlays(Vector2Int? overridePosition = null)
        {
            if (!Overlay.BeginRings()) return;
            if (_selectedUnit == null || _selectedUnit.Definition == null) return;

            Vector2Int from = overridePosition ?? new Vector2Int(_selectedUnit.gridX, _selectedUnit.gridY);
            var auras = _selectedUnit.Definition.activeEffects;
            if (auras != null)
            {
                foreach (AuraEffect a in auras)
                    if (a != null && a.radius >= 2) Overlay.DrawAuraRing(from, a.radius);
            }
            if (_activeAbility != null && _activeAbility.maxRange >= 2)
                Overlay.DrawAbilityRing(new Vector2Int(_selectedUnit.gridX, _selectedUnit.gridY), _activeAbility.maxRange);
        }

        // --------------------------------------------------------------
        // Preview jalur & konfirmasi gerak
        // --------------------------------------------------------------

        private void ShowPathPreview(Vector2Int destination)
        {
            _pendingDestination = destination;
            _activeCustomPath = null; // tujuan lewat klik biasa selalu pakai rute hasil pathfinding, bukan sisa custom path sebelumnya

            Vector2Int from = new Vector2Int(_selectedUnit.gridX, _selectedUnit.gridY);
            List<Vector2Int> path = MovementRangeCalculator.ReconstructPath(from, destination, _cameFrom);
            RenderPathPreview(path);
            ShowAttackRangeHighlight(destination);
        }

        /// <summary>Gambar dot+arrow untuk sebuah path (dipakai baik untuk rute hasil pathfinding normal maupun custom path hasil drag klik kanan).</summary>
        private void RenderPathPreview(List<Vector2Int> path)
        {
            foreach (GameObject go in _pathPreviewInstances) if (go != null) Destroy(go);
            _pathPreviewInstances.Clear();

            if (path == null || path.Count < 2) return; // tidak ada jalur valid

            // Titik di SETIAP sel perantara (semua kecuali sel awal unit & sel tujuan akhir).
            for (int i = 1; i < path.Count - 1; i++)
            {
                Vector3 dotPos = mapLoader.GetWorldPosition(path[i].x, path[i].y, mapLoader.CurrentMapData.mapHeight);
                _pathPreviewInstances.Add(CreateIcon("PathDot", GetDotSprite(), dotPos, 0f, 5, dotSizeMultiplier));
            }

            // Arrow di sel tujuan akhir, arahnya dari LANGKAH TERAKHIR jalur (bukan garis lurus start->tujuan).
            Vector2Int lastStep = path[path.Count - 1] - path[path.Count - 2];
            float angle = DirectionToAngle(lastStep);
            Vector3 destPos = mapLoader.GetWorldPosition(path[path.Count - 1].x, path[path.Count - 1].y, mapLoader.CurrentMapData.mapHeight);
            _pathPreviewInstances.Add(CreateIcon("PathArrow", GetArrowSprite(), destPos, angle, 5, arrowSizeMultiplier));
        }
    }
}
