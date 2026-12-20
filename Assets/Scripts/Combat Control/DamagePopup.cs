// DamagePopup.cs
// Letakkan di: Assets/Scripts/Map/DamagePopup.cs (folder mana pun di luar "Editor")
//
// Angka damage melayang di atas unit/building yang terkena (termasuk balasan/counter). Dibuat
// lewat kode (tidak perlu prefab): DamagePopup.Spawn(posisiDunia, jumlah, warna).
// Memakai TextMeshPro world-space; naik pelan sambil memudar lalu hancur sendiri.

using TMPro;
using UnityEngine;

namespace Game.Map
{
    public class DamagePopup : MonoBehaviour
    {
        public static readonly Color NormalColor = new Color(1f, 0.25f, 0.2f);
        public static readonly Color CounterColor = new Color(1f, 0.65f, 0.15f);
        public static readonly Color ZeroColor = new Color(0.8f, 0.8f, 0.8f);
        public static readonly Color HealColor = new Color(0.3f, 0.95f, 0.4f);

        /// <summary>Font popup. Isi lewat DamagePopupSettings (komponen di scene) atau langsung dari kode. Null = font TMP default.</summary>
        public static TMP_FontAsset Font;
        public static float FontSize = 5f;
        /// <summary>Urutan gambar popup; harus lebih besar dari FogOfWar.sortingOrder (default 1000) supaya tidak tertutup kabut.</summary>
        public static int SortingOrder = 5000;
        public static string SortingLayerName = "";

        private const float Lifetime = 0.9f;
        private const float RiseDistance = 0.7f;

        private TextMeshPro _text;
        private Vector3 _start;
        private float _age;

        /// <summary>Damage tepat 1 (damage minimum) selalu putih; 0 tetap abu-abu (ZeroColor) dari pemanggil.</summary>
        public static void Spawn(Vector3 worldPosition, int amount, Color color) => SpawnText(worldPosition, amount.ToString(), amount == 1 ? Color.white : color);

        public static void SpawnText(Vector3 worldPosition, string text, Color color)
        {
            var go = new GameObject("DamagePopup");
            // Sedikit acak horizontal supaya beberapa angka di unit yang sama (utama + splash) tidak menumpuk persis.
            go.transform.position = worldPosition + new Vector3(Random.Range(-0.15f, 0.15f), 0.4f, 0f);

            var tmp = go.AddComponent<TextMeshPro>();
            if (Font != null) tmp.font = Font;
            tmp.text = text;
            tmp.fontSize = FontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = color;
            tmp.outlineWidth = 0.25f;
            tmp.outlineColor = Color.black;
            tmp.sortingOrder = SortingOrder; // di atas sprite unit, health bar, DAN penutup fog of war
            if (!string.IsNullOrEmpty(SortingLayerName)) tmp.sortingLayerID = SortingLayer.NameToID(SortingLayerName);

            var popup = go.AddComponent<DamagePopup>();
            popup._text = tmp;
            popup._start = go.transform.position;
        }

        private void Update()
        {
            _age += Time.deltaTime;
            float t = _age / Lifetime;
            if (t >= 1f) { Destroy(gameObject); return; }

            transform.position = _start + Vector3.up * (RiseDistance * t);
            Color c = _text.color;
            c.a = t < 0.5f ? 1f : 1f - (t - 0.5f) * 2f;
            _text.color = c;
        }
    }
}