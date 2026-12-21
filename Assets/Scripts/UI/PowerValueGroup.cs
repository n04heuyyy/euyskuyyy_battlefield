// PowerValueGroup.cs
// Letakkan di: Assets/Scripts/Map/PowerValueGroup.cs (folder mana pun di luar "Editor")
//
// Menyusun angka power + container icon action dalam 1 grup yang SISI KANANNYA TETAP dan melebar ke KIRI
// sesuai jumlah icon (angka dan icon bergeser bersama, selalu berdekatan dan tetap di dalam kotak).
// Dipasang otomatis oleh UnitIconUtility.LayoutPowerGroup pada RectTransform "powerGroup" (tidak perlu manual).
// Tepi kanan & tinggi tengah grup diambil SEKALI dari posisi awal yang kamu susun di Canvas; setelah itu
// grup diberi anchor titik di tengah parent-nya supaya tidak terpengaruh anchor/stretch asal.

using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Map
{
    public class PowerValueGroup : MonoBehaviour
    {
        private RectTransform _rt;
        private bool _initialized;
        private Transform _origParent; // parent asli (dipulihkan saat bukan mode None)
        private Vector3 _rightMiddleLocal; // titik tepi-kanan-tengah, koordinat lokal parent grup
        private Vector3 _centerLocal;      // titik tengah rect angka awal, koordinat lokal parent grup

        public void Layout(TMP_Text value, Transform iconContainer, float iconSize, float gap, bool noIcons = false, RectTransform noIconsReference = null, float noIconsX = 205f, float iconOffsetY = 0f, bool autoAlignIcons = false)
        {
            if (_rt == null) _rt = (RectTransform)transform;

            if (!_initialized && value != null)
            {
                _initialized = true;
                // Acuan posisi = angka power yang kamu letakkan di scene (tepi kanan & tengah vertikalnya), BUKAN posisi
                // objek grup. Grup dipindah ke parent yang sama dengan angka, lalu posisinya diatur lewat world-position
                // sehingga tidak tergantung anchor/pivot objek grup.
                RectTransform vr0 = value.rectTransform;
                Canvas.ForceUpdateCanvases();
                Vector3[] c = new Vector3[4];
                vr0.GetWorldCorners(c);
                Vector3 worldPoint = (c[2] + c[3]) * 0.5f; // tepi kanan, tengah
                Vector3 worldCenter = (c[0] + c[2]) * 0.5f; // tengah rect

                Transform textParent = vr0.parent;
                if (textParent != null && textParent != _rt && _rt.parent != textParent && !textParent.IsChildOf(_rt))
                {
                    _rt.SetParent(textParent, false);
                    _rt.SetSiblingIndex(vr0.GetSiblingIndex());
                }
                _rt.anchorMin = _rt.anchorMax = new Vector2(0.5f, 0.5f);
                // Kalau grup = objek teks itu sendiri (ikon jadi anak teks): pivot kiri; selain itu pivot kanan.
                _rt.pivot = new Vector2(value.rectTransform == _rt ? 0f : 1f, 0.5f);
                _rightMiddleLocal = _rt.parent.InverseTransformPoint(worldPoint);
                _centerLocal = _rt.parent.InverseTransformPoint(worldCenter);
            }
            else if (!_initialized) return;

            if (_origParent != null && _rt.parent != _origParent) { _rt.SetParent(_origParent, false); }
            _origParent = null;

            // Setiap panggilan mulai dari anchor tengah (override noIcons di bawah bisa mengubahnya).
            _rt.anchorMin = _rt.anchorMax = new Vector2(0.5f, 0.5f);
            _rt.pivot = new Vector2(value != null && value.rectTransform == _rt ? 0f : 1f, 0.5f);

            // Angka: satu baris, tidak dipotong/dibungkus.
            float textWidth = 0f, textHeight = 0f;
            if (value != null)
            {
                value.textWrappingMode = TextWrappingModes.NoWrap;
                value.overflowMode = TextOverflowModes.Overflow;
                value.alignment = TextAlignmentOptions.MidlineLeft;
                Vector2 pref = value.GetPreferredValues(value.text);
                textWidth = pref.x;
                textHeight = pref.y;
            }

            // Icon: hitung dari jumlah anak aktif.
            int count = 0;
            float spacing = 2f;
            if (iconContainer != null)
            {
                if (!noIcons) foreach (Transform child in iconContainer) if (child.gameObject.activeSelf) count++;
                var h = iconContainer.GetComponent<HorizontalLayoutGroup>();
                if (h != null) spacing = h.spacing;
            }
            float iconsWidth = count > 0 ? count * iconSize + (count - 1) * spacing : 0f;
            float totalWidth = textWidth + (count > 0 && textWidth > 0f ? gap : 0f) + iconsWidth;
            float height = Mathf.Max(iconSize, textHeight);

            bool selfText = value != null && value.rectTransform == _rt;
            if (selfText)
            {
                // Grup = teks itu sendiri: lebar rect = lebar angka, ikon (anak) di kanannya; tepi kanan gabungan tetap.
                _rt.sizeDelta = new Vector2(textWidth, height);
                _rt.localPosition = new Vector3(noIcons ? _centerLocal.x - totalWidth * 0.5f : _rightMiddleLocal.x - totalWidth, _rightMiddleLocal.y, 0f);
            }
            else
            {
                _rt.sizeDelta = new Vector2(totalWidth, height);
                // Tanpa icon (mis. "None:(" di bangunan): teks dipusatkan di tengah rect angka awal.
                _rt.localPosition = new Vector3(noIcons ? _centerLocal.x + totalWidth * 0.5f : _rightMiddleLocal.x, _rightMiddleLocal.y, 0f);
            }

            // Anak: anchor kiri-tengah, berurutan dari kiri grup.
            if (value != null && !selfText)
            {
                if (value.transform.parent != _rt) value.transform.SetParent(_rt, false);
                var vr = value.rectTransform;
                vr.anchorMin = vr.anchorMax = new Vector2(0f, 0.5f);
                vr.pivot = new Vector2(0f, 0.5f);
                vr.sizeDelta = new Vector2(textWidth, height);
                vr.anchoredPosition = Vector2.zero;
            }
            if (iconContainer != null)
            {
                var cr = (RectTransform)iconContainer;
                if (cr.parent != _rt) cr.SetParent(_rt, false);
                cr.anchorMin = cr.anchorMax = new Vector2(0f, 0.5f);
                cr.pivot = new Vector2(0f, 0.5f);
                cr.sizeDelta = new Vector2(iconsWidth, height);
                // Naik-turun icon: otomatis menyamakan tengah icon dengan tengah GLYPH angka (bukan tengah baris font, yang beda-beda tiap font),
                // ditambah offset manual (positif = naik).
                float alignY = 0f;
                if (autoAlignIcons && value != null && !string.IsNullOrEmpty(value.text))
                {
                    value.ForceMeshUpdate();
                    Bounds tb = value.textBounds;
                    if (tb.size.y > 0.01f) alignY = tb.center.y; // relatif terhadap tengah rect angka (pivot tengah vertikal)
                }
                cr.anchoredPosition = new Vector2(textWidth + (count > 0 && textWidth > 0f ? gap : 0f), alignY + iconOffsetY);

                if (iconContainer.GetComponent<LayoutGroup>() == null)
                {
                    var h = iconContainer.gameObject.AddComponent<HorizontalLayoutGroup>();
                    h.spacing = spacing;
                    h.childAlignment = TextAnchor.MiddleLeft;
                    h.childForceExpandWidth = false; h.childForceExpandHeight = false;
                    h.childControlWidth = false; h.childControlHeight = false;
                }
            }

            // Tanpa icon ("None:(") : sama seperti teks nilai lain - anchor/pivot dari rect referensi, parent sama, anchoredPosition.x = noIconsX.
            if (noIcons)
            {
                Vector3 before = _rt.position;
                Transform refParent = noIconsReference != null ? noIconsReference.parent : null;
                if (refParent != null && _rt.parent != refParent)
                {
                    if (_origParent == null) _origParent = _rt.parent;
                    _rt.SetParent(refParent, false);
                }
                Vector2 amin = new Vector2(1f, 1f), amax = new Vector2(1f, 1f);
                float px = 0f;
                if (noIconsReference != null) { amin = noIconsReference.anchorMin; amax = noIconsReference.anchorMax; px = noIconsReference.pivot.x; }
                _rt.anchorMin = amin; _rt.anchorMax = amax;
                _rt.pivot = new Vector2(px, 0.5f);
                _rt.anchoredPosition = new Vector2(noIconsX, _rt.anchoredPosition.y);
                Vector3 after = _rt.position;
                _rt.position = new Vector3(after.x, before.y, after.z); // tinggi tetap di baris power
            }
        }
    }
}