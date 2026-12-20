// GameDatabase.cs
// Letakkan di: Assets/Scripts/Map/GameDatabase.cs (folder mana pun di luar "Editor")
//
// Satu asset GameDatabase menampung seluruh definisi terrain/unit/building yang dipakai game.
// Buat lewat: klik kanan di Project window -> Create -> Map -> Game Database.
// Isi ke-4 list-nya di Inspector dengan drag semua ScriptableObject definisi yang sudah dibuat,
// lalu pasang asset ini ke field "database" pada GridMapLoader.

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Game.Map
{
    /// <summary>
    /// Hasil resolusi aturan lintasan untuk satu kategori unit terhadap satu sel map
    /// (gabungan base terrain + terrain object di sel tsb, kalau ada).
    /// </summary>
    public struct TerrainMovementResult
    {
        public bool canEnter;
        public float moveCost;
        public int armorModifier;           // armor NORMAL
        public int armorExplosiveModifier;  // armor EXPLOSIVE
        public int visionModifier;

        public static TerrainMovementResult Blocked => new TerrainMovementResult
        {
            canEnter = false,
            moveCost = float.PositiveInfinity,
            armorModifier = 0,
            armorExplosiveModifier = 0,
            visionModifier = 0
        };
    }

    [CreateAssetMenu(fileName = "GameDatabase", menuName = "Map/Game Database")]
    public class GameDatabase : ScriptableObject
    {
        public List<TerrainTypeDefinition> terrainTypes = new List<TerrainTypeDefinition>();
        public List<TerrainObjectDefinition> terrainObjects = new List<TerrainObjectDefinition>();

        [Header("UI / Efek")]
        [Tooltip("Icon status di map saat unit/bangunan kena 2 efek atau lebih. Diisi di sini karena unit dibuat saat runtime (tidak bisa diisi di UnitView langsung). Kosong = icon bawaan.")]
        public Sprite multiEffectSprite;
        [Tooltip("Icon status 'Vanishing' (bangunan pembersih terrain object). Kosong = icon status bawaan.")]
        public Sprite vanishingIcon;

        [Header("Audio")]
        [Tooltip("Suara default (gerak per kelas, suara memilih). Create > Map > Game Audio Settings.")]
        public GameAudioSettings audioSettings;
        public List<UnitDefinition> units = new List<UnitDefinition>();
        public List<BuildingDefinition> buildings = new List<BuildingDefinition>();
        [Tooltip("Semua teknologi yang ada di game (untuk daftar riset & tab Teknologi).")]
        public List<TechnologyDefinition> technologies = new List<TechnologyDefinition>();

        [Tooltip("Semua faksi. Roster unit/building tiap faksi diatur di asset FactionDefinition-nya.")]
        public List<FactionDefinition> factions = new List<FactionDefinition>();

        [Tooltip("Warna per pemilik/tim (index = owner id). Dipakai untuk outline seleksi unit, dsb. Kalau owner di luar jangkauan array, fallback ke putih.")]
        public Color[] teamColors = new Color[] { Color.blue, Color.red, Color.green, Color.yellow };

        public Color GetTeamColor(int owner)
        {
            owner = GameSession.ColorOf(owner); // warna pilihan pemain di menu
            if (teamColors == null || teamColors.Length == 0) return Color.white;
            if (owner < 0 || owner >= teamColors.Length) return Color.white;
            return teamColors[owner];
        }

        private Dictionary<string, TerrainTypeDefinition> _terrainTypeById;
        private Dictionary<string, TerrainObjectDefinition> _terrainObjectById;
        private Dictionary<string, UnitDefinition> _unitById;
        private Dictionary<string, BuildingDefinition> _buildingById;

        private void EnsureBuilt()
        {
            if (_terrainTypeById != null) return; // sudah pernah dibangun, tidak perlu ulang

            _terrainTypeById = BuildLookup(terrainTypes, t => t.id, "TerrainTypeDefinition");
            _terrainObjectById = BuildLookup(terrainObjects, t => t.id, "TerrainObjectDefinition");
            _unitById = BuildLookup(units, u => u.id, "UnitDefinition");
            _buildingById = BuildLookup(buildings, b => b.id, "BuildingDefinition");
        }

        private Dictionary<string, T> BuildLookup<T>(List<T> list, Func<T, string> getId, string label) where T : UnityEngine.Object
        {
            var dict = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
            if (list == null) return dict;

            foreach (T item in list)
            {
                if (item == null) continue;
                string id = getId(item)?.Trim();
                if (string.IsNullOrEmpty(id))
                {
                    Debug.LogWarning($"[GameDatabase] Ada {label} (\"{item.name}\") tanpa id terisi, dilewati.");
                    continue;
                }
                if (dict.ContainsKey(id))
                {
                    Debug.LogWarning($"[GameDatabase] {label} dengan id \"{id}\" dobel, entry sebelumnya ditimpa.");
                }
                dict[id] = item;
            }
            return dict;
        }

        public TerrainTypeDefinition GetTerrainType(string id)
        {
            EnsureBuilt();
            _terrainTypeById.TryGetValue(id?.Trim() ?? "", out var def);
            return def;
        }

        public TerrainObjectDefinition GetTerrainObject(string id)
        {
            EnsureBuilt();
            _terrainObjectById.TryGetValue(id?.Trim() ?? "", out var def);
            return def;
        }

        public UnitDefinition GetUnit(string id)
        {
            EnsureBuilt();
            _unitById.TryGetValue(id?.Trim() ?? "", out var def);
            return def;
        }

        /// <summary>
        /// Daftar semua id UnitDefinition yang terdaftar, tiap id dibungkus tanda kutip supaya
        /// spasi tersembunyi di awal/akhir kelihatan jelas. Dipakai di pesan warning saat lookup
        /// gagal, supaya gampang dibandingkan manual dengan id yang dicari (typo/whitespace/case
        /// yang beda kadang tidak kelihatan hanya dengan membaca sepintas).
        /// </summary>
        public string DescribeKnownUnitIds()
        {
            EnsureBuilt();
            if (_unitById.Count == 0) return "(tidak ada UnitDefinition terdaftar - cek apakah sudah didrag ke list \"units\" di asset GameDatabase ini)";
            return string.Join(", ", _unitById.Keys.Select(k => $"\"{k}\""));
        }

        // ---------------- Faksi & filter grup ----------------

        public FactionDefinition GetFaction(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || factions == null) return null;
            string key = id.Trim();
            foreach (FactionDefinition f in factions)
                if (f != null && string.Equals(f.id, key, StringComparison.OrdinalIgnoreCase)) return f;
            return null;
        }

        /// <summary>
        /// Unit untuk list/filter. group null = semua grup; faction null = semua faksi (tanpa batasan).
        /// Contoh list keseluruhan: GetUnits(); tab "Tanks" milik satu faksi: GetUnits(UnitGroup.Tanks, faction).
        /// </summary>
        public List<UnitDefinition> GetUnits(UnitGroup? group = null, FactionDefinition faction = null)
        {
            var result = new List<UnitDefinition>();
            if (units == null) return result;
            foreach (UnitDefinition u in units)
            {
                if (u == null) continue;
                if (group.HasValue && u.GetGroup() != group.Value) continue;
                if (faction != null && !faction.HasUnit(u)) continue;
                result.Add(u);
            }
            return result;
        }

        /// <summary>Teknologi yang bisa diriset di bangunan bertipe buildingId.</summary>
        public TechnologyDefinition GetTechnology(string id)
        {
            if (string.IsNullOrEmpty(id) || technologies == null) return null;
            string k = id.Trim();
            foreach (TechnologyDefinition t in technologies) if (t != null && t.id == k) return t;
            return null;
        }

        public List<TechnologyDefinition> GetResearchableTechnologies(string buildingId)
        {
            var result = new List<TechnologyDefinition>();
            if (technologies == null) return result;
            foreach (TechnologyDefinition t in technologies)
                if (t != null && t.CanResearchAt(buildingId)) result.Add(t);
            return result;
        }

        /// <summary>Building untuk list/filter (group null/Buildings; grup lain otomatis kosong).</summary>
        public List<BuildingDefinition> GetBuildings(UnitGroup? group = null, FactionDefinition faction = null)
        {
            var result = new List<BuildingDefinition>();
            if (buildings == null) return result;
            foreach (BuildingDefinition b in buildings)
            {
                if (b == null) continue;
                if (group.HasValue && b.GetGroup() != group.Value) continue;
                if (faction != null && !faction.HasBuilding(b)) continue;
                result.Add(b);
            }
            return result;
        }

        /// <summary>
        /// Unit yang boleh diproduksi: ada di roster faksi (faction null = tanpa batasan faksi) DAN bisa dibuat di
        /// bangunan producerBuildingId (builderBuildingIds kosong = bisa dibuat di mana saja; producerBuildingId null =
        /// abaikan syarat bangunan), opsional difilter per grup. Dasar untuk panel produksi unit.
        /// </summary>
        public List<UnitDefinition> GetProducibleUnits(FactionDefinition faction, string producerBuildingId = null, UnitGroup? group = null)
        {
            var result = new List<UnitDefinition>();
            foreach (UnitDefinition u in GetUnits(group, faction))
            {
                if (!string.IsNullOrEmpty(producerBuildingId) && !CanBuildUnitAt(u, producerBuildingId)) continue;
                result.Add(u);
            }
            return result;
        }

        /// <summary>
        /// Aturan lengkap: kalau bangunan produsen punya daftar producibleUnits, hanya unit di daftar itu (atau unit yang menyebut
        /// bangunan ini di builderBuildingIds) yang boleh; kalau daftarnya kosong, pakai aturan builderBuildingIds di unit.
        /// </summary>
        public bool CanBuildUnitAt(UnitDefinition unit, string producerBuildingId)
        {
            if (unit == null) return false;
            BuildingDefinition b = string.IsNullOrEmpty(producerBuildingId) ? null : GetBuilding(producerBuildingId);
            if (b != null && b.producibleUnits != null && b.producibleUnits.Count > 0)
            {
                if (b.producibleUnits.Contains(unit)) return true;
                if (unit.builderBuildingIds != null)
                    foreach (string id in unit.builderBuildingIds)
                        if (string.Equals(id?.Trim(), producerBuildingId.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            }
            return CanBeBuiltAt(unit, producerBuildingId);
        }

        public static bool CanBeBuiltAt(UnitDefinition unit, string producerBuildingId)
        {
            if (unit == null) return false;
            if (unit.builderBuildingIds == null || unit.builderBuildingIds.Count == 0) return true;
            foreach (string id in unit.builderBuildingIds)
                if (string.Equals(id?.Trim(), producerBuildingId?.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public BuildingDefinition GetBuilding(string id)
        {
            EnsureBuilt();
            _buildingById.TryGetValue(id?.Trim() ?? "", out var def);
            return def;
        }

        /// <summary>
        /// Hitung aturan lintasan efektif untuk sebuah kategori unit terhadap satu sel map,
        /// gabungan dari base terrain dan terrain object (kalau ada) di sel tsb.
        /// terrainObjectId boleh null/kosong kalau sel tidak punya terrain object.
        /// </summary>
        public TerrainMovementResult ResolveMovement(string baseTerrainId, string terrainObjectId, UnitCategory category)
        {
            TerrainTypeDefinition baseDef = GetTerrainType(baseTerrainId);
            if (baseDef == null || !baseDef.walkable)
            {
                return TerrainMovementResult.Blocked;
            }

            float moveCost = baseDef.moveCost;
            int armorModifier = 0;
            int armorExplosiveModifier = 0;
            int visionModifier = 0;

            if (!string.IsNullOrEmpty(terrainObjectId))
            {
                TerrainObjectDefinition objDef = GetTerrainObject(terrainObjectId);
                if (objDef != null)
                {
                    UnitCategoryModifier modifier = objDef.ResolveModifier(category);
                    if (!modifier.canEnter)
                    {
                        return TerrainMovementResult.Blocked;
                    }
                    moveCost *= modifier.moveCostMultiplier;
                    armorModifier += modifier.armorModifier;
                    armorExplosiveModifier += modifier.armorExplosiveModifier;
                    visionModifier += modifier.visionModifier;
                }
            }

            return new TerrainMovementResult
            {
                canEnter = true,
                moveCost = moveCost,
                armorModifier = armorModifier,
                armorExplosiveModifier = armorExplosiveModifier,
                visionModifier = visionModifier
            };
        }

        /// <summary>
        /// Cek apakah suatu tipe building (by id) boleh dibangun di sel dengan terrain object
        /// tertentu. terrainObjectId boleh null/kosong kalau sel tidak punya terrain object,
        /// yang berarti selalu boleh membangun apa saja (sama seperti terrain biasa/road/trench).
        /// </summary>
        public bool CanBuildAt(string terrainObjectId, string buildingTypeId)
        {
            if (string.IsNullOrEmpty(terrainObjectId)) return true;

            TerrainObjectDefinition objDef = GetTerrainObject(terrainObjectId);
            if (objDef == null) return true; // id tak dikenal - jangan blokir, warning sudah dilempar di tempat lain

            return objDef.CanBuild(buildingTypeId);
        }

        /// <summary>
        /// Buang cache dictionary internal. Panggil ini kalau isi list diubah lewat kode
        /// saat runtime (jarang diperlukan; Inspector-edit di Editor otomatis aman karena
        /// dictionary baru dibangun saat GetXxx pertama kali dipanggil tiap sesi Play).
        /// </summary>
        public void InvalidateCache()
        {
            _terrainTypeById = null;
            _terrainObjectById = null;
            _unitById = null;
            _buildingById = null;
        }
    }
}