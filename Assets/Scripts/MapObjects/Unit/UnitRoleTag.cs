// UnitRoleTag.cs
// Letakkan di: Assets/Scripts/Map/UnitRoleTag.cs (folder mana pun di luar "Editor")
//
// Tag peran unit (Anti Tank, Anti Infantry, Anti Air, ...) yang ditampilkan sebagai icon di info
// panel. Murni informasi/UI. Semua tag (termasuk AntiTank) diisi manual di
// UnitDefinition.roleTags - itulah satu-satunya sumber icon tag di info panel.
// Mau tambah tag baru (mis. AntiBuilding)? Tambahkan di AKHIR enum, lalu isi label di
// UnitIconUtility.GetRoleTagLabel.

namespace Game.Map
{
    public enum UnitRoleTag
    {
        AntiTank,
        AntiInfantry,
        AntiAir,
        AntiBuilding,
    }
}