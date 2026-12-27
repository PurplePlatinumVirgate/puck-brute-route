using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using BruteRoute;

// No arguments: checks with a fake server on this computer.
// IP PORT [COUNT]: runs the real selection against a server and prints the result.
if (args.Length >= 2)
{
    var target = new IPEndPoint(IPAddress.Parse(args[0]), int.Parse(args[1]));
    for (int i = 0; i < (args.Length > 2 ? int.Parse(args[2]) : 1); i++)
    {
        var sw = Stopwatch.StartNew();
        RouteResult r = RouteTester.Run(target, RouteSettings.MaxUdpPorts, CancellationToken.None);
        string bands = r.Bands == null ? "one band" : $"{r.Bands.Fast:0.0} / {r.Bands.Slow:0.0}";
        double after = 0;
        if (r.Port != 0) after = RouteTester.TestPort(target, r.Port, 0, false, CancellationToken.None, out _) ?? -1;
        Console.WriteLine($"{bands}, same {r.SameMs:0.0} | tested {string.Join(", ", r.Tested.Select(x => x.ToString("0.0")))} | port {r.Port} {r.PortMs:0.0} ms, saved {r.SavedMs:0.0}, again {after:0.0} | {sw.ElapsedMilliseconds} ms | {r.Note}");
    }
    return 0;
}

int failed = 0;
void Check(string name, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + name); if (!ok) failed++; }

// Bands
Check("one speed has no bands", RouteBands.Find(new double[] { 25, 26, 25, 27, 26, 25, 26, 25, 26, 27, 25, 26 }) == null);
Check("one late reply is not a band", RouteBands.Find(new double[] { 25, 26, 25, 27, 26, 25, 26, 25, 26, 27, 25, 90 }) == null);
Check("a 7 ms difference is not enough", RouteBands.Find(new double[] { 57, 57, 57, 57, 57, 64, 64, 64, 64, 64, 64, 64 }) == null);
var two = RouteBands.Find(new double[] { 75, 25, 26, 76, 25, 74, 27, 80, 25, 26, 76, 25 });
Check("two bands: 25 / 76", two != null && two.Best == 25 && Math.Round(two.Fast) == 25 && two.Slow == 76);
var late = RouteBands.Find(new double[] { 25, 26, 76, 27, 25, 238, 26, 77, 75, 240, 25, 76 });
Check("very late replies do not make the slow band", late != null && late.Slow == 76.5);
Check("touching bands are unclear", RouteBands.IsUnclear(new List<double> { 25, 26, 25, 33, 38, 42, 25, 47, 50, 26, 25, 30 }));
Check("one late reply is not unclear", !RouteBands.IsUnclear(new List<double> { 25, 26, 25, 27, 26, 25, 26, 25, 26, 27, 25, 90 }));
Check("empty and short lists", RouteBands.Find(new double[0]) == null && RouteBands.Find(new double[] { 1, 90 }) == null);

var near = RouteBands.Find(new double[] { 13, 14, 27, 13, 26, 14, 15, 27, 13, 14, 27, 14 });
Check("close bands (Chicago): 14 / 27, and the slow one is not good", near != null && near.Slow == 27 && near.GoodMs > 15 && near.GoodMs < 23.1);
Check("the good limit stays below the middle", new RouteBands { Best = 20, Fast = 21, Slow = 31 }.GoodMs == 26);
RouteResult Near(double ms) => new RouteResult { Bands = near, Port = 1, PortMs = ms };
Check("close bands: a small difference, no warning later", Near(14).IsSmall && Near(14).IsGood && !Near(14).IsLost(90));
Check("a large difference is not small", !new RouteResult { Bands = two, Port = 1, PortMs = 26 }.IsSmall && !new RouteResult().IsSmall);
Check("equal routes: the middle time", RouteBands.SameMs(new List<double> { 25, 26, 25, 27, 26, 25, 26, 25, 26, 27, 25, 90 }) == 26);
Check("not clear if the routes are equal", RouteBands.SameMs(new List<double> { 25, 26, 25, 33, 38, 42, 25, 47, 50, 26, 25, 30 }) == 0
    && RouteBands.SameMs(new List<double> { 75, 25, 26, 76, 25, 74, 27, 80, 25, 26, 76, 25 }) == 0 && RouteBands.SameMs(new List<double> { 25, 25 }) == 0);

// Real ping against the port test
RouteResult Joined(double ms) => new RouteResult { Bands = new RouteBands { Best = 26, Fast = 26, Slow = 60 }, Port = 1, PortMs = ms };
Check("real pings of the test joins are not lost", !Joined(26).IsLost(37) && !Joined(27).IsLost(40) && !Joined(26).IsLost(45));
Check("a slow real ping is lost", Joined(26).IsLost(46) && Joined(33).IsLost(61));
Check("no fast route found: no second warning", !Joined(55).IsLost(90));

// Port selection with a fake server. The TCP times are given, because a connect on this
// computer is always fast.
var twoBands = new List<double> { 10, 60, 10, 60, 10, 60, 10, 60 };
var oneBand = new List<double> { 10, 10, 10, 10, 10, 10, 10, 10 };
RouteResult Select(FakeServer s, List<double> times, CancellationToken cancel = default) =>
    RouteTester.SelectPort(s.EndPoint, times, RouteSettings.MaxUdpPorts, Stopwatch.StartNew(), cancel);
