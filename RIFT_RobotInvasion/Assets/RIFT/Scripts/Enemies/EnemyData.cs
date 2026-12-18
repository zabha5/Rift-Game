using UnityEngine;

namespace RIFT.Enemies
{
    [CreateAssetMenu(fileName = "NewEnemyData", menuName = "RIFT/Enemies/Enemy Data")]
    public class EnemyData : ScriptableObject
    {
        [Header("Identity")]
        public string enemyName = "RIFT Assault Robot";

        [Header("Health & Rewards")]
        [Min(1f)] public float maxHealth = 100f;
        [Min(0)] public int scoreValue = 100;

        [Header("Detection & Combat")]
        [Min(1f)] public float detectionRadius = 22f;
        [Min(0.5f)] public float attackRadius = 2.4f;
        [Min(1f)] public float attackDamage = 15f;
        [Min(0.2f)] public float attackCooldown = 1.25f;
        [Range(0.05f, 0.8f)] public float attackHitDelay = 0.28f;

        [Header("Movement")]
        [Min(0.5f)] public float patrolSpeed = 2.1f;
        [Min(1f)] public float chaseSpeed = 4.6f;
        [Min(1f)] public float patrolRadius = 10f;
        [Min(0.5f)] public float idleDuration = 2.0f;
        [Min(0.1f)] public float detectAlertDuration = 0.45f;
        [Min(0.05f)] public float hitStunDuration = 0.22f;
        [Min(0.5f)] public float deathCleanupDelay = 2.4f;

        [Header("VFX")]
        public GameObject deathEffectPrefab;
    }
}
