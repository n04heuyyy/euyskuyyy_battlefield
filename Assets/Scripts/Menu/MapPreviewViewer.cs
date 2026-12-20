// MapPreviewViewer.cs
// Preview peta besar di menu: berbingkai, latar sekelilingnya digelapkan, roda mouse = zoom,
// geser (drag) = pindah; klik kanan / Esc = tutup. Dipakai MainMenuUI (field Inspector tetap di sana).

using UnityEngine;
using UnityEngine.UI;

namespace Game.Map
{
    public sealed class MapPreviewViewer
    {
        // Diisi ulang oleh pemilik sebelum dipakai.
        public GameObject root;
        public Image image;
        public Color borderColor;
        public float borderWidth;
        public Color dimColor;
        public Vector2 zoomRange;

        private GameObject _dim;
        private Image[] _frame;
        private Vector2 _baseSize;
        private bool _pressing, _dragged;
        private Vector2 _dragLast;

        public bool IsOpen => root != null && root.activeSelf;

        public void Show(Sprite sprite)
        {
            if (root == null || sprite == null) return;
            if (image != null)
            {
                RectTransform prt = image.rectTransform;
                if (_baseSize == Vector2.zero) _baseSize = prt.rect.size;
                image.sprite = sprite; image.preserveAspect = false;
                // Ukuran gambar disesuaikan dengan rasio sprite supaya bingkai solid menempel rapat di tepi gambar (tanpa sisa letterbox).
                float fit = Mathf.Min(_baseSize.x / sprite.rect.width, _baseSize.y / sprite.rect.height);
                prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
                prt.sizeDelta = new Vector2(sprite.rect.width * fit, sprite.rect.height * fit);
                var ol = image.GetComponent<Outline>();
                if (ol != null) ol.enabled = false;
                EnsureFrame(prt);
                image.rectTransform.localScale = Vector3.one;
                image.rectTransform.anchoredPosition = Vector2.zero;
            }
            EnsureDim();
            root.SetActive(true);
            root.transform.SetAsLastSibling();
            if (_dim != null)
            {
                _dim.SetActive(true);
                _dim.transform.SetSiblingIndex(Mathf.Max(0, root.transform.GetSiblingIndex() - 1)); // tepat di BAWAH preview: hanya sekelilingnya yang gelap
            }
            foreach (Button bt in root.GetComponentsInChildren<Button>(true)) // tidak ada tombol di preview besar
                if (bt != null && bt.gameObject != root) bt.gameObject.SetActive(false);
        }

        public void Close()
        {
            if (root != null) root.SetActive(false);
            if (_dim != null) _dim.SetActive(false);
        }

        /// <summary>Panggil tiap frame: zoom roda mouse, drag, klik kanan = tutup.</summary>
        public void Tick()
        {
            if (!IsOpen || image == null) return;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse == null) return;
            RectTransform rt = image.rectTransform;
            float wheel = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) > 0.01f)
            {
                float z = Mathf.Clamp(rt.localScale.x * (wheel > 0 ? 1.15f : 1f / 1.15f), zoomRange.x, zoomRange.y);
                rt.localScale = new Vector3(z, z, 1f);
            }
            if (mouse.rightButton.wasPressedThisFrame) { Close(); return; }
            Vector2 pos = mouse.position.ReadValue();
            if (mouse.leftButton.wasPressedThisFrame) { _pressing = true; _dragged = false; _dragLast = pos; }
            if (_pressing && mouse.leftButton.isPressed)
            {
                Vector2 d = pos - _dragLast;
                if (d.sqrMagnitude > 0f)
                {
                    if (!_dragged && d.magnitude < 4f) return;
                    _dragged = true;
                    float ps = rt.parent != null ? rt.parent.lossyScale.x : 1f;
                    rt.anchoredPosition += d / (ps <= 0f ? 1f : ps);
                    _dragLast = pos;
                }
            }
            if (mouse.leftButton.wasReleasedThisFrame) { _pressing = false; _dragged = false; }
        }

        // Bingkai solid 4 sisi di luar tepi gambar (menggantikan Outline yang tampak bergerigi di sudut).
        private void EnsureFrame(RectTransform img)
        {
            float w = Mathf.Max(1f, borderWidth);
            if (_frame == null || _frame[0] == null)
            {
                _frame = new Image[4];
                for (int i = 0; i < 4; i++)
                {
                    var go = new GameObject("PreviewFrame" + i, typeof(RectTransform), typeof(Image));
                    go.transform.SetParent(img, false);
                    _frame[i] = go.GetComponent<Image>();
                    _frame[i].raycastTarget = false;
                }
            }
            for (int i = 0; i < 4; i++)
            {
                var r = _frame[i].rectTransform;
                _frame[i].color = borderColor;
                r.anchoredPosition = Vector2.zero;
                switch (i)
                {
                    case 0: r.anchorMin = new Vector2(0, 1); r.anchorMax = new Vector2(1, 1); r.pivot = new Vector2(0.5f, 0f); r.sizeDelta = new Vector2(2 * w, w); break; // atas
                    case 1: r.anchorMin = new Vector2(0, 0); r.anchorMax = new Vector2(1, 0); r.pivot = new Vector2(0.5f, 1f); r.sizeDelta = new Vector2(2 * w, w); break; // bawah
                    case 2: r.anchorMin = new Vector2(0, 0); r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(1f, 0.5f); r.sizeDelta = new Vector2(w, 0); break;     // kiri
                    default: r.anchorMin = new Vector2(1, 0); r.anchorMax = new Vector2(1, 1); r.pivot = new Vector2(0f, 0.5f); r.sizeDelta = new Vector2(w, 0); break;    // kanan
                }
            }
        }

        // Lapisan gelap seukuran canvas di belakang preview (menghalangi klik ke belakang).
        private void EnsureDim()
        {
            if (_dim != null || root == null) return;
            Transform parent = root.transform.parent; // saudara root supaya urutan render-nya tepat di belakang preview
            _dim = new GameObject("PreviewDim", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            _dim.GetComponent<LayoutElement>().ignoreLayout = true;
            _dim.transform.SetParent(parent, false);
            var rt = (RectTransform)_dim.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            var img = _dim.GetComponent<Image>();
            img.color = dimColor; img.raycastTarget = true;
            _dim.SetActive(false);
        }
    }
}
