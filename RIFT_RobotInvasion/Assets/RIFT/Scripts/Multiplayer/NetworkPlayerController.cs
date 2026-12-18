using System.Collections;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using RIFT.Audio;
using RIFT.Core;

namespace RIFT.Multiplayer
{
    /// <summary>
    /// Synchronized VR Multiplayer Soldier built on Unity Netcode for GameObjects (NGO).
    /// - Synchronizes root, HMD head, and Left/Right tracked hand transforms
    /// - Server-authoritative weapon firing, raycast hit validation, friendly-fire enforcement, health, death & respawn
    /// - Distinct Team A (Blue) vs Team B (Red) avatar presentation via TeamAvatarVisual
    /// </summary>
    [RequireComponent(typeof(CapsuleCollider))]
    public class NetworkPlayerController : NetworkBehaviour
    {
        [Header("References")]
        [SerializeField] private TeamAvatarVisual avatarVisual;
        [SerializeField] private GameObject localVrRigRoot;
        [SerializeField] private Transform localHeadTransform;
        [SerializeField] private Transform localLeftHandTransform;
        [SerializeField] private Transform localRightHandTransform;

        [Header("Weapon Ballistics (Server-Validated)")]
        [SerializeField] private float weaponDamage = 25f;
        [SerializeField] private float fireCooldown = 0.125f; // 8 shots/sec
        [SerializeField] private float weaponRange = 120f;
        [SerializeField] private GameObject tracerPrefab;
        [SerializeField] private GameObject hitImpactPrefab;

        // Server-authoritative identity & combat stats
        public readonly NetworkVariable<FixedString64Bytes> DeviceId = new NetworkVariable<FixedString64Bytes>(default);
        public readonly NetworkVariable<FixedString64Bytes> DisplayName = new NetworkVariable<FixedString64Bytes>(default);
        public readonly NetworkVariable<TeamId> Team = new NetworkVariable<TeamId>(TeamId.Blue);
        public readonly NetworkVariable<float> Health = new NetworkVariable<float>(100f);
        public readonly NetworkVariable<float> MaxHealth = new NetworkVariable<float>(100f);
        public readonly NetworkVariable<int> Kills = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> Deaths = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> Score = new NetworkVariable<int>(0);
        public readonly NetworkVariable<bool> IsAlive = new NetworkVariable<bool>(true);

