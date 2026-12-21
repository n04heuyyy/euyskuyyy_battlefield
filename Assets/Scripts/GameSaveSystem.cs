// GameSaveSystem.cs
// Letakkan di: Assets/Scripts/Map/GameSaveSystem.cs (folder mana pun di luar "Editor")
//
// Simpan / muat progres permainan (1 slot) ke Application.persistentDataPath/savegame.json.
//   Simpan : GameSaveSystem.Save(mapLoader, turnManager)   (dipanggil tombol Exit di menu)
//   Lanjut : dari menu utama panggil GameSaveSystem.RequestLoad() lalu SceneManager.LoadScene(sceneGame).
//            GridMapLoader mendeteksi PendingLoad di Start() dan memulihkan map + unit + building + giliran.
// Yang tersimpan: terrain, giliran & putaran, tiap unit (posisi, HP, jatah gerak/aksi, isi garrison + urutan),
// tiap building (HP, tumpukan burning, garrison + urutan, antrean produksi).
// Juga: riset & antrean (kotak 1/2, sisa & total giliran), cooldown ability, efek status unit, burning bangunan,
// jatah gerak terpakai, waypoint, area yang sudah dijelajahi & bangunan yang pernah terlihat (fog), supply truck (isi garnisun).

using System.Collections.Generic;
using System.IO;
using MapTools;
using Newtonsoft.Json;
using UnityEngine;

namespace Game.Map
{
    public class UnitSave
    {
        public string id, type;
        public int owner, x, y, hp, actions;
        public bool moved;
        public string carrierId;   // id unit/building pembawa ("" = di map)
        public int carrierIndex;   // urutan di dalam pembawa
        public float moveSpent;    // jatah gerak yang sudah terpakai giliran ini
        public Dictionary<string, int> cooldowns;                 // ability id -> sisa giliran cooldown
        public List<StatusSave> statuses;                         // efek status aktif (+ sisa giliran)
        public int wpX = -1, wpY = -1;                            // waypoint unit (-1 = tidak ada)
        public bool supplyLoaded;                                 // supply truck yang masuk lewat jalur supply (tidak memakai kapasitas)
    }

    public class StatusSave { public string id; public int turns; }

    public class BuildingSave
    {
        public string id, type;
        public int owner, x, y, hp, burning;
        public bool constructing;
        public List<string> garrison = new List<string>();
        public string queueCurrent, queueNext;
        public string queueTech, queueNextTech;   // riset di kotak 1 / 2 (id teknologi)
        public int queueTurns, queueTotal;
        public List<int> burnTurns;               // sisa durasi tiap tumpukan burning
        public string burnEffectId;
        public int wpX = -1, wpY = -1;            // waypoint bangunan
    }

    public class GameSave
    {
        public int version = 1;
        public string mapJson;
        public int activeOwner, turnNumber;
        public List<UnitSave> units = new List<UnitSave>();
        public List<BuildingSave> buildings = new List<BuildingSave>();
        public SessionData session;                                  // pengaturan skirmish (fog, faksi, warna, regu, batas populasi)
        public Dictionary<int, List<string>> techs = new Dictionary<int, List<string>>(); // teknologi selesai per pemain
        public string savedAt;
        public List<string> tutorialShown;                          // pesan tutorial yang sudah muncul
        public Dictionary<int, List<int>> fogExplored;               // regu -> sel yang pernah dijelajahi (y * lebar + x)
        public Dictionary<int, List<string>> fogSeenBuildings;       // regu -> id bangunan yang pernah terlihat
    }

    public static class GameSaveSystem
    {
        public static GameSave PendingLoad;

        // Banyak slot: tiap simpan = 1 file di folder "saves". Permainan yang dimuat dari sebuah save menimpa file itu lagi; permainan baru membuat file baru.
        // File lama "savegame.json" (versi 1 slot) tetap terbaca di daftar.
        private static string LegacyPath => Path.Combine(Application.persistentDataPath, "savegame.json");
        public static string SaveDir => Path.Combine(Application.persistentDataPath, "saves");
        /// <summary>File save yang sedang dilanjutkan (null = permainan baru / belum pernah disimpan).</summary>
        public static string CurrentSavePath;

