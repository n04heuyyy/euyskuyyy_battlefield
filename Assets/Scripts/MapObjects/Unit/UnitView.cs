// UnitView.cs
// Letakkan di: Assets/Scripts/Map/UnitView.cs (folder mana pun di luar "Editor")
// Pasang komponen ini (bersama SpriteRenderer) pada prefab unit yang dipakai GridMapLoader.
// Health bar dibuat OTOMATIS saat unit pertama kali terkena damage (lihat RefreshHealthBar).
// Opsional: kalau prefab sudah punya child dengan komponen UnitHealthBar, yang itu yang dipakai.

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using MapTools;

namespace Game.Map
{
    [RequireComponent(typeof(SpriteRenderer))]
    public partial class UnitView : MonoBehaviour
    {
        public string unitId;
        public string typeId;
        public int owner;
        public int gridX;
        public int gridY;
        public int currentHp;

        [Tooltip("Sudah bergerak di giliran ini (di-reset lewat ResetTurnState()).")]
        public bool hasMovedThisTurn;
        [Tooltip("Sisa aksi serang di giliran ini (di-reset lewat ResetTurnState()).")]
        public int actionsRemaining;

        [Tooltip("Durasi fade out saat HP habis, dalam detik.")]
        public float deathFadeDuration = 0.6f;

        [Header("Health Bar (dibuat otomatis, muncul saat HP tidak penuh)")]
        [Tooltip("Lebar health bar dalam satuan dunia (TIDAK terpengaruh skala visual unit).")]
        public float healthBarWidth = 0.8f;
        [Tooltip("Tinggi health bar di atas titik tengah unit, dalam satuan dunia (0.5 = kira-kira di batas atas sel). Naikkan/turunkan sesuai proporsi sprite unit.")]
        [SerializeField] private float healthBarOffsetY = 0.5f;

        private UnitDefinition _definition;
        private bool _facingRight = true;
        private bool _isDying;

        private SpriteRenderer _spriteRenderer;
        public SpriteRenderer SpriteRenderer
        {
            get
            {
                if (_spriteRenderer == null) _spriteRenderer = GetComponent<SpriteRenderer>();
                return _spriteRenderer;
            }
        }

        private UnitHealthBar _healthBar;

        public UnitDefinition Definition => _definition;

        public void Initialize(UnitPlacement placement, UnitDefinition definition)
        {
            unitId = placement.id;
            typeId = placement.type;
            owner = placement.owner;
            gridX = placement.x;
            gridY = placement.y;
            _definition = definition;
            currentHp = definition != null ? definition.maxHp : 0;
            hasMovedThisTurn = false;
            actionsRemaining = definition != null ? Mathf.Max(1, definition.power.attackCount) : 1;
            _isDying = false;
            IsGarrisoned = false;

            if (definition != null)
            {
                SpriteRenderer.sprite = definition.GetSpriteForOwner(owner);
                RefreshSprite();
            }
            else
            {
                Debug.LogWarning($"[UnitView] Unit \"{unitId}\" tipe \"{typeId}\" tidak ditemukan definisinya di GameDatabase.");
            }

            _healthBar = GetComponentInChildren<UnitHealthBar>(includeInactive: true); // kalau prefab sudah punya bar manual
            RefreshHealthBar();

            s_auraSources.Remove(this);
            if (definition != null && definition.activeEffects != null && definition.activeEffects.Count > 0)
                s_auraSources.Add(this);
        }

        private void OnDestroy() { s_auraSources.Remove(this); s_peeking.Remove(this); }

        /// <summary>Upgrade teknologi: ganti definisi unit (tipe, sprite, stat maks). Rasio HP dipertahankan.</summary>
        public void ChangeDefinition(UnitDefinition newDefinition)
        {
            if (newDefinition == null || newDefinition == _definition) return;
            float ratio = _definition != null && GetMaxHp() > 0 ? (float)currentHp / GetMaxHp() : 1f;
            _definition = newDefinition;
            typeId = newDefinition.id;
            currentHp = Mathf.Clamp(Mathf.CeilToInt(GetMaxHp() * ratio), 1, GetMaxHp());
            RefreshSprite();

            s_auraSources.Remove(this);
            if (newDefinition.activeEffects != null && newDefinition.activeEffects.Count > 0) s_auraSources.Add(this);
            RefreshHealthBar();
        }

