// UIPalette.cs
// Warna bersama yang sebelumnya diulang di banyak skrip.
// Dipakai sebagai nilai bawaan field Inspector (nilai yang sudah tersimpan di scene/prefab tidak berubah)
// dan untuk warna yang dibuat lewat kode.

using UnityEngine;

namespace Game.Map
{
    public static class UIPalette
    {
        // Bar / teks HP
        public static readonly Color HpHigh = new Color(0.2f, 0.85f, 0.2f);   // > 60%
        public static readonly Color HpMid = new Color(0.95f, 0.85f, 0.15f);  // 31-60%
        public static readonly Color HpLow = new Color(0.9f, 0.2f, 0.2f);     // <= 30%

        // Teks nilai / stat
        public static readonly Color ValueBlue = new Color(0.1f, 0.2f, 0.85f);
        public static readonly Color StatReduced = new Color(1f, 0.4f, 0.4f);
        public static readonly Color StatIncreased = new Color(0.4f, 0.9f, 0.45f);

        // Pilihan di menu
        public static readonly Color HighlightGold = new Color(1f, 0.9f, 0.5f);

        // Latar / overlay
        public static readonly Color DarkOverlay = new Color(0f, 0f, 0f, 0.85f);
        public static readonly Color TutorialPanel = new Color(0.1f, 0.12f, 0.16f, 0.98f);
        public static readonly Color TutorialButton = new Color(0.15f, 0.55f, 0.85f, 1f);
        public static readonly Color ScrollHandle = new Color(0.8f, 0.8f, 0.8f, 1f);
        public static readonly Color ScrollTrack = new Color(0f, 0f, 0f, 0.35f);
    }
}
