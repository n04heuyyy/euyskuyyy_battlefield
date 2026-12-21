// UnitIconUtility.cs
// Letakkan di: Assets/Scripts/Map/UnitIconUtility.cs (folder mana pun di luar "Editor")
//
// Utilitas icon bersama (ukuran icon, label kategori, tooltip, layout power) untuk UnitInfoPanelUI dan UnitFullInfoPanelUI.
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Map
{
    public static class UnitIconUtility
    {
        /// <summary>Icon tipe damage: Normal = peluru, selain itu = ledakan. Null kalau sprite-nya belum diisi di Inspector (icon disembunyikan).</summary>
        public static Sprite GetDamageTypeIcon(DamageType type, Sprite customBullet, Sprite customExplosive)
        {
            return type == DamageType.Normal ? customBullet : customExplosive;
        }

        // ---------------------------------------------------------------------------------
        // ICON KATEGORI PER SUB-CLASS (TargetClass leaf) + ICON TAG PERAN
        // ---------------------------------------------------------------------------------

        /// <summary>Teks yang muncul saat icon kategori di-hover.</summary>
        public static string GetCategoryLabel(TargetClass targetClass)
        {
            switch (targetClass)
            {
                case TargetClass.Infantry: return "Infantry";
                case TargetClass.Vehicle: return "Vehicle";
                case TargetClass.VehicleLight: return "Light Vehicle";
                case TargetClass.VehicleHeavy: return "Heavy Vehicle";
                case TargetClass.VehicleNoncombat: return "Non-combat Vehicle";
                case TargetClass.Tank: return "Tank";
                case TargetClass.TankLight: return "Light Tank";
                case TargetClass.TankMedium: return "Medium Tank";
                case TargetClass.TankHeavy: return "Heavy Tank";
                case TargetClass.Building: return "Building";
                case TargetClass.MegaBuilding: return "Mega Building";
                case TargetClass.TowedArtillery: return "Towed Artillery";
                case TargetClass.SelfPropelledArtillery: return "Self-Propelled Artillery";
                case TargetClass.ArtilleryAA: return "Artillery / AA";
                case TargetClass.TownCenter: return "Town Center (TC)";
                case TargetClass.ATInfantry: return "AT Infantry";
                case TargetClass.Machinegunner: return "Machinegunner";
                case TargetClass.Sniper: return "Sniper";
                case TargetClass.Engineer: return "Engineer";
                case TargetClass.FixedArtillery: return "Fixed Artillery";
                case TargetClass.Bunker: return "Bunker";
                default: return targetClass.ToString();
            }
        }

        /// <summary>Teks yang muncul saat icon tag peran di-hover.</summary>
        public static string GetRoleTagLabel(UnitRoleTag tag)
        {
            switch (tag)
            {
                case UnitRoleTag.AntiTank: return "Anti Tank";
                case UnitRoleTag.AntiInfantry: return "Anti Infantry";
                case UnitRoleTag.AntiAir: return "Anti Air";
                case UnitRoleTag.AntiBuilding: return "Anti Building";
                default: return tag.ToString();
            }
        }

        /// <summary>
        /// Paksa sebuah Image icon muat dalam kotak size x size (default UI: 30), apa pun dimensi
        /// sprite aslinya: rect dikunci, LayoutElement override ukuran preferred sprite (supaya
        /// Layout Group tidak memakai ukuran asli sprite), dan preserveAspect menjaga proporsi.
        /// size <= 0 = pakai ukuran rect template yang sudah ada.
        /// </summary>
        /// <summary>
        /// Rapatkan angka power + icon action dalam 1 grup yang sisi kanannya tetap dan melebar ke KIRI sesuai
        /// jumlah icon (lihat PowerValueGroup). Panggil SETIAP KALI jumlah icon / teks power berubah.
        /// </summary>
        public static void LayoutPowerGroup(RectTransform group, TMP_Text valueText, Transform iconContainer, float iconSize, float gap, bool noIcons = false, RectTransform noIconsReference = null, float noIconsX = 205f, float iconOffsetY = 0f, bool autoAlignIcons = false)
        {
            if (group == null) return;
            var g = group.GetComponent<PowerValueGroup>();
            if (g == null) g = group.gameObject.AddComponent<PowerValueGroup>();
            g.Layout(valueText, iconContainer, iconSize, gap, noIcons, noIconsReference, noIconsX, iconOffsetY, autoAlignIcons);
        }

        /// <summary>
        /// Cari Image icon di dalam sebuah Button (selain Image tombol itu sendiri). Kalau prefab tidak punya,
        /// dibuatkan otomatis sebagai anak "Icon" (mengisi tombol dengan margin) supaya icon tetap tampil.
        /// </summary>
        private static bool LooksLikeBackground(string lowerName)
        {
            return lowerName.Contains("bg") || lowerName.Contains("background") || lowerName.Contains("frame")
                || lowerName.Contains("border") || lowerName.Contains("star") || lowerName.Contains("fav") || lowerName.Contains("bintang");
        }

        /// <summary>
        /// Cari Image icon di bawah root (selain root & Image tombol). Prioritas: anak bernama "icon" (bukan bg/frame/star),
        /// lalu anak lain yang namanya bukan bg/frame/star. allowBackgroundFallback=true: kalau hanya ada bg, pakai yang pertama.
        /// </summary>
        public static Image FindIconImage(Transform root, Graphic exclude, bool allowBackgroundFallback)
        {
            if (root == null) return null;
            Image plain = null, any = null;
            foreach (Image img in root.GetComponentsInChildren<Image>(true))
            {
                if (img == exclude || img.transform == root) continue;
                string n = img.gameObject.name.ToLowerInvariant();
                bool bg = LooksLikeBackground(n);
                if (!bg && n.Contains("icon")) return img;
                if (!bg && plain == null) plain = img;
                if (any == null) any = img;
            }
            return plain != null ? plain : (allowBackgroundFallback ? any : null);
        }

        /// <summary>
        /// Cari Image icon di dalam sebuah Button (selain Image tombol itu sendiri). Kalau prefab tidak punya,
        /// dibuatkan otomatis sebagai anak "Icon" (mengisi tombol dengan margin) supaya icon tetap tampil.
        /// bringToFront=true: icon dipindah jadi anak terakhir di induknya supaya tampil DI DEPAN gambar latar saudaranya.
        /// </summary>
        public static Image EnsureIcon(Button button, float padding = 6f, bool bringToFront = false)
        {
            if (button == null) return null;
            Image found = FindIconImage(button.transform, button.targetGraphic, false);
            if (found != null)
            {
                if (bringToFront) found.transform.SetAsLastSibling();
                return found;
            }

            var go = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(button.transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            RectTransform br = (RectTransform)button.transform;
            float side = Mathf.Max(8f, Mathf.Min(br.rect.width, br.rect.height) - padding * 2f);
            rt.sizeDelta = new Vector2(side, side);
            var icon = go.GetComponent<Image>();
            icon.raycastTarget = false;
            icon.preserveAspect = true;
            return icon;
        }

        private static readonly System.Collections.Generic.Dictionary<GameObject, Vector2> s_tipPad = new System.Collections.Generic.Dictionary<GameObject, Vector2>();

        /// <summary>True (default) = latar tooltip juga menyesuaikan LEBAR baris terpanjang. Set false untuk lebar tetap.</summary>
        public static bool FitTooltipWidth = true;

        /// <summary>
        /// Latar tooltip dibuat PAS dengan teks: lebar = baris terpanjang, tinggi = jumlah baris (diukur langsung dari TMP, tanpa bungkus baris) + padding.
        /// Padding dibaca sekali dari desain awal (LayoutGroup di tooltip, atau selisih ukuran latar - label) dan dibatasi supaya tidak ada ruang kosong berlebih.
        /// Label otomatis dipusatkan di latar. Panggil setelah label.text diisi.
        /// </summary>
        public static void FitTooltip(GameObject root, TMP_Text label)
        {
            if (root == null || label == null) return;
            var rootRt = root.transform as RectTransform;
            if (rootRt == null) return;

            label.textWrappingMode = TextWrappingModes.NoWrap; // tinggi mengikuti jumlah baris (\n), bukan lebar label
            label.overflowMode = TextOverflowModes.Overflow;
            var fitter = root.GetComponent<ContentSizeFitter>();
            if (fitter != null && fitter.enabled) fitter.enabled = false; // ukuran diatur di sini

            RectTransform lrt = label.rectTransform;
            if (!s_tipPad.TryGetValue(root, out Vector2 pad))
            {
                LayoutGroup lg = root.GetComponent<LayoutGroup>();
                float px, py;
                if (lg != null) { px = lg.padding.horizontal; py = lg.padding.vertical; }
                else
                {
                    bool stretchX0 = !Mathf.Approximately(lrt.anchorMin.x, lrt.anchorMax.x);
                    bool stretchY0 = !Mathf.Approximately(lrt.anchorMin.y, lrt.anchorMax.y);
                    px = stretchX0 ? -lrt.sizeDelta.x : rootRt.rect.width - lrt.rect.width;
                    py = stretchY0 ? -lrt.sizeDelta.y : rootRt.rect.height - lrt.rect.height;
                }
                pad = new Vector2(Mathf.Clamp(px, 12f, 40f), Mathf.Clamp(py, 8f, 28f));
                s_tipPad[root] = pad;
            }

            string text = (label.text ?? "").TrimEnd('\n', '\r', ' ');
            Vector2 pref = label.GetPreferredValues(text);

            float w = FitTooltipWidth ? pref.x + pad.x : rootRt.rect.width;
            float h = pref.y + pad.y;
            rootRt.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, w);
            rootRt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, h);

            bool stretchX = !Mathf.Approximately(lrt.anchorMin.x, lrt.anchorMax.x);
            bool stretchY = !Mathf.Approximately(lrt.anchorMin.y, lrt.anchorMax.y);
            if (!(stretchX && stretchY) && root.GetComponent<LayoutGroup>() == null)
            {
                // Label tidak mengikuti ukuran latar: pusatkan di latar dengan ukuran persis teks.
                lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0.5f);
                lrt.pivot = new Vector2(0.5f, 0.5f);
                lrt.anchoredPosition = Vector2.zero;
                lrt.sizeDelta = new Vector2(Mathf.Min(pref.x + 2f, w), pref.y);
            }
        }

        public static void ApplyIconSize(Image image, float size)
        {
            if (image == null) return;
            RectTransform rt = image.rectTransform;
            if (size <= 0f) size = Mathf.Max(1f, Mathf.Min(rt.rect.width, rt.rect.height));

            image.preserveAspect = true;
            image.raycastTarget = false; // icon dekoratif tidak boleh menghalangi tombol di belakang/sekitarnya
            rt.sizeDelta = new Vector2(size, size);

            LayoutElement le = image.GetComponent<LayoutElement>();
            if (le == null) le = image.gameObject.AddComponent<LayoutElement>();
            le.minWidth = size; le.minHeight = size;
            le.preferredWidth = size; le.preferredHeight = size;
            le.flexibleWidth = 0f; le.flexibleHeight = 0f;
        }

    }
}