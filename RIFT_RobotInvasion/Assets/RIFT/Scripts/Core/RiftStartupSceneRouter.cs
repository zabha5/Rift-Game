using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RIFT.Core
{
    /// <summary>
    /// Allows the standalone Windows executable (RIFT_RobotInvasion.exe) to open any included scene
    /// directly via command-line arguments from the Operator Dashboard, e.g.:
    ///   RIFT_RobotInvasion.exe --scene VR_Lobby
    ///   RIFT_RobotInvasion.exe --scene VR_Arena_PvP
    /// Defaults to Arena_Main (PC Single-Player) when launched with no --scene flag.
    /// </summary>
    public static class RiftStartupSceneRouter
    {
        private static bool _routed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RouteFromCommandLine()
        {
            if (_routed) return;
            _routed = true;

            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "--scene", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(args[i], "-scene", StringComparison.OrdinalIgnoreCase))
                {
                    string target = args[i + 1].Trim();
                    if (!string.IsNullOrEmpty(target) &&
                        !string.Equals(SceneManager.GetActiveScene().name, target, StringComparison.OrdinalIgnoreCase) &&
                        Application.CanStreamedLevelBeLoaded(target))
                    {
                        Debug.Log($"[RIFT Router] Launching requested scene: {target}");
                        SceneManager.LoadScene(target, LoadSceneMode.Single);
                    }
                    return;
                }
            }
        }
    }
}