        /// <summary>Pasang sprite sesuai definisi: varian "ada isinya" kalau punya isi dan sprite itu diisi, selain itu sprite biasa.</summary>
        public void RefreshSprite()
        {
            if (_definition == null || this == null) return;
            var c = GetComponent<GarrisonContainer>();
            Sprite s = c != null && c.Contents.Count > 0 ? _definition.GetLoadedSpriteForOwner(owner) : null;
            if (s == null) s = _definition.GetSpriteForOwner(owner);
            if (s != null) SpriteRenderer.sprite = s;
        }

        /// <summary>True kalau unit ini sedang berada di dalam building / unit pembawa (tersembunyi, tidak di map).</summary>
        public bool IsGarrisoned { get; private set; }

        /// <summary>Container (building / unit pembawa) tempat unit ini berada, null kalau di map.</summary>
        public GarrisonContainer Carrier { get; set; }

        public void SetGarrisoned(bool value)
        {
            IsGarrisoned = value;
            IsPeeking = false;
            s_peeking.Remove(this);
            RestorePeekScale();
            gameObject.SetActive(!value);
        }

        // ---- "Mengintip": unit di dalam garrison ditampilkan sementara di depan pembawanya (unit baru jadi / unit yang dipilih lewat slot) ----
        private static readonly List<UnitView> s_peeking = new List<UnitView>();
        public bool IsPeeking { get; private set; }

        /// <summary>Offset tampilan unit yang mengintip, relatif terhadap posisi pembawa (di depan = sedikit ke bawah).</summary>
        public Vector3 PeekOffset => new Vector3(0f, -0.12f * cellWorldSize, 0f);

        // Unit yang mengintip diperkecil supaya muat di dalam kotak sel pembawanya.
        private const float PeekScale = 1f; // ukuran sama seperti unit biasa di map
        private bool _peekScaled;
        private Vector3 _peekBaseScale;

        private void RestorePeekScale()
        {
            if (_peekSortDelta != 0)
            {
                foreach (SpriteRenderer r in GetComponentsInChildren<SpriteRenderer>(true)) r.sortingOrder -= _peekSortDelta;
                _peekSortDelta = 0;
            }
            if (!_peekScaled) return;
            transform.localScale = _peekBaseScale;
            _peekScaled = false;
        }

        // Unit yang mengintip digambar DI DEPAN sprite pembawanya (urutan render dinaikkan sementara).
        private int _peekSortDelta;
        private void BringInFrontOfCarrier()
        {
            if (_peekSortDelta != 0 || Carrier == null) return;
            int carrierMax = int.MinValue;
            foreach (SpriteRenderer r in Carrier.GetComponentsInChildren<SpriteRenderer>(true)) carrierMax = Mathf.Max(carrierMax, r.sortingOrder);
            int delta = carrierMax - SpriteRenderer.sortingOrder + 1;
            if (delta <= 0) return;
            foreach (SpriteRenderer r in GetComponentsInChildren<SpriteRenderer>(true)) r.sortingOrder += delta;
            _peekSortDelta = delta;
        }

        /// <summary>Tampilkan / sembunyikan unit garrison di depan pembawanya. Tidak berefek kalau unit tidak sedang di dalam.</summary>
        public void SetPeek(bool on)
        {
            if (!IsGarrisoned) { IsPeeking = false; s_peeking.Remove(this); return; }
            IsPeeking = on;
            if (on)
            {
                if (!_peekScaled) { _peekBaseScale = transform.localScale; transform.localScale = _peekBaseScale * PeekScale; _peekScaled = true; }
                if (!s_peeking.Contains(this)) s_peeking.Add(this);
                BringInFrontOfCarrier();
                if (Carrier != null) transform.position = Carrier.transform.position + PeekOffset;
            }
            else { s_peeking.Remove(this); RestorePeekScale(); }
            gameObject.SetActive(on);
        }

        /// <summary>Sembunyikan semua unit yang sedang mengintip, kecuali "keep" (unit yang baru dipilih).</summary>
        public static void ClearPeeksExcept(UnitView keep)
        {
            for (int i = s_peeking.Count - 1; i >= 0; i--)
            {
                UnitView u = s_peeking[i];
                if (u == null) { s_peeking.RemoveAt(i); continue; }
                if (u != keep) u.SetPeek(false);
            }
        }

