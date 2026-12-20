// UnitCategory.cs
// Letakkan di: Assets/Scripts/Map/UnitCategory.cs (folder mana pun di luar "Editor")

namespace Game.Map
{
    /// <summary>
    /// Kategori umum unit, dipakai TerrainObjectDefinition untuk menentukan aturan lintasan
    /// dan efek yang berbeda per jenis unit (misal infanteri bisa lewat gunung, kendaraan tidak).
    /// Tambahkan kategori baru di sini sesuai kebutuhan desain terrain (bukan untuk bonus damage
    /// senjata - itu pakai TargetClass, lihat TargetClass.cs).
    /// </summary>
    public enum UnitCategory
    {
        Infantry,
        Tanks,
        Vehicle,
    }
}