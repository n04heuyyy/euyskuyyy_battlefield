// Pengelola audio GLOBAL (tetap hidup antar scene). Dibuat otomatis saat pertama dipakai - tidak wajib ditaruh di scene.
//   Musik : AudioManager.PlayMusic(clips, shuffle, fadeSeconds)  (dipakai SceneMusic)
//   SFX   : AudioManager.PlaySfx(clip, volume)  - selalu diputar PENUH (tidak dipotong), tanpa jeda awal (hening di awal klip dipangkas otomatis).
//           PlaySfxFor(unit, clip, volume) / PlaySfxAt(cell, clip, volume) = versi yang hanya terdengar kalau unit/sel itu terlihat pemain aktif.
//   Loop  : AudioManager.PlayLoop(clip, volume) -> handle, handle.Stop()  (suara gerak unit; Stop = berhenti mengulang, putaran yang sedang jalan diselesaikan)
//   Preload: AudioManager.PreloadDatabase(db) memuat semua klip yang direferensikan database di awal scene (supaya tidak ada jeda saat pertama dimainkan).
//   Variasi: setiap SFX diputar dengan pitch acak (default 0.95 - 1.05) supaya tidak jenuh. Atur global di GameAudioSettings (sfxPitchMin/Max, sfxVolumeJitter)
//           atau per pemanggilan lewat SfxOptions (lihat bagian "Polishing" di bawah). Bisa dipakai untuk suara UI, ledakan, langkah, dll.
//   Volume: MusicVolume / SfxVolume (0..1, disimpan di PlayerPrefs "MusicVolume" / "SfxVolume") - sambungkan slider options ke
//           AudioManager.MusicVolume = value; dan AudioManager.SfxVolume = value;

