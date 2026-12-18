using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using RIFT.Audio;
using RIFT.Core;
using RIFT.Spawning;

namespace RIFT.UI
{
    /// <summary>
    /// Controls Main Menu, Pause Menu, Game Over screen, and opens the modular SettingsMenuUI (Graphics / Audio / Controls).
    /// Every button works cleanly with both Mouse click and PS4 DualShock 4 navigation.
    /// </summary>
    public class MenuController : MonoBehaviour
    {
        [Header("Core References")]
        [SerializeField] private WaveManager waveManager;
        [SerializeField] private SettingsMenuUI settingsMenuUI;

        [Header("Panels")]
        [SerializeField] private GameObject mainMenuPanel;
        [SerializeField] private GameObject pauseMenuPanel;
        [SerializeField] private GameObject gameOverPanel;

        [Header("Main Menu Buttons")]
        [SerializeField] private Button startGameButton;
        [SerializeField] private Button mainSettingsButton;
        [SerializeField] private Button mainQuitButton;

        [Header("Pause Menu Buttons")]
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button pauseSettingsButton;
        [SerializeField] private Button restartWaveButton;
        [SerializeField] private Button pauseRestartButton;
        [SerializeField] private Button pauseMainMenuButton;
        [SerializeField] private Button pauseQuitButton;

        [Header("Game Over Controls")]
        [SerializeField] private Text gameOverStatsText;
        [SerializeField] private Button gameOverRestartButton;
        [SerializeField] private Button gameOverMainMenuButton;
        [SerializeField] private Button gameOverQuitButton;

        private void Awake()
        {
            BindButtons();
        }

        private void OnEnable()
        {
            if (GameManager.Instance != null)
                GameManager.Instance.OnGameStateChanged += HandleGameStateChanged;
        }

        private void OnDisable()
        {
            if (GameManager.Instance != null)
                GameManager.Instance.OnGameStateChanged -= HandleGameStateChanged;
        }

        private void Start()
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnGameStateChanged -= HandleGameStateChanged;
                GameManager.Instance.OnGameStateChanged += HandleGameStateChanged;
                HandleGameStateChanged(GameManager.Instance.CurrentState);
            }
        }

        private void BindButtons()
        {
            if (startGameButton != null)
                startGameButton.onClick.AddListener(() => { PlayClick(); GameManager.Instance?.StartGame(); });
            if (mainSettingsButton != null)
                mainSettingsButton.onClick.AddListener(() => { PlayClick(); OpenSettingsFrom(mainMenuPanel, startGameButton); });
            if (mainQuitButton != null)
                mainQuitButton.onClick.AddListener(() => { PlayClick(); GameManager.Instance?.QuitGame(); });

            if (resumeButton != null)
                resumeButton.onClick.AddListener(() => { PlayClick(); GameManager.Instance?.ResumeGame(); });
            if (pauseSettingsButton != null)
                pauseSettingsButton.onClick.AddListener(() => { PlayClick(); OpenSettingsFrom(pauseMenuPanel, resumeButton); });
            if (restartWaveButton != null)
                restartWaveButton.onClick.AddListener(() => { PlayClick(); GameManager.Instance?.RestartWave(); });
            if (pauseRestartButton != null)
                pauseRestartButton.onClick.AddListener(() => { PlayClick(); GameManager.Instance?.RestartGame(); });
            if (pauseMainMenuButton != null)
                pauseMainMenuButton.onClick.AddListener(() => { PlayClick(); GameManager.Instance?.EnterMainMenu(); });
            if (pauseQuitButton != null)
                pauseQuitButton.onClick.AddListener(() => { PlayClick(); GameManager.Instance?.QuitGame(); });

            if (gameOverRestartButton != null)
                gameOverRestartButton.onClick.AddListener(() => { PlayClick(); GameManager.Instance?.RestartGame(); });
            if (gameOverMainMenuButton != null)
                gameOverMainMenuButton.onClick.AddListener(() => { PlayClick(); GameManager.Instance?.EnterMainMenu(); });
            if (gameOverQuitButton != null)
                gameOverQuitButton.onClick.AddListener(() => { PlayClick(); GameManager.Instance?.QuitGame(); });
        }

        private void OpenSettingsFrom(GameObject callerPanel, Button returnFocusButton)
        {
            if (settingsMenuUI == null) return;
            if (callerPanel != null) callerPanel.SetActive(false);
            settingsMenuUI.Open(() =>
            {
                if (callerPanel != null) callerPanel.SetActive(true);
                SelectButtonForGamepad(returnFocusButton);
            });
        }

        private void HandleGameStateChanged(GameState state)
        {
            if (settingsMenuUI != null && settingsMenuUI.IsOpen)
                settingsMenuUI.Close();

            if (mainMenuPanel != null) mainMenuPanel.SetActive(state == GameState.MainMenu);
            if (pauseMenuPanel != null) pauseMenuPanel.SetActive(state == GameState.Paused);
            if (gameOverPanel != null) gameOverPanel.SetActive(state == GameState.GameOver);

            if (state == GameState.MainMenu)
                SelectButtonForGamepad(startGameButton);
            else if (state == GameState.Paused)
                SelectButtonForGamepad(resumeButton);
            else if (state == GameState.GameOver)
            {
                UpdateGameOverStats();
                SelectButtonForGamepad(gameOverRestartButton);
            }
            else if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);
        }

        private void UpdateGameOverStats()
        {
            if (gameOverStatsText == null) return;
            int score = ScoreManager.Instance != null ? ScoreManager.Instance.CurrentScore : 0;
            int highScore = ScoreManager.Instance != null ? ScoreManager.Instance.HighScore : 0;
            int kills = ScoreManager.Instance != null ? ScoreManager.Instance.TotalKills : 0;
            int wave = waveManager != null ? Mathf.Max(1, waveManager.CurrentWave) : 1;

            gameOverStatsText.text =
                $"WAVE REACHED:  {wave:00}\n" +
                $"ROBOTS DESTROYED:  {kills}\n" +
                $"FINAL SCORE:  {score:00000}\n" +
                $"HIGH SCORE:  {highScore:00000}";
        }

        private static void SelectButtonForGamepad(Button button)
        {
            if (EventSystem.current != null && button != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
                EventSystem.current.SetSelectedGameObject(button.gameObject);
            }
        }

        private static void PlayClick() => AudioManager.Instance?.PlaySFX("UIClick", 0.8f);
    }
}
