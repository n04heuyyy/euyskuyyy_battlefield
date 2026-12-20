// SceneRefs.cs
// Titik akses tunggal untuk objek scene yang dicari lewat FindAnyObjectByType.
// Hasil di-cache dan dicari ulang otomatis kalau objeknya sudah dihancurkan (pindah scene).

using UnityEngine;

namespace Game.Map
{
    public static class SceneRefs
    {
        private static UnitInteractionController _interaction;
        private static GridMapLoader _mapLoader;
        private static TurnManager _turns;
        private static CameraController _camera;
        private static NoticeDialogUI _notice;
        private static ConfirmDialogUI _confirm;
        private static FogOfWar _fog;
        private static GameRules _rules;

        public static UnitInteractionController Interaction => Get(ref _interaction);
        public static TurnManager Turns => Get(ref _turns);
        public static CameraController CameraCtrl => Get(ref _camera);
        public static NoticeDialogUI Notice => Get(ref _notice);
        public static ConfirmDialogUI Confirm => Get(ref _confirm);
        public static FogOfWar Fog => Get(ref _fog);

        /// <summary>Utamakan singleton Current; kalau belum ada, cari di scene.</summary>
        public static GridMapLoader MapLoader => GridMapLoader.Current != null ? GridMapLoader.Current : Get(ref _mapLoader);
        public static GameRules Rules => GameRules.Current != null ? GameRules.Current : Get(ref _rules);

        /// <summary>Pemilik yang sedang aktif (sudut pandang tampilan); <paramref name="fallback"/> kalau controller belum ada.</summary>
        public static int ViewerOwner(int fallback)
        {
            UnitInteractionController c = Interaction;
            return c != null ? c.activeOwner : fallback;
        }

        /// <summary>True kalau giliran <paramref name="owner"/> sedang aktif.</summary>
        public static bool IsOwnersTurn(int owner)
        {
            UnitInteractionController c = Interaction;
            return c != null && c.activeOwner == owner;
        }

        private static T Get<T>(ref T cache) where T : Object
        {
            if (cache == null) cache = Object.FindAnyObjectByType<T>();
            return cache;
        }
    }
}
