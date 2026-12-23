// BotSpeedControlUI.cs
// Letakkan di: Assets/Scripts/Bot/BotSpeedControlUI.cs
//
// Kontrol tontonan bot lawan bot: tombol Pause, Lebih lambat, Lebih cepat. Hanya tampil & aktif kalau SEMUA pemain bot.
// Pasang di GameObject yang SELALU aktif (mis. Canvas), lalu isi tombol di Inspector. Isi "container" dengan panel
// yang membungkus tombol agar bisa disembunyikan saat ada pemain manusia (kosong = tiap tombol disembunyikan sendiri).
//
// Pause: bot berhenti sebelum aksi berikutnya (animasi yang sedang berjalan diselesaikan dulu); kamera & UI tetap bisa dipakai.
// Kecepatan: Time.timeScale = nilai di daftar "speeds"; dikembalikan ke 1 saat objek ini dinonaktifkan / ada pemain manusia.

using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Map
{
    public class BotSpeedControlUI : MonoBehaviour
    {
        [Header("Tombol (opsional, isi yang dipakai)")]
        [SerializeField] private Button pauseButton;
        [SerializeField] private Button slowerButton;
        [SerializeField] private Button fasterButton;

        [Header("Teks (opsional)")]
        [SerializeField] private TMP_Text pauseLabel;
        [SerializeField] private TMP_Text speedLabel;
        [SerializeField] private string pauseText = "Pause";
        [SerializeField] private string resumeText = "Resume";

        [Header("Tampil")]
        [Tooltip("Panel pembungkus tombol; disembunyikan kalau ada pemain manusia. Kosong = tombol disembunyikan satu per satu.")]
        [SerializeField] private GameObject container;

        [Header("Kecepatan")]
        [SerializeField] private float[] speeds = { 0.5f, 1f, 2f, 4f, 8f };
        [SerializeField] private int defaultIndex = 1;

        private int _index;
        private bool _timeScaleOwned;
        private bool _visible;

        private void Awake()
        {
            if (speeds == null || speeds.Length == 0) speeds = new[] { 1f };
            _index = Mathf.Clamp(defaultIndex, 0, speeds.Length - 1);
        }

        private void OnEnable()
        {
            if (pauseButton != null) pauseButton.onClick.AddListener(TogglePause);
            if (slowerButton != null) slowerButton.onClick.AddListener(Slower);
            if (fasterButton != null) fasterButton.onClick.AddListener(Faster);
            _visible = !BotController.AllPlayersBots; // paksa Refresh pertama
            Refresh();
        }

        private void OnDisable()
        {
            if (pauseButton != null) pauseButton.onClick.RemoveListener(TogglePause);
            if (slowerButton != null) slowerButton.onClick.RemoveListener(Slower);
            if (fasterButton != null) fasterButton.onClick.RemoveListener(Faster);
            Release();
        }

        private void OnDestroy() => Release();

        private void Update()
        {
            bool all = BotController.AllPlayersBots;
            if (all != _visible) { _visible = all; SetVisible(all); if (!all) Release(); }
            if (all) ApplyTimeScale();
        }

        public void TogglePause() { BotController.Paused = !BotController.Paused; Refresh(); }
        public void Slower() { _index = Mathf.Max(0, _index - 1); Refresh(); }
        public void Faster() { _index = Mathf.Min(speeds.Length - 1, _index + 1); Refresh(); }

        private void ApplyTimeScale()
        {
            float target = Mathf.Max(0.05f, speeds[_index]);
            if (!Mathf.Approximately(Time.timeScale, target)) { Time.timeScale = target; }
            _timeScaleOwned = true;
        }

        private void Release()
        {
            BotController.Paused = false;
            if (_timeScaleOwned) { Time.timeScale = 1f; _timeScaleOwned = false; }
        }

        private void SetVisible(bool on)
        {
            if (container != null) container.SetActive(on);
            else
            {
                if (pauseButton != null) pauseButton.gameObject.SetActive(on);
                if (slowerButton != null) slowerButton.gameObject.SetActive(on);
                if (fasterButton != null) fasterButton.gameObject.SetActive(on);
            }
        }

        private void Refresh()
        {
            SetVisible(BotController.AllPlayersBots);
            if (pauseLabel != null) pauseLabel.text = BotController.Paused ? resumeText : pauseText;
            if (speedLabel != null) speedLabel.text = speeds[_index].ToString("0.##") + "x";
            if (slowerButton != null) slowerButton.interactable = _index > 0;
            if (fasterButton != null) fasterButton.interactable = _index < speeds.Length - 1;
        }
    }
}