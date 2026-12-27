namespace BruteRoute
{
    /// <summary>All values that control the tests. docs/spec.md gives the reasons.</summary>
    internal static class RouteSettings
    {
        // Step 1: TCP check
        internal const int TcpConnections = 12;
        internal const int TcpAtOnce      = 3;
        internal const int TcpTimeoutMs   = 1000;
        internal const int MinTcpResults  = 6;    // fewer: join normally
        internal const int MaxRechecks    = 2;    // for an unclear check
        internal const int RecheckDelayMs = 500;
        internal const int UnclearMs      = 12;   // two connections this late, but no clear bands

        // Bands
        internal const int MinSpreadMs    = 10;   // between the two bands; below this, join normally
        internal const int MinBandGapMs   = 10;   // empty space between the two bands
        internal const int MinBandSize    = 2;    // one late reply is not a band

        // Step 2: UDP port tests
        internal const int MaxUdpPorts    = 20;   // for each join, one at a time
        internal const int MaxSilentPorts = 2;    // no reply from this many ports: UDP is blocked
        internal const int SamplesPerPort = 3;
        internal const int GoodMarginMs   = 10;   // a port is good at or below best TCP time + this
        internal const int ReplyTimeoutMs = 500;
        internal const int ConfirmDelayMs = 600;  // a slow port is fast for short moments: look again

        // Limits
        internal const int TotalBudgetMs  = 10000;// then join with the best port so far
        internal const int WindowMs       = 30000;
        internal const int MaxPortsInWindow = 30; // for each server, all joins together

        // The next join uses the good port again only for this time after the complete test. A home
        // router can give an idle port a new public port, and then the route changes.
        internal const int KeepPortSeconds = 60;

        // Report
        internal const int SmallSpreadMs   = 20;    // below this between the bands: a neutral toast, no "saved"
        internal const float ToastSeconds = 12f;
        internal const int RealPingDelayMs = 10000; // the ping is too high while the level loads
        internal const int RealPingAgainMs = 5000;  // a high ping must be high two times
        internal const int LostMarginMs    = 20;    // the ping in the game is always a little higher
    }
}
