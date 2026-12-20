// SkirmishBuilder.cs
// Letakkan di: Assets/Scripts/Map/SkirmishBuilder.cs (folder mana pun di luar "Editor")
//
// Menyiapkan map untuk skirmish dari peta preset + SessionData:
//  - membuang unit/bangunan milik pemain di luar jumlah pemain yang dipilih,
//  - membagikan unit awal (sesuai faksi & pilihan Minimal/Few/Many) ke TC PERTAMA tiap pemain (masuk garnisun TC;
//    kalau TC penuh/tidak menerima, ditaruh di sel kosong terdekat),
//  - menghitung teknologi awal (opsi StartingTech).
// Hasilnya string JSON yang dimuat GridMapLoader (lihat GridMapLoader.Start).

using System.Collections.Generic;
using MapTools;
using Newtonsoft.Json;
using UnityEngine;

namespace Game.Map
{
    public static class SkirmishBuilder
    {
        public static FactionDefinition FindFaction(GameDatabase db, string id)
        {
            if (db == null || db.factions == null || string.IsNullOrEmpty(id)) return null;
            foreach (FactionDefinition f in db.factions) if (f != null && f.id == id) return f;
            return null;
        }

        /// <summary>Jumlah pemain maksimal peta: pemilik TC berbeda (min 2, maks 4), kecuali diatur di MapEntry.</summary>
        public static int CountMapPlayers(MapEntry entry, GameDatabase db)
        {
            if (entry != null && entry.maxPlayers > 0) return Mathf.Clamp(entry.maxPlayers, 2, 4);
            if (entry == null || entry.mapJson == null) return 2;
            try
            {
                GameMapData d = JsonConvert.DeserializeObject<GameMapData>(entry.mapJson.text);
                if (d.spawnPoints != null && d.spawnPoints.Count > 0) return Mathf.Clamp(d.spawnPoints.Count, 2, 4); // titik spawn menentukan jumlah pemain maksimal
                var owners = new HashSet<int>();
                if (d.buildings != null)
                    foreach (BuildingPlacement b in d.buildings)
                    {
                        BuildingDefinition def = db != null ? db.GetBuilding(b.type) : null;
                        if (b.owner >= 0 && def != null && def.IsTownCenter) owners.Add(b.owner);
                    }
                if (owners.Count == 0)
                {
                    if (d.buildings != null) foreach (BuildingPlacement b in d.buildings) if (b.owner >= 0) owners.Add(b.owner);
                    if (d.units != null) foreach (UnitPlacement u in d.units) if (u.owner >= 0) owners.Add(u.owner);
                }
                return Mathf.Clamp(owners.Count, 2, 4);
            }
            catch { return 2; }
        }

        /// <summary>Peta skenario / tutorial: dimuat apa adanya (unit & bangunan ditentukan peta, tidak ada pembagian unit awal).</summary>
        public static string BuildScenario(MapEntry entry)
        {
            return entry.mapJson.text;
        }

