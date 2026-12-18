using System;
using UnityEngine;
using UnityEngine.AI;
using RIFT.Audio;
using RIFT.Core;

namespace RIFT.Enemies
{
    /// <summary>
    /// Full state-machine AI for the imported Animated Low Poly Robot.
    /// States: Idle, Patrol, DetectPlayer, Chase, Attack, TakeDamage, Death.
    /// Targets player Transform + IDamageable (independent of camera for future VR compatibility).
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    [RequireComponent(typeof(EnemyHealth))]
    [RequireComponent(typeof(EnemyAnimator))]
    public class EnemyAI : MonoBehaviour
    {
        [Header("Configuration")]
        [SerializeField] private EnemyData enemyData;

        [Header("Inspector Overrides (0 = use EnemyData)")]
        [SerializeField] private float detectionRadiusOverride = 0f;
        [SerializeField] private float attackRadiusOverride = 0f;
        [SerializeField] private float movementSpeedOverride = 0f;
        [SerializeField] private float attackDamageOverride = 0f;
        [SerializeField] private float attackCooldownOverride = 0f;

        [Header("Optimization")]
        [SerializeField] private float pathUpdateInterval = 0.2f;
        [SerializeField] private float rotationSpeed = 8.5f;
        [SerializeField] private float footstepInterval = 0.48f;

        private NavMeshAgent _agent;
        private EnemyHealth _health;
        private EnemyAnimator _enemyAnimator;
        private Collider[] _colliders;

        private Transform _targetTransform;
        private IDamageable _targetDamageable;
        private Vector3 _spawnOrigin;

        private EnemyState _currentState = EnemyState.Idle;
        private float _stateTimer;
        private float _nextPathUpdateTime;
        private float _nextAttackTime;
        private float _attackImpactTimer;
        private bool _attackImpactPending;
        private float _footstepTimer;
        private float _damageMultiplier = 1f;
        private bool _hasAlertedPlayer;
        private bool _deathNotified;

        public EnemyState CurrentState => _currentState;
        public EnemyHealth Health => _health;

        public event Action<EnemyAI> OnEnemyDied;

        private float DetectionRadius => detectionRadiusOverride > 0f ? detectionRadiusOverride : (enemyData != null ? enemyData.detectionRadius : 22f);
        private float AttackRadius => attackRadiusOverride > 0f ? attackRadiusOverride : (enemyData != null ? enemyData.attackRadius : 2.4f);
        private float ChaseSpeed => movementSpeedOverride > 0f ? movementSpeedOverride : (enemyData != null ? enemyData.chaseSpeed : 4.6f);
        private float PatrolSpeed => enemyData != null ? enemyData.patrolSpeed : 2.1f;
        private float AttackDamage => (attackDamageOverride > 0f ? attackDamageOverride : (enemyData != null ? enemyData.attackDamage : 15f)) * _damageMultiplier;
        private float AttackCooldown => attackCooldownOverride > 0f ? attackCooldownOverride : (enemyData != null ? enemyData.attackCooldown : 1.25f);
        private float AttackHitDelay => enemyData != null ? enemyData.attackHitDelay : 0.28f;
        private float PatrolRadius => enemyData != null ? enemyData.patrolRadius : 10f;
        private float IdleDuration => enemyData != null ? enemyData.idleDuration : 2f;
        private float DetectAlertDuration => enemyData != null ? enemyData.detectAlertDuration : 0.45f;
        private float HitStunDuration => enemyData != null ? enemyData.hitStunDuration : 0.22f;
        private float DeathCleanupDelay => enemyData != null ? enemyData.deathCleanupDelay : 2.4f;
        private int ScoreValue => enemyData != null ? enemyData.scoreValue : 100;

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _health = GetComponent<EnemyHealth>();
            _enemyAnimator = GetComponent<EnemyAnimator>();
            _colliders = GetComponentsInChildren<Collider>(true);
            _spawnOrigin = transform.position;
        }

        private void OnEnable()
        {
            if (_health != null)
            {
                _health.OnDamaged += HandleDamaged;
                _health.OnDied += HandleDied;
            }
        }

        private void OnDisable()
        {
            if (_health != null)
            {
                _health.OnDamaged -= HandleDamaged;
                _health.OnDied -= HandleDied;
            }
        }

