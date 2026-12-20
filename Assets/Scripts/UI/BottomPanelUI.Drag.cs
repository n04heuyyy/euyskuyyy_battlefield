// BottomPanelUI.Drag.cs
// Bagian dari BottomPanelUI (partial): update, klik keluar/slot, dan drag klik-kanan.

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Game.Map
{
    public partial class BottomPanelUI
    {
        // ---------------- Update: refresh ringan + drag klik-kanan ----------------
        private void Update()
        {
            if (_unit == null && _building == null) return;

            if (Time.unscaledTime >= _nextRefresh)
            {
                _nextRefresh = Time.unscaledTime + 0.2f;
                if (_container != null && contentsSectionRoot != null && contentsSectionRoot.activeInHierarchy) RefreshSlotHp();
                if (_building != null && _building.IsUnderConstruction != _lastUnderConstruction) Rebuild();
                else if (!IsOwn() && SpyCanInspect() != _lastSpy) Rebuild(); // mata-mata mendekat / menjauh // konstruksi selesai: tampilkan produksi/garrison
            }

            HandleExitClick();
            HandleSlotClick();
            HandleProductionClick();
            HandleDrag();
        }

        // Klik kiri pada area keluar = pilih wadah induk (building / unit pembawa).
        private void HandleExitClick()
        {
            if (Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame) return;
            if (_container == null || exitAreaRoot == null || !exitAreaRoot.activeInHierarchy) return;
            if (UIPointerUtility.IsTopMostModal(exitAreaRoot.transform)) return;
            if (!IsOver((RectTransform)exitAreaRoot.transform, Mouse.current.position.ReadValue())) return;

            GarrisonContainer parent = _container.ParentContainer;
            if (parent == null || interactionController == null) return;
            ClickConsumedFrame = Time.frameCount;
            if (parent.HostUnit != null) interactionController.SelectUnitFromUI(parent.HostUnit);
            else if (parent.HostBuilding != null) interactionController.SelectBuildingFromUI(parent.HostBuilding);
        }

        // Klik kiri pada slot berisi = pilih unit itu. Hit-test manual (sama seperti hover/drag) supaya tetap jalan
        // walau ada Image lain di atas slot yang menangkap raycast EventSystem.
        private void HandleSlotClick()
        {
            if (Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame) return;
            if (_container == null || !IsOwn() || contentsSectionRoot == null || !contentsSectionRoot.activeInHierarchy) return;
            if (UIPointerUtility.IsTopMostModal(contentsSectionRoot.transform)) return;

            int idx = SlotUnderMouse(Mouse.current.position.ReadValue());
            if (idx < 0 || idx >= _container.Contents.Count) return;
            ClickConsumedFrame = Time.frameCount;
            OnSlotClicked(idx);
        }

        private void EndDrag()
        {
            _dragIndex = -1;
            if (dragGhost != null) dragGhost.gameObject.SetActive(false);
        }

        private void HandleDrag()
        {
            if (_container == null || Mouse.current == null || !IsOwn() || contentsSectionRoot == null || !contentsSectionRoot.activeInHierarchy)
            {
                if (_dragIndex >= 0) EndDrag();
                return;
            }

            Vector2 mouse = Mouse.current.position.ReadValue();
            if (Mouse.current.rightButton.wasPressedThisFrame)
            {
                int idx = SlotUnderMouse(mouse);
                _dragIndex = idx >= 0 && idx < _container.Contents.Count ? idx : -1;
            }
            if (_dragIndex < 0) return;

            if (_dragIndex >= _container.Contents.Count) { EndDrag(); return; }

            if (dragGhost != null)
            {
                UnitView dragged = _container.Contents[_dragIndex];
                dragGhost.sprite = dragged != null && dragged.Definition != null ? dragged.Definition.GetSpriteForOwner(dragged.owner) : null;
                dragGhost.enabled = dragGhost.sprite != null;
                dragGhost.raycastTarget = false;
                if (!_ghostDetached)
                {
                    // Pindahkan ke root Canvas supaya tidak ikut tersembunyi / ter-layout oleh panel (unit vs bangunan).
                    _ghostDetached = true;
                    Canvas gc = dragGhost.GetComponentInParent<Canvas>(true);
                    if (gc != null && dragGhost.transform.parent != gc.rootCanvas.transform) dragGhost.transform.SetParent(gc.rootCanvas.transform, true);
                    var le = dragGhost.GetComponent<LayoutElement>();
                    if (le != null) le.ignoreLayout = true;
                    var cg = dragGhost.GetComponent<CanvasGroup>();
                    if (cg == null) cg = dragGhost.gameObject.AddComponent<CanvasGroup>();
                    cg.blocksRaycasts = false; cg.interactable = false;
                }
                UnitIconUtility.ApplyIconSize(dragGhost, dragGhostSize > 0f ? dragGhostSize : iconSize);
                dragGhost.transform.SetAsLastSibling();
                dragGhost.transform.position = mouse;
                dragGhost.gameObject.SetActive(true);
            }

            if (Mouse.current.rightButton.wasReleasedThisFrame) { Drop(mouse); EndDrag(); }
            else if (!Mouse.current.rightButton.isPressed) EndDrag();
        }

        private void Drop(Vector2 mouse)
        {
            if (_container == null || _dragIndex < 0 || _dragIndex >= _container.Contents.Count) return;
            UnitView dragged = _container.Contents[_dragIndex];

            // 1) Area keluar: pindah ke wadah di atas pembawa ini.
            if (exitAreaRoot != null && exitAreaRoot.activeInHierarchy && IsOver((RectTransform)exitAreaRoot.transform, mouse))
            {
                GarrisonContainer parent = _container.ParentContainer;
                if (parent != null && _container.TryTransfer(dragged, parent)) AfterTransfer(dragged);
                return;
            }

            int over = SlotUnderMouse(mouse);
            if (over < 0 || over == _dragIndex) return;

            // 2) Slot berisi unit berkapasitas: masukkan ke dalamnya.
            if (over < _container.Contents.Count)
            {
                UnitView target = _container.Contents[over];
                if (target != null && target != dragged && target.Definition != null && target.Definition.garrisonCapacity > 0)
                {
                    GarrisonContainer tc = GarrisonContainer.GetOrCreate(target.gameObject);
                    if (_container.TryTransfer(dragged, tc)) { AfterTransfer(dragged); return; }
                }
            }

            // 3) Selain itu: tukar posisi dengan unit di slot itu (slot kosong diabaikan).
            if (over < _container.Contents.Count) _container.Move(_dragIndex, over);
        }

        // Kalau unit yang dipindah sedang dipilih, panel harus menampilkan wadah barunya.
        private void AfterTransfer(UnitView moved)
        {
            if (_unit == moved) Rebuild();
        }

        private static bool IsOver(RectTransform rt, Vector2 mouse)
        {
            Canvas canvas = rt.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            return RectTransformUtility.RectangleContainsScreenPoint(rt, mouse, cam);
        }

        private int SlotUnderMouse(Vector2 mouse)
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                if (!_slots[i].gameObject.activeInHierarchy) continue;
                Canvas canvas = _slots[i].GetComponentInParent<Canvas>();
                Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
                if (RectTransformUtility.RectangleContainsScreenPoint((RectTransform)_slots[i].transform, mouse, cam)) return i;
            }
            return -1;
        }
    }
}
