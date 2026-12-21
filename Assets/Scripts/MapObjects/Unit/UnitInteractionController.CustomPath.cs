// UnitInteractionController.CustomPath.cs
// Bagian dari UnitInteractionController (partial): custom path (drag klik kanan) dan konfirmasi gerak.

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
        // Custom path (drag klik kanan)
        // --------------------------------------------------------------

        /// <summary>Path hasil drag klik kanan yang SUDAH tervalidasi. Kalau ada isinya, ConfirmMove pakai ini alih-alih hasil ReconstructPath ulang.</summary>
        private List<Vector2Int> _activeCustomPath;
        private List<Vector2Int> _customPathDraft;

        private static bool IsPointerOverUI()
        {
            return UIPointerUtility.IsPointerOverBlockingUI();
        }

        private void HandleRightClickDrag()
        {
            bool canDrawCustomPath = _selectedUnit != null && _selectedUnit.owner == activeOwner && _selectedUnit.CanMoveThisTurn;

            if (Mouse.current.rightButton.wasPressedThisFrame)
            {
                if (!canDrawCustomPath || IsPointerOverUI()) return;
                _customPathDraft = new List<Vector2Int> { new Vector2Int(_selectedUnit.gridX, _selectedUnit.gridY) };
                return;
            }

            if (_customPathDraft == null) return;

            if (!canDrawCustomPath)
            {
                // Unit yang sedang digambar rutenya berubah/hilang di tengah drag (misal giliran
                // berpindah, atau unit sudah bergerak lewat cara lain) - batalkan draft.
                _customPathDraft = null;
                return;
            }

            if (Mouse.current.rightButton.isPressed)
            {
                Vector2Int? cell = GetCellUnderMouse();
                if (cell.HasValue) TryAppendCustomPathCell(cell.Value);
            }

            if (Mouse.current.rightButton.wasReleasedThisFrame)
            {
                FinalizeCustomPath(_customPathDraft);
                _customPathDraft = null;
            }
        }

        private void TryAppendCustomPathCell(Vector2Int cell)
        {
            if (_customPathDraft.Count == 0) return;
            Vector2Int last = _customPathDraft[_customPathDraft.Count - 1];
            if (cell == last) return;

            // Dukung "undo" langkah terakhir kalau mouse digeser balik ke sel sebelumnya di draft
            // (natural buat drag-path, mirip Advance Wars/Wargroove).
            if (_customPathDraft.Count >= 2 && cell == _customPathDraft[_customPathDraft.Count - 2])
            {
                _customPathDraft.RemoveAt(_customPathDraft.Count - 1);
                RenderPathPreview(_customPathDraft);
                ShowAttackRangeHighlight(_customPathDraft[_customPathDraft.Count - 1]);
                return;
            }

            bool isAdjacent = Mathf.Abs(cell.x - last.x) + Mathf.Abs(cell.y - last.y) == 1;
            if (!isAdjacent) return; // mouse lompat terlalu jauh dalam 1 frame (drag cepat) - diabaikan, bukan diinterpolasi
            if (!IsInsideMap(cell)) return;
            if (_customPathDraft.Contains(cell)) return; // hindari loop balik ke sel yang sudah dilewati

            _customPathDraft.Add(cell);
            // Preview LIVE sambil drag - BELUM divalidasi cost/terrain di sini, validasi penuh
            // baru dilakukan di FinalizeCustomPath saat tombol kanan dilepas.
            RenderPathPreview(_customPathDraft);
            ShowAttackRangeHighlight(cell);
        }

        private void FinalizeCustomPath(List<Vector2Int> customPath)
        {
            if (_selectedUnit == null || customPath == null || customPath.Count < 2) return;

            Vector2Int destination = customPath[customPath.Count - 1];

            if (ValidateCustomPath(customPath))
            {
                _pendingDestination = destination;
                _activeCustomPath = customPath;
                RenderPathPreview(customPath);
                ShowAttackRangeHighlight(destination);
            }
            else if (_reachableCells != null && _reachableCells.ContainsKey(destination) && IsValidDestinationCell(destination))
            {
                // Rute custom TIDAK valid (kehabisan speed / lewat terrain terlarang / dsb) -
                // fallback ke rute ASLI hasil pathfinding normal menuju titik yang sama.
                ShowPathPreview(destination);
            }
            // Kalau destinasi bahkan tidak reachable sama sekali lewat jalur normal, biarkan
            // preview sebelumnya (kalau ada) tetap seperti semula - jangan ubah apa pun.
        }

        /// <summary>Cek apakah sebuah custom path valid: tiap sel bisa dimasuki (tidak diblokir terrain/unit-building MUSUH), sel tujuan akhir tidak ditempati siapa pun, dan total biayanya tidak melebihi speed unit.</summary>
        private bool ValidateCustomPath(List<Vector2Int> path)
        {
            if (_selectedUnit == null || _selectedUnit.Definition == null) return false;

            return MovementRangeCalculator.ValidatePath(
                mapLoader.CurrentMapData, database, path, _selectedUnit.GetCategory(), _selectedUnit.GetRemainingMoveBudget(),
                isOccupied: cell => VisibleUnitAt(cell, _selectedUnit.owner) != null && GetLoadTarget(cell) == null,
                isBlockedByOther: MakeBlockedByOtherPredicate(_selectedUnit.owner), fixedStepCost: _selectedUnit.Definition.HasFixedStepCost);
        }

        private bool IsInsideMap(Vector2Int cell)
        {
            var data = mapLoader.CurrentMapData;
            return cell.x >= 0 && cell.x < data.mapWidth && cell.y >= 0 && cell.y < data.mapHeight;
        }

        /// <summary>
        /// Sudut rotasi Z untuk arrow yang default menghadap ATAS (layar). delta di sini dalam
        /// RUANG DATA (y=0 baris teratas, sama seperti GameMapData) - karena DataToCell membalik
        /// sumbu Y ke world space, delta.y > 0 (turun di data) berarti VISUAL turun di layar,
        /// dan delta.y < 0 (naik di data) berarti visual naik di layar.
        /// </summary>
        private float DirectionToAngle(Vector2Int delta)
        {
            if (delta.x > 0) return -90f; // kanan
            if (delta.x < 0) return 90f;  // kiri
            return delta.y > 0 ? 180f : 0f; // bawah (layar) : atas (layar)
        }

        /// <summary>Unit menginjak ranjau musuh: terkena damage, ranjau hilang, sisa gerak (kalau ada) tetap bisa dipakai.</summary>
        private void TriggerMine(UnitView unit, BuildingView mine, float spentCost)
        {
            if (unit == null) return;
            Vector2Int mineCell = new Vector2Int(mine.gridX, mine.gridY);
            BuildingDefinition mdef = mine.Definition;

            bool unfinished = mine.IsUnderConstruction; // ranjau yang masih dibangun: tidak meledak (tanpa damage), hanya menghentikan gerakan lalu hilang
            int raw = mdef != null && !unfinished ? mdef.mineDamage : 0;
            int armor = mdef != null ? unit.GetEffectiveArmor().GetArmor(mdef.mineDamageType) : 0;
            int damage = raw > 0 ? Mathf.Max(CombatResolver.MinimumDamage, raw - armor) : 0;

            mine.TakeDamage(mine.currentHp);
            mapLoader.RemoveBuilding(mine, mineCell);

            if (!unfinished)
            {
                GameAudioSettings.PlayMine(); // hanya ranjau jadi yang berbunyi
                if (mdef != null)
                {
                    Vector3 minePos = mapLoader.GetWorldPosition(mineCell.x, mineCell.y, mapLoader.CurrentMapData.mapHeight);
                    if (mdef.mineUseRenderedHit) AttackAnimator.PlayRenderedHit(mapLoader, minePos, mdef.mineHitSize, mdef.mineRenderedHitColor, mdef.mineRenderedHitSeconds);
                    else AttackAnimator.PlayHit(mapLoader, minePos, mdef.mineHitFrames, mdef.mineHitFps, mdef.mineHitSize); // kosong = tidak ada efek
                }
                DamagePopup.Spawn(unit.transform.position, damage, damage > 0 ? DamagePopup.NormalColor : DamagePopup.ZeroColor);
                unit.TakeDamage(damage);
            }
            if (unit.currentHp <= 0)
            {
                mapLoader.RemoveUnit(unit, new Vector2Int(unit.gridX, unit.gridY));
                if (_selectedUnit == unit) Deselect();
                return;
            }

            FinishInterruptedMove(unit, spentCost);
        }

        /// <summary>
        /// Gerakan terputus di tengah jalan (ranjau / terhalang unit tersembunyi): bukan gerakan penuh, jadi jatah gerak belum habis;
        /// hanya biaya yang sudah ditempuh terpakai. Unit bertag movementUsesAction tetap kehilangan 1 aksi untuk gerakan apa pun
        /// (sudah dikurangi di ConfirmMove, tidak dikembalikan): kalau aksi habis, sisa gerak tidak bisa dipakai (lihat CanMoveThisTurn).
        /// </summary>
        private void FinishInterruptedMove(UnitView unit, float spentCost)
        {
            if (unit == null) return;
            unit.movementSpentThisTurn += spentCost;
            unit.hasMovedThisTurn = unit.GetRemainingMoveBudget() <= 0.0001f;
            if (_selectedUnit == unit) SelectUnit(unit);
        }

        /// <summary>
        /// Gerakkan unit otomatis ke arah target (waypoint) sejauh jatah geraknya giliran ini. Rute = pathfinding biasa; kalau target
        /// tidak terjangkau, menuju sel terjangkau terdekat. arrived = unit sudah di target (atau tiba di sana lewat gerakan ini).
        /// Return true kalau unit benar-benar mulai bergerak.
        /// </summary>
        public bool AutoMoveToward(UnitView unit, Vector2Int target, out bool arrived)
        {
            arrived = false;
            if (unit == null || unit.Definition == null || unit.currentHp <= 0 || unit.IsMoving || unit.owner != activeOwner) return false;
            if (mapLoader == null || mapLoader.CurrentMapData == null) return false;

            Vector2Int from = new Vector2Int(unit.gridX, unit.gridY);
            if (from == target) { arrived = true; return false; }
            if (!unit.CanMoveThisTurn) return false;
            float budget = unit.GetRemainingMoveBudget();
            if (budget <= 0.0001f) return false;

            UnitView prev = _selectedUnit;
            _selectedUnit = unit; // GetLoadTarget / ConfirmMove bekerja terhadap unit terpilih
            try
            {
                Dictionary<Vector2Int, Vector2Int> cameFrom;
                Dictionary<Vector2Int, float> all = MovementRangeCalculator.CalculateReachableWithPath(
                    mapLoader.CurrentMapData, database, from, unit.GetCategory(), 500f, out cameFrom,
                    MakeBlockedByOtherPredicate(unit.owner), unit.Definition.HasFixedStepCost);

                Vector2Int goal = target;
                if (!all.ContainsKey(target))
                {
                    // Target tak terjangkau (terhalang / ditempati musuh): menuju sel terjangkau yang paling dekat dengannya.
                    int bestDist = int.MaxValue; float bestCost = float.MaxValue; goal = from;
                    foreach (var kv in all)
                    {
                        int dist = Mathf.Abs(kv.Key.x - target.x) + Mathf.Abs(kv.Key.y - target.y);
                        if (dist < bestDist || (dist == bestDist && kv.Value < bestCost)) { bestDist = dist; bestCost = kv.Value; goal = kv.Key; }
                    }
                }
                if (goal == from) return false;

                List<Vector2Int> path = MovementRangeCalculator.ReconstructPath(from, goal, cameFrom);
                if (path == null || path.Count < 2) return false;

                int best = -1;
                for (int k = path.Count - 1; k >= 1; k--)
                {
                    if (all[path[k]] > budget + 0.0001f) continue;
                    if (!IsValidDestinationCell(path[k])) continue;
                    best = k;
                    break;
                }
                if (best < 1) return false;

                path = path.GetRange(0, best + 1);
                Vector2Int dest = path[best];
                arrived = dest == target;
                _activeCustomPath = path;
                ConfirmMove(dest);
                return true;
            }
            finally
            {
                _selectedUnit = prev;
            }
        }

        private void ConfirmMove(Vector2Int destination)
        {
            Vector2Int oldCell = new Vector2Int(_selectedUnit.gridX, _selectedUnit.gridY);
            List<Vector2Int> path = _activeCustomPath ?? MovementRangeCalculator.ReconstructPath(oldCell, destination, _cameFrom);
            _activeCustomPath = null;

            // Gerakan bisa terputus di tengah jalur oleh: (a) ranjau musuh (termasuk yang masih dibangun): berhenti TEPAT di sel ranjau,
            // atau (b) unit musuh tersembunyi yang tidak terlihat saat jalur direncanakan: berhenti di sel terjauh sebelum terblokir.
            // Sisa gerak (kalau ada) masih bisa dipakai setelahnya.
            BuildingView triggeredMine = null;
            bool blockedByHidden = false;
            float interruptCost = 0f;
            if (path != null)
            {
                for (int i = 1; i < path.Count; i++)
                {
                    UnitView occupant = mapLoader.GetUnitAt(path[i]);
                    if (occupant != null && occupant != _selectedUnit && !occupant.IsVisibleTo(_selectedUnit.owner))
                    {
                        int stop = i - 1;
                        while (stop >= 1 && IsCellOccupied(path[stop])) stop--; // mundur sampai sel yang boleh jadi tempat berhenti (bukan sel unit lain)
                        if (stop < 1)
                        {
                            // Terhalang langsung di sel pertama: tidak ada gerakan. Unit tersembunyi itu kini bersebelahan sehingga terlihat; segarkan jangkauan.
                            _activeCustomPath = null;
                            SelectUnit(_selectedUnit);
                            return;
                        }
                        path = path.GetRange(0, stop + 1);
                        destination = path[path.Count - 1];
                        blockedByHidden = true;
                        break;
                    }
                    BuildingView mb = mapLoader.GetBuildingAt(path[i]);
                    if (mb != null && mb.IsMine && mb.owner != _selectedUnit.owner && mb.currentHp > 0 && mb.vanishTurnsLeft <= 0)
                    {
                        triggeredMine = mb;
                        path = path.GetRange(0, i + 1);
                        destination = path[path.Count - 1];
                        break;
                    }
                }
                if (triggeredMine != null || blockedByHidden)
                    interruptCost = MovementRangeCalculator.PathCost(mapLoader.CurrentMapData, database, path, _selectedUnit.GetCategory(),
                        MakeBlockedByOtherPredicate(_selectedUnit.owner), _selectedUnit.Definition.HasFixedStepCost);
            }
            Vector3 destWorldPos = mapLoader.GetWorldPosition(destination.x, destination.y, mapLoader.CurrentMapData.mapHeight);

            UnitView movedUnit = _selectedUnit; // simpan referensi eksplisit untuk closure callback di bawah

            // Keluar dari garrison: unit diaktifkan lagi di posisi pembawa lalu berjalan dari situ.
            if (_selectedUnit.IsGarrisoned && _selectedUnit.Carrier != null)
                _selectedUnit.Carrier.ReleaseForMove(_selectedUnit);

            // Tujuan berupa pembawa / building sendiri: unit masuk begitu tiba (tidak didaftarkan di sel itu).
            GarrisonContainer loadTarget = triggeredMine != null || blockedByHidden ? null : GetLoadTarget(destination);
            BuildingView captureTarget = triggeredMine == null && !blockedByHidden && loadTarget == null && CanCaptureByEntering(mapLoader.GetBuildingAt(destination), _selectedUnit) ? mapLoader.GetBuildingAt(destination) : null;
            if (loadTarget != null) mapLoader.RemoveUnit(_selectedUnit, oldCell);
            else mapLoader.SetUnitCell(_selectedUnit, oldCell, destination);

            if (path != null && path.Count >= 2)
            {
                // Update posisi LOGIS segera (supaya sistem lain seperti occupancy langsung
                // konsisten dengan tujuan akhir), sementara posisi VISUAL (transform.position)
                // menyusul bertahap lewat coroutine di bawah supaya terlihat berjalan pelan-pelan
                // mengikuti jalur, bukan lompat/teleport instan. Icon serang SENGAJA baru
                // dimunculkan lewat callback onComplete di bawah (setelah animasi benar-benar
                // selesai), bukan langsung di sini - supaya tidak "mendahului" posisi visual unit
                // yang masih di tengah jalan.
                if (destination.x != _selectedUnit.gridX) _selectedUnit.SetFacing(destination.x > _selectedUnit.gridX);
                _selectedUnit.gridX = destination.x;
                _selectedUnit.gridY = destination.y;
                _selectedUnit.hasMovedThisTurn = true;
                // Tag movementUsesAction: bergerak memakai 1 jatah aksi (jatah yang sama dengan serang).
                if (_selectedUnit.Definition != null && _selectedUnit.Definition.movementUsesAction)
                    _selectedUnit.actionsRemaining = Mathf.Max(0, _selectedUnit.actionsRemaining - 1);

                StartCoroutine(_selectedUnit.MoveAlongPath(
                    path,
                    cell => mapLoader.GetWorldPosition(cell.x, cell.y, mapLoader.CurrentMapData.mapHeight),
                    unitMoveDurationSeconds,
                    () =>
                    {
                        if (triggeredMine != null) { TriggerMine(movedUnit, triggeredMine, interruptCost); return; }
                        if (blockedByHidden) { FinishInterruptedMove(movedUnit, interruptCost); return; }
                        if (loadTarget != null) { loadTarget.TryLoad(movedUnit); if (_selectedUnit == movedUnit) Deselect(); return; }
                        if (CompleteCapture(movedUnit, captureTarget)) return;
                        if (_selectedUnit == movedUnit) { RefreshAttackIcons(); ShowAttackRangeHighlight(); }
                    }));
            }
            else
            {
                // Fallback kalau path tidak tersedia (seharusnya tidak terjadi kalau destination
                // reachable) - langsung teleport saja, lebih baik daripada unit diam di tempat.
                // Tidak ada animasi untuk ditunggu, jadi icon serang boleh langsung dimunculkan.
                _selectedUnit.MoveTo(destination.x, destination.y, destWorldPos);
                if (loadTarget != null) { loadTarget.TryLoad(movedUnit); Deselect(); return; }
                if (CompleteCapture(movedUnit, captureTarget)) return;
            }

            foreach (GameObject go in _pathPreviewInstances) if (go != null) Destroy(go);
            _pathPreviewInstances.Clear();
            _pendingDestination = null;

            Overlay.ClearAll();
            _reachableCells = null;
            _cameFrom = null;

            // Ring ikut pergeseran vertikal yang sama seperti saat unit dipilih (bukan tepat di tengah sel).
            Vector3 ringPos = destWorldPos + new Vector3(0f, selectionOffsetY * (mapLoader.grid != null ? mapLoader.grid.cellSize.y : 1f), 0f);
            if (_selectionAreaInstance != null) _selectionAreaInstance.transform.position = ringPos;
            if (_selectionOutlineInstance != null) _selectionOutlineInstance.transform.position = ringPos;

            // Kalau tidak ada animasi (fallback di atas), langsung refresh di sini. Kalau ada
            // animasi, RefreshAttackIcons()/ShowAttackRangeHighlight() dipanggil dari callback
            // onComplete di atas, bukan di sini - jangan panggil dobel.
            if (path == null || path.Count < 2)
            {
                RefreshAttackIcons();
                ShowAttackRangeHighlight();
            }
        }
    }
}
