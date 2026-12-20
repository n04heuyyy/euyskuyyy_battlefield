using System.Collections.Generic;

namespace Game.Map
{
    /// <summary>
    /// Teknologi awal skirmish yang dihitung SEBELUM unit dimuat, supaya unit awal langsung lahir dalam bentuk upgrade-nya (tanpa berkedip
    /// dari bentuk lama). Skenario / tutorial tidak memakai ini: unit yang diletakkan di map tidak di-upgrade, hanya produksi berikutnya.
    /// </summary>
    public static class StartingTechPlan
    {
        private static Dictionary<int, List<TechnologyDefinition>> s_plan;
        public static bool Consumed;

        public static void Set(Dictionary<int, List<TechnologyDefinition>> plan)
        {
            s_plan = plan;
            Consumed = false;
        }
        public static void Clear() { s_plan = null; Consumed = false; }

        public static UnitDefinition Upgrade(int owner, UnitDefinition def)
        {
            if (s_plan == null || def == null || !s_plan.TryGetValue(owner, out var techs)) return def;
            Consumed = true;
            foreach (TechnologyDefinition t in techs)
            {
                if (t == null || t.unitUpgrades == null) continue;
                foreach (UnitUpgradeRule r in t.unitUpgrades)
                    if (r != null && r.from != null && r.to != null && (def == r.from || def.id == r.from.id)) def = r.to;
            }
            return def;
        }
    }
}