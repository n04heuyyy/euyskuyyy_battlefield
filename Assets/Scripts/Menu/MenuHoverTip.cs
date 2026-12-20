// MenuHoverTip.cs
// Letakkan di: Assets/Scripts/Map/MenuHoverTip.cs
//
// Tooltip hover sederhana untuk elemen menu utama (ditambahkan otomatis oleh MainMenuUI; tidak perlu dipasang manual).
// Elemen harus punya Graphic dengan Raycast Target aktif.

using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Game.Map
{
    public class MenuHoverTip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public static Action<string> onShow;
        public static Action onHide;
        public Func<string> text;

        public static void Attach(GameObject go, Func<string> supplier)
        {
            if (go == null) return;
            MenuHoverTip t = go.GetComponent<MenuHoverTip>();
            if (t == null) t = go.AddComponent<MenuHoverTip>();
            t.text = supplier;
        }

        public void OnPointerEnter(PointerEventData e)
        {
            string s = text != null ? text() : null;
            if (!string.IsNullOrEmpty(s)) onShow?.Invoke(s);
        }

        public void OnPointerExit(PointerEventData e) { onHide?.Invoke(); }
        private void OnDisable() { onHide?.Invoke(); }
    }
}