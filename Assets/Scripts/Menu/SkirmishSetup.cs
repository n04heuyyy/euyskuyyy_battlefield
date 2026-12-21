// SkirmishSetup.cs
// Letakkan di: Assets/Scripts/Map/SkirmishSetup.cs, pasang pada 1 GameObject di scene PERMAINAN
// (isi gameRules, turnManager, fogOfWar; kosong = dicari otomatis).
//
// Menerapkan pilihan menu (GameSession.Current) ke scene permainan:
//  Awake : faksi tiap pemain, batas populasi, jumlah pemain, mode fog (faksi dikunci).
//  Start : teknologi awal tiap pemain (kecuali permainan hasil load save - teknologinya dipulihkan dari save).
// Peta + unit awal sudah disiapkan SkirmishBuilder dan dimuat GridMapLoader (lihat GridMapLoader.Start).
// Tanpa GameSession (scene permainan dijalankan langsung) skrip ini tidak melakukan apa-apa.

using UnityEngine;

namespace Game.Map
{
    public class SkirmishSetup : MonoBehaviour
    {
        // Kalau scene permainan belum punya SkirmishSetup, buat otomatis setelah scene dimuat supaya pilihan menu (faksi, batas populasi, tech awal, fog)
        // selalu diterapkan dan tidak bergantung pada nilai komponen GameRules di scene
        private static bool s_hooked;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void HookSceneLoaded()
        {
            if (s_hooked) return; s_hooked = true;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (sc, mode) => AutoCreate(); // scene permainan dimuat dari menu: pembuatan otomatis juga harus jalan
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoCreate()
        {
            if (GameSession.Current == null) return;
            if (SceneRefs.MapLoader == null) return; // bukan scene permainan
            if (FindAnyObjectByType<SkirmishSetup>() != null) return;
            new GameObject("SkirmishSetup (auto)").AddComponent<SkirmishSetup>();
        }

        public GameRules gameRules;
        [SerializeField] private TurnManager turnManager;
        [SerializeField] private FogOfWar fogOfWar;
        public GameDatabase database;

        private void Awake()
        {
            SessionData s = GameSession.Current;
            if (s == null) return;
            if (gameRules == null) gameRules = SceneRefs.Rules;
            if (turnManager == null) turnManager = SceneRefs.Turns;
            if (fogOfWar == null) fogOfWar = SceneRefs.Fog;

            // Database dari GridMapLoader kalau tidak diisi di sini / di GameRules (pengaturan GameRules di scene tidak dipakai lagi; sumbernya menu).
            if (database == null && GridMapLoader.Current != null) database = GridMapLoader.Current.database;
            if (database == null) { var ml = SceneRefs.MapLoader; if (ml != null) database = ml.database; }
            if (gameRules == null) Debug.LogWarning("[SkirmishSetup] Tidak ada komponen GameRules di scene: batas populasi & aturan unik/produksi tidak akan berlaku.");
            if (gameRules != null)
            {
                gameRules.SetStartingIndustryLevel(0);
                gameRules.ForceUnitCap(s.unitCap > 0 ? s.unitCap : GameRules.DefaultUnitCap);
                if (database == null) database = gameRules.database;
                if (gameRules.database == null) gameRules.database = database;
                gameRules.playerFactions.Clear();
                foreach (PlayerSetup p in s.players) gameRules.playerFactions.Add(SkirmishBuilder.FindFaction(database, p.factionId));
                gameRules.LockFactions();
            }
            if (turnManager != null) turnManager.playerCount = Mathf.Max(2, s.players.Count);
            if (fogOfWar != null) fogOfWar.SetMode(s.fog);
            if (!s.resumed && !s.fromScenario) StartingTechPlan.Set(BuildPlan()); // dipakai GridMapLoader saat unit awal lahir
            else StartingTechPlan.Clear();
        }

        private void Start()
        {
            if (GameSession.Current == null || GameSession.Current.resumed) return;
            StartCoroutine(GrantStartingTechs());
        }

        private System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<TechnologyDefinition>> BuildPlan()
        {
            SessionData s = GameSession.Current;
            var plan = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<TechnologyDefinition>>();
            if (s == null) return plan;
            if (database == null && GridMapLoader.Current != null) database = GridMapLoader.Current.database;
            if (database == null) { var ml = SceneRefs.MapLoader; if (ml != null) database = ml.database; }
            if (database == null && gameRules != null) database = gameRules.database;
            for (int owner = 0; owner < s.players.Count; owner++)
            {
                FactionDefinition f = SkirmishBuilder.FindFaction(database, s.players[owner].factionId);
                var list = new System.Collections.Generic.List<TechnologyDefinition>();
                if (s.startingTech == StartingTech.SamePreset)
                {
                    var md = GridMapLoader.Current != null ? GridMapLoader.Current.CurrentMapData : null;
                    if (md == null) { try { md = PresetFromPending(); } catch (System.Exception ex) { Debug.LogWarning("[SkirmishSetup] Preset gagal dibaca: " + ex.Message); } }
                    if (md != null && md.startingTechs != null)
                        foreach (MapTools.PresetTechs pt in md.startingTechs)
                            if (pt != null && pt.player == owner && pt.techs != null)
                                foreach (string id in pt.techs) { TechnologyDefinition td = database != null ? database.GetTechnology(id) : null; if (td != null) list.Add(td); else Debug.LogWarning("[SkirmishSetup] startingTechs: teknologi \"" + id + "\" tidak ditemukan"); }
                }
                else list = SkirmishBuilder.ComputeStartingTechs(database, f, s.startingTech);
                plan[owner] = list;
            }
            return plan;
        }

        private static MapTools.GameMapData PresetFromPending()
        {
            string json = GameSession.PendingMapJson ?? GameSession.LastMapJson;
            return string.IsNullOrEmpty(json) ? null : Newtonsoft.Json.JsonConvert.DeserializeObject<MapTools.GameMapData>(json);
        }

        private System.Collections.IEnumerator GrantStartingTechs()
        {
            SessionData s = GameSession.Current;
            if (s == null) yield break;
            // Beri waktu loader memuat unit; plan sudah dipakai langsung saat unit lahir (tanpa berkedip). Kalau loader ternyata tidak memakai plan
            // (dimuat sebelum Awake ini), skirmish menerapkan upgrade ke unit yang sudah ada sebagai cadangan.
            for (int i = 0; i < 10; i++) yield return null;
            var rm = ResearchManager.Instance;
            if (rm == null) yield break;
            var plan = BuildPlan();
            bool upgradeExisting = !s.fromScenario && !StartingTechPlan.Consumed;
            foreach (var kv in plan) rm.GrantStarting(kv.Key, kv.Value, upgradeExisting); // skenario: hanya produksi berikutnya yang ter-upgrade
            StartingTechPlan.Clear();
        }
    }
}