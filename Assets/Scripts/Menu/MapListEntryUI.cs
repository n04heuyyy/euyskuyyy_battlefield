// MapListEntryUI.cs
// Letakkan di: Assets/Scripts/Map/MapListEntryUI.cs
//
// Pasang pada prefab 1 entri daftar peta / saved game di menu (root prefab harus punya Image sebagai area klik).
//   miniMap  : Image gambar mini map
//   nameText : nama peta (di bawah gambar)
//   infoText : baris tambahan (saved game: giliran ke berapa dan giliran siapa); boleh kosong
// Klik kiri = pilih, klik kanan = preview peta.

using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.Map
{
    public class MapListEntryUI : MonoBehaviour, IPointerClickHandler
    {
        [SerializeField] private Image miniMap;
        public TMP_Text nameText;
        [SerializeField] private TMP_Text infoText;
        [Tooltip("Opsional: bingkai/latar yang diwarnai saat terpilih. Kosong = Image pada root.")]
        [SerializeField] private Graphic selectionGraphic;

        public Action onSelect;
        public Action onPreview;

        public void Setup(Sprite mini, string title, string info)
        {
            if (miniMap != null)
            {
                miniMap.sprite = mini;
                miniMap.enabled = mini != null;
                miniMap.preserveAspect = true;
            }
            if (nameText != null) nameText.text = title ?? "";
            if (infoText != null)
            {
                infoText.text = info ?? "";
                infoText.gameObject.SetActive(!string.IsNullOrEmpty(info));
            }
        }

        public void SetSelected(bool selected, Color selectedColor)
        {
            Graphic g = selectionGraphic != null ? selectionGraphic : GetComponent<Graphic>();
            if (g != null) g.color = selected ? selectedColor : Color.white;
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left) onSelect?.Invoke();
            else if (e.button == PointerEventData.InputButton.Right) onPreview?.Invoke();
        }
    }
}