using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using RIFT.Core;
using RIFT.Enemies;
using RIFT.Environment;

namespace RIFT.Spawning
{
    /// <summary>
    /// Handles enemy instantiation/pooling at arena spawn points and safe NavMesh placement.
    /// </summary>
    public class EnemySpawner : MonoBehaviour
    {
        [Header("Enemy Prefab")]
        [SerializeField] private GameObject enemyPrefab;
        [SerializeField] private int prewarmCount = 12;

        [Header("Spawn Locations")]
        [SerializeField] private Transform[] spawnPoints;
        [SerializeField] private float minDistanceFromPlayer = 7.5f;

        private readonly List<EnemyAI> _activeEnemies = new List<EnemyAI>();
        private int _lastSpawnIndex = -1;

        public int ActiveEnemyCount => _activeEnemies.Count;
        public Transform[] SpawnPoints => spawnPoints;

        private void Start()
        {
            if (ObjectPool.Instance != null && enemyPrefab != null)
            {
                ObjectPool.Instance.Prewarm(enemyPrefab, prewarmCount);
            }
        }

        public EnemyAI SpawnEnemy(Transform playerTarget, IDamageable playerDamageable, float healthMultiplier, float damageMultiplier, bool immediateAggro = true)
        {
            if (enemyPrefab == null || spawnPoints == null || spawnPoints.Length == 0)
                return null;

            Transform chosenPoint = ChooseSpawnPoint(playerTarget);
            Vector3 spawnPos = chosenPoint.position;

            if (NavMesh.SamplePosition(spawnPos, out NavMeshHit hit, 4.0f, NavMesh.AllAreas))
            {
                spawnPos = hit.position;
            }

            Quaternion spawnRot = chosenPoint.rotation;
            if (playerTarget != null)
            {
                Vector3 lookDir = playerTarget.position - spawnPos;
                lookDir.y = 0f;
                if (lookDir.sqrMagnitude > 0.01f)
                    spawnRot = Quaternion.LookRotation(lookDir.normalized);
            }

            GameObject obj = ObjectPool.Instance != null
                ? ObjectPool.Instance.Spawn(enemyPrefab, spawnPos, spawnRot)
                : Instantiate(enemyPrefab, spawnPos, spawnRot);

            if (obj == null) return null;

            // Trigger gate light pulse if present
            ArenaSpawnGate gate = chosenPoint.GetComponentInParent<ArenaSpawnGate>();
            if (gate != null) gate.TriggerSpawnPulse();

            EnemyAI ai = obj.GetComponent<EnemyAI>();
            if (ai != null)
            {
                ai.Initialize(playerTarget, playerDamageable, healthMultiplier, damageMultiplier, immediateAggro);
                if (!_activeEnemies.Contains(ai))
                    _activeEnemies.Add(ai);
            }

            return ai;
        }

        public void UnregisterEnemy(EnemyAI enemy)
        {
            if (enemy != null)
                _activeEnemies.Remove(enemy);
        }

        public void ClearAllEnemies()
        {
            for (int i = _activeEnemies.Count - 1; i >= 0; i--)
            {
                EnemyAI ai = _activeEnemies[i];
                if (ai == null) continue;
                if (ObjectPool.Instance != null)
                    ObjectPool.Instance.Despawn(ai.gameObject);
                else
                    Destroy(ai.gameObject);
            }
            _activeEnemies.Clear();
        }

        private Transform ChooseSpawnPoint(Transform playerTarget)
        {
            if (spawnPoints.Length == 1) return spawnPoints[0];

            // Prefer spawn points away from the player and avoid repeating the exact same gate consecutively
            for (int attempt = 0; attempt < 8; attempt++)
            {
                int idx = Random.Range(0, spawnPoints.Length);
                if (idx == _lastSpawnIndex && spawnPoints.Length > 1) continue;

                Transform candidate = spawnPoints[idx];
                if (candidate == null) continue;

                if (playerTarget == null || Vector3.Distance(candidate.position, playerTarget.position) >= minDistanceFromPlayer)
                {
                    _lastSpawnIndex = idx;
                    return candidate;
                }
            }

            _lastSpawnIndex = (_lastSpawnIndex + 1) % spawnPoints.Length;
            return spawnPoints[_lastSpawnIndex];
        }
    }
}
