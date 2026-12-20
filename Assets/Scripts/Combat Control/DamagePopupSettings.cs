// DamagePopupSettings.cs
// Letakkan di: Assets/Scripts/Map/DamagePopupSettings.cs
// Taruh komponen ini di 1 GameObject di scene (mis. GameManager) lalu isi "font" dengan
// TMP Font Asset pilihanmu (Window > TextMeshPro > Font Asset Creator untuk membuatnya).

using TMPro;
using UnityEngine;

namespace Game.Map
{
    public class DamagePopupSettings : MonoBehaviour
    {
        [Tooltip("Font TMP untuk angka damage/heal. Kosong = font default TMP.")]
        public TMP_FontAsset font;
        public float fontSize = 5f;
        [Tooltip("Urutan gambar popup. Harus lebih besar dari Sorting Order FogOfWar (default 1000) supaya angka damage tidak tertutup kabut.")]
        public int sortingOrder = 5000;
        [Tooltip("Sorting layer popup (kosong = layer default). Samakan / taruh di atas layer penutup fog.")]
        public string sortingLayerName = "";

        private void Awake() { Apply(); }
        private void OnValidate() { if (Application.isPlaying) Apply(); }

        private void Apply()
        {
            DamagePopup.Font = font;
            DamagePopup.FontSize = fontSize;
            DamagePopup.SortingOrder = sortingOrder;
            DamagePopup.SortingLayerName = sortingLayerName;
        }
    }
}