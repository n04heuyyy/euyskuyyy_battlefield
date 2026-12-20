// ModalBlocker.cs
// Letakkan di: Assets/Scripts/Map/ModalBlocker.cs (folder mana pun di luar "Editor")
//
// Layar penuh transparan tepat di bawah sebuah panel modal: menangkap semua klik (UI lain tidak bisa ditekan)
// dan ditandai UIBlocksWorldClicks (klik tidak tembus ke map). Dipakai di Full Info Panel, Ability Info, kamus, dll.
// Kegelapan SAMA di semua panel: kalau sudah ada modal lain yang terbuka, blocker ini tetap menangkap klik tapi tidak menambah gelap.
// Pemakaian: private readonly ModalBlocker _blocker = new ModalBlocker();  _blocker.Show(panelRoot);  _blocker.Hide();

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Map
{
    public sealed class ModalBlocker
    {
        private static readonly List<ModalBlocker> s_open = new List<ModalBlocker>();
        private const int TooltipSorting = 5000;

        private GameObject _go;
        private Image _img;
        public float alpha = 0.35f;
        /// <summary>Tambahan sortingOrder (dipakai hanya kalau panel bersarang di container lain). Panel yang harus di atas panel lain diberi nilai lebih besar.</summary>
        public int sortingBoost = 100;
        /// <summary>Selalu pakai Canvas override (untuk dialog yang harus di atas segalanya, mis. Notice/Confirm).</summary>
        public bool alwaysOverride;

        /// <summary>Tooltip harus tampil di atas panel modal (juga yang memakai Canvas override sorting): panggil saat tooltip ditampilkan.</summary>
        public static void RaiseTooltip(GameObject tip)
        {
            if (tip == null) return;
            Canvas c = tip.GetComponent<Canvas>();
            if (c == null) c = tip.AddComponent<Canvas>();
            c.overrideSorting = true;
            c.sortingOrder = TooltipSorting;
        }

        /// <summary>Canvas paling atas (root sebenarnya) dari sebuah objek. Canvas.rootCanvas TIDAK bisa dipakai: untuk canvas dengan overrideSorting
        /// (mis. panel dialog setelah pernah dibuka) ia mengembalikan canvas itu sendiri, bukan root.</summary>
        public static Canvas TopCanvas(Transform t)
        {
            if (t == null) return null;
            Canvas[] all = t.GetComponentsInParent<Canvas>(true); // dari objek sendiri naik ke root
            return all.Length > 0 ? all[all.Length - 1] : null;
        }

        /// <summary>Panggil SETELAH panelRoot diaktifkan.</summary>
        public void Show(GameObject panelRoot)
        {
            if (panelRoot == null) return;
            Canvas root = TopCanvas(panelRoot.transform);
            if (root == null) return;

            if (_go == null)
            {
                _go = new GameObject("ModalBlocker", typeof(RectTransform), typeof(Image), typeof(UIBlocksWorldClicks));
                _go.transform.SetParent(root.transform, false);
                var rt = (RectTransform)_go.transform;
                rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
                _img = _go.GetComponent<Image>();
                _img.raycastTarget = true;
            }

            // Modal lain yang masih terbuka? Maka blocker ini transparan (hanya menangkap klik).
            s_open.RemoveAll(b => b == null || b._go == null || !b._go.activeSelf);
            bool others = s_open.Exists(b => b != this);
            _img.color = new Color(0f, 0f, 0f, others ? 0f : alpha);
            _go.SetActive(true);
            if (!s_open.Contains(this)) s_open.Add(this);

            if (alwaysOverride || panelRoot.transform.parent != root.transform)
            {
                // Panel bersarang (mis. di menu utama): urutan sibling tidak cukup, pakai Canvas override.
                Canvas bc = _go.GetComponent<Canvas>();
                if (bc == null) { bc = _go.AddComponent<Canvas>(); _go.AddComponent<GraphicRaycaster>(); }
                bc.overrideSorting = true; bc.sortingOrder = root.sortingOrder + sortingBoost;
                Canvas pc = panelRoot.GetComponent<Canvas>();
                if (pc == null) { pc = panelRoot.AddComponent<Canvas>(); if (panelRoot.GetComponent<GraphicRaycaster>() == null) panelRoot.AddComponent<GraphicRaycaster>(); }
                pc.overrideSorting = true; pc.sortingOrder = root.sortingOrder + sortingBoost + 1;
                return;
            }

            // Urutan: blocker lalu panel (cabang teratas yang memuat panel) di paling depan.
            _go.transform.SetAsLastSibling();
            Transform top = panelRoot.transform;
            while (top.parent != null && top.parent != root.transform) top = top.parent;
            if (top.parent == root.transform) top.SetAsLastSibling();
        }

        public void Hide()
        {
            if (_go != null) _go.SetActive(false);
            s_open.Remove(this);
        }
    }
}