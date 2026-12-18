using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace RIFT.Multiplayer
{
    /// <summary>
    /// 100% Server-Authoritative Multiplayer Match Manager built on Unity Netcode for GameObjects (NGO).
    /// Controls Match ID, Team A (Blue) vs Team B (Red) scoring, synchronized timer, all 3 modes
    /// (Team Deathmatch, Timed Team Battle, Practice Mode), protected team spawn points, disconnect/reconnect
    /// stat persistence, and real-time telemetry streaming to the RIFT Operator Dashboard.
    /// </summary>
    public class NetworkMatchManager : NetworkBehaviour
    {
        public static NetworkMatchManager Instance { get; private set; }

        [Header("Protected Team Spawn Points")]
        [SerializeField] private Transform[] teamASpawnPoints; // Blue
        [SerializeField] private Transform[] teamBSpawnPoints; // Red

        [Header("Telemetry")]
        [SerializeField] private float telemetryPushInterval = 0.5f;

        // Server-authoritative synchronized state
        public readonly NetworkVariable<FixedString64Bytes> MatchId = new NetworkVariable<FixedString64Bytes>(default);
        public readonly NetworkVariable<MatchPhase> Phase = new NetworkVariable<MatchPhase>(MatchPhase.Lobby);
        public readonly NetworkVariable<MatchMode> Mode = new NetworkVariable<MatchMode>(MatchMode.TimedTeamBattle);
        public readonly NetworkVariable<int> TeamAScore = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> TeamBScore = new NetworkVariable<int>(0);
        public readonly NetworkVariable<float> RemainingTime = new NetworkVariable<float>(300f);
        public readonly NetworkVariable<float> CountdownTime = new NetworkVariable<float>(0f);
        public readonly NetworkVariable<TeamId> WinningTeam = new NetworkVariable<TeamId>(TeamId.Unassigned);

        // Configurable match rules synchronized to clients for UI
        public readonly NetworkVariable<float> PlayerMaxHealth = new NetworkVariable<float>(100f);
        public readonly NetworkVariable<float> RespawnDelay = new NetworkVariable<float>(5f);
        public readonly NetworkVariable<int> ScoreLimit = new NetworkVariable<int>(25);
        public readonly NetworkVariable<bool> FriendlyFire = new NetworkVariable<bool>(false);

        private readonly List<NetworkPlayerController> _connectedPlayers = new List<NetworkPlayerController>();
        private readonly Dictionary<string, PlayerTelemetryDto> _persistentStatsByDevice = new Dictionary<string, PlayerTelemetryDto>();
        private readonly Dictionary<string, TeamId> _operatorAssignedTeams = new Dictionary<string, TeamId>();

        private int _nextBlueSpawnIdx;
        private int _nextRedSpawnIdx;
        private float _telemetryTimer;

        public event Action OnMatchStateUpdated;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        public override void OnNetworkSpawn()
        {
            Phase.OnValueChanged += (_, __) => OnMatchStateUpdated?.Invoke();
            TeamAScore.OnValueChanged += (_, __) => OnMatchStateUpdated?.Invoke();
            TeamBScore.OnValueChanged += (_, __) => OnMatchStateUpdated?.Invoke();
            RemainingTime.OnValueChanged += (_, __) => OnMatchStateUpdated?.Invoke();
            WinningTeam.OnValueChanged += (_, __) => OnMatchStateUpdated?.Invoke();

            if (IsServer)
            {
                if (OperatorBridgeClient.Instance != null)
                {
                    OperatorBridgeClient.Instance.EnableMatchServerPolling();
                    OperatorBridgeClient.Instance.OnServerCommandReceived += HandleOperatorCommand;
                }
            }
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer && OperatorBridgeClient.Instance != null)
                OperatorBridgeClient.Instance.OnServerCommandReceived -= HandleOperatorCommand;
        }

        private void Update()
        {
            if (!IsServer) return;

            float dt = Time.deltaTime;
            if (Phase.Value == MatchPhase.Countdown)
            {
                CountdownTime.Value = Mathf.Max(0f, CountdownTime.Value - dt);
                if (CountdownTime.Value <= 0f)
                {
                    Phase.Value = MatchPhase.Active;
                }
            }
            else if (Phase.Value == MatchPhase.Active)
            {
                if (Mode.Value == MatchMode.TimedTeamBattle || Mode.Value == MatchMode.TeamDeathmatch)
                {
                    RemainingTime.Value = Mathf.Max(0f, RemainingTime.Value - dt);
                    if (RemainingTime.Value <= 0f)
                    {
                        EndMatchServer();
                    }
                }
            }

            _telemetryTimer += dt;
            if (_telemetryTimer >= telemetryPushInterval)
            {
                _telemetryTimer = 0f;
                PushTelemetryToOperator();
            }
        }

        public void RegisterPlayerServer(NetworkPlayerController player)
        {
            if (!IsServer || player == null) return;
            if (!_connectedPlayers.Contains(player))
                _connectedPlayers.Add(player);

            string devId = player.DeviceId.Value.ToString();
            TeamId assignedTeam = ResolveTeamForDevice(devId);
            player.AssignTeamAndStatsServer(assignedTeam, PlayerMaxHealth.Value, GetOrCreateStats(devId, player.DisplayName.Value.ToString(), assignedTeam));

            Transform sp = GetNextSpawnPoint(assignedTeam);
            if (sp != null)
                player.TeleportToSpawnServer(sp.position, sp.rotation);
        }

        public void UnregisterPlayerServer(NetworkPlayerController player)
        {
            if (!IsServer || player == null) return;
            string devId = player.DeviceId.Value.ToString();
            if (_persistentStatsByDevice.TryGetValue(devId, out var stats))
            {
                stats.connected = false;
                stats.kills = player.Kills.Value;
                stats.deaths = player.Deaths.Value;
                stats.score = player.Score.Value;
            }
            _connectedPlayers.Remove(player);
        }

        public void RecordEliminationServer(NetworkPlayerController killer, NetworkPlayerController victim)
        {
            if (!IsServer || Phase.Value != MatchPhase.Active || victim == null) return;

            victim.Deaths.Value++;

            if (killer != null && killer != victim && killer.Team.Value != victim.Team.Value)
            {
                killer.Kills.Value++;
                killer.Score.Value += 100;

                if (killer.Team.Value == TeamId.Blue) TeamAScore.Value++;
                else if (killer.Team.Value == TeamId.Red) TeamBScore.Value++;

                if (Mode.Value == MatchMode.TeamDeathmatch &&
                    (TeamAScore.Value >= ScoreLimit.Value || TeamBScore.Value >= ScoreLimit.Value))
                {
                    EndMatchServer();
                }
            }
        }

        public Transform GetNextSpawnPoint(TeamId team)
        {
            Transform[] pool = team == TeamId.Red ? teamBSpawnPoints : teamASpawnPoints;
            if (pool == null || pool.Length == 0) return transform;

            if (team == TeamId.Red)
            {
                Transform t = pool[_nextRedSpawnIdx % pool.Length];
                _nextRedSpawnIdx++;
                return t;
            }
            else
            {
                Transform t = pool[_nextBlueSpawnIdx % pool.Length];
                _nextBlueSpawnIdx++;
                return t;
            }
        }

        public void LaunchMatchFromConfigServer(MatchConfigDto cfg)
        {
            if (!IsServer || cfg == null) return;

            _persistentStatsByDevice.Clear();
            _operatorAssignedTeams.Clear();

            MatchId.Value = new FixedString64Bytes(string.IsNullOrEmpty(cfg.matchId) ? "LOCAL-MATCH" : cfg.matchId);
            Mode.Value = cfg.mode switch
            {
                "TeamDeathmatch" => MatchMode.TeamDeathmatch,
                "PracticeMode" => MatchMode.PracticeMode,
                _ => MatchMode.TimedTeamBattle
            };
            PlayerMaxHealth.Value = Mathf.Clamp(cfg.playerHealth, 25f, 500f);
            RespawnDelay.Value = Mathf.Clamp(cfg.respawnDelay, 1f, 30f);
            ScoreLimit.Value = Mathf.Clamp(cfg.scoreLimit, 1, 200);
            FriendlyFire.Value = cfg.friendlyFire;

            TeamAScore.Value = 0;
            TeamBScore.Value = 0;
            RemainingTime.Value = Mathf.Max(60f, cfg.durationMinutes * 60f);
            CountdownTime.Value = 5f;
            WinningTeam.Value = TeamId.Unassigned;

            if (cfg.players != null)
            {
                foreach (var p in cfg.players)
                {
                    TeamId tid = p.team == "Red" ? TeamId.Red : TeamId.Blue;
                    _operatorAssignedTeams[p.deviceId] = tid;
                    _persistentStatsByDevice[p.deviceId] = p;
                }
            }

            // Re-seat all already-connected players onto their operator-assigned teams & protected spawns
            for (int i = 0; i < _connectedPlayers.Count; i++)
            {
                var p = _connectedPlayers[i];
                if (p == null) continue;
                string devId = p.DeviceId.Value.ToString();
                TeamId tid = ResolveTeamForDevice(devId);
                p.ResetForNewMatchServer(tid, PlayerMaxHealth.Value);
                Transform sp = GetNextSpawnPoint(tid);
                if (sp != null) p.TeleportToSpawnServer(sp.position, sp.rotation);
            }

            Phase.Value = MatchPhase.Countdown;
            PushTelemetryToOperator();
        }

        public void PauseMatchServer()
        {
            if (!IsServer) return;
            if (Phase.Value == MatchPhase.Active || Phase.Value == MatchPhase.Countdown)
                Phase.Value = MatchPhase.Paused;
        }

        public void ResumeMatchServer()
        {
            if (!IsServer) return;
            if (Phase.Value == MatchPhase.Paused)
                Phase.Value = MatchPhase.Active;
        }

        public void EndMatchServer()
        {
            if (!IsServer || Phase.Value == MatchPhase.Ended) return;

            Phase.Value = MatchPhase.Ended;
            WinningTeam.Value = TeamAScore.Value > TeamBScore.Value ? TeamId.Blue
                : (TeamBScore.Value > TeamAScore.Value ? TeamId.Red : TeamId.Unassigned);

            OperatorBridgeClient.Instance?.PostFinalMatchResult(BuildTelemetryPayload());
        }

        public void ResetMatchServer()
        {
            if (!IsServer) return;
            Phase.Value = MatchPhase.Lobby;
            TeamAScore.Value = 0;
            TeamBScore.Value = 0;
            RemainingTime.Value = 300f;
            WinningTeam.Value = TeamId.Unassigned;
            PushTelemetryToOperator();
        }

        private void HandleOperatorCommand(ServerCommandDto cmd)
        {
            if (!IsServer || cmd == null) return;
            switch (cmd.type)
            {
                case "LAUNCH_MATCH": LaunchMatchFromConfigServer(cmd.payload); break;
                case "PAUSE_MATCH": PauseMatchServer(); break;
                case "RESUME_MATCH": ResumeMatchServer(); break;
                case "END_MATCH": EndMatchServer(); break;
                case "CANCEL_MATCH":
                case "RESET_MATCH": ResetMatchServer(); break;
            }
        }

        private TeamId ResolveTeamForDevice(string deviceId)
        {
            if (!string.IsNullOrEmpty(deviceId) && _operatorAssignedTeams.TryGetValue(deviceId, out TeamId assigned))
                return assigned;

            // Auto-balance fallback if a headset joins without pre-assignment
            int blueCount = 0, redCount = 0;
            for (int i = 0; i < _connectedPlayers.Count; i++)
            {
                if (_connectedPlayers[i].Team.Value == TeamId.Blue) blueCount++;
                else if (_connectedPlayers[i].Team.Value == TeamId.Red) redCount++;
            }
            return blueCount <= redCount ? TeamId.Blue : TeamId.Red;
        }

        private PlayerTelemetryDto GetOrCreateStats(string devId, string displayName, TeamId team)
        {
            if (_persistentStatsByDevice.TryGetValue(devId, out var existing))
            {
                existing.connected = true;
                existing.team = team.ToString();
                return existing;
            }
            var dto = new PlayerTelemetryDto
            {
                playerId = devId,
                deviceId = devId,
                displayName = displayName,
                headsetName = displayName,
                team = team.ToString(),
                connected = true,
                health = PlayerMaxHealth.Value,
                maxHealth = PlayerMaxHealth.Value
            };
            _persistentStatsByDevice[devId] = dto;
            return dto;
        }

        private void PushTelemetryToOperator()
        {
            if (OperatorBridgeClient.Instance == null || string.IsNullOrEmpty(MatchId.Value.ToString())) return;
            OperatorBridgeClient.Instance.PushMatchTelemetry(BuildTelemetryPayload());
        }

        private ServerTelemetryPayload BuildTelemetryPayload()
        {
            var list = new List<PlayerTelemetryDto>(_connectedPlayers.Count);
            for (int i = 0; i < _connectedPlayers.Count; i++)
            {
                var p = _connectedPlayers[i];
                if (p == null) continue;
                list.Add(new PlayerTelemetryDto
                {
                    playerId = p.DeviceId.Value.ToString(),
                    deviceId = p.DeviceId.Value.ToString(),
                    displayName = p.DisplayName.Value.ToString(),
                    headsetName = p.DisplayName.Value.ToString(),
                    team = p.Team.Value.ToString(),
                    connected = true,
                    health = p.Health.Value,
                    maxHealth = p.MaxHealth.Value,
                    kills = p.Kills.Value,
                    deaths = p.Deaths.Value,
                    score = p.Score.Value
                });
            }

            string statusStr = Phase.Value switch
            {
                MatchPhase.Countdown => "COUNTDOWN",
                MatchPhase.Active => "ACTIVE",
                MatchPhase.Paused => "PAUSED",
                MatchPhase.Ended => "ENDED",
                _ => "IDLE"
            };

            string winStr = WinningTeam.Value == TeamId.Blue ? "Team A (Blue)"
                : (WinningTeam.Value == TeamId.Red ? "Team B (Red)" : (Phase.Value == MatchPhase.Ended ? "Draw" : "None"));

            return new ServerTelemetryPayload
            {
                matchId = MatchId.Value.ToString(),
                status = statusStr,
                teamAScore = TeamAScore.Value,
                teamBScore = TeamBScore.Value,
                remainingSeconds = RemainingTime.Value,
                winner = winStr,
                players = list.ToArray()
            };
        }
    }
}