        /// <summary>
        /// Initializes or resets the robot when spawned into an arena wave.
        /// </summary>
        public void Initialize(Transform target, IDamageable targetDamageable, float healthMultiplier = 1f, float damageMultiplier = 1f, bool immediateAggro = false)
        {
            _targetTransform = target;
            _targetDamageable = targetDamageable;
            _damageMultiplier = Mathf.Max(0.1f, damageMultiplier);
            _spawnOrigin = transform.position;
            _deathNotified = false;
            _attackImpactPending = false;
            _hasAlertedPlayer = immediateAggro;
            _nextAttackTime = 0f;
            _nextPathUpdateTime = 0f;
            _footstepTimer = footstepInterval;

            _health.InitializeHealth(healthMultiplier);
            SetCollidersEnabled(true);
            GetComponent<RobotVisualFeedback>()?.ResetVisuals();

            if (_agent != null)
            {
                Vector3 warpPos = transform.position;
                if (NavMesh.SamplePosition(warpPos, out NavMeshHit navHit, 5.0f, NavMesh.AllAreas))
                    warpPos = navHit.position;

                _agent.enabled = true;
                _agent.Warp(warpPos);
                if (_agent.isOnNavMesh)
                {
                    _agent.isStopped = false;
                    _agent.ResetPath();
                }
                _agent.stoppingDistance = Mathf.Max(1.2f, AttackRadius * 0.78f);
                _agent.speed = PatrolSpeed;
            }

            _enemyAnimator?.ResetAnimator();

            if (immediateAggro && HasValidTarget())
                EnterState(EnemyState.Chase);
            else
                EnterState(EnemyState.Idle);
        }

        private void Update()
        {
            if (_currentState == EnemyState.Death)
            {
                _stateTimer -= Time.deltaTime;
                if (_stateTimer <= 0f)
                {
                    CleanupAfterDeath();
                }
                return;
            }

            if (GameManager.Instance != null && GameManager.Instance.CurrentState != GameState.Playing)
            {
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
                    _agent.isStopped = true;
                _enemyAnimator?.SetLocomotion(0f, false);
                return;
            }

            switch (_currentState)
            {
                case EnemyState.Idle:
                    UpdateIdle();
                    break;
                case EnemyState.Patrol:
                    UpdatePatrol();
                    break;
                case EnemyState.DetectPlayer:
                    UpdateDetectPlayer();
                    break;
                case EnemyState.Chase:
                    UpdateChase();
                    break;
                case EnemyState.Attack:
                    UpdateAttack();
                    break;
                case EnemyState.TakeDamage:
                    UpdateTakeDamage();
                    break;
            }

            UpdateFootsteps();
        }

        private void EnterState(EnemyState next)
        {
            _currentState = next;

            switch (next)
            {
                case EnemyState.Idle:
                    _stateTimer = IdleDuration * UnityEngine.Random.Range(0.75f, 1.3f);
                    StopAgent();
                    _enemyAnimator?.SetLocomotion(0f, false);
                    break;

                case EnemyState.Patrol:
                    ResumeAgent(PatrolSpeed);
                    PickPatrolDestination();
                    break;

                case EnemyState.DetectPlayer:
                    _hasAlertedPlayer = true;
                    _stateTimer = DetectAlertDuration;
                    StopAgent();
                    _enemyAnimator?.SetLocomotion(0f, true);
                    break;

                case EnemyState.Chase:
                    _hasAlertedPlayer = true;
                    ResumeAgent(ChaseSpeed);
                    _nextPathUpdateTime = 0f;
                    break;

                case EnemyState.Attack:
                    StopAgent();
                    _enemyAnimator?.SetLocomotion(0f, true);
                    TryPerformAttackSwing();
                    break;

                case EnemyState.TakeDamage:
                    _stateTimer = HitStunDuration;
                    _attackImpactPending = false;
                    StopAgent();
                    _enemyAnimator?.SetLocomotion(0f, true);
                    _enemyAnimator?.TriggerHit();
                    break;

                case EnemyState.Death:
                    _stateTimer = DeathCleanupDelay;
                    _attackImpactPending = false;
                    StopAgent();
                    if (_agent != null) _agent.enabled = false;
                    SetCollidersEnabled(false);
                    _enemyAnimator?.TriggerDeath();
                    break;
            }
        }

