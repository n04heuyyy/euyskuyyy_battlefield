// FactionDefinition.cs
// Letakkan di: Assets/Scripts/Map/FactionDefinition.cs (folder mana pun di luar "Editor")
//
// Satu asset = satu faksi. Tiap faksi punya roster unit & building sendiri; pemain hanya memilih
// SATU faksi, dan itu menentukan unit/building apa yang boleh diproduksi/dibangun (lihat
// GameRules.GetFaction/CanProduceUnitType). Daftarkan semua faksi di GameDatabase.factions.
// Satu UnitDefinition boleh muncul di roster lebih dari satu faksi (unit yang dipakai bersama).

using System.Collections.Generic;
using UnityEngine;

namespace Game.Map
{
    [CreateAssetMenu(fileName = "Faction_", menuName = "Map/Faction Definition")]
    public class FactionDefinition : ScriptableObject
    {
        [Tooltip("ID unik faksi, contoh: \"allies\", \"axis\".")]
        public string id;
        public string displayName;
        [TextArea] public string description;
        public Sprite icon;
        public Color color = Color.white;

        [Header("Roster")]
        public List<UnitDefinition> units = new List<UnitDefinition>();
        public List<BuildingDefinition> buildings = new List<BuildingDefinition>();

        [Header("Unit awal (masuk ke TC pertama pemain; satu entry = satu unit, boleh diulang)")]
        public List<UnitDefinition> startingUnitsMinimal = new List<UnitDefinition>();
        public List<UnitDefinition> startingUnitsFew = new List<UnitDefinition>();
        public List<UnitDefinition> startingUnitsMany = new List<UnitDefinition>();

        [Header("Mode Generals")]
        [Tooltip("General faksi ini (unit khusus). Mode Generals: jadi unit awal tambahan, maksimal 1 per pemain, gugur = kalah.")]
        public UnitDefinition generalUnit;

        [Header("Teknologi awal opsi \"Some techs\" (diatur manual)")]
        public List<TechnologyDefinition> someStartingTechs = new List<TechnologyDefinition>();

        public List<UnitDefinition> GetStartingUnits(StartingUnits level)
        {
            switch (level)
            {
                case StartingUnits.Minimal: return startingUnitsMinimal;
                case StartingUnits.Many: return startingUnitsMany;
                default: return startingUnitsFew;
            }
        }

        public string GetDisplayName() => !string.IsNullOrWhiteSpace(displayName) ? displayName : id;

        /// <summary>
        /// Apakah teknologi ini milik/terlihat bagi faksi ini. Level industri & teknologi yang tidak dikaitkan ke unit/bangunan mana pun = umum (true).
        /// Teknologi yang dikaitkan (upgrade unit, syarat unit/bangunan, "upgrade to") hanya milik faksi yang punya unit/bangunan terkait.
        /// </summary>
        public bool OwnsTechnology(TechnologyDefinition t, GameDatabase db)
        {
            if (t == null) return false;
            if (t.isIndustryLevel || db == null) return true;
            bool referenced = false;
            if (t.unitUpgrades != null)
                foreach (UnitUpgradeRule r in t.unitUpgrades)
                {
                    if (r == null) continue;
                    if (r.from != null || r.to != null) referenced = true;
                    if (HasUnit(r.from) || HasUnit(r.to)) return true;
                }
            foreach (UnitDefinition u in db.GetUnits())
            {
                if (u == null) continue;
                bool uses = (u.requiredTechnologies != null && u.requiredTechnologies.Contains(t)) || (u.upgradeTo != null && u.upgradeTo.Contains(t));
                if (!uses && u.specialAbilities != null) // teknologi pendukung ability (penicillin, meth, dst) milik faksi yang unitnya punya ability itu
                    foreach (AbilityDefinition ab in u.specialAbilities) if (ab != null && ab.requiredTechnology == t) { uses = true; break; }
                if (!uses) continue;
                referenced = true;
                if (HasUnit(u)) return true;
            }
            foreach (BuildingDefinition b in db.GetBuildings())
            {
                if (b == null) continue;
                bool uses = (b.requiredTechnologies != null && b.requiredTechnologies.Contains(t)) || (b.upgradeTo != null && b.upgradeTo.Contains(t));
                if (!uses) continue;
                referenced = true;
                if (HasBuilding(b)) return true;
            }
            return !referenced;
        }

        public bool HasUnit(UnitDefinition unit) => unit != null && units != null && units.Contains(unit);
        public bool HasBuilding(BuildingDefinition building) => building != null && buildings != null && buildings.Contains(building);
    }
}