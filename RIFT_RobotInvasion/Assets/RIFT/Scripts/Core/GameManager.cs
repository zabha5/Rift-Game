using System;
using UnityEngine;
using RIFT.Audio;
using RIFT.Input;
using RIFT.Player;
using RIFT.Spawning;
using RIFT.Weapons;

namespace RIFT.Core
{
    /// <summary>
    /// Lean state coordinator for MainMenu, Playing, Paused, and GameOver transitions.
    /// Delegates specific gameplay work to PlayerController, PlayerHealth, WeaponController, WaveManager, and ScoreManager.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [Header("System References")]
        [SerializeField] private PlayerInputHandler inputHandler;
        [SerializeField] private PlayerController playerController;
        [SerializeField] private PlayerCameraController playerCamera;
        [SerializeField] private PlayerHealth playerHealth;
        [SerializeField] private WeaponController weaponController;
        [SerializeField] private WaveManager waveManager;

        [Header("Startup")]
        [SerializeField] private bool startInMainMenu = true;

        public GameState CurrentState { get; private set; } = GameState.MainMenu;
        public event Action<GameState> OnGameStateChanged;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnEnable()
        {
            if (inputHandler != null)
                inputHandler.OnPausePressed += HandlePauseInput;
            if (playerHealth != null)
                playerHealth.OnPlayerDied += HandlePlayerDied;
        }

        private void OnDisable()
        {
            if (inputHandler != null)
                inputHandler.OnPausePressed -= HandlePauseInput;
            if (playerHealth != null)
                playerHealth.OnPlayerDied -= HandlePlayerDied;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void Start()
        {
            if (startInMainMenu)
                EnterMainMenu();
            else
                StartGame();
        }

        public void EnterMainMenu()
        {
            waveManager?.StopWaves();
            playerController?.ResetToSpawn();
            playerCamera?.ResetCamera();
            playerHealth?.ResetHealth();
            weaponController?.ResetAllWeapons();
            ScoreManager.Instance?.ResetScore();

            SetState(GameState.MainMenu);
            AudioManager.Instance?.PlayMusic(0.32f);
        }

        public void StartGame()
        {
            ScoreManager.Instance?.ResetScore();
            playerController?.ResetToSpawn();
            playerCamera?.ResetCamera();
            playerHealth?.ResetHealth();
            weaponController?.ResetAllWeapons();

            SetState(GameState.Playing);
            AudioManager.Instance?.PlayMusic(0.42f);
            waveManager?.StartWavesFromBeginning();
        }

        public void ResumeGame()
        {
            if (CurrentState != GameState.Paused) return;
            SetState(GameState.Playing);
        }

        public void PauseGame()
        {
            if (CurrentState != GameState.Playing) return;
            SetState(GameState.Paused);
        }

        public void RestartWave()
        {
            if (CurrentState != GameState.Paused && CurrentState != GameState.Playing) return;

            playerController?.ResetToSpawn();
            playerCamera?.ResetCamera();
            playerHealth?.ResetHealth();
            weaponController?.ResetAllWeapons();

            SetState(GameState.Playing);
            waveManager?.RestartCurrentWave();
        }

        public void RestartGame()
        {
            StartGame();
        }

        public void QuitGame()
        {
            Time.timeScale = 1f;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void HandlePauseInput()
        {
            if (CurrentState == GameState.Playing)
                PauseGame();
            else if (CurrentState == GameState.Paused)
                ResumeGame();
        }

        private void HandlePlayerDied()
        {
            if (CurrentState != GameState.Playing) return;
            waveManager?.StopWaves();
            SetState(GameState.GameOver);
        }

        private void SetState(GameState nextState)
        {
            CurrentState = nextState;

            bool isPlaying = nextState == GameState.Playing;
            Time.timeScale = nextState == GameState.Paused ? 0f : 1f;

            inputHandler?.SetGameplayInputEnabled(isPlaying);

            Cursor.lockState = isPlaying ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !isPlaying;

            OnGameStateChanged?.Invoke(CurrentState);
        }
    }
}
