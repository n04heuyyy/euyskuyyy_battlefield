// MapDataSchema.cs
//
// Struktur data hasil konversi map (lihat TiledToGameJsonConverter.cs). File ini murni data
// (POCO), tidak punya dependensi UnityEngine/UnityEditor, sehingga bisa dipakai baik oleh
// TiledToGameJsonConverter.cs (Editor, saat mengonversi) maupun GridMapLoader.cs (Runtime,
// saat memuat map ke dalam scene).
//
// LETAKKAN FILE INI DI LUAR FOLDER "Editor", misal: Assets/Scripts/Map/MapDataSchema.cs

using System.Collections.Generic;

namespace MapTools
{
    public class GameMapData
    {
        public int mapWidth;
        public int mapHeight;
        public float cellSize;

        // Grid 2D [baris y][kolom x]. Baris index 0 = baris paling atas pada peta (sesuai urutan
        // data mentah Tiled, top-to-bottom). GridMapLoader yang bertanggung jawab membalik
        // orientasi ini agar sesuai sumbu Y Unity (yang naik ke atas).
        public List<List<string>> baseTerrain;
        public List<List<string>> terrainObjects;

        public List<UnitPlacement> units;
        public List<BuildingPlacement> buildings;

        // Titik spawn untuk skirmish (opsional, boleh kosong / tidak ada). Kalau ada, Town Center tiap pemain ditaruh di salah satu titik ini
        // (lihat SkirmishBuilder). Tambahkan MANUAL di JSON, mis.:  "spawnPoints": [ {"x":3,"y":4,"player":0}, {"x":20,"y":18,"player":1}, {"x":3,"y":18} ]
        public List<SpawnPoint> spawnPoints;

        // Teknologi awal per pemain untuk opsi "Same as preset" (skenario / tutorial). Tambahkan MANUAL di JSON, mis.:
        //   "startingTechs": [ {"player":0,"techs":["industry_2","penicillin_a"]}, {"player":1,"techs":["industry_2"]} ]
        public List<PresetTechs> startingTechs;

        // Pesan tutorial (dialog besar). trigger: "start" = muncul sekali di awal; "selectUnit" / "selectBuilding" = muncul pertama kali unit / bangunan bertipe `target` dipilih.
        //   "tutorialMessages": [ {"trigger":"start","title":"Selamat datang","text":"..."}, {"trigger":"selectUnit","target":"infantry","text":"..."} ]
        public List<TutorialMessage> tutorialMessages;
    }

    public class PresetTechs
    {
        public int player;
        public List<string> techs;
    }

    public class TutorialMessage
    {
        public string id;          // opsional; kosong = dibuat dari trigger+target
        public string trigger = "start";
        public string target;      // id tipe unit / bangunan (untuk selectUnit / selectBuilding)
        public string title;
        public string text;
    }

    /// <summary>Titik spawn Town Center. player = nomor pemain (0 = pemain 1) yang MEMAKAI titik ini secara default pada mode "Same as preset"; -1 / dihilangkan = tidak ada default.</summary>
    public class SpawnPoint
    {
        public int x;
        public int y;
        public int player = -1;
    }

    public class UnitPlacement
    {
        public string id;
        public string type;
        public int owner;
        public int x;
        public int y;
    }

    public class BuildingPlacement
    {
        public string id;
        public string type;
        public int owner;
        public int x;
        public int y;
        public List<string> garrison;
    }
}