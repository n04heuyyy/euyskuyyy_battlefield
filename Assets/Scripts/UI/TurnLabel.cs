// TurnLabel.cs
// Letakkan di: Assets/Scripts/Map/TurnLabel.cs (folder mana pun di luar "Editor")
//
// Format teks giliran: nomor putaran lalu pemainnya, nama pemain diberi warna sesuai GameDatabase.teamColors.

using UnityEngine;

namespace Game.Map
{
    public static class TurnLabel
    {
        /// <summary>format: {0} = putaran, {1} = pemain (berwarna). owner berbasis 0.</summary>
        public static string Format(string format, int turnNumber, int owner, GameDatabase database, bool includeName = true)
        {
            string player = includeName ? GameSession.DisplayName(owner) : (owner + 1).ToString();
            if (database != null)
            {
                string hex = ColorUtility.ToHtmlStringRGB(database.GetTeamColor(owner));
                player = $"<color=#{hex}>{player}</color>";
            }
            return string.Format(format, turnNumber, player);
        }
    }
}