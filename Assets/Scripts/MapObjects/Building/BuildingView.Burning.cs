// BuildingView.Burning.cs
// Bagian dari BuildingView (partial): efek burning (flamethrower).

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using MapTools;

namespace Game.Map
{
    public partial class BuildingView
    {
        // ---------------- Burning (flamethrower) ----------------
        /// <summary>Durasi (giliran pemilik) tiap penerapan burning. Tiap penerapan punya sisa durasinya sendiri.</summary>
        public const int BurnDuration = 3;
        private readonly System.Collections.Generic.List<int> _burnTurns = new System.Collections.Generic.List<int>();
        private float _burnPercentOfMaxHp = 0f;
        /// <summary>Data efek burning terakhir yang diterapkan (untuk icon); null bila dimuat dari save (icon tidak tampil).</summary>
        public StatusEffectData BurnEffect { get; private set; }

        /// <summary>Icon efek burning untuk UI (icon efek; null kalau belum diisi).</summary>
        public Sprite GetBurnIcon()
        {
            return BurnEffect != null ? BurnEffect.icon : null;
        }

        // Icon burning di pojok kiri-atas kotak bangunan (map), berkedip kalau tumpukan hampir habis.
        private SpriteRenderer _burnIconRenderer;
        private void SyncBurnIcon(bool visible)
        {
            bool on = visible && !_isDying && _burnTurns.Count > 0;
            if (!on && _burnIconRenderer == null) return;
            if (_burnIconRenderer == null)
            {
                var go = new GameObject("BurnIcon");
                go.transform.SetParent(transform, false);
                _burnIconRenderer = go.AddComponent<SpriteRenderer>();
            }
            _burnIconRenderer.gameObject.SetActive(on);
            if (!on) return;
            Sprite sp = GetBurnIcon();
            _burnIconRenderer.sprite = sp;
            if (sp == null) { _burnIconRenderer.gameObject.SetActive(false); return; }
            _burnIconRenderer.sortingLayerID = SpriteRenderer.sortingLayerID;
            _burnIconRenderer.sortingOrder = SpriteRenderer.sortingOrder + 5;
            GridMapLoader l = GridMapLoader.Current;
            float cell = l != null && l.grid != null ? l.grid.cellSize.x : 1f;
            float parentScale = Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.x));
            const float size = 0.2f;
            float w = Mathf.Max(0.0001f, sp.bounds.size.x);
            float k = size / w / parentScale;
            _burnIconRenderer.transform.localScale = new Vector3(k, k, 1f);
            _burnIconRenderer.transform.localPosition = new Vector3((-cell * 0.5f + 0.03f + size * 0.5f) / parentScale, (cell * 0.5f - 0.14f - size * 0.5f) / parentScale, 0f);
            int minTurns = int.MaxValue;
            foreach (int t in _burnTurns) minTurns = Mathf.Min(minTurns, t);
            Color c = _burnIconRenderer.color;
            c.a = minTurns <= 1 && Mathf.Sin(Time.time * 12f) < 0f ? 0.2f : 1f;
            _burnIconRenderer.color = c;
        }
    }
}
