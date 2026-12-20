// BuildingView.cs
// Letakkan di: Assets/Scripts/Map/BuildingView.cs (folder mana pun di luar "Editor")
// Pasang komponen ini (bersama SpriteRenderer) pada prefab building yang dipakai GridMapLoader.

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using MapTools;

namespace Game.Map
{
    [RequireComponent(typeof(SpriteRenderer))]
    public class BuildingView : MonoBehaviour
    {
        public string buildingId;
        public string typeId;
        public int owner;
        public int gridX;
        public int gridY;
        public int currentHp;

        [Tooltip("ID unit yang sedang berada di dalam building ini (disembunyikan dari layer utama; ditampilkan lewat layer ke-4 saat building dipilih - implementasi menyusul).")]
        public List<string> garrisonedUnitIds = new List<string>();

        public float deathFadeDuration = 0.6f;

        [Header("Health Bar (dibuat otomatis, muncul saat HP tidak penuh)")]
        [Tooltip("Lebar health bar dalam satuan dunia (TIDAK terpengaruh skala visual building).")]
        public float healthBarWidth = 0.8f;
        [Tooltip("Tinggi health bar di atas titik tengah building, dalam satuan dunia.")]
        public float healthBarOffsetY = 0.5f;

        private UnitHealthBar _healthBar;
        private BuildingDefinition _definition;
        private bool _isDying;

        public BuildingDefinition Definition => _definition;

        private SpriteRenderer _spriteRenderer;
        public SpriteRenderer SpriteRenderer
        {
            get
            {
                if (_spriteRenderer == null) _spriteRenderer = GetComponent<SpriteRenderer>();
                return _spriteRenderer;
            }
        }

        public void Initialize(BuildingPlacement placement, BuildingDefinition definition)
        {
            buildingId = placement.id;
            typeId = placement.type;
            owner = placement.owner;
            gridX = placement.x;
            gridY = placement.y;
            garrisonedUnitIds = placement.garrison != null ? new List<string>(placement.garrison) : new List<string>();
            _definition = definition;
            currentHp = definition != null ? definition.maxHp : 0;
            _isDying = false;
            actionsRemaining = definition != null && definition.CanAttack ? Mathf.Max(1, definition.power.attackCount) : 0;

            if (definition != null)
            {
                SpriteRenderer.sprite = definition.GetSpriteForOwner(owner);
                RefreshSprite();
            }
            else
            {
                Debug.LogWarning($"[BuildingView] Building \"{buildingId}\" tipe \"{typeId}\" tidak ditemukan definisinya di GameDatabase.");
            }

            _healthBar = GetComponentInChildren<UnitHealthBar>(includeInactive: true); // kalau prefab sudah punya bar manual
            RefreshHealthBar();
        }

        /// <summary>Bar dibuat lazily saat HP pertama kali tidak penuh (skala visual sudah final saat itu) - lihat penjelasan di UnitView.RefreshHealthBar.</summary>
        private void RefreshHealthBar()
        {
            int maxHp = _definition != null ? _definition.maxHp : currentHp;

            if (_healthBar == null)
            {
                if (currentHp >= maxHp) return;
                _healthBar = UnitHealthBar.Create(transform, healthBarWidth, healthBarOffsetY);
                _healthBar.Hidden = _barHidden;
            }
            _healthBar.UpdateHealth(currentHp, maxHp, IsUnderConstruction);
        }

        /// <summary>Zirah bangunan + bonus aura sekutu di sekitarnya (aura yang menyebut kategori bangunan).</summary>
        public ArmorProfile GetEffectiveArmor()
        {
            var r = new ArmorProfile();
            if (_definition == null || _definition.armor == null) return r;
            r.vsNormal = _definition.armor.vsNormal; r.vsExplosive = _definition.armor.vsExplosive;
            foreach (AuraEffect a in UnitView.AurasForBuilding(owner, new Vector2Int(gridX, gridY), _definition.targetClass, _definition.GetSecondaryTargetClass()))
            {
                r.vsNormal += a.armorNormalDelta; r.vsExplosive += a.armorExplosiveDelta;
            }
            r.vsNormal = Mathf.Max(0, r.vsNormal); r.vsExplosive = Mathf.Max(0, r.vsExplosive);
            return r;
        }

