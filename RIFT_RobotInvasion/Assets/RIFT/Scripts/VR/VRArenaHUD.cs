using UnityEngine;
using UnityEngine.UI;
using RIFT.Multiplayer;

namespace RIFT.VR
{
    /// <summary>
    /// Diegetic World-Space Arena Scoreboard displayed inside VR_Arena_PvP showing live Team A (Blue)
    /// vs Team B (Red) scores, synchronized match timer, and match state / winner.
    /// </summary>
    public class VRArenaHUD : MonoBehaviour
    {
        [SerializeField] private Text blueScoreText;
        [SerializeField] private Text redScoreText;
        [SerializeField] private Text timerText;
        [SerializeField] private Text statusText;

        private void Update()
        {
            var mm = NetworkMatchManager.Instance;
            if (mm == null) return;

            if (blueScoreText != null) blueScoreText.text = mm.TeamAScore.Value.ToString("00");
            if (redScoreText != null) redScoreText.text = mm.TeamBScore.Value.ToString("00");

            float sec = mm.Phase.Value == MatchPhase.Countdown ? mm.CountdownTime.Value : mm.RemainingTime.Value;
            int mins = Mathf.FloorToInt(sec / 60f);
            int rem = Mathf.FloorToInt(sec % 60f);
            if (timerText != null) timerText.text = $"{mins:00}:{rem:00}";

            if (statusText != null)
            {
                statusText.text = mm.Phase.Value switch
                {
                    MatchPhase.Countdown => "MATCH STARTING...",
                    MatchPhase.Active => mm.Mode.Value.ToString().ToUpperInvariant(),
                    MatchPhase.Paused => "PAUSED BY OPERATOR",
                    MatchPhase.Ended => mm.WinningTeam.Value == TeamId.Blue ? "TEAM A (BLUE) WINS"
                        : (mm.WinningTeam.Value == TeamId.Red ? "TEAM B (RED) WINS" : "MATCH DRAW"),
                    _ => "STANDBY — OPERATOR CONTROL"
                };
            }
        }
    }
}
