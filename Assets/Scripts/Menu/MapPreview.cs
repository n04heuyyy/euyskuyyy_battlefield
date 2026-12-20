// MapPreview.cs
// Letakkan di: Assets/Scripts/Map/MapPreview.cs (folder mana pun di luar "Editor")
//
// Membuat gambar preview peta otomatis dari JSON: warna terrain + terrain object, dan kotak berwarna di posisi TC tiap pemain.
// Dipakai menu skirmish kalau MapEntry.preview kosong. Warna terrain diambil dari rata-rata sprite-nya kalau tekstur boleh dibaca
// (Read/Write enabled), kalau tidak dipakai warna perkiraan dari nama id.

using System.Collections.Generic;
using MapTools;
using Newtonsoft.Json;
using UnityEngine;

namespace Game.Map
{
    public class MapMeta
    {
        public Sprite preview;   // preview besar: gambar buatan sendiri (MapEntry.preview) atau, kalau kosong, hasil render
        public Sprite icon;      // icon kecil untuk entri daftar: SELALU dirender dari data peta (warna per terrain / object, penanda 1 sel)
        public int width, height, players;
    }

    public static class MapPreview
    {
        private static readonly Dictionary<string, MapMeta> s_cache = new Dictionary<string, MapMeta>();
        private static readonly Dictionary<string, Color> s_colors = new Dictionary<string, Color>();

        /// <param name="skirmish">true: hanya Town Center yang ditandai (putih/netral). false (skenario, tutorial): semua unit & bangunan ditandai warna pemilik.</param>
        public static MapMeta Get(MapEntry entry, GameDatabase db, bool skirmish = false)
        {
            if (entry == null) return null;
            string key = (!string.IsNullOrEmpty(entry.id) ? entry.id : entry.GetName()) + (skirmish ? "#s" : "#m") + "#" + ColorSignature(db);
            if (s_cache.TryGetValue(key, out MapMeta m) && m != null && m.icon != null) return m; // icon hasil render bisa hancur saat play ulang (Unity null) -> render ulang, jangan pakai cache lama
            m = new MapMeta { players = SkirmishBuilder.CountMapPlayers(entry, db) };
            GameMapData d = null;
            try { if (entry.mapJson != null) d = JsonConvert.DeserializeObject<GameMapData>(entry.mapJson.text); } catch (System.Exception ex) { Debug.LogWarning("[MapPreview] JSON peta tidak valid: " + ex.Message); }
            if (d != null) { m.width = d.mapWidth; m.height = d.mapHeight; }
            List<int> colors = null;
            if (!skirmish && entry.scenario != null && entry.scenario.players != null)
            {
                colors = new List<int>();
                foreach (ScenarioPlayer sp in entry.scenario.players) colors.Add(sp != null ? sp.colorIndex : colors.Count);
            }
            if (d != null) m.icon = Render(d, db, skirmish, colors);
            m.preview = entry.preview != null ? entry.preview : m.icon; // preview besar = gambar yang dimasukkan di map catalog; kalau kosong pakai hasil render
            s_cache[key] = m;
            return m;
        }

        /// <summary>Icon kecil untuk saved game: mengikuti status peta saat disimpan (posisi & pemilik unit/bangunan sekarang).</summary>
        public static Sprite IconFromSave(GameSave save, GameDatabase db)
        {
            if (save == null || string.IsNullOrEmpty(save.mapJson)) return null;
            try
            {
                GameMapData d = JsonConvert.DeserializeObject<GameMapData>(save.mapJson);
                d.units = new List<UnitPlacement>();
                foreach (UnitSave u in save.units) if (string.IsNullOrEmpty(u.carrierId)) d.units.Add(new UnitPlacement { id = u.id, type = u.type, owner = u.owner, x = u.x, y = u.y });
                d.buildings = new List<BuildingPlacement>();
                foreach (BuildingSave b in save.buildings) d.buildings.Add(new BuildingPlacement { id = b.id, type = b.type, owner = b.owner, x = b.x, y = b.y });
                List<int> colors = null;
                if (save.session != null && save.session.players != null)
                {
                    colors = new List<int>();
                    foreach (PlayerSetup p in save.session.players) colors.Add(p.colorIndex);
                }
                // Fog of war: ikut sudut pandang pemain yang sedang giliran. Sel yang pernah dijelajahi / terlihat tampil biasa, sisanya hitam.
                HashSet<int> known = null; bool blackUnknown = false; System.Func<int, bool> alwaysShow = null;
                if (save.session != null && save.session.fog != FogMode.Revealed && save.fogExplored != null && save.session.players != null && save.activeOwner >= 0 && save.activeOwner < save.session.players.Count)
                {
                    int viewer = save.activeOwner;
                    int team = save.session.players[viewer].team;
                    List<int> cells;
                    if (!save.fogExplored.TryGetValue(FogOfWar.SoloKeyBase - viewer, out cells)) save.fogExplored.TryGetValue(team, out cells);
                    known = cells != null ? new HashSet<int>(cells) : new HashSet<int>();
                    blackUnknown = save.session.fog == FogMode.Fog;
                    int vt = team; var pl = save.session.players;
                    alwaysShow = o => o >= 0 && o < pl.Count && (o == viewer || pl[o].team == vt); // milik sendiri / sekutu tetap tampak
                }
                return Render(d, db, false, colors, known, blackUnknown, alwaysShow);
            }
            catch (System.Exception ex) { Debug.LogWarning("[MapPreview] Icon save gagal: " + ex.Message); return null; }
        }

