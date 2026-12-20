// ProceduralSprites.cs
// Sprite bawaan hasil gambar kode (dipakai kalau sprite di Inspector dikosongkan).

using UnityEngine;

namespace Game.Map
{
    public static class ProceduralSprites
    {
        public static Sprite FilledCircle(int res)
        {
            var tex = new Texture2D(res, res, TextureFormat.RGBA32, false);
            Vector2 center = new Vector2(res / 2f, res / 2f);
            float radius = res * 0.45f;
            for (int y = 0; y < res; y++)
                for (int x = 0; x < res; x++)
                    tex.SetPixel(x, y, Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), center) <= radius ? Color.white : Color.clear);
            tex.filterMode = FilterMode.Bilinear;
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, res, res), new Vector2(0.5f, 0.5f), res);
        }

        public static Sprite Ring(int res, int thicknessPixels)
        {
            var tex = new Texture2D(res, res, TextureFormat.RGBA32, false);
            Vector2 center = new Vector2(res / 2f, res / 2f);
            float outerRadius = res * 0.48f;
            float innerRadius = outerRadius - thicknessPixels;
            for (int y = 0; y < res; y++)
                for (int x = 0; x < res; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), center);
                    tex.SetPixel(x, y, dist <= outerRadius && dist >= innerRadius ? Color.white : Color.clear);
                }
            tex.filterMode = FilterMode.Bilinear;
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, res, res), new Vector2(0.5f, 0.5f), res);
        }
    }
}
