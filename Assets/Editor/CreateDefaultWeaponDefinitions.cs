// CreateDefaultWeaponDefinitions.cs
// Letakkan di folder "Editor" mana pun (misal Assets/Editor/CreateDefaultWeaponDefinitions.cs).
//
// Tools > Map Setup > Create Default Weapon Definitions
// Membuat 7 asset WeaponDefinition di Assets/Data/Weapons/ (folder dibuat otomatis kalau belum
// ada) dengan tabel bonus damage persis sesuai spesifikasi yang diberikan. Kalau asset dengan
// nama yang sama sudah ada, akan DILEWATI (tidak ditimpa) supaya tidak menghapus perubahan
// manual yang sudah dilakukan - hapus manual dulu asetnya kalau mau di-generate ulang dari nol.
//
// Semua senjata memakai damageType Normal (sudah dikonfirmasi). Nilai TankLight/TankMedium/
// TankHeavy di tabel adalah bonus SPESIFIK yang menang dibanding fallback "Vehicle" generic -
// VehicleNoncombat yang tidak dicantumkan eksplisit di suatu senjata akan otomatis ikut nilai
// "Vehicle" generic senjata itu (lihat WeaponDefinition.GetBonusPercent).

using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Game.Map.EditorTools
{
    public static class CreateDefaultWeaponDefinitions
    {
        private const string TargetFolder = "Assets/Data/Weapons";

        [MenuItem("Tools/Map Setup/Create Default Weapon Definitions")]
        public static void CreateAll()
        {
            EnsureFolderExists(TargetFolder);

            CreateWeapon("Machinegun", DamageType.Normal, new (TargetClass, float)[]
            {
                (TargetClass.Infantry, 100f),
                (TargetClass.Vehicle, 25f),
            });

            CreateWeapon("Autocannon", DamageType.Normal, new (TargetClass, float)[]
            {
                (TargetClass.Infantry, 75f),
                (TargetClass.Vehicle, 50f),
                (TargetClass.VehicleNoncombat, 100f),
            });

            CreateWeapon("L_MainGun", DamageType.Normal, new (TargetClass, float)[]
            {
                (TargetClass.Infantry, 50f),
                (TargetClass.Vehicle, 50f),
                (TargetClass.Building, 50f),
                (TargetClass.TankLight, 20f),
                (TargetClass.TankMedium, 20f),
                (TargetClass.TankHeavy, 75f),
                (TargetClass.MegaBuilding, 100f),
            });

            CreateWeapon("M_MainGun", DamageType.Normal, new (TargetClass, float)[]
            {
                (TargetClass.Infantry, 20f),
                (TargetClass.Vehicle, 20f),
                (TargetClass.TankLight, 10f),
                (TargetClass.TankMedium, 25f),
                (TargetClass.Building, 25f),
                (TargetClass.TankHeavy, 50f),
                (TargetClass.MegaBuilding, 100f),
            });

            CreateWeapon("H_MainGun", DamageType.Normal, new (TargetClass, float)[]
            {
                (TargetClass.TankLight, 5f),
                (TargetClass.TankMedium, 10f),
                (TargetClass.TankHeavy, 20f),
                (TargetClass.MegaBuilding, 100f),
            });

            CreateWeapon("L_Antitank", DamageType.Normal, new (TargetClass, float)[]
            {
                (TargetClass.Vehicle, 40f),
                (TargetClass.TankLight, 80f),
                (TargetClass.TankMedium, 80f),
                (TargetClass.TankHeavy, 60f),
                (TargetClass.Building, 30f),
                (TargetClass.MegaBuilding, 20f),
            });

            CreateWeapon("H_Antitank", DamageType.Normal, new (TargetClass, float)[]
            {
                (TargetClass.Vehicle, 90f),
                (TargetClass.TankLight, 160f),
                (TargetClass.TankMedium, 160f),
                (TargetClass.TankHeavy, 120f),
                (TargetClass.Building, 50f),
                (TargetClass.MegaBuilding, 70f),
            });

            // --- Artileri (AA belum ada pesawat, ditunda) ---
            CreateWeapon("AntiTankGun", DamageType.Normal, new (TargetClass, float)[]
            {
                (TargetClass.Vehicle, 300f),
                (TargetClass.Tank, 300f),
                (TargetClass.Building, 200f),
                (TargetClass.MegaBuilding, 200f),
            });

            CreateWeapon("Howitzer", DamageType.Normal, new (TargetClass, float)[]
            {
                (TargetClass.Infantry, 150f),
                (TargetClass.TankLight, 25f),
                (TargetClass.TankMedium, 50f),
                (TargetClass.Vehicle, 100f),
                (TargetClass.TankHeavy, 100f),
                (TargetClass.Building, 100f),
                (TargetClass.MegaBuilding, 1000f),
            });

            CreateWeapon("Mortar", DamageType.Normal, new (TargetClass, float)[]
            {
                (TargetClass.Infantry, 50f),
                (TargetClass.Building, 100f),
                (TargetClass.MegaBuilding, 300f),
            }, configure: w =>
            {
                w.appliedEffects.Add(new StatusEffectData
                {
                    id = "fear",
                    displayName = "Fear",
                    description = "Ketakutan akibat tembakan mortar.",
                    durationTurns = 2,
                    visionDelta = -2,
                    armorNormalDelta = -3,
                    armorExplosiveDelta = -3,
                    powerDelta = -2,
                    affectedClasses = new List<TargetClass> { TargetClass.Tank, TargetClass.Infantry, TargetClass.Vehicle },
                });
            });

            // Self-propelled artillery anti infantry (bonus tank untuk TARGET-nya diambil dari secondary category).
            CreateWeapon("SP_Artillery", DamageType.Normal, new (TargetClass, float)[]
            {
                (TargetClass.Infantry, 100f),
                (TargetClass.Building, 100f),
                (TargetClass.MegaBuilding, 1000f),
            });

            // --- Infanteri khusus: bonus & power diisi manual di asset (angka belum ditentukan) ---
            // AT infantry: efek slow ke unit yang kena (juga lewat counter). NILAI SLOW = PLACEHOLDER, sesuaikan.
            CreateWeapon("AT_Infantry", DamageType.Normal, new (TargetClass, float)[0], configure: w =>
            {
                w.appliedEffects.Add(new StatusEffectData
                {
                    id = "slow",
                    displayName = "Slow",
                    description = "Pergerakan melambat.",
                    durationTurns = 2,
                    speedDelta = -1f,
                    affectedClasses = new List<TargetClass> { TargetClass.Infantry, TargetClass.Vehicle, TargetClass.Tank, TargetClass.ArtilleryAA },
                });
            });

            // Flamethrower: burning 20% HP maks per tumpukan pada bangunan (tag anti infantry/anti building diisi di roleTags unit).
            CreateWeapon("Flamethrower", DamageType.Normal, new (TargetClass, float)[0], configure: w =>
            {
                w.appliedEffects.Add(new StatusEffectData
                {
                    id = "burning",
                    displayName = "Burning",
                    description = "Bangunan terbakar sampai diperbaiki.",
                    burnPercentOfMaxHp = 20f,
                    affectedClasses = new List<TargetClass> { TargetClass.Building, TargetClass.MegaBuilding },
                });
            });

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[CreateDefaultWeaponDefinitions] Selesai. Cek folder {TargetFolder}.");
        }

        private static void CreateWeapon(string id, DamageType damageType, (TargetClass category, float percent)[] bonuses, System.Action<WeaponDefinition> configure = null)
        {
            string assetPath = $"{TargetFolder}/Weapon_{id}.asset";
            if (AssetDatabase.LoadAssetAtPath<WeaponDefinition>(assetPath) != null)
            {
                Debug.Log($"[CreateDefaultWeaponDefinitions] {assetPath} sudah ada, dilewati (tidak ditimpa).");
                return;
            }

            var weapon = ScriptableObject.CreateInstance<WeaponDefinition>();
            weapon.id = id;
            weapon.damageType = damageType;
            weapon.bonuses = new List<TargetBonusEntry>();
            foreach ((TargetClass category, float percent) in bonuses)
            {
                weapon.bonuses.Add(new TargetBonusEntry { targetClass = category, bonusPercent = percent });
            }

            configure?.Invoke(weapon);

            AssetDatabase.CreateAsset(weapon, assetPath);
            Debug.Log($"[CreateDefaultWeaponDefinitions] Dibuat: {assetPath}");
        }

        private static void EnsureFolderExists(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;

            string[] parts = path.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }
    }
}