        public TargetClass GetTargetClass() => _definition != null ? _definition.targetClass : TargetClass.Building;

        // ---------------- Ranjau: visibilitas ----------------
        /// <summary>Pasang sprite sesuai isi: varian "ada isinya" kalau punya isi dan sprite itu diisi, selain itu sprite biasa.</summary>
        public void RefreshSprite()
        {
            if (_definition == null || this == null) return;
            var c = GetComponent<GarrisonContainer>();
            Sprite s = IsUnderConstruction ? _definition.GetConstructionSpriteForOwner(owner) : null;
            if (s == null && !IsUnderConstruction) s = c != null && c.Contents.Count > 0 ? _definition.GetLoadedSpriteForOwner(owner) : null;
            bool customConstructionSprite = s != null && IsUnderConstruction;
            if (s == null) s = _definition.GetSpriteForOwner(owner);
            if (s != null) SpriteRenderer.sprite = s;

            // Tanpa sprite konstruksi khusus: bangunan yang sedang dibangun dibuat agak transparan.
            if (!_isDying)
            {
                Color col = SpriteRenderer.color;
                col.a = IsUnderConstruction && !customConstructionSprite ? 0.6f : 1f;
                SpriteRenderer.color = col;
            }
        }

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
        private UnitInteractionController _viewerSource;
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
            if (_viewerSource == null) _viewerSource = FindAnyObjectByType<UnitInteractionController>();
            int viewer = _viewerSource != null ? _viewerSource.activeOwner : owner;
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

        // ---------------- Tampilan terakhir yang terlihat (fog of war) ----------------
        private struct LastSeen { public Sprite sprite; public Color color; public bool flipX; }
        private readonly Dictionary<int, LastSeen> _snaps = new Dictionary<int, LastSeen>();
        private SpriteRenderer _ghost;

        private void SetGhost(LastSeen s)
        {
            if (_ghost == null)
            {
                var go = new GameObject("FogLastSeen");
                go.transform.SetParent(transform, false);
                _ghost = go.AddComponent<SpriteRenderer>();
                _ghost.sortingLayerID = SpriteRenderer.sortingLayerID;
                _ghost.sortingOrder = SpriteRenderer.sortingOrder;
                _ghost.sharedMaterial = SpriteRenderer.sharedMaterial;
            }
            _ghost.sprite = s.sprite; _ghost.color = s.color; _ghost.flipX = s.flipX;
        }

        private void OnDestroy()
        {
            // Hancur saat tertutup fog: pemain yang menyimpan tampilan terakhir tetap melihat bangunannya sampai sel itu terlihat lagi.
            if (_snaps.Count == 0 || !FogOfWar.Active || !gameObject.scene.isLoaded) return;
            foreach (var kv in _snaps)
                FogOfWar.AddOrphan(kv.Key, new Vector2Int(gridX, gridY), kv.Value.sprite, kv.Value.color, kv.Value.flipX, transform.position, transform.lossyScale, SpriteRenderer.sortingLayerID, SpriteRenderer.sortingOrder);
        }

        // ---------------- Clear mines (vanishing) & Sweep out ----------------
        public int vanishTurnsLeft;
        public int vanishOwner = -1;
        public int sweepOutTurnsLeft;

        /// <summary>Jatah serang bangunan bersenjata giliran ini (diisi ulang di awal giliran pemilik).</summary>
        public int actionsRemaining;
        public int MaxActions => _definition != null && _definition.CanAttack ? Mathf.Max(1, _definition.power.attackCount) : 0;
        public void ResetActions() { actionsRemaining = MaxActions; }