        private static Color OwnerColor(GameDatabase db, int owner, List<int> colorIdx, int playerLimit = 4)
        {
            if (owner < 0) return Color.white;
            int limit = colorIdx != null ? colorIdx.Count : playerLimit;
            if (owner >= limit) return Color.white; // pemilik di luar jumlah pemain = netral
            int idx = colorIdx != null && owner < colorIdx.Count ? colorIdx[owner] : owner;
            if (db == null || db.teamColors == null || db.teamColors.Length == 0) return Color.white;
            return db.teamColors[Mathf.Clamp(idx, 0, db.teamColors.Length - 1)];
        }

        private static Sprite Render(GameMapData d, GameDatabase db, bool skirmish, List<int> colorIdx,
                                     HashSet<int> known = null, bool blackUnknown = false, System.Func<int, bool> alwaysShow = null)
        {
            int w = d.mapWidth, h = d.mapHeight;
            if (w <= 0 || h <= 0 || d.baseTerrain == null) return null;
            int plim = d.spawnPoints != null && d.spawnPoints.Count > 0 ? Mathf.Clamp(d.spawnPoints.Count, 2, 4) : 4;
            int ppc = Mathf.Clamp(Mathf.FloorToInt(512f / Mathf.Max(w, h)), 3, 8);
            var tex = new Texture2D(w * ppc, h * ppc, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[tex.width * tex.height];

            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (known != null && blackUnknown && !known.Contains(y * w + x)) { Fill(px, tex.width, x * ppc, (h - 1 - y) * ppc, ppc, ppc, Color.black); continue; }
                    Color c = BaseColor(db, d.baseTerrain[y][x]);
                    string obj = d.terrainObjects != null && y < d.terrainObjects.Count && x < d.terrainObjects[y].Count ? d.terrainObjects[y][x] : "";
                    if (!string.IsNullOrEmpty(obj)) c = ObjectColor(db, obj, c);
                    Fill(px, tex.width, x * ppc, (h - 1 - y) * ppc, ppc, ppc, c);
                }

            // Penanda: semua berukuran 1 sel, warna solid tanpa bingkai.
            if (d.buildings != null)
                foreach (BuildingPlacement b in d.buildings)
                {
                    if (skirmish)
                    {
                        BuildingDefinition def = db != null ? db.GetBuilding(b.type) : null;
                        if (def == null || !def.IsTownCenter) continue;
                        Fill(px, tex.width, b.x * ppc, (h - 1 - b.y) * ppc, ppc, ppc, Color.white); // netral dulu
                    }
                    else if (Shown(known, alwaysShow, w, b.x, b.y, b.owner)) Fill(px, tex.width, b.x * ppc, (h - 1 - b.y) * ppc, ppc, ppc, OwnerColor(db, b.owner, colorIdx, plim));
                }
            if (!skirmish && d.units != null)
                foreach (UnitPlacement u in d.units)
                    if (Shown(known, alwaysShow, w, u.x, u.y, u.owner)) Fill(px, tex.width, u.x * ppc, (h - 1 - u.y) * ppc, ppc, ppc, OwnerColor(db, u.owner, colorIdx, plim));

            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }

        private static bool Shown(HashSet<int> known, System.Func<int, bool> alwaysShow, int w, int x, int y, int owner)
        {
            if (known == null) return true;
            if (alwaysShow != null && alwaysShow(owner)) return true;
            return known.Contains(y * w + x);
        }