using (var s = new FakeServer(portMs: new[] { 80, 80, 10 }))
{
    RouteResult r = Select(s, twoBands);
    Check("stops at the first good port", r.Tested.Count == 3 && r.PortMs < 25);
Check("saved = slow band minus selected port", r.FirstWasSlow && r.SavedMs == 60 - Math.Round(r.PortMs));
    Check("every port test sent Disconnect", s.WaitForAll());
}
using (var s = new FakeServer(portMs: new[] { 10 }))
{
    RouteResult r = Select(s, twoBands);
    Check("first port fast: nothing saved", r.Tested.Count == 1 && r.IsGood && !r.FirstWasSlow && r.SavedMs == 0);
}
using (var s = new FakeServer(portMs: new[] { 80 }))
{
    var sw = Stopwatch.StartNew();
    RouteResult r = Select(s, twoBands);
    Check("only slow ports: at most 20, and the best one", r.Tested.Count <= 20 && r.Tested.Count > 5 && Math.Abs(r.PortMs - r.Tested.Min()) < .01 && !r.IsGood && r.SavedMs == 0);
    Check("only slow ports: within the time limit", sw.ElapsedMilliseconds < 10700);
    Check("only slow ports: every test sent Disconnect", s.WaitForAll());
}
using (var s = new FakeServer(portMs: new[] { 10 }))
{
    RouteResult r = Select(s, oneBand);
    Check("one band: no UDP test", r.Port == 0 && r.OneBand && r.SameMs == 10 && r.Bands == null && s.UdpTests == 0);
}
using (var s = new FakeServer(portMs: new[] { 1, 2 }, laterMs: 80))
{
    RouteResult r = Select(s, twoBands);
    Check("a port that is fast only for a moment is not good", r.Tested.Count == 2 && r.Tested[0] > 60 && r.PortMs < 25 && r.FirstWasSlow);
}
using (var s = new FakeServer(portMs: new[] { -1 }))
{
    var sw = Stopwatch.StartNew();
    RouteResult r = Select(s, twoBands);
    Check("UDP blocked: normal join after 2 ports", r.Port == 0 && !r.OneBand && s.UdpTests == 2 && sw.ElapsedMilliseconds < 2500);
}
{
    var sw = Stopwatch.StartNew();
    RouteResult r = RouteTester.Run(new IPEndPoint(IPAddress.Loopback, 1), RouteSettings.MaxUdpPorts, CancellationToken.None);
    Check("TCP port closed: normal join", r.Port == 0 && !r.OneBand && r.Bands == null && sw.ElapsedMilliseconds < 2500);
}
using (var s = new FakeServer(portMs: new[] { 80 }))
{
    var cts = new CancellationTokenSource(1200);
    var sw = Stopwatch.StartNew();
    Select(s, twoBands, cts.Token);
    Check("cancel stops the tests", sw.ElapsedMilliseconds < 1700);
    Check("cancel: every test sent Disconnect", s.WaitForAll());
}
{
    var http = new TcpListener(IPAddress.Loopback, 0);
    http.Start();
    List<double> times = RouteTester.TcpCheck((IPEndPoint)http.LocalEndpoint, new CancellationTokenSource(3000).Token);
    Check("TCP check: the connect time is enough when no reply comes", times.Count >= 3 && times.Max() < 200);
    http.Stop();
}
Console.WriteLine(failed == 0 ? "all checks passed" : failed + " failed");
return failed;

/// <summary>Answers handshakes. Each new token gets the next delay (the last one repeats).</summary>
sealed class FakeServer : IDisposable
{
    readonly Socket udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
    readonly Dictionary<string, int> delay = new Dictionary<string, int>();
    int laterMs;   // when set: the first port answers with this delay after its first reply
    readonly HashSet<string> open = new HashSet<string>();
    public IPEndPoint EndPoint { get; }
    public int UdpTests { get { lock (delay) return delay.Count; } }

    public FakeServer(int[] portMs, int laterMs = 0)
    {
        udp.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        EndPoint = (IPEndPoint)udp.LocalEndPoint;
        this.laterMs = laterMs;
        Task.Run(Udp(portMs));
    }

    Action Udp(int[] portMs) => () =>
    {
        var b = new byte[2048];
        try
        {
            while (true)
            {
                System.Net.EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                int n = udp.ReceiveFrom(b, ref from);
                if (n == 9 && b[0] == 2) { lock (delay) open.Remove(Convert.ToHexString(b, 1, 8)); continue; }
                if (n != 13) continue;
                string key = Convert.ToHexString(b, 5, 8);
                int ms;
                lock (delay)
                {
                    if (!delay.TryGetValue(key, out ms)) { ms = portMs[Math.Min(delay.Count, portMs.Length - 1)]; delay[key] = ms; open.Add(key); }
                }
                if (ms < 0) continue;
                if (laterMs > 0 && ms == portMs[0]) lock (delay) delay[key] = laterMs;
                byte[] reply = b.Take(13).ToArray(); reply[4] = 2;
                _ = Task.Run(async () => { await Task.Delay(ms); try { udp.SendTo(reply, from); } catch (Exception) { } });
            }
        }
        catch (Exception) { }
    };

    public bool WaitForAll()
    {
        for (int i = 0; i < 40; i++) { lock (delay) if (delay.Count > 0 && open.Count == 0) return true; Thread.Sleep(25); }
        return false;
    }

    public void Dispose() => udp.Dispose();
}
