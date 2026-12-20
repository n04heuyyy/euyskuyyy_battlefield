// UnitGroup.cs
// Letakkan di: Assets/Scripts/Map/UnitGroup.cs (folder mana pun di luar "Editor")
//
// Pembagian besar database unit/building untuk filter (panel produksi, list unit keseluruhan, dst):
// Infantry, Tanks, AA & Artillery, Buildings, Others. Grup DITURUNKAN OTOMATIS dari targetClass
// (satu-satunya kategori unit/building), jadi tidak ada field tambahan yang perlu diisi:
//   Infantry (+ATInfantry/Machinegunner/Sniper) -> Infantry
//   TankLight/Medium/Heavy                -> Tanks
//   TowedArtillery/SelfPropelledArtillery -> ArtilleryAA
//   Building/MegaBuilding/TownCenter      -> Buildings
//   VehicleLight/Heavy/Noncombat (jeep, truk transport, dst) & sisanya -> Others

namespace Game.Map
{
    public enum UnitGroup
    {
        Infantry,
        Tanks,
        ArtilleryAA,
        Buildings,
        Others,
    }

    public static class UnitGroups
    {
        public static readonly UnitGroup[] All =
        {
            UnitGroup.Infantry, UnitGroup.Tanks, UnitGroup.ArtilleryAA, UnitGroup.Buildings, UnitGroup.Others,
        };

        public static UnitGroup FromTargetClass(TargetClass targetClass)
        {
            switch (targetClass)
            {
                case TargetClass.Infantry:
                case TargetClass.ATInfantry:
                case TargetClass.Machinegunner:
                case TargetClass.Sniper:
                    return UnitGroup.Infantry;
                case TargetClass.Tank:
                case TargetClass.TankLight:
                case TargetClass.TankMedium:
                case TargetClass.TankHeavy:
                    return UnitGroup.Tanks;
                case TargetClass.ArtilleryAA:
                case TargetClass.TowedArtillery:
                case TargetClass.SelfPropelledArtillery:
                    return UnitGroup.ArtilleryAA;
                case TargetClass.Building:
                case TargetClass.MegaBuilding:
                case TargetClass.TownCenter:
                    return UnitGroup.Buildings;
                default:
                    return UnitGroup.Others;
            }
        }

        public static string GetLabel(UnitGroup group)
        {
            switch (group)
            {
                case UnitGroup.Infantry: return "Infantry";
                case UnitGroup.Tanks: return "Tanks";
                case UnitGroup.ArtilleryAA: return "AA & Artillery";
                case UnitGroup.Buildings: return "Buildings";
                default: return "Others";
            }
        }
    }
}