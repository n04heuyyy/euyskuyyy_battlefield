// ProductionIndicatorUI.cs
// Letakkan di: Assets/Scripts/Map/ProductionIndicatorUI.cs. Pasang di 1 GameObject di scene (mis. objek TurnManager) dan isi
// interactionController (+ opsional idleIcon / font / ukuran).
//
// Indikator berbentuk gelembung (ujung runcing ke bawah, menunjuk bangunan) dalam world space:
//   - Idle           : bangunan produksi MILIK activeOwner yang belum memilih produksi/riset -> SELALU tampil (tanpa perlu dipilih),
//                      icon tersendiri (idleIcon; kosong = ikon jeda bawaan) tanpa angka.
//   - Sedang bekerja : tampil hanya saat bangunannya dipilih: icon unit / teknologi + sisa giliran (merah kalau tertahan).
// Semua ukuran/offset dinyatakan dalam "sel" (dikali cellSize map), jadi ikut skala map.

using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Game.Map
{
    public class ProductionIndicatorUI : MonoBehaviour
    {
        public UnitInteractionController interactionController;
        [SerializeField] private GridMapLoader mapLoader;
        [Tooltip("Ikon bangunan menganggur. Kosong = ikon jeda (dua batang) bawaan.")]
        [SerializeField] private Sprite idleIcon;
        [Tooltip("Font angka giliran (TMP Font Asset). Kosong = font default TMP.")]
        public TMP_FontAsset font;
        [SerializeField] private Color backgroundColor = new Color(0.85f, 0.85f, 0.85f, 0.35f);
        [SerializeField] private Color blockedColor = new Color(1f, 0.3f, 0.3f, 1f);
        [Tooltip("Ukuran icon dalam sel. Tinggi total gelembung (icon + padding + ujung) dijaga < 1 sel supaya dua indikator bersebelahan tidak saling menutupi.")]
        [SerializeField] private float iconSizeInCells = 0.66f;
        [SerializeField] private float paddingInCells = 0.06f;
        [Tooltip("Tinggi baris angka di BAWAH icon (sel).")]
        [SerializeField] private float numberHeightInCells = 0.4f;
        [Tooltip("Tinggi ujung runcing (sel).")]
        [SerializeField] private float tipHeightInCells = 0.12f;
        [Tooltip("Jarak titik ujung runcing di atas titik tengah bangunan (sel). 0 = ujung tepat di tengah tinggi kotak bangunan.")]
        [SerializeField] private float tipAboveCenterInCells = 0f;
        [Tooltip("Pergeseran indikator ke kanan (sel).")]
        [SerializeField] private float offsetXInCells = 0.2f;
        [Tooltip("Jarak aman antara dua indikator yang bertumpuk vertikal (sel); tinggi gelembung dibatasi 1 - nilai ini.")]
        [SerializeField] private float stackGapInCells = 0.08f;
        [Tooltip("Ukuran font angka (TextMeshPro world).")]
        [SerializeField] private float numberFontSize = 4f;
        [Tooltip("Warna garis bingkai gelembung (seluruh indikator).")]
        public Color borderColor = new Color(0.92f, 0.92f, 0.92f, 0.8f);
        public int sortingOrder = 210;

        private class Ind
        {
            public GameObject root;
            public SpriteRenderer bg, tip, icon, iconBorder, numberBorder;
            public TextMeshPro number;
            public Sprite lastSprite; public int lastTurns = -99; public bool lastBlocked; public float lastCell = -1f; public bool lastIdle;
        }

        private readonly Dictionary<BuildingView, Ind> _inds = new Dictionary<BuildingView, Ind>();
        private readonly List<BuildingView> _stale = new List<BuildingView>();
        private readonly HashSet<BuildingView> _seen = new HashSet<BuildingView>();
        private static Sprite s_round, s_tri, s_idle, s_border;

        private void OnEnable()
        {
            if (interactionController == null) interactionController = SceneRefs.Interaction;
            if (mapLoader == null) mapLoader = SceneRefs.MapLoader;
        }

        private void OnDisable()
        {
            foreach (var kv in _inds) if (kv.Value.root != null) Destroy(kv.Value.root);
            _inds.Clear();
        }

        private float Cell => mapLoader != null && mapLoader.CurrentMapData != null ? Mathf.Max(0.01f, mapLoader.CurrentMapData.cellSize) : 1f;

        private void LateUpdate()
        {
            if (interactionController == null || mapLoader == null || mapLoader.CurrentMapData == null) return;
            int owner = interactionController.activeOwner;
            BuildingView selected = interactionController.SelectedBuilding;

            // Produsen (bangunan/TC) milik pemain terpilih -> indikator SEMUA produsen yang sedang bekerja tampil.
            bool showAll = !ScenarioRules.ProductionDisabled && selected != null && selected.owner == owner && selected.Definition != null && selected.Definition.canProduceUnits;

            _seen.Clear();
            bool nothingToProduce = ScenarioRules.ProductionDisabled; // skenario: tidak ada produksi/riset yang bisa dilakukan -> tidak ada indikator
            foreach (BuildingView b in mapLoader.GetAllBuildings())
            {
                if (nothingToProduce) break;
                if (b == null || b.owner != owner || b.currentHp <= 0 || b.IsUnderConstruction || b.Definition == null || !b.Definition.canProduceUnits) continue;
                ProductionQueue q = ProductionQueue.GetOrCreate(b.gameObject);
                if (q == null) continue;
                bool idle = !q.HasCurrent;
                if (!idle && !showAll && b != selected) continue;

                _seen.Add(b);
                if (!_inds.TryGetValue(b, out Ind ind) || ind.root == null)
                {
                    ind = Create();
                    _inds[b] = ind;
                }
                Apply(ind, b, q, idle);
            }

            _stale.Clear();
            foreach (var kv in _inds)
            {
                bool dead = ReferenceEquals(kv.Key, null) || kv.Key == null;
                if (dead || !_seen.Contains(kv.Key))
                {
                    if (kv.Value.root != null) { if (dead) Destroy(kv.Value.root); else kv.Value.root.SetActive(false); }
                    if (dead) _stale.Add(kv.Key);
                }
            }
            foreach (var k in _stale) _inds.Remove(k);
        }

        private Ind Create()
        {
            var ind = new Ind();
            ind.root = new GameObject("ProductionIndicator");
            ind.root.transform.SetParent(transform, false);
            ind.bg = Make(ind.root, "BG", RoundSprite(), sortingOrder);
            ind.bg.drawMode = SpriteDrawMode.Sliced;
            ind.tip = Make(ind.root, "Tip", TriSprite(), sortingOrder);
            ind.icon = Make(ind.root, "Icon", null, sortingOrder + 1);
            ind.iconBorder = Make(ind.root, "IconBorder", BorderSprite(), sortingOrder + 2);
            ind.iconBorder.drawMode = SpriteDrawMode.Sliced;
            ind.numberBorder = Make(ind.root, "NumberBorder", BorderSprite(), sortingOrder + 2);
            ind.numberBorder.drawMode = SpriteDrawMode.Sliced;
            var nGo = new GameObject("Number");
            nGo.transform.SetParent(ind.root.transform, false);
            ind.number = nGo.AddComponent<TextMeshPro>();
            ind.number.alignment = TextAlignmentOptions.Center;
            ind.number.fontStyle = FontStyles.Bold;
            ind.number.outlineWidth = 0.2f;
            ind.number.outlineColor = Color.black;
            ind.number.sortingOrder = sortingOrder + 3;
            return ind;
        }

        private static SpriteRenderer Make(GameObject root, string n, Sprite s, int order)
        {
            var go = new GameObject(n);
            go.transform.SetParent(root.transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = s; sr.sortingOrder = order;
            return sr;
        }

        private void Apply(Ind ind, BuildingView b, ProductionQueue q, bool idle)
        {
            ind.root.SetActive(true);
            float cs = Cell;
            float pad0 = paddingInCells * cs, tip0 = tipHeightInCells * cs;
            float iconSize = Mathf.Max(0.3f, iconSizeInCells) * cs;
            float maxTotal = (1f - stackGapInCells) * cs; // tinggi total gelembung + ujung tidak boleh menutupi ujung indikator di sel atasnya
            if (iconSize + pad0 * 2f + tip0 > maxTotal) iconSize = Mathf.Max(0.2f * cs, maxTotal - pad0 * 2f - tip0);
            float pad = paddingInCells * cs;
            float numH = numberHeightInCells * cs;
            float tipH = tipHeightInCells * cs;

            Sprite sprite = idle ? (idleIcon != null ? idleIcon : IdleSprite())
                                 : (q.CurrentTech != null ? q.CurrentTech.icon : (q.Current != null ? q.Current.GetSpriteForOwner(b.owner) : null));
            int turns = idle ? -1 : q.TurnsRemaining;
            bool blocked = !idle && q.ShowsStopped;
            bool changed = ind.lastSprite != sprite || ind.lastTurns != turns || ind.lastBlocked != blocked || !Mathf.Approximately(ind.lastCell, cs) || ind.lastIdle != idle;
            if (changed)
            {
                ind.lastSprite = sprite; ind.lastTurns = turns; ind.lastBlocked = blocked; ind.lastCell = cs; ind.lastIdle = idle;
                ind.icon.sprite = sprite;
                ind.icon.enabled = sprite != null;
                if (sprite != null)
                {
                    float m = Mathf.Max(sprite.bounds.size.x, sprite.bounds.size.y);
                    float k = m > 0.0001f ? iconSize / m : 1f;
                    ind.icon.transform.localScale = new Vector3(k, k, 1f);
                }

                // Gelembung tembus pandang: icon di tengah, angka giliran di pojok kanan bawah (tanpa baris angka terpisah).
                float h = iconSize + pad * 2f;
                float w = iconSize + pad * 2f;
                ind.bg.color = backgroundColor;
                ind.bg.size = new Vector2(w, h);
                ind.bg.transform.localPosition = new Vector3(0f, tipH + h * 0.5f, 0f);

                // Bingkai di sekeliling gelembung.
                ind.iconBorder.color = borderColor;
                ind.iconBorder.size = new Vector2(w, h);
                ind.iconBorder.transform.localPosition = ind.bg.transform.localPosition;
                if (ind.numberBorder != null) ind.numberBorder.gameObject.SetActive(false);

                // Ujung runcing: titik bawah di y=0 (root), lebar ~ 1.2 x tinggi.
                ind.tip.color = backgroundColor;
                ind.tip.transform.localScale = new Vector3(tipH * 1.4f, tipH, 1f);
                ind.tip.transform.localPosition = new Vector3(0f, tipH * 0.5f - 0.001f, 0f);

                float cy = tipH + h * 0.5f;
                ind.icon.transform.localPosition = new Vector3(0f, cy, 0f);

                ind.number.gameObject.SetActive(!idle);
                if (!idle)
                {
                    if (font != null) ind.number.font = font;
                    ind.number.fontSize = numberFontSize;
                    ind.number.alignment = TextAlignmentOptions.BottomRight;
                    ind.number.rectTransform.pivot = new Vector2(1f, 0f);
                    ind.number.rectTransform.sizeDelta = new Vector2(w, numH);
                    ind.number.text = turns.ToString();
                    ind.number.color = blocked ? blockedColor : Color.white;
                    ind.number.transform.localPosition = new Vector3(w * 0.5f - Mathf.Max(pad * 1.5f, 0.07f * cs), tipH + pad * 0.5f, 0f); // pojok kanan bawah, tidak menempel bingkai
                }
            }

            Vector3 p = b.transform.position;
            ind.root.transform.position = new Vector3(p.x + offsetXInCells * cs, p.y + tipAboveCenterInCells * cs, p.z);
        }

        // Persegi panjang membulat, 9-slice (border 10 px @ 64 ppu).
        private static Sprite RoundSprite()
        {
            if (s_round != null) return s_round;
            const int n = 24; const float r = 9f;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = Mathf.Max(r - (x + 0.5f), (x + 0.5f) - (n - r), 0f);
                    float dy = Mathf.Max(r - (y + 0.5f), (y + 0.5f) - (n - r), 0f);
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    px[y * n + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(r - d + 0.5f));
                }
            tex.SetPixels(px); tex.Apply();
            s_round = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 64f, 0, SpriteMeshType.FullRect, new Vector4(10, 10, 10, 10));
            return s_round;
        }

        // Bingkai kosong (garis tepi saja), 9-slice, sudut sedikit membulat.
        private static Sprite BorderSprite()
        {
            if (s_border != null) return s_border;
            const int n = 24; const float r = 8f, t = 3f;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = Mathf.Max(r - (x + 0.5f), (x + 0.5f) - (n - r), 0f);
                    float dy = Mathf.Max(r - (y + 0.5f), (y + 0.5f) - (n - r), 0f);
                    float dOut = Mathf.Sqrt(dx * dx + dy * dy) - (r - 0f);          // jarak ke tepi luar bentuk membulat (negatif = di dalam)
                    float edge = Mathf.Min(Mathf.Min(x + 0.5f, n - x - 0.5f), Mathf.Min(y + 0.5f, n - y - 0.5f)); // jarak ke sisi terdekat
                    float fromEdge = (dx > 0f || dy > 0f) ? -dOut : edge;
                    float a = Mathf.Clamp01(fromEdge + 0.5f) * Mathf.Clamp01(t - fromEdge + 0.5f);
                    px[y * n + x] = new Color(1f, 1f, 1f, a);
                }
            tex.SetPixels(px); tex.Apply();
            s_border = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 64f, 0, SpriteMeshType.FullRect, new Vector4(8, 8, 8, 8));
            return s_border;
        }

        // Segitiga menunjuk ke bawah; ukuran 1x1 satuan dunia (di-scale lewat transform).
        private static Sprite TriSprite()
        {
            if (s_tri != null) return s_tri;
            const int n = 32;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            {
                float half = (y + 0.5f) / n * (n * 0.5f); // lebar bertambah ke atas (ujung di y=0)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Abs(x + 0.5f - n * 0.5f);
                    px[y * n + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(half - d + 0.5f));
                }
            }
            tex.SetPixels(px); tex.Apply();
            s_tri = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
            return s_tri;
        }

        // Ikon jeda: dua batang vertikal.
        private static Sprite IdleSprite()
        {
            if (s_idle != null) return s_idle;
            const int n = 16;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var px = new Color[n * n];
            for (int i = 0; i < px.Length; i++) px[i] = new Color(0, 0, 0, 0);
            for (int y = 2; y < 14; y++)
                for (int x = 0; x < n; x++)
                    if ((x >= 3 && x < 7) || (x >= 9 && x < 13)) px[y * n + x] = Color.white;
            tex.SetPixels(px); tex.Apply();
            s_idle = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 16f);
            return s_idle;
        }
    }
}