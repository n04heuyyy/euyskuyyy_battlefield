// UnitView.Stealth.cs
// Bagian dari UnitView (partial): visibilitas stealth (isStealthUnit).

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using MapTools;

namespace Game.Map
{
    public partial class UnitView
    {
        // ---------------- Stealth (isStealthUnit) ----------------
        private float _nextStealthCheck;
        private int _lastViewer = -99;
        private bool _barHidden;
        private bool _stealthHidden;
        private readonly System.Collections.Generic.List<Canvas> _stealthCanvases = new System.Collections.Generic.List<Canvas>();
        private readonly System.Collections.Generic.List<Renderer> _stealthDisabled = new System.Collections.Generic.List<Renderer>();

        /// <summary>
        /// Unit pengintai (isStealthUnit) hanya terlihat oleh pemiliknya, atau oleh lawan yang punya unit (di luar garrison)
        /// bersebelahan ORTOGONAL dengannya (diagonal tidak terhitung), atau unit bertag detectsStealthUnits dalam jarak visionRange-nya.
        /// </summary>
        public bool IsVisibleTo(int viewer)
        {
            if (!GameSession.AreAllies(owner, viewer) && FogOfWar.Active && !FogOfWar.CanSeeUnit(viewer, this)) return false; // fog of war
            if (Definition == null || GameSession.AreAllies(owner, viewer)) return true;
            if (!Definition.isStealthUnit && !IsCamouflaged()) return true;
            if (IsGarrisoned) return false;
            GridMapLoader loader = GridMapLoader.Current;
            if (loader == null) return true;
            foreach (UnitView u in loader.GetAllUnits())
            {
                if (u == null || u == this || u.owner != viewer || u.currentHp <= 0 || u.IsGarrisoned || u.Definition == null) continue;
                int dist = Mathf.Abs(u.gridX - gridX) + Mathf.Abs(u.gridY - gridY);
                if (dist == 1) return true; // bersebelahan SECARA ORTOGONAL (atas/bawah/kiri/kanan); diagonal tidak dihitung
                if (u.Definition.detectsStealthUnits && dist <= u.GetEffectiveVisionRange()) return true;
            }
            return false;
        }

        /// <summary>Infanteri di atas terrain object kamuflase (forest/mountain) dari teknologi pemiliknya.</summary>
        private bool IsCamouflaged()
        {
            if (Definition == null || Definition.category != UnitCategory.Infantry || IsGarrisoned || ResearchManager.Instance == null) return false;
            GridMapLoader loader = GridMapLoader.Current;
            var data = loader != null ? loader.CurrentMapData : null;
            if (data == null || data.terrainObjects == null || gridY < 0 || gridY >= data.terrainObjects.Count) return false;
            var row = data.terrainObjects[gridY];
            if (row == null || gridX < 0 || gridX >= row.Count || string.IsNullOrEmpty(row[gridX])) return false;
            string objId = row[gridX];
            string mainCat = objId;
            GameDatabase db = GameRules.Current != null ? GameRules.Current.database : null;
            if (db == null && loader != null) db = loader.database;
            TerrainObjectDefinition od = db != null ? db.GetTerrainObject(objId) : null;
            if (od != null) mainCat = od.MainCategory; // cocokkan lewat kategori utama, bukan id object
            foreach (TechnologyDefinition t in ResearchManager.Instance.GetCompleted(owner))
                if (t != null && t.camouflageTerrainObjectIds != null && (t.camouflageTerrainObjectIds.Contains(mainCat) || t.camouflageTerrainObjectIds.Contains(objId))) return true;
            return false;
        }

        private void UpdateStealthVisibility()
        {
            if (Definition == null) return;
            int viewer = SceneRefs.ViewerOwner(owner);
            if (viewer == _lastViewer && Time.unscaledTime < _nextStealthCheck) return; // pergantian pemain aktif = cek langsung
            _lastViewer = viewer;
            _nextStealthCheck = Time.unscaledTime + 0.15f;
            bool visible = IsVisibleTo(viewer);
            if (_healthBar != null) _healthBar.Hidden = !visible;
            _barHidden = !visible;
            if (!visible)
            {
                if (!_stealthHidden) { _stealthHidden = true; _stealthDisabled.Clear(); }
                foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
                    if (r.enabled) { r.enabled = false; if (!_stealthDisabled.Contains(r)) _stealthDisabled.Add(r); }
                foreach (Canvas cv in GetComponentsInChildren<Canvas>(true)) // health bar / teks berbasis Canvas
                    if (cv.enabled) { cv.enabled = false; if (!_stealthCanvases.Contains(cv)) _stealthCanvases.Add(cv); }
            }
            else if (_stealthHidden)
            {
                _stealthHidden = false;
                foreach (Renderer r in _stealthDisabled) if (r != null) r.enabled = true;
                _stealthDisabled.Clear();
                foreach (Canvas cv in _stealthCanvases) if (cv != null) cv.enabled = true;
                _stealthCanvases.Clear();
            }
        }
    }
}