        private void UpdateIdle()
        {
            _enemyAnimator?.SetLocomotion(0f, false);

            if (IsTargetWithin(DetectionRadius))
            {
                EnterState(EnemyState.DetectPlayer);
                return;
            }

            _stateTimer -= Time.deltaTime;
            if (_stateTimer <= 0f)
            {
                EnterState(EnemyState.Patrol);
            }
        }

        private void UpdatePatrol()
        {
            if (IsTargetWithin(DetectionRadius))
            {
                EnterState(EnemyState.DetectPlayer);
                return;
            }

            float currentSpeed = (_agent != null && _agent.enabled) ? _agent.velocity.magnitude : 0f;
            _enemyAnimator?.SetLocomotion(currentSpeed, false);

            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
            {
                EnterState(EnemyState.Idle);
                return;
            }

            if (!_agent.pathPending && _agent.remainingDistance <= _agent.stoppingDistance + 0.35f)
            {
                EnterState(EnemyState.Idle);
            }
        }

        private void UpdateDetectPlayer()
        {
            FaceTarget();
            _enemyAnimator?.SetLocomotion(0f, true);

            _stateTimer -= Time.deltaTime;
            if (_stateTimer <= 0f)
            {
                if (!HasValidTarget())
                {
                    EnterState(EnemyState.Idle);
                }
                else if (IsTargetWithin(AttackRadius))
                {
                    EnterState(EnemyState.Attack);
                }
                else
                {
                    EnterState(EnemyState.Chase);
                }
            }
        }

