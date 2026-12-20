// GameMenuUI.cs
// Letakkan di: Assets/Scripts/Map/GameMenuUI.cs (folder mana pun di luar "Editor")
//
// Tombol titik tiga vertikal (kebab) di pojok kiri atas -> membuka menu berisi:
//   - Info              : populasi (unit/batas) + putaran & giliran pemain (populationText, turnInfoText)
//   - Lanjutkan         : tutup menu
//   - Batas unit        : dropdown 50 / 100 / 200 / 400 / 800 (default 200 - lihat GameRules)
//   - Kamus Unit        : daftar unit (+ tab Teknologi) lewat UnitListPanelUI
//   - Menyerah          : konfirmasi, lalu pemain yang sedang giliran kalah (gameOverRoot muncul; tombol Menu / Restart)
//   - Keluar            : konfirmasi, SIMPAN progres (GameSaveSystem) lalu kembali ke menu utama
// Setup: Button menu (Image kosong = otomatis icon titik tiga), panel menu (dengan Image latar penuh
// layar supaya klik tidak tembus) + tombol/teks di dalamnya. Semua field opsional. Drag ke field.
// mainMenuSceneName harus ada di Build Settings.

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Game.Map
{
    public class GameMenuUI : MonoBehaviour
    {
        [SerializeField] private Button menuButton;
        [SerializeField] private GameObject menuPanel;
        [SerializeField] private Button resumeButton;

        [Header("Info")]
        public TMP_Text populationText;
        [SerializeField] private TMP_Text turnInfoText;
        [SerializeField] private string populationFormat = "Population: {0}/{1}";
        [SerializeField] private string turnInfoFormat = "Turn {0} - Player {1}";

        [Header("Kamus Unit")]
        public Button dictionaryButton;
        [SerializeField] private UnitListPanelUI unitListPanel;

        [Header("Menyerah")]
        public Button surrenderButton;
        [SerializeField] private string surrenderConfirmMessage = "Surrender? You will lose this match.";
        [Tooltip("Panel layar penuh yang muncul setelah ada yang menyerah.")]
        [SerializeField] private GameObject gameOverRoot;
        [SerializeField] private TMP_Text gameOverText;
        [SerializeField] private Button gameOverBackButton;
        [Tooltip("Mulai ulang map yang sama dengan setup yang sama (memuat ulang scene permainan ini).")]
        [SerializeField] private Button gameOverRestartButton;
        [SerializeField] private string gameOverFormat = "Player {0} surrendered.\nPlayer {1} wins!";

        [Header("Keluar (simpan & ke menu utama)")]
        public Button exitButton;
        [SerializeField] private string exitConfirmMessage = "Save progress and return to the main menu?";

        [Header("Referensi")]
        public GameRules gameRules;
        [SerializeField] private GridMapLoader mapLoader;
        [SerializeField] private TurnManager turnManager;
        [Tooltip("Opsional: warna pemain (teamColors) untuk teks giliran.")]
        public GameDatabase database;
        [SerializeField] private ConfirmDialogUI confirmDialog;

        [Tooltip("Nama scene menu utama (harus terdaftar di Build Settings).")]
        public string mainMenuSceneName = "MainMenu";


        public static bool GameOver { get; private set; }
        public static GameMenuUI Instance { get; private set; }
        [Tooltip("Teks game over saat pemain kalah karena kehilangan semua unit & bangunan penting. {0}=yang kalah, {1}=pemenang.")]
        [SerializeField] private string eliminatedFormat = "Player {0} lost all units and key buildings.\nPlayer {1} wins!";
        [Tooltip("OPSIONAL. Teks game over kalau pemenangnya satu regu berisi lebih dari 1 pemain. {0}=yang kalah, {1}=nomor regu. KOSONG = ikuti 'Eliminated Format' / 'Game Over Format' yang sudah diatur (kata \"Pemain {1}\" diganti \"Regu {1}\").")]
        [SerializeField] private string eliminatedTeamFormat = "";
        private const string OldTeamDefault = "Pemain {0} kehilangan semua unit dan bangunan pentingnya.\nRegu {1} menang!";

        // Teks regu: pakai format khusus kalau diisi; kalau kosong, turunkan dari format biasa supaya mengikuti teks yang sudah diatur.
        private string TeamText(string baseFormat, int loser, int team)
        {
            string fmt = eliminatedTeamFormat;
            if (string.IsNullOrWhiteSpace(fmt) || fmt == OldTeamDefault)
            {
                fmt = baseFormat.Replace("Pemain {1}", "Regu {1}").Replace("Player {1}", "Team {1}");
                if (!fmt.Contains("Regu {1}") && !fmt.Contains("Team {1}")) fmt = baseFormat; // format tidak memuat kata pemain: {1} tetap diisi "Regu N" di bawah
            }
            bool hasWord = fmt.Contains("Regu {1}") || fmt.Contains("Team {1}");
            return string.Format(fmt, GameSession.DisplayName(loser), hasWord ? (team + 1).ToString() : "Team " + (team + 1));
        }
        private readonly ModalBlocker _menuBlocker = new ModalBlocker();
        private readonly ModalBlocker _gameOverBlocker = new ModalBlocker();

        private void Awake()
        {
            GameOver = false;
            Instance = this;
            if (menuPanel != null)
            {
                if (menuPanel.GetComponent<UIBlocksWorldClicks>() == null) menuPanel.AddComponent<UIBlocksWorldClicks>();
                menuPanel.SetActive(false);
            }
            if (gameOverRoot != null)
            {
                if (gameOverRoot.GetComponent<UIBlocksWorldClicks>() == null) gameOverRoot.AddComponent<UIBlocksWorldClicks>();
                gameOverRoot.SetActive(false);
            }

            if (menuButton != null)
            {
                menuButton.onClick.AddListener(Toggle);
            }
            if (resumeButton != null) resumeButton.onClick.AddListener(Close);
            if (dictionaryButton != null) dictionaryButton.onClick.AddListener(OnDictionaryClicked);
            if (surrenderButton != null) surrenderButton.onClick.AddListener(OnSurrenderClicked);
            if (exitButton != null) exitButton.onClick.AddListener(OnExitClicked);
            if (gameOverBackButton != null) gameOverBackButton.onClick.AddListener(() => { GameSaveSystem.DeleteSave(); LoadMainMenu(); });

            if (gameOverRestartButton != null) gameOverRestartButton.onClick.AddListener(RestartGame);
        }

        /// <summary>Muat ulang scene permainan yang sedang berjalan: map & setup awal sama, progres dibuang.</summary>
        public void RestartGame()
        {
            GameSaveSystem.PendingLoad = null;
            GameSaveSystem.DeleteSave();
            if (GameSession.Current != null && !string.IsNullOrEmpty(GameSession.LastMapJson)) { GameSession.PendingMapJson = GameSession.LastMapJson; GameSession.Current.resumed = false; }
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        private void Update()
        {
            if (menuPanel == null || !menuPanel.activeSelf) return;
            RefreshInfo();
        }

        private void RefreshInfo()
        {
            int owner = turnManager != null ? turnManager.ActiveOwner : 0;
            if (populationText != null && gameRules != null)
                populationText.text = string.Format(populationFormat, gameRules.CountUnits(owner), gameRules.UnitCap);
            if (turnInfoText != null && turnManager != null)
                turnInfoText.text = TurnLabel.Format(turnInfoFormat, turnManager.TurnNumber, owner, database);
        }

        public void Toggle()
        {
            if (menuPanel == null || GameOver) return;
            menuPanel.SetActive(!menuPanel.activeSelf);
            if (menuPanel.activeSelf) { _menuBlocker.Show(menuPanel); RefreshInfo(); }
            else _menuBlocker.Hide();
        }

        public void Close()
        {
            _menuBlocker.Hide();
            if (menuPanel != null) menuPanel.SetActive(false);
        }

        // ---------------- Kamus ----------------
        private void OnDictionaryClicked()
        {
            if (unitListPanel == null) { Debug.LogWarning("[GameMenuUI] unitListPanel belum diisi."); return; }
            unitListPanel.OpenDictionary(turnManager != null ? turnManager.ActiveOwner : 0);
        }

        // ---------------- Menyerah ----------------
        private void OnSurrenderClicked()
        {
            if (confirmDialog != null) confirmDialog.Show(surrenderConfirmMessage, Surrender);
            else Surrender();
        }

        private void Surrender()
        {
            int loser = turnManager != null ? turnManager.ActiveOwner : 0;
            int count = turnManager != null ? Mathf.Max(2, turnManager.playerCount) : 2;
            int winner = (loser + 1) % count;

            // Lebih dari 2 pemain / beregu: yang menyerah saja yang kalah; sisanya lanjut sampai tinggal 1 regu / pemain.
            if (turnManager != null)
            {
                bool goOn = turnManager.Surrender(loser, out int w);
                if (goOn) return;
                winner = w >= 0 ? w : winner;
            }
            if (winner >= 0 && GameSession.Current != null)
            {
                int team = GameSession.TeamOf(winner), members = 0;
                for (int o = 0; o < GameSession.Current.players.Count; o++) if (GameSession.TeamOf(o) == team) members++;
                if (members > 1 && team >= 0 && team < 100) { ShowGameOver(TeamText(gameOverFormat, loser, team)); return; }
            }
            ShowGameOver(string.Format(gameOverFormat, GameSession.DisplayName(loser), GameSession.DisplayName(winner)));
        }

        /// <summary>Pemain kalah karena eliminasi (semua unit & bangunan penting hilang). winner = -1 kalau tidak ada.</summary>
        public void ShowEliminated(int loser, int winner)
        {
            // Pemenang berupa regu berisi >1 pemain: sebut regunya, bukan satu pemain.
            if (winner >= 0 && GameSession.Current != null)
            {
                int team = GameSession.TeamOf(winner), members = 0;
                for (int o = 0; o < GameSession.Current.players.Count; o++) if (GameSession.TeamOf(o) == team) members++;
                if (members > 1 && team >= 0 && team < 100)
                {
                    ShowGameOver(TeamText(eliminatedFormat, loser, team));
                    return;
                }
            }
            string txt = winner >= 0 ? string.Format(eliminatedFormat, GameSession.DisplayName(loser), GameSession.DisplayName(winner)) : string.Format(eliminatedFormat, GameSession.DisplayName(loser), "-");
            ShowGameOver(txt);
        }

        private void ShowGameOver(string text)
        {
            if (GameOver) return;
            GameOver = true;
            Close();
            if (turnManager != null && turnManager.interactionController != null) turnManager.interactionController.ClearSelection();
            if (gameOverText != null) gameOverText.text = text;
            if (gameOverRoot != null) { gameOverRoot.SetActive(true); _gameOverBlocker.Show(gameOverRoot); }
            else GameLog.Info("[GameMenuUI] " + text.Replace("\n", " "));
        }

        // ---------------- Keluar ----------------
        private void OnExitClicked()
        {
            if (confirmDialog != null) confirmDialog.Show(exitConfirmMessage, SaveAndExit);
            else SaveAndExit();
        }

        private void SaveAndExit()
        {
            if (!GameSaveSystem.Save(mapLoader, turnManager)) Debug.LogWarning("[GameMenuUI] Simpan gagal, tetap kembali ke menu.");
            LoadMainMenu();
        }

        private void LoadMainMenu()
        {
            if (string.IsNullOrEmpty(mainMenuSceneName))
            {
                Debug.LogWarning("[GameMenuUI] mainMenuSceneName belum diisi.");
                return;
            }
            SceneManager.LoadScene(mainMenuSceneName);
        }
    }
}