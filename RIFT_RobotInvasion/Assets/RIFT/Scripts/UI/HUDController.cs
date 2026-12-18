using UnityEngine;
using UnityEngine.UI;
using RIFT.Core;
using RIFT.Player;
using RIFT.Spawning;
using RIFT.Weapons;

namespace RIFT.UI
{
    /// <summary>
    /// Event-driven futuristic industrial HUD controller with armor integrity bar, ammo readout,
    /// animated reload progress bar, wave/hostile/score readouts, crosshair, and damage vignette.
    /// </summary>
    public class HUDController : MonoBehaviour
    {
        [Header("Gameplay References")]
        [SerializeField] private PlayerController playerController;
        [SerializeField] private PlayerHealth playerHealth;
        [SerializeField] private WeaponController weaponController;
        [SerializeField] private WaveManager waveManager;

        [Header("HUD Elements")]
        [SerializeField] private GameObject hudRoot;
        [SerializeField] private Slider healthSlider;
        [SerializeField] private Image healthFillImage;
        [SerializeField] private Text healthText;
        [SerializeField] private Text weaponNameText;
        [SerializeField] private Text ammoText;
        [SerializeField] private Text reloadIndicatorText;
        [SerializeField] private Slider reloadProgressBar;
        [SerializeField] private Text waveText;
        [SerializeField] private Text enemiesRemainingText;
        [SerializeField] private Text scoreText;
        [SerializeField] private Text waveBannerText;
        [SerializeField] private Image damageVignette;
        [SerializeField] private CrosshairUI crosshairUI;

        private float _bannerTimer;
        private float _damageFlashAlpha;

        private static readonly Color CyanHealthy = new Color(0.12f, 0.78f, 0.96f, 1f);
        private static readonly Color WarningAmber = new Color(0.98f, 0.58f, 0.14f, 1f);
        private static readonly Color CriticalRed = new Color(0.95f, 0.20f, 0.16f, 1f);

        private void OnEnable()
        {
            if (playerHealth != null)
            {
                playerHealth.OnHealthChanged += HandleHealthChanged;
                playerHealth.OnDamaged += HandlePlayerDamaged;
            }
            if (weaponController != null)
            {
                weaponController.OnAmmoChanged += HandleAmmoChanged;
                weaponController.OnWeaponFired += HandleWeaponFired;
                weaponController.OnEnemyHit += HandleEnemyHit;
            }
            if (waveManager != null)
            {
                waveManager.OnWaveStarted += HandleWaveStarted;
                waveManager.OnRemainingEnemiesChanged += HandleEnemiesRemainingChanged;
                waveManager.OnWaveCleared += HandleWaveCleared;
            }
            if (ScoreManager.Instance != null)
                ScoreManager.Instance.OnScoreChanged += HandleScoreChanged;
            if (GameManager.Instance != null)
                GameManager.Instance.OnGameStateChanged += HandleGameStateChanged;
        }

        private void OnDisable()
        {
            if (playerHealth != null)
            {
                playerHealth.OnHealthChanged -= HandleHealthChanged;
                playerHealth.OnDamaged -= HandlePlayerDamaged;
            }
            if (weaponController != null)
            {
                weaponController.OnAmmoChanged -= HandleAmmoChanged;
                weaponController.OnWeaponFired -= HandleWeaponFired;
                weaponController.OnEnemyHit -= HandleEnemyHit;
            }
            if (waveManager != null)
            {
                waveManager.OnWaveStarted -= HandleWaveStarted;
                waveManager.OnRemainingEnemiesChanged -= HandleEnemiesRemainingChanged;
                waveManager.OnWaveCleared -= HandleWaveCleared;
            }
            if (ScoreManager.Instance != null)
                ScoreManager.Instance.OnScoreChanged -= HandleScoreChanged;
            if (GameManager.Instance != null)
                GameManager.Instance.OnGameStateChanged -= HandleGameStateChanged;
        }

        private void Start()
        {
            if (ScoreManager.Instance != null)
            {
                ScoreManager.Instance.OnScoreChanged -= HandleScoreChanged;
                ScoreManager.Instance.OnScoreChanged += HandleScoreChanged;
                HandleScoreChanged(ScoreManager.Instance.CurrentScore, 0);
            }
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnGameStateChanged -= HandleGameStateChanged;
                GameManager.Instance.OnGameStateChanged += HandleGameStateChanged;
                HandleGameStateChanged(GameManager.Instance.CurrentState);
            }

            if (playerHealth != null)
                HandleHealthChanged(playerHealth.CurrentHealth, playerHealth.MaxHealth);

            if (weaponController != null && weaponController.ActiveWeaponData != null)
                HandleAmmoChanged(weaponController.ActiveWeaponData.weaponName, weaponController.CurrentAmmo, weaponController.ReserveAmmo, weaponController.IsReloading);

