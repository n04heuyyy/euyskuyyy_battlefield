using System.Collections.Generic;

namespace Game.Map
{
    /// <summary>Unit produksi yang terakhir dipilih, per pemain (tidak dipakai di kamus unit). Ditahan di memori selama permainan berjalan.</summary>
    public static class LastProductionPick
    {
        private static readonly Dictionary<int, string> s_byOwner = new Dictionary<int, string>();

        public static void Set(int owner, UnitDefinition unit)
        {
            if (unit != null && !string.IsNullOrEmpty(unit.id)) s_byOwner[owner] = unit.id;
        }

        public static UnitDefinition Get(int owner, IEnumerable<UnitDefinition> options)
        {
            if (options == null || !s_byOwner.TryGetValue(owner, out string id)) return null;
            foreach (UnitDefinition u in options) if (u != null && u.id == id) return u;
            return null;
        }

        public static void Clear() { s_byOwner.Clear(); }
    }
}