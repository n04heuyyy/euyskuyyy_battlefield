// AttackAnimator.cs
// Letakkan di: Assets/Scripts/Map/AttackAnimator.cs (folder mana pun di luar "Editor")
//
// Animasi serangan, ability, dan aksi membangun. Tidak perlu dipasang di scene (runner dibuat otomatis).
//
// Jenis animasi serangan (diatur per senjata di WeaponDefinition.visual, bisa digabung):
//  1. LUNGE      : sprite penyerang bergeser ke arah target lalu kembali (serangan jarak dekat). Saat puncak gerakan = saat kena.
//  2. SPRITE SERANG (attackFrames): sprite yang MUNCUL saat menyerang.
//       - attackTravels = true  -> terbang dari penyerang ke target (proyektil). Saat tiba = saat kena. Lurus (default) atau melengkung (attackArc).
//       - attackTravels = false -> muncul di depan penyerang sebentar (kilatan moncong / asap), lalu hilang. Saat kena = setelah fireLeadSeconds.
//  3. SPRITE KENA (hitFrames): sprite/animasi yang muncul di sel target saat kena (animasi frame sekali putar).
// Ability: icon ability terbang dari pemakai ke target (AbilityDefinition.showFlight), opsional animasi kena (hitFrames).
// Builder: icon palu terbang dari builder ke sel yang dibangun / diperbaiki.
//
// Urutan gambar: di atas unit, DI BAWAH fog (jadi tidak membocorkan gerakan di balik kabut). Damage popup tetap di atas fog.

using System;
using System.Collections;
using UnityEngine;

namespace Game.Map
{
    [Serializable]
    public class AttackVisual
    {
        [Header("1. Gerak penyerang (lunge)")]
        [Tooltip("Sprite penyerang bergeser ke arah target lalu kembali.")]
        public bool lunge = false;
        [Tooltip("Jarak geser maksimum (satuan sel).")]
        [Min(0f)] public float lungeDistance = 0.35f;
        [Tooltip("Durasi total pergi-pulang (detik). Kena terjadi di puncak (setengah durasi).")]
        [Min(0.05f)] public float lungeSeconds = 0.22f;

        [Header("2. Sprite saat menyerang")]
        [Tooltip("1 sprite = diam / lebih dari 1 = animasi frame (diulang selama tampil). Kosong = tidak ada sprite serang.")]
        public Sprite[] attackFrames;
        [Min(1f)] public float attackFps = 12f;
        [Tooltip("Ukuran sisi terpanjang sprite dalam satuan sel (0 = ukuran asli sprite).")]
        [Min(0f)] public float attackSize = 0.5f;
        [Tooltip("true = terbang ke target (proyektil). false = muncul di depan penyerang sebentar (kilatan moncong).")]
        public bool attackTravels = true;
        [Tooltip("Waktu terbang sprite serang (detik), SAMA untuk jarak berapa pun (default 1 detik): tembakan jauh tidak jadi lama. Waktu kena = nilai ini.")]
        [Min(0.1f)] public float attackSeconds = 1f;
        [Tooltip("Centang untuk kecepatan tetap (sel per detik, di bawah) menggantikan waktu tetap: jarak jauh = lebih lama.")]
        public bool constantSpeed = false;
        [Tooltip("Hanya dipakai kalau Constant Speed dicentang: kecepatan terbang (sel per detik).")]
        [Min(0.5f)] public float attackSpeed = 12f;
        /// <summary>0 = pakai kecepatan tetap; &gt; 0 = waktu terbang tetap (detik).</summary>
        public float FixedSeconds => constantSpeed ? 0f : attackSeconds;
        [Tooltip("Lintasan MELENGKUNG (mortir, howitzer, granat) daripada lurus ke target.")]
        public bool attackArc = false;
        [Tooltip("Tinggi puncak lengkung (satuan sel).")]
        [Min(0f)] public float arcHeight = 1.0f;
        [Tooltip("Sprite diputar mengikuti arah terbang. Sprite digambar menghadap KANAN.")]
        public bool rotateToDirection = true;
        [Tooltip("Tambahan putaran (derajat) kalau sprite tidak digambar menghadap kanan.")]
        public float rotationOffset = 0f;
        [Tooltip("Hanya kalau attackTravels = false: jarak kilatan dari penyerang ke arah target (satuan sel).")]
        [Min(0f)] public float muzzleOffset = 0.4f;
        [Tooltip("Hanya kalau attackTravels = false: lama kilatan tampil (detik).")]
        [Min(0.05f)] public float muzzleSeconds = 0.15f;

