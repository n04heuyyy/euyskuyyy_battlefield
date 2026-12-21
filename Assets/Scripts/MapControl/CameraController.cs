// CameraController.cs
// Letakkan di: Assets/Scripts/Map/CameraController.cs (folder mana pun di luar "Editor")
// Pasang pada Main Camera (harus orthographic, karena game ini 2D).
//
// VERSI INPUT SYSTEM BARU (package "com.unity.inputsystem"). Dibaca langsung lewat
// Keyboard.current / Mouse.current (polling), tanpa perlu membuat asset .inputactions -
// paling sederhana untuk kontrol kamera seperti ini. Project harus punya package Input System
// terpasang, dan Project Settings > Player > Active Input Handling di-set ke
// "Input System Package (New)" atau "Both".

using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Map
{
    [RequireComponent(typeof(Camera))]
    public class CameraController : MonoBehaviour
    {
        [Header("Pan (WASD / Arrow Keys)")]
        [Tooltip("Kecepatan pergeseran kamera dalam unit dunia per detik, saat orthographic size = 1.")]
        [SerializeField] private float panSpeed = 8f;

        [Header("Zoom (Mouse Scroll)")]
        [Tooltip("Perubahan orthographic size per 1 'klik' scroll wheel (umumnya bernilai raw delta 120 pada Input System baru).")]
        public float zoomSpeed = 5f;
        [Tooltip("Batas zoom-in (orthographic size terkecil = paling dekat). Naikkan kalau terlalu dekat.")]
        [SerializeField] private float minZoom = 3f;
        [Tooltip("Batas zoom-out mutlak (orthographic size terbesar). Dipakai juga sebagai batas atas kalau autoLimitZoomOutToMap aktif.")]
        [SerializeField] private float maxZoom = 20f;
        [Tooltip("Kalau true, batas zoom-out dihitung otomatis dari ukuran map (map sebesar layar + margin), lalu dibatasi maxZoom.")]
        [SerializeField] private bool autoLimitZoomOutToMap = true;
        [Tooltip("Margin di luar map saat zoom-out penuh, dalam sel. 0 = map pas memenuhi layar.")]
        [SerializeField] private float zoomOutMarginCells = 2f;

        [Header("Batas Pergerakan")]
        [Tooltip("Kalau true, kamera dibatasi supaya tidak menampilkan area kosong terlalu jauh dari map.")]
        public bool clampToMapBounds = true;
        [Tooltip("Referensi ke GridMapLoader, dipakai untuk mengetahui ukuran map saat clamp. Boleh dikosongkan kalau clampToMapBounds = false.")]
        [SerializeField] private GridMapLoader mapLoader;
        [Range(0f, 1f)]
        [Tooltip("Minimal proporsi layar (0-1) yang HARUS masih menampilkan isi map saat kamera digeser ke posisi paling ekstrem (misal ke sudut). 1 = kamera tidak pernah bisa melihat area kosong sama sekali (unit di pojok map akan mentok di pojok layar, tidak bisa ditengahkan). 0.5 (default) = kamera boleh geser sampai separuh layar kosong, cukup supaya unit tepat di pojok map masih bisa ditaruh persis di tengah layar. 0 = kamera bebas geser sampai seluruh layar kosong (tidak disarankan).")]
        [SerializeField] private float minVisibleFraction = 0.5f;

        // Raw delta scroll wheel Input System baru umumnya ±120 per notch di kebanyakan platform,
        // dibagi di sini supaya nilai zoomSpeed terasa mirip skala versi Input Manager lama.
        private const float SCROLL_NOTCH_DIVISOR = 120f;

        private Camera _camera;

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            if (!_camera.orthographic)
            {
                Debug.LogWarning("[CameraController] Kamera tidak orthographic; script ini didesain untuk kamera 2D orthographic.");
            }
        }

        /// <summary>Pusatkan kamera ke titik dunia (batas map tetap dihormati lewat clamp di Update).</summary>
        [Tooltip("Lama gerak halus kamera saat FocusOnSmooth (detik, makin kecil makin cepat).")]
        [SerializeField] private float focusSmoothTime = 0.25f;
        private bool _focusing;
        private Vector3 _focusTarget, _focusVel;
        private float _focusTimer;

        /// <summary>Geser kamera ke titik dunia secara halus (dibatalkan kalau pemain menggeser kamera sendiri).</summary>
        public void FocusOnSmooth(Vector3 worldPosition)
        {
            _focusTarget = new Vector3(worldPosition.x, worldPosition.y, transform.position.z);
            _focusVel = Vector3.zero; _focusTimer = 0f; _focusing = true;
        }

        public void FocusOn(Vector3 worldPosition)
        {
            _focusing = false;
            transform.position = new Vector3(worldPosition.x, worldPosition.y, transform.position.z);
            _camera.orthographicSize = Mathf.Clamp(_camera.orthographicSize, minZoom, EffectiveMaxZoom());
            if (clampToMapBounds) ClampToMapBounds();
        }

        private void Update()
        {
            if (_focusing)
            {
                if (ReadMoveInput() != Vector2.zero) _focusing = false;
                else
                {
                    _focusTimer += Time.unscaledDeltaTime;
                    transform.position = Vector3.SmoothDamp(transform.position, _focusTarget, ref _focusVel, Mathf.Max(0.01f, focusSmoothTime), Mathf.Infinity, Time.unscaledDeltaTime);
                    if ((transform.position - _focusTarget).sqrMagnitude < 0.0004f || _focusTimer > focusSmoothTime * 6f) _focusing = false;
                }
            }
            HandleZoom();
            HandlePan();
            _camera.orthographicSize = Mathf.Clamp(_camera.orthographicSize, minZoom, EffectiveMaxZoom());
            if (clampToMapBounds) ClampToMapBounds();
        }

        private void HandleZoom()
        {
            if (Mouse.current == null) return;

            float scrollY = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Approximately(scrollY, 0f)) return;
            if (UIPointerUtility.IsPointerOverBlockingUI()) return; // scroll di atas panel/daftar UI tidak mengubah zoom map

            float notches = scrollY / SCROLL_NOTCH_DIVISOR;
            _camera.orthographicSize = Mathf.Clamp(_camera.orthographicSize - notches * zoomSpeed, minZoom, EffectiveMaxZoom());
        }

        private float EffectiveMaxZoom()
        {
            float max = Mathf.Max(minZoom, maxZoom);
            if (!autoLimitZoomOutToMap || mapLoader == null || mapLoader.CurrentMapData == null) return max;
            var d = mapLoader.CurrentMapData;
            float margin = zoomOutMarginCells * d.cellSize;
            float halfH = (d.mapHeight * d.cellSize) * 0.5f + margin;
            float halfW = ((d.mapWidth * d.cellSize) * 0.5f + margin) / Mathf.Max(0.01f, _camera.aspect);
            float fit = Mathf.Max(halfH, halfW); // size yang membuat seluruh map + margin muat di layar
            return Mathf.Clamp(fit, minZoom, max);
        }

        private void HandlePan()
        {
            Vector2 moveInput = ReadMoveInput();
            if (moveInput == Vector2.zero) return;

            // Kecepatan pan diskalakan dengan orthographic size supaya kecepatan pan terasa
            // konsisten secara visual di layar, baik saat zoom in maupun zoom out.
            float effectiveSpeed = panSpeed * _camera.orthographicSize;
            Vector3 delta = new Vector3(moveInput.x, moveInput.y, 0f).normalized * effectiveSpeed * Time.deltaTime;
            transform.position += delta;
        }

        private Vector2 ReadMoveInput()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return Vector2.zero;

            float moveX = 0f;
            float moveY = 0f;
            if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) moveX -= 1f;
            if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) moveX += 1f;
            if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) moveY -= 1f;
            if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) moveY += 1f;

            return new Vector2(moveX, moveY);
        }

        private void ClampToMapBounds()
        {
            if (mapLoader == null || mapLoader.CurrentMapData == null) return;

            var data = mapLoader.CurrentMapData;
            Vector3 origin = mapLoader.grid != null ? mapLoader.grid.transform.position : Vector3.zero;
            float mapWorldWidth = data.mapWidth * data.cellSize;
            float mapWorldHeight = data.mapHeight * data.cellSize;

            float halfHeight = _camera.orthographicSize;
            float halfWidth = halfHeight * _camera.aspect;

            // Overscroll: seberapa jauh kamera boleh melewati tepi map, supaya sel di pojok map
            // tetap bisa ditaruh di tengah layar tanpa "mentok" di pojok. minVisibleFraction=0.5
            // (default) berarti tepat cukup untuk menengahkan pojok map, dengan separuh layar
            // masih menampilkan isi map di titik paling ekstrem itu.
            float overscrollX = (halfWidth * 2f) * (1f - minVisibleFraction);
            float overscrollY = (halfHeight * 2f) * (1f - minVisibleFraction);

            float minX = origin.x + halfWidth - overscrollX;
            float maxX = origin.x + mapWorldWidth - halfWidth + overscrollX;
            float minY = origin.y + halfHeight - overscrollY;
            float maxY = origin.y + mapWorldHeight - halfHeight + overscrollY;

            // Kalau map lebih kecil dari area pandang kamera (misal saat sangat zoom out),
            // min > max secara matematis - dalam kasus itu kamera dikunci ke tengah map saja.
            float clampedX = minX <= maxX ? Mathf.Clamp(transform.position.x, minX, maxX) : origin.x + mapWorldWidth * 0.5f;
            float clampedY = minY <= maxY ? Mathf.Clamp(transform.position.y, minY, maxY) : origin.y + mapWorldHeight * 0.5f;

            transform.position = new Vector3(clampedX, clampedY, transform.position.z);
        }
    }
}