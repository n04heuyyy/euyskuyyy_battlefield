// GameLog.cs
// Log informasi untuk debugging. Hanya aktif di Editor dan Development Build; di build rilis
// pemanggilannya (termasuk pembentukan teksnya) dibuang oleh compiler. Warning/error tetap pakai Debug.LogWarning/LogError.

using System.Diagnostics;

namespace Game.Map
{
    public static class GameLog
    {
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        public static void Info(string message) => UnityEngine.Debug.Log(message);
    }
}
