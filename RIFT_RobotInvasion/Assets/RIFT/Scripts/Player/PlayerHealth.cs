using System;
using UnityEngine;
using RIFT.Audio;
using RIFT.Core;

namespace RIFT.Player
{
    /// <summary>
    /// Player health, damage handling, optional health regeneration, and death detection.
    /// Completely independent of input hardware for future VR support.
    /// </summary>
    public class PlayerHealth : MonoBehaviour, IDamageable
    {
        [Header("Health Settings")]
        [SerializeField] private float maxHealth = 100f;

        [Header("Health Regeneration (Optional)")]
        [SerializeField] private bool enableRegen = true;
        [SerializeField] private float regenDelay = 5.0f;
        [SerializeField] private float regenRate = 10.0f;

        private float _currentHealth;
        private float _lastDamageTime = -999f;
        private bool _isDead;

        public float CurrentHealth => _currentHealth;
        public float MaxHealth => maxHealth;
        public float NormalizedHealth => maxHealth > 0f ? _currentHealth / maxHealth : 0f;
        public bool IsAlive => !_isDead;

        public event Action<float, float> OnHealthChanged; // current, max
        public event Action<float> OnDamaged; // damage amount
        public event Action OnPlayerDied;

        private void Awake()
        {
            _currentHealth = maxHealth;
            _isDead = false;
        }

        private void Start()
        {
            OnHealthChanged?.Invoke(_currentHealth, maxHealth);
        }

        private void Update()
        {
            if (_isDead || !enableRegen) return;
            if (GameManager.Instance != null && GameManager.Instance.CurrentState != GameState.Playing) return;

            if (_currentHealth < maxHealth && Time.time - _lastDamageTime >= regenDelay)
            {
                _currentHealth = Mathf.Min(maxHealth, _currentHealth + regenRate * Time.deltaTime);
                OnHealthChanged?.Invoke(_currentHealth, maxHealth);
            }
        }

        public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitNormal)
        {
            if (_isDead || amount <= 0f) return;
            if (GameManager.Instance != null && GameManager.Instance.CurrentState != GameState.Playing) return;

            _lastDamageTime = Time.time;
            _currentHealth = Mathf.Max(0f, _currentHealth - amount);

            AudioManager.Instance?.PlaySFX("PlayerHurt", 0.85f);
            OnDamaged?.Invoke(amount);
            OnHealthChanged?.Invoke(_currentHealth, maxHealth);

            if (_currentHealth <= 0f)
            {
                _isDead = true;
                OnPlayerDied?.Invoke();
            }
        }

        public void Heal(float amount)
        {
            if (_isDead || amount <= 0f) return;
            _currentHealth = Mathf.Min(maxHealth, _currentHealth + amount);
            OnHealthChanged?.Invoke(_currentHealth, maxHealth);
        }

        public void ResetHealth()
        {
            _isDead = false;
            _currentHealth = maxHealth;
            _lastDamageTime = -999f;
            OnHealthChanged?.Invoke(_currentHealth, maxHealth);
        }
    }
}
