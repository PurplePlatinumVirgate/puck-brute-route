using System.Collections.Generic;
using System.Linq;

namespace BruteRoute
{
    /// <summary>The fast and the slow group of the TCP check.</summary>
    internal sealed class RouteBands
    {
        internal double Best;   // lowest time
        internal double Fast;   // median of the fast band
        internal double Slow;   // median of the slow band

        /// <summary>A port at or below this time is good. Always below the middle, so a close slow band is not good.</summary>
        internal double GoodMs => System.Math.Min(Best + RouteSettings.GoodMarginMs, (Fast + Slow) / 2);

        /// <summary>
        /// Splits the times at the lowest clear gap. Returns null when there is only one band.
        /// Each band needs two or more connections, so one late reply does not make a band. The
        /// largest gap is not correct: it can be between the slow band and some very late replies.
        /// </summary>
        internal static RouteBands Find(IEnumerable<double> times)
        {
            var sorted = new List<double>(times);
            sorted.Sort();

            const int min = RouteSettings.MinBandSize;
            for (int i = min; i <= sorted.Count - min; i++)
            {
                if (sorted[i] - sorted[i - 1] < RouteSettings.MinBandGapMs) continue;
                var bands = new RouteBands
                {
                    Best = sorted[0],
                    Fast = Median(sorted, 0, i),
                    Slow = Median(sorted, i, sorted.Count),
                };
                if (bands.Slow - bands.Fast >= RouteSettings.MinSpreadMs) return bands;
            }
            return null;
        }

        /// <summary>No clear bands, but more than one connection was late.</summary>
        internal static bool IsUnclear(List<double> times)
        {
            if (times.Count < RouteSettings.MinTcpResults || Find(times) != null) return false;
            double late = times.Min() + RouteSettings.UnclearMs;
            return times.Count(t => t >= late) >= RouteSettings.MinBandSize;
        }

        /// <summary>The time of all routes when they are equal, or 0 when that is not clear.</summary>
        internal static double SameMs(List<double> times)
        {
            if (times.Count < RouteSettings.MinTcpResults || Find(times) != null || IsUnclear(times)) return 0;
            var sorted = new List<double>(times);
            sorted.Sort();
            return Median(sorted, 0, sorted.Count);
        }

        static double Median(List<double> sorted, int from, int to)
        {
            int mid = from + (to - from) / 2;
            return (to - from) % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
        }
    }
}
