// GridLinesRenderer.cs
// Letakkan di: Assets/Scripts/Map/GridLinesRenderer.cs (folder mana pun di luar "Editor")
//
// SETUP: buat child baru di bawah MapRoot bernama "GridLinesTilemap" dengan komponen
// Tilemap + Tilemap Renderer, dan pasang komponen ini di GameObject yang sama.
// Isi field "mapLoader". sortingOrder di script ini di-APPLY OTOMATIS ke TilemapRenderer saat
// Awake, jadi tidak perlu diatur manual lagi di Inspector - ini untuk menghindari penyebab
// paling umum "garis tidak kelihatan sama sekali": GridLinesTilemap tergambar DI BAWAH
// terrain yang sprite-nya opaque, sehingga garis tertutup total walau warnanya sudah benar.
//
// KALAU MASIH TIDAK TERLIHAT SETELAH UPDATE INI, cek satu per satu:
// 1. GridLinesTilemap HARUS berada di Sorting Layer yang SAMA dengan BaseTerrainTilemap/
//    TerrainObjectsTilemap - kalau beda Sorting Layer, urutan Sorting Layer di Project Settings
//    yang menang, sortingOrder di sini tidak akan berpengaruh sama sekali.
// 2. GameObject-nya aktif (centang di Inspector) dan komponen ini enabled.
// 3. Lihat Console: kalau muncul log "[GridLinesRenderer] Redraw dipanggil, N sel diisi", berarti
//    kodenya jalan dan sisa masalah murni soal sorting/warna, bukan logika.

using UnityEngine;
using UnityEngine.Tilemaps;
using MapTools;

namespace Game.Map
{
    [RequireComponent(typeof(Tilemap))]
    [RequireComponent(typeof(TilemapRenderer))]
    public class GridLinesRenderer : MonoBehaviour
    {
        [SerializeField] private GridMapLoader mapLoader;

        [Tooltip("Warna garis grid. Alpha rendah (misal 0.10-0.15) supaya tipis dan tidak mengganggu.")]
        public Color lineColor = new Color(1f, 1f, 1f, 0.12f);

        [Tooltip("Ketebalan garis dalam piksel pada tekstur yang digenerate (resolusi tekstur lebih tinggi = garis relatif lebih tipis).")]
        public int lineThicknessPixels = 2;

        [Tooltip("Resolusi tekstur per sel yang digenerate untuk garis grid.")]
        public int textureResolution = 64;

        [Tooltip("Sorting order TilemapRenderer, di-apply otomatis saat Awake. Pastikan lebih tinggi dari BaseTerrainTilemap & TerrainObjectsTilemap.")]
        public int sortingOrder = 5;

        private Tilemap _tilemap;
        private TileBase _lineTile;

        private void Awake()
        {
            _tilemap = GetComponent<Tilemap>();
            var renderer = GetComponent<TilemapRenderer>();
            renderer.sortingOrder = sortingOrder;
        }

        private void OnEnable()
        {
            if (mapLoader == null)
            {
                Debug.LogWarning("[GridLinesRenderer] Field \"mapLoader\" belum di-assign, grid lines tidak akan pernah digambar.");
                return;
            }
            mapLoader.OnMapLoaded += Redraw;
            if (mapLoader.CurrentMapData != null) Redraw(mapLoader.CurrentMapData);
        }

        private void OnDisable()
        {
            if (mapLoader != null) mapLoader.OnMapLoaded -= Redraw;
        }

        /// <summary>
        /// Dipanggil Unity otomatis tiap kali field di Inspector diubah (termasuk saat Play mode).
        /// Tanpa ini, EnsureLineTile() hanya generate tekstur SEKALI lalu di-cache selamanya,
        /// jadi mengubah lineColor/lineThicknessPixels di Inspector tidak akan pernah terlihat
        /// efeknya sampai script di-reload - ini penyebab paling mungkin dari "ubah setting tapi
        /// tidak ada yang berubah".
        /// </summary>
        private void OnValidate()
        {
            _lineTile = null; // paksa EnsureLineTile generate ulang tekstur dengan nilai terbaru

            var renderer = GetComponent<TilemapRenderer>();
            if (renderer != null) renderer.sortingOrder = sortingOrder;

            if (Application.isPlaying && _tilemap != null && mapLoader != null && mapLoader.CurrentMapData != null)
            {
                Redraw(mapLoader.CurrentMapData);
            }
        }

        [ContextMenu("Force Redraw")]
        private void ForceRedrawFromContextMenu()
        {
            if (mapLoader == null || mapLoader.CurrentMapData == null)
            {
                Debug.LogWarning("[GridLinesRenderer] Tidak bisa force redraw: mapLoader kosong atau map belum dimuat.");
                return;
            }
            _lineTile = null;
            Redraw(mapLoader.CurrentMapData);
        }

        public void Redraw(GameMapData data)
        {
            if (data == null || _tilemap == null) return;

            _tilemap.ClearAllTiles();
            EnsureLineTile();

            int painted = 0;
            for (int y = 0; y < data.mapHeight; y++)
            {
                for (int x = 0; x < data.mapWidth; x++)
                {
                    Vector3Int cell = GridMapLoader.DataToCell(x, y, data.mapHeight);
                    _tilemap.SetTile(cell, _lineTile);
                    painted++;
                }
            }
            GameLog.Info($"[GridLinesRenderer] Redraw dipanggil, {painted} sel diisi (sortingOrder={sortingOrder}).");
        }

        /// <summary>Bangun 1 tile garis grid (digenerate procedural, tanpa perlu sprite/asset), dipakai berulang untuk semua sel.</summary>
        private void EnsureLineTile()
        {
            if (_lineTile != null) return;

            var texture = new Texture2D(textureResolution, textureResolution, TextureFormat.RGBA32, false);
            Color32 transparent = new Color32(0, 0, 0, 0);
            Color32 line = lineColor;

            for (int y = 0; y < textureResolution; y++)
            {
                for (int x = 0; x < textureResolution; x++)
                {
                    bool onBorder = x < lineThicknessPixels || x >= textureResolution - lineThicknessPixels ||
                                    y < lineThicknessPixels || y >= textureResolution - lineThicknessPixels;
                    texture.SetPixel(x, y, onBorder ? line : transparent);
                }
            }
            texture.filterMode = FilterMode.Point;
            texture.Apply();

            var sprite = Sprite.Create(
                texture, new Rect(0, 0, textureResolution, textureResolution),
                new Vector2(0.5f, 0.5f), textureResolution);

            var tile = ScriptableObject.CreateInstance<Tile>();
            tile.sprite = sprite;

            // pixelsPerUnit sengaja disamakan dengan textureResolution supaya sprite pas 1 unit
            // secara default; scale tambahan ini cuma jaga-jaga kalau cellSize Grid bukan 1.
            Vector3 cellSize = mapLoader != null && mapLoader.grid != null ? mapLoader.grid.cellSize : Vector3.one;
            tile.transform = Matrix4x4.Scale(new Vector3(cellSize.x, cellSize.y, 1f));

            _lineTile = tile;
        }
    }
}