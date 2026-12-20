// ResearchManager.cs
// Letakkan di: Assets/Scripts/Map/ResearchManager.cs. Pasang di 1 GameObject di scene (mis. objek TurnManager);
// kalau lupa, dibuat otomatis saat pertama dipakai.
//
// Riset dikerjakan DI BANGUNAN lewat ProductionQueue (kotak produksi yang sama: unit ATAU riset, kotak 2 = antri).
// Teknologi hanya bisa diriset di bangunan yang tercantum di TechnologyDefinition.researchBuildingIds. Sisa giliran
// dikurangi di awal giliran pemilik oleh ProductionQueue. Saat selesai (CompleteResearch): teknologi masuk daftar "selesai"
// pemain (tombol Techs), aturan unitUpgrades dijalankan ke SEMUA unit milik pemain (termasuk yang di dalam garrison), unit
// yang sedang diproduksi ikut berubah (sisa giliran produksi tidak berubah), dan event OnResearchCompleted dipanggil
// (dipakai NoticeDialogUI untuk pesan "riset selesai").

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Map
{
    public class ResearchManager : MonoBehaviour
    {
        /// <summary>Gambaran riset yang sedang berjalan di sebuah bangunan (dibaca dari ProductionQueue).</summary>
        public class ActiveResearch
        {
            public int owner;
            public BuildingView building;
            public TechnologyDefinition tech;
            public int remaining;
        }

        private static ResearchManager s_instance;
        private static bool s_quitting;

        /// <summary>Dibuat otomatis kalau belum ada di scene (supaya riset tetap jalan walau komponennya lupa dipasang).</summary>
        public static ResearchManager Instance
        {
            get
            {
                if (s_instance == null && !s_quitting)
                {
                    s_instance = FindAnyObjectByType<ResearchManager>();
                    if (s_instance == null && Application.isPlaying)
                    {
                        var go = new GameObject("ResearchManager (auto)");
                        s_instance = go.AddComponent<ResearchManager>();
                        Debug.LogWarning("[ResearchManager] Tidak ada ResearchManager di scene - dibuat otomatis. Pasang komponennya di scene (mis. di objek TurnManager) agar tidak bergantung pada ini.");
                    }
                }
                return s_instance;
            }
            private set { s_instance = value; }
        }

        private void OnApplicationQuit() { s_quitting = true; }

        public GridMapLoader mapLoader;

        private readonly Dictionary<int, List<TechnologyDefinition>> _done = new Dictionary<int, List<TechnologyDefinition>>();

        public event Action<int, TechnologyDefinition, BuildingView> OnResearchCompleted;
        public event Action OnChanged;

        private void Awake()
        {
            Instance = this;
            if (mapLoader == null) mapLoader = GridMapLoader.Current != null ? GridMapLoader.Current : FindAnyObjectByType<GridMapLoader>();
        }

        private bool _startingApplied;

        private void Start() { ApplyStartingIndustry(); }

        /// <summary>Beri semua pemain teknologi industri sampai level GameRules.startingIndustryLevel (termasuk level di bawahnya
        /// dan prasyaratnya), tanpa notifikasi. Hanya sekali per permainan.</summary>
        public void ApplyStartingIndustry()
        {
            if (_startingApplied) return;
            var rules = GameRules.Current != null ? GameRules.Current : FindAnyObjectByType<GameRules>();
            if (rules == null || rules.StartingIndustryLevel <= 0) return;
            if (mapLoader == null) mapLoader = GridMapLoader.Current != null ? GridMapLoader.Current : FindAnyObjectByType<GridMapLoader>();
            GameDatabase db = rules.database != null ? rules.database : (mapLoader != null ? mapLoader.database : null);
            if (db == null || db.technologies == null) return;
            _startingApplied = true;

            var tm = FindAnyObjectByType<TurnManager>();
            int players = tm != null ? Mathf.Max(1, tm.playerCount) : 2;
            for (int owner = 0; owner < players; owner++)
                foreach (TechnologyDefinition t in db.technologies)
                    if (t != null && t.isIndustryLevel && t.industryLevel <= rules.StartingIndustryLevel)
                        GrantSilently(owner, t, 0);
            OnChanged?.Invoke();
        }

        private void GrantSilently(int owner, TechnologyDefinition tech, int depth)
        {
            if (tech == null || depth > 20 || Has(owner, tech)) return;
            if (tech.prerequisiteTechnologies != null)
                foreach (TechnologyDefinition pre in tech.prerequisiteTechnologies) GrantSilently(owner, pre, depth + 1);
            if (!_done.TryGetValue(owner, out var list)) _done[owner] = list = new List<TechnologyDefinition>();
            if (!list.Contains(tech)) list.Add(tech);
        }

        private void OnDestroy() { if (s_instance == this) s_instance = null; }

        // ---------------- Query ----------------
        public bool Has(int owner, TechnologyDefinition tech)
        {
            return tech != null && _done.TryGetValue(owner, out var list) && list.Contains(tech);
        }

        public bool HasAll(int owner, List<TechnologyDefinition> techs)
        {
            if (techs == null) return true;
            foreach (TechnologyDefinition t in techs) if (t != null && !Has(owner, t)) return false;
            return true;
        }

        public List<TechnologyDefinition> GetCompleted(int owner)
        {
            return _done.TryGetValue(owner, out var list) ? new List<TechnologyDefinition>(list) : new List<TechnologyDefinition>();
        }

        /// <summary>Riset yang sedang berjalan (kotak 1) di bangunan ini, null kalau tidak ada.</summary>
        public ActiveResearch GetActive(BuildingView building)
        {
            if (building == null) return null;
            var q = building.GetComponent<ProductionQueue>();
            if (q == null || q.CurrentTech == null) return null;
            return new ActiveResearch { owner = building.owner, building = building, tech = q.CurrentTech, remaining = q.TurnsRemaining };
        }

        /// <summary>Teknologi ini sedang diriset ATAU sudah antri di bangunan mana pun milik pemain.</summary>
        public bool IsBeingResearched(int owner, TechnologyDefinition tech)
        {
            if (tech == null) return false;
            if (mapLoader == null) mapLoader = GridMapLoader.Current;
            if (mapLoader == null) return false;
            foreach (BuildingView b in mapLoader.GetAllBuildings())
            {
                if (b == null || b.owner != owner) continue;
                var q = b.GetComponent<ProductionQueue>();
                if (q != null && (q.CurrentTech == tech || q.NextTech == tech)) return true;
            }
            return false;
        }

        /// <summary>Unit boleh diproduksi kalau semua requiredTechnologies-nya sudah diriset pemain ini.</summary>
        public static bool IsUnitUnlocked(UnitDefinition def, int owner)
        {
            if (def == null) return false;
            if (def.requiredTechnologies == null || def.requiredTechnologies.Count == 0) return true;
            return Instance != null && Instance.HasAll(owner, def.requiredTechnologies);
        }

        public bool CanStart(BuildingView building, TechnologyDefinition tech)
        {
            if (building == null || tech == null || building.currentHp <= 0 || building.IsUnderConstruction) return false;
            if (!tech.CanResearchAt(building.typeId)) return false;
            if (Has(building.owner, tech) || IsBeingResearched(building.owner, tech)) return false;
            return HasAll(building.owner, tech.prerequisiteTechnologies);
        }

        /// <summary>Alasan teknologi ini belum bisa diriset di bangunan itu (kosong = bisa).</summary>
        public string GetSlotBlockReason(BuildingView building, TechnologyDefinition tech)
        {
            if (building == null || tech == null) return "";
            if (building.IsUnderConstruction) return "Bangunan masih dibangun";
            if (!tech.CanResearchAt(building.typeId)) return "Tidak bisa diriset di sini";
            if (Has(building.owner, tech)) return "Sudah diriset";
            if (!HasAll(building.owner, tech.prerequisiteTechnologies)) return "Syarat belum terpenuhi";
            return CanStart(building, tech) ? "" : "Tidak bisa diriset sekarang";
        }

        // ---------------- Aksi ----------------
        /// <summary>Mulai riset di kotak 1 bangunan itu (kompatibilitas; UI memakai ProductionQueue.SelectTech langsung).</summary>
        public bool StartResearch(BuildingView building, TechnologyDefinition tech)
        {
            if (!CanStart(building, tech)) return false;
            ProductionQueue.GetOrCreate(building.gameObject).SelectTech(0, tech);
            OnChanged?.Invoke();
            return true;
        }

        /// <summary>Batalkan semua yang dikerjakan / antri di bangunan itu.</summary>
        public void Cancel(BuildingView building)
        {
            if (building == null) return;
            var q = building.GetComponent<ProductionQueue>();
            if (q != null) q.ClearAll();
            OnChanged?.Invoke();
        }

        /// <summary>Tidak dipakai lagi (hitungan giliran dikerjakan ProductionQueue). Dibiarkan agar pemanggil lama tetap kompatibel.</summary>
        public void OnOwnerTurnStart(int owner) { }

        /// <summary>Dipanggil ProductionQueue saat sisa giliran riset habis.</summary>
        public void CompleteResearch(int owner, TechnologyDefinition tech, BuildingView building = null)
        {
            if (tech == null) return;
            if (!_done.TryGetValue(owner, out var list)) _done[owner] = list = new List<TechnologyDefinition>();
            if (!list.Contains(tech)) list.Add(tech);

            ApplyUnitUpgrades(owner, tech);
            Debug.Log($"[ResearchManager] Pemain {owner} menyelesaikan riset \"{tech.GetDisplayName()}\".");
            OnResearchCompleted?.Invoke(owner, tech, building);
            OnChanged?.Invoke();
        }

        private void ApplyUnitUpgrades(int owner, TechnologyDefinition tech, bool includeUnits = true)
        {
            if (tech.unitUpgrades == null || mapLoader == null) return;

            foreach (UnitUpgradeRule rule in tech.unitUpgrades)
            {
                if (rule == null || rule.from == null || rule.to == null) continue;

                if (includeUnits)
                foreach (UnitView unit in new List<UnitView>(mapLoader.GetAllUnits()))
                    if (unit != null && unit.owner == owner && (unit.Definition == rule.from || (unit.Definition != null && unit.Definition.id == rule.from.id))) unit.ChangeDefinition(rule.to);

                foreach (BuildingView b in mapLoader.GetAllBuildings())
                {
                    if (b == null || b.owner != owner) continue;
                    var q = b.GetComponent<ProductionQueue>();
                    if (q != null) q.ApplyUpgrade(rule.from, rule.to);
                }
            }
        }

        // ---- Save/load (belum dihubungkan ke GameSaveSystem) ----
        /// <summary>Beri teknologi awal (dan prasyaratnya) tanpa notifikasi - dipakai opsi teknologi awal skirmish.</summary>
        public void GrantStarting(int owner, IEnumerable<TechnologyDefinition> techs, bool upgradeExistingUnits = true)
        {
            if (techs == null) return;
            foreach (TechnologyDefinition t in techs) GrantSilently(owner, t, 0);
            // Unit yang sudah ada (unit awal) ikut menerima upgrade dari teknologi awal itu, berurutan sesuai urutan perolehan.
            if (mapLoader == null) mapLoader = GridMapLoader.Current != null ? GridMapLoader.Current : FindAnyObjectByType<GridMapLoader>();
            if (_done.TryGetValue(owner, out var done))
                foreach (TechnologyDefinition t in new List<TechnologyDefinition>(done)) ApplyUnitUpgrades(owner, t, upgradeExistingUnits);
            OnChanged?.Invoke();
        }

        public void RestoreCompleted(int owner, IEnumerable<TechnologyDefinition> techs)
        {
            _done[owner] = new List<TechnologyDefinition>(techs ?? new TechnologyDefinition[0]);
            OnChanged?.Invoke();
        }
    }
}