            if (waveBannerText != null) waveBannerText.gameObject.SetActive(false);
            if (reloadProgressBar != null) reloadProgressBar.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (hudRoot != null && hudRoot.activeSelf)
            {
                if (crosshairUI != null)
                {
                    bool aiming = weaponController != null && weaponController.IsAiming;
                    float moveNorm = playerController != null ? playerController.NormalizedSpeed : 0f;
                    crosshairUI.SetCrosshairState(aiming, moveNorm);
                }

                if (reloadProgressBar != null && weaponController != null)
                {
                    bool reloading = weaponController.IsReloading;
                    if (reloadProgressBar.gameObject.activeSelf != reloading)
                        reloadProgressBar.gameObject.SetActive(reloading);
                    if (reloading)
                        reloadProgressBar.value = weaponController.ReloadProgress;
                }
            }

            if (_bannerTimer > 0f && waveBannerText != null)
            {
                _bannerTimer -= Time.deltaTime;
                if (_bannerTimer <= 0f)
                    waveBannerText.gameObject.SetActive(false);
            }

            if (damageVignette != null && _damageFlashAlpha > 0f)
            {
                _damageFlashAlpha = Mathf.MoveTowards(_damageFlashAlpha, 0f, 1.8f * Time.deltaTime);
                Color c = damageVignette.color;
                c.a = _damageFlashAlpha;
                damageVignette.color = c;
            }
        }

        private void HandleGameStateChanged(GameState state)
        {
            if (hudRoot != null)
                hudRoot.SetActive(state == GameState.Playing);
        }

        private void HandleHealthChanged(float current, float max)
        {
            float normalized = max > 0f ? current / max : 0f;
            if (healthSlider != null) healthSlider.value = normalized;

            if (healthFillImage != null)
                healthFillImage.color = normalized > 0.5f ? CyanHealthy : (normalized > 0.25f ? WarningAmber : CriticalRed);

            if (healthText != null)
                healthText.text = $"{Mathf.CeilToInt(current)} / {Mathf.CeilToInt(max)}";
        }

        private void HandlePlayerDamaged(float damage)
        {
            _damageFlashAlpha = Mathf.Clamp(_damageFlashAlpha + 0.42f, 0f, 0.55f);
        }

        private void HandleAmmoChanged(string weaponName, int mag, int reserve, bool isReloading)
        {
            if (weaponNameText != null)
                weaponNameText.text = weaponName.ToUpperInvariant();

            if (ammoText != null)
                ammoText.text = $"{mag:00}  /  {reserve:000}";

            if (reloadIndicatorText != null)
            {
                if (isReloading)
                {
                    reloadIndicatorText.gameObject.SetActive(true);
                    reloadIndicatorText.text = "RELOADING WEAPON...";
                    reloadIndicatorText.color = WarningAmber;
                }
                else if (mag == 0 && reserve == 0)
                {
                    reloadIndicatorText.gameObject.SetActive(true);
                    reloadIndicatorText.text = "NO AMMUNITION";
                    reloadIndicatorText.color = CriticalRed;
                }
                else if (mag <= 6 && reserve > 0)
                {
                    reloadIndicatorText.gameObject.SetActive(true);
                    reloadIndicatorText.text = "LOW AMMO  [R / SQUARE]";
                    reloadIndicatorText.color = WarningAmber;
                }
                else
                {
                    reloadIndicatorText.gameObject.SetActive(false);
                }
            }
        }

        private void HandleWeaponFired() => crosshairUI?.NotifyShotFired();
        private void HandleEnemyHit(bool isKill) => crosshairUI?.NotifyEnemyHit(isKill);

        private void HandleWaveStarted(int waveNumber, int totalEnemies)
        {
            if (waveText != null) waveText.text = $"WAVE {waveNumber:00}";
            if (enemiesRemainingText != null) enemiesRemainingText.text = $"HOSTILES  {totalEnemies}";
            ShowBanner($"WAVE {waveNumber:00}  —  BREACH DETECTED", 2.4f, WarningAmber);
        }

        private void HandleEnemiesRemainingChanged(int remaining)
        {
            if (enemiesRemainingText != null) enemiesRemainingText.text = $"HOSTILES  {remaining}";
        }

        private void HandleWaveCleared(int waveNumber, float intermission)
        {
            ShowBanner($"SECTOR CLEAR  —  RESUPPLY +25 ARMOR", Mathf.Min(intermission - 0.3f, 3.2f), CyanHealthy);
        }

        private void HandleScoreChanged(int score, int delta)
        {
            if (scoreText != null) scoreText.text = $"SCORE  {score:00000}";
        }

        private void ShowBanner(string message, float duration, Color color)
        {
            if (waveBannerText == null) return;
            waveBannerText.text = message;
            waveBannerText.color = color;
            waveBannerText.gameObject.SetActive(true);
            _bannerTimer = duration;
        }
    }
}
