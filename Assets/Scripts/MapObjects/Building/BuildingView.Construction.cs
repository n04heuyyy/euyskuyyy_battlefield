// BuildingView.Construction.cs
// Bagian dari BuildingView (partial): konstruksi bangunan.

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using MapTools;

namespace Game.Map
{
    public partial class BuildingView
    {
        // ---------------- Konstruksi ----------------
        /// <summary>True selama bangunan masih dibangun: belum bisa produksi / riset / garrison, dan menerima damage lebih besar.</summary>
        public bool IsUnderConstruction { get; private set; }

        /// <summary>Mulai konstruksi (setelah diletakkan): HP awal 1. Pembangunan dilanjutkan lewat AddConstruction.</summary>
        public void BeginConstruction()
        {
            if (_definition == null || _isDying) return;
            IsUnderConstruction = true;
            currentHp = 1;
            RefreshHealthBar();
            RefreshSprite();
        }

        /// <summary>Pulihkan status konstruksi dari save.</summary>
        public void SetUnderConstruction(bool value)
        {
            IsUnderConstruction = value;
            RefreshSprite();
            RefreshHealthBar(); // warna bar abu-abu khas konstruksi ikut dipulihkan
        }

        /// <summary>Satu aksi membangun oleh unit dengan daya buat tertentu. Mengembalikan HP yang bertambah. Selesai saat HP penuh.</summary>
        public int AddConstruction(float builderPower)
        {
            if (!IsUnderConstruction || _isDying || _definition == null) return 0;
            int before = currentHp;
            currentHp = Mathf.Min(_definition.maxHp, currentHp + _definition.GetConstructGain(builderPower));
            if (currentHp >= _definition.maxHp) IsUnderConstruction = false;
            RefreshHealthBar();
            RefreshSprite();
            int gained = currentHp - before;
            if (!IsUnderConstruction && _definition.becomesTerrainObject != null)
            {
                CompleteIntoTerrainObject();
                return gained;
            }
            if (!IsUnderConstruction && _definition.clearsTerrainObject)
            {
                // Bangunan pembersih terrain: selesai dibangun -> terrain object di sel ini dan bangunannya sendiri lenyap.
                GridMapLoader loader = GridMapLoader.Current;
                if (loader != null)
                {
                    loader.ClearTerrainObjectAt(gridX, gridY);
                    loader.RemoveBuilding(this, new Vector2Int(gridX, gridY));
                }
                Kill();
            }
            return gained;
        }

        /// <summary>Tahap pembangunan terrain object selesai: bangunan ini lenyap seketika dan sel berganti menjadi terrain object (netral).</summary>
        public void CompleteIntoTerrainObject()
        {
            if (_isDying || _definition == null || _definition.becomesTerrainObject == null) return;
            _isDying = true;
            IsUnderConstruction = false;
            GridMapLoader loader = GridMapLoader.Current;
            if (loader != null)
            {
                loader.RemoveBuilding(this, new Vector2Int(gridX, gridY));
                loader.PlaceTerrainObjectAt(gridX, gridY, _definition.becomesTerrainObject.id);
            }
            SpriteRenderer.enabled = false;
            if (_healthBar != null) _healthBar.Hidden = true;
            Destroy(gameObject);
        }

        /// <summary>Pengali damage akhir: bangunan yang sedang dibangun menerima damage sebesar constructAffinity/100 kali lebih banyak (armor tetap berlaku).</summary>
        public float DamageTakenMultiplier => IsUnderConstruction && _definition != null ? Mathf.Max(1f, _definition.constructAffinityPercent / 100f) : 1f;

        /// <summary>Perbaikan oleh unit: HP pulih = daya buat x mend affinity bangunan / 100 (minimal 1). Mengembalikan HP yang bertambah.</summary>
        public int RepairBy(float builderPower)
        {
            if (IsUnderConstruction || _isDying || _definition == null) return 0;
            int before = currentHp;
            Repair(Mathf.Max(1, Mathf.RoundToInt(builderPower * _definition.mendAffinityPercent / 100f)));
            return currentHp - before;
        }

        public bool IsMine => _definition != null && _definition.isMine;
        public bool IsBridge => _definition != null && _definition.isBridge;
        /// <summary>Ranjau / jembatan: unit (siapa pun pemiliknya) boleh menempati dan melewati sel ini.</summary>
        public bool IsWalkable => _definition != null && _definition.IsWalkable;
        public bool IsWalkableFor(UnitCategory category) => _definition != null && _definition.IsWalkableFor(category);
        public bool IsCapturable => _definition != null && _definition.IsCapturable && !IsMine;

