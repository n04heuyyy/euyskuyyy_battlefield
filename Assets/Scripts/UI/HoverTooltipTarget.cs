// HoverTooltipTarget.cs
// Letakkan di: Assets/Scripts/Map/HoverTooltipTarget.cs (folder mana pun di luar "Editor")
//
// Dipasang otomatis oleh UnitInfoPanelUI pada tiap icon kategori/tag. Saat kursor masuk/keluar
// icon, memberi tahu panel untuk menampilkan/menyembunyikan teks tooltip. Image icon harus
// punya Raycast Target = true (default) dan Canvas punya GraphicRaycaster + EventSystem di scene.

using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Game.Map
{
    public class HoverTooltipTarget : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public string text;
        [SerializeField] private Action<string> onEnter;
        [SerializeField] private Action onExit;

        public void OnPointerEnter(PointerEventData eventData) { onEnter?.Invoke(text); }
        public void OnPointerExit(PointerEventData eventData) { onExit?.Invoke(); }
        private void OnDisable() { onExit?.Invoke(); }
    }
}