        private static void Fill(Color32[] px, int stride, int x0, int y0, int w, int h, Color c)
        {
            int rows = px.Length / stride;
            Color32 cc = c;
            for (int y = Mathf.Max(0, y0); y < Mathf.Min(rows, y0 + h); y++)
                for (int x = Mathf.Max(0, x0); x < Mathf.Min(stride, x0 + w); x++) px[y * stride + x] = cc;
        }

        // Tanda tangan warna semua definisi: cache preview otomatis kedaluwarsa kalau previewColor diubah di Inspector.
        private static string ColorSignature(GameDatabase db)
        {
            if (db == null) return "nodb";
            int h = 17;
            if (db.terrainTypes != null) foreach (TerrainTypeDefinition t in db.terrainTypes) if (t != null) h = h * 31 + t.previewColor.GetHashCode() + (t.id != null ? t.id.GetHashCode() : 0);
            if (db.terrainObjects != null) foreach (TerrainObjectDefinition o in db.terrainObjects) if (o != null) h = h * 31 + o.previewColor.GetHashCode() + (o.id != null ? o.id.GetHashCode() : 0);
            return h.ToString();
        }

        // Color Inspector bawaan alpha-nya 0: warna dianggap terisi kalau alpha ATAU RGB-nya bukan nol (supaya lupa menaikkan alpha tidak membatalkan warna).
        private static bool IsSet(Color c) { return c.a > 0.01f || (c.r + c.g + c.b) > 0.01f; }

        private static Color BaseColor(GameDatabase db, string id)
        {
            if (string.IsNullOrEmpty(id)) return Color.gray;
            TerrainTypeDefinition t = db != null ? db.GetTerrainType(id) : null;
            Color c;
            if (t != null && IsSet(t.previewColor)) { c = t.previewColor; c.a = 1f; return c; } // warna yang diatur di asset selalu didahulukan
            if (s_colors.TryGetValue(id, out c)) return c;
            bool ok = false;
            if (t != null && t.sprite != null && t.sprite.texture != null && t.sprite.texture.isReadable)
            {
                try
                {
                    Rect r = t.sprite.textureRect;
                    Color[] pix = t.sprite.texture.GetPixels((int)r.x, (int)r.y, (int)r.width, (int)r.height);
                    float R = 0, G = 0, B = 0; int n = 0;
                    foreach (Color p in pix) { if (p.a < 0.5f) continue; R += p.r; G += p.g; B += p.b; n++; }
                    if (n > 0) { c = new Color(R / n, G / n, B / n, 1f); ok = true; }
                }
                catch (System.Exception ex) { Debug.LogWarning("[MapPreview] Gagal membaca warna sprite (" + id + "), pakai tebakan: " + ex.Message); }
            }
            if (!ok) c = Guess(id);
            s_colors[id] = c;
            return c;
        }

        private static Color Guess(string id)
        {
            string s = id.ToLowerInvariant();
            if (s.Contains("water") || s.Contains("sea") || s.Contains("river")) return new Color(0.2f, 0.4f, 0.8f);
            if (s.Contains("sand") || s.Contains("desert")) return new Color(0.85f, 0.78f, 0.5f);
            if (s.Contains("snow") || s.Contains("ice")) return new Color(0.92f, 0.95f, 1f);
            if (s.Contains("grass") || s.Contains("plain")) return new Color(0.35f, 0.6f, 0.3f);
            return new Color(0.45f, 0.55f, 0.35f);
        }

        // Warna object: previewColor milik object itu sendiri; kalau belum diisi, perkiraan dari id dicampur ke warna terrain.
        private static Color ObjectColor(GameDatabase db, string id, Color under)
        {
            TerrainObjectDefinition o = db != null ? db.GetTerrainObject(id) : null;
            if (o != null && IsSet(o.previewColor)) { Color c = o.previewColor; c.a = 1f; return c; }
            return Color.Lerp(under, Guess(id, o), 0.7f);
        }

        private static Color Guess(string id, TerrainObjectDefinition o)
        {
            string s = ((o != null ? o.MainCategory : null) ?? id).ToLowerInvariant();
            if (s.Contains("forest") || s.Contains("tree")) return new Color(0.12f, 0.38f, 0.14f);
            if (s.Contains("mountain") || s.Contains("rock")) return new Color(0.5f, 0.5f, 0.52f);
            if (s.Contains("road")) return new Color(0.72f, 0.62f, 0.42f);
            if (s.Contains("trench")) return new Color(0.4f, 0.28f, 0.18f);
            return new Color(0.4f, 0.4f, 0.4f);
        }
    }
}