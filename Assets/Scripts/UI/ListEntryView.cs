// ListEntryView.cs
// Letakkan di: Assets/Scripts/Map/ListEntryView.cs (folder mana pun di luar "Editor")
//
// Opsional: pasang di PREFAB entri daftar (Button) untuk UnitListPanelUI dan isi field-nya.
//   icon      : Image ikon (unit / teknologi)
//   nameText  : nama
//   subText   : baris di bawah nama (unit: nama peningkatan/upgrade; teknologi: deskripsi)
//   turnsText : kanan bawah (unit: giliran produksi = cost)
// Kalau tidak dipasang, UnitListPanelUI membuatnya otomatis: icon = Image anak pertama (bukan latar tombol),
// teks berurutan dari atas hierarki = nama, sub, turns.

using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Map
{
    public class ListEntryView : MonoBehaviour
    {
        public Image icon;
        public TMP_Text nameText;
        public TMP_Text subText;
        public TMP_Text turnsText;

        private bool _colorCaptured;
        private Color _subDefaultColor = Color.white;

        /// <summary>Warna teks bawah nama: warning=true memakai warnaWarning (mis. merah untuk syarat), false = warna aslinya di prefab.</summary>
        public void SetSubWarning(bool warning, Color warningColor)
        {
            if (subText == null) return;
            if (!_colorCaptured) { _colorCaptured = true; _subDefaultColor = subText.color; }
            subText.color = warning ? warningColor : _subDefaultColor;
        }

        // ---- Mode icon saja: hanya tombolnya + ikon di tengah; Image anak lain (frame/BG tambahan) disembunyikan ----
        private bool _layoutCaptured;
        private Vector2 _iconAMin, _iconAMax, _iconPivot, _iconPos, _iconSize;
        private readonly System.Collections.Generic.List<Graphic> _extraGraphics = new System.Collections.Generic.List<Graphic>();
        private readonly System.Collections.Generic.List<bool> _extraWasEnabled = new System.Collections.Generic.List<bool>();

        private void CaptureLayout()
        {
            if (_layoutCaptured) return;
            _layoutCaptured = true;
            if (icon != null)
            {
                var r = icon.rectTransform;
                _iconAMin = r.anchorMin; _iconAMax = r.anchorMax; _iconPivot = r.pivot; _iconPos = r.anchoredPosition; _iconSize = r.sizeDelta;
            }
            Button btn = GetComponent<Button>();
            Graphic own = btn != null ? btn.targetGraphic : GetComponent<Graphic>();
            foreach (Graphic g in GetComponentsInChildren<Graphic>(true))
            {
                if (g == own || g == icon || g is TMP_Text || g.gameObject == gameObject) continue;
                _extraGraphics.Add(g);
                _extraWasEnabled.Add(g.enabled);
            }
        }

        /// <summary>on = icon saja (ikon di tengah, graphic anak lain mati); off = tampilan normal prefab.</summary>
        public void SetIconOnlyLayout(bool on, bool hideExtras = true)
        {
            CaptureLayout();
            if (hideExtras)
            {
                for (int i = 0; i < _extraGraphics.Count; i++)
                    if (_extraGraphics[i] != null) _extraGraphics[i].enabled = on ? false : _extraWasEnabled[i];
                // Layout Group di tombol (mis. Horizontal Layout) menggeser ikon ke tepi: matikan di mode icon saja.
                foreach (LayoutGroup lg in GetComponents<LayoutGroup>()) lg.enabled = !on;
            }
            if (icon == null) return;
            var le = icon.GetComponent<LayoutElement>();
            if (le != null) le.ignoreLayout = on;
            var r = icon.rectTransform;
            if (on)
            {
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
                r.anchoredPosition = Vector2.zero;
            }
            else
            {
                r.anchorMin = _iconAMin; r.anchorMax = _iconAMax; r.pivot = _iconPivot; r.anchoredPosition = _iconPos; r.sizeDelta = _iconSize;
            }
        }

        public static ListEntryView Ensure(Button button)
        {
            var v = button.GetComponent<ListEntryView>();
            if (v == null) v = button.gameObject.AddComponent<ListEntryView>();

            if (v.icon == null) v.icon = UnitIconUtility.FindIconImage(button.transform, button.targetGraphic, true);
            if (v.icon != null) v.icon.transform.SetAsLastSibling(); // icon di DEPAN gambar latar / frame saudaranya

            TMP_Text[] texts = button.GetComponentsInChildren<TMP_Text>(true);
            // Pertama cocokkan lewat nama objek, sisanya menurut urutan hierarki.
            foreach (TMP_Text t in texts)
            {
                string n = t.gameObject.name.ToLowerInvariant();
                if (v.nameText == null && n.Contains("name")) v.nameText = t;
                else if (v.subText == null && (n.Contains("sub") || n.Contains("desc") || n.Contains("upgrade"))) v.subText = t;
                else if (v.turnsText == null && (n.Contains("turn") || n.Contains("time") || n.Contains("waktu"))) v.turnsText = t;
            }
            foreach (TMP_Text t in texts)
            {
                if (t == v.nameText || t == v.subText || t == v.turnsText) continue;
                if (v.nameText == null) v.nameText = t;
                else if (v.subText == null) v.subText = t;
                else if (v.turnsText == null) v.turnsText = t;
            }
            return v;
        }

        public void SetTexts(string name, string sub, string turns)
        {
            Set(nameText, name);
            Set(subText, sub);
            Set(turnsText, turns);
        }

        private static void Set(TMP_Text t, string value)
        {
            if (t == null) return;
            t.text = value ?? "";
        }

        /// <summary>Mode "icon saja": semua teks disembunyikan.</summary>
        public void SetTextsVisible(bool visible)
        {
            if (nameText != null) nameText.gameObject.SetActive(visible);
            if (subText != null) subText.gameObject.SetActive(visible);
            if (turnsText != null) turnsText.gameObject.SetActive(visible);
        }
    }
}