        /// <summary>Unit yang sedang mengintip di pembawa ini (null kalau tidak ada).</summary>
        public static UnitView GetPeekingIn(GarrisonContainer carrier)
        {
            foreach (UnitView u in s_peeking)
                if (u != null && u.Carrier == carrier) return u;
            return null;
        }

        /// <summary>
        /// Update health bar sesuai HP saat ini. Bar dibuat lazily (baru saat HP pertama kali
        /// tidak penuh) supaya skala visual unit sudah final - GridMapLoader menerapkan skala
        /// SETELAH Initialize(), jadi membuat bar di Initialize akan salah ukuran/posisi.
        /// </summary>
        private void RefreshHealthBar()
        {
            int maxHp = _definition != null ? GetMaxHp() : currentHp;

            if (_healthBar == null)
            {
                if (currentHp >= maxHp) return; // HP penuh: bar memang disembunyikan, tidak perlu dibuat dulu
                _healthBar = UnitHealthBar.Create(transform, healthBarWidth, healthBarOffsetY);
                _healthBar.Hidden = _barHidden;
            }
            _healthBar.UpdateHealth(currentHp, maxHp);
        }

        /// <summary>Panggil di awal giliran unit ini (dari TurnManager atau sejenisnya).</summary>
        public void ResetTurnState()
        {
            hasMovedThisTurn = false;
            actionsRemaining = GetMaxActions();
            movementSpentThisTurn = 0f;
            if (HasStatusEffect(StatusEffectData.DisabledId)) { hasMovedThisTurn = true; actionsRemaining = 0; } // Disabled: tidak bisa apa-apa giliran ini

            // Cooldown ability: berkurang 1 tiap awal giliran pemilik.
            if (_abilityCooldowns.Count > 0)
            {
                foreach (string key in new System.Collections.Generic.List<string>(_abilityCooldowns.Keys))
                {
                    int left = _abilityCooldowns[key] - 1;
                    if (left <= 0) _abilityCooldowns.Remove(key); else _abilityCooldowns[key] = left;
                }
            }
        }

        // ---------------- Ability: cooldown ----------------
        private readonly System.Collections.Generic.Dictionary<string, int> _abilityCooldowns = new System.Collections.Generic.Dictionary<string, int>();
        public int GetAbilityCooldown(string abilityId) => abilityId != null && _abilityCooldowns.TryGetValue(abilityId, out int c) ? c : 0;
        public void SetAbilityCooldown(string abilityId, int turns)
        {
            if (string.IsNullOrEmpty(abilityId)) return;
            if (turns <= 0) _abilityCooldowns.Remove(abilityId); else _abilityCooldowns[abilityId] = turns;
        }

        /// <summary>Jarak gerak yang sudah terpakai giliran ini oleh gerakan yang terputus (mis. terkena ranjau); sisanya masih bisa dipakai.</summary>
        [System.NonSerialized] public float movementSpentThisTurn;
        public float GetRemainingMoveBudget() => Mathf.Max(0f, GetEffectiveSpeed() - movementSpentThisTurn);

        /// <summary>Jumlah aksi maksimal per giliran (attackCount + bonus dari efek status).</summary>
        public int GetMaxActions()
        {
            int n = _definition != null ? Mathf.Max(1, _definition.power.attackCount) : 1;
            foreach (var e in _statuses) n += e.data.extraActions;
            return Mathf.Max(1, n);
        }

        /// <summary>HP maks efektif (definisi + persen dari efek status), minimal 1.</summary>
        public int GetMaxHp()
        {
            if (_definition == null) return Mathf.Max(1, currentHp);
            float pct = 0f;
            foreach (var e in _statuses) pct += e.data.maxHpPercentDelta;
            return Mathf.Max(1, Mathf.RoundToInt(_definition.maxHp * (1f + pct / 100f)));
        }

        public bool HasStatusEffect(string effectId)
        {
            foreach (var e in _statuses) if (e.data.id == effectId) return true;
            return false;
        }

        /// <summary>Ada efek yang melarang gerak (immobilize / mobility kill).</summary>
        public bool IsImmobilized
        {
            get { foreach (var e in _statuses) if (e.data != null && e.data.blocksMovement) return true; return false; }
        }

        /// <summary>Ada efek permanen yang hanya hilang kalau unit diperbaiki.</summary>
        public bool HasRepairableStatus
        {
            get { foreach (var e in _statuses) if (e.data != null && e.data.untilRepaired) return true; return false; }
        }