        public class SaveFile { public string path; public GameSave save; public System.DateTime time; }

        /// <summary>Semua save yang bisa dibaca, terbaru dulu.</summary>
        public static List<SaveFile> ListSaves()
        {
            var list = new List<SaveFile>();
            var paths = new List<string>();
            try
            {
                if (Directory.Exists(SaveDir)) paths.AddRange(Directory.GetFiles(SaveDir, "*.json"));
                if (File.Exists(LegacyPath)) paths.Add(LegacyPath);
            }
            catch (System.Exception ex) { Debug.LogWarning("[GameSaveSystem] Gagal membaca folder save: " + ex.Message); }
            foreach (string path in paths)
            {
                try
                {
                    GameSave g = JsonConvert.DeserializeObject<GameSave>(File.ReadAllText(path));
                    if (g != null) list.Add(new SaveFile { path = path, save = g, time = File.GetLastWriteTime(path) });
                }
                catch (System.Exception ex) { Debug.LogWarning("[GameSaveSystem] Save rusak dilewati (" + Path.GetFileName(path) + "): " + ex.Message); }
            }
            list.Sort((a, b) => b.time.CompareTo(a.time));
            return list;
        }

        public static bool HasSave() => ListSaves().Count > 0;

        /// <summary>Hapus save pada path (null = save yang sedang dilanjutkan).</summary>
        public static void DeleteSave(string path = null)
        {
            if (string.IsNullOrEmpty(path)) path = CurrentSavePath;
            try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); } catch (System.Exception ex) { Debug.LogWarning("[GameSaveSystem] Gagal menghapus save: " + ex.Message); }
            if (path == CurrentSavePath) CurrentSavePath = null;
        }

        public static bool Save(GridMapLoader loader, TurnManager turns)
        {
            if (loader == null || loader.CurrentMapData == null) return false;

            var save = new GameSave
            {
                mapJson = JsonConvert.SerializeObject(loader.CurrentMapData),
                activeOwner = turns != null ? turns.ActiveOwner : 0,
                turnNumber = turns != null ? turns.TurnNumber : 1,
                session = GameSession.Current,
                savedAt = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
            };
            if (ResearchManager.Instance != null && turns != null)
                for (int o = 0; o < Mathf.Max(1, turns.playerCount); o++)
                {
                    var ids = new List<string>();
                    foreach (TechnologyDefinition t in ResearchManager.Instance.GetCompleted(o)) if (t != null) ids.Add(t.id);
                    save.techs[o] = ids;
                }

            save.tutorialShown = new List<string>(TutorialMessageUI.Shown);
            FogOfWar fog = FogOfWar.Instance;
            if (fog != null) fog.RefreshNow(); // pastikan jelajah pemain aktif sudah terhitung (autosave pergantian giliran)
            if (fog != null) { save.fogExplored = fog.ExportExplored(); save.fogSeenBuildings = fog.ExportSeenBuildings(); }
            WaypointController wps = WaypointController.Current;
            var unitWp = new Dictionary<string, Vector2Int>();
            var buildingWp = new Dictionary<string, Vector2Int>();
            if (wps != null)
            {
                foreach (var kv in wps.ExportUnitWaypoints()) unitWp[kv.Key] = kv.Value;
                foreach (var kv in wps.ExportBuildingWaypoints()) buildingWp[kv.Key] = kv.Value;
            }

            var carried = new List<UnitSave>();
            var onMap = new List<UnitSave>();
            foreach (UnitView u in loader.GetAllUnits())
            {
                if (u == null || u.currentHp <= 0) continue;
                var s = new UnitSave { id = u.unitId, type = u.typeId, owner = u.owner, x = u.gridX, y = u.gridY, hp = u.currentHp, moved = u.hasMovedThisTurn, actions = u.actionsRemaining, carrierId = "", moveSpent = u.movementSpentThisTurn, supplyLoaded = u.supplyLoaded };
                var cds = u.ExportCooldowns();
                if (cds.Count > 0) s.cooldowns = cds;
                var sts = u.ExportStatuses();
                if (sts.Count > 0) { s.statuses = new List<StatusSave>(); foreach (var st in sts) s.statuses.Add(new StatusSave { id = st.Key, turns = st.Value }); }
                if (unitWp.TryGetValue(u.unitId, out Vector2Int uw)) { s.wpX = uw.x; s.wpY = uw.y; }
                if (u.IsGarrisoned && u.Carrier != null)
                {
                    var cu = u.Carrier.GetComponent<UnitView>();
                    var cb = u.Carrier.GetComponent<BuildingView>();
                    s.carrierId = cu != null ? cu.unitId : cb != null ? cb.buildingId : "";
                    s.carrierIndex = IndexOf(u.Carrier, u);
                    carried.Add(s);
                }
                else onMap.Add(s);
            }
            save.units.AddRange(carried); // yang di dalam dulu, supaya pembawa menang di registry sel saat dimuat
            save.units.AddRange(onMap);

            foreach (BuildingView b in loader.GetAllBuildings())
            {
                if (b == null || b.currentHp <= 0) continue;
                var s = new BuildingSave { id = b.buildingId, type = b.typeId, owner = b.owner, x = b.gridX, y = b.gridY, hp = b.currentHp, burning = b.burningStacks, constructing = b.IsUnderConstruction };
                var c = b.GetComponent<GarrisonContainer>();
                if (c != null) foreach (UnitView cu in c.Contents) if (cu != null) s.garrison.Add(cu.unitId);
                if (b.BurnTurnsRemaining.Count > 0)
                {
                    s.burnTurns = new List<int>(b.BurnTurnsRemaining);
                    s.burnEffectId = b.BurnEffect != null ? b.BurnEffect.id : null;
                }
                if (buildingWp.TryGetValue(b.buildingId, out Vector2Int bw)) { s.wpX = bw.x; s.wpY = bw.y; }
                var q = b.GetComponent<ProductionQueue>();
                if (q != null)
                {
                    s.queueTech = q.CurrentTech != null ? q.CurrentTech.id : null;
                    s.queueNextTech = q.NextTech != null ? q.NextTech.id : null;
                    s.queueTotal = q.TurnsTotal;
                    s.queueCurrent = q.Current != null ? q.Current.id : null;
                    s.queueNext = q.Next != null ? q.Next.id : null;
                    s.queueTurns = q.TurnsRemaining;
                }
                save.buildings.Add(s);
            }

            try
            {
                string path = CurrentSavePath;
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    Directory.CreateDirectory(SaveDir);
                    path = Path.Combine(SaveDir, "save_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".json");
                }
                File.WriteAllText(path, JsonConvert.SerializeObject(save, Formatting.Indented));
                CurrentSavePath = path;
                return true;
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[GameSaveSystem] Gagal menyimpan: {ex.Message}");
                return false;
            }
        }

        private static int IndexOf(GarrisonContainer c, UnitView u)
        {
            for (int i = 0; i < c.Contents.Count; i++) if (c.Contents[i] == u) return i;
            return 0;
        }

        // Cari data efek status menurut id dari semua ability / senjata yang sedang dimuat (efek bukan asset sendiri).
        private static Dictionary<string, StatusEffectData> s_effects;
        private static StatusEffectData FindEffect(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (id == StatusEffectData.DisabledId) return StatusEffectData.CreateDisabled(1);
            if (s_effects == null)
            {
                s_effects = new Dictionary<string, StatusEffectData>();
                foreach (AbilityDefinition a in Resources.FindObjectsOfTypeAll<AbilityDefinition>())
                    if (a != null && a.statusEffect != null && !string.IsNullOrEmpty(a.statusEffect.id)) s_effects[a.statusEffect.id] = a.statusEffect;
                foreach (WeaponDefinition w in Resources.FindObjectsOfTypeAll<WeaponDefinition>())
                    if (w != null && w.appliedEffects != null) foreach (StatusEffectData e in w.appliedEffects) if (e != null && !string.IsNullOrEmpty(e.id)) s_effects[e.id] = e;
            }
            return s_effects.TryGetValue(id, out StatusEffectData fx) ? fx : null;
        }

        private static TechnologyDefinition FindTech(GameDatabase db, string id)
        {
            if (db == null || db.technologies == null) return null;
            foreach (TechnologyDefinition t in db.technologies) if (t != null && t.id == id) return t;
            return null;
        }

        /// <summary>Ringkasan save untuk daftar Saved Games di menu (null kalau tidak ada / rusak).</summary>
        public static GameSave PeekSave()
        {
            List<SaveFile> all = ListSaves();
            return all.Count > 0 ? all[0].save : null;
        }

        /// <summary>Baca file save ke PendingLoad. Setelah true, load scene permainan.</summary>
        public static bool RequestLoad(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            try
            {
                PendingLoad = JsonConvert.DeserializeObject<GameSave>(File.ReadAllText(path));
                if (PendingLoad != null)
                {
                    CurrentSavePath = path;
                    GameSession.Current = PendingLoad.session; // pengaturan skirmish dipulihkan
                    if (GameSession.Current != null) GameSession.Current.resumed = true;
                    GameSession.PendingMapJson = null;
                }
                return PendingLoad != null;
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[GameSaveSystem] Gagal membaca save: {ex.Message}");
                return false;
            }
        }

        /// <summary>Map JSON lengkap (terrain dari save + unit/building dari save) untuk GridMapLoader.LoadFromJsonText.</summary>
        public static string BuildMapJson(GridMapLoader loader, GameSave save)
        {
            GameMapData data = JsonConvert.DeserializeObject<GameMapData>(save.mapJson);
            GarrisonContainer.SupplyIdsOnLoad.Clear();
            foreach (UnitSave us in save.units) if (us.supplyLoaded) GarrisonContainer.SupplyIdsOnLoad.Add(us.id);
            data.units = new List<UnitPlacement>();
            foreach (UnitSave u in save.units) data.units.Add(new UnitPlacement { id = u.id, type = u.type, owner = u.owner, x = u.x, y = u.y });
            data.buildings = new List<BuildingPlacement>();
            foreach (BuildingSave b in save.buildings)
                data.buildings.Add(new BuildingPlacement { id = b.id, type = b.type, owner = b.owner, x = b.x, y = b.y, garrison = new List<string>(b.garrison) });
            return JsonConvert.SerializeObject(data);
        }

        /// <summary>Terapkan HP, jatah aksi, garrison unit-pembawa, produksi, dan giliran setelah map dimuat.</summary>
        public static void ApplyState(GridMapLoader loader, GameSave save)
        {
            GarrisonContainer.SupplyIdsOnLoad.Clear();
            var unitsById = new Dictionary<string, UnitView>();
            foreach (UnitView u in loader.GetAllUnits()) if (u != null && !string.IsNullOrEmpty(u.unitId)) unitsById[u.unitId] = u;

            foreach (UnitSave s in save.units)
            {
                if (!unitsById.TryGetValue(s.id, out UnitView u)) continue;
                u.SetHp(s.hp);
                u.hasMovedThisTurn = s.moved;
                u.actionsRemaining = s.actions;
                u.movementSpentThisTurn = s.moveSpent;
                if (s.cooldowns != null) foreach (var cd in s.cooldowns) u.SetAbilityCooldown(cd.Key, cd.Value);
                if (s.statuses != null) foreach (StatusSave st in s.statuses) u.RestoreStatus(FindEffect(st.id), st.turns);
                if (s.wpX >= 0 && WaypointController.Current != null) WaypointController.Current.RestoreUnitWaypoint(u, new Vector2Int(s.wpX, s.wpY));
            }

            // Garrison dalam unit pembawa (garrison building sudah ditangani GridMapLoader dari daftar garrison).
            var perCarrier = new Dictionary<string, List<UnitSave>>();
            foreach (UnitSave s in save.units)
            {
                if (string.IsNullOrEmpty(s.carrierId) || !unitsById.ContainsKey(s.carrierId)) continue;
                if (!perCarrier.TryGetValue(s.carrierId, out var list)) perCarrier[s.carrierId] = list = new List<UnitSave>();
                list.Add(s);
            }
            foreach (var kv in perCarrier)
            {
                kv.Value.Sort((a, b) => a.carrierIndex.CompareTo(b.carrierIndex));
                GarrisonContainer c = GarrisonContainer.GetOrCreate(unitsById[kv.Key].gameObject);
                foreach (UnitSave s in kv.Value)
                {
                    if (!unitsById.TryGetValue(s.id, out UnitView cargo)) continue;
                    loader.RemoveUnit(cargo, new Vector2Int(cargo.gridX, cargo.gridY));
                    c.AddInitial(cargo);
                }
            }

            var buildingsById = new Dictionary<string, BuildingView>();
            foreach (BuildingView b in loader.GetAllBuildings()) if (b != null) buildingsById[b.buildingId] = b;
            foreach (BuildingSave s in save.buildings)
            {
                if (!buildingsById.TryGetValue(s.id, out BuildingView b)) continue;
                b.SetHp(s.hp);
                b.burningStacks = s.burning;
                b.SetUnderConstruction(s.constructing);
                if (s.burnTurns != null && s.burnTurns.Count > 0) b.RestoreBurning(s.burnTurns, FindEffect(s.burnEffectId));
                if (s.wpX >= 0 && WaypointController.Current != null) WaypointController.Current.RestoreBuildingWaypoint(b, new Vector2Int(s.wpX, s.wpY));
                bool hasQueue = !string.IsNullOrEmpty(s.queueCurrent) || !string.IsNullOrEmpty(s.queueNext) || !string.IsNullOrEmpty(s.queueTech) || !string.IsNullOrEmpty(s.queueNextTech);
                if ((b.Definition != null && b.Definition.canProduceUnits) || hasQueue)
                {
                    var q = ProductionQueue.GetOrCreate(b.gameObject);
                    GameDatabase db = loader.database;
                    q.RestoreFull(db != null && !string.IsNullOrEmpty(s.queueCurrent) ? db.GetUnit(s.queueCurrent) : null,
                                  db != null && !string.IsNullOrEmpty(s.queueNext) ? db.GetUnit(s.queueNext) : null,
                                  FindTech(db, s.queueTech), FindTech(db, s.queueNextTech), s.queueTurns, s.queueTotal);
                }
            }

            if (ResearchManager.Instance != null && loader.database != null && save.techs != null)
                foreach (var kv in save.techs)
                {
                    var list = new List<TechnologyDefinition>();
                    foreach (string id in kv.Value) { TechnologyDefinition t = FindTech(loader.database, id); if (t != null) list.Add(t); }
                    ResearchManager.Instance.RestoreCompleted(kv.Key, list);
                }

            if (save.tutorialShown != null) foreach (string k in save.tutorialShown) TutorialMessageUI.Shown.Add(k);
            if (FogOfWar.Instance != null && (save.fogExplored != null || save.fogSeenBuildings != null)) FogOfWar.Instance.ImportState(save.fogExplored, save.fogSeenBuildings);

            TurnManager turns = SceneRefs.Turns;
            if (turns != null) turns.RestoreState(save.activeOwner, save.turnNumber);
        }
    }
}