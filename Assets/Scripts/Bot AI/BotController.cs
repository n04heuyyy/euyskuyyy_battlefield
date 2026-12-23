// BotController.cs
// Letakkan di: Assets/Scripts/Bot/BotController.cs
//
// Bot AI tahap 1 (profil "balanced"): ekonomi (produksi + riset), serang, maju/jelajah, capture.
// Dibuat otomatis oleh TurnManager (BotController.Notify) - tidak perlu ditaruh di scene.
//
// URUTAN GILIRAN BOT
//  1. Ekonomi: pilih riset & unit produksi di bangunan yang belum berjalan.
//  2. Serang semua yang mungkin dari posisi sekarang (fokus target: skor tertinggi dulu).
//  3. Gerak: serang-sambil-maju bila ada sel yang memberi tembakan bagus, lalu capture, lalu maju bersama pasukan.
//  4. Serang lagi (setelah gerak).
//  5. Akhiri giliran.
//
// ATURAN ADIL: bot hanya memakai informasi yang juga dilihat pemain (IsVisibleTo / fog). Posisi musuh yang tidak
// terlihat tidak diketahui; bot menjelajah sampai menemukannya.
// Belum ada (tahap berikutnya): mundur/repair, builder, garnisun, pembagian objektif per kelompok.

using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Map
{
    public class BotController : MonoBehaviour
    {
        [Tooltip("Profil perilaku. Kosong = profil bawaan 'balanced'.")]
        public BotProfile profile;

        private static BotController s_instance;

        // ---- Kontrol kecepatan (dipakai BotSpeedControlUI; hanya berlaku kalau SEMUA pemain bot) ----
        /// <summary>Bot menunda aksi berikutnya selama true (animasi yang sedang berjalan diselesaikan dulu).</summary>
        public static bool Paused;

        /// <summary>Semua pemain adalah bot (mode bot lawan bot / tontonan).</summary>
        public static bool AllPlayersBots
        {
            get
            {
                if (GameSession.Current == null || GameSession.Current.players == null) return false;
                bool any = false;
                foreach (PlayerSetup p in GameSession.Current.players)
                {
                    if (p == null) continue;
                    if (!p.isBot) return false;
                    any = true;
                }
                return any;
            }
        }

        private float _clock; // waktu bot (skala game, berhenti saat pause) untuk timeout
        private void Update() { if (!Paused) _clock += Time.deltaTime; }
        private IEnumerator Gate(int owner) { while (Paused && !Aborted(owner)) yield return null; }

        private TurnManager _tm;
        private GridMapLoader _loader;
        private UnitInteractionController _ic;
        private Coroutine _running;
        private int _runningOwner = -1, _runningTurn = -1;
        private System.Random _rng = new System.Random(12345);

        // Memori per pemain bot (tidak disimpan di save; mulai kosong setelah load).
        private class Memory
        {
            public HashSet<Vector2Int> visited = new HashSet<Vector2Int>();
            public Dictionary<UnitDefinition, int> enemyTypes = new Dictionary<UnitDefinition, int>(); // jenis musuh yang pernah terlihat (jumlah terbanyak sekaligus)
        }
        private readonly Dictionary<int, Memory> _memory = new Dictionary<int, Memory>();
        private Memory Mem(int owner) { if (!_memory.TryGetValue(owner, out Memory m)) _memory[owner] = m = new Memory(); return m; }

        // ------------------------------------------------------------------ Titik masuk
        /// <summary>Dipanggil TurnManager setelah giliran berpindah (dan sekali saat permainan mulai). Mulai giliran bot kalau pemain aktif adalah bot.</summary>
        public static void Notify(TurnManager tm)
        {
            if (tm == null || GameMenuUI.GameOver) return;
            if (!GameSession.IsBot(tm.ActiveOwner) || tm.IsEliminated(tm.ActiveOwner)) return;
            if (s_instance == null)
            {
                var go = new GameObject("BotController");
                s_instance = go.AddComponent<BotController>();
            }
            s_instance.Begin(tm);
        }

        private void Begin(TurnManager tm)
        {
            int owner = tm.ActiveOwner;
            if (_running != null && _runningOwner == owner && _runningTurn == tm.TurnNumber) return; // sudah berjalan untuk giliran ini
            if (_running != null) StopCoroutine(_running);
            _tm = tm;
            _runningOwner = owner;
            _runningTurn = tm.TurnNumber;
            _running = StartCoroutine(RunTurn(owner, tm.TurnNumber));
        }

        private BotProfile P => profile != null ? profile : (profile = BotProfile.CreateDefault());

        private bool HasHuman => GameSession.Current == null || !AllPlayersBots;
        private float Delay => HasHuman ? P.actionDelay : P.fastDelay;

        private void Log(int owner, string msg)
        {
            if (P.logDecisions) GameLog.Info($"[Bot {owner}] {msg}");
        }

        private bool Aborted(int owner) => this == null || GameMenuUI.GameOver || _tm == null || _tm.ActiveOwner != owner;

        // ------------------------------------------------------------------ Giliran
        private IEnumerator RunTurn(int owner, int turn)
        {
            // Beri waktu scene selesai dimuat & UI giliran (dialog, kamera) tenang.
            float wait = 0f;
            while ((_loader = SceneRefs.MapLoader) == null || _loader.CurrentMapData == null || (_ic = SceneRefs.Interaction) == null)
            {
                wait += Time.deltaTime;
                if (wait > 10f) { _running = null; yield break; }
                yield return null;
            }
            yield return new WaitForSeconds(HasHuman ? 0.6f : 0.05f);
            if (Aborted(owner) || _ic.activeOwner != owner) { _running = null; yield break; }

            float started = _clock;
            Log(owner, $"Giliran {turn} dimulai.");
            UpdateMemory(owner);

            ManageEconomy(owner);
            yield return Delay > 0f ? new WaitForSeconds(Delay) : null;

            yield return AttackPhase(owner, started);
            if (!Aborted(owner)) yield return MovePhase(owner, started);
            if (!Aborted(owner)) yield return WaitSettled(owner);
            if (!Aborted(owner)) yield return AttackPhase(owner, started);
            if (!Aborted(owner)) yield return WaitSettled(owner);

            _running = null;
            HideInfo();
            if (Aborted(owner)) yield break;
            Log(owner, $"Giliran {turn} selesai ({_clock - started:0.0}s).");
            _tm.EndTurn();
        }

        private bool TimedOut(float started) => _clock - started > P.turnTimeout;

        private IEnumerator WaitSettled(int owner)
        {
            float t = 0f;
            while (t < 20f && !Aborted(owner) && (_ic.BotBusy || AnyMoving()))
            {
                if (!Paused) t += Time.deltaTime;
                yield return null;
            }
        }

        private bool AnyMoving()
        {
            foreach (UnitView u in _loader.GetAllUnits()) if (u != null && u.IsMoving) return true;
            return false;
        }

        private IEnumerator Pause()
        {
            float d = Delay;
            if (d > 0f) yield return new WaitForSeconds(d);
            while (Paused && this != null) yield return null;
        }

        private void FocusCamera(Vector2Int cell)
        {
            if (!P.followCamera || !HasHuman || _loader == null || _loader.CurrentMapData == null) return;
            CameraController cam = SceneRefs.CameraCtrl;
            if (cam != null) cam.FocusOnSmooth(_loader.GetWorldPosition(cell.x, cell.y, _loader.CurrentMapData.mapHeight));
        }

        // ------------------------------------------------------------------ Data bantu
        private static int Dist(Vector2Int a, Vector2Int b) => Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y);

        private List<UnitView> MyUnits(int owner)
        {
            var list = new List<UnitView>();
            foreach (UnitView u in _loader.GetAllUnits()) if (u != null && u.owner == owner && u.currentHp > 0) list.Add(u);
            return list;
        }

        private List<BuildingView> MyBuildings(int owner)
        {
            var list = new List<BuildingView>();
            foreach (BuildingView b in _loader.GetAllBuildings()) if (b != null && b.owner == owner && b.currentHp > 0) list.Add(b);
            return list;
        }

        /// <summary>Unit musuh yang terlihat oleh bot (tanpa unit netral dan unit di dalam bangunan).</summary>
        private List<UnitView> VisibleEnemyUnits(int owner)
        {
            var list = new List<UnitView>();
            foreach (UnitView u in _loader.GetAllUnits())
            {
                if (u == null || u.currentHp <= 0 || u.owner < 0 || GameSession.AreAllies(u.owner, owner) || u.IsGarrisoned) continue;
                if (u.IsVisibleTo(owner)) list.Add(u);
            }
            return list;
        }

        /// <summary>Bangunan musuh yang diketahui bot (terlihat sekarang atau diingat), bukan ranjau.</summary>
        private List<BuildingView> KnownEnemyBuildings(int owner)
        {
            var list = new List<BuildingView>();
            foreach (BuildingView b in _loader.GetAllBuildings())
            {
                if (b == null || b.currentHp <= 0 || b.owner < 0 || GameSession.AreAllies(b.owner, owner) || b.IsMine) continue;
                if (b.IsVisibleTo(owner)) list.Add(b);
            }
            return list;
        }

        /// <summary>Bangunan netral / musuh yang bisa direbut dan diketahui bot.</summary>
        private List<BuildingView> CapturableBuildings(int owner)
        {
            var list = new List<BuildingView>();
            foreach (BuildingView b in _loader.GetAllBuildings())
            {
                if (b == null || b.currentHp <= 0 || b.IsMine || b.IsUnderConstruction || !b.IsCapturable) continue;
                if (GameSession.AreAllies(b.owner, owner)) continue;
                if (!b.IsVisibleTo(owner)) continue;
                list.Add(b);
            }
            return list;
        }

        private static float UnitValue(UnitDefinition d)
        {
            if (d == null) return 1f;
            float v = Mathf.Max(1, d.productionTurns);
            if (d.power == null || d.power.damagePerHit <= 0) v *= 0.6f;
            return v;
        }

        private static float BuildingValue(BuildingView b)
        {
            BuildingDefinition d = b != null ? b.Definition : null;
            if (d == null) return 1f;
            if (d.IsTownCenter) return 6f;
            if (d.canProduceUnits) return 4f;
            if (d.CanAttack) return 2.5f;
            return 1.5f;
        }

        // ------------------------------------------------------------------ Memori & penjelajahan
        private void UpdateMemory(int owner)
        {
            Memory m = Mem(owner);
            var data = _loader.CurrentMapData;
            int step = Mathf.Max(2, P.exploreStep);
            for (int x = step / 2; x < data.mapWidth; x += step)
                for (int y = step / 2; y < data.mapHeight; y += step)
                {
                    var c = new Vector2Int(x, y);
                    if (FogOfWar.CanSeeCell(owner, c)) m.visited.Add(c);
                }

            var counts = new Dictionary<UnitDefinition, int>();
            foreach (UnitView e in VisibleEnemyUnits(owner))
            {
                if (e.Definition == null) continue;
                counts.TryGetValue(e.Definition, out int n);
                counts[e.Definition] = n + 1;
            }
            foreach (var kv in counts)
            {
                m.enemyTypes.TryGetValue(kv.Key, out int old);
                if (kv.Value > old) m.enemyTypes[kv.Key] = kv.Value;
            }
        }

        private Vector2Int? ExploreTarget(int owner, Vector2 from)
        {
            Memory m = Mem(owner);
            var data = _loader.CurrentMapData;
            int step = Mathf.Max(2, P.exploreStep);
            for (int pass = 0; pass < 2; pass++)
            {
                Vector2Int? best = null; float bestD = float.MaxValue;
                for (int x = step / 2; x < data.mapWidth; x += step)
                    for (int y = step / 2; y < data.mapHeight; y += step)
                    {
                        var c = new Vector2Int(x, y);
                        if (m.visited.Contains(c)) continue;
                        float d = Mathf.Abs(c.x - from.x) + Mathf.Abs(c.y - from.y);
                        if (d < bestD) { bestD = d; best = c; }
                    }
                if (best.HasValue) return best;
                m.visited.Clear(); // semua sudah dikunjungi: mulai putaran baru
            }
            return new Vector2Int(data.mapWidth / 2, data.mapHeight / 2);
        }

        // ------------------------------------------------------------------ Ekonomi
        private void ManageEconomy(int owner)
        {
            GameRules rules = SceneRefs.Rules;
            if (rules == null) return;
            ResearchManager rm = ResearchManager.Instance;
            FactionDefinition faction = rules.GetFaction(owner);

            List<BuildingView> mine = MyBuildings(owner);
            var queues = new List<ProductionQueue>();
            int factories = 0, researching = 0;
            foreach (BuildingView b in mine)
            {
                if (b.IsUnderConstruction || b.IsMine) continue;
                var q = b.GetComponent<ProductionQueue>();
                if (b.Definition != null && b.Definition.countsTowardBuildingLimit && b.Definition.targetClass == TargetClass.Building) factories++;
                if (q == null && b.Definition != null && !b.IsUnderConstruction)
                {
                    bool canResearch = rules.database != null && rules.database.GetResearchableTechnologies(b.typeId).Count > 0;
                    if (b.Definition.canProduceUnits || canResearch) q = ProductionQueue.GetOrCreate(b.gameObject);
                }
                if (q == null) continue;
                queues.Add(q);
                if (q.IsResearching) researching++;
            }

            // ---- Riset (utamakan TC supaya pabrik tetap memproduksi unit)
            queues.Sort((x, y) => (y.Building.Definition != null && y.Building.Definition.IsTownCenter ? 1 : 0) - (x.Building.Definition != null && x.Building.Definition.IsTownCenter ? 1 : 0));
            int researchLimit = P.parallelResearch + factories / 4;
            if (rm != null && researching < researchLimit)
            {
                foreach (ProductionQueue q in queues)
                {
                    if (researching >= researchLimit) break;
                    if (!q.CanQueue || q.IsResearching || q.InProgress) continue;
                    TechnologyDefinition t = PickTech(owner, q.Building, faction, rules);
                    if (t == null) continue;
                    q.SelectTech(0, t);
                    researching++;
                    Log(owner, $"Riset {t.GetDisplayName()} di {q.Building.typeId}");
                }
            }

            // ---- Produksi
            var ownedCount = new Dictionary<UnitDefinition, int>();
            int capturers = 0;
            foreach (UnitView u in MyUnits(owner))
            {
                if (u.Definition == null) continue;
                ownedCount.TryGetValue(u.Definition, out int n);
                ownedCount[u.Definition] = n + 1;
                if (u.Definition.canCaptureBuildings) capturers++;
            }
            var queuedCount = new Dictionary<UnitDefinition, int>();
            foreach (ProductionQueue q in queues)
                if (q.Current != null && q.InProgress) { queuedCount.TryGetValue(q.Current, out int n); queuedCount[q.Current] = n + 1; if (q.Current.canCaptureBuildings) capturers++; }

            int wantedCapturers = Mathf.Min(4, CapturableBuildings(owner).Count + 1);
            Memory mem = Mem(owner);

            foreach (ProductionQueue q in queues)
            {
                BuildingView b = q.Building;
                if (b == null || !q.CanSelectUnit || b.IsUnderConstruction || q.IsResearching) continue;
                if (q.HasCurrent && q.InProgress) continue; // progres berjalan: jangan diganti
                List<UnitDefinition> options = rules.GetProducibleUnits(owner, b.typeId);
                UnitDefinition best = null; float bestScore = 0f;
                foreach (UnitDefinition d in options)
                {
                    if (!IsProducibleCombatUnit(owner, d, rules, faction)) continue;
                    ownedCount.TryGetValue(d, out int have);
                    queuedCount.TryGetValue(d, out int queued);
                    float s = ScoreProduction(d, mem) / (1f + P.duplicatePenalty * have + P.queuedPenalty * queued);
                    if (d.canCaptureBuildings && capturers < wantedCapturers) s *= P.capturerBonus;
                    s *= 0.92f + 0.16f * (float)_rng.NextDouble();
                    if (s > bestScore) { bestScore = s; best = d; }
                }
                if (best == null) continue;
                if (q.Current == best && q.Next == best) continue;
                q.Select(0, best);
                queuedCount.TryGetValue(best, out int qc); queuedCount[best] = qc + 1;
                if (best.canCaptureBuildings) capturers++;
                Log(owner, $"Produksi {best.GetDisplayName()} di {b.typeId} (skor {bestScore:0.00})");
            }
        }

        private bool IsProducibleCombatUnit(int owner, UnitDefinition d, GameRules rules, FactionDefinition faction)
        {
            if (d == null || d.power == null || d.power.damagePerHit <= 0) return false; // tahap 1: hanya unit tempur
            if (d.repairPower > 0 || d.healPower > 0 || d.supplyTurns > 0) return false;   // builder, medis, supply: tahap berikutnya
            if (d.speed <= 0f) return false;
            if (GameRules.IsGeneralOf(faction, d)) return false;
            if (!ResearchManager.IsUnitUnlocked(d, owner)) return false;
            if (rules.IsUniqueLocked(owner, d) || rules.IsUniqueInProduction(owner, d)) return false;
            return true;
        }

        /// <summary>Nilai unit untuk memerangi komposisi musuh yang pernah terlihat, per giliran produksi.</summary>
        private float ScoreProduction(UnitDefinition d, Memory mem)
        {
            float turns = Mathf.Max(1, d.productionTurns);
            float rangeBonus = 1f + 0.1f * Mathf.Max(0, d.power.maxAttackRange - 1);
            int attacks = Mathf.Max(1, d.power.attackCount);

            if (mem.enemyTypes.Count == 0)
            {
                // Musuh belum diketahui: nilai umum (damage x ketahanan) per giliran produksi.
                float general = d.power.damagePerHit * attacks * (d.maxHp + d.armor.vsNormal * 2f + d.armor.vsExplosive) * rangeBonus;
                return Mathf.Sqrt(Mathf.Max(0.01f, general)) / turns;
            }

            float offense = 0f, taken = 0f, total = 0f;
            foreach (var kv in mem.enemyTypes)
            {
                UnitDefinition e = kv.Key; float w = kv.Value;
                if (e == null || e.power == null) continue;
                total += w;
                float dealt = CombatResolver.CalculateDamage(d.power, e.targetClass, e.armor, e.GetSecondaryTargetClass(), 0f) * attacks;
                offense += w * Mathf.Min(1.5f, dealt / Mathf.Max(1, e.maxHp));
                float hit = CombatResolver.CalculateDamage(e.power, d.targetClass, d.armor, d.GetSecondaryTargetClass(), 0f) * Mathf.Max(1, e.power.attackCount);
                taken += w * Mathf.Min(1.5f, hit / Mathf.Max(1, d.maxHp));
            }
            if (total <= 0f) return 0.1f;
            offense /= total; taken /= total;
            return (offense * rangeBonus) / (taken + 0.15f) / Mathf.Sqrt(turns);
        }

        private TechnologyDefinition PickTech(int owner, BuildingView b, FactionDefinition faction, GameRules rules)
        {
            ResearchManager rm = ResearchManager.Instance;
            GameDatabase db = rules.database;
            if (rm == null || db == null || b == null) return null;
            List<TechnologyDefinition> options = db.GetResearchableTechnologies(b.typeId);
            if (options == null) return null;

            var owned = new Dictionary<UnitDefinition, int>();
            foreach (UnitView u in MyUnits(owner)) if (u.Definition != null) { owned.TryGetValue(u.Definition, out int n); owned[u.Definition] = n + 1; }

            TechnologyDefinition best = null; float bestScore = 0f;
            foreach (TechnologyDefinition t in options)
            {
                if (t == null || !rm.CanStart(b, t)) continue;
                if (faction != null && !faction.OwnsTechnology(t, db)) continue;
                float s = 1f / Mathf.Max(1, t.researchTurns);
                if (t.isIndustryLevel) s += 3f - 0.5f * t.industryLevel; // industry level membuka unit baru: didahulukan, yang murah dulu
                if (t.unitUpgrades != null)
                    foreach (UnitUpgradeRule r in t.unitUpgrades)
                        if (r != null && r.from != null && owned.TryGetValue(r.from, out int have)) s += 0.4f * have;
                if (!string.IsNullOrEmpty(t.unlocksAbilityId)) s += 0.3f;
                if (t.sharesAllyVision) s += 0.2f;
                if (s > bestScore) { bestScore = s; best = t; }
            }
            return best;
        }

        // ------------------------------------------------------------------ Serangan
        private struct Tgt { public Vector2Int cell; public UnitView unit; public BuildingView building; }

        private Tgt Resolve(Vector2Int cell)
        {
            var t = new Tgt { cell = cell };
            t.unit = _loader.GetUnitAt(cell);
            if (t.unit != null) return t;
            t.building = _loader.GetBuildingAt(cell);
            if (t.building != null && t.building.Definition != null && t.building.Definition.IsTownCenter)
            {
                var g = t.building.GetComponent<GarrisonContainer>();
                if (g != null) foreach (UnitView inside in g.Contents) if (inside != null) { t.unit = inside; break; } // TC berisi: tembakan mengenai penghuni
            }
            return t;
        }

        // ------------------------------------------------------------------ Info panel (hanya panel info, tanpa seleksi)
        private UnitInfoPanelUI _infoPanel;
        private UnitInfoPanelUI InfoPanel { get { if (_infoPanel == null) _infoPanel = FindAnyObjectByType<UnitInfoPanelUI>(); return _infoPanel; } }
        private void ShowInfo(UnitView u) { var p = InfoPanel; if (p != null && u != null) p.ShowForBot(u); }
        private void ShowInfo(BuildingView b) { var p = InfoPanel; if (p != null && b != null) p.ShowForBot(b); }
        private void HideInfo() { var p = InfoPanel; if (p != null) p.HideForBot(); }

        // ------------------------------------------------------------------ Ability
        /// <summary>Skor satu pemakaian ability pada sel target (0 = jangan). Sudah termasuk filter kelayakan target.</summary>
        private float ScoreAbility(int owner, UnitView caster, AbilityDefinition ab, Vector2Int cell)
        {
            if (!AbilityExecutor.IsValidTarget(_loader, caster, ab, cell)) return 0f;
            Vector2Int from = caster.EffectiveCell;
            float casterValue = UnitValue(caster.Definition);
            float s = 0f;
            switch (ab.kind)
            {
                case AbilityKind.Damage:
                {
                    if (!_ic.BotCanTarget(owner, cell)) return 0f;
                    s = ScoreShot(owner, ab.power, 0f, null, from, Resolve(cell), ab.ignoreArmor);
                    break;
                }
                case AbilityKind.Heal:
                {
                    UnitView t = AbilityExecutor.ResolveUnitTarget(_loader, caster, ab, cell);
                    if (t == null || t.owner != owner && !GameSession.AreAllies(t.owner, owner)) return 0f;
                    int max = t.GetMaxHp();
                    float raw = ab.healAmount + max * ab.healPercentOfMaxHp / 100f;
                    if (t.Definition != null) raw *= t.Definition.mendAffinityPercent / 100f;
                    float healed = Mathf.Min(max - t.currentHp, Mathf.Max(1f, raw));
                    if (healed <= 0f) return 0f;
                    s = healed / max * UnitValue(t.Definition) * 0.9f;
                    break;
                }
                case AbilityKind.ApplyStatus:
                {
                    UnitView t = AbilityExecutor.ResolveUnitTarget(_loader, caster, ab, cell);
                    StatusEffectData e = ab.statusEffect;
                    if (t == null || e == null || t.HasStatusEffect(e.id)) return 0f;
                    bool friendly = t.owner == owner || GameSession.AreAllies(t.owner, owner);
                    float v = StatusBenefit(e, ab, t);
                    if (v == 0f) return 0f;
                    if (friendly)
                    {
                        // Buff hanya bermakna bila pasukan sudah dekat musuh.
                        if (v < 0f || NearestDistance(t.EffectiveCell, VisibleEnemyUnits(owner)) > P.contactDistance) return 0f;
                        s = v * UnitValue(t.Definition) * 0.5f;
                    }
                    else
                    {
                        if (v > 0f || !_ic.BotCanTarget(owner, cell)) return 0f;
                        s = -v * UnitValue(t.Definition) * 0.5f;
                    }
                    break;
                }
                case AbilityKind.ClearMine:
                    s = 0.3f; break;
                case AbilityKind.SabotageProduction:
                {
                    BuildingView sb = _loader.GetBuildingAt(cell);
                    var q = sb != null ? sb.GetComponent<ProductionQueue>() : null;
                    if (q == null || !q.HasCurrent || q.TurnsTotal <= 0) return 0f;
                    float invested = 1f - (float)q.TurnsRemaining / q.TurnsTotal;
                    s = invested * BuildingValue(sb) * 0.8f - casterValue * 0.5f;
                    break;
                }
                default: return 0f; // PlaceBuilding / SweepOut: tahap berikutnya (ranjau & terrain)
            }
            if (s <= 0f) return 0f;
            if (ab.consumesCaster) s -= casterValue;
            if (ab.cooldownTurns > 0) s *= 1f - 0.04f * Mathf.Min(5, ab.cooldownTurns);
            return s * 1.05f; // sedikit preferensi: ability tidak memicu balasan serangan
        }

        /// <summary>Perkiraan manfaat efek bagi PENERIMA (positif = menguntungkan penerima), sekitar fraksi nilai unit.</summary>
        private static float StatusBenefit(StatusEffectData e, AbilityDefinition ab, UnitView t)
        {
            float v = 0f;
            v += e.powerDelta * 0.3f;
            v += (e.armorNormalDelta + e.armorExplosiveDelta * 0.5f) * 0.1f;
            v += e.visionDelta * 0.05f;
            v += e.speedDelta * 0.1f;
            v += e.maxHpPercentDelta / 100f;
            v += e.extraActions * 0.5f;
            if (e.healPercentOfMaxHpOnApply > 0f) v += e.healPercentOfMaxHpOnApply / 100f * (1f - (float)t.currentHp / Mathf.Max(1, t.GetMaxHp()));
            if (e.survivesLethalAtOne) v += 0.3f;
            if (e.blocksMovement) v -= 0.4f;
            int dur = ab.durationTurns > 0 ? ab.durationTurns : e.durationTurns;
            if (e.untilRepaired) dur = 3;
            return v * Mathf.Clamp(dur, 1, 3) / 2f;
        }

        /// <summary>Skor satu tembakan (tinggi = bagus). Negatif / nol = jangan.</summary>
        private float ScoreShot(int owner, PowerProfile power, float powerDelta, UnitView shooterUnit, Vector2Int from, Tgt t, bool ignoreArmor = false)
        {
            if (power == null) return 0f;
            TargetClass? tc, sc; ArmorProfile armor; int hp; float value;
            if (t.unit != null)
            {
                if (t.unit.currentHp <= 0) return 0f;
                tc = t.unit.GetTargetClass(); sc = t.unit.GetSecondaryTargetClass(); armor = t.unit.GetEffectiveArmor(); hp = t.unit.currentHp; value = UnitValue(t.unit.Definition);
            }
            else if (t.building != null)
            {
                if (t.building.currentHp <= 0) return 0f;
                tc = t.building.GetTargetClass(); sc = t.building.GetSecondaryTargetClass(); armor = t.building.GetEffectiveArmor(); hp = t.building.currentHp; value = BuildingValue(t.building);
            }
            else return 0f;

            int dmg = CombatResolver.CalculateDamage(power, tc, ignoreArmor ? null : armor, sc, powerDelta);
            if (dmg <= 0) return 0f;
            float bonus = tc.HasValue ? power.GetBonusPercent(tc.Value, sc) : 0f;
            float hit = bonus > 0f ? 1f : 1f - power.missChancePercent / 100f;
            float frac = Mathf.Min(1f, dmg * hit / hp);

            float score = frac * value;
            if (dmg >= hp) score += P.killBonus * value * hit;
            score += P.bonusDamageWeight * value * frac * Mathf.Clamp01(bonus / 100f);

            // Risiko: balasan serangan (hanya jarak 1, target unit selamat, aturan counter terpenuhi).
            if (shooterUnit != null && t.unit != null && dmg < hp && Dist(from, t.cell) == 1
                && t.unit.Definition != null && t.unit.Definition.power != null && t.unit.Definition.power.damagePerHit > 0
                && !t.unit.Definition.noCounterAttack && shooterUnit.Definition != null && !shooterUnit.Definition.cannotBeCountered)
            {
                int counter = CombatResolver.CalculateCounterDamage(t.unit.Definition.power, shooterUnit.GetTargetClass(), shooterUnit.GetEffectiveArmor(),
                    shooterUnit.GetSecondaryTargetClass(), t.unit.GetPowerDelta());
                float risk = (float)counter / Mathf.Max(1, shooterUnit.currentHp) * UnitValue(shooterUnit.Definition);
                score -= risk * P.riskWeight / P.aggression;
            }

            // Splash: jangan melukai sekutu (unit milik sendiri tidak terkena, tetapi sekutu tim lain terkena).
            if (power.hasAreaOfEffect)
            {
                int r = Mathf.Max(1, power.areaOfEffectRadius);
                for (int dx = -r; dx <= r; dx++)
                    for (int dy = -r; dy <= r; dy++)
                    {
                        int d = Mathf.Abs(dx) + Mathf.Abs(dy);
                        if (d < 1 || d > r) continue;
                        UnitView near = _loader.GetUnitAt(t.cell + new Vector2Int(dx, dy));
                        if (near != null && near.owner != owner && GameSession.AreAllies(near.owner, owner)) score -= 0.5f * UnitValue(near.Definition);
                    }
            }
            return score;
        }

        private struct Shot { public UnitView unit; public BuildingView building; public AbilityDefinition ability; public Vector2Int cell; public float score; }

        private IEnumerator AttackPhase(int owner, float started)
        {
            for (int guard = 0; guard < 300; guard++)
            {
                if (Aborted(owner) || TimedOut(started)) yield break;
                yield return Gate(owner);
                Shot best = default; bool found = false;

                foreach (UnitView u in MyUnits(owner))
                {
                    if (!_ic.BotCanShoot(u)) continue;
                    Vector2Int from = u.EffectiveCell;
                    foreach (Vector2Int cell in CellsInRange(from, u.Definition.power))
                    {
                        if (!_ic.BotCanTarget(owner, cell)) continue;
                        float s = ScoreShot(owner, u.Definition.power, u.GetPowerDelta(), u, from, Resolve(cell));
                        if (s > P.minAttackScore && (!found || s > best.score)) { best = new Shot { unit = u, cell = cell, score = s }; found = true; }
                    }
                }
                // Special ability: tidak memicu counter untuk serangan, dan buff/debuff/heal dinilai sendiri.
                foreach (UnitView u in MyUnits(owner))
                {
                    if (u.Definition == null || u.Definition.specialAbilities == null || u.IsMoving) continue;
                    foreach (AbilityDefinition ab in u.Definition.specialAbilities)
                    {
                        if (ab == null || !_ic.BotCanUseAbility(u, ab)) continue;
                        HashSet<Vector2Int> cells = AbilityExecutor.GetTargetCells(_loader, u, ab);
                        if (cells == null) continue;
                        foreach (Vector2Int cell in cells)
                        {
                            float s = ScoreAbility(owner, u, ab, cell);
                            if (s > P.minAttackScore && (!found || s > best.score)) { best = new Shot { unit = u, ability = ab, cell = cell, score = s }; found = true; }
                        }
                    }
                }
                foreach (BuildingView b in MyBuildings(owner))
                {
                    if (!_ic.BotCanShoot(b)) continue;
                    var from = new Vector2Int(b.gridX, b.gridY);
                    foreach (Vector2Int cell in CellsInRange(from, b.Definition.power))
                    {
                        if (!_ic.BotCanTarget(owner, cell)) continue;
                        float s = ScoreShot(owner, b.Definition.power, 0f, null, from, Resolve(cell));
                        if (s > P.minAttackScore && (!found || s > best.score)) { best = new Shot { building = b, cell = cell, score = s }; found = true; }
                    }
                }
                if (!found) yield break;

                FocusCamera(best.cell);
                if (best.unit != null && best.ability != null)
                {
                    Log(owner, $"{best.unit.typeId} ({best.unit.gridX},{best.unit.gridY}) memakai ability {best.ability.GetDisplayName()} ke {best.cell} skor {best.score:0.00}");
                    ShowInfo(best.unit);
                    yield return _ic.BotUseAbility(best.unit, best.ability, best.cell);
                }
                else if (best.unit != null)
                {
                    Log(owner, $"{best.unit.typeId} ({best.unit.gridX},{best.unit.gridY}) menembak {best.cell} skor {best.score:0.00}");
                    ShowInfo(best.unit);
                    yield return _ic.BotAttack(best.unit, best.cell);
                }
                else
                {
                    Log(owner, $"{best.building.typeId} menembak {best.cell} skor {best.score:0.00}");
                    ShowInfo(best.building);
                    yield return _ic.BotAttack(best.building, best.cell);
                }
                yield return Pause();
            }
        }

        private IEnumerable<Vector2Int> CellsInRange(Vector2Int from, PowerProfile power)
        {
            var data = _loader.CurrentMapData;
            int minR = Mathf.Max(1, power.minAttackRange), maxR = Mathf.Max(minR, power.maxAttackRange);
            for (int dx = -maxR; dx <= maxR; dx++)
                for (int dy = -maxR; dy <= maxR; dy++)
                {
                    int d = Mathf.Abs(dx) + Mathf.Abs(dy);
                    if (d < minR || d > maxR) continue;
                    var c = new Vector2Int(from.x + dx, from.y + dy);
                    if (c.x < 0 || c.y < 0 || c.x >= data.mapWidth || c.y >= data.mapHeight) continue;
                    yield return c;
                }
        }

        // ------------------------------------------------------------------ Gerak
        private bool IsMovableCombat(UnitView u)
        {
            if (u == null || u.currentHp <= 0 || u.IsMoving || u.Definition == null || u.supplyLoaded) return false;
            if (u.Definition.power == null || u.Definition.power.damagePerHit <= 0) return false; // tahap 1: unit non-tempur diam
            if (u.IsGarrisoned)
            {
                // Tahap 1: unit di dalam pabrik / TC berjalan keluar (aturan garnisun kapasitas-1 menyusul di tahap 2); penghuni bunker & unit pembawa tetap.
                BuildingView host = u.Carrier != null ? u.Carrier.HostBuilding : null;
                if (host == null || host.Definition == null || !(host.Definition.canProduceUnits || host.Definition.IsTownCenter)) return false;
            }
            return _ic.CanReallyMove(u);
        }

        private IEnumerator MovePhase(int owner, float started)
        {
            List<UnitView> movers = new List<UnitView>();
            foreach (UnitView u in MyUnits(owner)) if (IsMovableCombat(u)) movers.Add(u);
            if (movers.Count == 0) yield break;

            List<UnitView> enemies = VisibleEnemyUnits(owner);
            var moved = new HashSet<UnitView>();

            // ---- 1. Maju sambil menembak: pindah ke sel yang memberi tembakan terbaik (dikurangi ancaman di sel itu).
            if (enemies.Count > 0 || KnownEnemyBuildings(owner).Count > 0)
            {
                var targetCells = CollectTargetCells(owner);
                foreach (UnitView u in movers)
                {
                    if (Aborted(owner) || TimedOut(started)) yield break;
                    yield return Gate(owner);
                    int needActions = u.Definition.movementUsesAction ? 2 : 1;
                    if (u.actionsRemaining < needActions || u.HasStatusEffect(StatusEffectData.DisabledId)) continue;
                    var reach = _ic.BotReachable(u);
                    if (reach == null || reach.Count == 0) continue;

                    Vector2Int bestCell = default; float bestScore = P.minAttackScore; bool any = false;
                    foreach (Vector2Int cell in reach.Keys)
                    {
                        float shot = BestShotFrom(owner, u, cell, targetCells);
                        if (shot <= 0f) continue;
                        float s = shot - PositionThreat(owner, u, cell, enemies) * UnitValue(u.Definition) * 0.35f * P.riskWeight / P.aggression;
                        if (s > bestScore) { bestScore = s; bestCell = cell; any = true; }
                    }
                    if (!any) continue;
                    FocusCamera(bestCell);
                    if (_ic.BotMove(u, bestCell, out _))
                    {
                        Log(owner, $"{u.typeId} maju ke {bestCell} untuk menembak (skor {bestScore:0.00})");
                        moved.Add(u);
                        yield return Pause();
                    }
                }
            }

            // ---- 2. Capture: tiap bangunan yang bisa direbut dapat satu perebut terdekat.
            List<BuildingView> caps = CapturableBuildings(owner);
            if (caps.Count > 0)
            {
                var pairs = new List<(float d, UnitView u, BuildingView b)>();
                foreach (UnitView u in movers)
                {
                    if (moved.Contains(u) || !u.Definition.canCaptureBuildings) continue;
                    foreach (BuildingView b in caps)
                        if (UnitInteractionController.BotCanCapture(u, b)) pairs.Add((Dist(u.EffectiveCell, new Vector2Int(b.gridX, b.gridY)), u, b));
                }
                pairs.Sort((a, b) => a.d.CompareTo(b.d));
                var usedU = new HashSet<UnitView>(); var usedB = new HashSet<BuildingView>();
                foreach (var p in pairs)
                {
                    if (Aborted(owner) || TimedOut(started)) yield break;
                    yield return Gate(owner);
                    if (usedU.Contains(p.u) || usedB.Contains(p.b)) continue;
                    usedU.Add(p.u); usedB.Add(p.b);
                    var goal = new Vector2Int(p.b.gridX, p.b.gridY);
                    FocusCamera(goal);
                    if (_ic.BotMove(p.u, goal, out bool arrived))
                    {
                        Log(owner, $"{p.u.typeId} menuju {p.b.typeId} ({goal.x},{goal.y}) untuk merebut{(arrived ? " (tiba)" : "")}");
                        moved.Add(p.u);
                        yield return Pause();
                    }
                }
            }

            // ---- 3. Maju bersama pasukan ke objektif (atau menjelajah kalau musuh belum ditemukan).
            var rest = new List<UnitView>();
            foreach (UnitView u in movers) if (!moved.Contains(u) && !u.IsMoving && _ic.CanReallyMove(u)) rest.Add(u);
            if (rest.Count == 0) yield break;

            Vector2 centroid = Vector2.zero;
            foreach (UnitView u in rest) centroid += (Vector2)u.EffectiveCell;
            centroid /= rest.Count;

            Vector2Int? objective = ChooseObjective(owner, centroid, enemies);
            if (!objective.HasValue) yield break;

            var dists = new List<int>();
            foreach (UnitView u in rest) dists.Add(Dist(u.EffectiveCell, objective.Value));
            dists.Sort();
            int median = dists[dists.Count / 2];

            foreach (UnitView u in rest)
            {
                if (Aborted(owner) || TimedOut(started)) yield break;
                yield return Gate(owner);
                int d = Dist(u.EffectiveCell, objective.Value);
                bool contact = NearestDistance(u.EffectiveCell, enemies) <= P.contactDistance;
                if (rest.Count >= 3 && !contact && d < median - P.groupLeash) continue; // terlalu jauh di depan: tunggu pasukan
                if (d <= 1) continue;
                if (_ic.BotMove(u, objective.Value, out _))
                {
                    Log(owner, $"{u.typeId} maju menuju {objective.Value}");
                    yield return Pause();
                }
            }
        }

        private List<Vector2Int> CollectTargetCells(int owner)
        {
            var cells = new List<Vector2Int>();
            foreach (UnitView e in VisibleEnemyUnits(owner)) cells.Add(e.EffectiveCell);
            foreach (BuildingView b in KnownEnemyBuildings(owner))
            {
                var c = new Vector2Int(b.gridX, b.gridY);
                if (_ic.BotCanTarget(owner, c)) cells.Add(c);
            }
            return cells;
        }

        /// <summary>Skor tembakan terbaik dari sel 'from' ke salah satu sel target (0 = tidak ada).</summary>
        private float BestShotFrom(int owner, UnitView u, Vector2Int from, List<Vector2Int> targetCells)
        {
            PowerProfile pw = u.Definition.power;
            int minR = Mathf.Max(1, pw.minAttackRange), maxR = Mathf.Max(minR, pw.maxAttackRange);
            float best = 0f;
            foreach (Vector2Int c in targetCells)
            {
                int d = Dist(from, c);
                if (d < minR || d > maxR) continue;
                if (!_ic.BotCanTarget(owner, c)) continue;
                float s = ScoreShot(owner, pw, u.GetPowerDelta(), u, from, Resolve(c));
                if (s > best) best = s;
            }
            return best;
        }

        /// <summary>Perkiraan bagian HP unit yang hilang kalau berdiri di sel itu (musuh yang bisa menjangkau sel itu giliran depan).</summary>
        private float PositionThreat(int owner, UnitView u, Vector2Int cell, List<UnitView> enemies)
        {
            float total = 0f;
            foreach (UnitView e in enemies)
            {
                if (e == null || e.currentHp <= 0 || e.Definition == null || e.Definition.power == null || e.Definition.power.damagePerHit <= 0) continue;
                float reach = e.Definition.speed + e.Definition.power.maxAttackRange;
                if (Dist(cell, e.EffectiveCell) > reach) continue;
                total += CombatResolver.CalculateDamage(e.Definition.power, u.GetTargetClass(), u.GetEffectiveArmor(), u.GetSecondaryTargetClass(), e.GetPowerDelta())
                         * Mathf.Max(1, e.Definition.power.attackCount);
            }
            foreach (BuildingView b in KnownEnemyBuildings(owner))
            {
                if (b.Definition == null || !b.Definition.CanAttack || b.IsUnderConstruction) continue;
                if (Dist(cell, new Vector2Int(b.gridX, b.gridY)) > b.Definition.power.maxAttackRange) continue;
                total += CombatResolver.CalculateDamage(b.Definition.power, u.GetTargetClass(), u.GetEffectiveArmor(), u.GetSecondaryTargetClass(), 0f)
                         * Mathf.Max(1, b.Definition.power.attackCount);
            }
            return Mathf.Min(1.5f, total / Mathf.Max(1, u.currentHp));
        }

        private static int NearestDistance(Vector2Int from, List<UnitView> enemies)
        {
            int best = int.MaxValue;
            foreach (UnitView e in enemies) if (e != null) best = Mathf.Min(best, Dist(from, e.EffectiveCell));
            return best;
        }

        /// <summary>Tujuan pasukan: aset musuh terdekat dari titik tengah pasukan (bangunan penting diprioritaskan); kalau tak ada, titik jelajah.</summary>
        private Vector2Int? ChooseObjective(int owner, Vector2 centroid, List<UnitView> enemies)
        {
            Vector2Int? best = null; float bestD = float.MaxValue;
            foreach (UnitView e in enemies)
            {
                Vector2Int c = e.EffectiveCell;
                float d = Mathf.Abs(c.x - centroid.x) + Mathf.Abs(c.y - centroid.y);
                if (d < bestD) { bestD = d; best = c; }
            }
            foreach (BuildingView b in KnownEnemyBuildings(owner))
            {
                var c = new Vector2Int(b.gridX, b.gridY);
                float d = Mathf.Abs(c.x - centroid.x) + Mathf.Abs(c.y - centroid.y) - 3f * BuildingValue(b) * 0.5f; // bangunan bernilai sedikit lebih menarik
                if (d < bestD) { bestD = d; best = c; }
            }
            if (best.HasValue) return best;
            return ExploreTarget(owner, centroid);
        }
    }
}