        /// <param name="keptOwners">Nomor pemain asli peta yang dipakai, urut sesuai session.players (pemain yang dihapus tidak ada di sini; nomornya dipadatkan).</param>
        public static string Build(MapEntry entry, SessionData session, GameDatabase db, List<int> keptOwners = null, bool randomSpawn = false)
        {
            GameMapData data = JsonConvert.DeserializeObject<GameMapData>(entry.mapJson.text);
            int n = session.players.Count;
            if (keptOwners == null) { keptOwners = new List<int>(); for (int i = 0; i < n; i++) keptOwners.Add(i); }
            if (data.units == null) data.units = new List<UnitPlacement>();
            if (data.buildings == null) data.buildings = new List<BuildingPlacement>();
            // Pemilik di luar jumlah pemain peta (mis. owner 4 = 'netral berwarna' seperti bangkai tank / TC netral) jadi NETRAL, bukan dibuang.
            int mapPlayers = CountMapPlayers(entry, db);
            foreach (UnitPlacement u in data.units) if (u.owner >= mapPlayers) u.owner = -1;
            foreach (BuildingPlacement b in data.buildings)
                if (b.owner >= mapPlayers)
                {
                    BuildingDefinition bn = db.GetBuilding(b.type);
                    if (bn != null && bn.IsTownCenter && b.garrison != null) b.garrison.Clear();
                    b.owner = -1;
                }
            data.units.RemoveAll(u => u.owner >= 0 && !keptOwners.Contains(u.owner));
            // TC milik pemain yang tidak ikut TIDAK dibuang: jadi netral (semua TC yang ditentukan di peta tetap ada). Bangunan lain milik mereka dibuang.
            foreach (BuildingPlacement b in data.buildings)
                if (b.owner >= 0 && !keptOwners.Contains(b.owner))
                {
                    BuildingDefinition bd0 = db.GetBuilding(b.type);
                    if (bd0 != null && bd0.IsTownCenter) { b.owner = -2; if (b.garrison != null) b.garrison.Clear(); } // -2 = tandai: jadi netral setelah remap
                }
            data.buildings.RemoveAll(b => b.owner >= 0 && !keptOwners.Contains(b.owner));
            foreach (UnitPlacement u in data.units) if (u.owner >= 0) u.owner = keptOwners.IndexOf(u.owner);
            foreach (BuildingPlacement b in data.buildings) if (b.owner >= 0) b.owner = keptOwners.IndexOf(b.owner);
            foreach (BuildingPlacement b in data.buildings) if (b.owner == -2) b.owner = -1;

            if (data.spawnPoints != null && data.spawnPoints.Count > 0) PlaceTownCentersAtSpawns(data, session, db, keptOwners, randomSpawn);

            var occupied = new HashSet<Vector2Int>();
            foreach (UnitPlacement u in data.units) occupied.Add(new Vector2Int(u.x, u.y));
            foreach (BuildingPlacement b in data.buildings) occupied.Add(new Vector2Int(b.x, b.y));

            for (int p = 0; p < n; p++)
            {
                FactionDefinition faction = FindFaction(db, session.players[p].factionId);
                if (faction == null) continue;
                var list = new List<UnitDefinition>(faction.GetStartingUnits(session.startingUnits) ?? new List<UnitDefinition>());
                UnitDefinition general = session.gameMode == GameMode.Generals ? faction.generalUnit : null; // general: unit awal tambahan, SELALU di luar TC & dapat sel lebih dulu
                if (list.Count == 0 && general == null) continue;

                BuildingPlacement tc = null, firstAny = null;
                foreach (BuildingPlacement b in data.buildings)
                {
                    if (b.owner != p) continue;
                    BuildingDefinition bd = db.GetBuilding(b.type);
                    if (bd != null && bd.isMine) continue;
                    if (firstAny == null) firstAny = b;
                    if (bd != null && bd.IsTownCenter) { tc = b; break; }
                }
                if (tc == null) tc = firstAny;
                if (tc == null) continue;
                BuildingDefinition tcDef = db.GetBuilding(tc.type);
                int capacity = tcDef != null ? tcDef.garrisonCapacity : 0;
                if (tc.garrison == null) tc.garrison = new List<string>();

                if (general != null)
                {
                    if (TryFindFreeCell(data, db, general, new Vector2Int(tc.x, tc.y), occupied, out Vector2Int gc))
                    {
                        occupied.Add(gc);
                        data.units.Add(new UnitPlacement { id = $"start_{p}_general", type = general.id, owner = p, x = gc.x, y = gc.y });
                    }
                    else Debug.LogWarning("[SkirmishBuilder] Tidak ada sel kosong untuk general pemain " + (p + 1));
                }

                for (int i = 0; i < list.Count; i++)
                {
                    UnitDefinition ud = list[i];
                    if (ud == null) continue;
                    string id = $"start_{p}_{i}";
                    bool inside = tcDef != null && tc.garrison.Count < capacity && CargoRules.Allows(tcDef.cargoRule, ud);
                    Vector2Int cell = new Vector2Int(tc.x, tc.y);
                    if (!inside)
                    {
                        if (!TryFindFreeCell(data, db, ud, cell, occupied, out cell)) continue;
                        occupied.Add(cell);
                    }
                    data.units.Add(new UnitPlacement { id = id, type = ud.id, owner = p, x = cell.x, y = cell.y });
                    if (inside) tc.garrison.Add(id);
                }
            }
            return JsonConvert.SerializeObject(data);
        }

