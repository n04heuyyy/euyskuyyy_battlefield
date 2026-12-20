// FixUnitSpriteImport.cs
// Letakkan di: Assets/Scripts/Editor/FixUnitSpriteImport.cs (folder bernama "Editor")
//
// MASALAH: sprite unit yang terdiri dari beberapa bagian TERPISAH (mis. meriam + kotak kecil di
// sampingnya) bisa terimpor sebagai Sprite Mode = Multiple (terpotong otomatis jadi "nama_0",
// "nama_1"), dan/atau Mesh Type = Tight yang memotong area transparan - akibatnya unit tidak
// masuk utuh ke satu sprite, ada bagian yang tampak rusak/blur, dan harus dibenahi satu-satu
// di Sprite Editor.
//
// SOLUSI: tool ini menyetel ulang impor texture terpilih jadi SATU sprite utuh seluas seluruh canvas:
//   - Texture Type: Sprite (2D and UI), Sprite Mode: SINGLE (semua bagian jadi 1 sprite)
//   - Mesh Type: Full Rect (tidak ada pemotongan area transparan), Pivot: Center
//   - Filter Mode: Point, Compression: None, Mipmap: off (tajam, tidak blur), Alpha Is Transparency: on
//   Pixels Per Unit TIDAK diubah (pakai yang sudah ada).
//
// CARA PAKAI: di Project window, pilih texture unit (boleh banyak sekaligus) ATAU folder berisi
// texture-texture unit, lalu menu Tools > Map Setup > Fix Selected Unit Sprites.
// Setelah itu sprite "nama_0"/"nama_1" lama hilang - drag ulang sprite utuh (nama texture) ke
// teamSprites di UnitDefinition.

using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Game.Map.EditorTools
{
    public static class FixUnitSpriteImport
    {
        [MenuItem("Tools/Map Setup/Fix Selected Unit Sprites")]
        public static void FixSelected()
        {
            var paths = new HashSet<string>();
            foreach (Object obj in Selection.objects)
            {
                string path = AssetDatabase.GetAssetPath(obj);
                if (string.IsNullOrEmpty(path)) continue;

                if (AssetDatabase.IsValidFolder(path))
                {
                    foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { path }))
                        paths.Add(AssetDatabase.GUIDToAssetPath(guid));
                }
                else
                {
                    paths.Add(path); // sub-sprite (nama_0) ikut terambil lewat path texture induknya
                }
            }

            int fixedCount = 0;
            foreach (string path in paths)
            {
                if (Fix(path)) fixedCount++;
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[FixUnitSpriteImport] {fixedCount} texture disetel ulang jadi Single sprite utuh (dari {paths.Count} yang dipilih).");
        }

        private static bool Fix(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return false;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.spriteAlignment = (int)SpriteAlignment.Center;
            importer.SetTextureSettings(settings);

            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;

            importer.SaveAndReimport();
            return true;
        }
    }
}