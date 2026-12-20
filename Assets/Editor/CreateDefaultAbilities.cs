// CreateDefaultAbilities.cs
// Letakkan di folder "Editor" mana pun (misal Assets/Editor/CreateDefaultAbilities.cs).
//
// Tools > Map Setup > Create Default Abilities & Technologies
// Membuat (kalau belum ada) aset contoh di Assets/Data/Technologies dan Assets/Data/Abilities:
//   Teknologi: industry_2, industry_3 (10 giliran), heavy_tank_construction, super_heavy_tanks (5 giliran), penicillin, meth.
//   Ability  : antipersonnel_grenade, antitank_grenade, instant_heal, penicillin, meth.
// Aset yang SUDAH ada tidak diubah. Angka damage/heal/cooldown granat & instant heal hanyalah PLACEHOLDER - sesuaikan.
// Yang masih harus kamu isi manual: sprite ikon, researchBuildingIds tiap teknologi (bangunan tempat diriset), weapon (jenis
// damage + bonus) pada granat, lalu daftarkan teknologi ke GameDatabase.technologies dan ability ke UnitDefinition.specialAbilities.
// Juga membuat bangunan ranjau (Assets/Data/Buildings/Building_mine.asset - isi teamSprites) dan ability place_mines, clear_mines, sweep_out.

using System.IO;
using UnityEditor;
using UnityEngine;

namespace Game.Map.EditorTools
{
    public static class CreateDefaultAbilities
    {
        private const string TechFolder = "Assets/Data/Technologies";
        private const string AbilityFolder = "Assets/Data/Abilities";

        [MenuItem("Tools/Map Setup/Create Default Abilities & Technologies")]
        public static void CreateAll()
        {
            EnsureFolder("Assets/Data");
            EnsureFolder(TechFolder);
            EnsureFolder(AbilityFolder);

            TechnologyDefinition ind2 = Tech("industry_2", "Industry Level II", "Membuka unit yang lebih baru.", 10);
            TechnologyDefinition ind3 = Tech("industry_3", "Industry Level III", "Membuka unit yang lebih baru lagi.", 10, ind2);
            TechnologyDefinition heavy = Tech("heavy_tank_construction", "Heavy Tank Construction", "Membuka tank berat.", 5);
            Tech("super_heavy_tanks", "Super Heavy Tanks", "Membuka tank super berat.", 5, heavy);
            TechnologyDefinition peniTech = Tech("penicillin", "Penicillin", "Membuka ability Penicillin.", 5);
            TechnologyDefinition methTech = Tech("meth", "Meth", "Membuka ability Meth.", 5);

            Ability("antipersonnel_grenade", "Antipersonnel Grenade", "Granat anti personil: damage ke infanteri dan artileri.", a =>
            {
                a.kind = AbilityKind.Damage; a.targetTeam = AbilityTargetTeam.Enemy;
                a.minRange = 1; a.maxRange = 1; a.cooldownTurns = 3;
                a.allowedTargets.AddRange(new[] { TargetClass.Infantry, TargetClass.ArtilleryAA });
                a.power.damagePerHit = 5;
            });
            Ability("antitank_grenade", "Antitank Grenade", "Granat anti tank: damage ke kendaraan dan tank.", a =>
            {
                a.kind = AbilityKind.Damage; a.targetTeam = AbilityTargetTeam.Enemy;
                a.minRange = 1; a.maxRange = 1; a.cooldownTurns = 3;
                a.allowedTargets.AddRange(new[] { TargetClass.Vehicle, TargetClass.Tank });
                a.power.damagePerHit = 8;
            });
            Ability("instant_heal", "Instant Heal", "Menyembuhkan infanteri seketika.", a =>
            {
                a.kind = AbilityKind.Heal; a.targetTeam = AbilityTargetTeam.Ally;
                a.minRange = 1; a.maxRange = 2; a.cooldownTurns = 0; a.allowSelf = true;
                a.allowedTargets.Add(TargetClass.Infantry);
                a.healAmount = 5;
            });
            Ability("penicillin", "Penicillin", "+25% HP maks, +1 armor, heal 20% HP maks, ganas (bertahan 1 HP).", a =>
            {
                a.kind = AbilityKind.ApplyStatus; a.targetTeam = AbilityTargetTeam.Ally;
                a.minRange = 1; a.maxRange = 1; a.cooldownTurns = 4; a.allowSelf = true; a.requiredTechnology = peniTech;
                a.allowedTargets.Add(TargetClass.Infantry);
                var e = a.statusEffect;
                e.id = "penicillin"; e.displayName = "Penicillin"; e.durationTurns = 3;
                e.maxHpPercentDelta = 25f; e.healPercentOfMaxHpOnApply = 20f;
                e.armorNormalDelta = 1; e.armorExplosiveDelta = 1; e.survivesLethalAtOne = true;
                e.affectedClasses.Add(TargetClass.Infantry);
            });
            Ability("meth", "Meth", "-1 vision, -30% HP maks, +1 armor explosive, +2 armor normal, +0.5 power, +1 aksi. Tidak untuk Engineer.", a =>
            {
                a.kind = AbilityKind.ApplyStatus; a.targetTeam = AbilityTargetTeam.Ally;
                a.minRange = 1; a.maxRange = 1; a.cooldownTurns = 4; a.allowSelf = true; a.requiredTechnology = methTech;
                a.allowedTargets.Add(TargetClass.Infantry);
                var e = a.statusEffect;
                e.id = "meth"; e.displayName = "Meth"; e.durationTurns = 2;
                e.visionDelta = -1; e.maxHpPercentDelta = -30f; e.armorExplosiveDelta = 1; e.armorNormalDelta = 2;
                e.powerDelta = 0.5f; e.extraActions = 1; e.excludeEngineers = true;
                e.affectedClasses.Add(TargetClass.Infantry);
            });

            // --- Ranjau & ability engineer / sweep out ---
            BuildingDefinition mine = Mine();
            Ability("place_mines", "Place Mines", "Memasang ranjau langsung jadi di sel kosong di sebelah engineer.", a =>
            {
                a.kind = AbilityKind.PlaceBuilding; a.buildingToPlace = mine;
                a.minRange = 1; a.maxRange = 1; a.cooldownTurns = 0;
            });
            Ability("clear_mines", "Clear Mines", "Memberi efek vanishing pada ranjau musuh yang terlihat; hilang setelah 1 giliran.", a =>
            {
                a.kind = AbilityKind.ClearMine; a.targetTeam = AbilityTargetTeam.Enemy;
                a.minRange = 1; a.maxRange = 1; a.durationTurns = 1; a.cooldownTurns = 1;
            });
            Ability("sweep_out", "Sweep Out", "Membunuh semua unit di dalam bunker / fixed artillery selama efek aktif (1 giliran).", a =>
            {
                a.kind = AbilityKind.SweepOut; a.targetTeam = AbilityTargetTeam.Any;
                a.minRange = 1; a.maxRange = 1; a.durationTurns = 1; a.cooldownTurns = 1;
                a.allowedBuildingIds.AddRange(new[] { "bunker", "fixed_artillery" }); // sesuaikan dengan id bangunanmu
            });

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[CreateDefaultAbilities] Selesai. Isi ikon, researchBuildingIds, dan daftarkan ke GameDatabase / UnitDefinition.");
        }

