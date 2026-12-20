// MenuOptions.cs
// Letakkan di: Assets/Scripts/ (folder mana pun di luar "Editor"). Pasang di panel Options (scene menu).
// Slider musik & SFX tersambung ke AudioManager (volume global, tersimpan di PlayerPrefs "MusicVolume" / "SfxVolume") sehingga
// langsung berlaku untuk musik menu/permainan dan semua SFX. Dropdown FPS memakai Application.targetFrameRate.
// Musik menu dimainkan lewat SceneMusic + AudioManager - tidak perlu lagi mengisi AudioSource musik di sini.

using System.Collections.Generic;
using Game.Map;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class MenuOptions : MonoBehaviour
{
    public const string FpsKey = "FPSSetting";

    [Header("Audio Controllers")]
    public Slider musicVolumeSlider;
    public Slider sfxVolumeSlider;

    [Header("SFX Preview (diputar saat slider SFX dilepas)")]
    public AudioClip previewSFXClip;

    [Header("Graphics & Performance")]
    public TMP_Dropdown fpsDropdown;

    // Terapkan batas FPS tersimpan begitu permainan mulai (juga kalau menu Options tidak pernah dibuka).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void ApplySavedFpsOnLoad() { ApplyFPSLimit(PlayerPrefs.GetInt(FpsKey, 1)); }

    private void Start()
    {
        if (musicVolumeSlider != null)
        {
            musicVolumeSlider.minValue = 0f; musicVolumeSlider.maxValue = 1f;
            musicVolumeSlider.SetValueWithoutNotify(AudioManager.MusicVolume);
            musicVolumeSlider.onValueChanged.AddListener(SetMusicVolume);
        }

        if (sfxVolumeSlider != null)
        {
            sfxVolumeSlider.minValue = 0f; sfxVolumeSlider.maxValue = 1f;
            sfxVolumeSlider.SetValueWithoutNotify(AudioManager.SfxVolume);
            sfxVolumeSlider.onValueChanged.AddListener(SaveSFXVolume);
            // Preview otomatis saat slider SFX dilepas (tidak perlu EventTrigger manual di Inspector).
            var notifier = sfxVolumeSlider.GetComponent<SliderReleaseNotifier>();
            if (notifier == null) notifier = sfxVolumeSlider.gameObject.AddComponent<SliderReleaseNotifier>();
            notifier.onRelease = PlaySFXPreviewOnPointerUp;
        }

        if (fpsDropdown != null)
        {
            fpsDropdown.ClearOptions();
            fpsDropdown.AddOptions(new List<string> { "30 FPS", "60 FPS", "Unlimited" });
            fpsDropdown.SetValueWithoutNotify(Mathf.Clamp(PlayerPrefs.GetInt(FpsKey, 1), 0, 2));
            fpsDropdown.onValueChanged.AddListener(SetFPSLimit);
            ApplyFPSLimit(fpsDropdown.value);
        }
    }

    public void SetMusicVolume(float value) { AudioManager.MusicVolume = value; PlayerPrefs.Save(); } // realtime ke musik yang sedang diputar

    public void SaveSFXVolume(float value) { AudioManager.SfxVolume = value; PlayerPrefs.Save(); }

    // Putar preview SFX ketika melepas pointer (EventTrigger "Pointer Up" pada slider SFX).
    public void PlaySFXPreviewOnPointerUp()
    {
        AudioClip clip = previewSFXClip;
        if (clip == null)
        {
            // Cadangan: klip pilih unit dari GameAudioSettings supaya preview tetap terdengar walau previewSFXClip kosong.
            GameAudioSettings gs = GameAudioSettings.Current;
            if (gs != null && gs.selectUnit != null && gs.selectUnit.Length > 0) clip = gs.selectUnit[0];
        }
        if (clip != null) AudioManager.PlaySfx(clip, AudioManager.SfxOptions.Plain(1f));
    }

    public void SetFPSLimit(int index)
    {
        PlayerPrefs.SetInt(FpsKey, index);
        PlayerPrefs.Save();
        ApplyFPSLimit(index);
    }

    private static void ApplyFPSLimit(int index)
    {
        if (index == 0) Application.targetFrameRate = 30;
        else if (index == 1) Application.targetFrameRate = 60;
        else Application.targetFrameRate = -1; // tanpa batas
    }
}

/// <summary>Dipasang otomatis pada slider SFX: memanggil onRelease begitu pointer dilepas (setelah nilai terakhir diterapkan).</summary>
public class SliderReleaseNotifier : MonoBehaviour, IPointerUpHandler
{
    public System.Action onRelease;
    public void OnPointerUp(PointerEventData eventData) { onRelease?.Invoke(); }
}