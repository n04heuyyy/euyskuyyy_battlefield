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

        // Aturan khusus skenario (opsional). Hanya berlaku di mode skenario / tutorial (bukan skirmish). Tambahkan MANUAL di JSON, mis.:
        //   "scenarioRules": { "disableProduction": true, "disableConstruction": true }
        public ScenarioRulesData scenarioRules;
    }

    /// <summary>
    /// Aturan khusus skenario. disableProduction: bangunan tidak bisa memproduksi unit maupun meriset teknologi.
    /// disableConstruction: unit tidak bisa membangun apa pun (termasuk ability PlaceBuilding seperti ranjau).
    /// </summary>
    public class ScenarioRulesData
    {
        public bool disableProduction;
        public bool disableConstruction;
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
        // Syarat kalah (skenario): kalau unit ini hancur, pemiliknya langsung kalah. Tambahkan MANUAL di JSON: "loseIfDestroyed": true
        public bool loseIfDestroyed;
        // Ubah nama/stat dasar unit ini saja (skenario). Semua field opsional; yang tidak diisi memakai nilai bawaan tipenya.
        // Contoh: "overrides": { "name": "Elite Guard", "maxHp": 30, "speed": 6, "power": { "damagePerHit": 5 }, "armor": { "vsNormal": 2 } }
        public StatOverrides overrides;
    }

    public class BuildingPlacement
    {
        public string id;
        public string type;
        public int owner;
        public int x;
        public int y;
        public List<string> garrison;
        // Syarat kalah (skenario): kalau bangunan ini hancur, pemiliknya (saat itu) langsung kalah. Tambahkan MANUAL di JSON: "loseIfDestroyed": true
        public bool loseIfDestroyed;
        // Ubah nama/stat dasar bangunan ini saja (skenario); lihat StatOverrides untuk daftar field yang dikenali.
        public StatOverrides overrides;
    }

    /// <summary>Penimpa nama/stat dasar per penempatan di JSON. Semua field nullable: kosong = pakai nilai bawaan definisi.
    /// Field yang tidak dimiliki tipenya (mis. speed pada bangunan) diabaikan.</summary>
    public class StatOverrides
    {
        public string name;
        public int? maxHp;
        public int? visionRange;
        public int? cost;
        public float? speed;                       // unit
        public float? mendAffinityPercent;
        public float? constructAffinityPercent;
        public int? repairPower;                   // unit
        public int? healPower;                     // unit
        public int? garrisonCapacity;
        public int? healRate;                      // bangunan
        public int? mendRate;                      // bangunan
        public int? mineDamage;                    // bangunan (ranjau)
        public PowerOverrides power;
        public ArmorOverrides armor;
    }

    public class PowerOverrides
    {
        public float? damagePerHit;
        public int? attackCount;
        public int? minAttackRange;
        public int? maxAttackRange;
        public float? missChancePercent;
        public bool? hasAreaOfEffect;
        public int? areaOfEffectRadius;
        public float? areaOfEffectDamagePercent;
    }

    public class ArmorOverrides
    {
        public int? vsNormal;
        public int? vsExplosive;
    }
}