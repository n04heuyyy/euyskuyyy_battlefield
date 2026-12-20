// BottomPanelUI.Contents.cs
// Bagian dari BottomPanelUI (partial): klik tombol produksi dan isi panel (slot garnisun).

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Game.Map
{
    public partial class BottomPanelUI
    {
        // ---- Klik tombol produksi (hit-test manual) ----
        private bool Hit(Button b, Vector2 mouse)
        {
            if (b == null || !b.gameObject.activeInHierarchy) return false;
            Canvas canvas = b.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            return RectTransformUtility.RectangleContainsScreenPoint((RectTransform)b.transform, mouse, cam);
        }

        private float DistToCenter(Button b, Vector2 mouse)
        {
            Canvas canvas = b.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            Vector2 c = RectTransformUtility.WorldToScreenPoint(cam, ((RectTransform)b.transform).TransformPoint(((RectTransform)b.transform).rect.center));
            return (c - mouse).sqrMagnitude;
        }

        private void HandleProductionClick()
        {
            if (Mouse.current == null) return;
            if (_holdSlot >= 0) // sedang menahan tombol slot
            {
                if (Mouse.current.leftButton.isPressed)
                {
                    if (!_holdDone && Time.unscaledTime - _holdStart >= holdSeconds)
                    {
                        _holdDone = true; ClickConsumedFrame = Time.frameCount;
                        if (!TryQuickPick(_holdSlot)) OpenPicker(_holdSlot); // tidak valid: buka daftar seperti biasa
                    }
                    return;
                }
                int s = _holdSlot; _holdSlot = -1;
                if (!_holdDone) { ClickConsumedFrame = Time.frameCount; OpenPicker(s); } // klik singkat = buka daftar
                return;
            }
            if (!Mouse.current.leftButton.wasPressedThisFrame) return;
            if (!_showProd || _building == null || (!IsOwn() && !_spyMode) || productionSectionRoot == null || !productionSectionRoot.activeInHierarchy) return;
            if (UIPointerUtility.IsTopMostModal(productionSectionRoot.transform)) return;

            Vector2 mouse = Mouse.current.position.ReadValue();
            Button best = null; float bestD = float.MaxValue;
            foreach (Button b in new[] { slot1Button, slot2Button, clearProductionButton })
            {
                if (!Hit(b, mouse)) continue;
                float d = DistToCenter(b, mouse);
                if (d < bestD) { bestD = d; best = b; }
            }
            if (best == null) return;
            ClickConsumedFrame = Time.frameCount;
            if (_spyMode)
            {
                if (best == clearProductionButton && _queue != null && _queue.HasCurrent)
                {
                    if (confirmDialog != null) confirmDialog.Show(sabotageMessage, DoSabotage); else DoSabotage();
                }
                return;
            }
            if (best == slot1Button || best == slot2Button) { _holdSlot = best == slot1Button ? 0 : 1; _holdStart = Time.unscaledTime; _holdDone = false; }
            else OnClearProduction();
        }

        private void OnContainerChanged()
        {
            if (_showProd && _building != null) RefreshProducingTexts();
            RebuildContents();
            UpdateSections();
        }

        // ---------------- Isi ----------------
        private void RebuildContents()
        {
            if (_container == null) return;
            if (contentsContainer == null || contentSlotPrefab == null)
            {
                if (!_warnedContents) { _warnedContents = true; Debug.LogWarning("[BottomPanelUI] contentsContainer / contentSlotPrefab belum diisi - isi garrison tidak bisa ditampilkan."); }
                return;
            }

            int capacity = _container.Capacity;
            int shown = showEmptySlots ? Mathf.Max(capacity, _container.Contents.Count) : _container.Contents.Count; // truk yang masuk ke bangunan penuh menambah slot sementara
            while (_slots.Count < shown)
            {
                Button b = Instantiate(contentSlotPrefab, contentsContainer);
                int index = _slots.Count;
                // Tombol harus menangkap klik: latar slot wajib Raycast Target (kalau tidak, klik tembus ke map).
                if (b.targetGraphic == null)
                {
                    var bg = b.GetComponent<Image>();
                    if (bg == null) { bg = b.gameObject.AddComponent<Image>(); bg.color = new Color(1f, 1f, 1f, 0f); }
                    b.targetGraphic = bg;
                }
                b.targetGraphic.raycastTarget = true;
                _slots.Add(b); // klik ditangani manual di HandleSlotClick (hit-test kursor), tidak bergantung raycast EventSystem
            }

            if (debugContents) GameLog.Info($"[BottomPanelUI] RebuildContents: isi={_container.Contents.Count}, kapasitas={capacity}, slot={_slots.Count}, tampil={shown}, section aktif={(contentsSectionRoot != null && contentsSectionRoot.activeInHierarchy)}");

            for (int i = 0; i < _slots.Count; i++)
            {
                bool active = i < shown;
                _slots[i].gameObject.SetActive(active);
                if (!active) continue;

                bool filled = i < _container.Contents.Count;
                UnitView u = filled ? _container.Contents[i] : null;
                Image icon = UnitIconUtility.EnsureIcon(_slots[i], 6f, true);
                if (icon != null)
                {
                    icon.sprite = filled && u.Definition != null ? u.Definition.GetSpriteForOwner(u.owner) : null;
                    icon.enabled = filled;
                    if (filled) { icon.gameObject.SetActive(true); Color ic = icon.color; ic.a = 1f; icon.color = ic; }
                    icon.raycastTarget = false;
                    UnitIconUtility.ApplyIconSize(icon, iconSize);
                    ApplySpentTint(icon, u);
                }
                _slots[i].interactable = filled;
                if (debugContents && filled) GameLog.Info($"[BottomPanelUI] slot {i}: unit={u.unitId}, sprite={(icon != null && icon.sprite != null ? icon.sprite.name : "NULL")}, icon={(icon != null ? icon.name + " enabled=" + icon.enabled + " size=" + icon.rectTransform.rect.size : "NULL")}, slotAktif={_slots[i].gameObject.activeInHierarchy}");
                TMP_Text label = _slots[i].GetComponentInChildren<TMP_Text>(true);
                if (label != null) label.text = filled && showSlotHpText ? $"{u.currentHp}" : "";

                // Slot kosong redup, slot berisi normal.
                if (_slots[i].targetGraphic != null)
                {
                    Color bgc = _slots[i].targetGraphic.color;
                    bgc.a = filled ? 1f : emptySlotAlpha;
                    _slots[i].targetGraphic.color = bgc;
                }
            }
            RefreshSlotHp();
        }

        // Bar HP kecil di dasar slot (dibuat otomatis lewat kode); hanya tampil kalau HP unit tidak penuh.
        private class SlotBar { public GameObject root; public RectTransform fill; public Image fillImage; }
        private readonly Dictionary<Button, SlotBar> _slotBars = new Dictionary<Button, SlotBar>();

        private SlotBar EnsureSlotBar(Button slot)
        {
            if (_slotBars.TryGetValue(slot, out SlotBar bar) && bar.root != null) return bar;

            var rootGo = new GameObject("HpBar", typeof(RectTransform), typeof(Image));
            rootGo.transform.SetParent(slot.transform, false);
            var rt = (RectTransform)rootGo.transform;
            rt.anchorMin = new Vector2(0f, 0f); rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(-8f, slotHpBarHeight);
            rt.anchoredPosition = new Vector2(0f, 4f);
            var bg = rootGo.GetComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, 0.65f);
            bg.raycastTarget = false;

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(rootGo.transform, false);
            var frt = (RectTransform)fillGo.transform;
            frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero; frt.offsetMax = Vector2.zero;
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.raycastTarget = false;

            bar = new SlotBar { root = rootGo, fill = frt, fillImage = fillImg };
            _slotBars[slot] = bar;
            return bar;
        }

        private void RefreshSlotHp()
        {
            if (_container == null) return;
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i] == null || !_slots[i].gameObject.activeSelf) continue;
                UnitView u = i < _container.Contents.Count ? _container.Contents[i] : null;
                if (u != null) { Image ti = UnitIconUtility.EnsureIcon(_slots[i], 6f, true); ApplySpentTint(ti, u); }
                int max = u != null ? u.GetMaxHp() : 0;
                bool show = u != null && max > 0 && u.currentHp < max;
                if (!show)
                {
                    if (_slotBars.TryGetValue(_slots[i], out SlotBar existing) && existing.root != null) existing.root.SetActive(false);
                    continue;
                }
                SlotBar bar = EnsureSlotBar(_slots[i]);
                bar.root.SetActive(true);
                float pct = Mathf.Clamp01((float)u.currentHp / max);
                bar.fill.anchorMax = new Vector2(pct, 1f);
                bar.fillImage.color = pct > 0.6f ? hpHighColor : (pct > 0.3f ? hpMidColor : hpLowColor);
            }
        }

        private void OnSlotClicked(int index)
        {
            if (debugContents) GameLog.Info($"[BottomPanelUI] slot {index} diklik");
            if (_container == null || index < 0 || index >= _container.Contents.Count || interactionController == null) return;
            interactionController.SelectUnitFromUI(_container.Contents[index]);
        }
    }
}
