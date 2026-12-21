// ProductionQueue.cs
// Letakkan di: Assets/Scripts/Map/ProductionQueue.cs (folder mana pun di luar "Editor")
//
// Produksi unit sebuah building (dibuat otomatis lewat ProductionQueue.GetOrCreate). Ada 2 kotak:
//   Kotak 1 = yang dikerjakan saat ini (unit ATAU riset, + sisa giliran), Kotak 2 = berikutnya (antri).
//   Riset memakai kotak yang sama: pilih riset di kotak 1 = hanya kotak 1 yang diisi (kotak 2 tidak berubah);
//   pilih di kotak 2 = antri. Unit di kotak 1 mengisi kedua kotak. Satu bangunan mengerjakan satu hal per waktu.
//   - Kotak 1 kosong lalu memilih unit di kotak 1 ATAU kotak 2 -> kedua kotak berisi unit itu.
//   - Kotak 2 sudah terisi -> memilih unit lain hanya mengganti produksi SETELAH yang sekarang selesai.
//   - Setelah unit jadi, ia muncul DI DALAM building (garrison); kotak 2 pindah ke kotak 1 dan
//     terus berulang (kotak 2 tetap sama) sampai diganti / dikosongkan.
//   - Kalau garrison penuh / batas unit tercapai, produksi menunggu (sisa giliran tetap 0).
// Hitungan giliran: berkurang 1 tiap awal giliran PEMILIK building (dipanggil TurnManager).

using System;
using UnityEngine;
using MapTools;

namespace Game.Map
{
    public class ProductionQueue : MonoBehaviour
    {
        public UnitDefinition Current { get; private set; }
        public UnitDefinition Next { get; private set; }
        public TechnologyDefinition CurrentTech { get; private set; }
        public TechnologyDefinition NextTech { get; private set; }
        public int TurnsRemaining { get; private set; }
        public int TurnsTotal { get; private set; }
        public event Action OnChanged;

        private BuildingView _building;
        private static int s_producedCounter;

        public static ProductionQueue GetOrCreate(GameObject go)
        {
            if (go == null) return null;
            var q = go.GetComponent<ProductionQueue>();
            if (q == null) q = go.AddComponent<ProductionQueue>();
            q._building = go.GetComponent<BuildingView>();
            return q;
        }

        public BuildingView Building => _building;

        /// <summary>Bisa dipercepat supply truck: sedang produksi unit (bukan supply truck) atau riset non-industri.</summary>
        public bool CanBeBoosted
        {
            get
            {
                if (_building == null || _building.currentHp <= 0 || _building.IsUnderConstruction) return false;
                if (Current != null) return Current.supplyTurns <= 0;
                if (CurrentTech != null) return !CurrentTech.isIndustryLevel;
                return false;
            }
        }

        /// <summary>Kurangi sisa giliran sebesar turns (dipakai supply truck). Hanya kalau turns &lt; sisa giliran. Mengembalikan true bila terpakai.</summary>
        public bool TryBoost(int turns)
        {
            if (!CanBeBoosted || turns <= 0 || turns >= TurnsRemaining) return false;
            TurnsRemaining -= turns;
            OnChanged?.Invoke();
            return true;
        }

        /// <summary>Kotak 1 terisi (unit atau riset).</summary>
        public bool HasCurrent => Current != null || CurrentTech != null;
        public bool IsResearching => CurrentTech != null;

        /// <summary>Sudah berjalan beberapa giliran (bukan baru mulai) - mengganti kotak 1 perlu konfirmasi.</summary>
        public bool InProgress => HasCurrent && TurnsTotal > 0 && TurnsRemaining < TurnsTotal;

        public bool CanProduce => _building != null && _building.Definition != null && _building.Definition.canProduceUnits && !_building.IsUnderConstruction && !ScenarioRules.ProductionDisabled;
        /// <summary>Pilihan unit boleh disimpan walau bangunan masih dibangun (produksi baru jalan setelah bangunan selesai).</summary>
        public bool CanSelectUnit => _building != null && _building.Definition != null && _building.Definition.canProduceUnits && _building.currentHp > 0 && !ScenarioRules.ProductionDisabled;
        public bool CanQueue => _building != null && _building.currentHp > 0 && !_building.IsUnderConstruction && !ScenarioRules.ProductionDisabled;

        /// <summary>Bisa produksi tapi kotak 1 kosong -> masuk peringatan "bangunan menganggur" saat End Turn.</summary>
        public bool IsIdle => CanProduce && !HasCurrent;

        /// <summary>Produksi unit berhenti: garrison bangunan penuh atau batas unit tercapai (hitungan giliran tidak berjalan).</summary>
        public bool IsBlocked
        {
            get
            {
                if (!HasCurrent || _building == null) return false;
                if (_building.IsUnderConstruction) return true; // pilihan tersimpan, tapi hitung mundur baru mulai setelah bangunan jadi
                GarrisonContainer c = GarrisonContainer.GetOrCreate(gameObject);
                if (c != null && c.IsFullOfOthers) return true; // garrison penuh (supply truck tidak dihitung) menghentikan produksi DAN riset
                if (Current == null) return false;
                if (c != null && c.IsFull && TurnsRemaining <= 1) return true; // slot habis oleh supply truck: unit jadi tapi tertahan menunggu tempat
                // batas populasi: hitung mundur tetap jalan, tetapi tertahan di 1 giliran sampai ada ruang
                return TurnsRemaining <= 1 && GameRules.Current != null && !GameRules.Current.CanProduceUnit(_building.owner);
            }
        }

