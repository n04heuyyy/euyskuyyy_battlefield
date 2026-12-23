// TurnManager.cs
// Letakkan di: Assets/Scripts/Map/TurnManager.cs (folder mana pun di luar "Editor")
//
// Pengelola giliran paling minimal: memanggil ResetTurnState() ke semua unit milik pemain yang
// baru mulai giliran, dan memberi tahu UnitInteractionController siapa yang aktif sekarang.
// BELUM ada UI - sudah disediakan hotkey keyboard (default Enter) untuk EndTurn() supaya bisa
// langsung dites hotseat (kedua pemain dikendalikan manusia bergantian) tanpa perlu bikin
// tombol UI dulu. Panggil EndTurn() dari tombol UI kalau sudah dibuat nanti.

using UnityEngine;
using UnityEngine.InputSystem;
using MapTools;

namespace Game.Map
{
    public class TurnManager : MonoBehaviour
    {
        [SerializeField] private GridMapLoader mapLoader;
        public UnitInteractionController interactionController;
        public int playerCount = 2;

        [System.Serializable]
        public struct StartFocusOverride
        {
            public int owner;
            [Tooltip("Sel data (x,y) yang dipusatkan kamera untuk pemain ini.")]
            public Vector2Int cell;
        }

        [Header("Kamera awal")]
        [Tooltip("Kamera (CameraController). Kosong = dicari otomatis.")]
        public CameraController cameraController;
        [Tooltip("Kamera dipusatkan ke titik awal pemain saat game mulai dan tiap giliran berganti (hotseat).")]
        [SerializeField] private bool focusCameraOnTurnStart = true;
        [Tooltip("Default: TC pertama milik pemain (lalu bangunan pertama, lalu unit pertama). Isi daftar ini untuk menentukan sendiri titik awal pemain tertentu (map tanpa TC / banyak TC).")]
        [SerializeField] private System.Collections.Generic.List<StartFocusOverride> startFocusOverrides = new System.Collections.Generic.List<StartFocusOverride>();

        private readonly System.Collections.Generic.Dictionary<int, Vector2Int> _startCells = new System.Collections.Generic.Dictionary<int, Vector2Int>();
        private bool _startInit;
        private bool _botKick;

        private bool TryComputeStartCell(int owner, out Vector2Int cell)
        {
            foreach (var o in startFocusOverrides) if (o.owner == owner) { cell = o.cell; return true; }
            BuildingView firstB = null;
            foreach (BuildingView b in mapLoader.GetAllBuildings())
            {
                if (b == null || b.owner != owner || b.currentHp <= 0 || b.Definition == null || b.Definition.isMine) continue;
                if (b.Definition.IsTownCenter) { cell = new Vector2Int(b.gridX, b.gridY); return true; }
                if (firstB == null) firstB = b;
            }
            if (firstB != null) { cell = new Vector2Int(firstB.gridX, firstB.gridY); return true; }
            foreach (UnitView u in mapLoader.GetAllUnits())
                if (u != null && u.owner == owner && u.currentHp > 0) { cell = new Vector2Int(u.gridX, u.gridY); return true; }
            cell = default;
            return false;
        }

        private void InitStartPoints()
        {
            _startInit = true;
            _startCells.Clear();
            for (int o = 0; o < Mathf.Max(1, playerCount); o++)
                if (TryComputeStartCell(o, out Vector2Int c)) _startCells[o] = c;
            FocusOnOwnerStart(_activeOwner);
        }

        private void FocusOnOwnerStart(int owner)
        {
            if (!focusCameraOnTurnStart || mapLoader == null || mapLoader.CurrentMapData == null) return;
            if (BotController.AllPlayersBots) return; // bot lawan bot: kamera tidak berpindah tiap giliran
            if (cameraController == null) cameraController = SceneRefs.CameraCtrl;
            if (cameraController == null) return;
            if (!_startCells.TryGetValue(owner, out Vector2Int c)) return;
            cameraController.FocusOn(mapLoader.GetWorldPosition(c.x, c.y, mapLoader.CurrentMapData.mapHeight));
        }