        // Mode titik spawn: TC faksi tiap pemain ditaruh di titik spawn. Preset = titik dengan player == nomor slot pemain (kalau tidak ada: titik bebas pertama);
        // random = titik diacak. Semua TC (netral) sudah ada di peta; titik spawn yang dipilih hanya "mengaktifkan" kepemilikannya (owner = pemain, tipe = TC faksi).
        // Kalau di titik itu belum ada TC, TC faksi ditambahkan.
        private static void PlaceTownCentersAtSpawns(GameMapData data, SessionData session, GameDatabase db, List<int> keptOwners, bool randomSpawn)
        {
            // Mode titik spawn: semua TC peta mulai netral; hanya titik yang terpilih yang dimiliki pemain.
            foreach (BuildingPlacement b in data.buildings)
            {
                BuildingDefinition bd0 = db.GetBuilding(b.type);
                if (b.owner >= 0 && bd0 != null && bd0.IsTownCenter) { b.owner = -1; if (b.garrison != null) b.garrison.Clear(); }
            }
            var points = new List<SpawnPoint>(data.spawnPoints);
            var assigned = new SpawnPoint[session.players.Count];
            if (randomSpawn)
            {
                for (int i = points.Count - 1; i > 0; i--) { int r = Random.Range(0, i + 1); SpawnPoint t = points[i]; points[i] = points[r]; points[r] = t; }
                for (int p = 0; p < assigned.Length && p < points.Count; p++) assigned[p] = points[p];
            }
            else
            {
                var used = new HashSet<SpawnPoint>();
                for (int p = 0; p < assigned.Length; p++)
                {
                    int slot = p < keptOwners.Count ? keptOwners[p] : p;
                    foreach (SpawnPoint sp in points) if (sp.player == slot && !used.Contains(sp)) { assigned[p] = sp; used.Add(sp); break; }
                }
                for (int p = 0; p < assigned.Length; p++)
                {
                    if (assigned[p] != null) continue;
                    foreach (SpawnPoint sp in points) if (!used.Contains(sp)) { assigned[p] = sp; used.Add(sp); break; }
                }
            }
            for (int p = 0; p < assigned.Length; p++)
            {
                if (assigned[p] == null) continue;
                FactionDefinition f = FindFaction(db, session.players[p].factionId);
                BuildingDefinition tcDef = null;
                if (f != null && f.buildings != null) foreach (BuildingDefinition bd in f.buildings) if (bd != null && bd.IsTownCenter) { tcDef = bd; break; }
                if (tcDef == null) { Debug.LogWarning("[SkirmishBuilder] Faksi pemain " + (p + 1) + " tidak punya Town Center di daftar buildings."); continue; }
                BuildingPlacement existing = data.buildings.Find(b => b.x == assigned[p].x && b.y == assigned[p].y);
                if (existing != null)
                {
                    BuildingDefinition ed = db.GetBuilding(existing.type);
                    if (ed != null && ed.IsTownCenter) { existing.owner = p; existing.type = tcDef.id; continue; }
                    data.buildings.Remove(existing); // bangunan non-TC di titik spawn diganti TC
                }
                data.buildings.Add(new BuildingPlacement { id = "spawn_tc_" + p, type = tcDef.id, owner = p, x = assigned[p].x, y = assigned[p].y });
            }
        }

        private static bool TryFindFreeCell(GameMapData data, GameDatabase db, UnitDefinition unit, Vector2Int origin, HashSet<Vector2Int> occupied, out Vector2Int result)
        {
            int maxR = Mathf.Max(data.mapWidth, data.mapHeight);
            for (int r = 1; r <= maxR; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != r) continue;
                        var c = new Vector2Int(origin.x + dx, origin.y + dy);
                        if (c.x < 0 || c.y < 0 || c.x >= data.mapWidth || c.y >= data.mapHeight || occupied.Contains(c)) continue;
                        string baseId = data.baseTerrain[c.y][c.x];
                        string objId = data.terrainObjects != null && c.y < data.terrainObjects.Count ? data.terrainObjects[c.y][c.x] : "";
                        TerrainMovementResult m = db.ResolveMovement(baseId, objId, unit.category);
                        if (!m.canEnter) continue;
                        result = c;
                        return true;
                    }
            result = origin;
            return false;
        }

        // ---------------- Teknologi awal ----------------
        public static List<TechnologyDefinition> ComputeStartingTechs(GameDatabase db, FactionDefinition faction, StartingTech mode)
        {
            var result = new List<TechnologyDefinition>();
            if (db == null || db.technologies == null || mode == StartingTech.None) return result;
            System.Func<TechnologyDefinition, bool> mine = t => t != null && (faction == null || faction.OwnsTechnology(t, db)); // hanya milik faksi ini

            switch (mode)
            {
                case StartingTech.FullTechs:
                    foreach (TechnologyDefinition t in db.technologies) if (mine(t)) result.Add(t);
                    return result;
                case StartingTech.SomeTechs:
                    if (faction != null && faction.someStartingTechs != null) foreach (TechnologyDefinition t in faction.someStartingTechs) if (t != null) result.Add(t);
                    return result;
            }

            int level = (mode == StartingTech.Industry2 || mode == StartingTech.UpToIndustry2) ? 2 : 3;
            foreach (TechnologyDefinition t in db.technologies)
                if (t != null && t.isIndustryLevel && t.industryLevel <= level) result.Add(t);

            if (mode == StartingTech.UpToIndustry2 || mode == StartingTech.UpToIndustry3)
            {
                // Selain teknologi industri sampai level N: semua teknologi yang sudah bisa diriset SEBELUM industry level N sendiri
                // (syaratnya hanya industri level < N dan teknologi lain yang juga memenuhi), hanya milik faksi ini.
                var basis = new List<TechnologyDefinition>();
                foreach (TechnologyDefinition t in db.technologies) if (t != null && t.isIndustryLevel && t.industryLevel < level) basis.Add(t);
                bool changed = true;
                while (changed)
                {
                    changed = false;
                    foreach (TechnologyDefinition t in db.technologies)
                    {
                        if (t == null || t.isIndustryLevel || basis.Contains(t) || !mine(t)) continue;
                        bool ok = true;
                        if (t.prerequisiteTechnologies != null)
                            foreach (TechnologyDefinition pre in t.prerequisiteTechnologies) if (pre != null && !basis.Contains(pre)) { ok = false; break; }
                        if (ok) { basis.Add(t); result.Add(t); changed = true; }
                    }
                }
            }
            return result;
        }
    }
}