        /// <summary>Direbut: pemilik berganti, sprite tim diperbarui, produksi/riset dibatalkan, isi garnisun (milik pemilik lama) dikeluarkan tidak ditangani di sini.</summary>
        public void Capture(int newOwner)
        {
            if (newOwner == owner) return;
            var q = GetComponent<ProductionQueue>();
            if (q != null) q.ClearAll();
            owner = newOwner;
            RefreshSprite();
        }
        public TargetClass? GetSecondaryTargetClass() => _definition != null ? _definition.GetSecondaryTargetClass() : null;
        private float _nextVisCheck;

        /// <summary>Apakah bangunan ini terlihat oleh pemain 'viewer'. Ranjau tersembunyi dari musuh kecuali ada pengintai aktif miliknya dalam jangkauan.</summary>
        public bool IsVisibleTo(int viewer)
        {
            if (!GameSession.AreAllies(owner, viewer) && FogOfWar.Active && !FogOfWar.CanSeeBuilding(viewer, this)) return false; // fog of war
            if (!IsMine || _definition == null || !_definition.hiddenFromEnemies || GameSession.AreAllies(owner, viewer)) return true;
            GridMapLoader loader = GridMapLoader.Current;
            if (loader == null) return false;
            foreach (UnitView u in loader.GetAllUnits())
            {
                if (u == null || u.owner != viewer || u.currentHp <= 0 || u.IsGarrisoned || u.Definition == null || !u.Definition.detectsStealthUnits) continue;
                int dist = Mathf.Abs(u.gridX - gridX) + Mathf.Abs(u.gridY - gridY);
                if (dist <= u.GetEffectiveVisionRange()) return true;
            }
            // Unit tanpa tag pendeteksi tetap melihat ranjau yang bersebelahan dengannya.
            foreach (UnitView u in loader.GetAllUnits())
            {
                if (u == null || u.owner != viewer || u.currentHp <= 0 || u.IsGarrisoned) continue;
                if (Mathf.Abs(u.gridX - gridX) + Mathf.Abs(u.gridY - gridY) <= 1) return true;
            }
            return false;
        }

        private bool _pulsing;

        private void Update()
        {
            // Efek vanishing (ranjau yang akan hilang giliran depan / bangunan pembersih terrain): sprite berdenyut.
            bool vanishing = !_isDying && _definition != null && vanishTurnsLeft > 0; // pembersih terrain: tidak berkedip di sprite, tandanya icon status 'Vanishing' (SyncVanishIcon)
            if (vanishing)
            {
                _pulsing = true;
                Color pc = SpriteRenderer.color;
                pc.a = Mathf.Lerp(0.3f, 1f, (Mathf.Sin(Time.unscaledTime * 5f) + 1f) * 0.5f);
                SpriteRenderer.color = pc;
            }
            else if (_pulsing) { _pulsing = false; if (!_isDying) RefreshSprite(); }

        }

        private int _lastViewer = -99;
        private bool _barHidden;

        // Dihitung di LateUpdate (setelah pergantian giliran diproses) dan langsung saat pemain aktif berganti, supaya tidak berkedip.
        private void LateUpdate()
        {
            SyncBurnIcon(!_barHidden);
            SyncSweepIcon(!_barHidden);
            SyncVanishIcon(!_barHidden);
            UpdateSpentTint();
            if (!IsMine && !FogOfWar.Active) return;
            int viewer = SceneRefs.ViewerOwner(owner);
            if (viewer == _lastViewer && Time.unscaledTime < _nextVisCheck) return;
            _lastViewer = viewer;
            _nextVisCheck = Time.unscaledTime + 0.2f;
            if (_isDying) return;
            bool visible = IsVisibleTo(viewer);
            bool showReal = visible;
            bool showGhost = false;
            if (FogOfWar.Active && !GameSession.AreAllies(owner, viewer))
            {
                int key = FogOfWar.KeyOf(viewer);
                if (visible && FogOfWar.IsLive(viewer, this))
                {
                    _snaps[key] = new LastSeen { sprite = SpriteRenderer.sprite, color = SpriteRenderer.color, flipX = SpriteRenderer.flipX }; // keadaan terbaru yang terlihat
                }
                else if (visible)
                {
                    // Tidak terlihat sekarang tapi pernah terlihat / TC awal: tampilkan keadaan terakhir, bukan keadaan sebenarnya.
                    if (!_snaps.ContainsKey(key) && FogOfWar.IsStartTownCenter(this))
                        _snaps[key] = new LastSeen { sprite = SpriteRenderer.sprite, color = SpriteRenderer.color, flipX = SpriteRenderer.flipX };
                    if (_snaps.TryGetValue(key, out LastSeen snap) && snap.sprite != null) { showGhost = true; showReal = false; SetGhost(snap); }
                }
            }
            if (!showGhost && _ghost != null) _ghost.enabled = false;
            if (showGhost && _ghost != null) _ghost.enabled = true;
            SpriteRenderer.enabled = showReal;
            _barHidden = !showReal;
            if (_healthBar != null) _healthBar.Hidden = _barHidden;
        }
    }
}
