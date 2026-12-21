// RangeOverlay.cs
// Menggambar overlay jangkauan di Tilemap: area gerak, batas terluar jangkauan serang,
// serta cincin jangkauan aura & ability. Dipakai UnitInteractionController (state seleksi tetap di sana).

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Game.Map
{
    public sealed class RangeOverlay
    {
        // Diisi ulang oleh pemilik sebelum dipakai (nilai Inspector bisa berubah / baru terhubung).
        public GridMapLoader loader;
        public Tilemap moveTilemap;
        public Tilemap attackTilemap;
        public Color moveColor, attackColor, auraColor, abilityColor;

        private TileBase _moveTile, _attackTile, _auraTile, _abilityTile;
        private Tilemap _extraTilemap; // cincin aura & ability (dibuat otomatis di samping attackTilemap)

        /// <summary>Hapus semua overlay (gerak, serang, aura/ability).</summary>
        public void ClearAll()
        {
            if (moveTilemap != null) moveTilemap.ClearAllTiles();
            ClearAttack();
            if (_extraTilemap != null) _extraTilemap.ClearAllTiles();
        }

        public void ClearAttack()
        {
            if (attackTilemap != null) attackTilemap.ClearAllTiles();
        }

        /// <summary>Tandai sel-sel tujuan gerak yang valid.</summary>
        public void ShowMove(IEnumerable<Vector2Int> cells)
        {
            if (moveTilemap == null) return;
            _moveTile ??= MakeColorTile(moveColor);
            int mapHeight = loader.CurrentMapData.mapHeight;
            foreach (Vector2Int cell in cells)
                moveTilemap.SetTile(GridMapLoader.DataToCell(cell.x, cell.y, mapHeight), _moveTile);
        }

        /// <summary>Tandai HANYA batas terluar (jarak Manhattan persis = maxRange) dari sel-sel jangkauan serang.</summary>
        public void ShowAttackBorder(IEnumerable<Vector2Int> range, Vector2Int from, int maxRange)
        {
            if (attackTilemap == null) return;
            _attackTile ??= MakeColorTile(attackColor);
            int mapHeight = loader.CurrentMapData.mapHeight;
            foreach (Vector2Int c in range)
            {
                if (Mathf.Abs(c.x - from.x) + Mathf.Abs(c.y - from.y) != maxRange) continue;
                attackTilemap.SetTile(GridMapLoader.DataToCell(c.x, c.y, mapHeight), _attackTile);
            }
        }

        /// <summary>Siapkan tilemap cincin aura/ability dan kosongkan. False kalau belum bisa dipakai.</summary>
        public bool BeginRings()
        {
            if (attackTilemap == null || loader == null || loader.CurrentMapData == null) return false;
            EnsureExtraTilemap();
            if (_extraTilemap == null) return false;
            _extraTilemap.ClearAllTiles();
            return true;
        }

        public void DrawAuraRing(Vector2Int from, int radius)
        {
            _auraTile ??= MakeColorTile(auraColor);
            DrawRing(from, radius, _auraTile);
        }

        public void DrawAbilityRing(Vector2Int from, int radius)
        {
            _abilityTile ??= MakeColorTile(abilityColor);
            DrawRing(from, radius, _abilityTile);
        }

        private void DrawRing(Vector2Int from, int radius, TileBase tile)
        {
            var data = loader.CurrentMapData;
            for (int dx = -radius; dx <= radius; dx++)
            {
                int dy = radius - Mathf.Abs(dx);
                for (int s = 0; s < 2; s++)
                {
                    if (s == 1 && dy == 0) break;
                    var cell = new Vector2Int(from.x + dx, from.y + (s == 0 ? dy : -dy));
                    if (cell.x < 0 || cell.y < 0 || cell.x >= data.mapWidth || cell.y >= data.mapHeight) continue;
                    _extraTilemap.SetTile(GridMapLoader.DataToCell(cell.x, cell.y, data.mapHeight), tile);
                }
            }
        }

        private void EnsureExtraTilemap()
        {
            if (_extraTilemap != null || attackTilemap == null) return;
            var go = new GameObject("RangeOverlayTilemap");
            go.transform.SetParent(attackTilemap.transform.parent, false);
            go.transform.localPosition = attackTilemap.transform.localPosition;
            go.transform.localRotation = attackTilemap.transform.localRotation;
            go.transform.localScale = attackTilemap.transform.localScale;
            _extraTilemap = go.AddComponent<Tilemap>();
            _extraTilemap.tileAnchor = attackTilemap.tileAnchor;
            _extraTilemap.orientation = attackTilemap.orientation;
            var r = go.AddComponent<TilemapRenderer>();
            var src = attackTilemap.GetComponent<TilemapRenderer>();
            if (src != null) { r.sortingLayerID = src.sortingLayerID; r.sortingOrder = src.sortingOrder + 1; }
        }

        private TileBase MakeColorTile(Color col)
        {
            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            Color32 c = col;
            var pixels = new Color32[16];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = c;
            texture.SetPixels32(pixels);
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4);
            var tile = ScriptableObject.CreateInstance<Tile>();
            tile.sprite = sprite;
            Vector3 cellSize = loader.grid != null ? loader.grid.cellSize : Vector3.one;
            tile.transform = Matrix4x4.Scale(cellSize);
            return tile;
        }
    }
}