        /// <summary>Penyebab berhenti: true = garrison penuh, false = batas unit.</summary>
        public bool BlockedByFullGarrison
        {
            get { GarrisonContainer c = GarrisonContainer.GetOrCreate(gameObject); return c != null && c.IsFull; }
        }

        /// <summary>Status "produksi berhenti" untuk UI: unit sedang diproduksi dan slot garrison penuh (termasuk yang dipakai supply truck).</summary>
        public bool ShowsStopped
        {
            get
            {
                if (_building != null && _building.IsUnderConstruction) return false;
                if (IsBlocked) return true;
                if (!HasCurrent || Current == null || _building == null) return false;
                GarrisonContainer c = GarrisonContainer.GetOrCreate(gameObject);
                return c != null && c.IsFull;
            }
        }

        private void SetCurrentUnit(UnitDefinition unit)
        {
            Current = unit;
            CurrentTech = null;
            TurnsTotal = TurnsRemaining = Mathf.Max(1, unit.productionTurns);
        }

        private void SetCurrentTech(TechnologyDefinition tech)
        {
            CurrentTech = tech;
            Current = null;
            TurnsTotal = TurnsRemaining = Mathf.Max(1, tech.researchTurns);
        }

        /// <summary>Pilih unit. Kotak 1 (slot 0): kedua kotak jadi unit itu. Kotak 2 (slot 1): antri (kalau kotak 1 kosong, jadi kotak 1 juga).</summary>
        public void Select(int slot, UnitDefinition unit)
        {
            if (!CanSelectUnit || unit == null) return;
            if (_building != null && !ResearchManager.IsUnitUnlocked(unit, _building.owner)) return; // syarat teknologi belum terpenuhi
            if (_building != null && GameRules.Current != null && (GameRules.Current.IsUniqueLocked(_building.owner, unit) || GameRules.Current.IsUniqueInProduction(_building.owner, unit))) return; // Unique unit: maks 1

            if (!HasCurrent || slot == 0)
            {
                SetCurrentUnit(unit);
                Next = unit;
                NextTech = null;
            }
            else
            {
                Next = unit;
                NextTech = null;
            }
            OnChanged?.Invoke();
        }

        /// <summary>Pilih riset. Kotak 1: hanya kotak 1 yang diisi (kotak 2 tetap). Kotak 2: antri setelah kotak 1.</summary>
        public void SelectTech(int slot, TechnologyDefinition tech)
        {
            if (!CanQueue || tech == null) return;
            if (!HasCurrent || slot == 0)
            {
                SetCurrentTech(tech);
                Next = null;      // riset di kotak 1: kotak 2 dikosongkan
                NextTech = null;
            }
            else
            {
                NextTech = tech;
                Next = null;
            }
            OnChanged?.Invoke();
        }

        /// <summary>Upgrade teknologi: unit yang sedang diproduksi/antri ikut berubah, sisa giliran TIDAK berubah.</summary>
        public void ApplyUpgrade(UnitDefinition from, UnitDefinition to)
        {
            if (from == null || to == null) return;
            bool changed = false;
            if (Current == from) { Current = to; changed = true; }
            if (Next == from) { Next = to; changed = true; }
            if (changed) OnChanged?.Invoke();
        }

        /// <summary>Pulihkan state dari save (hanya unit; riset belum disimpan).</summary>
        public void Restore(UnitDefinition current, UnitDefinition next, int turnsRemaining)
        {
            Current = current;
            CurrentTech = null;
            Next = next;
            NextTech = null;
            TurnsRemaining = turnsRemaining;
            TurnsTotal = current != null ? Mathf.Max(1, current.productionTurns) : 0;
            OnChanged?.Invoke();
        }

        /// <summary>Pulihkan penuh dari save: unit/riset kotak 1 & 2, sisa dan total giliran.</summary>
        public void RestoreFull(UnitDefinition current, UnitDefinition next, TechnologyDefinition currentTech, TechnologyDefinition nextTech, int turnsRemaining, int turnsTotal)
        {
            Current = currentTech != null ? null : current;
            CurrentTech = currentTech;
            Next = nextTech != null ? null : next;
            NextTech = nextTech;
            TurnsRemaining = turnsRemaining;
            int def = Current != null ? Current.productionTurns : (CurrentTech != null ? CurrentTech.researchTurns : 0);
            TurnsTotal = HasCurrent ? Mathf.Max(1, turnsTotal > 0 ? turnsTotal : def) : 0;
            OnChanged?.Invoke();
        }