        [Header("Hotkey (testing hotseat, sebelum ada UI)")]
        public bool enableEndTurnHotkey = true;
        [SerializeField] private Key endTurnKey = Key.Enter;

        private readonly System.Collections.Generic.HashSet<int> _eliminated = new System.Collections.Generic.HashSet<int>();
        private float _nextWinCheck;
        public bool IsEliminated(int owner) => _eliminated.Contains(owner);

        private int _activeOwner = 0;
        public int ActiveOwner => _activeOwner;

        private int _turnNumber = 1;
        /// <summary>Nomor putaran (naik 1 setiap semua pemain sudah giliran, yaitu saat giliran kembali ke pemain pertama).</summary>
        public int TurnNumber => _turnNumber;

        public void RestoreState(int activeOwner, int turnNumber)
        {
            _activeOwner = Mathf.Clamp(activeOwner, 0, Mathf.Max(0, playerCount - 1));
            _turnNumber = Mathf.Max(1, turnNumber);
            if (interactionController != null) interactionController.activeOwner = _activeOwner;
            BotController.Notify(this); // game dimuat tepat di giliran bot
        }

        private void Start()
        {
            if (interactionController != null) interactionController.activeOwner = _activeOwner;
        }

        // Pemain kalah kalau tidak punya unit hidup dan tidak punya bangunan penting (selesai dibangun) yang hidup.
        private bool HasAssets(int owner)
        {
            if (mapLoader == null) return true;
            // Mode Generals: tanpa general yang hidup = langsung kalah.
            if (GameSession.Mode == GameMode.Generals && GameRules.Current != null)
            {
                FactionDefinition f = GameRules.Current.GetFaction(owner);
                if (f != null && f.generalUnit != null && !GameRules.Current.HasLivingGeneral(owner)) return false;
            }
            foreach (UnitView u in mapLoader.GetAllUnits()) if (u != null && u.owner == owner && u.currentHp > 0) return true;
            foreach (BuildingView b in mapLoader.GetAllBuildings())
                if (b != null && b.owner == owner && b.currentHp > 0 && !b.IsUnderConstruction && b.Definition != null && b.Definition.IsSurvivalCritical) return true;
            return false;
        }

        /// <summary>Pemain menyerah: hanya dia yang tersingkir. Kalau yang tersisa tinggal satu regu / pemain, permainan berakhir (dicek CheckElimination).
        /// Mengembalikan true kalau permainan terus berlanjut. Kalau yang menyerah sedang aktif, giliran langsung dilewatkan.</summary>
        public bool Surrender(int owner, out int winnerIfOver)
        {
            winnerIfOver = -1;
            int n = Mathf.Max(1, playerCount);
            _eliminated.Add(owner);
            int aliveCount = 0, last = -1, team = int.MinValue; bool oneTeam = true;
            for (int o = 0; o < n; o++)
            {
                if (_eliminated.Contains(o)) continue;
                aliveCount++; last = o;
                int t = GameSession.TeamOf(o);
                if (team == int.MinValue) team = t; else if (team != t) oneTeam = false;
            }
            if (aliveCount <= 1 || oneTeam) { winnerIfOver = last; return false; }
            if (_activeOwner == owner) EndTurn();
            return true;
        }

        // Unit/bangunan kunci skenario (loseIfDestroyed di map JSON): pemilik terakhir yang diketahui per id, supaya bangunan yang
        // sempat direbut dihitung milik pemilik saat hancur. Kunci: "u:" / "b:" + id penempatan.
        private readonly System.Collections.Generic.Dictionary<string, int> _keyOwners = new System.Collections.Generic.Dictionary<string, int>();

