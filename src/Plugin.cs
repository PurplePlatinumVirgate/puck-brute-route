using System;
using UnityEngine;

namespace BruteRoute
{
    /// <summary>
    /// Mod entry point. <see cref="JoinGate"/> does the work.
    /// </summary>
    public class BruteRouteMod : IPuckPlugin
    {
        public const string ModId      = "pw.r.bruteRoute";
        public const string ModName    = "brute_route";
        public const string ModVersion = "0.1.2";
        public const string GameBuild  = "B1692";

        const string LogPrefix = "[" + ModName + "] ";

        public bool OnEnable()
        {
            try
            {
                // Only a client selects a route.
                if (ApplicationManager.IsDedicatedGameServer)
                {
                    Debug.Log(LogPrefix + "dedicated server, mod is inert");
                    return true;
                }

                JoinGate.Enable();
                Debug.Log(LogPrefix + "enabled v" + ModVersion + " (" + GameBuild + ")");
                return true;
            }
            catch (Exception e)
            {
                // For example a game update changed the join code. Do nothing, but report success: when
                // a server requires the mod, the game stops the join if the mod does not start.
                Debug.LogError(LogPrefix + "not active, joins are not changed: " + e);
                try { Shutdown(); } catch (Exception again) { Debug.LogError(LogPrefix + again); }
                try { ShowNotActive(); } catch (Exception again) { Debug.LogError(LogPrefix + again); }
                return true;
            }
        }

        public bool OnDisable()
        {
            try
            {
                Shutdown();
                Debug.Log(LogPrefix + "disabled");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError(LogPrefix + "OnDisable failed: " + e);
                return false;
            }
        }

        static void ShowNotActive() =>
            RouteToast.Show("Brute Route does not work with this version of the game. You join normally", ToastTone.Warning);

        static void Shutdown() => JoinGate.Disable();

        internal static void Log(string text) => Debug.Log(LogPrefix + text);

        internal static void LogError(string text) => Debug.LogError(LogPrefix + text);
    }
}
