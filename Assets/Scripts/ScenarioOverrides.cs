// ScenarioOverrides.cs
// Menerapkan penimpa nama/stat dasar dari JSON map (StatOverrides) ke SATU unit/bangunan.
// Definisi asli (ScriptableObject di database) TIDAK diubah: unit/bangunan yang punya penimpa
// memakai salinan runtime definisinya sendiri, sehingga unit lain bertipe sama tidak terpengaruh.

using MapTools;
using UnityEngine;

namespace Game.Map
{
    public static class ScenarioOverrides
    {
        /// <summary>Salinan definisi unit dengan penimpa diterapkan; definisi asli bila tidak ada penimpa.</summary>
        public static UnitDefinition Apply(UnitDefinition def, StatOverrides o)
        {
            if (def == null || o == null) return def;
            UnitDefinition c = Object.Instantiate(def);
            c.name = def.name; // id/tipe tetap sama; hanya nilainya yang berbeda
            if (!string.IsNullOrWhiteSpace(o.name)) c.displayName = o.name;
            if (o.maxHp.HasValue) c.maxHp = Mathf.Max(1, o.maxHp.Value);
            if (o.visionRange.HasValue) c.visionRange = Mathf.Max(0, o.visionRange.Value);
            if (o.cost.HasValue) c.cost = Mathf.Max(1, o.cost.Value);
            if (o.speed.HasValue) c.speed = Mathf.Max(0f, o.speed.Value);
            if (o.mendAffinityPercent.HasValue) c.mendAffinityPercent = o.mendAffinityPercent.Value;
            if (o.constructAffinityPercent.HasValue) c.constructAffinityPercent = o.constructAffinityPercent.Value;
            if (o.repairPower.HasValue) c.repairPower = Mathf.Max(0, o.repairPower.Value);
            if (o.healPower.HasValue) c.healPower = Mathf.Max(0, o.healPower.Value);
            if (o.garrisonCapacity.HasValue) c.garrisonCapacity = Mathf.Max(0, o.garrisonCapacity.Value);
            ApplyPower(c.power, o.power);
            ApplyArmor(c.armor, o.armor);
            return c;
        }

        /// <summary>Salinan definisi bangunan dengan penimpa diterapkan; definisi asli bila tidak ada penimpa.</summary>
        public static BuildingDefinition Apply(BuildingDefinition def, StatOverrides o)
        {
            if (def == null || o == null) return def;
            BuildingDefinition c = Object.Instantiate(def);
            c.name = def.name;
            if (!string.IsNullOrWhiteSpace(o.name)) c.displayName = o.name;
            if (o.maxHp.HasValue) c.maxHp = Mathf.Max(1, o.maxHp.Value);
            if (o.visionRange.HasValue) c.visionRange = Mathf.Max(0, o.visionRange.Value);
            if (o.cost.HasValue) c.cost = Mathf.Max(1, o.cost.Value);
            if (o.mendAffinityPercent.HasValue) c.mendAffinityPercent = o.mendAffinityPercent.Value;
            if (o.constructAffinityPercent.HasValue) c.constructAffinityPercent = o.constructAffinityPercent.Value;
            if (o.garrisonCapacity.HasValue) c.garrisonCapacity = Mathf.Max(0, o.garrisonCapacity.Value);
            if (o.healRate.HasValue) c.healRate = Mathf.Max(0, o.healRate.Value);
            if (o.mendRate.HasValue) c.mendRate = Mathf.Max(0, o.mendRate.Value);
            if (o.mineDamage.HasValue) c.mineDamage = Mathf.Max(0, o.mineDamage.Value);
            if (c.power == null) c.power = new PowerProfile { damagePerHit = 0 };
            ApplyPower(c.power, o.power);
            ApplyArmor(c.armor, o.armor);
            return c;
        }

        private static void ApplyPower(PowerProfile p, PowerOverrides o)
        {
            if (p == null || o == null) return;
            if (o.damagePerHit.HasValue) p.damagePerHit = Mathf.Max(0f, o.damagePerHit.Value);
            if (o.attackCount.HasValue) p.attackCount = Mathf.Max(1, o.attackCount.Value);
            if (o.minAttackRange.HasValue) p.minAttackRange = Mathf.Max(0, o.minAttackRange.Value);
            if (o.maxAttackRange.HasValue) p.maxAttackRange = Mathf.Max(0, o.maxAttackRange.Value);
            if (o.missChancePercent.HasValue) p.missChancePercent = Mathf.Clamp(o.missChancePercent.Value, 0f, 100f);
            if (o.hasAreaOfEffect.HasValue) p.hasAreaOfEffect = o.hasAreaOfEffect.Value;
            if (o.areaOfEffectRadius.HasValue) p.areaOfEffectRadius = Mathf.Max(0, o.areaOfEffectRadius.Value);
            if (o.areaOfEffectDamagePercent.HasValue) p.areaOfEffectDamagePercent = Mathf.Max(0f, o.areaOfEffectDamagePercent.Value);
        }

        private static void ApplyArmor(ArmorProfile a, ArmorOverrides o)
        {
            if (a == null || o == null) return;
            if (o.vsNormal.HasValue) a.vsNormal = o.vsNormal.Value;
            if (o.vsExplosive.HasValue) a.vsExplosive = o.vsExplosive.Value;
        }
    }
}