        public bool IsSweepOutActive => sweepOutTurnsLeft > 0;
        /// <summary>Icon & nama efek sweep out (dari ability) untuk ditampilkan di panel info selama efek aktif.</summary>
        public Sprite SweepOutIcon { get; private set; }
        public string SweepOutName { get; private set; }

        /// <summary>Efek vanishing: setelah N giliran pemberinya, bangunan kehilangan semua nyawa (dipakai clear mines).</summary>
        public void StartVanishing(int turns, int byOwner)
        {
            if (_isDying || vanishTurnsLeft > 0) return;
            vanishTurnsLeft = Mathf.Max(1, turns);
            vanishOwner = byOwner;
        }

        /// <summary>Sweep out: semua unit di dalam langsung terbunuh; unit yang masuk selama efek aktif juga terbunuh.</summary>
        public void StartSweepOut(int turns, int byOwner, Sprite icon = null, string effectName = null)
        {
            if (_isDying) return;
            SweepOutIcon = icon;
            SweepOutName = string.IsNullOrEmpty(effectName) ? "Sweep out" : effectName;
            sweepOutTurnsLeft = Mathf.Max(1, turns);
            _sweepOwner = byOwner;
            var gc = GetComponent<GarrisonContainer>();
            if (gc != null) gc.KillAllContents();
        }
        private int _sweepOwner = -1;

        /// <summary>Dipanggil TurnManager di awal giliran 'activeOwner': kurangi efek yang diberikan pemain itu.</summary>
        public void OnTurnStartOf(int activeOwner)
        {
            if (_isDying) return;
            if (owner == activeOwner) ResetActions();
            if (sweepOutTurnsLeft > 0 && _sweepOwner == activeOwner) sweepOutTurnsLeft--;
            if (vanishTurnsLeft > 0 && vanishOwner == activeOwner)
            {
                vanishTurnsLeft--;
                if (vanishTurnsLeft <= 0)
                {
                    GridMapLoader loader = GridMapLoader.Current;
                    TakeDamage(currentHp);
                    if (loader != null) loader.RemoveBuilding(this, new Vector2Int(gridX, gridY));
                }
            }
        }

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

        // ---------------- Bangunan penyerang yang jatah serangnya habis digelapkan (giliran pemiliknya) ----------------
        [Tooltip("Kecerahan sprite bangunan penyerang yang tidak punya aksi tersisa (1 = tanpa efek).")]
        [Range(0.3f, 1f)] public float spentBrightness = 0.65f;
        private bool _spentTinted;
        private Color _preSpentColor, _spentAppliedColor;

        public bool HasNothingLeftToDo => !_isDying && _definition != null && _definition.CanAttack && !IsUnderConstruction && !IsMine && currentHp > 0
            && (actionsRemaining <= 0 || !HasAttackTargetCached());

        /// <summary>Ada target musuh yang terlihat dalam jangkauan serang (dipakai daftar 'unit belum digunakan').</summary>
        public bool HasVisibleAttackTarget => HasAttackTargetCached();

        private float _tgtTime = -10f; private bool _tgtCached = true; private int _tgtKey = -1;
        private bool HasAttackTargetCached()
        {
            int key = actionsRemaining * 31 + 1;
            if (key == _tgtKey && Time.time - _tgtTime < 0.5f) return _tgtCached;
            _tgtKey = key; _tgtTime = Time.time;
            _tgtCached = true;
            GridMapLoader loader = GridMapLoader.Current;
            if (loader == null || loader.CurrentMapData == null || _definition.power == null) return true;
            var data = loader.CurrentMapData;
            _tgtCached = false;
            foreach (Vector2Int c in AttackRangeCalculator.GetAttackableTiles(new Vector2Int(gridX, gridY), _definition.power.minAttackRange, _definition.power.maxAttackRange, data.mapWidth, data.mapHeight))
            {
                UnitView u = loader.GetUnitAt(c);
                if (u != null) { if (u.owner != owner && u.currentHp > 0 && u.IsVisibleTo(owner)) { _tgtCached = true; break; } continue; }
                BuildingView b = loader.GetBuildingAt(c);
                if (b == null || b == this || b.owner == owner || b.currentHp <= 0 || b.IsMine || !b.IsVisibleTo(owner)) continue;
                if (b.Definition != null && b.Definition.IsTownCenter)
                {
                    var gc = b.GetComponent<GarrisonContainer>();
                    if (gc == null || gc.Contents.Count == 0) continue;
                }
                _tgtCached = true; break;
            }
            return _tgtCached;
        }
        public bool IsSpentVisual => _spentTinted;