        /// <summary>Buang semua efek "sampai diperbaiki". Return jumlah efek yang dibuang.</summary>
        public int ClearRepairableStatuses()
        {
            int n = 0;
            for (int i = _statuses.Count - 1; i >= 0; i--)
                if (_statuses[i].data != null && _statuses[i].data.untilRepaired) { _statuses.RemoveAt(i); n++; }
            if (n > 0)
            {
                currentHp = Mathf.Clamp(currentHp, 1, GetMaxHp());
                actionsRemaining = Mathf.Min(actionsRemaining, GetMaxActions());
                RefreshHealthBar();
            }
            return n;
        }

        /// <summary>Pulihkan HP (mis. instant heal), dibatasi HP maks efektif. Return jumlah yang benar-benar pulih.</summary>
        public int Heal(int amount)
        {
            if (_isDying || amount <= 0) return 0;
            int healed = Mathf.Min(amount, GetMaxHp() - currentHp);
            if (healed <= 0) return 0;
            currentHp += healed;
            RefreshHealthBar();
            return healed;
        }

        public UnitCategory GetCategory() => _definition != null ? _definition.category : UnitCategory.Infantry;
        public TargetClass GetTargetClass() => _definition != null ? _definition.targetClass : TargetClass.Infantry;
        public TargetClass? GetSecondaryTargetClass() => _definition != null ? _definition.GetSecondaryTargetClass() : null;

        // ---------------- Save/load: cooldown & efek status ----------------
        public System.Collections.Generic.Dictionary<string, int> ExportCooldowns() => new System.Collections.Generic.Dictionary<string, int>(_abilityCooldowns);
        public System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, int>> ExportStatuses()
        {
            var list = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, int>>();
            foreach (var e in _statuses) if (e.data != null) list.Add(new System.Collections.Generic.KeyValuePair<string, int>(e.data.id, e.remainingTurns));
            return list;
        }
        /// <summary>Pulihkan efek dari save tanpa efek samping (HP/aksi sudah dipulihkan terpisah).</summary>
        public void RestoreStatus(StatusEffectData data, int remainingTurns)
        {
            if (data == null || remainingTurns <= 0) return;
            foreach (ActiveStatusEffect e in _statuses) if (e.data.id == data.id) { e.remainingTurns = remainingTurns; return; }
            _statuses.Add(new ActiveStatusEffect { data = data, remainingTurns = remainingTurns });
            RefreshHealthBar();
        }

        private void Update()
        {
            SyncStatusIcons();
        }

        // Visibilitas dihitung di LateUpdate: setelah pergantian giliran (activeOwner) diproses, supaya tidak ada kedipan sesaat.
        private void LateUpdate() { UpdateStealthVisibility(); UpdateSpentTint(); }

        // ---------------- Unit yang sudah terpakai giliran ini digelapkan sedikit ----------------
        [Header("Unit Terpakai")]
        [Tooltip("Kecerahan sprite unit yang tidak punya gerak/aksi tersisa pada gilirannya (1 = tanpa efek).")]
        [Range(0.3f, 1f)] [SerializeField] private float spentBrightness = 0.65f;
        private bool _spentTinted;
        private Color _preSpentColor, _spentAppliedColor;

        /// <summary>
        /// Unit tidak punya tindakan berguna lagi giliran ini: tidak bisa bergerak DAN tidak bisa beraksi
        /// (aksi habis, atau sisa aksi tapi tidak ada yang bisa dipakai: tanpa serangan/repair/ability yang bisa dipakai), atau Disabled.
        /// </summary>
        public bool HasNothingLeftToDo
        {
            get
            {
                if (currentHp <= 0 || IsGarrisoned) return false;
                return NothingLeftCore();
            }
        }

        private bool NothingLeftCore()
        {
            if (HasStatusEffect(StatusEffectData.DisabledId)) return true;
            if (CanMoveThisTurn) return false;
            if (actionsRemaining <= 0 || Definition == null) return true;
            return !HasUsableActionCached();
        }

        /// <summary>Untuk tampilan icon unit di dalam bangunan (slot garnisun): digelapkan kalau Disabled atau (di giliran pemiliknya) tidak punya tindakan berguna.</summary>
        public bool IsSpentForDisplay
        {
            get
            {
                if (currentHp <= 0) return false;
                if (HasStatusEffect(StatusEffectData.DisabledId)) return true;
                bool myTurn = SceneRefs.IsOwnersTurn(owner);
                return myTurn && NothingLeftCore();
            }
        }

