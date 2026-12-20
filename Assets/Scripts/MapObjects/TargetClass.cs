// TargetClass.cs
// Letakkan di: Assets/Scripts/Map/TargetClass.cs (folder mana pun di luar "Editor")
//
// TargetClass adalah SATU-SATUNYA kategori unit/building. UnitCategory (Infantry/Vehicle, untuk aturan
// terrain) sekarang hanya turunan otomatis dari TargetClass (lihat UnitDefinition.category).
// Catatan lama: dulu UnitCategory dipakai untuk aturan
// lintasan terrain (misal mountain hanya bisa dilewati infanteri). TargetClass lebih rinci,
// khusus dipakai untuk tabel efektivitas senjata (lihat WeaponDefinition) - satu unit/building
// tetap punya UnitCategory (untuk terrain) SEKALIGUS TargetClass (untuk kena damage berapa).
//
// STRUKTUR PARENT-CHILD: Vehicle dan Tank adalah kategori PARENT, TIDAK PERNAH di-assign
// langsung ke targetClass sebuah unit/building - nilainya cuma dipakai sebagai KEY di tabel
// bonus WeaponDefinition, mewakili "berlaku untuk semua sub-tipe di bawahnya kalau tidak ada
// entry yang lebih spesifik". Vehicle menaungi VehicleLight, VehicleHeavy, VehicleNoncombat.
// ArtilleryAA menaungi TowedArtillery dan SelfPropelledArtillery.
// Tank menaungi TankLight, TankMedium, TankHeavy (Tank TIDAK termasuk di bawah Vehicle - dua
// parent yang benar-benar terpisah). Assign targetClass unit/building ke salah satu daun
// (leaf) di bawah ini, bukan ke Vehicle/Tank langsung.
//
// CONTOH: WeaponDefinition "Autocannon" punya bonus Vehicle=+50%, VehicleNoncombat=+100%.
// Target ber-targetClass VehicleLight -> tidak ada entry spesifik -> fallback ke Vehicle -> +50%.
// Target ber-targetClass VehicleNoncombat -> ADA entry spesifik -> pakai +100% (bukan fallback).

namespace Game.Map
{
    public enum TargetClass
    {
        Infantry,

        Vehicle,            // PARENT - jangan di-assign ke unit/building, cuma key fallback bonus
        VehicleLight,
        VehicleHeavy,
        VehicleNoncombat,   // jeep, transport truck, dll

        Tank,               // PARENT - jangan di-assign ke unit/building, cuma key fallback bonus
        TankLight,
        TankMedium,
        TankHeavy,

        Building,
        MegaBuilding,

        // Ditambah belakangan - sengaja di akhir enum supaya nilai serialisasi asset lama tidak bergeser.
        TowedArtillery,
        SelfPropelledArtillery,

        ArtilleryAA,        // PARENT - jangan di-assign ke unit/building, cuma key fallback bonus (menaungi TowedArtillery & SelfPropelledArtillery)

        TownCenter,         // TC (kota): bangunan khusus, tidak bisa diserang; yang diserang unit di dalamnya (belum ada garrison)
        // Sub-tipe infantri: dipakai sebagai SECONDARY target class (primary tetap Infantry), supaya senjata/ability
        // tertentu (mis. granat anti personil) bisa punya bonus lebih besar terhadap mereka.
        ATInfantry,
        Machinegunner,
        Sniper,
        Engineer,       // sub-tipe infantri (secondary) untuk unit Engineer: pemasang/pembersih ranjau, tidak kena efek tertentu (mis. meth)
        FixedArtillery, // artileri tetap (bangunan, tidak bergerak): dipakai sebagai SECONDARY target class bangunan, tanpa parent (spesifik)
        Bunker,         // bunker (bangunan): dipakai sebagai SECONDARY target class bangunan, tanpa parent (spesifik)
    }

    public static class TargetClassHierarchy
    {
        /// <summary>
        /// Kategori parent dari sebuah TargetClass spesifik (dipakai WeaponDefinition sebagai
        /// fallback lookup kalau tidak ada entry bonus yang persis cocok). Null kalau kategori
        /// ini tidak punya parent (termasuk untuk Vehicle/Tank sendiri, yang sudah jadi parent).
        /// </summary>
        public static TargetClass? GetParent(TargetClass targetClass)
        {
            switch (targetClass)
            {
                case TargetClass.VehicleLight:
                case TargetClass.VehicleHeavy:
                case TargetClass.VehicleNoncombat:
                    return TargetClass.Vehicle;
                case TargetClass.TankLight:
                case TargetClass.TankMedium:
                case TargetClass.TankHeavy:
                    return TargetClass.Tank;
                case TargetClass.TowedArtillery:
                case TargetClass.SelfPropelledArtillery:
                    return TargetClass.ArtilleryAA;
                default:
                    return null;
            }
        }
    }
}