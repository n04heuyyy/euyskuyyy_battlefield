// GameSession.cs
// Letakkan di: Assets/Scripts/Map/GameSession.cs (folder mana pun di luar "Editor")
//
// Pengaturan permainan yang dipilih di menu (skirmish) dan dibawa ke scene permainan (static, bertahan antar scene).
// Juga ikut tersimpan di file save (GameSave.session) supaya fog/faksi/warna/regu pulih saat game dimuat.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Map
{
    public enum FogMode
    {
        Revealed,   // tanpa fog of war
        Explored,   // fog of war, tapi semua terrain/object/TC sudah terlihat (hanya unit & bangunan lain yang tertutup)
        Fog,        // semua tile tertutup sampai dijelajahi
    }

    public enum GameMode
    {
        Elimination,  // kalahkan semua musuh
        Generals,     // tiap pemain punya 1 general (unit khusus faksi); general gugur = langsung kalah
    }

    public enum StartingUnits { Minimal, Few, Many }

    public enum StartingTech
    {
        None,
        Industry2,        // hanya teknologi industri sampai level 2
        Industry3,
        UpToIndustry2,    // industri level 2 + semua teknologi lain yang sudah bisa diriset di level itu
        UpToIndustry3,
        SomeTechs,        // daftar manual di FactionDefinition.someStartingTechs
        FullTechs,        // semua teknologi milik faksi
        SamePreset,       // khusus skenario / tutorial: daftar teknologi per pemain diisi di JSON map (startingTechs)
    }

    [Serializable]
    public class PlayerSetup
    {
        public bool isBot;
        public string factionId;
        public int team;        // regu: pemain dengan nomor regu yang sama bersekutu
        public int colorIndex;  // index palet GameDatabase.teamColors (unik antar pemain)
        public string name;     // nama pemain; kosong = nama bawaan (hanya nomor pemain yang ditampilkan)
    }

    [Serializable]
    public class SessionData
    {
        public string mapId;
        public string mapName;
        public FogMode fog = FogMode.Revealed;
        public StartingUnits startingUnits = StartingUnits.Minimal;
        public StartingTech startingTech = StartingTech.None;
        public int unitCap = GameRules.DefaultUnitCap;
        public GameMode gameMode = GameMode.Elimination;
        public List<PlayerSetup> players = new List<PlayerSetup>();
        /// <summary>True kalau permainan ini hasil load save (unit/teknologi awal TIDAK dibagikan lagi).</summary>
        public bool resumed;
        /// <summary>Skenario / tutorial: teknologi awal (preset) tidak meng-upgrade unit yang sudah diletakkan di map.</summary>
        public bool fromScenario;
    }

    public static class GameSession
    {
        public static SessionData Current;
        /// <summary>Map JSON final (sudah difilter jumlah pemain + unit awal) untuk dimuat GridMapLoader di scene permainan.</summary>
        public static string PendingMapJson;
        /// <summary>Salinan map JSON terakhir yang dimuat (untuk Restart).</summary>
        public static string LastMapJson;

        public static bool HasPending => !string.IsNullOrEmpty(PendingMapJson) && Current != null;
        public static int PlayerCount => Current != null && Current.players.Count > 0 ? Current.players.Count : 0;

        public static void Clear() { Current = null; PendingMapJson = null; }

        /// <summary>Index warna/sprite tim pemain ini (pilihan warna di menu). Tanpa sesi: sama dengan nomor pemain.</summary>
        /// <summary>Netral (owner &lt; 0) memakai sprite kelima (index 4, putih); kalau array lebih pendek, varian terakhir.</summary>
        public const int NeutralColorIndex = 4;

        public static int ColorOf(int owner)
        {
            if (owner < 0) return NeutralColorIndex;
            if (Current != null && owner < Current.players.Count) return Mathf.Max(0, Current.players[owner].colorIndex);
            return owner;
        }

        public static int TeamOf(int owner)
        {
            if (Current != null && owner >= 0 && owner < Current.players.Count) return Current.players[owner].team;
            return owner;
        }

        /// <summary>Satu regu (termasuk pemain yang sama).</summary>
        public static bool AreAllies(int a, int b) => a == b || (Current != null && TeamOf(a) == TeamOf(b));

        /// <summary>Netral = owner negatif (tidak dimiliki pemain mana pun).</summary>
        public static bool IsNeutral(int owner) => owner < 0;

        /// <summary>Indeks pemain valid di sesi aktif.</summary>
        public static bool IsValidPlayer(int owner) => Current != null && Current.players != null && owner >= 0 && owner < Current.players.Count && Current.players[owner] != null;

        /// <summary>True kalau pemain ini dikendalikan bot (owner tidak valid = bukan bot).</summary>
        public static bool IsBot(int owner) => IsValidPlayer(owner) && Current.players[owner].isBot;

        public static GameMode Mode => Current != null ? Current.gameMode : GameMode.Elimination;

        /// <summary>Nama kustom pemain (null kalau memakai nama bawaan).</summary>
        public static string CustomName(int owner)
        {
            if (Current == null || owner < 0 || owner >= Current.players.Count) return null;
            string n = Current.players[owner].name;
            return string.IsNullOrWhiteSpace(n) ? null : n.Trim();
        }

        /// <summary>"2" atau "2 (Budi)" kalau pemain memakai nama kustom. owner berbasis 0.</summary>
        public static string DisplayName(int owner)
        {
            string n = CustomName(owner);
            return n == null ? (owner + 1).ToString() : $"{owner + 1} ({n})";
        }

        public static FogMode Fog => Current != null ? Current.fog : FogMode.Revealed;
    }
}