// EntryDetailsText.cs
// Teks ringkas detail unit / bangunan / teknologi untuk panel daftar (UnitListPanelUI).

using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Game.Map
{
    public static class EntryDetailsText
    {
        public static string Building(BuildingDefinition d)
        {
            var sb = new StringBuilder();
            sb.AppendLine(d.GetDisplayName());
            sb.AppendLine(UnitIconUtility.GetCategoryLabel(d.targetClass));
            sb.AppendLine($"Biaya: {d.cost}");
            sb.AppendLine($"HP: {d.maxHp}");
            if (d.CanAttack) sb.AppendLine($"Kekuatan: {d.power.damagePerHit:0.##}   Jarak: {d.power.maxAttackRange}");
            sb.AppendLine($"Zirah: {d.armor.vsNormal}/{d.armor.vsExplosive}");
            if (d.garrisonCapacity > 0) sb.AppendLine($"Kapasitas: {d.garrisonCapacity}");
            return sb.ToString();
        }

        public static string Tech(TechnologyDefinition t)
        {
            var sb = new StringBuilder();
            sb.AppendLine(t.GetDisplayName());
            if (!string.IsNullOrEmpty(t.description)) sb.AppendLine(t.description);
            sb.AppendLine($"Riset: {Mathf.Max(1, t.researchTurns)} giliran");
            if (t.prerequisiteTechnologies != null && t.prerequisiteTechnologies.Count > 0)
            {
                var names = new List<string>();
                foreach (TechnologyDefinition p in t.prerequisiteTechnologies) if (p != null) names.Add(p.GetDisplayName());
                sb.AppendLine("Syarat: " + string.Join(", ", names));
            }
            if (t.unitUpgrades != null)
                foreach (UnitUpgradeRule r in t.unitUpgrades)
                    if (r != null && r.from != null && r.to != null) sb.AppendLine($"{r.from.GetDisplayName()} -> {r.to.GetDisplayName()}");
            return sb.ToString().TrimEnd();
        }

        public static string Unit(UnitDefinition d)
        {
            var sb = new StringBuilder();
            sb.AppendLine(d.GetDisplayName());
            sb.AppendLine(UnitIconUtility.GetCategoryLabel(d.targetClass));
            sb.AppendLine($"Biaya: {d.cost}   Produksi: {Mathf.Max(1, d.productionTurns)} giliran");
            sb.AppendLine($"HP: {d.maxHp}");
            sb.AppendLine($"Kekuatan: {d.power.damagePerHit} x{Mathf.Max(1, d.power.attackCount)}   Jarak: {d.power.maxAttackRange}");
            sb.AppendLine($"Zirah: {d.armor.vsNormal}/{d.armor.vsExplosive}");
            sb.AppendLine($"Kecepatan: {d.speed}   Pandangan: {d.visionRange}");
            var tags = d.GetRoleTags();
            if (tags.Count > 0)
            {
                var names = new List<string>();
                foreach (UnitRoleTag t in tags) names.Add(UnitIconUtility.GetRoleTagLabel(t));
                sb.AppendLine(string.Join(", ", names));
            }
            return sb.ToString();
        }
    }
}
