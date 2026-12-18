using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace RIFT.Multiplayer
{
    /// <summary>
    /// LAN HTTP bridge between Unity (Quest VR Clients & Authoritative NGO Match Server) and the external
    /// RIFT Management API (RIFT_OperatorServer). Never stores or exposes private operator credentials.
    /// </summary>
    public class OperatorBridgeClient : MonoBehaviour
    {
        public static OperatorBridgeClient Instance { get; private set; }

        [Header("Management API Endpoint (LAN Arcade Server)")]
        [SerializeField] private string apiBaseUrl = "http://127.0.0.1:8080";
        [SerializeField] private float heartbeatIntervalSeconds = 2.5f;
        [SerializeField] private float serverCommandPollSeconds = 1.0f;

        [Header("Local Device Identity")]
        [SerializeField] private string headsetDisplayName = "Quest3S-Unit";
        [SerializeField] private bool isMatchServerMode;

        private string _deviceId;
        private int _lastIdentifyNonce;
        private int _lastCommandSeq;
        private bool _isReady = true;

        public string ApiBaseUrl => apiBaseUrl;
        public string DeviceId => _deviceId;
        public DeviceAssignmentDto LatestAssignment { get; private set; }
        public MatchServerEndpointDto LatestMatchServer { get; private set; }
        public ActiveMatchSummaryDto LatestActiveMatch { get; private set; }
        public bool IsConnectedToApi { get; private set; }

        public event Action<DeviceHeartbeatResponse> OnHeartbeatReceived;
        public event Action OnIdentifyBeaconTriggered;
        public event Action<ServerCommandDto> OnServerCommandReceived;

        private const string ApiUrlPrefKey = "RIFT_OperatorApiUrl";

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            string savedUrl = PlayerPrefs.GetString(ApiUrlPrefKey, "");
            if (!string.IsNullOrEmpty(savedUrl)) apiBaseUrl = savedUrl;

            string rawId = SystemInfo.deviceUniqueIdentifier;
            _deviceId = string.IsNullOrEmpty(rawId) || rawId == SystemInfo.unsupportedIdentifier
                ? $"DEV-{Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant()}"
                : rawId.Substring(0, Mathf.Min(12, rawId.Length)).ToUpperInvariant();
        }

        private void Start()
        {
            if (isMatchServerMode)
                StartCoroutine(PollServerCommandsLoop());
            else
                StartCoroutine(DeviceHeartbeatLoop());
        }

        public void SetApiBaseUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return;
            apiBaseUrl = url.TrimEnd('/');
            PlayerPrefs.SetString(ApiUrlPrefKey, apiBaseUrl);
            PlayerPrefs.Save();
        }

        public void SetReady(bool ready) => _isReady = ready;

        public void EnableMatchServerPolling()
        {
            if (isMatchServerMode) return;
            isMatchServerMode = true;
            StartCoroutine(PollServerCommandsLoop());
        }

        public void PushMatchTelemetry(ServerTelemetryPayload payload)
        {
            StartCoroutine(PostJsonRoutine($"{apiBaseUrl}/api/server/telemetry", JsonUtility.ToJson(payload)));
        }

        public void PostFinalMatchResult(ServerTelemetryPayload payload)
        {
            StartCoroutine(PostJsonRoutine($"{apiBaseUrl}/api/server/match-result", JsonUtility.ToJson(payload)));
        }

        private IEnumerator DeviceHeartbeatLoop()
        {
            var wait = new WaitForSeconds(Mathf.Max(1f, heartbeatIntervalSeconds));
            while (enabled)
            {
                float battery = SystemInfo.batteryLevel >= 0f ? SystemInfo.batteryLevel * 100f : -1f;
                var req = new DeviceHeartbeatRequest
                {
                    deviceId = _deviceId,
                    name = string.IsNullOrEmpty(headsetDisplayName) ? SystemInfo.deviceName : headsetDisplayName,
                    batteryPercent = battery,
                    playerName = LatestAssignment != null && !string.IsNullOrEmpty(LatestAssignment.playerName)
                        ? LatestAssignment.playerName
                        : $"Soldier_{_deviceId.Substring(Mathf.Max(0, _deviceId.Length - 4))}",
                    appRunning = true,
                    ready = _isReady
                };

                yield return PostJsonRoutine($"{apiBaseUrl}/api/device/heartbeat", JsonUtility.ToJson(req), responseText =>
                {
                    IsConnectedToApi = true;
                    var parsed = JsonUtility.FromJson<DeviceHeartbeatResponse>(responseText);
                    if (parsed != null && parsed.ok)
                    {
                        LatestAssignment = parsed.assignment;
                        LatestMatchServer = parsed.matchServer;
                        LatestActiveMatch = parsed.activeMatch;

                        if (parsed.assignment != null && parsed.assignment.identifyNonce > _lastIdentifyNonce)
                        {
                            _lastIdentifyNonce = parsed.assignment.identifyNonce;
                            OnIdentifyBeaconTriggered?.Invoke();
                        }
                        OnHeartbeatReceived?.Invoke(parsed);
                    }
                }, () => IsConnectedToApi = false);

                yield return wait;
            }
        }

        private IEnumerator PollServerCommandsLoop()
        {
            var wait = new WaitForSeconds(Mathf.Max(0.4f, serverCommandPollSeconds));
            while (enabled)
            {
                using (UnityWebRequest req = UnityWebRequest.Get($"{apiBaseUrl}/api/server/command?since={_lastCommandSeq}"))
                {
                    req.timeout = 4;
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        IsConnectedToApi = true;
                        var env = JsonUtility.FromJson<ServerCommandEnvelope>(req.downloadHandler.text);
                        if (env != null && env.ok && env.command != null && env.command.seq > _lastCommandSeq)
                        {
                            _lastCommandSeq = env.command.seq;
                            OnServerCommandReceived?.Invoke(env.command);
                        }
                    }
                    else
                    {
                        IsConnectedToApi = false;
                    }
                }
                yield return wait;
            }
        }

        private static IEnumerator PostJsonRoutine(string url, string jsonBody, Action<string> onSuccess = null, Action onError = null)
        {
            byte[] bodyRaw = Encoding.UTF8.GetBytes(jsonBody);
            using (var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST))
            {
                req.uploadHandler = new UploadHandlerRaw(bodyRaw);
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.timeout = 4;
                yield return req.SendWebRequest();

                if (req.result == UnityWebRequest.Result.Success)
                    onSuccess?.Invoke(req.downloadHandler.text);
                else
                    onError?.Invoke();
            }
        }
    }
}
