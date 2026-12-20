// UIPointerUtility.cs
// Letakkan di: Assets/Scripts/Map/UIPointerUtility.cs (folder mana pun di luar "Editor")
//
// Cek "apakah kursor sedang di atas UI yang HARUS memblokir klik ke map". Berbeda dari
// EventSystem.IsPointerOverGameObject() (true untuk SEMUA elemen UI berstatus Raycast Target,
// termasuk panel/teks/Image besar yang cuma dekorasi -> membuat unit tidak bisa diklik), di sini
// hanya dianggap memblokir kalau yang terkena adalah:
//   - elemen interaktif (Button, Dropdown, Toggle, Slider, dst = komponen Selectable), atau
//   - elemen di bawah objek bertanda UIBlocksWorldClicks (dipasang otomatis pada panel menu & dialog konfirmasi).

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Game.Map
{
    /// <summary>Tandai sebuah objek UI (mis. panel modal) supaya klik di atasnya tidak tembus ke map.</summary>
    public class UIBlocksWorldClicks : MonoBehaviour { }

    public static class UIPointerUtility
    {
        private static readonly List<RaycastResult> _results = new List<RaycastResult>();
        private static PointerEventData _eventData;

        /// <summary>True kalau objek UI paling atas di bawah kursor adalah panel modal (UIBlocksWorldClicks) yang BUKAN bagian dari "except".</summary>
        public static bool IsTopMostModal(Transform except)
        {
            if (EventSystem.current == null || Mouse.current == null) return false;
            if (_eventData == null || _eventData.currentInputModule != EventSystem.current.currentInputModule)
                _eventData = new PointerEventData(EventSystem.current);
            _eventData.position = Mouse.current.position.ReadValue();
            _results.Clear();
            EventSystem.current.RaycastAll(_eventData, _results);
            foreach (RaycastResult r in _results)
            {
                if (r.gameObject == null) continue;
                if (r.gameObject.GetComponentInParent<UIBlocksWorldClicks>() != null) return !r.gameObject.transform.IsChildOf(except);
            }
            return false;
        }

        /// <summary>True kalau objek UI PALING ATAS di bawah kursor (yang raycast target) adalah bagian dari "root". Dipakai hover manual (hit-test rect) supaya tidak aktif saat panel lain menutupinya.</summary>
        public static bool IsTopmostUIUnder(Transform root)
        {
            if (root == null) return false;
            if (EventSystem.current == null || Mouse.current == null) return true;
            if (_eventData == null || _eventData.currentInputModule != EventSystem.current.currentInputModule)
                _eventData = new PointerEventData(EventSystem.current);
            _eventData.position = Mouse.current.position.ReadValue();
            _results.Clear();
            EventSystem.current.RaycastAll(_eventData, _results); // sudah terurut dari yang paling atas
            foreach (RaycastResult r in _results)
            {
                if (r.gameObject == null) continue;
                return r.gameObject.transform.IsChildOf(root);
            }
            return true; // tidak ada UI raycast di bawah kursor -> tidak ada yang menutupi
        }

        public static bool IsPointerOverBlockingUI()
        {
            if (EventSystem.current == null || Mouse.current == null) return false;

            if (_eventData == null || _eventData.currentInputModule != EventSystem.current.currentInputModule)
                _eventData = new PointerEventData(EventSystem.current);
            _eventData.position = Mouse.current.position.ReadValue();

            _results.Clear();
            EventSystem.current.RaycastAll(_eventData, _results);

            foreach (RaycastResult r in _results)
            {
                if (r.gameObject == null) continue;
                if (r.gameObject.GetComponentInParent<Selectable>() != null) return true;
                if (r.gameObject.GetComponentInParent<UIBlocksWorldClicks>() != null) return true;
            }
            return false;
        }
    }
}