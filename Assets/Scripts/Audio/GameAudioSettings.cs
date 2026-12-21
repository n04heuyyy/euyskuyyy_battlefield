// GameAudioSettings.cs
// Letakkan di: Assets/Scripts/Map/GameAudioSettings.cs (folder mana pun di luar "Editor")
//
// Aset suara DEFAULT permainan (Create > Map > Game Audio Settings), lalu drag ke field "audioSettings" di GameDatabase.
//  - Suara gerak per kelas: Infantry / Tank / Artillery / Vehicle. Isi 1-2 klip per kelas; tiap unit mulai bergerak, salah satunya
//    dipilih acak (supaya tidak membosankan). Unit yang punya moveSound sendiri di UnitDefinition memakai miliknya (juga acak antara moveSound & moveSoundAlt).
//  - Suara saat memilih unit dan saat memilih bangunan (terpisah); override per definisi lewat UnitDefinition.selectSound / BuildingDefinition.selectSound.

using UnityEngine;

namespace Game.Map
{
    [CreateAssetMenu(fileName = "GameAudioSettings", menuName = "Map/Game Audio Settings")]
    public class GameAudioSettings : ScriptableObject
    {
        [Header("Suara gerak default (1-2 klip per kelas, dipilih acak)")]
        public AudioClip[] moveInfantry;
        public AudioClip[] moveTank;
        public AudioClip[] moveArtillery;
        public AudioClip[] moveVehicle;
        [Range(0f, 1f)] public float moveVolume = 0.8f;

        [Header("Variasi SFX (polishing) - berlaku untuk semua SFX & suara gerak")]
        [Tooltip("Pitch tiap SFX diacak di antara min dan max supaya tidak jenuh. 1 = pitch asli. Samakan min = max = 1 untuk mematikan.")]
        [Range(0.5f, 1.5f)] public float sfxPitchMin = 0.95f;
        [Range(0.5f, 1.5f)] public float sfxPitchMax = 1.05f;
        [Tooltip("Volume diacak +- persen ini (0.1 = +-10%). 0 = volume tetap.")]
        [Range(0f, 0.5f)] public float sfxVolumeJitter = 0f;

        [Header("Suara memilih")]
        public AudioClip[] selectUnit;
        public AudioClip[] selectBuilding;
        [Range(0f, 1f)] public float selectVolume = 0.8f;

        [Header("Waypoint")]
        public AudioClip[] waypointOnSound;
        public AudioClip[] waypointOffSound;
        [Range(0f, 1f)] public float waypointVolume = 0.8f;

        [Header("Suara merebut (capture) bangunan")]
        public AudioClip[] captureSound;
        [Range(0f, 1f)] public float captureVolume = 0.9f;

        [Header("Suara ranjau diinjak (hanya ranjau jadi; yang masih dibangun tidak berbunyi)")]
        public AudioClip[] mineSound;
        [Range(0f, 1f)] public float mineVolume = 1f;

        public static GameAudioSettings Current
        {
            get
            {
                GridMapLoader l = GridMapLoader.Current;
                return l != null && l.database != null ? l.database.audioSettings : null;
            }
        }

        public static AudioClip Pick(AudioClip[] clips)
        {
            if (clips == null || clips.Length == 0) return null;
            int tries = clips.Length * 2;
            while (tries-- > 0) { AudioClip c = clips[Random.Range(0, clips.Length)]; if (c != null) return c; }
            return null;
        }

        /// <summary>Klip gerak untuk unit ini + volumenya: override unit dulu (moveSound / moveSoundAlt), kalau tidak ada pakai default kelasnya.</summary>
        public static AudioClip PickMove(UnitDefinition def, out float volume)
        {
            volume = 0.8f;
            if (def == null) return null;
            if (def.moveSound != null || def.moveSoundAlt != null)
            {
                volume = def.moveVolume;
                if (def.moveSound != null && def.moveSoundAlt != null) return Random.value < 0.5f ? def.moveSound : def.moveSoundAlt;
                return def.moveSound != null ? def.moveSound : def.moveSoundAlt;
            }
            GameAudioSettings s = Current;
            if (s == null) return null;
            volume = s.moveVolume;
            return Pick(s.ClipsFor(def));
        }

        public AudioClip[] ClipsFor(UnitDefinition def)
        {
            TargetClass t = def.targetClass;
            TargetClass? p = TargetClassHierarchy.GetParent(t);
            if (def.category == UnitCategory.Infantry) return moveInfantry;
            if (t == TargetClass.Tank || p == TargetClass.Tank) return moveTank;
            if (t == TargetClass.ArtilleryAA || p == TargetClass.ArtilleryAA || t == TargetClass.FixedArtillery) return moveArtillery;
            return moveVehicle;
        }

        public static void PlaySelect(UnitDefinition unit)
        {
            if (unit != null && unit.selectSound != null) { AudioManager.PlaySfx(unit.selectSound, 0.8f); return; }
            GameAudioSettings s = Current;
            if (s != null) AudioManager.PlaySfx(s.selectUnit, s.selectVolume);
        }

        public static void PlayWaypoint(bool on)
        {
            GameAudioSettings s = Current;
            if (s != null) AudioManager.PlaySfx(on ? s.waypointOnSound : s.waypointOffSound, s.waypointVolume);
        }

        public static void PlayMine()
        {
            GameAudioSettings s = Current;
            if (s != null) AudioManager.PlaySfx(s.mineSound, s.mineVolume);
        }

        public static void PlayCapture()
        {
            GameAudioSettings s = Current;
            if (s != null) AudioManager.PlaySfx(s.captureSound, s.captureVolume);
        }

        public static void PlaySelect(BuildingDefinition building)
        {
            if (building != null && building.selectSound != null) { AudioManager.PlaySfx(building.selectSound, 0.8f); return; }
            GameAudioSettings s = Current;
            if (s != null) AudioManager.PlaySfx(s.selectBuilding, s.selectVolume);
        }
    }
}