        private void UpdateSpentTint()
        {
            if (SpriteRenderer == null || _isDying) return;
            if (_viewerSource == null) _viewerSource = FindAnyObjectByType<UnitInteractionController>();
            bool myTurn = _viewerSource != null && _viewerSource.activeOwner == owner;
            bool spent = myTurn && HasNothingLeftToDo && !_pulsing;
            Color cur = SpriteRenderer.color;
            if (spent)
            {
                if (_spentTinted && cur == _spentAppliedColor) return;
                _preSpentColor = cur;
                _spentAppliedColor = new Color(cur.r * spentBrightness, cur.g * spentBrightness, cur.b * spentBrightness, cur.a);
                SpriteRenderer.color = _spentAppliedColor;
                _spentTinted = true;
            }
            else if (_spentTinted)
            {
                _spentTinted = false;
                if (cur == _spentAppliedColor) SpriteRenderer.color = _preSpentColor;
            }
        }

        /// <summary>Bangunan pembersih terrain object memiliki efek status 'Vanishing' (tanpa durasi, hanya icon berkedip).</summary>
        public bool IsVanishingStatus => !_isDying && _definition != null && _definition.clearsTerrainObject;

        private SpriteRenderer _vanishIconRenderer;
        private void SyncVanishIcon(bool visible)
        {
            bool on = visible && IsVanishingStatus;
            if (!on && _vanishIconRenderer == null) return;
            if (_vanishIconRenderer == null)
            {
                var go = new GameObject("VanishIcon");
                go.transform.SetParent(transform, false);
                _vanishIconRenderer = go.AddComponent<SpriteRenderer>();
            }
            _vanishIconRenderer.gameObject.SetActive(on);
            if (!on) return;
            GridMapLoader dbl = GridMapLoader.Current;
            Sprite sp = dbl != null && dbl.database != null ? dbl.database.vanishingIcon : null;
            _vanishIconRenderer.sprite = sp;
            if (sp == null) { _vanishIconRenderer.gameObject.SetActive(false); return; }
            _vanishIconRenderer.sortingLayerID = SpriteRenderer.sortingLayerID;
            _vanishIconRenderer.sortingOrder = SpriteRenderer.sortingOrder + 5;
            GridMapLoader l = GridMapLoader.Current;
            float cell = l != null && l.grid != null ? l.grid.cellSize.x : 1f;
            float parentScale = Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.x));
            const float size = 0.2f;
            float k = size / Mathf.Max(0.0001f, sp.bounds.size.x) / parentScale;
            _vanishIconRenderer.transform.localScale = new Vector3(k, k, 1f);
            float slot = ((_burnTurns.Count > 0 ? 1 : 0) + (IsSweepOutActive ? 1 : 0)) * (size + 0.02f);
            _vanishIconRenderer.transform.localPosition = new Vector3((-cell * 0.5f + 0.03f + size * 0.5f + slot) / parentScale, (cell * 0.5f - 0.14f - size * 0.5f) / parentScale, 0f);
            Color c = _vanishIconRenderer.color;
            c.a = Mathf.Sin(Time.time * 6f) < 0f ? 0.2f : 1f; // tanpa durasi: hanya berkedip
            _vanishIconRenderer.color = c;
        }

        // Icon sweep out di map (di sebelah icon burning bila keduanya aktif).
        private SpriteRenderer _sweepIconRenderer;
        private void SyncSweepIcon(bool visible)
        {
            bool on = visible && !_isDying && IsSweepOutActive;
            if (!on && _sweepIconRenderer == null) return;
            if (_sweepIconRenderer == null)
            {
                var go = new GameObject("SweepOutIcon");
                go.transform.SetParent(transform, false);
                _sweepIconRenderer = go.AddComponent<SpriteRenderer>();
            }
            _sweepIconRenderer.gameObject.SetActive(on);
            if (!on) return;
            Sprite sp = SweepOutIcon;
            _sweepIconRenderer.sprite = sp;
            if (sp == null) { _sweepIconRenderer.gameObject.SetActive(false); return; }
            _sweepIconRenderer.sortingLayerID = SpriteRenderer.sortingLayerID;
            _sweepIconRenderer.sortingOrder = SpriteRenderer.sortingOrder + 5;
            GridMapLoader l = GridMapLoader.Current;
            float cell = l != null && l.grid != null ? l.grid.cellSize.x : 1f;
            float parentScale = Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.x));
            const float size = 0.2f;
            float w = Mathf.Max(0.0001f, sp.bounds.size.x);
            float k = size / w / parentScale;
            _sweepIconRenderer.transform.localScale = new Vector3(k, k, 1f);
            float slot = _burnTurns.Count > 0 ? size + 0.02f : 0f; // geser ke kanan kalau icon burning juga tampil
            _sweepIconRenderer.transform.localPosition = new Vector3((-cell * 0.5f + 0.03f + size * 0.5f + slot) / parentScale, (cell * 0.5f - 0.14f - size * 0.5f) / parentScale, 0f);
            Color c = _sweepIconRenderer.color;
            c.a = sweepOutTurnsLeft <= 1 && Mathf.Sin(Time.time * 12f) < 0f ? 0.2f : 1f;
            _sweepIconRenderer.color = c;
        }

        /// <summary>Jumlah tumpukan burning aktif. Mengisi nilai (load game) membuat sejumlah tumpukan dengan durasi penuh.</summary>
        public int burningStacks
        {
            get => _burnTurns.Count;
            set { _burnTurns.Clear(); for (int i = 0; i < Mathf.Max(0, value); i++) _burnTurns.Add(BurnDuration); }
        }

        /// <summary>Pulihkan burning dari save: sisa durasi tiap tumpukan + efek (untuk persen damage & icon).</summary>
        public void RestoreBurning(System.Collections.Generic.List<int> turns, StatusEffectData effect)
        {
            _burnTurns.Clear();
            if (turns != null) foreach (int t in turns) if (t > 0) _burnTurns.Add(t);
            BurnEffect = effect;
            _burnPercentOfMaxHp = effect != null && _burnTurns.Count > 0 ? effect.burnPercentOfMaxHp : 0f;
        }

        /// <summary>Sisa durasi tiap tumpukan (hanya baca).</summary>
        public System.Collections.Generic.IReadOnlyList<int> BurnTurnsRemaining => _burnTurns;

        /// <summary>Tambah 1 tumpukan burning baru (durasi 3 giliran sendiri-sendiri).</summary>
        public void AddBurning(StatusEffectData effect)
        {
            if (effect == null || effect.burnPercentOfMaxHp <= 0f || _isDying) return;
            _burnTurns.Add(BurnDuration);
            _burnPercentOfMaxHp = Mathf.Max(_burnPercentOfMaxHp, effect.burnPercentOfMaxHp);
            BurnEffect = effect;
        }

        /// <summary>Damage burning per giliran (tidak mengubah durasi): tumpukan x persen HP maks (minimal 1 per tumpukan).</summary>
        public int GetBurnDamagePerTurn()
        {
            if (_burnTurns.Count == 0 || _definition == null) return 0;
            int perStack = Mathf.Max(1, Mathf.CeilToInt(_definition.maxHp * (_burnPercentOfMaxHp > 0f ? _burnPercentOfMaxHp : 20f) / 100f));
            return perStack * _burnTurns.Count;
        }

        /// <summary>Dipanggil di akhir giliran pemilik: hitung damage semua tumpukan, lalu kurangi durasi tiap tumpukan (yang habis dibuang).</summary>
        public int TickBurning()
        {
            int dmg = GetBurnDamagePerTurn();
            for (int i = _burnTurns.Count - 1; i >= 0; i--)
            {
                _burnTurns[i]--;
                if (_burnTurns[i] <= 0) _burnTurns.RemoveAt(i);
            }
            if (_burnTurns.Count == 0) _burnPercentOfMaxHp = 0f;
            return dmg;
        }

        /// <summary>Perbaikan bangunan: tambah HP (maks sampai HP penuh) DAN hilangkan SEMUA tumpukan burning. Dipanggil sistem repair nanti.</summary>
        public void Repair(int healAmount)
        {
            if (_isDying) return;
            int maxHp = _definition != null ? _definition.maxHp : currentHp;
            currentHp = Mathf.Min(maxHp, currentHp + Mathf.Max(0, healAmount));
            _burnTurns.Clear();
            _burnPercentOfMaxHp = 0f;
            RefreshHealthBar();
        }

        /// <summary>Set HP langsung (load game) + perbarui health bar.</summary>
        public void SetHp(int hp)
        {
            currentHp = hp;
            RefreshHealthBar();
        }

        /// <summary>Hapus bangunan seketika (tombol delete): isi garrison dilepas seperti saat bangunan hancur; sprite memudar lalu dihancurkan.</summary>
        public void Kill()
        {
            if (_isDying) return;
            currentHp = 0;
            RefreshHealthBar();
            _isDying = true;
            var carrier = GetComponent<GarrisonContainer>();
            if (carrier != null) carrier.ReleaseOnCarrierDeath(new Vector2Int(gridX, gridY));
            CollapseBridgeUnder();
            StartCoroutine(FadeAndDestroy());
        }

        // Jembatan hancur: unit yang berdiri di atasnya jatuh ke air (mati) kalau terrain di bawahnya tidak bisa dimasuki.
        private void CollapseBridgeUnder()
        {
            if (!IsBridge) return;
            GridMapLoader loader = GridMapLoader.Current;
            if (loader == null || loader.database == null || loader.CurrentMapData == null) return;
            var cell = new Vector2Int(gridX, gridY);
            UnitView u = loader.GetUnitAt(cell);
            if (u == null) return;
            var d = loader.CurrentMapData;
            string baseId = d.baseTerrain[cell.y][cell.x];
            string objId = d.terrainObjects != null && cell.y < d.terrainObjects.Count ? d.terrainObjects[cell.y][cell.x] : "";
            if (!loader.database.ResolveMovement(baseId, objId, u.GetCategory()).canEnter)
            {
                loader.RemoveUnit(u, cell);
                u.Kill();
            }
        }

        public void TakeDamage(int amount)
        {
            if (_isDying || amount <= 0) return;
            if (IsUnderConstruction) amount = Mathf.CeilToInt(amount * DamageTakenMultiplier);

            currentHp = Mathf.Max(0, currentHp - amount);
            RefreshHealthBar();

            if (currentHp <= 0)
            {
                _isDying = true;
                var carrier = GetComponent<GarrisonContainer>();
                if (carrier != null) carrier.ReleaseOnCarrierDeath(new Vector2Int(gridX, gridY));
                CollapseBridgeUnder();
                StartCoroutine(FadeAndDestroy());
            }
        }

        private IEnumerator FadeAndDestroy()
        {
            Color startColor = SpriteRenderer.color;
            float t = 0f;
            while (t < deathFadeDuration)
            {
                t += Time.deltaTime;
                float alpha = Mathf.Lerp(startColor.a, 0f, t / deathFadeDuration);
                SpriteRenderer.color = new Color(startColor.r, startColor.g, startColor.b, alpha);
                yield return null;
            }
            Destroy(gameObject);
        }
    }
}