        private static BuildingDefinition Mine()
        {
            EnsureFolder("Assets/Data/Buildings");
            string path = "Assets/Data/Buildings/Building_mine.asset";
            var existing = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(path);
            if (existing != null) return existing;

            var b = ScriptableObject.CreateInstance<BuildingDefinition>();
            b.id = "mine"; b.targetClass = TargetClass.Building; b.maxHp = 1;
            b.isMine = true; b.hiddenFromEnemies = true; b.mineDamage = 10; b.mineDamageType = DamageType.Explosive;
            b.garrisonCapacity = 0; b.countsTowardBuildingLimit = false; b.canProduceUnits = false;
            AssetDatabase.CreateAsset(b, path);
            return b;
        }

        private static TechnologyDefinition Tech(string id, string name, string desc, int turns, params TechnologyDefinition[] prerequisites)
        {
            string path = $"{TechFolder}/Tech_{id}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<TechnologyDefinition>(path);
            if (existing != null) return existing;

            var t = ScriptableObject.CreateInstance<TechnologyDefinition>();
            t.id = id; t.displayName = name; t.description = desc; t.researchTurns = turns;
            foreach (var p in prerequisites) if (p != null) t.prerequisiteTechnologies.Add(p);
            AssetDatabase.CreateAsset(t, path);
            return t;
        }

        private static void Ability(string id, string name, string desc, System.Action<AbilityDefinition> setup)
        {
            string path = $"{AbilityFolder}/Ability_{id}.asset";
            if (AssetDatabase.LoadAssetAtPath<AbilityDefinition>(path) != null) return;

            var a = ScriptableObject.CreateInstance<AbilityDefinition>();
            a.id = id; a.displayName = name; a.description = desc;
            setup(a);
            AssetDatabase.CreateAsset(a, path);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}