        private void UpdateChase()
        {
            if (!HasValidTarget())
            {
                EnterState(EnemyState.Idle);
                return;
            }

            if (IsTargetWithin(AttackRadius))
            {
                EnterState(EnemyState.Attack);
                return;
            }

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                if (_agent.isStopped) _agent.isStopped = false;
                _agent.speed = ChaseSpeed;

                if (Time.time >= _nextPathUpdateTime)
                {
                    _nextPathUpdateTime = Time.time + pathUpdateInterval;
                    _agent.SetDestination(_targetTransform.position);
                }

                _enemyAnimator?.SetLocomotion(_agent.velocity.magnitude, true);
            }
            else
            {
                // Fallback direct steering if agent is momentarily off NavMesh
                Vector3 toTarget = _targetTransform.position - transform.position;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude > 0.01f)
                {
                    transform.position += toTarget.normalized * (ChaseSpeed * Time.deltaTime);
                    FaceTarget();
                    _enemyAnimator?.SetLocomotion(ChaseSpeed, true);
                }
            }
        }

        private void UpdateAttack()
        {
            if (!HasValidTarget())
            {
                EnterState(EnemyState.Idle);
                return;
            }

            StopAgent();
            FaceTarget();
            _enemyAnimator?.SetLocomotion(0f, true);

            if (_attackImpactPending)
            {
                _attackImpactTimer -= Time.deltaTime;
                if (_attackImpactTimer <= 0f)
                {
                    _attackImpactPending = false;
                    ApplyAttackDamageIfInRange();
                }
            }

            // If player moved out of melee range after swing completed, resume chase
            if (!_attackImpactPending && !IsTargetWithin(AttackRadius * 1.18f))
            {
                EnterState(EnemyState.Chase);
                return;
            }

            if (!_attackImpactPending && Time.time >= _nextAttackTime)
            {
                TryPerformAttackSwing();
            }
        }

        private void UpdateTakeDamage()
        {
            FaceTarget();
            _stateTimer -= Time.deltaTime;
            if (_stateTimer <= 0f)
            {
                if (!HasValidTarget())
                    EnterState(EnemyState.Idle);
                else if (IsTargetWithin(AttackRadius))
                    EnterState(EnemyState.Attack);
                else
                    EnterState(EnemyState.Chase);
            }
        }

        private void TryPerformAttackSwing()
        {
            if (Time.time < _nextAttackTime) return;

            _nextAttackTime = Time.time + AttackCooldown;
            _attackImpactPending = true;
            _attackImpactTimer = AttackHitDelay;

            _enemyAnimator?.TriggerAttack();
            AudioManager.Instance?.PlaySFXAtPoint("RobotAttack", transform.position, 0.8f);
        }

        private void ApplyAttackDamageIfInRange()
        {
            if (_currentState == EnemyState.Death || !HasValidTarget()) return;

            if (IsTargetWithin(AttackRadius * 1.25f))
            {
                Vector3 hitNormal = (_targetTransform.position - transform.position).normalized;
                _targetDamageable.TakeDamage(AttackDamage, _targetTransform.position, hitNormal);
            }
        }

        private void HandleDamaged(float currentHealth, float maxHealth, Vector3 hitPoint)
        {
            if (_currentState == EnemyState.Death || currentHealth <= 0f) return;

            AudioManager.Instance?.PlaySFXAtPoint("RobotHit", hitPoint, 0.7f);

            // Getting shot immediately alerts the robot to the player
            _hasAlertedPlayer = true;

            // Only play flinch stagger if not already mid-stagger or mid-attack swing
            if (_currentState != EnemyState.TakeDamage && !_attackImpactPending)
            {
                EnterState(EnemyState.TakeDamage);
            }
        }

        private void HandleDied()
        {
            if (_deathNotified) return;
            _deathNotified = true;

            EnterState(EnemyState.Death);

            AudioManager.Instance?.PlaySFXAtPoint("RobotDeath", transform.position, 0.9f);

            if (enemyData != null && enemyData.deathEffectPrefab != null)
            {
                Vector3 fxPos = transform.position + Vector3.up * 1.0f;
                if (ObjectPool.Instance != null)
                    ObjectPool.Instance.Spawn(enemyData.deathEffectPrefab, fxPos, Quaternion.identity);
                else
                    Instantiate(enemyData.deathEffectPrefab, fxPos, Quaternion.identity);
            }

            ScoreManager.Instance?.AddScore(ScoreValue, countAsKill: true);
            OnEnemyDied?.Invoke(this);
        }

        private void CleanupAfterDeath()
        {
            if (ObjectPool.Instance != null)
                ObjectPool.Instance.Despawn(gameObject);
            else
                gameObject.SetActive(false);
        }

        private void PickPatrolDestination()
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh) return;

            for (int attempt = 0; attempt < 6; attempt++)
            {
                Vector2 rnd = UnityEngine.Random.insideUnitCircle * PatrolRadius;
                Vector3 candidate = _spawnOrigin + new Vector3(rnd.x, 0f, rnd.y);
                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 3.0f, NavMesh.AllAreas))
                {
                    _agent.SetDestination(hit.position);
                    return;
                }
            }

            EnterState(EnemyState.Idle);
        }

        private void UpdateFootsteps()
        {
            if (_agent == null || !_agent.enabled || _agent.isStopped) return;
            float speed = _agent.velocity.magnitude;
            if (speed < 0.75f) return;

            _footstepTimer -= Time.deltaTime * (speed / Mathf.Max(0.5f, PatrolSpeed));
            if (_footstepTimer <= 0f)
            {
                _footstepTimer = footstepInterval;
                AudioManager.Instance?.PlaySFXAtPoint("RobotStep", transform.position, 0.35f);
            }
        }

        private void StopAgent()
        {
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.velocity = Vector3.zero;
            }
        }

        private void ResumeAgent(float speed)
        {
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = false;
                _agent.speed = speed;
            }
        }

        private void FaceTarget()
        {
            if (_targetTransform == null) return;
            Vector3 dir = _targetTransform.position - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) return;
            Quaternion targetRot = Quaternion.LookRotation(dir.normalized);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotationSpeed * Time.deltaTime);
        }

        private bool HasValidTarget()
        {
            return _targetTransform != null && (_targetDamageable == null || _targetDamageable.IsAlive);
        }

        private bool IsTargetWithin(float radius)
        {
            if (!HasValidTarget()) return false;
            Vector3 delta = _targetTransform.position - transform.position;
            delta.y = 0f;
            return delta.sqrMagnitude <= radius * radius;
        }

        private void SetCollidersEnabled(bool enabled)
        {
            if (_colliders == null) return;
            for (int i = 0; i < _colliders.Length; i++)
            {
                if (_colliders[i] != null)
                    _colliders[i].enabled = enabled;
            }
        }
    }
}