        /// <summary>Bisa beraksi (membangun / memperbaiki / ability): di luar wadah, atau di dalam pembawa yang mengizinkan aksi dari dalam (mis. TC).</summary>
        public bool CanActFromInside => !IsGarrisoned || (Carrier != null && Carrier.AllowsAttackFromInside);

        /// <summary>Supply truck yang masuk ke bangunan lewat jalur supply (tidak memakai kapasitas garnisun; dipakai habis di akhir giliran).</summary>
        [System.NonSerialized] public bool supplyLoaded;

        /// <summary>Untuk latar panel info: gelap hanya kalau benar-benar tidak ada aksi tersisa (Disabled, atau sisa aksi 0 dan tidak bisa bergerak) di giliran pemiliknya. Beda dengan IsSpentForDisplay (yang juga menganggap "tidak ada yang berguna").</summary>
        public bool HasNoActionsLeft
        {
            get
            {
                if (currentHp <= 0) return false;
                if (HasStatusEffect(StatusEffectData.DisabledId)) return true;
                bool myTurn = SceneRefs.IsOwnersTurn(owner);
                return myTurn && actionsRemaining <= 0 && !CanMoveThisTurn;
            }
        }

        private float _usableCheckTime = -10f;
        private bool _usableCached = true;
        private int _usableKey = -1;

        // Sisa aksi ada, tapi apakah ada yang BISA dilakukan? (target serang di jangkauan, ability dengan target valid, repair/heal). Di-cache singkat.
        private bool HasUsableActionCached()
        {
            int key = gridX * 7919 + gridY * 104729 + actionsRemaining * 31;
            if (key == _usableKey && Time.time - _usableCheckTime < 0.5f) return _usableCached;
            _usableKey = key; _usableCheckTime = Time.time;
            _usableCached = ComputeHasUsableAction();
            return _usableCached;
        }

        private bool ComputeHasUsableAction()
        {
            UnitDefinition d = Definition;
            GridMapLoader loader = GridMapLoader.Current;
            if (loader == null || loader.CurrentMapData == null) return true;
            if (d.repairPower > 0 && BuilderPanelUI.BuildableFor(d, owner).Count > 0) return true; // bisa memulai pembangunan (daftar khusus ATAU daftar default faksi)
            if (d.repairPower > 0 || d.healPower > 0)
            {
                // Perbaiki / sembuhkan: ada unit (atau bangunan, untuk repair) sendiri yang rusak di sel bersebelahan.
                Vector2Int[] adj = { new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1) };
                foreach (Vector2Int a in adj)
                {
                    Vector2Int c = new Vector2Int(gridX + a.x, gridY + a.y);
                    UnitView u = loader.GetUnitAt(c);
                    if (u != null && u.owner == owner && (u.currentHp < u.GetMaxHp() || (d.repairPower > 0 && u.HasRepairableStatus && u.Definition != null && u.Definition.category != UnitCategory.Infantry))) return true;
                    if (d.repairPower > 0)
                    {
                        BuildingView b = loader.GetBuildingAt(c);
                        if (b != null && b.owner == owner && !b.IsMine && b.Definition != null && b.currentHp < b.Definition.maxHp) return true;
                    }
                }
            }

            if (d.power != null && d.power.damagePerHit > 0 && (!IsGarrisoned || (Carrier != null && Carrier.AllowsAttackFromInside))) // di dalam bangunan: ditentukan flag milik pembawa
            {
                var data = loader.CurrentMapData;
                var cells = AttackRangeCalculator.GetAttackableTiles(new Vector2Int(gridX, gridY), d.power.minAttackRange, d.power.maxAttackRange, data.mapWidth, data.mapHeight);
                foreach (Vector2Int c in cells)
                {
                    UnitView u = loader.GetUnitAt(c);
                    if (u != null) { if (u.owner != owner && u.currentHp > 0 && u.IsVisibleTo(owner)) return true; continue; }
                    BuildingView b = loader.GetBuildingAt(c);
                    if (b == null || b.owner == owner || b.currentHp <= 0 || b.IsMine || !b.IsVisibleTo(owner)) continue;
                    if (b.Definition != null && b.Definition.IsTownCenter)
                    {
                        var gc = b.GetComponent<GarrisonContainer>();
                        if (gc == null || gc.Contents.Count == 0) continue;
                    }
                    return true;
                }
            }
            if (d.specialAbilities != null)
                foreach (AbilityDefinition ab in d.specialAbilities)
                    if (ab != null && AbilityExecutor.CanUse(this, ab) && AbilityExecutor.GetTargetCells(loader, this, ab).Count > 0) return true;
            return false;
        }