        /// <summary>Kalau unit/bangunan bertanda loseIfDestroyed sudah tidak ada (hancur), pemiliknya langsung tersingkir.</summary>
        private void CheckKeyTargets(int playerTotal)
        {
            if (!ScenarioRules.Active) return;
            var data = mapLoader.CurrentMapData;
            bool hasUnitKeys = data.units != null && data.units.Exists(u => u != null && u.loseIfDestroyed);
            bool hasBuildingKeys = data.buildings != null && data.buildings.Exists(b => b != null && b.loseIfDestroyed);
            if (!hasUnitKeys && !hasBuildingKeys) return;

            var units = new System.Collections.Generic.Dictionary<string, UnitView>();
            foreach (UnitView u in mapLoader.GetAllUnits())
                if (u != null && u.currentHp > 0 && !string.IsNullOrEmpty(u.unitId)) units[u.unitId] = u;
            var buildings = new System.Collections.Generic.Dictionary<string, BuildingView>();
            foreach (BuildingView b in mapLoader.GetAllBuildings())
                if (b != null && b.currentHp > 0 && !string.IsNullOrEmpty(b.buildingId)) buildings[b.buildingId] = b;
            if (units.Count == 0 && buildings.Count == 0) return; // map belum selesai dimuat: jangan anggap semuanya hancur

            if (data.units != null)
                foreach (UnitPlacement p in data.units)
                {
                    if (p == null || !p.loseIfDestroyed || string.IsNullOrEmpty(p.id)) continue;
                    units.TryGetValue(p.id, out UnitView live);
                    ApplyKeyTarget("u:" + p.id, live != null ? live.owner : -1, live != null, p.owner, playerTotal);
                }
            if (data.buildings != null)
                foreach (BuildingPlacement p in data.buildings)
                {
                    if (p == null || !p.loseIfDestroyed || string.IsNullOrEmpty(p.id)) continue;
                    buildings.TryGetValue(p.id, out BuildingView live);
                    ApplyKeyTarget("b:" + p.id, live != null ? live.owner : -1, live != null, p.owner, playerTotal);
                }
        }

        private void ApplyKeyTarget(string key, int liveOwner, bool alive, int placementOwner, int playerTotal)
        {
            if (alive) { _keyOwners[key] = liveOwner; return; }
            int owner = _keyOwners.TryGetValue(key, out int last) ? last : placementOwner;
            if (owner >= 0 && owner < playerTotal && _eliminated.Add(owner))
                GameLog.Info($"[TurnManager] Unit/bangunan kunci {key} hancur: pemain {owner + 1} kalah.");
        }

        private void CheckElimination()
        {
            if (GameMenuUI.GameOver || mapLoader == null || mapLoader.CurrentMapData == null) return;
            int n = Mathf.Max(1, playerCount);
            if (n < 2) return;
            CheckKeyTargets(n);
            for (int o = 0; o < n; o++)
                if (!_eliminated.Contains(o) && !HasAssets(o)) _eliminated.Add(o);

            // Permainan berakhir kalau semua pemain yang masih hidup satu regu (tim).
            int alive = 0, last = -1, aliveTeam = int.MinValue;
            bool oneTeam = true;
            for (int o = 0; o < n; o++)
            {
                if (_eliminated.Contains(o)) continue;
                alive++; last = o;
                int t = GameSession.TeamOf(o);
                if (aliveTeam == int.MinValue) aliveTeam = t; else if (aliveTeam != t) oneTeam = false;
            }
            if (alive > 1 && !oneTeam) return;

            // Pemain yang baru tersingkir (bila semua habis bersamaan, pemain aktif dianggap kalah).
            int loser = -1;
            if (_eliminated.Contains(_activeOwner)) loser = _activeOwner;
            else for (int o = 0; o < n; o++) if (_eliminated.Contains(o) || (alive > 0 && !GameSession.AreAllies(o, last))) { loser = o; break; }
            if (loser < 0) loser = last == 0 ? 1 : 0;
            if (GameMenuUI.Instance != null) GameMenuUI.Instance.ShowEliminated(loser, alive >= 1 ? last : -1);
            else GameLog.Info($"[TurnManager] Game over. Pemenang: {(alive >= 1 ? (last + 1).ToString() : "-")}");
        }

