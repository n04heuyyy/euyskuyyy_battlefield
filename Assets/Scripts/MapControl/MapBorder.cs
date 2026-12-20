// MapBorder.cs
// Letakkan di: Assets/Scripts/Map/MapBorder.cs (folder mana pun di luar "Editor")
//
// Pasang di GameObject baru mana pun di scene (boleh child dari MapRoot). Isi field
// "mapLoader" dengan GridMapLoader yang sama dipakai untuk memuat map. Border akan otomatis
// digambar ulang setiap kali GridMapLoader.LoadFromJsonText() selesai (lewat event OnMapLoaded),
// jadi tidak perlu dipanggil manual kecuali mau memicu redraw sendiri.

using UnityEngine;
using MapTools;

namespace Game.Map
{
    [RequireComponent(typeof(LineRenderer))]
    public class MapBorder : MonoBehaviour
    {
        [SerializeField] private GridMapLoader mapLoader;
        [SerializeField] private float lineWidth = 0.1f;
        public Color color = Color.white;
        [Tooltip("Sorting order LineRenderer. Pastikan lebih tinggi dari sorting order kedua Tilemap supaya border terlihat di atas terrain.")]
        public int sortingOrder = 10;

        private LineRenderer _lineRenderer;

        private void Awake()
        {
            _lineRenderer = GetComponent<LineRenderer>();
            _lineRenderer.useWorldSpace = true;
            _lineRenderer.loop = true;
            _lineRenderer.positionCount = 4;
            _lineRenderer.startWidth = lineWidth;
            _lineRenderer.endWidth = lineWidth;
            _lineRenderer.sortingOrder = sortingOrder;
            _lineRenderer.startColor = color;
            _lineRenderer.endColor = color;

            if (_lineRenderer.sharedMaterial == null)
            {
                _lineRenderer.material = new Material(Shader.Find("Sprites/Default"));
            }
        }

        private void OnEnable()
        {
            if (mapLoader == null) return;
            mapLoader.OnMapLoaded += Redraw;
            if (mapLoader.CurrentMapData != null) Redraw(mapLoader.CurrentMapData);
        }

        private void OnDisable()
        {
            if (mapLoader != null) mapLoader.OnMapLoaded -= Redraw;
        }

        public void Redraw(GameMapData data)
        {
            if (data == null || _lineRenderer == null) return;

            Vector3 origin = mapLoader != null && mapLoader.grid != null ? mapLoader.grid.transform.position : Vector3.zero;
            float w = data.mapWidth * data.cellSize;
            float h = data.mapHeight * data.cellSize;

            // LineRenderer menggambar garis TERPUSAT di sepanjang titik yang diberikan, jadi kalau
            // titiknya persis di batas map, separuh lebar garis akan "masuk" ke dalam area map dan
            // bisa menutupi unit/building di baris/kolom paling pinggir. Digeser keluar sebesar
            // setengah lebar garis supaya seluruh garis berada di LUAR area map sepenuhnya.
            float outset = lineWidth * 0.5f;

            Vector3 bl = origin + new Vector3(-outset, -outset, 0f);
            Vector3 br = origin + new Vector3(w + outset, -outset, 0f);
            Vector3 tr = origin + new Vector3(w + outset, h + outset, 0f);
            Vector3 tl = origin + new Vector3(-outset, h + outset, 0f);

            _lineRenderer.SetPositions(new[] { bl, br, tr, tl });
        }
    }
}