        /// <summary>True kalau sprite sedang digelapkan sebagai tanda 'terpakai' (hanya di giliran pemiliknya).</summary>
        public bool IsSpentVisual => _spentTinted || (IsGarrisoned && IsSpentForDisplay);

        private void UpdateSpentTint()
        {
            if (SpriteRenderer == null || _isDying) return;
            bool myTurn = SceneRefs.IsOwnersTurn(owner);
            bool disabled = !IsGarrisoned && currentHp > 0 && HasStatusEffect(StatusEffectData.DisabledId); // Disabled: gelap kapan pun, bukan hanya di giliran pemiliknya
            bool spent = IsGarrisoned ? IsSpentForDisplay : (disabled || (myTurn && HasNothingLeftToDo)); // unit di dalam bangunan: aturan sama, ditampilkan lewat IsSpentForDisplay
            Color cur = SpriteRenderer.color;
            if (spent)
            {
                if (_spentTinted && cur == _spentAppliedColor) return;
                _preSpentColor = cur; // warna dasar (ditangkap ulang kalau kode lain mengubah warna)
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

        /// <summary>Pindahkan unit secara visual & data ke sel baru SECARA INSTAN (teleport, tanpa animasi). Tidak mengecek validitas - itu tanggung jawab caller. Untuk pergerakan bertahap mengikuti jalur, pakai MoveAlongPath.</summary>
        public void MoveTo(int newX, int newY, Vector3 worldPosition)
        {
            if (newX != gridX)
            {
                SetFacing(newX > gridX);
            }
            gridX = newX;
            gridY = newY;
            transform.position = worldPosition;
            hasMovedThisTurn = true;
        }

        /// <summary>
        /// Boleh bergerak giliran ini? Belum bergerak, DAN kalau unit bertag movementUsesAction (gerak memakai jatah
        /// aksi yang sama dengan serang) masih punya sisa aksi.
        /// </summary>
        public bool CanMoveThisTurn => !hasMovedThisTurn && !IsImmobilized && (_definition == null || !_definition.movementUsesAction || actionsRemaining > 0);

        public bool IsMoving { get; private set; }

        /// <summary>
        /// Animasikan unit berjalan bertahap dari sel ke sel mengikuti path (hasil
        /// MovementRangeCalculator.ReconstructPath), bukan garis lurus - jadi ikut menghormati
        /// bentuk terrain yang dilewati. path[0] harus sama dengan posisi unit saat ini.
        /// cellToWorld dipakai untuk konversi tiap waypoint ke posisi dunia (biasanya
        /// mapLoader.GetWorldPosition) - UnitView sengaja tidak pegang referensi GridMapLoader
        /// langsung supaya tetap independen/reusable.
        ///
        /// totalDurationSeconds adalah DURASI TOTAL TETAP untuk seluruh jalur, BUKAN kecepatan
        /// per-unit-jarak - jadi 1 langkah maupun lintas map (misal unit pesawat) SAMA-SAMA
        /// selesai dalam totalDurationSeconds detik. Ini sengaja dipilih ketimbang kecepatan
        /// tetap, supaya animasi tidak "terlalu cepat" untuk jarak pendek maupun "terlalu lambat"
        /// untuk jarak sangat jauh. Durasi tiap segmen dialokasikan proporsional terhadap
        /// panjang segmen itu dari total jarak jalur, supaya kecepatan LOKAL tetap terasa
        /// konsisten sepanjang jalur (bukan tiba-tiba cepat/lambat di tengah jalan).
        /// </summary>
        /// <summary>Diset sementara oleh waypoint: gerak otomatis tanpa suara gerak.</summary>
        public static bool SuppressMoveSound;

        public IEnumerator MoveAlongPath(System.Collections.Generic.List<Vector2Int> path, System.Func<Vector2Int, Vector3> cellToWorld, float totalDurationSeconds, System.Action onComplete = null)
        {
            if (path == null || path.Count < 2)
            {
                onComplete?.Invoke();
                yield break;
            }

            IsMoving = true;
            StopMoveLoop();
            if (Definition != null && !SuppressMoveSound && IsVisibleTo(FogOfWar.CurrentViewer))
            {
                AudioClip moveClip = GameAudioSettings.PickMove(Definition, out float moveVol);
                if (moveClip != null) _moveLoop = AudioManager.PlayLoop(moveClip, moveVol);
            }

            var worldPoints = new Vector3[path.Count];
            for (int i = 0; i < path.Count; i++) worldPoints[i] = cellToWorld(path[i]);

            float totalDistance = 0f;
            for (int i = 1; i < worldPoints.Length; i++) totalDistance += Vector3.Distance(worldPoints[i - 1], worldPoints[i]);

            if (totalDistance <= 0.0001f)
            {
                transform.position = worldPoints[worldPoints.Length - 1];
            }
            else
            {
                for (int i = 1; i < worldPoints.Length; i++)
                {
                    Vector2Int from = path[i - 1];
                    Vector2Int to = path[i];
                    if (to.x != from.x) SetFacing(to.x > from.x);

                    Vector3 startPos = worldPoints[i - 1];
                    Vector3 endPos = worldPoints[i];
                    float segmentDistance = Vector3.Distance(startPos, endPos);
                    float segmentDuration = totalDurationSeconds * (segmentDistance / totalDistance);

                    float t = 0f;
                    while (t < segmentDuration)
                    {
                        t += Time.deltaTime;
                        transform.position = Vector3.Lerp(startPos, endPos, segmentDuration > 0f ? t / segmentDuration : 1f);
                        yield return null;
                    }
                    transform.position = endPos;
                }
            }

            Vector2Int last = path[path.Count - 1];
            gridX = last.x;
            gridY = last.y;
            hasMovedThisTurn = true;
            IsMoving = false;
            StopMoveLoop();

            onComplete?.Invoke();
        }

        private AudioManager.LoopHandle _moveLoop;
        private void StopMoveLoop() { if (_moveLoop != null) { _moveLoop.Stop(); _moveLoop = null; } }
        private void OnDisable() { StopMoveLoop(); }

        /// <summary>Sprite hanya mengikuti arah kiri/kanan layar (pergerakan vertikal tidak mengubah facing).</summary>
        public void SetFacing(bool facingRight)
        {
            if (_facingRight == facingRight) return;
            _facingRight = facingRight;
            // ASUMSI: sprite asli digambar menghadap KANAN. Kalau sprite aslinya menghadap KIRI,
            // balik logika ini (flipX = facingRight).
            SpriteRenderer.flipX = !facingRight;
        }

        /// <summary>Set HP langsung (load game) + perbarui health bar.</summary>
        public void SetHp(int hp)
        {
            currentHp = hp;
            RefreshHealthBar();
        }

        /// <summary>Hapus unit seketika (tombol delete): tanpa efek ganas, tanpa popup. Sprite memudar lalu objek dihancurkan.</summary>
        public void Kill()
        {
            if (_isDying) return;
            currentHp = 0;
            _isDying = true;
            _statuses.Clear();
            var carrier = GetComponent<GarrisonContainer>();
            if (carrier != null) carrier.ReleaseOnCarrierDeath(new Vector2Int(gridX, gridY));
            if (gameObject.activeInHierarchy) StartCoroutine(FadeAndDestroy());
            else Destroy(gameObject); // unit di dalam garrison (nonaktif): langsung hancurkan
        }

        public void TakeDamage(int amount)
        {
            if (_isDying || amount <= 0) return;

            if (currentHp > 1 && amount >= currentHp)
            {
                foreach (var e in _statuses)
                    if (e.data.survivesLethalAtOne) { amount = currentHp - 1; break; } // "ganas": bertahan dengan 1 HP
            }
            currentHp = Mathf.Max(0, currentHp - amount);
            RefreshHealthBar();

            if (currentHp <= 0)
            {
                _isDying = true;
                _statuses.Clear();
                var carrier = GetComponent<GarrisonContainer>();
                if (carrier != null) carrier.ReleaseOnCarrierDeath(new Vector2Int(gridX, gridY));
                if (gameObject.activeInHierarchy) StartCoroutine(FadeAndDestroy());
                else Destroy(gameObject); // unit di dalam garrison (nonaktif) tidak bisa menjalankan coroutine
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