        // Owner-written synchronized VR tracking poses
        public readonly NetworkVariable<Vector3> SyncedRootPos = new NetworkVariable<Vector3>(Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<Quaternion> SyncedRootRot = new NetworkVariable<Quaternion>(Quaternion.identity, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<Quaternion> SyncedHeadRot = new NetworkVariable<Quaternion>(Quaternion.identity, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<Vector3> SyncedLeftHandPos = new NetworkVariable<Vector3>(Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<Quaternion> SyncedLeftHandRot = new NetworkVariable<Quaternion>(Quaternion.identity, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<Vector3> SyncedRightHandPos = new NetworkVariable<Vector3>(Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<Quaternion> SyncedRightHandRot = new NetworkVariable<Quaternion>(Quaternion.identity, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        private float _serverNextFireTime;
        private CapsuleCollider _hitCollider;

        private void Awake()
        {
            _hitCollider = GetComponent<CapsuleCollider>();
            if (avatarVisual == null) avatarVisual = GetComponentInChildren<TeamAvatarVisual>(true);
        }

        public override void OnNetworkSpawn()
        {
            if (localVrRigRoot != null)
                localVrRigRoot.SetActive(IsOwner);

            Team.OnValueChanged += (_, __) => RefreshTeamVisuals();
            DisplayName.OnValueChanged += (_, __) => RefreshTeamVisuals();
            IsAlive.OnValueChanged += (_, alive) =>
            {
                if (_hitCollider != null) _hitCollider.enabled = alive;
                avatarVisual?.SetAliveVisual(alive);
            };

            if (IsOwner)
            {
                string devId = OperatorBridgeClient.Instance != null
                    ? OperatorBridgeClient.Instance.DeviceId
                    : $"PLAYER-{OwnerClientId}";
                string pName = OperatorBridgeClient.Instance?.LatestAssignment?.playerName;
                if (string.IsNullOrEmpty(pName)) pName = $"Soldier_{OwnerClientId + 1}";
                SubmitIdentityServerRpc(devId, pName);
            }

            RefreshTeamVisuals();
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer && NetworkMatchManager.Instance != null)
                NetworkMatchManager.Instance.UnregisterPlayerServer(this);
        }

        private void Update()
        {
            if (IsOwner)
            {
                SyncedRootPos.Value = transform.position;
                SyncedRootRot.Value = transform.rotation;
                if (localHeadTransform != null) SyncedHeadRot.Value = localHeadTransform.rotation;
                if (localLeftHandTransform != null)
                {
                    SyncedLeftHandPos.Value = localLeftHandTransform.position;
                    SyncedLeftHandRot.Value = localLeftHandTransform.rotation;
                }
                if (localRightHandTransform != null)
                {
                    SyncedRightHandPos.Value = localRightHandTransform.position;
                    SyncedRightHandRot.Value = localRightHandTransform.rotation;
                }
            }
            else
            {
                // Smooth network interpolation for remote VR soldiers
                transform.position = Vector3.Lerp(transform.position, SyncedRootPos.Value, 16f * Time.deltaTime);
                transform.rotation = Quaternion.Slerp(transform.rotation, SyncedRootRot.Value, 16f * Time.deltaTime);
                avatarVisual?.ApplySyncedUpperBodyPose(
                    SyncedHeadRot.Value,
                    SyncedLeftHandPos.Value, SyncedLeftHandRot.Value,
                    SyncedRightHandPos.Value, SyncedRightHandRot.Value);
            }
        }

        [Rpc(SendTo.Server)]
        private void SubmitIdentityServerRpc(FixedString64Bytes devId, FixedString64Bytes playerName)
        {
            DeviceId.Value = devId;
            DisplayName.Value = playerName;
            NetworkMatchManager.Instance?.RegisterPlayerServer(this);
        }

        public void AssignTeamAndStatsServer(TeamId team, float maxHp, PlayerTelemetryDto restored)
        {
            if (!IsServer) return;
            Team.Value = team;
            MaxHealth.Value = maxHp;
            Health.Value = maxHp;
            IsAlive.Value = true;
            if (restored != null)
            {
                Kills.Value = restored.kills;
                Deaths.Value = restored.deaths;
                Score.Value = restored.score;
            }
        }

        public void ResetForNewMatchServer(TeamId team, float maxHp)
        {
            if (!IsServer) return;
            StopAllCoroutines();
            Team.Value = team;
            MaxHealth.Value = maxHp;
            Health.Value = maxHp;
            Kills.Value = 0;
            Deaths.Value = 0;
            Score.Value = 0;
            IsAlive.Value = true;
        }

        public void TeleportToSpawnServer(Vector3 pos, Quaternion rot)
        {
            if (!IsServer) return;
            transform.SetPositionAndRotation(pos, rot);
            TeleportOwnerClientRpc(pos, rot);
        }

        [Rpc(SendTo.Owner)]
        private void TeleportOwnerClientRpc(Vector3 pos, Quaternion rot)
        {
            transform.SetPositionAndRotation(pos, rot);
            SyncedRootPos.Value = pos;
            SyncedRootRot.Value = rot;
        }

        /// <summary>
        /// Called by local VR weapon trigger; server validates cooldown, match phase, raycast hit, and friendly-fire.
        /// </summary>
        [Rpc(SendTo.Server)]
        public void RequestFireServerRpc(Vector3 muzzlePos, Vector3 muzzleForward)
        {
            if (!IsAlive.Value) return;
            if (Time.time < _serverNextFireTime) return;

            var mm = NetworkMatchManager.Instance;
            if (mm != null && mm.Phase.Value != MatchPhase.Active && mm.Mode.Value != MatchMode.PracticeMode)
                return;

            _serverNextFireTime = Time.time + fireCooldown;
            Vector3 dir = muzzleForward.sqrMagnitude > 0.001f ? muzzleForward.normalized : transform.forward;
            Vector3 endPoint = muzzlePos + dir * weaponRange;
            bool hitConfirmed = false;

            if (Physics.Raycast(muzzlePos, dir, out RaycastHit hit, weaponRange, ~0, QueryTriggerInteraction.Ignore))
            {
                endPoint = hit.point;
                var victim = hit.collider.GetComponentInParent<NetworkPlayerController>();
                if (victim != null && victim != this && victim.IsAlive.Value)
                {
                    bool sameTeam = victim.Team.Value == Team.Value && Team.Value != TeamId.Unassigned;
                    bool allowDamage = !sameTeam || (mm != null && mm.FriendlyFire.Value);
                    if (allowDamage)
                    {
                        hitConfirmed = true;
                        victim.ApplyServerDamage(weaponDamage, this);
                    }
                }
            }

            PlayShotEffectsClientRpc(muzzlePos, endPoint, hitConfirmed);
        }

        private void ApplyServerDamage(float amount, NetworkPlayerController attacker)
        {
            if (!IsServer || !IsAlive.Value || amount <= 0f) return;

            Health.Value = Mathf.Max(0f, Health.Value - amount);
            if (Health.Value <= 0f)
            {
                IsAlive.Value = false;
                NetworkMatchManager.Instance?.RecordEliminationServer(attacker, this);
                StartCoroutine(RespawnRoutineServer());
            }
        }

        private IEnumerator RespawnRoutineServer()
        {
            float delay = NetworkMatchManager.Instance != null ? NetworkMatchManager.Instance.RespawnDelay.Value : 5f;
            yield return new WaitForSeconds(delay);

            if (NetworkMatchManager.Instance != null && NetworkMatchManager.Instance.Phase.Value == MatchPhase.Ended)
                yield break;

            Transform sp = NetworkMatchManager.Instance != null
                ? NetworkMatchManager.Instance.GetNextSpawnPoint(Team.Value)
                : transform;

            Health.Value = MaxHealth.Value;
            IsAlive.Value = true;
            TeleportToSpawnServer(sp.position, sp.rotation);
        }

        [Rpc(SendTo.Everyone)]
        private void PlayShotEffectsClientRpc(Vector3 muzzlePos, Vector3 endPoint, bool hitPlayer)
        {
            AudioManager.Instance?.PlaySFXAtPoint("RifleShoot", muzzlePos, IsOwner ? 0.90f : 0.72f);

            if (tracerPrefab != null)
            {
                GameObject tr = ObjectPool.Instance != null
                    ? ObjectPool.Instance.Spawn(tracerPrefab, muzzlePos, Quaternion.identity)
                    : Instantiate(tracerPrefab, muzzlePos, Quaternion.identity);
                if (tr != null && tr.TryGetComponent(out PooledVFX vfx))
                    vfx.ConfigureTracer(muzzlePos, endPoint, 0.05f);
            }

            if (hitImpactPrefab != null)
            {
                if (ObjectPool.Instance != null)
                    ObjectPool.Instance.Spawn(hitImpactPrefab, endPoint, Quaternion.identity);
                else
                    Instantiate(hitImpactPrefab, endPoint, Quaternion.identity);
            }

            if (hitPlayer && IsOwner)
                AudioManager.Instance?.PlaySFX("HitMarker", 0.85f);
        }

        private void RefreshTeamVisuals()
        {
            avatarVisual?.ApplyTeamVisuals(Team.Value, DisplayName.Value.ToString(), IsOwner);
        }
    }
}