        private void Update()
        {
            if (!_startInit && mapLoader != null && mapLoader.CurrentMapData != null) InitStartPoints();
            if (_startInit && !_botKick) { _botKick = true; BotController.Notify(this); } // giliran pertama milik bot
            if (Time.unscaledTime >= _nextWinCheck)
            {
                _nextWinCheck = Time.unscaledTime + 0.5f;
                CheckElimination();
            }
            if (!enableEndTurnHotkey || Keyboard.current == null) return;
            if (Keyboard.current[endTurnKey].wasPressedThisFrame) RequestEndTurn();
        }

        /// <summary>Dipanggil event UI/hotkey: kalau ada yang berlangganan OnEndTurnRequested (EndTurnButtonUI -> dialog konfirmasi) diserahkan ke sana; kalau tidak, langsung EndTurn().</summary>
        public event System.Action OnEndTurnRequested;

        public void RequestEndTurn()
        {
            if (GameSession.IsBot(_activeOwner)) return; // giliran bot: hanya bot yang mengakhiri gilirannya
            if (OnEndTurnRequested != null) OnEndTurnRequested.Invoke();
            else EndTurn();
        }

        private bool _endingTurn;

        public void EndTurn()
        {
            if (GameMenuUI.GameOver || _endingTurn) return;
            interactionController?.ClearSelection(); // supaya seleksi unit giliran sebelumnya tidak nyangkut

            // Waypoint: unit milik pemain yang mengakhiri giliran otomatis berjalan ke titik waypoint-nya,
            // dan SEMUA gerak itu selesai dulu sebelum giliran berpindah ke pemain berikutnya.
            WaypointController wp = WaypointController.Current;
            if (wp != null)
            {
                wp.ExecuteForOwner(_activeOwner);
                if (wp.AnyUnitMoving(_activeOwner)) { StartCoroutine(FinishEndTurnAfterWaypoints(wp)); return; }
            }
            EndTurnCore();
        }

        private System.Collections.IEnumerator FinishEndTurnAfterWaypoints(WaypointController wp)
        {
            _endingTurn = true;
            float guardTime = 0f;
            while (wp != null && wp.AnyUnitMoving(_activeOwner) && guardTime < 30f) { guardTime += Time.unscaledDeltaTime; yield return null; }
            _endingTurn = false;
            EndTurnCore();
        }

        private void EndTurnCore()
        {
            if (GameMenuUI.GameOver) return;

            // Giliran pemilik aktif berakhir: kurangi sisa giliran efek status pada unit-unitnya.
            if (mapLoader != null)
            {
                foreach (UnitView unit in mapLoader.GetAllUnits())
                {
                    if (unit != null && unit.owner == _activeOwner) unit.TickStatusEffects();
                }
            }

            // Burning: bangunan milik pemain yang gilirannya berakhir menerima damage per tumpukan.
            if (mapLoader != null)
            {
                foreach (BuildingView building in mapLoader.GetAllBuildings())
                {
                    if (building == null || building.owner != _activeOwner || building.currentHp <= 0) continue;
                    int burn = building.TickBurning();
                    if (burn <= 0) continue;

                    DamagePopup.Spawn(building.transform.position, burn, DamagePopup.CounterColor);
                    building.TakeDamage(burn);
                    if (building.currentHp <= 0) mapLoader.RemoveBuilding(building, new Vector2Int(building.gridX, building.gridY));
                }
            }

            // Supply truck di bangunan milik pemain ini mempercepat produksi/riset di akhir giliran lalu hilang.
            if (mapLoader != null)
            {
                foreach (BuildingView building in new System.Collections.Generic.List<BuildingView>(mapLoader.GetAllBuildings()))
                {
                    if (building == null || building.owner != _activeOwner || building.currentHp <= 0) continue;
                    GarrisonContainer gc = building.GetComponent<GarrisonContainer>();
                    if (gc != null) gc.ApplySupplyTrucks();
                }
            }

            CheckElimination();
            if (GameMenuUI.GameOver) return;
            int guard = 0;
            do
            {
                _activeOwner = (_activeOwner + 1) % Mathf.Max(1, playerCount);
                if (_activeOwner == 0) _turnNumber++;
            } while (_eliminated.Contains(_activeOwner) && ++guard < 16); // lewati pemain yang sudah tersingkir
            TurnHandoverUI.NotifyTurnStart(_activeOwner); // hotseat: tutup peta + pesan 'Click to start...' sebelum notifikasi riset pemain ini
            ResetUnitsForOwner(_activeOwner);
            ApplyAuraRecoveryForOwner(_activeOwner);
            TickProductionForOwner(_activeOwner);
            if (ResearchManager.Instance != null) ResearchManager.Instance.OnOwnerTurnStart(_activeOwner);
            if (mapLoader != null)
                foreach (BuildingView b in new System.Collections.Generic.List<BuildingView>(mapLoader.GetAllBuildings()))
                    if (b != null) b.OnTurnStartOf(_activeOwner); // vanishing (clear mines) & sweep out
            if (interactionController != null) interactionController.activeOwner = _activeOwner;
            if (Mathf.Max(1, playerCount) > 1) FocusOnOwnerStart(_activeOwner);

            GameLog.Info($"[TurnManager] Giliran pemain {_activeOwner} dimulai.");
            if (mapLoader != null && !GameMenuUI.GameOver)
            {
                try { GameSaveSystem.Save(mapLoader, this); } catch (System.Exception ex) { Debug.LogWarning("[TurnManager] Autosave gagal: " + ex.Message); }
            }
            BotController.Notify(this); // kalau pemain aktif adalah bot, giliran bot dimulai
        }

