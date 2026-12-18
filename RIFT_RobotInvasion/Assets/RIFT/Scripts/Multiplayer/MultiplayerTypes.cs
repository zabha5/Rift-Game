using System;

namespace RIFT.Multiplayer
{
    public enum TeamId : byte
    {
        Unassigned = 0,
        Blue = 1, // Team A
        Red = 2   // Team B
    }

    public enum MatchMode : byte
    {
        TeamDeathmatch = 0,
        TimedTeamBattle = 1,
        PracticeMode = 2
    }

    public enum MatchPhase : byte
    {
        Lobby = 0,
        Countdown = 1,
        Active = 2,
        Paused = 3,
        Ended = 4
    }

    [Serializable]
    public class MatchConfigDto
    {
        public string matchId;
        public string status;
        public string mode;
        public string arena;
        public int durationMinutes = 5;
        public int maxPlayers = 8;
        public int teamSize = 4;
        public float playerHealth = 100f;
        public float respawnDelay = 5f;
        public int scoreLimit = 25;
        public bool friendlyFire;
        public PlayerTelemetryDto[] players;
    }

    [Serializable]
    public class PlayerTelemetryDto
    {
        public string playerId;
        public string deviceId;
        public string displayName;
        public string headsetName;
        public string team;
        public bool connected;
        public float health;
        public float maxHealth;
        public int kills;
        public int deaths;
        public int score;
    }

    [Serializable]
    public class ServerTelemetryPayload
    {
        public string matchId;
        public string status;
        public int teamAScore;
        public int teamBScore;
        public float remainingSeconds;
        public string winner;
        public PlayerTelemetryDto[] players;
    }

    [Serializable]
    public class ServerCommandEnvelope
    {
        public bool ok;
        public ServerCommandDto command;
    }

    [Serializable]
    public class ServerCommandDto
    {
        public int seq;
        public string type;
        public MatchConfigDto payload;
    }

    [Serializable]
    public class DeviceHeartbeatRequest
    {
        public string deviceId;
        public string name;
        public string ipAddress;
        public float batteryPercent;
        public string playerName;
        public bool appRunning = true;
        public bool ready = true;
    }

    [Serializable]
    public class DeviceHeartbeatResponse
    {
        public bool ok;
        public DeviceAssignmentDto assignment;
        public MatchServerEndpointDto matchServer;
        public ActiveMatchSummaryDto activeMatch;
    }

    [Serializable]
    public class DeviceAssignmentDto
    {
        public string deviceId;
        public string headsetName;
        public string playerName;
        public string team;
        public string matchId;
        public int identifyNonce;
    }

    [Serializable]
    public class MatchServerEndpointDto
    {
        public string host;
        public ushort port;
    }

    [Serializable]
    public class ActiveMatchSummaryDto
    {
        public string matchId;
        public string status;
        public string mode;
        public string arena;
        public bool shouldJoin;
    }
}
