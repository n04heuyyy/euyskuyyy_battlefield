// GameRules.cs
// Letakkan di: Assets/Scripts/Map/GameRules.cs (folder mana pun di luar "Editor")
//
// Aturan batas jumlah per pemain + penghitungnya. Pasang di 1 GameObject di scene, drag mapLoader.
//
// BATAS UNIT : default 200, pilihan 50 / 100 / 200 / 400 / 800 (SetUnitCap, atau dropdown di GameMenuUI).
// BATAS BUILDING (pabrik pembuat unit) & MEGA BUILDING ditentukan jumlah TC (TownCenter) yang dimiliki:
//   - Building: 1 saat punya 0/1 TC; +1 untuk tiap TC tambahan; ditambah +1 lagi untuk tiap 4 TC total.
//       TC: 0->1, 1->1, 2->2, 3->3, 4->5, 5->6, 6->7, 7->8, 8->10
//   - Mega building: 1 saat punya kurang dari 4 TC; 2 saat 4 TC; lalu +1 untuk tiap 2 TC lagi.
//       TC: 0-3->1, 4->2, 5->2, 6->3, 7->3, 8->4
//
// CATATAN: belum ada sistem produksi unit/pembangunan, jadi batas ini baru DITAMPILKAN (LimitsHudUI)
// dan tersedia lewat CanProduceUnit()/CanBuild() - panggil dari sistem produksi nanti.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Map
{
    public class GameRules : MonoBehaviour
    {
        [SerializeField] private GridMapLoader mapLoader;
        [Tooltip("Dipakai untuk daftar unit yang boleh diproduksi per faksi (GetProducibleUnits).")]
        public GameDatabase database;

        [Header("Faksi")]
        [Tooltip("Faksi tiap pemain, index = owner (0, 1, ...). Kosong = pemain itu tanpa batasan faksi (semua unit/building boleh).")]
        public List<FactionDefinition> playerFactions = new List<FactionDefinition>();

        public static readonly int[] UnitCapOptions = { 50, 100, 200, 400, 800 };
        public const int DefaultUnitCap = 200;

        [SerializeField] private int unitCap = DefaultUnitCap;
        public int UnitCap => unitCap;

        [Tooltip("Starting industry tech: 0 = tidak ada. N = semua pemain mulai dengan teknologi industri level 1..N (level 3 sudah termasuk level 2 dan 1). Nanti jadi opsi di game options.")]
        [Min(0)] [SerializeField] private int startingIndustryLevel = 0;
        public int StartingIndustryLevel => startingIndustryLevel;

        public void SetStartingIndustryLevel(int value)
        {
            value = Mathf.Max(0, value);
            if (value == startingIndustryLevel) return;
            startingIndustryLevel = value;
            OnRulesChanged?.Invoke();
        }

        public event Action OnRulesChanged;

        public static GameRules Current { get; private set; }
        private void Awake() { Current = this; }

        private void OnValidate()
        {
            if (Array.IndexOf(UnitCapOptions, unitCap) < 0) unitCap = DefaultUnitCap;
        }

        /// <summary>Set batas populasi dari menu / skenario (nilai bebas, tidak harus salah satu UnitCapOptions).</summary>
        public void ForceUnitCap(int value)
        {
            value = Mathf.Max(1, value);
            if (value == unitCap) return;
            unitCap = value;
            OnRulesChanged?.Invoke();
        }

        // ---------------- Faksi ----------------

        public bool FactionsLocked { get; private set; }

        public FactionDefinition GetFaction(int owner)
        {
            return playerFactions != null && owner >= 0 && owner < playerFactions.Count ? playerFactions[owner] : null;
        }

        /// <summary>Pilih faksi pemain (SATU faksi per pemain). Ditolak kalau faksi sudah dikunci (LockFactions, mis. saat permainan dimulai).</summary>
        public bool SetFaction(int owner, FactionDefinition faction)
        {
            if (FactionsLocked || owner < 0) return false;
            while (playerFactions.Count <= owner) playerFactions.Add(null);
            playerFactions[owner] = faction;
            OnRulesChanged?.Invoke();
            return true;
        }

        /// <summary>Kunci pilihan faksi semua pemain (panggil saat permainan dimulai).</summary>
        public void LockFactions() => FactionsLocked = true;

        /// <summary>Unit yang boleh diproduksi pemain ini, opsional per bangunan produsen & per grup (untuk panel produksi).</summary>
        public List<UnitDefinition> GetProducibleUnits(int owner, string producerBuildingId = null, UnitGroup? group = null)
        {
            return database != null ? database.GetProducibleUnits(GetFaction(owner), producerBuildingId, group) : new List<UnitDefinition>();
        }

        /// <summary>Boleh memproduksi unit tipe ini sekarang? Cek roster faksi, syarat bangunan produsen, dan batas unit.</summary>
        public bool CanProduceUnitType(int owner, UnitDefinition unit, string producerBuildingId = null)
        {
            if (unit == null) return false;
            FactionDefinition faction = GetFaction(owner);
            if (faction != null && !faction.HasUnit(unit)) return false;
            if (IsUniqueLocked(owner, unit)) return false;
            if (!string.IsNullOrEmpty(producerBuildingId) && (database == null || !database.CanBuildUnitAt(unit, producerBuildingId))) return false;
            return CanProduceUnit(owner);
        }

        /// <summary>Unit unik sedang diproduksi di salah satu bangunan pemain (slot produksi aktif)?</summary>
        public bool IsUniqueInProduction(int owner, UnitDefinition unit)
        {
            if (unit == null || !unit.uniqueUnit) return false;
            foreach (ProductionQueue q in UnityEngine.Object.FindObjectsByType<ProductionQueue>())
                if (q != null && q.Building != null && q.Building.owner == owner && q.Current == unit) return true;
            return false;
        }

        // ---------------- Rumus batas ----------------

        public static int GetFactoryLimit(int townCenters) => townCenters <= 0 ? 1 : townCenters + townCenters / 4;

        public static int GetMegaBuildingLimit(int townCenters) => townCenters < 4 ? 1 : 2 + (townCenters - 4) / 2;

        // ---------------- Penghitung ----------------

        public int CountUnits(int owner)
        {
            int n = 0;
            if (mapLoader == null) return 0;
            foreach (UnitView u in mapLoader.GetAllUnits())
                if (u != null && u.owner == owner && u.currentHp > 0) n++;
            return n;
        }

        public int CountTownCenters(int owner) => CountBuildings(owner, b => b.IsTownCenter, completedOnly: true); // TC yang masih dibangun belum menambah batas

        /// <summary>Pabrik: building ber-targetClass Building yang countsTowardBuildingLimit (TC & MegaBuilding tidak ikut).</summary>
        public int CountFactories(int owner) => CountBuildings(owner, b => b.targetClass == TargetClass.Building && b.countsTowardBuildingLimit);

        public int CountMegaBuildings(int owner) => CountBuildings(owner, b => b.targetClass == TargetClass.MegaBuilding);

        private int CountBuildings(int owner, Func<BuildingDefinition, bool> predicate, bool completedOnly = false)
        {
            int n = 0;
            if (mapLoader == null) return 0;
            foreach (BuildingView b in mapLoader.GetAllBuildings())
            {
                if (b == null || b.owner != owner || b.currentHp <= 0 || b.Definition == null) continue;
                if (completedOnly && b.IsUnderConstruction) continue;
                if (predicate(b.Definition)) n++;
            }
            return n;
        }

        // ---------------- Pengecekan untuk sistem produksi nanti ----------------

        public bool CanProduceUnit(int owner) => CountUnits(owner) < unitCap;

        // ---------------- Mode Generals ----------------

        /// <summary>Tipe sama berdasarkan id (unit skenario memakai salinan definisi bila stat-nya ditimpa, jadi referensi bisa berbeda).</summary>
        private static bool SameType(UnitDefinition a, UnitDefinition b) => a == b || (a != null && b != null && a.id == b.id);

        /// <summary>Unit ini adalah general faksi pemain (hanya bermakna di mode Generals).</summary>
        public static bool IsGeneralOf(FactionDefinition faction, UnitDefinition unit) => faction != null && unit != null && SameType(faction.generalUnit, unit);

        /// <summary>Pemain punya general yang masih hidup (di map atau di dalam bangunan)?</summary>
        public bool HasLivingGeneral(int owner)
        {
            FactionDefinition f = GetFaction(owner);
            if (f == null || f.generalUnit == null || mapLoader == null) return false;
            foreach (UnitView u in mapLoader.GetAllUnits())
                if (u != null && u.owner == owner && u.currentHp > 0 && SameType(u.Definition, f.generalUnit)) return true;
            return false;
        }

        /// <summary>Unit bertag Unique unit tidak bisa diproduksi/di-deliver lagi selama pemain masih punya satu yang hidup (di map atau di dalam bangunan).</summary>
        public bool IsUniqueLocked(int owner, UnitDefinition unit)
        {
            if (unit == null || !unit.uniqueUnit || mapLoader == null) return false;
            foreach (UnitView u in mapLoader.GetAllUnits())
                if (u != null && u.owner == owner && u.currentHp > 0 && SameType(u.Definition, unit)) return true;
            return false;
        }


        public bool CanBuild(int owner, BuildingDefinition def, out string reason)
        {
            reason = null;
            if (def == null) return false;

            if (ScenarioRules.ConstructionDisabled)
            {
                reason = ScenarioRules.ConstructionDisabledReason;
                return false;
            }

            FactionDefinition faction = GetFaction(owner);
            if (faction != null && !faction.HasBuilding(def))
            {
                reason = "This building does not belong to your faction";
                return false;
            }

            if (def.requiredTechnologies != null && ResearchManager.Instance != null)
                foreach (TechnologyDefinition t in def.requiredTechnologies)
                    if (t != null && !ResearchManager.Instance.Has(owner, t)) { reason = "Requires technology: " + t.GetDisplayName(); return false; }

            int tc = CountTownCenters(owner);
            if (def.targetClass == TargetClass.MegaBuilding && CountMegaBuildings(owner) >= GetMegaBuildingLimit(tc))
            {
                reason = "Mega building limit reached";
                return false;
            }
            if (def.targetClass == TargetClass.Building && def.countsTowardBuildingLimit && CountFactories(owner) >= GetFactoryLimit(tc))
            {
                reason = "Building limit reached";
                return false;
            }
            return true;
        }
    }
}