        [Header("3. Sprite saat kena (di sel target)")]
        public Sprite[] hitFrames;
        [Min(1f)] public float hitFps = 14f;
        [Tooltip("Ukuran sisi terpanjang sprite dalam satuan sel (0 = ukuran asli).")]
        [Min(0f)] public float hitSize = 0.8f;
        [Tooltip("SEMENTARA: pakai efek kena hasil render kode (letupan + cincin yang membesar lalu memudar) menggantikan Hit Frames. Dipakai selagi sprite kena belum siap; tidak semua senjata perlu. Ukuran = Hit Size.")]
        public bool useRenderedHit = false;
        [Tooltip("Warna efek kena versi render (hanya kalau Use Rendered Hit dicentang).")]
        public Color renderedHitColor = new Color(1f, 0.65f, 0.15f, 1f);
        [Tooltip("Lama efek kena versi render (detik).")]
        [Min(0.05f)] public float renderedHitSeconds = 0.35f;

        public bool HasAttackSprite => attackFrames != null && attackFrames.Length > 0 && attackFrames[0] != null;
        public bool HasHitSprite => hitFrames != null && hitFrames.Length > 0 && hitFrames[0] != null;
        /// <summary>Ada efek kena yang bisa diputar: versi render (opsi) atau sprite kena.</summary>
        public bool HasHitEffect => useRenderedHit || HasHitSprite;
        public bool HasMotion => lunge || HasAttackSprite;
    }

    public static class AttackAnimator
    {
        public const int BaseSortingOrder = 400; // di atas unit, di bawah fog (FogOfWar.sortingOrder default 1000)

        // ---------------- Runner (coroutine tanpa komponen di scene) ----------------
        private class Runner : MonoBehaviour { }
        private static Runner s_runner;
        private static Runner GetRunner()
        {
            if (s_runner == null)
            {
                var go = new GameObject("AttackFxRunner") { hideFlags = HideFlags.HideInHierarchy };
                s_runner = go.AddComponent<Runner>();
            }
            return s_runner;
        }

        public static void Run(IEnumerator routine)
        {
            if (routine != null) GetRunner().StartCoroutine(routine);
        }

        private static float CellUnit(GridMapLoader map)
        {
            Vector3 cs = map != null && map.grid != null ? map.grid.cellSize : Vector3.one;
            return Mathf.Max(0.01f, Mathf.Min(Mathf.Abs(cs.x), Mathf.Abs(cs.y)));
        }

        private static SpriteRenderer MakeSprite(Sprite sp, Vector3 pos, float sizeCells, float cell, Transform sortRef, int orderOffset, out GameObject go)
        {
            go = new GameObject("AttackFx");
            go.transform.position = pos;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            int order = BaseSortingOrder + orderOffset;
            int layer = 0;
            if (sortRef != null)
            {
                var rsr = sortRef.GetComponentInChildren<SpriteRenderer>();
                if (rsr != null) { layer = rsr.sortingLayerID; order = Mathf.Max(order, rsr.sortingOrder + 50 + orderOffset); }
            }
            sr.sortingLayerID = layer;
            sr.sortingOrder = order;
            if (sizeCells > 0f && sp != null)
            {
                float m = Mathf.Max(sp.bounds.size.x, sp.bounds.size.y);
                if (m > 0.0001f) go.transform.localScale = Vector3.one * (cell * sizeCells / m);
            }
            return sr;
        }

        public static float FlightSeconds(GridMapLoader map, Vector3 from, Vector3 to, float speedCells, float fixedSeconds = 0f)
        {
            if (fixedSeconds > 0f) return Mathf.Max(0.05f, fixedSeconds); // waktu tetap: tidak bergantung jarak
            float cell = CellUnit(map);
            return Mathf.Max(0.08f, Vector3.Distance(from, to) / Mathf.Max(0.5f, speedCells) / cell);
        }

