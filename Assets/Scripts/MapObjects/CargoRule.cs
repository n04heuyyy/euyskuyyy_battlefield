// CargoRule.cs
// Letakkan di: Assets/Scripts/Map/CargoRule.cs (folder mana pun di luar "Editor")
//
// Aturan muatan sebuah pembawa (unit/bangunan dengan garrisonCapacity > 0): jenis unit apa yang boleh masuk.

namespace Game.Map
{
    public enum CargoRule
    {
        InfantryOnly,            // hanya Infantry (mis. medtruck, fixed artillery)
        InfantryAndTransportable, // Infantry + unit bertag transportable (mis. truck, bunker)
        AllGroundUnits,          // semua unit darat (mis. bangunan umum)
    }

    public static class CargoRules
    {
        public static bool IsInfantry(UnitDefinition def) => def != null && UnitGroups.FromTargetClass(def.targetClass) == UnitGroup.Infantry;

        public static bool Allows(CargoRule rule, UnitDefinition cargo)
        {
            if (cargo == null) return false;
            switch (rule)
            {
                case CargoRule.InfantryOnly: return IsInfantry(cargo);
                case CargoRule.InfantryAndTransportable: return IsInfantry(cargo) || cargo.transportable;
                default: return true;
            }
        }

        public static string Describe(CargoRule rule)
        {
            switch (rule)
            {
                case CargoRule.InfantryOnly: return "Hanya Infantry";
                case CargoRule.InfantryAndTransportable: return "Infantry & unit transportable";
                default: return "Semua unit darat";
            }
        }
    }
}