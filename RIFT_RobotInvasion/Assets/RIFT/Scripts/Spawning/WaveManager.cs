using System;
using System.Collections;
using UnityEngine;
using RIFT.Audio;
using RIFT.Core;
using RIFT.Enemies;
using RIFT.Player;
using RIFT.Weapons;

namespace RIFT.Spawning
{
    /// <summary>
    /// Coordinates progressive enemy waves, difficulty scaling, intermission pauses, and wave restarts.
    /// Waits until all enemies in the current wave are defeated before launching the next wave.
    /// </summary>
    public class WaveManager : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private EnemySpawner spawner;
        [SerializeField] private Transform playerTarget;
        [SerializeField] private PlayerHealth playerHealth;
        [SerializeField] private WeaponController weaponController;

        [Header("Wave Progression")]
        [SerializeField] private int baseEnemyCount = 4;
        [SerializeField] private int enemiesAddedPerWave = 2;
        [SerializeField] private int maxSimultaneousEnemies = 12;
        [SerializeField] private float baseSpawnInterval = 2.0f;
        [SerializeField] private float minSpawnInterval = 0.65f;
        [SerializeField] private float spawnIntervalReductionPerWave = 0.12f;
        [SerializeField] private float intermissionSeconds = 4.0f;

        [Header("Difficulty Scaling")]
        [SerializeField] private float healthScalePerWave = 0.12f;
        [SerializeField] private float damageScalePerWave = 0.08f;

        private Coroutine _waveRoutine;
        private int _currentWave;
        private int _enemiesRemainingInWave;
        private bool _isRunning;

        public int CurrentWave => _currentWave;
        public int RemainingEnemies => _enemiesRemainingInWave;
        public bool IsRunning => _isRunning;

        public event Action<int, int> OnWaveStarted;          // waveNumber, totalEnemies
        public event Action<int> OnRemainingEnemiesChanged;   // remainingCount
        public event Action<int, float> OnWaveCleared;        // waveNumber, intermissionSeconds

        public void StartWavesFromBeginning()
        {
            StopWaves();
            _currentWave = 1;
            _isRunning = true;
            _waveRoutine = StartCoroutine(RunWaveLoop());
        }

        public void RestartCurrentWave()
        {
            if (_currentWave <= 0) _currentWave = 1;
            StopWaves();
            _isRunning = true;
            _waveRoutine = StartCoroutine(RunWaveLoop());
        }

        public void StopWaves()
        {
            _isRunning = false;
            if (_waveRoutine != null)
            {
                StopCoroutine(_waveRoutine);
                _waveRoutine = null;
            }

            if (spawner != null)
                spawner.ClearAllEnemies();

            _enemiesRemainingInWave = 0;
            OnRemainingEnemiesChanged?.Invoke(0);
        }

        private IEnumerator RunWaveLoop()
        {
            while (_isRunning)
            {
                int totalToSpawn = baseEnemyCount + (_currentWave - 1) * enemiesAddedPerWave;
                float spawnInterval = Mathf.Max(minSpawnInterval, baseSpawnInterval - (_currentWave - 1) * spawnIntervalReductionPerWave);
                float healthMult = 1f + (_currentWave - 1) * healthScalePerWave;
                float damageMult = 1f + (_currentWave - 1) * damageScalePerWave;

                _enemiesRemainingInWave = totalToSpawn;
                OnWaveStarted?.Invoke(_currentWave, totalToSpawn);
                OnRemainingEnemiesChanged?.Invoke(_enemiesRemainingInWave);
                AudioManager.Instance?.PlaySFX("WaveStart", 0.85f);

                int spawned = 0;
                while (spawned < totalToSpawn && _isRunning)
                {
                    if (GameManager.Instance != null && GameManager.Instance.CurrentState != GameState.Playing)
                    {
                        yield return null;
                        continue;
                    }

                    if (spawner != null && spawner.ActiveEnemyCount < maxSimultaneousEnemies)
                    {
                        // Let the very first wave have some patrolling robots so DetectPlayer/Patrol states shine,
                        // while later reinforcements press the arena immediately.
                        bool immediateAggro = _currentWave > 1 || spawned >= 2;
                        EnemyAI enemy = spawner.SpawnEnemy(playerTarget, playerHealth, healthMult, damageMult, immediateAggro);
                        if (enemy != null)
                        {
                            enemy.OnEnemyDied -= HandleEnemyDied;
                            enemy.OnEnemyDied += HandleEnemyDied;
                            spawned++;
                        }
                        yield return new WaitForSeconds(spawnInterval);
                    }
                    else
                    {
                        yield return new WaitForSeconds(0.25f);
                    }
                }

                // Wait until every enemy in the current wave has been eliminated
                while (_enemiesRemainingInWave > 0 && _isRunning)
                {
                    yield return null;
                }

                if (!_isRunning) yield break;

                // Wave cleared: reward score bonus & resupply reserve ammo
                ScoreManager.Instance?.AddScore(_currentWave * 150, countAsKill: false);
                weaponController?.ResupplyAmmo(0.45f);
                playerHealth?.Heal(25f);

                OnWaveCleared?.Invoke(_currentWave, intermissionSeconds);

                yield return new WaitForSeconds(intermissionSeconds);
                _currentWave++;
            }
        }

        private void HandleEnemyDied(EnemyAI enemy)
        {
            if (enemy != null)
            {
                enemy.OnEnemyDied -= HandleEnemyDied;
                spawner?.UnregisterEnemy(enemy);
            }

            _enemiesRemainingInWave = Mathf.Max(0, _enemiesRemainingInWave - 1);
            OnRemainingEnemiesChanged?.Invoke(_enemiesRemainingInWave);
        }
    }
}