        // ---------------- Terbang (proyektil / icon ability / palu builder) ----------------
        /// <summary>Sprite terbang dari -> ke, lurus atau melengkung. Selesai saat tiba (sprite dihancurkan). Bisa di-yield langsung atau dijalankan lewat Run().</summary>
        public static IEnumerator Fly(GridMapLoader map, Sprite[] frames, float fps, Vector3 from, Vector3 to, float sizeCells, float speedCells,
            bool arc, float arcCells, bool rotate, float rotOffset, Transform sortRef, float fixedSeconds = 0f)
        {
            if (frames == null || frames.Length == 0 || frames[0] == null) yield break;
            float cell = CellUnit(map);
            SpriteRenderer sr = MakeSprite(frames[0], from, sizeCells, cell, sortRef, 1, out GameObject go);
            Transform tr = go.transform;
            float dur = FlightSeconds(map, from, to, speedCells, fixedSeconds);
            float t = 0f;
            Vector3 prev = from;
            while (t < dur && go != null)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / dur);
                Vector3 pos = Vector3.Lerp(from, to, k);
                if (arc) pos.y += arcCells * cell * 4f * k * (1f - k); // parabola, puncak = arcHeight
                tr.position = pos;
                if (rotate)
                {
                    Vector3 d = pos - prev;
                    if (d.sqrMagnitude > 1e-8f)
                    {
                        tr.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg + rotOffset);
                        sr.flipY = d.x < 0f; // sprite menghadap kanan: terbang ke kiri tidak boleh terbalik
                    }
                }
                if (frames.Length > 1) sr.sprite = frames[Mathf.Min(frames.Length - 1, (int)(t * fps) % frames.Length)];
                prev = pos;
                yield return null;
            }
            if (go != null) UnityEngine.Object.Destroy(go);
        }

        // ---------------- Sprite kena ----------------
        /// <summary>Animasi sekali putar di posisi dunia (fire-and-forget). 1 frame = tampil sebentar lalu memudar.</summary>
        public static void PlayHit(GridMapLoader map, Vector3 at, Sprite[] frames, float fps, float sizeCells)
        {
            if (frames == null || frames.Length == 0 || frames[0] == null) return;
            Run(HitRoutine(map, at, frames, fps, sizeCells));
        }

        /// <summary>Efek kena versi render (tanpa sprite): letupan bulat + cincin yang membesar lalu memudar. Fire-and-forget.</summary>
        public static void PlayRenderedHit(GridMapLoader map, Vector3 at, float sizeCells, Color color, float seconds)
        {
            Run(RenderedHitRoutine(map, at, sizeCells, color, Mathf.Max(0.05f, seconds)));
        }

        private static Sprite s_hitDisc, s_hitRing;

        private static IEnumerator RenderedHitRoutine(GridMapLoader map, Vector3 at, float sizeCells, Color color, float seconds)
        {
            if (s_hitDisc == null) s_hitDisc = ProceduralSprites.FilledCircle(64);
            if (s_hitRing == null) s_hitRing = ProceduralSprites.Ring(64, 5);
            float cell = CellUnit(map);
            float size = sizeCells > 0f ? sizeCells : 0.8f;
            SpriteRenderer disc = MakeSprite(s_hitDisc, at, 0f, cell, null, 2, out GameObject discGo);
            SpriteRenderer ring = MakeSprite(s_hitRing, at, 0f, cell, null, 3, out GameObject ringGo);
            float unit = cell * size / Mathf.Max(0.0001f, s_hitDisc.bounds.size.x); // skala yang membuat sprite selebar 'size' sel
            float t = 0f;
            while (t < seconds && discGo != null && ringGo != null)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / seconds);
                discGo.transform.localScale = Vector3.one * unit * Mathf.Lerp(0.35f, 0.85f, 1f - (1f - k) * (1f - k));
                ringGo.transform.localScale = Vector3.one * unit * Mathf.Lerp(0.5f, 1.2f, k);
                disc.color = new Color(color.r, color.g, color.b, color.a * (1f - k) * 0.9f);
                ring.color = new Color(1f, 1f, 1f, color.a * (1f - k));
                yield return null;
            }
            if (discGo != null) UnityEngine.Object.Destroy(discGo);
            if (ringGo != null) UnityEngine.Object.Destroy(ringGo);
        }

        private static IEnumerator HitRoutine(GridMapLoader map, Vector3 at, Sprite[] frames, float fps, float sizeCells)
        {
            float cell = CellUnit(map);
            SpriteRenderer sr = MakeSprite(frames[0], at, sizeCells, cell, null, 2, out GameObject go);
            float total = frames.Length > 1 ? frames.Length / Mathf.Max(1f, fps) : 0.25f;
            float t = 0f;
            while (t < total && go != null)
            {
                t += Time.deltaTime;
                if (frames.Length > 1) sr.sprite = frames[Mathf.Min(frames.Length - 1, (int)(t * fps))];
                else sr.color = new Color(1f, 1f, 1f, Mathf.Clamp01(1f - t / total * 0.8f));
                yield return null;
            }
            if (go != null) UnityEngine.Object.Destroy(go);
        }

        // ---------------- Kilatan moncong (sprite serang yang tidak terbang) ----------------
        private static IEnumerator MuzzleRoutine(GridMapLoader map, Vector3 from, Vector3 to, AttackVisual v, Transform sortRef)
        {
            float cell = CellUnit(map);
            Vector3 dir = to - from; dir.z = 0f;
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.right;
            SpriteRenderer sr = MakeSprite(v.attackFrames[0], from + dir * (v.muzzleOffset * cell), v.attackSize, cell, sortRef, 1, out GameObject go);
            if (v.rotateToDirection)
            {
                go.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg + v.rotationOffset);
                sr.flipY = dir.x < 0f;
            }
            float t = 0f;
            while (t < v.muzzleSeconds && go != null)
            {
                t += Time.deltaTime;
                if (v.attackFrames.Length > 1) sr.sprite = v.attackFrames[Mathf.Min(v.attackFrames.Length - 1, (int)(t * v.attackFps) % v.attackFrames.Length)];
                yield return null;
            }
            if (go != null) UnityEngine.Object.Destroy(go);
        }

        // ---------------- Satu tembakan penuh ----------------
        /// <summary>
        /// Putar fase menembak: lunge penyerang + sprite serang. onImpact dipanggil PERSIS saat kena (proyektil tiba / puncak lunge / setelah fallbackDelay).
        /// Coroutine selesai setelah gerak penyerang kembali ke posisi semula. attacker = transform yang digeser untuk lunge (null = tanpa lunge).
        /// </summary>
        public static IEnumerator PlayShot(GridMapLoader map, Transform attacker, Vector3 from, Vector3 to, AttackVisual v, float fallbackDelay, Action onImpact)
        {
            float cell = CellUnit(map);
            bool proj = v != null && v.HasAttackSprite && v.attackTravels;
            bool flash = v != null && v.HasAttackSprite && !v.attackTravels;
            bool lunge = v != null && v.lunge && attacker != null;

            float impactAt;
            if (proj) impactAt = FlightSeconds(map, from, to, v.attackSpeed, v.FixedSeconds);
            else if (lunge) impactAt = v.lungeSeconds * 0.5f;
            else impactAt = Mathf.Max(0f, fallbackDelay);

            if (proj) Run(Fly(map, v.attackFrames, v.attackFps, from, to, v.attackSize, v.attackSpeed, v.attackArc, v.arcHeight, v.rotateToDirection, v.rotationOffset, attacker, v.FixedSeconds));
            else if (flash) Run(MuzzleRoutine(map, from, to, v, attacker));

            float total = Mathf.Max(impactAt, lunge ? v.lungeSeconds : 0f);
            Vector3 basePos = attacker != null ? attacker.position : Vector3.zero;
            if (lunge && attacker != null) _homes[attacker] = basePos;
            Vector3 dir = to - from; dir.z = 0f;
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.right;
            bool impacted = false;
            float t = 0f;
            while (t < total)
            {
                t += Time.deltaTime;
                if (lunge && attacker != null)
                {
                    float k = Mathf.Clamp01(t / v.lungeSeconds);
                    float off = k < 0.5f ? Mathf.SmoothStep(0f, 1f, k * 2f) : Mathf.SmoothStep(1f, 0f, (k - 0.5f) * 2f);
                    attacker.position = basePos + dir * (v.lungeDistance * cell * off);
                }
                if (!impacted && t >= impactAt) { impacted = true; onImpact?.Invoke(); }
                yield return null;
            }
            if (!impacted) onImpact?.Invoke();
            if (lunge && attacker != null) { attacker.position = basePos; _homes.Remove(attacker); }
        }

        // Posisi asli (sebelum lunge) penyerang yang sedang maju; dipakai supaya popup counter tetap di tempat biasa.
        private static readonly System.Collections.Generic.Dictionary<Transform, Vector3> _homes = new System.Collections.Generic.Dictionary<Transform, Vector3>();

        /// <summary>Posisi 'rumah' transform: posisi sebelum lunge kalau sedang lunge, kalau tidak posisinya sekarang.</summary>
        public static Vector3 HomePosition(Transform t)
        {
            if (t == null) return Vector3.zero;
            return _homes.TryGetValue(t, out Vector3 p) ? p : t.position;
        }
    }
}