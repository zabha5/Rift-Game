using System;
using UnityEngine;
using RIFT.Core;

namespace RIFT.Enemies
{
    /// <summary>
    /// Handles enemy HP, wave scaling, damage reception, and safe one-time death triggering.
    /// </summary>
    public class EnemyHealth : MonoBehaviour, IDamageable
    {
        [SerializeField] private EnemyData enemyData;
        [SerializeField] private float maxHealthOverride = 0f;

        private float _maxHealth;
        private float _currentHealth;
        private bool _isDead;

        public float CurrentHealth => _currentHealth;
        public float MaxHealth => _maxHealth;
        public float NormalizedHealth => _maxHealth > 0f ? _currentHealth / _maxHealth : 0f;
        public bool IsAlive => !_isDead;

        public event Action<float, float, Vector3> OnDamaged; // currentHealth, maxHealth, hitPoint
        public event Action OnDied;

        private void Awake()
        {
            InitializeHealth(1f);
        }

        public void InitializeHealth(float healthMultiplier)
        {
            float baseHp = maxHealthOverride > 0f
                ? maxHealthOverride
                : (enemyData != null ? enemyData.maxHealth : 100f);

            _maxHealth = Mathf.Max(1f, baseHp * Mathf.Max(0.1f, healthMultiplier));
            _currentHealth = _maxHealth;
            _isDead = false;
        }

        public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitNormal)
        {
            if (_isDead || amount <= 0f) return;

            _currentHealth = Mathf.Max(0f, _currentHealth - amount);
            OnDamaged?.Invoke(_currentHealth, _maxHealth, hitPoint);

            if (_currentHealth <= 0f)
            {
                _isDead = true;
                OnDied?.Invoke();
            }
        }
    }
}
