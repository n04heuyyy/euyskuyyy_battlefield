// MapCatalog.cs
// Letakkan di: Assets/Scripts/Map/MapCatalog.cs (folder mana pun di luar "Editor")
//
// Daftar peta yang muncul di menu skirmish. Buat via Assets > Create > Map > Map Catalog.
// Satu entry = satu peta preset (JSON hasil converter; posisi TC & unit awal tiap pemain sudah ditentukan di peta).

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Map
{
    [Serializable]
    public class ScenarioPlayer
    {
        [Tooltip("ID faksi pemain ini (GameDatabase.factions).")] public string factionId;
        [Tooltip("Nomor regu (0-3); -1 = tanpa regu.")] [Range(-1, 3)] public int team = -1;
        [Tooltip("Index warna palet (kosong = urutan pemain).")] public int colorIndex = -1;
    }

    [Serializable]
    public class ScenarioSettings
    {
        public FogMode fog = FogMode.Revealed;
        public StartingTech startingTech = StartingTech.None;
        [Tooltip("Batas populasi (0 = bawaan).")] public int unitCap = 0;
        public GameMode gameMode = GameMode.Elimination;
        [Tooltip("Faksi & regu tiap pemain, urut dari pemain 1. Kosong = faksi urut dari database, tiap pemain regu sendiri.")]
        public List<ScenarioPlayer> players = new List<ScenarioPlayer>();
    }

    public enum MapKind { PresetCities, Random }

    [Serializable]
    public class MapEntry
    {
        public string id;
        public string displayName;
        [TextArea] public string description;
        [Tooltip("File JSON map (hasil TiledToGameJsonConverter).")]
        public TextAsset mapJson;
        [Tooltip("Gambar preview besar. Kosong = dibuat otomatis dari terrain & posisi TC.")]
        public Sprite preview;
        [Tooltip("Jumlah pemain maksimal (0 = dihitung otomatis dari jumlah pemilik TC di peta, maks 4).")]
        [Range(0, 4)] public int maxPlayers = 0;
        [Tooltip("Tipe peta yang ditampilkan di detail: kota preset atau acak.")]
        public MapKind mapKind = MapKind.PresetCities;
        [Tooltip("Belum dipakai: spawn TC acak (semi random). Disiapkan untuk nanti.")]
        public bool randomSpawn = false;
        [Tooltip("Hanya dipakai di daftar Scenario / Tutorial: pengaturan permainan tetap dari peta.")]
        public ScenarioSettings scenario = new ScenarioSettings();

        public string GetName() => !string.IsNullOrWhiteSpace(displayName) ? displayName : id;
    }

    [CreateAssetMenu(fileName = "MapCatalog", menuName = "Map/Map Catalog")]
    public class MapCatalog : ScriptableObject
    {
        [Tooltip("Peta skirmish: unit awal dibagikan menurut opsi (faksi, Minimal/Few/Many, teknologi, dst).")]
        public List<MapEntry> skirmishMaps = new List<MapEntry>();
        [Tooltip("Peta skenario bawaan (New SP): unit & bangunan lengkap sesuai peta; yang bisa diubah hanya pengaturan pemain.")]
        public List<MapEntry> scenarioMaps = new List<MapEntry>();
        [Tooltip("Peta tutorial: diperlakukan seperti skenario.")]
        public List<MapEntry> tutorialMaps = new List<MapEntry>();
    }
}