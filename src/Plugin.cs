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
        public const string ModVersion = "0.1.1";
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
                Debug.LogError(LogPrefix + "OnEnable failed: " + e);
                Shutdown();
                return false;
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

        static void Shutdown() => JoinGate.Disable();

        internal static void Log(string text) => Debug.Log(LogPrefix + text);

        internal static void LogError(string text) => Debug.LogError(LogPrefix + text);
    }
}
