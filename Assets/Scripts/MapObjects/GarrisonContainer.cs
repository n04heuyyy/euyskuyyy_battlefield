// GarrisonContainer.cs
// Letakkan di: Assets/Scripts/Map/GarrisonContainer.cs (folder mana pun di luar "Editor")
//
// Isi sebuah unit pembawa / building: daftar BERURUT unit yang ada di dalamnya. Dibuat otomatis
// lewat GarrisonContainer.GetOrCreate(gameObject) - tidak perlu dipasang manual di prefab.
// Urutan penting: kalau pembawa hancur, HANYA unit urutan pertama yang selamat (muncul di sel
// pembawa, tapi tidak bisa bergerak/menyerang sampai giliran pemiliknya berikutnya); sisanya mati.
// Unit di dalam: GameObject nonaktif, dihapus dari registry sel (tidak bisa diklik/diserang).

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Map
{
    public class GarrisonContainer : MonoBehaviour
    {
        private readonly List<UnitView> _contents = new List<UnitView>();
        public IReadOnlyList<UnitView> Contents => _contents;
        public event Action OnChanged;

        private void Notify()
        {
            CacheCarrier();
            if (_unitCarrier != null) _unitCarrier.RefreshSprite();
            else if (_buildingCarrier != null) _buildingCarrier.RefreshSprite();
            OnChanged?.Invoke();
        }

        private UnitView _unitCarrier;
        private BuildingView _buildingCarrier;

        public static GarrisonContainer GetOrCreate(GameObject go)
        {
            if (go == null) return null;
            var c = go.GetComponent<GarrisonContainer>();
            if (c == null) c = go.AddComponent<GarrisonContainer>();
            c.CacheCarrier();
            return c;
        }

        private void CacheCarrier()
        {
            if (_unitCarrier == null) _unitCarrier = GetComponent<UnitView>();
            if (_buildingCarrier == null) _buildingCarrier = GetComponent<BuildingView>();
        }

        public int Capacity
        {
            get
            {
                CacheCarrier();
                if (_unitCarrier != null) return _unitCarrier.Definition != null ? _unitCarrier.Definition.garrisonCapacity : 0;
                if (_buildingCarrier != null) return _buildingCarrier.Definition != null ? _buildingCarrier.Definition.garrisonCapacity : 0;
                return 0;
            }
        }

        public int Owner
        {
            get
            {
                CacheCarrier();
                return _unitCarrier != null ? _unitCarrier.owner : _buildingCarrier != null ? _buildingCarrier.owner : -1;
            }
        }

        public Vector2Int Cell
        {
            get
            {
                CacheCarrier();
                if (_unitCarrier != null) return new Vector2Int(_unitCarrier.gridX, _unitCarrier.gridY);
                if (_buildingCarrier != null) return new Vector2Int(_buildingCarrier.gridX, _buildingCarrier.gridY);
                return Vector2Int.zero;
            }
        }

        private static bool IsTruck(UnitView u) => u != null && u.Definition != null && u.Definition.supplyTurns > 0;

        /// <summary>Jumlah supply truck di dalam (tidak dihitung terhadap kapasitas).</summary>
        public int SupplyCount { get { int n = 0; foreach (UnitView u in _contents) if (u != null && u.supplyLoaded) n++; return n; } }

        /// <summary>Diisi GameSaveSystem saat memuat save: id supply truck yang masuk lewat jalur supply (tidak memakai kapasitas).</summary>
        public static readonly HashSet<string> SupplyIdsOnLoad = new HashSet<string>();

        /// <summary>Semua isi (termasuk supply truck) memakai kapasitas: unit lain tidak bisa mengisi slot yang dipakai truk. Truk hanya boleh masuk
        /// ke bangunan penuh lewat SupplyBypass (dipakai habis di akhir giliran).</summary>
        public bool IsFull => _contents.Count >= Capacity;

        /// <summary>Penuh oleh selain supply truck yang masuk lewat jalur supply: inilah yang menghentikan produksi / riset.</summary>
        public bool IsFullOfOthers => _contents.Count - SupplyCount >= Capacity;

        // Bangunan ini sedang memproduksi/meriset sesuatu yang bisa dipercepat -> supply truck boleh masuk tanpa aturan garnisun.
        private bool SupplyBypass(UnitView cargo)
        {
            CacheCarrier();
            if (_buildingCarrier == null || !IsTruck(cargo)) return false;
            ProductionQueue q = GetComponent<ProductionQueue>();
            bool ok = q != null && q.CanBeBoosted;
            if (!ok) LogSupplyReason(q);
            return ok;
        }

        private static string s_lastSupplyLog;
        private void LogSupplyReason(ProductionQueue q)
        {
            string why = q == null ? "tidak ada ProductionQueue (belum pernah memproduksi/meriset)"
                : !q.HasCurrent ? "tidak sedang memproduksi / meriset"
                : q.CurrentTech != null ? "sedang meriset teknologi industri"
                : q.Current != null && q.Current.supplyTurns > 0 ? "sedang memproduksi supply truck"
                : "bangunan belum selesai / rusak";
            string msg = "[Supply] " + name + ": truk tidak bisa dipakai di sini - " + why;
            if (msg == s_lastSupplyLog) return;
            s_lastSupplyLog = msg;
            Debug.Log(msg);
        }

        /// <summary>Dipanggil TurnManager di AKHIR giliran pemilik: supply truck mempercepat produksi/riset lalu hilang (yang tak terpakai tetap di dalam).</summary>
        public void ApplySupplyTrucks()
        {
            CacheCarrier();
            if (_buildingCarrier == null || _contents.Count == 0) return;
            ProductionQueue q = GetComponent<ProductionQueue>();
            if (q == null || !q.CanBeBoosted) return;
            List<UnitView> trucks = _contents.FindAll(u => u != null && u.supplyLoaded);
            if (trucks.Count == 0) return;
            trucks.Sort((a, b) => b.Definition.supplyTurns.CompareTo(a.Definition.supplyTurns)); // terbesar dulu
            bool changed = false, appliedAny = false;
            foreach (UnitView t in trucks)
            {
                if (!q.TryBoost(t.Definition.supplyTurns))
                {
                    Debug.Log($"[Supply] {name}: truk tidak terpakai - sisa giliran {q.TurnsRemaining} <= pengurang truk {t.Definition.supplyTurns} (garrison penuh: {IsFull})");
                    continue; // sisa giliran terlalu kecil: truk ini tidak dipakai
                }
                _contents.Remove(t);
                DestroyDeep(t);
                changed = true;
                appliedAny = true;
            }
            // Garrison penuh = hitung mundur alami giliran berhenti; truk yang terpakai tetap harus ditambah pengurangan alami 1 giliran.
            if (appliedAny && q.IsBlocked) q.TryBoost(1);
            if (changed) Notify();
        }

        /// <summary>Unit di MAP boleh masuk? (unit yang sudah di dalam wadah lain dipindah lewat TryTransfer / CanReceive.)</summary>
        public bool CanLoad(UnitView cargo, out string reason)
        {
            reason = null;
            if (cargo != null && cargo.IsGarrisoned) { reason = "Unit sudah berada di dalam."; return false; }
            return CanReceive(cargo, out reason);
        }

        /// <summary>Wadah ini boleh menerima unit ini (dari map ATAU dari wadah lain)? Cek pemilik, kapasitas, kelayakan diangkut, dan siklus.</summary>
        public bool CanReceive(UnitView cargo, out string reason)
        {
            reason = null;
            CacheCarrier();
            if (cargo == null) { reason = "Unit tidak valid."; return false; }
            if (_buildingCarrier != null && _buildingCarrier.IsUnderConstruction) { reason = "Bangunan masih dibangun."; return false; }
            if (cargo.owner != Owner) { reason = "Hanya unit sendiri yang bisa masuk."; return false; }
            if (_unitCarrier == cargo) { reason = "Tidak bisa masuk ke diri sendiri."; return false; }
            if (_contents.Contains(cargo)) { reason = "Unit sudah ada di sini."; return false; }
            bool bypass = SupplyBypass(cargo);
            if (IsFull && !bypass) { reason = "Penuh."; return false; }
            CargoRule rule = _unitCarrier != null && _unitCarrier.Definition != null ? _unitCarrier.Definition.cargoRule
                           : _buildingCarrier != null && _buildingCarrier.Definition != null ? _buildingCarrier.Definition.cargoRule : CargoRule.AllGroundUnits;
            if (!bypass && !CargoRules.Allows(rule, cargo.Definition))
            { reason = "Jenis unit ini tidak bisa masuk: " + CargoRules.Describe(rule) + "."; return false; }

            // Cegah siklus: wadah ini tidak boleh berada di dalam unit yang dimasukkan.
            UnitView walker = _unitCarrier;
            int guard = 0;
            while (walker != null && guard++ < 32)
            {
                if (walker == cargo) { reason = "Tidak bisa masuk ke unit di dalamnya."; return false; }
                walker = walker.Carrier != null ? walker.Carrier.GetComponent<UnitView>() : null;
            }
            return true;
        }

        /// <summary>Pindahkan unit dari wadah ini ke wadah lain (mis. dari truk ke TC, atau ke unit lain yang berkapasitas).</summary>
        public bool TryTransfer(UnitView cargo, GarrisonContainer target)
        {
            if (cargo == null || target == null || target == this || !_contents.Contains(cargo)) return false;
            if (!target.CanReceive(cargo, out _)) return false;

            _contents.Remove(cargo);
            cargo.Carrier = null;
            Notify();

            BuildingView host = target.GetComponent<BuildingView>();
            if (host != null && host.IsSweepOutActive) { DestroyDeep(cargo); return true; }
            target.AddInternal(cargo);
            return true;
        }

        /// <summary>Wadah milik pembawa ini kalau pembawa itu sendiri sedang berada di dalam wadah lain (null kalau tidak).</summary>
        public GarrisonContainer ParentContainer
        {
            get
            {
                CacheCarrier();
                return _unitCarrier != null && _unitCarrier.IsGarrisoned ? _unitCarrier.Carrier : null;
            }
        }

        /// <summary>Unit pembawa (null kalau pembawanya building).</summary>
        public UnitView HostUnit { get { CacheCarrier(); return _unitCarrier; } }
        /// <summary>Building pembawa (null kalau pembawanya unit).</summary>
        public BuildingView HostBuilding { get { CacheCarrier(); return _buildingCarrier; } }

        /// <summary>Sprite pembawa (unit / building) untuk ikon di UI.</summary>
        public Sprite GetHostSprite()
        {
            CacheCarrier();
            if (_unitCarrier != null && _unitCarrier.Definition != null) return _unitCarrier.Definition.GetSpriteForOwner(_unitCarrier.owner);
            if (_buildingCarrier != null && _buildingCarrier.Definition != null) return _buildingCarrier.Definition.GetSpriteForOwner(_buildingCarrier.owner);
            return null;
        }

        /// <summary>Masukkan unit dari map ke dalam (unit disembunyikan, dicabut dari registry sel).</summary>
        public bool TryLoad(UnitView cargo)
        {
            if (!CanLoad(cargo, out _)) return false;
            GridMapLoader loader = GridMapLoader.Current;
            if (loader != null) loader.RemoveUnit(cargo, new Vector2Int(cargo.gridX, cargo.gridY));

            // Sweep out aktif pada bangunan ini: unit yang masuk langsung terbunuh.
            BuildingView host = GetComponent<BuildingView>();
            if (host != null && host.IsSweepOutActive) { DestroyDeep(cargo); return true; }

            AddInternal(cargo);
            return true;
        }

        /// <summary>Dipakai saat spawn (produksi / garrison awal dari JSON): unit sudah ada, belum terdaftar di sel.</summary>
        public bool AddInitial(UnitView cargo)
        {
            if (cargo == null || _contents.Contains(cargo)) return false;
            if (IsFull && !SupplyBypass(cargo) && !(IsTruck(cargo) && SupplyIdsOnLoad.Contains(cargo.unitId))) return false;
            AddInternal(cargo);
            return true;
        }

        private void AddInternal(UnitView cargo)
        {
            CacheCarrier();
            Vector2Int cell = Cell;
            cargo.gridX = cell.x;
            cargo.gridY = cell.y;
            // Setiap supply truck di dalam BANGUNAN = truk supply (baik masuk dari luar maupun baru jadi di sini): dipakai begitu ada produksi / riset.
            cargo.supplyLoaded = _buildingCarrier != null && IsTruck(cargo);
            cargo.SetGarrisoned(true);
            cargo.Carrier = this;
            cargo.transform.position = transform.position;
            _contents.Add(cargo);
            Notify();
        }

        /// <summary>Keluarkan unit ke sel kosong di map. Pemanggil bertanggung jawab memvalidasi selnya.</summary>
        public bool TryEject(UnitView cargo, Vector2Int cell)
        {
            if (cargo == null || !_contents.Remove(cargo)) return false;
            cargo.supplyLoaded = false;
            cargo.Carrier = null;
            GridMapLoader loader = GridMapLoader.Current;
            cargo.gridX = cell.x;
            cargo.gridY = cell.y;
            if (loader != null)
            {
                cargo.transform.position = loader.GetWorldPosition(cell.x, cell.y, loader.CurrentMapData.mapHeight);
                loader.RegisterUnit(cargo, cell);
            }
            cargo.SetGarrisoned(false);
            Notify();
            return true;
        }

        /// <summary>Unit di dalam boleh menyerang dari dalam (flag allowAttackFromInside milik pembawa).</summary>
        public bool AllowsAttackFromInside
        {
            get
            {
                CacheCarrier();
                if (_unitCarrier != null && _unitCarrier.Definition != null) return _unitCarrier.Definition.allowAttackFromInside && _unitCarrier.Definition.garrisonCapacity > 0;
                if (_buildingCarrier != null && _buildingCarrier.Definition != null) return _buildingCarrier.Definition.allowAttackFromInside && _buildingCarrier.Definition.garrisonCapacity > 0;
                return false;
            }
        }

        /// <summary>
        /// Keluarkan unit untuk BERJALAN keluar: unit diaktifkan lagi di posisi pembawa (BELUM terdaftar di registry
        /// sel - pemanggil yang mendaftarkannya di sel tujuan, mis. lewat GridMapLoader.SetUnitCell).
        /// </summary>
        public bool ReleaseForMove(UnitView cargo)
        {
            if (cargo == null || !_contents.Remove(cargo)) return false;
            cargo.Carrier = null;
            cargo.transform.position = transform.position;
            cargo.SetGarrisoned(false);
            Notify();
            return true;
        }

        // Isi mengikuti pembawa yang bergerak; unit mati / sudah hancur dibuang dari daftar.
        private void LateUpdate()
        {
            if (_contents.Count == 0) return;
            bool changed = _contents.RemoveAll(u => u == null || u.currentHp <= 0) > 0;
            Vector2Int cell = Cell;
            foreach (UnitView u in _contents)
            {
                u.gridX = cell.x;
                u.gridY = cell.y;
                u.transform.position = transform.position + (u.IsPeeking ? u.PeekOffset : Vector3.zero);
            }
            if (changed) Notify();
        }

        /// <summary>Tukar posisi dua unit (reorder lewat UI): hanya kedua unit itu yang bertukar tempat. toIndex di-clamp ke isi.</summary>
        public void Move(int fromIndex, int toIndex)
        {
            if (fromIndex < 0 || fromIndex >= _contents.Count) return;
            toIndex = Mathf.Clamp(toIndex, 0, _contents.Count - 1);
            if (fromIndex == toIndex) return;
            UnitView tmp = _contents[fromIndex];
            _contents[fromIndex] = _contents[toIndex];
            _contents[toIndex] = tmp;
            Notify();
        }

        /// <summary>
        /// Dipanggil UnitView/BuildingView saat pembawa hancur. Unit pertama selamat di sel pembawa
        /// (terkunci sampai giliran pemiliknya), sisanya (beserta muatan mereka) dimusnahkan.
        /// </summary>
        public void ReleaseOnCarrierDeath(Vector2Int cell)
        {
            if (_contents.Count == 0) return;
            UnitView survivor = _contents[0];
            for (int i = 1; i < _contents.Count; i++) DestroyDeep(_contents[i]);
            _contents.Clear();
            survivor.Carrier = null;

            GridMapLoader loader = GridMapLoader.Current;
            survivor.gridX = cell.x;
            survivor.gridY = cell.y;
            if (loader != null)
            {
                survivor.transform.position = loader.GetWorldPosition(cell.x, cell.y, loader.CurrentMapData.mapHeight);
                loader.RegisterUnit(survivor, cell);
            }
            survivor.SetGarrisoned(false);
            survivor.hasMovedThisTurn = true; // tidak bisa dipakai selama efek Disabled (1 giliran pemiliknya)
            survivor.actionsRemaining = 0;
            survivor.ApplyStatusEffect(StatusEffectData.CreateDisabled(1));
            Notify();
        }

        /// <summary>Cabut unit dari daftar isi tanpa mengeluarkannya ke map (dipakai saat unit di dalam dihapus).</summary>
        public bool RemoveContent(UnitView cargo)
        {
            if (cargo == null || !_contents.Remove(cargo)) return false;
            cargo.Carrier = null;
            Notify();
            return true;
        }

        /// <summary>Bunuh semua isi (beserta muatan di dalamnya) - dipakai efek sweep out.</summary>
        public void KillAllContents()
        {
            if (_contents.Count == 0) return;
            foreach (UnitView u in new List<UnitView>(_contents)) DestroyDeep(u);
            _contents.Clear();
            Notify();
        }

        private static void DestroyDeep(UnitView unit)
        {
            if (unit == null) return;
            var inner = unit.GetComponent<GarrisonContainer>();
            if (inner != null) foreach (UnitView u in inner._contents) DestroyDeep(u);
            Destroy(unit.gameObject);
        }
    }
}