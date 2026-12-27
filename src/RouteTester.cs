using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace BruteRoute
{
    /// <summary>The port for one server, and the numbers for the report.</summary>
    internal sealed class RouteResult
    {
        internal RouteBands Bands;                       // null: one band or no result
        internal bool OneBand;                           // the check worked, but it found no two bands
        internal double SameMs;                          // the time of all routes when they are equal, or 0
        internal readonly List<double> Tested = new List<double>(); // best time of each tested port
        internal int PortTests;
        internal int Port;                               // 0: join normally
        internal double PortMs;
        internal double FirstPortMs;                     // a random port, like a normal join
        internal bool Reused;                            // the port comes from an earlier join
        internal DateTime TestedAt = DateTime.UtcNow;    // the complete test, not the later check of its port
        internal string Note = "";

        internal double GoodMs => Bands.GoodMs;
        internal bool IsGood => Port != 0 && PortMs <= GoodMs;
        internal bool FirstWasSlow => FirstPortMs > GoodMs;

        /// <summary>The bands are close. The port is still selected, but the report promises nothing.</summary>
        internal bool IsSmall => Bands != null && Bands.Slow - Bands.Fast < RouteSettings.SmallSpreadMs;

        /// <summary>The join did not keep the fast route that the port test measured. Not for a small difference.</summary>
        internal bool IsLost(double realPingMs) => IsGood && !IsSmall && realPingMs >= PortMs + RouteSettings.LostMarginMs;

        /// <summary>
        /// Slow band minus the selected port, from the rounded values that the player sees, so the
        /// numbers of the report agree. 0 when a normal join would also be fast.
        /// </summary>
        internal double SavedMs => IsGood && FirstWasSlow ? Math.Max(0, Math.Round(Bands.Slow) - Math.Round(PortMs)) : 0;
    }

    /// <summary>
    /// Measures the routes to one server. No Unity or game code: it runs off the main thread.
    /// The packet format is in docs/spec.md, "Handshake format".
    /// </summary>
    internal static class RouteTester
    {
        static readonly byte[] Magic = { 0x55, 0x54, 0x50, 0x01 };
        static readonly byte[] PreviewRequest = Encoding.UTF8.GetBytes("{\"type\":0}");
        const byte Request = 1, Accept = 2, Disconnect = 2;

        /// <summary>TCP check, then port tests only when there are two bands.</summary>
        internal static RouteResult Run(IPEndPoint server, int maxPorts, CancellationToken cancel)
        {
            var clock = Stopwatch.StartNew();
            List<double> times = TcpCheck(server, cancel);
            for (int i = 0; i < RouteSettings.MaxRechecks && RouteBands.IsUnclear(times); i++)
            {
                // The slow route is a full link. Its delay goes down for short moments, and then
                // the bands touch. Look again.
                if (cancel.WaitHandle.WaitOne(RouteSettings.RecheckDelayMs)) break;
                List<double> again = TcpCheck(server, cancel);
                if (RouteBands.Find(again) != null) times = again; else times.AddRange(again);
            }
            return SelectPort(server, times, maxPorts, clock, cancel);
        }

        /// <summary>Tests ports one at a time, and stops at the first good one.</summary>
        internal static RouteResult SelectPort(IPEndPoint server, List<double> times, int maxPorts, Stopwatch clock, CancellationToken cancel)
        {
            var result = new RouteResult();
            if (times.Count < RouteSettings.MinTcpResults)
            {
                result.Note = "only " + times.Count + " TCP results";
                return result;
            }
            result.Bands = RouteBands.Find(times);
            if (result.Bands == null)
            {
                result.OneBand = true;
                result.SameMs = RouteBands.SameMs(times);
                result.Note = "one band, " + Math.Round(times.Min()) + " to " + Math.Round(times.Max()) + " ms";
                return result;
            }

            double good = result.GoodMs;
            int silent = 0;
            for (int i = 0; i < maxPorts; i++)
            {
                if (cancel.IsCancellationRequested) break;
                if (clock.ElapsedMilliseconds >= RouteSettings.TotalBudgetMs) { result.Note = "time limit"; break; }

                result.PortTests++;
                double? ms = TestPort(server, 0, good, true, cancel, out int port);
                if (ms == null)
                {
                    if (++silent >= RouteSettings.MaxSilentPorts) { result.Note = "no UDP reply"; break; }
                    continue;
                }
                if (result.Tested.Count == 0) result.FirstPortMs = ms.Value;
                result.Tested.Add(ms.Value);
                if (result.Port == 0 || ms < result.PortMs) { result.Port = port; result.PortMs = ms.Value; }
                if (ms <= good) break;
            }
            return result;
        }

        /// <summary>
        /// Opens short TCP connections, as the server browser does. A connection keeps its route,
        /// so the lower of the connect time and the reply time removes most late replies.
        /// </summary>
        internal static List<double> TcpCheck(IPEndPoint server, CancellationToken cancel)
        {
            var times = new List<double>();
            int left = RouteSettings.TcpConnections;
            var workers = new Task[RouteSettings.TcpAtOnce];
            for (int w = 0; w < workers.Length; w++)
            {
                workers[w] = Task.Run(() =>
                {
                    while (!cancel.IsCancellationRequested && Interlocked.Decrement(ref left) >= 0)
                    {
                        double? ms = TcpTime(server);
                        if (ms == null) return;   // a closed port must not cost more time
                        lock (times) times.Add(ms.Value);
                    }
                });
            }
            Task.WaitAll(workers);
            return times;
        }

        static double? TcpTime(IPEndPoint server)
        {
            try
            {
                using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
                {
                    s.NoDelay = true;
                    long start = Stopwatch.GetTimestamp();
                    IAsyncResult connect = s.BeginConnect(server, null, null);
                    if (!connect.AsyncWaitHandle.WaitOne(RouteSettings.TcpTimeoutMs)) return null;
                    double best = MsSince(start);
                    s.EndConnect(connect);

                    try
                    {
                        s.ReceiveTimeout = RouteSettings.TcpTimeoutMs;
                        start = Stopwatch.GetTimestamp();
                        s.Send(PreviewRequest);
                        if (s.Receive(new byte[4096]) > 0) best = Math.Min(best, MsSince(start));
                    }
                    catch (SocketException) { }   // the connect time is enough
                    return best;
                }
            }
            catch (SocketException) { return null; }
        }

        /// <summary>
        /// Times the transport handshake from one local port (0: the OS selects it). Stops at the
        /// first sample at or below <paramref name="good"/>. With <paramref name="confirm"/>, such a
        /// port must be good again a short time later, and the later time counts. Always sends Disconnect, so the
        /// server removes the pending client. Returns null when no reply came.
        /// </summary>
        internal static double? TestPort(IPEndPoint server, int localPort, double good, bool confirm, CancellationToken cancel, out int port)
        {
            port = localPort;
            double? best = null;
            byte[] token = new byte[8];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(token);

            byte[] request = Magic.Concat(new[] { Request }).Concat(token).ToArray();
            byte[] disconnect = new[] { Disconnect }.Concat(token).ToArray();

            try
            {
                using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    s.Bind(new IPEndPoint(IPAddress.Any, localPort));
                    port = ((IPEndPoint)s.LocalEndPoint).Port;
                    try
                    {
                        best = BestSample(s, server, request, token, good, cancel);
                        if (confirm && best <= good && !cancel.WaitHandle.WaitOne(RouteSettings.ConfirmDelayMs))
                            best = BestSample(s, server, request, token, good, cancel);
                    }
                    finally { s.SendTo(disconnect, server); }
                }
            }
            catch (SocketException) { }
            return best;
        }

        static double? BestSample(Socket s, IPEndPoint server, byte[] request, byte[] token, double good, CancellationToken cancel)
        {
            double? best = null;
            for (int i = 0; i < RouteSettings.SamplesPerPort && !cancel.IsCancellationRequested; i++)
            {
                double? ms = Handshake(s, server, request, token);
                if (ms == null)
                {
                    if (best == null) break;   // silent port
                    continue;
                }
                if (best == null || ms < best) best = ms;
                if (best <= good) break;
            }
            return best;
        }

        static double? Handshake(Socket s, IPEndPoint server, byte[] request, byte[] token)
        {
            var buffer = new byte[2048];
            long start = Stopwatch.GetTimestamp();
            s.SendTo(request, server);
            while (true)
            {
                int left = RouteSettings.ReplyTimeoutMs - (int)MsSince(start);
                if (left <= 0) return null;
                s.ReceiveTimeout = left;
                System.Net.EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                int n;
                try { n = s.ReceiveFrom(buffer, ref from); }
                catch (SocketException) { return null; }
                if (from.Equals(server) && IsAccept(buffer, n, token)) return MsSince(start);
            }
        }

        static bool IsAccept(byte[] data, int length, byte[] token)
        {
            if (length < 13 || data[4] != Accept) return false;
            for (int i = 0; i < 4; i++) if (data[i] != Magic[i]) return false;
            for (int i = 0; i < 8; i++) if (data[5 + i] != token[i]) return false;
            return true;
        }

        static double MsSince(long start) => (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
    }
}
