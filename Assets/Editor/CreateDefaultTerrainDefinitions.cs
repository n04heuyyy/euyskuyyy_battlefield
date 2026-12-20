// CreateDefaultTerrainDefinitions.cs
// Letakkan di folder "Editor" mana pun (misal Assets/Editor/CreateDefaultTerrainDefinitions.cs).
//
// Tools > Map Setup > Create Default Terrain Object Definitions
// Membuat / memperbarui 4 asset TerrainObjectDefinition di Assets/Data/Terrain/ sesuai aturan:
//
//  PLAINS (base terrain grass/sand/snow): 100% speed semua unit, bisa dibangun apa pun. Water tidak bisa dilewati.
//    -> pastikan TerrainTypeDefinition grass/sand/snow moveCost = 1 dan water walkable = false (tidak dibuat di sini).
//  FOREST   : vehicle (tank+vehicle) 50% speed, infanteri 100%. Unit: -1 vision, +1 armor (normal & explosive). Building terbatas.
//  MOUNTAIN : hanya infanteri (50% speed); lainnya tidak bisa lewat. Unit: +2 vision, +3 armor (kedua jenis). Building sangat terbatas.
//  ROAD     : infanteri 150%, vehicle 125% speed. Bisa dibangun apa pun. buildable = true.
//  TRENCH   : semua unit 50% speed. Unit: -1 vision, +9 armor normal, +12 armor explosive. Building terbatas. buildable = true.
//
// "Building terbatas": restrictBuildableTypes = true dengan allowedBuildingIds KOSONG (artinya belum ada yang boleh) -
// isi daftar id bangunan yang diizinkan di tiap asset secara manual. Kalau asset dengan id yang sama sudah ada, nilai
// aturannya DITIMPA (sprite, removable, daftar allowedBuildingIds milikmu dibiarkan).

using System.IO;
using UnityEditor;
using UnityEngine;

namespace Game.Map.EditorTools
{
    public static class CreateDefaultTerrainDefinitions
    {
        private const string TargetFolder = "Assets/Data/Terrain";

        [MenuItem("Tools/Map Setup/Create Default Terrain Object Definitions")]
        public static void CreateAll()
        {
            if (!EditorUtility.DisplayDialog("Terrain Object Default",
                    "Buat/perbarui forest, mountain, road, trench di Assets/Data/Terrain?\nNilai aturan (speed/armor/vision) asset yang sudah ada akan ditimpa.", "Lanjut", "Batal"))
                return;

            EnsureFolder();

            // forest
            Apply("forest", def =>
            {
                def.defaultPassability = DefaultPassability.AllowAll;
                def.defaultMoveCostMultiplier = 1f;      // dasar: infanteri 100%
                def.defaultArmorModifier = 1; def.defaultArmorExplosiveModifier = 1; def.defaultVisionModifier = -1;
                def.categoryModifiers.Clear();
                def.categoryModifiers.Add(new UnitCategoryModifier { category = UnitCategory.Infantry, canEnter = true, moveCostMultiplier = 1f, armorModifier = 1, armorExplosiveModifier = 1, visionModifier = -1 });
                def.categoryModifiers.Add(new UnitCategoryModifier { category = UnitCategory.Vehicle, canEnter = true, moveCostMultiplier = 2f, armorModifier = 1, armorExplosiveModifier = 1, visionModifier = -1 });
                def.restrictBuildableTypes = true;
                def.buildable = false;
            });

            // mountain
            Apply("mountain", def =>
            {
                def.defaultPassability = DefaultPassability.BlockAll;
                def.defaultMoveCostMultiplier = 2f;
                def.defaultArmorModifier = 3; def.defaultArmorExplosiveModifier = 3; def.defaultVisionModifier = 2;
                def.categoryModifiers.Clear();
                def.categoryModifiers.Add(new UnitCategoryModifier { category = UnitCategory.Infantry, canEnter = true, moveCostMultiplier = 2f, armorModifier = 3, armorExplosiveModifier = 3, visionModifier = 2 });
                def.restrictBuildableTypes = true;
                def.buildable = false;
            });

            // road
            Apply("road", def =>
            {
                def.defaultPassability = DefaultPassability.AllowAll;
                def.defaultMoveCostMultiplier = 0.8f;    // 125%
                def.defaultArmorModifier = 0; def.defaultArmorExplosiveModifier = 0; def.defaultVisionModifier = 0;
                def.categoryModifiers.Clear();
                def.categoryModifiers.Add(new UnitCategoryModifier { category = UnitCategory.Infantry, canEnter = true, moveCostMultiplier = 1f / 1.5f }); // 150%
                def.categoryModifiers.Add(new UnitCategoryModifier { category = UnitCategory.Vehicle, canEnter = true, moveCostMultiplier = 0.8f });      // 125%
                def.restrictBuildableTypes = false;
                def.buildable = true;
            });

            // trench
            Apply("trench", def =>
            {
                def.defaultPassability = DefaultPassability.AllowAll;
                def.defaultMoveCostMultiplier = 2f;      // 50% semua unit
                def.defaultArmorModifier = 9; def.defaultArmorExplosiveModifier = 12; def.defaultVisionModifier = -1;
                def.categoryModifiers.Clear();
                def.restrictBuildableTypes = true;
                def.buildable = true;
            });

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[CreateDefaultTerrainDefinitions] Selesai. Isi allowedBuildingIds di forest/mountain/trench, lalu daftarkan keempatnya ke GameDatabase.terrainObjects.");
        }

        private static void Apply(string id, System.Action<TerrainObjectDefinition> configure)
        {
            string path = $"{TargetFolder}/TerrainObject_{id}.asset";
            var def = AssetDatabase.LoadAssetAtPath<TerrainObjectDefinition>(path);
            if (def == null)
            {
                def = ScriptableObject.CreateInstance<TerrainObjectDefinition>();
                def.id = id;
                AssetDatabase.CreateAsset(def, path);
            }
            configure(def);
            EditorUtility.SetDirty(def);
        }

        private static void EnsureFolder()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Data")) AssetDatabase.CreateFolder("Assets", "Data");
            if (!AssetDatabase.IsValidFolder(TargetFolder)) AssetDatabase.CreateFolder("Assets/Data", "Terrain");
        }
    }
}