using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Map
{
    public class AudioManager : MonoBehaviour
    {
        public const string MusicKey = "MusicVolume";
        public const string SfxKey = "SfxVolume";

        private static AudioManager _instance;
        public static AudioManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<AudioManager>();
                    if (_instance == null)
                    {
                        var go = new GameObject("AudioManager");
                        _instance = go.AddComponent<AudioManager>();
                    }
                }
                return _instance;
            }
        }

        private static float _musicVolume = -1f, _sfxVolume = -1f;
        public static float MusicVolume
        {
            get { if (_musicVolume < 0f) _musicVolume = PlayerPrefs.GetFloat(MusicKey, 0.7f); return _musicVolume; }
            set { _musicVolume = Mathf.Clamp01(value); PlayerPrefs.SetFloat(MusicKey, _musicVolume); if (_instance != null) _instance.ApplyVolumes(); }
        }
        public static float SfxVolume
        {
            get { if (_sfxVolume < 0f) _sfxVolume = PlayerPrefs.GetFloat(SfxKey, 0.8f); return _sfxVolume; }
            set { _sfxVolume = Mathf.Clamp01(value); PlayerPrefs.SetFloat(SfxKey, _sfxVolume); if (_instance != null) _instance.ApplyVolumes(); }
        }

        private AudioSource _musicA, _musicB, _active;
        private readonly List<AudioSource> _sfxPool = new List<AudioSource>();
        private Coroutine _musicRoutine;
        private float _musicBase = 1f;

        private void Awake()
        {
            if (_instance != null && _instance != this) { Destroy(gameObject); return; }
            _instance = this;
            DontDestroyOnLoad(gameObject);
            _musicA = NewSource(false); _musicB = NewSource(false);
            _active = _musicA;
            for (int i = 0; i < 12; i++) _sfxPool.Add(NewSource(false));
        }

        // ---------------- Fokus aplikasi: audio berhenti sementara saat jendela kehilangan fokus (tidak jalan di latar belakang) dan LANJUT saat kembali ----------------
        private bool _paused;
        private void OnApplicationFocus(bool focus) { SetPaused(!focus); }
        private void OnApplicationPause(bool paused) { SetPaused(paused); }

        private void SetPaused(bool paused)
        {
            if (_paused == paused) return;
            _paused = paused;
            foreach (AudioSource s in GetComponents<AudioSource>())
            {
                if (s == null) continue;
                if (paused) s.Pause(); else s.UnPause();
            }
        }

        private AudioSource NewSource(bool loop)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false; s.loop = loop; s.spatialBlend = 0f;
            return s;
        }

        private void ApplyVolumes()
        {
            if (_active != null) _active.volume = _musicBase * MusicVolume;
        }

        // ---------------- Musik ----------------
        private static readonly List<AudioClip> s_current = new List<AudioClip>();
        private static bool s_shuffle;

        /// <summary>Mainkan daftar lagu berurutan (atau acak) dengan crossfade. Kalau daftar yang sama sudah diputar, dibiarkan.</summary>
        public static void PlayMusic(IList<AudioClip> clips, bool shuffle = false, float fadeSeconds = 1.5f)
        {
            if (clips == null || clips.Count == 0) return;
            var inst = Instance;
            bool same = s_current.Count == clips.Count;
            if (same) for (int i = 0; i < clips.Count; i++) if (s_current[i] != clips[i]) { same = false; break; }
            if (same && inst._musicRoutine != null) return;
            s_current.Clear(); foreach (AudioClip c in clips) if (c != null) s_current.Add(c);
            s_shuffle = shuffle;
            if (s_current.Count == 0) return;
            if (inst._musicRoutine != null) inst.StopCoroutine(inst._musicRoutine);
            inst._musicRoutine = inst.StartCoroutine(inst.MusicLoop(fadeSeconds));
        }

        public static void StopMusic(float fadeSeconds = 1f)
        {
            if (_instance == null) return;
            if (_instance._musicRoutine != null) _instance.StopCoroutine(_instance._musicRoutine);
            _instance._musicRoutine = null;
            s_current.Clear();
            _instance.StartCoroutine(_instance.FadeOut(_instance._active, fadeSeconds));
        }

        private IEnumerator FadeOut(AudioSource src, float seconds)
        {
            float start = src.volume, t = 0f;
            while (t < seconds) { t += Time.unscaledDeltaTime; src.volume = Mathf.Lerp(start, 0f, t / seconds); yield return null; }
            src.Stop();
        }

        private IEnumerator MusicLoop(float fade)
        {
            int index = s_shuffle ? Random.Range(0, s_current.Count) : 0;
            while (s_current.Count > 0)
            {
                AudioClip clip = s_current[Mathf.Clamp(index, 0, s_current.Count - 1)];
                AudioSource prev = _active;
                _active = _active == _musicA ? _musicB : _musicA;
                _active.clip = clip; _active.volume = 0f; _active.Play();
                float t = 0f;
                while (t < fade)
                {
                    t += Time.unscaledDeltaTime;
                    float k = fade > 0f ? Mathf.Clamp01(t / fade) : 1f;
                    _active.volume = k * _musicBase * MusicVolume;
                    if (prev.isPlaying || _paused) prev.volume = (1f - k) * _musicBase * MusicVolume;
                    yield return null;
                }
                prev.Stop();
                _active.volume = _musicBase * MusicVolume;
                // tunggu sampai mendekati akhir lagu (sisakan waktu crossfade)
                while ((_active.isPlaying || _paused) && _active.clip != null && _active.time < _active.clip.length - fade - 0.05f) { _active.volume = _musicBase * MusicVolume; yield return null; }
                if (s_current.Count > 1) index = s_shuffle ? NextRandom(index) : (index + 1) % s_current.Count;
            }
        }

        private static int NextRandom(int current)
        {
            int n = s_current.Count;
            int r = Random.Range(0, n - 1);
            return r >= current ? r + 1 : r;
        }

        // ---------------- SFX ----------------
        private const int MaxSfxSources = 48;

        // ---------------- Polishing: variasi pitch / volume ----------------
        /// <summary>Nilai bawaan kalau GameAudioSettings tidak ada. Kalau ada, nilai di GameAudioSettings yang dipakai.</summary>
        public static float DefaultPitchMin = 0.95f, DefaultPitchMax = 1.05f, DefaultVolumeJitter = 0f;

        /// <summary>Opsi satu kali putar. SfxOptions.Varied(v) = variasi bawaan, SfxOptions.Plain(v) = tanpa variasi (UI preview, suara yang harus persis sama),
        /// SfxOptions.Range(v, min, max) = rentang pitch sendiri (mis. ledakan besar lebih rendah 0.85-1.0).</summary>
        public struct SfxOptions
        {
            public float volume;
            public float pitchMin, pitchMax;   // pitch dipilih acak di antara keduanya (1 = asli)
            public float volumeJitter;         // 0.1 = volume berubah acak +-10%
            public static SfxOptions Varied(float volume = 1f)
            {
                ResolveDefaults(out float a, out float b, out float j);
                return new SfxOptions { volume = volume, pitchMin = a, pitchMax = b, volumeJitter = j };
            }
            public static SfxOptions Plain(float volume = 1f)
            {
                return new SfxOptions { volume = volume, pitchMin = 1f, pitchMax = 1f, volumeJitter = 0f };
            }
            public static SfxOptions Range(float volume, float pitchMin, float pitchMax, float volumeJitter = 0f)
            {
                return new SfxOptions { volume = volume, pitchMin = pitchMin, pitchMax = pitchMax, volumeJitter = volumeJitter };
            }
        }

        private static void ResolveDefaults(out float pitchMin, out float pitchMax, out float jitter)
        {
            GameAudioSettings s = GameAudioSettings.Current;
            pitchMin = s != null ? s.sfxPitchMin : DefaultPitchMin;
            pitchMax = s != null ? s.sfxPitchMax : DefaultPitchMax;
            jitter = s != null ? s.sfxVolumeJitter : DefaultVolumeJitter;
        }

        private static float RollPitch(float min, float max)
        {
            if (max < min) { float t = min; min = max; max = t; }
            return Mathf.Approximately(min, max) ? min : Random.Range(min, max);
        }

        private static float RollVolume(float volume, float jitter)
        {
            volume = Mathf.Clamp01(volume);
            if (jitter > 0f) volume = Mathf.Clamp01(volume * (1f + Random.Range(-jitter, jitter)));
            return volume;
        }

        /// <summary>SFX dengan variasi bawaan (pitch acak 0.95 - 1.05).</summary>
        public static void PlaySfx(AudioClip clip, float volume = 1f)
        {
            PlaySfx(clip, SfxOptions.Varied(volume));
        }

        /// <summary>Pilih satu klip acak dari daftar (tidak mengulang klip yang sama dua kali berturut-turut) lalu mainkan dengan variasi bawaan.</summary>
        public static void PlaySfx(IList<AudioClip> clips, float volume = 1f)
        {
            PlaySfx(PickNoRepeat(clips), SfxOptions.Varied(volume));
        }

        private static readonly Dictionary<int, AudioClip> s_lastPicked = new Dictionary<int, AudioClip>();
        /// <summary>Klip acak dari daftar, menghindari klip yang sama dengan pilihan terakhir dari daftar ini (kalau daftar punya &gt; 1 klip).</summary>
        public static AudioClip PickNoRepeat(IList<AudioClip> clips)
        {
            if (clips == null || clips.Count == 0) return null;
            int key = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(clips);
            s_lastPicked.TryGetValue(key, out AudioClip last);
            AudioClip pick = null;
            for (int i = 0; i < 8 && (pick == null || (pick == last && clips.Count > 1)); i++) pick = clips[Random.Range(0, clips.Count)];
            s_lastPicked[key] = pick;
            return pick;
        }

        /// <summary>Mainkan SFX sampai selesai. Sumber suara tidak pernah "dicuri" dari suara yang masih berbunyi kecuali semua 48 slot penuh.</summary>
        public static void PlaySfx(AudioClip clip, SfxOptions o)
        {
            if (clip == null) return;
            var inst = Instance;
            AudioSource src = null;
            foreach (AudioSource s in inst._sfxPool) if (!s.isPlaying) { src = s; break; }
            if (src == null && inst._sfxPool.Count < MaxSfxSources) { src = inst.NewSource(false); inst._sfxPool.Add(src); }
            if (src == null)
            {
                // Semua slot penuh: korbankan suara yang paling hampir selesai.
                float bestLeft = float.MaxValue;
                foreach (AudioSource s in inst._sfxPool)
                {
                    float left = s.clip != null ? s.clip.length - s.time : 0f;
                    if (left < bestLeft) { bestLeft = left; src = s; }
                }
                src.Stop();
            }
            src.clip = clip;
            src.volume = RollVolume(o.volume, o.volumeJitter) * SfxVolume;
            src.pitch = RollPitch(o.pitchMin, o.pitchMax);
            src.timeSamples = LeadInSamples(clip);
            src.Play();
        }

        // ---------------- Tanpa jeda awal ----------------
        // Banyak file SFX punya hening di awal. Dicari sekali per klip (sampel pertama yang bukan hening), lalu pemutaran dimulai dari situ.
        private static readonly Dictionary<AudioClip, int> s_leadIn = new Dictionary<AudioClip, int>();
        private const float SilenceThreshold = 0.015f;
        private const float MaxLeadInSeconds = 0.6f;

        private static int LeadInSamples(AudioClip clip)
        {
            if (clip == null) return 0;
            if (s_leadIn.TryGetValue(clip, out int cached)) return cached;
            int result = 0;
            try
            {
                if (clip.loadType == AudioClipLoadType.Streaming) { s_leadIn[clip] = 0; return 0; }
                if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
                if (clip.loadState != AudioDataLoadState.Loaded) return 0; // belum siap: coba lagi di pemutaran berikutnya
                int ch = Mathf.Max(1, clip.channels);
                int frames = Mathf.Min(clip.samples, Mathf.CeilToInt(clip.frequency * MaxLeadInSeconds));
                if (frames > 0)
                {
                    var data = new float[frames * ch];
                    if (clip.GetData(data, 0))
                    {
                        int first = -1;
                        for (int i = 0; i < data.Length; i++) if (Mathf.Abs(data[i]) > SilenceThreshold) { first = i / ch; break; }
                        if (first > 0) result = Mathf.Max(0, first - Mathf.CeilToInt(clip.frequency * 0.004f)); // sisakan 4 ms
                        if (first < 0) result = 0; // seluruh awal hening: biarkan apa adanya
                    }
                }
            }
            catch (System.Exception) { result = 0; }
            s_leadIn[clip] = result;
            return result;
        }

        /// <summary>Muat semua AudioClip yang direferensikan database (unit, bangunan, senjata, ability, pengaturan audio) sekarang, bukan saat pertama dimainkan.</summary>
        public static void PreloadDatabase(Object root)
        {
            if (root == null) return;
            var clips = new HashSet<AudioClip>();
            CollectClips(root, clips, new HashSet<object>(), 0);
            foreach (AudioClip c in clips)
            {
                if (c == null) continue;
                try { if (c.loadType != AudioClipLoadType.Streaming && c.loadState == AudioDataLoadState.Unloaded) c.LoadAudioData(); }
                catch (System.Exception) { /* klip bermasalah tidak boleh menggagalkan load map */ }
            }
            Instance.gameObject.name = "AudioManager"; // pastikan instance (dan sumber suaranya) sudah dibuat sebelum dibutuhkan
        }

        private static void CollectClips(object obj, HashSet<AudioClip> clips, HashSet<object> visited, int depth)
        {
            if (obj == null || depth > 8) return;
            // Field Object yang belum diisi di Editor bukan null C# biasa ("fake null"): cek lewat operator == milik Unity, kalau tidak dia ikut terkumpul dan error saat dibaca.
            if (obj is Object uo && uo == null) return;
            if (obj is AudioClip ac) { clips.Add(ac); return; }
            System.Type t = obj.GetType();
            if (t.IsPrimitive || t.IsEnum || obj is string) return;
            if (obj is Object && !(obj is ScriptableObject)) return; // Sprite, Texture, dll tidak ditelusuri
            if (t.Namespace != null && t.Namespace.StartsWith("UnityEngine") && !(obj is ScriptableObject)) return; // Vector, Color, AnimationCurve, ...
            if (!t.IsValueType && !visited.Add(obj)) return;

            if (obj is System.Collections.IEnumerable list)
            {
                foreach (object item in list) CollectClips(item, clips, visited, depth + 1);
                return;
            }
            const System.Reflection.BindingFlags f = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            for (System.Type cur = t; cur != null && cur != typeof(ScriptableObject) && cur != typeof(object); cur = cur.BaseType)
            {
                foreach (System.Reflection.FieldInfo fi in cur.GetFields(f | System.Reflection.BindingFlags.DeclaredOnly))
                {
                    if (fi.IsStatic || fi.FieldType.IsPrimitive || fi.FieldType == typeof(string) || fi.FieldType.IsEnum) continue;
                    if (!fi.IsPublic && fi.GetCustomAttributes(typeof(SerializeField), false).Length == 0) continue;
                    object val;
                    try { val = fi.GetValue(obj); } catch (System.Exception) { continue; }
                    CollectClips(val, clips, visited, depth + 1);
                }
            }
        }

        /// <summary>SFX milik sebuah unit: hanya terdengar kalau unit itu terlihat oleh pemain yang sedang aktif (tidak membocorkan gerakan di balik kabut).</summary>
        public static void PlaySfxFor(UnitView unit, AudioClip clip, float volume = 1f)
        {
            if (clip == null) return;
            if (unit != null && !AudibleToViewer(unit)) return;
            PlaySfx(clip, volume);
        }

        public static void PlaySfxFor(UnitView unit, AudioClip clip, SfxOptions options)
        {
            if (clip == null) return;
            if (unit != null && !AudibleToViewer(unit)) return;
            PlaySfx(clip, options);
        }

        public static void PlaySfxAt(Vector2Int cell, AudioClip clip, float volume = 1f)
        {
            if (clip == null) return;
            if (FogOfWar.Active && !FogOfWar.CanSeeCell(FogOfWar.CurrentViewer, cell)) return;
            PlaySfx(clip, volume);
        }

        private static bool AudibleToViewer(UnitView unit)
        {
            if (!FogOfWar.Active && (unit.Definition == null || !unit.Definition.isStealthUnit)) return true;
            return unit.IsVisibleTo(FogOfWar.CurrentViewer);
        }

        public class LoopHandle
        {
            internal AudioSource source;
            internal float volume;
            /// <summary>Berhenti mengulang. Putaran yang sedang berbunyi DISELESAIKAN sampai akhir klip (tidak dipotong mendadak).</summary>
            public void Stop() { if (source != null) { source.loop = false; source = null; } }
        }

        /// <summary>Suara berulang (mis. suara gerak unit selama bergerak). Panggil handle.Stop() saat selesai: klip diselesaikan penuh, tidak dipotong.</summary>
        public static LoopHandle PlayLoop(AudioClip clip, float volume = 1f, bool varyPitch = true)
        {
            if (clip == null) return null;
            var inst = Instance;
            var src = inst.gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false; src.loop = true; src.spatialBlend = 0f;
            src.clip = clip; src.volume = Mathf.Clamp01(volume) * SfxVolume;
            if (varyPitch) { ResolveDefaults(out float pMin, out float pMax, out _); src.pitch = RollPitch(pMin, pMax); } // sekali per putaran suara, bukan per pengulangan
            src.timeSamples = LeadInSamples(clip);
            src.Play();
            var h = new LoopHandle { source = src, volume = volume };
            inst.StartCoroutine(inst.ReleaseLoop(src));
            return h;
        }

        private IEnumerator ReleaseLoop(AudioSource src)
        {
            yield return null;
            while (src != null && (src.isPlaying || _paused)) yield return null; // jangan dibuang selagi masih berbunyi / sedang dijeda
            if (src != null) Destroy(src);
        }
    }
}