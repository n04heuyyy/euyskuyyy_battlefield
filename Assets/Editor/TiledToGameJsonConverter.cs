// TiledToGameJsonConverter.cs
//
// Unity Editor tool untuk mengonversi peta yang dibuat di Tiled (format .tmj / JSON map format
// Tiled versi 1.9+) menjadi format JSON kustom yang dipakai oleh game (lihat GameMapData di bawah).
//
// CARA PAKAI DI TILED:
// 1. Buat 2 Tile Layer bernama persis: "BaseTerrain" dan "TerrainObjects".
//    - BaseTerrain: isi semua sel (tidak boleh ada gid=0 / kosong).
//    - TerrainObjects: sel yang tidak punya object dibiarkan kosong (gid=0).
// 2. Buat 2 Object Layer bernama persis: "Units" dan "Buildings".
//    - Tiap object butuh custom property: "type" (string, wajib), "owner" (int, default 0).
//    - Opsional: "id" (string). Jika kosong, akan digenerate otomatis (u1, u2, ... / b1, b2, ...).
//    - Khusus Buildings, opsional: "garrison" (string, isi unit id dipisah koma, misal "u1,u3").
//    - Object boleh berupa Point object maupun Tile object (punya gid) - keduanya didukung.
// 3. Untuk tileset, tiap tile yang dipakai di BaseTerrain/TerrainObjects sebaiknya punya custom
//    property "id" (string) yang isinya nama ID sesuai dengan `id` di ScriptableObject
//    (TerrainTypeDefinition / TerrainObjectDefinition) di dalam game, misal "grass", "forest".
//    Jika custom property "id" tidak ada, converter akan fallback ke:
//      a) field "class"/"type" bawaan tile di Tiled, lalu
//      b) nama file gambar tile (tanpa ekstensi), lalu
//      c) "<namaTileset>_<localId>" (fallback terakhir, akan memicu warning).
// 4. Export/simpan map dari Tiled sebagai .tmj. Tileset boleh embedded di .tmj ATAU external
//    sebagai file .tsj (JSON tileset) - dua-duanya didukung. Format .tsx (XML) TIDAK didukung;
//    di Tiled, saat Save As, pilih tipe "Tiled Map Format (JSON)" untuk map, dan jika tileset
//    disimpan terpisah pilih juga tipe JSON untuk tileset.
// 5. Data tile layer boleh disimpan sebagai array int biasa (default), atau base64
//    (opsional dengan kompresi gzip/zlib) - keduanya didukung oleh converter ini.
//
// DEPENDENSI: package "com.unity.nuget.newtonsoft-json" (Newtonsoft Json.NET untuk Unity).
// Tempatkan file ini di dalam folder "Editor" mana pun di project Unity Anda.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace MapTools
{
    // =====================================================================
    // MODEL: struktur output JSON yang dipakai game (sesuai skema yang disepakati)
    // =====================================================================

    // GameMapData, UnitPlacement, dan BuildingPlacement sekarang didefinisikan di
    // MapDataSchema.cs (folder Runtime), supaya bisa dipakai bareng oleh converter
    // Editor ini maupun MapLoader di sisi Runtime. Pastikan MapDataSchema.cs ada
    // di project (di luar folder "Editor") dan berada dalam namespace MapTools yang sama.

    // =====================================================================
    // MODEL: struktur mentah untuk membaca file .tmj / .tsj dari Tiled
    // Hanya field yang relevan yang dideklarasikan; field lain di file Tiled
    // akan diabaikan otomatis oleh Newtonsoft.
    // =====================================================================

    internal class TiledMap
    {
        public int width;
        public int height;
        public int tilewidth;
        public int tileheight;
        public List<TiledLayer> layers;
        public List<TiledTilesetRef> tilesets;
    }

    internal class TiledLayer
    {
        public string type; // "tilelayer" atau "objectgroup"
        public string name;
        public int width;
        public int height;
        public string encoding;    // null, "csv", atau "base64"
        public string compression; // null, "gzip", atau "zlib"
        public JToken data;        // tilelayer: array of gid, ATAU string base64
        public List<TiledObject> objects; // objectgroup
    }

    internal class TiledObject
    {
        public double x;
        public double y;
        public double width;
        public double height;
        public uint gid; // 0 jika bukan tile-object
        public string name;
        public string type;

        [JsonProperty("class")]
        public string classField;

        public List<TiledProperty> properties;

        public string GetTypeOrClass()
        {
            if (!string.IsNullOrEmpty(type)) return type;
            if (!string.IsNullOrEmpty(classField)) return classField;
            return null;
        }
    }

    internal class TiledProperty
    {
        public string name;
        public string type;
        public JToken value;
    }

    internal class TiledTilesetRef
    {
        public int firstgid;
        public string source; // path relatif ke .tsj eksternal, jika tileset tidak embedded

        // Field di bawah hanya terisi jika tileset embedded langsung di .tmj:
        public string name;
        public int tilecount;
        public int columns;
        public string image;
        public List<TiledTileDef> tiles;
    }

    internal class TiledTilesetFile
    {
        // Struktur file .tsj eksternal (sama isinya dengan TiledTilesetRef versi embedded,
        // minus firstgid/source karena itu hanya ada di sisi map yang mereferensikannya).
        public string name;
        public int tilecount;
        public int columns;
        public string image;
        public List<TiledTileDef> tiles;
    }

    internal class TiledTileDef
    {
        public int id; // local id, 0-based relatif terhadap firstgid tileset-nya
        public string type;

        [JsonProperty("class")]
        public string classField;

        public string image; // dipakai pada tileset bertipe "collection of images"
        public List<TiledProperty> properties;

        public string GetTypeOrClass()
        {
            if (!string.IsNullOrEmpty(type)) return type;
            if (!string.IsNullOrEmpty(classField)) return classField;
            return null;
        }
    }

    // =====================================================================
    // CONVERTER
    // =====================================================================

    public static class TiledToGameJsonConverter
    {
        // Bit flag yang dipakai Tiled untuk menandai tile di-flip/rotate; harus dibuang
        // sebelum gid dipakai untuk lookup, karena bisa mengubah nilai integer gid.
        private const uint FLIPPED_HORIZONTALLY_FLAG = 0x80000000;
        private const uint FLIPPED_VERTICALLY_FLAG = 0x40000000;
        private const uint FLIPPED_DIAGONALLY_FLAG = 0x20000000;
        private const uint ROTATED_HEXAGONAL_120_FLAG = 0x10000000;
        private const uint GID_MASK = 0x0FFFFFFF;

        private const string LAYER_BASE_TERRAIN = "baseterrain";
        private const string LAYER_TERRAIN_OBJECTS = "terrainobjects";
        private const string LAYER_UNITS = "units";
        private const string LAYER_BUILDINGS = "buildings";

        private const string DEFAULT_BASE_TERRAIN_FALLBACK = "grass";

        /// <summary>
        /// Konversi satu file .tmj menjadi GameMapData. cellSize dipakai apa adanya
        /// untuk field cellSize pada hasil (tidak dihitung dari tilewidth Tiled,
        /// karena unit dunia di Unity boleh berbeda dari ukuran piksel tile di Tiled).
        /// </summary>
        public static GameMapData Convert(string tmjPath, float cellSize)
        {
            string tmjDir = Path.GetDirectoryName(tmjPath);
            string tmjJson = File.ReadAllText(tmjPath);
            TiledMap map = JsonConvert.DeserializeObject<TiledMap>(tmjJson);

            if (map == null)
                throw new Exception("Gagal membaca file .tmj (format tidak dikenali).");
            if (map.layers == null || map.layers.Count == 0)
                throw new Exception("File .tmj tidak memiliki layer sama sekali.");

            Dictionary<uint, string> gidToId = BuildGidToIdMap(map, tmjDir);

            TiledLayer baseTerrainLayer = FindLayer(map, LAYER_BASE_TERRAIN, "tilelayer");
            TiledLayer terrainObjectsLayer = FindLayer(map, LAYER_TERRAIN_OBJECTS, "tilelayer");
            TiledLayer unitsLayer = FindLayer(map, LAYER_UNITS, "objectgroup");
            TiledLayer buildingsLayer = FindLayer(map, LAYER_BUILDINGS, "objectgroup");

            if (baseTerrainLayer == null)
                throw new Exception("Tile layer bernama \"BaseTerrain\" tidak ditemukan.");

            var result = new GameMapData
            {
                mapWidth = map.width,
                mapHeight = map.height,
                cellSize = cellSize,
                baseTerrain = ConvertTileLayerToGrid(
                    baseTerrainLayer, gidToId, DEFAULT_BASE_TERRAIN_FALLBACK, isBaseTerrain: true),
                terrainObjects = terrainObjectsLayer != null
                    ? ConvertTileLayerToGrid(terrainObjectsLayer, gidToId, "", isBaseTerrain: false)
                    : EmptyGrid(map.width, map.height),
                units = unitsLayer != null
                    ? ConvertUnits(unitsLayer, map.tilewidth, map.tileheight)
                    : new List<UnitPlacement>(),
                buildings = buildingsLayer != null
                    ? ConvertBuildings(buildingsLayer, map.tilewidth, map.tileheight)
                    : new List<BuildingPlacement>(),
            };

            return result;
        }

        // ------------------------------------------------------------------
        // Pencarian layer berdasar nama (case/space-insensitive) dan tipe
        // ------------------------------------------------------------------

        private static TiledLayer FindLayer(TiledMap map, string normalizedNameLower, string expectedType)
        {
            foreach (TiledLayer layer in map.layers)
            {
                if (layer.name == null) continue;
                string normalized = layer.name.Trim().ToLowerInvariant().Replace(" ", "");
                if (normalized == normalizedNameLower)
                {
                    if (layer.type != expectedType)
                    {
                        Debug.LogWarning(
                            $"[TiledConverter] Layer \"{layer.name}\" ditemukan tapi tipenya " +
                            $"\"{layer.type}\", diharapkan \"{expectedType}\". Layer ini dilewati.");
                        continue;
                    }
                    return layer;
                }
            }
            return null;
        }

        // ------------------------------------------------------------------
        // Membangun peta gid -> id string dari seluruh tileset (embedded / external)
        // ------------------------------------------------------------------

        private static Dictionary<uint, string> BuildGidToIdMap(TiledMap map, string tmjDir)
        {
            var result = new Dictionary<uint, string>();
            if (map.tilesets == null) return result;

            foreach (TiledTilesetRef tsRef in map.tilesets)
            {
                string tilesetName;
                List<TiledTileDef> tiles;

                if (!string.IsNullOrEmpty(tsRef.source))
                {
                    // Tileset eksternal (.tsj)
                    string tsPath = Path.Combine(tmjDir, tsRef.source);
                    if (!File.Exists(tsPath))
                    {
                        Debug.LogWarning($"[TiledConverter] File tileset eksternal tidak ditemukan: {tsPath}. Tileset ini dilewati.");
                        continue;
                    }
                    if (!tsPath.EndsWith(".tsj", StringComparison.OrdinalIgnoreCase))
                    {
                        Debug.LogWarning(
                            $"[TiledConverter] Tileset \"{tsRef.source}\" bukan format .tsj (JSON). " +
                            "Format .tsx (XML) tidak didukung; silakan re-export tileset sebagai JSON di Tiled. Tileset ini dilewati.");
                        continue;
                    }
                    string tsJson = File.ReadAllText(tsPath);
                    TiledTilesetFile tsFile = JsonConvert.DeserializeObject<TiledTilesetFile>(tsJson);
                    tilesetName = tsFile?.name ?? Path.GetFileNameWithoutExtension(tsRef.source);
                    tiles = tsFile?.tiles ?? new List<TiledTileDef>();
                }
                else
                {
                    // Tileset embedded langsung di .tmj
                    tilesetName = tsRef.name ?? "tileset";
                    tiles = tsRef.tiles ?? new List<TiledTileDef>();
                }

                foreach (TiledTileDef tile in tiles)
                {
                    string idString = ResolveTileId(tile, tilesetName);
                    uint gid = (uint)(tsRef.firstgid + tile.id);
                    if (result.ContainsKey(gid))
                    {
                        Debug.LogWarning($"[TiledConverter] Gid {gid} terdaftar dobel, entry sebelumnya ditimpa.");
                    }
                    result[gid] = idString;
                }
            }

            return result;
        }

        private static string ResolveTileId(TiledTileDef tile, string tilesetName)
        {
            // Prioritas 1: custom property bernama "id"
            if (tile.properties != null)
            {
                foreach (TiledProperty prop in tile.properties)
                {
                    if (string.Equals(prop.name, "id", StringComparison.OrdinalIgnoreCase))
                    {
                        string val = prop.value?.ToString();
                        if (!string.IsNullOrEmpty(val)) return val;
                    }
                }
            }

            // Prioritas 2: field class/type bawaan tile di Tiled
            string typeOrClass = tile.GetTypeOrClass();
            if (!string.IsNullOrEmpty(typeOrClass)) return typeOrClass;

            // Prioritas 3: nama file gambar (untuk tileset "collection of images")
            if (!string.IsNullOrEmpty(tile.image))
            {
                return Path.GetFileNameWithoutExtension(tile.image);
            }

            // Fallback terakhir - tandai supaya user tahu perlu melengkapi data di Tiled
            Debug.LogWarning(
                $"[TiledConverter] Tile id={tile.id} pada tileset \"{tilesetName}\" tidak punya custom " +
                "property \"id\", class/type, maupun image. Menggunakan fallback nama otomatis.");
            return $"{tilesetName}_{tile.id}";
        }

        // ------------------------------------------------------------------
        // Konversi tile layer -> grid string 2D ([y][x], baris atas duluan,
        // sama seperti urutan data mentah Tiled)
        // ------------------------------------------------------------------

        private static List<List<string>> ConvertTileLayerToGrid(
            TiledLayer layer, Dictionary<uint, string> gidToId, string emptyValue, bool isBaseTerrain)
        {
            uint[] gids = DecodeLayerData(layer);
            int width = layer.width;
            int height = layer.height;

            var grid = new List<List<string>>(height);
            for (int y = 0; y < height; y++)
            {
                var row = new List<string>(width);
                for (int x = 0; x < width; x++)
                {
                    int index = y * width + x;
                    uint rawGid = index < gids.Length ? gids[index] : 0;
                    uint gid = rawGid & GID_MASK; // buang flip/rotate flag

                    if (gid == 0)
                    {
                        if (isBaseTerrain)
                        {
                            Debug.LogWarning(
                                $"[TiledConverter] BaseTerrain kosong di ({x},{y}), " +
                                $"diisi fallback \"{emptyValue}\". Sebaiknya semua sel BaseTerrain diisi penuh di Tiled.");
                        }
                        row.Add(emptyValue);
                        continue;
                    }

                    if (gidToId.TryGetValue(gid, out string idString))
                    {
                        row.Add(idString);
                    }
                    else
                    {
                        Debug.LogWarning(
                            $"[TiledConverter] Gid {gid} di layer \"{layer.name}\" ({x},{y}) tidak dikenali " +
                            $"pada tileset manapun. Diisi \"{emptyValue}\".");
                        row.Add(emptyValue);
                    }
                }
                grid.Add(row);
            }
            return grid;
        }

        private static List<List<string>> EmptyGrid(int width, int height)
        {
            var grid = new List<List<string>>(height);
            for (int y = 0; y < height; y++)
            {
                var row = new List<string>(width);
                for (int x = 0; x < width; x++) row.Add("");
                grid.Add(row);
            }
            return grid;
        }

        /// <summary>
        /// Mengembalikan array gid mentah dari layer.data, apa pun encoding-nya
        /// (array JSON polos, CSV base64, atau base64+gzip/zlib).
        /// </summary>
        private static uint[] DecodeLayerData(TiledLayer layer)
        {
            if (layer.data == null)
                throw new Exception($"Layer \"{layer.name}\" tidak memiliki data tile.");

            // Kasus 1: data berupa array JSON of int (default export Tiled, tanpa encoding/compression)
            if (layer.data.Type == JTokenType.Array)
            {
                return layer.data.ToObject<List<long>>().Select(v => (uint)v).ToArray();
            }

            // Kasus 2: data berupa string (base64), dengan/tanpa kompresi
            if (layer.data.Type == JTokenType.String)
            {
                string base64 = layer.data.ToString().Trim();
                byte[] bytes = System.Convert.FromBase64String(base64);

                if (string.Equals(layer.compression, "gzip", StringComparison.OrdinalIgnoreCase))
                {
                    bytes = DecompressGzip(bytes);
                }
                else if (string.Equals(layer.compression, "zlib", StringComparison.OrdinalIgnoreCase))
                {
                    bytes = DecompressZlib(bytes);
                }
                else if (!string.IsNullOrEmpty(layer.compression))
                {
                    throw new Exception(
                        $"Kompresi \"{layer.compression}\" pada layer \"{layer.name}\" tidak didukung. " +
                        "Gunakan uncompressed, gzip, atau zlib.");
                }

                if (bytes.Length % 4 != 0)
                    throw new Exception($"Data base64 pada layer \"{layer.name}\" tidak valid (panjang byte tidak kelipatan 4).");

                var gids = new uint[bytes.Length / 4];
                for (int i = 0; i < gids.Length; i++)
                {
                    gids[i] = BitConverter.ToUInt32(bytes, i * 4);
                }
                return gids;
            }

            throw new Exception($"Format data tidak dikenali pada layer \"{layer.name}\".");
        }

        private static byte[] DecompressGzip(byte[] input)
        {
            using (var inputStream = new MemoryStream(input))
            using (var gzip = new GZipStream(inputStream, CompressionMode.Decompress))
            using (var output = new MemoryStream())
            {
                gzip.CopyTo(output);
                return output.ToArray();
            }
        }

        private static byte[] DecompressZlib(byte[] input)
        {
            // Format zlib = 2 byte header + raw deflate stream + 4 byte adler32 checksum.
            // DeflateStream .NET hanya bisa membaca raw deflate, jadi header 2 byte dibuang di sini.
            using (var inputStream = new MemoryStream(input, 2, input.Length - 2))
            using (var deflate = new DeflateStream(inputStream, CompressionMode.Decompress))
            using (var output = new MemoryStream())
            {
                deflate.CopyTo(output);
                return output.ToArray();
            }
        }

        // ------------------------------------------------------------------
        // Konversi object layer -> list unit / building
        // ------------------------------------------------------------------

        private static List<UnitPlacement> ConvertUnits(TiledLayer layer, int tileWidth, int tileHeight)
        {
            var result = new List<UnitPlacement>();
            if (layer.objects == null) return result;

            int autoIndex = 1;
            foreach (TiledObject obj in layer.objects)
            {
                string type = GetStringProperty(obj.properties, "type");
                if (string.IsNullOrEmpty(type))
                {
                    Debug.LogWarning($"[TiledConverter] Unit object \"{obj.name}\" tanpa property \"type\" dilewati.");
                    continue;
                }
                int owner = GetIntProperty(obj.properties, "owner", 0);
                string id = GetStringProperty(obj.properties, "id");
                if (string.IsNullOrEmpty(id)) id = $"u{autoIndex}";
                autoIndex++;

                (int tx, int ty) = PixelToTile(obj, tileWidth, tileHeight);
                result.Add(new UnitPlacement { id = id, type = type, owner = owner, x = tx, y = ty });
            }
            return result;
        }

        private static List<BuildingPlacement> ConvertBuildings(TiledLayer layer, int tileWidth, int tileHeight)
        {
            var result = new List<BuildingPlacement>();
            if (layer.objects == null) return result;

            int autoIndex = 1;
            foreach (TiledObject obj in layer.objects)
            {
                string type = GetStringProperty(obj.properties, "type");
                if (string.IsNullOrEmpty(type))
                {
                    Debug.LogWarning($"[TiledConverter] Building object \"{obj.name}\" tanpa property \"type\" dilewati.");
                    continue;
                }
                int owner = GetIntProperty(obj.properties, "owner", 0);
                string id = GetStringProperty(obj.properties, "id");
                if (string.IsNullOrEmpty(id)) id = $"b{autoIndex}";
                autoIndex++;

                string garrisonRaw = GetStringProperty(obj.properties, "garrison");
                List<string> garrison = string.IsNullOrEmpty(garrisonRaw)
                    ? new List<string>()
                    : garrisonRaw.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();

                (int tx, int ty) = PixelToTile(obj, tileWidth, tileHeight);
                result.Add(new BuildingPlacement
                {
                    id = id,
                    type = type,
                    owner = owner,
                    x = tx,
                    y = ty,
                    garrison = garrison
                });
            }
            return result;
        }

        /// <summary>
        /// Mengonversi posisi piksel object Tiled menjadi koordinat grid (kolom, baris).
        /// Tile-object (punya gid) memakai titik jangkar bottom-left di Tiled, sedangkan
        /// point/rectangle object biasa memakai titik jangkar top-left, sehingga keduanya
        /// perlu ditangani berbeda.
        /// </summary>
        private static (int x, int y) PixelToTile(TiledObject obj, int tileWidth, int tileHeight)
        {
            int tx = (int)Math.Floor(obj.x / tileWidth);
            double anchorY = obj.gid != 0 ? obj.y - tileHeight : obj.y;
            int ty = (int)Math.Floor(anchorY / tileHeight);
            return (tx, ty);
        }

        private static string GetStringProperty(List<TiledProperty> properties, string name)
        {
            if (properties == null) return null;
            foreach (TiledProperty p in properties)
            {
                if (string.Equals(p.name, name, StringComparison.OrdinalIgnoreCase))
                    return p.value?.ToString();
            }
            return null;
        }

        private static int GetIntProperty(List<TiledProperty> properties, string name, int defaultValue)
        {
            string raw = GetStringProperty(properties, name);
            if (string.IsNullOrEmpty(raw)) return defaultValue;
            return int.TryParse(raw, out int result) ? result : defaultValue;
        }
    }

    // =====================================================================
    // EDITOR WINDOW
    // =====================================================================

    public class TiledToGameJsonConverterWindow : EditorWindow
    {
        private string _tmjPath = "";
        private float _cellSize = 1.0f;

        [MenuItem("Tools/Map Converter/Convert Tiled TMJ to Game JSON")]
        private static void ShowWindow()
        {
            var window = GetWindow<TiledToGameJsonConverterWindow>(true, "Tiled -> Game JSON Converter");
            window.minSize = new Vector2(420, 140);
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Konversi peta Tiled (.tmj) ke format JSON game", EditorStyles.boldLabel);
            EditorGUILayout.Space();

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("File .tmj", GUILayout.Width(70));
            EditorGUILayout.LabelField(string.IsNullOrEmpty(_tmjPath) ? "(belum dipilih)" : _tmjPath);
            if (GUILayout.Button("Pilih...", GUILayout.Width(80)))
            {
                string picked = EditorUtility.OpenFilePanel("Pilih file .tmj", "", "tmj");
                if (!string.IsNullOrEmpty(picked)) _tmjPath = picked;
            }
            EditorGUILayout.EndHorizontal();

            _cellSize = EditorGUILayout.FloatField("World Cell Size", _cellSize);

            EditorGUILayout.Space();
            GUI.enabled = !string.IsNullOrEmpty(_tmjPath);
            if (GUILayout.Button("Convert & Save As..."))
            {
                ConvertAndSave();
            }
            GUI.enabled = true;
        }

        private void ConvertAndSave()
        {
            try
            {
                GameMapData mapData = TiledToGameJsonConverter.Convert(_tmjPath, _cellSize);

                string defaultName = Path.GetFileNameWithoutExtension(_tmjPath) + ".json";
                string savePath = EditorUtility.SaveFilePanel("Simpan Game Map JSON", "", defaultName, "json");
                if (string.IsNullOrEmpty(savePath)) return;

                string json = JsonConvert.SerializeObject(mapData, Formatting.Indented);
                File.WriteAllText(savePath, json);

                AssetDatabase.Refresh();
                EditorUtility.DisplayDialog("Berhasil", $"Map berhasil dikonversi ke:\n{savePath}", "OK");
                Debug.Log($"[TiledConverter] Konversi selesai: {savePath}");
            }
            catch (Exception ex)
            {
                EditorUtility.DisplayDialog("Gagal", $"Konversi gagal:\n{ex.Message}", "OK");
                Debug.LogError($"[TiledConverter] {ex}");
            }
        }
    }
}
