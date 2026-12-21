// ScenarioRules.cs
// Aturan khusus skenario yang dibaca dari map JSON (GameMapData.scenarioRules, plus flag loseIfDestroyed pada unit/bangunan).
// Hanya aktif di sesi skenario / tutorial; di skirmish biasa semuanya diabaikan walau ada di JSON.
// Tanpa sesi (mis. tes langsung dari scene permainan), aturan tetap berlaku supaya bisa diuji.

using MapTools;

namespace Game.Map
{
    public static class ScenarioRules
    {
        public const string ConstructionDisabledReason = "Construction is disabled in this scenario";
        public const string ProductionDisabledReason = "Production and research are disabled in this scenario";

        /// <summary>Aturan skenario boleh dipakai: tidak ada sesi, atau sesinya skenario / tutorial.</summary>
        public static bool Active => GameSession.Current == null || GameSession.Current.fromScenario;

        private static ScenarioRulesData Data
        {
            get
            {
                if (!Active) return null;
                GridMapLoader loader = SceneRefs.MapLoader;
                return loader != null && loader.CurrentMapData != null ? loader.CurrentMapData.scenarioRules : null;
            }
        }

        /// <summary>Produksi unit DAN riset teknologi dimatikan (keduanya memakai antrean bangunan yang sama).</summary>
        public static bool ProductionDisabled => Data != null && Data.disableProduction;
        public static bool ConstructionDisabled => Data != null && Data.disableConstruction;
    }
}
