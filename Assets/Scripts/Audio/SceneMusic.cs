// SceneMusic.cs
// Letakkan di: Assets/Scripts/Map/SceneMusic.cs
//
// Pasang di 1 GameObject di scene MENU (isi lagu menu) dan di scene GAMEPLAY (isi lagu permainan).
// Lagu diputar berurutan/acak dengan crossfade; pindah scene ke daftar lagu lain = crossfade otomatis.

using UnityEngine;

namespace Game.Map
{
    public class SceneMusic : MonoBehaviour
    {
        public AudioClip[] clips;
        public bool shuffle = false;
        [Min(0f)] public float fadeSeconds = 1.5f;

        private void Start() { AudioManager.PlayMusic(clips, shuffle, fadeSeconds); }
    }
}