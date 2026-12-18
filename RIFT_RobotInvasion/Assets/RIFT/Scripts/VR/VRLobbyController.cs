using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using RIFT.Audio;
using RIFT.Multiplayer;

namespace RIFT.VR
{
    /// <summary>
    /// Controls VR_Lobby.unity: keeps Quest headsets connected to the RIFT Management API,
    /// displays live headset identity / assigned team / battery / status on a World-Space VR kiosk,
    /// reacts to Operator 'Identify Headset' pings, and automatically joins the NGO Match Server
    /// and loads VR_Arena_PvP when the operator launches a match.
    /// </summary>
    public class VRLobbyController : MonoBehaviour
    {
        [Header("World-Space Lobby Display")]
        [SerializeField] private Text statusText;
        [SerializeField] private Text teamBadgeText;
        [SerializeField] private Renderer identifyBeaconRenderer;

        [Header("Arena Scene Name")]
        [SerializeField] private string vrArenaSceneName = "VR_Arena_PvP";

        private float _identifyFlashTimer;
        private bool _joiningMatch;
        private MaterialPropertyBlock _mpb;
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
        }

        private void OnEnable()
        {
            if (OperatorBridgeClient.Instance != null)
            {
                OperatorBridgeClient.Instance.OnHeartbeatReceived += HandleHeartbeat;
                OperatorBridgeClient.Instance.OnIdentifyBeaconTriggered += HandleIdentifyBeacon;
            }
        }

        private void OnDisable()
        {
            if (OperatorBridgeClient.Instance != null)
            {
                OperatorBridgeClient.Instance.OnHeartbeatReceived -= HandleHeartbeat;
                OperatorBridgeClient.Instance.OnIdentifyBeaconTriggered -= HandleIdentifyBeacon;
            }
        }

        private void Update()
        {
            if (_identifyFlashTimer > 0f && identifyBeaconRenderer != null)
            {
                _identifyFlashTimer -= Time.deltaTime;
                float pulse = Mathf.Abs(Mathf.Sin(Time.time * 12f)) * 4f;
                identifyBeaconRenderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(EmissionColorId, _identifyFlashTimer > 0f ? new Color(0.1f, 0.9f, 1f) * pulse : Color.black);
                identifyBeaconRenderer.SetPropertyBlock(_mpb);
            }
        }

        /// <summary>
        /// Called on the arcade server PC to start the authoritative NGO Match Server in VR_Arena_PvP.
        /// </summary>
        public void StartAuthoritativeMatchServer()
        {
            if (NetworkManager.Singleton == null) return;
            OperatorBridgeClient.Instance?.EnableMatchServerPolling();
            if (NetworkManager.Singleton.StartServer())
            {
                NetworkManager.Singleton.SceneManager.LoadScene(vrArenaSceneName, LoadSceneMode.Single);
            }
        }

        private void HandleIdentifyBeacon()
        {
            _identifyFlashTimer = 4.5f;
            AudioManager.Instance?.PlaySFX("WaveStart", 1.0f);
        }

        private void HandleHeartbeat(DeviceHeartbeatResponse resp)
        {
            if (resp == null || resp.assignment == null) return;

            var a = resp.assignment;
            float bat = SystemInfo.batteryLevel >= 0f ? Mathf.Round(SystemInfo.batteryLevel * 100f) : -1f;
            if (statusText != null)
            {
                statusText.text =
                    $"HEADSET:  {a.headsetName} ({a.deviceId})\n" +
                    $"PLAYER:   {a.playerName}\n" +
                    $"BATTERY:  {(bat >= 0 ? bat + "%" : "AC / PC")}\n" +
                    $"STATUS:   {(resp.activeMatch != null ? $"MATCH {resp.activeMatch.matchId} ({resp.activeMatch.status})" : "WAITING FOR OPERATOR LAUNCH")}";
            }

            if (teamBadgeText != null)
            {
                teamBadgeText.text = a.team == "Blue" ? "TEAM A — BLUE"
                    : (a.team == "Red" ? "TEAM B — RED" : "UNASSIGNED — STANDBY");
                teamBadgeText.color = a.team == "Blue" ? new Color(0.22f, 0.58f, 1f)
                    : (a.team == "Red" ? new Color(0.95f, 0.24f, 0.20f) : new Color(0.96f, 0.62f, 0.14f));
            }

            // Auto-join authoritative NGO Match Server when operator launches a match including this headset
            if (!_joiningMatch && resp.activeMatch != null && resp.activeMatch.shouldJoin && resp.matchServer != null)
            {
                JoinMatchServer(resp.matchServer.host, resp.matchServer.port);
            }
        }

        private void JoinMatchServer(string host, ushort port)
        {
            if (NetworkManager.Singleton == null) return;
            _joiningMatch = true;

            var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
            if (transport != null)
                transport.SetConnectionData(host, port);

            if (!NetworkManager.Singleton.StartClient())
                _joiningMatch = false;
        }
    }
}
