// UnitHealthBar.cs
// Letakkan di: Assets/Scripts/Map/UnitHealthBar.cs (folder mana pun di luar "Editor")
//
// TIDAK PERLU dipasang manual di prefab: UnitView/BuildingView otomatis membuat bar ini lewat
// UnitHealthBar.Create() begitu unit/building pertama kali terkena damage. (Kalau kamu tetap
// mau pasang manual sebagai child prefab dengan posisi/ukuran sendiri, itu tetap didukung -
// UnitView akan memakai yang sudah ada dan tidak membuat baru.)
// Tidak butuh sprite/asset eksternal - bar digambar dari tekstur 1 warna solid yang digenerate.
//
// ATURAN (sesuai spesifikasi): disembunyikan total kalau HP penuh. >60% hijau, 31-60% kuning,
// <=30% merah. Juga disembunyikan saat HP 0 (unit sedang fade out sebelum dihapus).

using UnityEngine;

namespace Game.Map
{
    public class UnitHealthBar : MonoBehaviour
    {
        /// <summary>
        /// Buat health bar sebagai child dari parent. worldWidth & worldOffsetY dalam SATUAN
        /// DUNIA, dan otomatis dikompensasi terhadap skala parent (misal unit yang diskalakan
        /// visual 1.5x oleh GridMapLoader) - jadi ukuran & posisi bar tidak ikut membesar/bergeser.
        /// PENTING: panggil SETELAH skala parent final (UnitView memanggilnya lazily saat
        /// pertama kali terkena damage, bukan di Initialize, karena skala visual baru diterapkan
        /// GridMapLoader setelah Initialize).
        /// </summary>
        public static UnitHealthBar Create(Transform parent, float worldWidth, float worldOffsetY)
        {
            var go = new GameObject("HealthBar");
            go.SetActive(false); // tahan Awake sampai width selesai diatur di bawah
            go.transform.SetParent(parent, false);

            Vector3 s = parent.lossyScale;
            float sx = Mathf.Abs(s.x) > 0.0001f ? Mathf.Abs(s.x) : 1f;
            float sy = Mathf.Abs(s.y) > 0.0001f ? Mathf.Abs(s.y) : 1f;
            go.transform.localScale = new Vector3(1f / sx, 1f / sy, 1f);
            go.transform.localPosition = new Vector3(0f, worldOffsetY / sy, 0f);

            var bar = go.AddComponent<UnitHealthBar>();
            bar.width = worldWidth;
            go.SetActive(true); // Awake jalan di sini (lalu menyembunyikan dirinya sampai UpdateHealth)
            return bar;
        }

        public float width = 0.8f;
        public float height = 0.1f;
        [SerializeField] private Color backgroundColor = new Color(0f, 0f, 0f, 0.6f);
        [SerializeField] private Color highColor = UIPalette.HpHigh;  // >60%
        [SerializeField] private Color midColor = UIPalette.HpMid; // 31-60%
        [SerializeField] private Color lowColor = UIPalette.HpLow;    // <=30%
        [SerializeField] private Color constructionColor = new Color(0.6f, 0.6f, 0.6f); // bangunan yang sedang dibangun
        public int sortingOrder = 10;

        private SpriteRenderer _fill;
        private Transform _fillTransform;

        private void Awake() { Build(); }

        // Dipisah dari Awake: bar yang dibuat di bawah induk NONAKTIF (unit di dalam garrison) belum sempat Awake saat UpdateHealth dipanggil.
        private void Build()
        {
            if (_fillTransform != null) return;
            Sprite pixel = CreateSolidSprite();

            var bgGO = new GameObject("Background");
            bgGO.transform.SetParent(transform, false);
            var background = bgGO.AddComponent<SpriteRenderer>();
            background.sprite = pixel;
            background.color = backgroundColor;
            background.sortingOrder = sortingOrder;
            bgGO.transform.localScale = new Vector3(width, height, 1f);

            var fillGO = new GameObject("Fill");
            fillGO.transform.SetParent(transform, false);
            _fill = fillGO.AddComponent<SpriteRenderer>();
            _fill.sprite = pixel;
            _fill.sortingOrder = sortingOrder + 1;
            _fillTransform = fillGO.transform;
            _fillTransform.localScale = new Vector3(width, height, 1f);

            gameObject.SetActive(false); // default disembunyikan sampai UpdateHealth dipanggil dengan HP tidak penuh
        }

        /// <summary>Panggil setiap kali HP berubah. Otomatis sembunyi kalau HP penuh (current >= max) atau sudah habis (current <= 0).</summary>
        private bool _hidden;
        private int _lastCur = -1, _lastMax = -1;
        private bool _lastCons;
        /// <summary>True = pemilik tidak terlihat oleh pemain aktif (kabut / stealth): bar tidak boleh tampil sama sekali.</summary>
        public bool Hidden
        {
            get => _hidden;
            set
            {
                if (_hidden == value) return;
                _hidden = value;
                if (_hidden) gameObject.SetActive(false);
                else if (_lastMax > 0) UpdateHealth(_lastCur, _lastMax, _lastCons);
            }
        }

        public void UpdateHealth(int current, int max, bool underConstruction = false)
        {
            Build();
            _lastCur = current; _lastMax = max; _lastCons = underConstruction;
            if (_hidden) { gameObject.SetActive(false); return; }
            if (max <= 0 || current >= max || current <= 0)
            {
                gameObject.SetActive(false);
                return;
            }

            gameObject.SetActive(true);
            float pct = Mathf.Clamp01((float)current / max);

            _fillTransform.localScale = new Vector3(width * pct, height, 1f);
            // Pivot sprite di tengah - geser fill supaya nempel rata kiri saat mengecil, bukan menyusut dari tengah.
            _fillTransform.localPosition = new Vector3(-(width - width * pct) * 0.5f, 0f, 0f);

            _fill.color = underConstruction ? constructionColor : (pct > 0.6f ? highColor : (pct > 0.3f ? midColor : lowColor));
        }

        private Sprite CreateSolidSprite()
        {
            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            var pixels = new Color32[16];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, 255);
            texture.SetPixels32(pixels);
            texture.filterMode = FilterMode.Bilinear;
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4);
        }
    }
}