        /// <summary>Sabotase: progres kotak 1 (unit atau riset) kembali ke awal; antrian tidak berubah.</summary>
        public void ResetProgress()
        {
            if (!HasCurrent) return;
            TurnsRemaining = TurnsTotal;
            OnChanged?.Invoke();
        }

        /// <summary>Unit unik (1 per pemain) sudah ada: hentikan produksi / antrian unit itu di sini.</summary>
        public void StopIfUniqueLocked()
        {
            GameRules gr = GameRules.Current;
            if (gr == null || _building == null) return;
            bool changed = false;
            if (Next != null && gr.IsUniqueLocked(_building.owner, Next)) { Next = null; changed = true; }
            if (Current != null && gr.IsUniqueLocked(_building.owner, Current))
            {
                Current = null; TurnsRemaining = TurnsTotal = 0; changed = true;
                if (Next != null) { UnitDefinition n = Next; SetCurrentUnit(n); Next = n; }
                else if (NextTech != null) { TechnologyDefinition t = NextTech; NextTech = null; SetCurrentTech(t); }
            }
            if (changed) OnChanged?.Invoke();
        }

        private static void StopUniqueEverywhere()
        {
            foreach (ProductionQueue q in FindObjectsByType<ProductionQueue>()) if (q != null) q.StopIfUniqueLocked();
        }

        public void ClearAll()
        {
            Current = null;
            Next = null;
            CurrentTech = null;
            NextTech = null;
            TurnsRemaining = 0;
            TurnsTotal = 0;
            OnChanged?.Invoke();
        }

        // Kotak 1 selesai: kotak 2 naik (unit di kotak 2 tetap di sana = berulang; riset antri hanya sekali).
        private void Advance()
        {
            Current = null;
            CurrentTech = null;
            if (Next != null) { UnitDefinition n = Next; SetCurrentUnit(n); Next = n; NextTech = null; } // unit naik ke kotak 1 -> kotak 2 ikut terisi
            else if (NextTech != null) { TechnologyDefinition t = NextTech; NextTech = null; SetCurrentTech(t); }
            else TurnsRemaining = TurnsTotal = 0;
        }

        /// <summary>Dipanggil TurnManager di awal giliran pemilik building.</summary>
        public void OnOwnerTurnStart()
        {
            if (!HasCurrent || _building == null) return;
            StopIfUniqueLocked();
            if (!HasCurrent) return;

            if (CurrentTech != null)
            {
                if (IsBlocked) { OnChanged?.Invoke(); return; } // garrison penuh: riset berhenti juga
                if (TurnsRemaining > 0) TurnsRemaining--;
                if (TurnsRemaining > 0) { OnChanged?.Invoke(); return; }

                TechnologyDefinition done = CurrentTech;
                Advance();
                OnChanged?.Invoke();
                if (ResearchManager.Instance != null) ResearchManager.Instance.CompleteResearch(_building.owner, done, _building);
                return;
            }

            if (IsBlocked) { OnChanged?.Invoke(); return; } // garrison penuh / batas unit (tertahan di 1): produksi berhenti
            if (GameRules.Current != null && !GameRules.Current.CanProduceUnit(_building.owner))
            {
                // batas populasi tercapai: hitung mundur lanjut tapi tidak turun di bawah 1
                if (TurnsRemaining > 1) TurnsRemaining--;
                OnChanged?.Invoke();
                return;
            }

            if (TurnsRemaining > 0) TurnsRemaining--;
            if (TurnsRemaining > 0) { OnChanged?.Invoke(); return; }

            if (!TryDeliver(Current))
            {
                OnChanged?.Invoke(); // menunggu tempat
                return;
            }

            Advance();
            StopUniqueEverywhere(); // unit unik baru jadi: semua produksi unit itu berhenti
            OnChanged?.Invoke();
        }

        private bool TryDeliver(UnitDefinition def)
        {
            GarrisonContainer container = GarrisonContainer.GetOrCreate(gameObject);
            if (container == null || container.IsFull) return false;
            if (GameRules.Current != null && !GameRules.Current.CanProduceUnit(_building.owner)) return false;
            if (GameRules.Current != null && GameRules.Current.IsUniqueLocked(_building.owner, def)) return false; // unit unik sudah ada

            GridMapLoader loader = GridMapLoader.Current;
            if (loader == null) return false;

            s_producedCounter++;
            var placement = new UnitPlacement
            {
                id = $"prod_{System.Guid.NewGuid().ToString("N").Substring(0, 8)}",
                type = def.id,
                owner = _building.owner,
                x = _building.gridX,
                y = _building.gridY,
            };
            UnitView unit = loader.SpawnUnitHidden(placement, def);
            if (unit == null) return false;

            container.AddInitial(unit);
            if (WaypointController.Current != null) WaypointController.Current.OnUnitProduced(_building, unit); // ikut waypoint bangunan
            unit.SetPeek(true); // langsung tampil di depan bangunan & bisa dipakai saat itu juga; disembunyikan lagi setelah seleksi berganti
            return true;
        }
    }
}