        // Awal giliran pemilik: kurangi sisa giliran produksi semua building miliknya.
        private void TickProductionForOwner(int owner)
        {
            if (mapLoader == null) return;
            foreach (BuildingView b in mapLoader.GetAllBuildings())
            {
                if (b == null || b.owner != owner || b.currentHp <= 0) continue;
                var q = b.GetComponent<ProductionQueue>();
                if (q != null) q.OnOwnerTurnStart();
            }
        }

        /// <summary>Building milik owner yang bisa produksi tapi kotak produksinya kosong (untuk peringatan End Turn).</summary>
        public System.Collections.Generic.List<BuildingView> GetIdleBuildings(int owner)
        {
            var result = new System.Collections.Generic.List<BuildingView>();
            if (mapLoader == null) return result;
            foreach (BuildingView b in mapLoader.GetAllBuildings())
            {
                if (b == null || b.owner != owner || b.currentHp <= 0 || b.Definition == null || !b.Definition.canProduceUnits) continue;
                var q = ProductionQueue.GetOrCreate(b.gameObject);
                if (q != null && q.IsIdle) result.Add(b);
            }
            return result;
        }

        // Awal giliran: heal/repair dari aura sekutu (infanteri = heal, kendaraan = repair).
        private void ApplyAuraRecoveryForOwner(int owner)
        {
            if (mapLoader == null) return;
            foreach (UnitView unit in mapLoader.GetAllUnits())
                if (unit != null && unit.owner == owner) unit.ApplyAuraRecovery();

            // Unit di dalam bangunan: pulih sesuai healRate / mendRate bangunan (bangunan yang masih dibangun tidak memulihkan).
            foreach (BuildingView b in mapLoader.GetAllBuildings())
            {
                if (b == null || b.owner != owner || b.currentHp <= 0 || b.IsUnderConstruction || b.Definition == null) continue;
                if (b.Definition.healRate <= 0 && b.Definition.mendRate <= 0) continue;
                var c = b.GetComponent<GarrisonContainer>();
                if (c == null) continue;
                foreach (UnitView u in new System.Collections.Generic.List<UnitView>(c.Contents))
                    if (u != null) u.ApplyBuildingRecovery(b.Definition.healRate, b.Definition.mendRate, b.transform.position);
            }
        }

        private void ResetUnitsForOwner(int owner)
        {
            if (mapLoader == null) return;

            foreach (UnitView unit in mapLoader.GetAllUnits())
            {
                if (unit != null && unit.owner == owner)
                {
                    unit.ResetTurnState();
                }
            }
        }
    }
}