// UnitInfoText.cs
// Pembuat teks info unit yang tidak bergantung pada label Inspector (dipakai UnitFullInfoPanelUI).

using System.Collections.Generic;
using UnityEngine;

namespace Game.Map
{
    public static class UnitInfoText
    {
        public static string Category(UnitDefinition def)
        {
            var parts = new List<string> { UnitIconUtility.GetCategoryLabel(def.targetClass) };
            TargetClass? secondary = def.GetSecondaryTargetClass();
            if (secondary.HasValue) parts.Add(UnitIconUtility.GetCategoryLabel(secondary.Value));
            foreach (UnitRoleTag tag in def.GetRoleTags()) parts.Add(UnitIconUtility.GetRoleTagLabel(tag));
            return string.Join(", ", parts);
        }

        public static string TerrainName(string id)
        {
            switch (id)
            {
                case "forest": return "Forest";
                case "mountain": return "Mountains";
                case "road": return "Roads";
                case "trench": return "Trench";
                default: return char.ToUpper(id[0]) + id.Substring(1);
            }
        }

        public static string Tags(UnitDefinition def)
        {
            var lines = new List<string>();
            if (def.uniqueUnit) lines.Add("Unique unit (1 per player)");
            if (def.supplyTurns > 0) lines.Add("Boosts production (" + def.supplyTurns + (def.supplyTurns == 1 ? " turn)" : " turns)"));
            if (def.canCaptureBuildings) lines.Add("Can capture buildings");
            if (def.transportable) lines.Add("Transportable");
            if (def.movementUsesAction) lines.Add("Movement uses action");
            if (def.firstStrike) lines.Add("First strike");
            if (def.noCounterAttack) lines.Add("No counter attack");
            if (def.cannotBeCountered) lines.Add("Cannot be countered");
            if (def.isStealthUnit) lines.Add("Stealth unit");
            if (def.canInspectContents) lines.Add("Lurks carriers");
            if (def.detectsStealthUnits) lines.Add("Detects stealth units");
            if (def.garrisonCapacity > 0)
            {
                lines.Add(def.allowAttackFromInside ? "Attack from inside" : "No attack from inside");
            }

            return string.Join(", ", lines); // 1 baris penuh dipisah koma
        }

        // Efek yang DITERAPKAN unit ini: dari senjata (appliedEffects) dan aura (activeEffects).
        // Format tiap efek: "Nama - Weapon - N giliran" / "Nama - Aura - N tile", lalu efeknya ke target, lalu kategori target.
        public static bool HasAppliedEffects(UnitDefinition def)
        {
            bool weapon = def.power.weapon != null && def.power.weapon.appliedEffects != null && def.power.weapon.appliedEffects.Count > 0;
            bool aura = def.activeEffects != null && def.activeEffects.Count > 0;
            return weapon || aura;
        }
    }
}
