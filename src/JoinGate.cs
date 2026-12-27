using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace BruteRoute
{
    /// <summary>
    /// Holds each join while the route tests run, then lets the game join one time from the
    /// selected port. It patches two methods of the join and nothing in the server browser, so
    /// every way to join a community server (browser, Steam link, direct connect, other mods)
    /// uses it. It never tests the server of a matchmaking match.
    /// All members run on the main thread, except <see cref="RouteTester"/>.
    /// </summary>
    internal static class JoinGate
    {
        /// <summary>One join that waits for its tests.</summary>
        sealed class PendingJoin
        {
            internal EndPoint EndPoint;
            internal object Requester;
            internal PlayerJoinTicketRequest Placeholder;
            internal readonly CancellationTokenSource Cancel = new CancellationTokenSource();
        }

        static Harmony harmony;
        static MethodInfo requestMethod;
        static FieldInfo requestField;

        static PendingJoin pending;
        static bool testsDone;              // true while this class calls the original Request
        static EndPoint selectedEndPoint;   // the next connection uses this result
        static RouteResult selected;

        // The last good port of each server, for a short time (KeepPortSeconds). A rejected join (password,
        // mods, full server) is often followed by a second one, which must keep the fast route.
        static readonly Dictionary<EndPoint, RouteResult> goodPorts = new Dictionary<EndPoint, RouteResult>();
        // The times of the port tests of each server, for the limit in RouteSettings.
        static readonly Dictionary<EndPoint, List<DateTime>> portTests = new Dictionary<EndPoint, List<DateTime>>();

        // How many times in sequence a join to this server lost its fast route.
        static readonly Dictionary<EndPoint, int> lostRoutes = new Dictionary<EndPoint, int>();
        static int connectionNumber;        // a ping check belongs to one connection only

        internal static void Enable()
        {
            RouteToast.Enable();
            Type requester = AccessTools.TypeByName("JoinTicketRequester");
            requestMethod = AccessTools.Method(requester, "Request", new[] { typeof(EndPoint) });
            requestField = AccessTools.Field(requester, "request");
            MethodInfo connect = AccessTools.Method(typeof(ConnectionManager), "ConnectClient", Type.EmptyTypes);
            if (requestMethod == null || requestField == null || requestField.FieldType != typeof(PlayerJoinTicketRequest) || connect == null)
                throw new MissingMemberException("The join code of the game changed");

            harmony = new Harmony(BruteRouteMod.ModId);
            harmony.Patch(requestMethod, prefix: new HarmonyMethod(typeof(JoinGate), nameof(RequestPrefix)));
            harmony.Patch(connect,
                prefix: new HarmonyMethod(typeof(JoinGate), nameof(ConnectPrefix)),
                finalizer: new HarmonyMethod(typeof(JoinGate), nameof(ConnectFinalizer)));
            EventManager.Subscribe<ConnectionRejected>(OnConnectionRejected);
            EventManager.Subscribe<ClientConnected>(OnClientConnected);
        }

        internal static void Disable()
        {
            EventManager.Unsubscribe<ConnectionRejected>(OnConnectionRejected);
            EventManager.Unsubscribe<ClientConnected>(OnClientConnected);
            harmony?.UnpatchSelf();
            harmony = null;
            RouteToast.Disable();

            // A join that waits must not hang: let it continue without a selected port.
            PendingJoin join = pending;
            Clear();
            // goodPorts, portTests and lostRoutes stay. When a server requires the mod, the game turns
            // it off at each disconnect and on again at the next join, from the same loaded assembly.
            connectionNumber++;
            if (join != null && StillWaits(join)) requestMethod.Invoke(join.Requester, new object[] { join.EndPoint });
        }

        // ---- The join ------------------------------------------------------------------

        static bool RequestPrefix(object __instance, EndPoint endPoint)
        {
            if (testsDone) return true;
            try
            {
                Clear();   // a new join replaces the old one
                if (ConnectionUtils.IsLineupServer(endPoint))
                {
                    // A match has a join time limit, and its server is not a community server.
                    BruteRouteMod.Log("normal join: match server");
                    return true;
                }
                if (!TryGetServer(endPoint, out IPEndPoint server)) return true;

                // The game cancels a join only while a ticket request is active. The placeholder
                // is never sent; it makes the Cancel button work during the tests.
                var join = new PendingJoin
                {
                    EndPoint = endPoint,
                    Requester = __instance,
                    Placeholder = new PlayerJoinTicketRequest { ipAddress = endPoint.ipAddress, port = endPoint.port },
                };
                requestField.SetValue(__instance, join.Placeholder);
                pending = join;

                // The router can forget an idle port. After KeepPortSeconds, do a complete test.
                if (goodPorts.TryGetValue(endPoint, out RouteResult earlier)
                    && DateTime.UtcNow - earlier.TestedAt > TimeSpan.FromSeconds(RouteSettings.KeepPortSeconds)) earlier = null;
                int maxPorts = PortsLeft(endPoint);
                CancellationToken cancel = join.Cancel.Token;
                Task.Run(() =>
                {
                    RouteResult result;
                    try { result = SelectRoute(server, earlier, maxPorts, cancel); }
                    catch (Exception e) { result = new RouteResult { Note = "tests failed: " + e.Message }; }
                    MainThreadDispatcher.Enqueue(() => FinishTests(join, result));
                });
                return false;
            }
            catch (Exception e)
            {
                BruteRouteMod.LogError("join without tests: " + e);
                Clear();
                return true;
            }
        }

        static RouteResult SelectRoute(IPEndPoint server, RouteResult earlier, int maxPorts, CancellationToken cancel)
        {
            if (maxPorts <= 0) return new RouteResult { Note = "too many port tests in a short time" };
            if (earlier == null) return RouteTester.Run(server, Math.Min(maxPorts, RouteSettings.MaxUdpPorts), cancel);

            double? ms = RouteTester.TestPort(server, earlier.Port, earlier.GoodMs, false, cancel, out int port);
            var known = new RouteResult { Bands = earlier.Bands, PortTests = 1, Port = port, PortMs = ms ?? 0, FirstPortMs = earlier.FirstPortMs, Reused = true, TestedAt = earlier.TestedAt };
            if (ms != null) known.Tested.Add(ms.Value);
            if (ms <= earlier.GoodMs) return known;

            // The known port is slow or silent now. Test again, and keep the better result.
            RouteResult fresh = RouteTester.Run(server, Math.Min(maxPorts - 1, RouteSettings.MaxUdpPorts), cancel);
            bool keepKnown = ms != null && (fresh.Port == 0 || (!fresh.IsGood && fresh.PortMs > ms));
            RouteResult better = keepKnown ? known : fresh;
            better.PortTests = fresh.PortTests + 1;
            return better;
        }

        static int PortsLeft(EndPoint server)
        {
            if (!portTests.TryGetValue(server, out List<DateTime> times)) return RouteSettings.MaxPortsInWindow;
            DateTime start = DateTime.UtcNow.AddMilliseconds(-RouteSettings.WindowMs);
            times.RemoveAll(t => t < start);
            return RouteSettings.MaxPortsInWindow - times.Count;
        }

        static void CountPorts(EndPoint server, int count)
        {
            if (!portTests.TryGetValue(server, out List<DateTime> times)) portTests[server] = times = new List<DateTime>();
            for (int i = 0; i < count; i++) times.Add(DateTime.UtcNow);
        }

        static void FinishTests(PendingJoin join, RouteResult result)
        {
            CountPorts(join.EndPoint, result.PortTests);   // also after a cancel
            if (pending != join) return;   // a newer join replaced it, or the player cancelled
            pending = null;
            join.Cancel.Dispose();
            if (!StillWaits(join)) return;

            try
            {
                if (result.Bands != null && result.IsGood) goodPorts[join.EndPoint] = result;
                else goodPorts.Remove(join.EndPoint);
                selectedEndPoint = join.EndPoint;
                selected = result;
                BruteRouteMod.Log(Describe(result));
            }
            finally
            {
                testsDone = true;
                try { requestMethod.Invoke(join.Requester, new object[] { join.EndPoint }); }
                finally { testsDone = false; }
            }
        }

        /// <summary>Cancel removes the placeholder, and a new join replaces it.</summary>
        static bool StillWaits(PendingJoin join) => ReferenceEquals(requestField.GetValue(join.Requester), join.Placeholder);

        // The bind port is set only during this one call, so a later join, a host and the
        // practice mode are not affected.
        static void ConnectPrefix(ConnectionManager __instance, out ushort? __state)
        {
            __state = null;
            try
            {
                if (selected == null || selected.Port == 0) return;
                if (GlobalStateManager.ConnectionState.Connection.EndPoint != selectedEndPoint) return;
                if (!CanBind(selected.Port))
                {
                    BruteRouteMod.Log("port " + selected.Port + " is in use, normal join");
                    selected = null;
                    return;
                }
                __state = SetBindPort(__instance.UnityTransport, (ushort)selected.Port);
            }
            catch (Exception e) { BruteRouteMod.LogError("normal join: " + e); }
        }

        static void ConnectFinalizer(ConnectionManager __instance, ushort? __state)
        {
            if (__state != null) SetBindPort(__instance.UnityTransport, __state.Value);
        }

        /// <summary>Returns the value before the change.</summary>
        static ushort SetBindPort(UnityTransport transport, ushort port)
        {
            var data = transport.ConnectionData;   // a struct: copy, change, assign
            ushort before = data.ClientBindPort;
            data.ClientBindPort = port;
            transport.ConnectionData = data;
            return before;
        }

        static bool CanBind(int port)
        {
            try
            {
                using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                    s.Bind(new IPEndPoint(IPAddress.Any, port));
                return true;
            }
            catch (SocketException) { return false; }
        }

        static bool TryGetServer(EndPoint endPoint, out IPEndPoint server)
        {
            server = null;
            if (!IPAddress.TryParse(endPoint.ipAddress, out IPAddress ip) || ip.AddressFamily != AddressFamily.InterNetwork) return false;
            server = new IPEndPoint(ip, endPoint.port);
            return true;
        }

        static void Clear()
        {
            pending?.Cancel.Cancel();
            pending = null;
            selected = null;
            selectedEndPoint = null;
        }

        // ---- The report ----------------------------------------------------------------

        static void OnConnectionRejected(ConnectionRejected message)
        {
            // Also raised by the Cancel button. A join that still waits belongs to a newer request.
            if (pending != null && !StillWaits(pending)) Clear();
        }

        static void OnClientConnected(ClientConnected message)
        {
            int connection = ++connectionNumber;
            RouteResult result = selected;
            selected = null;
            if (result == null || NetworkManager.Singleton.IsServer) return;

            // A toast on each join: without one, players think that the mod is broken.
            RouteToast.Show(Report(result), result.OneBand || result.IsSmall && result.Port != 0 ? ToastTone.Info
                : result.IsGood ? ToastTone.Success : ToastTone.Warning);
            EndPoint server = selectedEndPoint;
            Later(RouteSettings.RealPingDelayMs, () => CheckRealPing(connection, server, result, false));
        }

        static void Later(int ms, Action action) => Task.Delay(ms).ContinueWith(_ => MainThreadDispatcher.Enqueue(action));

        /// <summary>
        /// Compares the ping in the game with the port test. A router that changes the public port
        /// gives the join a different route than the test. Then the first toast was wrong.
        /// </summary>
        static void CheckRealPing(int connection, EndPoint server, RouteResult result, bool again)
        {
            NetworkManager network = NetworkManager.Singleton;
            if (connection != connectionNumber || network == null || !network.IsConnectedClient || network.IsServer) return;

            // The ping of the scoreboard, which the server measures. The value of the client transport
            // can stay at a high value from the level load, because the client rarely updates it.
            Player player = PlayerRegistry.LocalPlayer;
            ulong ping = player != null ? player.Ping : 0;
            if (ping == 0) { BruteRouteMod.Log("no ping in the game yet"); return; }
            BruteRouteMod.Log("ping in the game: " + ping + " ms" + (result.Port != 0 ? ", port test: " + Ms(result.PortMs) + " ms" : ""));
            if (!result.IsLost(ping))
            {
                if (result.IsGood) lostRoutes.Remove(server);
                return;
            }
            if (!again)
            {
                Later(RouteSettings.RealPingAgainMs, () => CheckRealPing(connection, server, result, true));
                return;
            }

            goodPorts.Remove(server);   // the next join must do a complete test
            lostRoutes.TryGetValue(server, out int before);
            lostRoutes[server] = before + 1;
            string text = LostReport(ping, result, before + 1);
            BruteRouteMod.Log(text);
            RouteToast.Show(text, ToastTone.Warning);
        }

        static string LostReport(double ping, RouteResult r, int times) => times == 1
            ? "Fast route lost: ping is " + Ms(ping) + " ms, expected about " + Ms(r.PortMs) + " ms. Rejoin to try again"
            : "Your router may change the route. Brute Route cannot help on this network";

        static string Report(RouteResult r)
        {
            if (r.SameMs > 0) return "Brute Route: all routes are about " + Ms(r.SameMs) + " ms, nothing to improve";
            if (r.OneBand) return "Brute Route: no clear difference between the routes, normal join";
            if (r.Port == 0) return "Brute Route: could not test the routes, normal join";
            string text = "Routes: " + Ms(r.Bands.Fast) + " / " + Ms(r.Bands.Slow) + " ms. ";
            if (r.IsSmall) return text + "Small difference, joined at " + Ms(r.PortMs) + " ms";
            if (!r.IsGood) return text + "No fast route found, joined at " + Ms(r.PortMs) + " ms";
            text += "Joined at " + Ms(r.PortMs) + " ms, ";
            return text + (r.FirstWasSlow ? "saved " + Ms(r.SavedMs) + " ms" : "first route was already fast");
        }

        static string Describe(RouteResult r)
        {
            if (r.Port == 0) return "normal join: " + (r.Note.Length > 0 ? r.Note : "no port answered");
            string ports = string.Join(", ", r.Tested.Select(Ms).ToArray());
            return "routes " + Ms(r.Bands.Fast) + " / " + Ms(r.Bands.Slow) + " ms, "
                + (r.Reused ? "used the earlier port again (" : "tested " + r.Tested.Count + " ports (") + ports + "), join from port " + r.Port
                + (!r.IsGood ? ", no fast route found" : r.FirstWasSlow ? ", saved " + Ms(r.SavedMs) + " ms" : ", first port was fast")
                + (r.IsSmall ? ", small difference" : "") + (r.Note.Length > 0 ? ", " + r.Note : "");
        }

        static string Ms(double ms) => Math.Round(ms).ToString("0");
    }
}
