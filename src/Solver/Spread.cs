using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>
    /// A highway or road that is there goes back to its old height as soon as it can, behind the last thing that needs it. Where the player said how far out (see Lookout), it takes all of that way for it, in one even
    /// curve: over a valley to a hill nearby, or through a mountain (R, 29 December 2026). Only the part behind the last thing that needs the road changes, so nothing else moves.
    /// </summary>
    internal static class Spread
    {
        /// <summary>How much of the curve it takes. Where all of it is too steep or in the way of another road, it lies between the curve and how it goes by itself, and with nothing of it the road is only built anew as far as asked.</summary>
        private static readonly double[] kShares = { 1, 0.75, 0.5, 0.25, 0 };

        /// <summary>One direction at one end: its places from the last one that something needs outwards.</summary>
        private sealed class Way { public Track t; public int end, from, auto, to; public double[] y; }

        /// <summary>By track the places up to which its two ends take the way. Called before the plan is trimmed.</summary>
        internal static void Put(Plan p, Dictionary<Track, double[]> until)
        {
            var there = p.tracks.Where(t => (t.kind == Kind.Main || t.kind == Kind.Road) && !t.level && t.floor != null && t.y != null).ToList();
            foreach (var g in there.SelectMany(t => new[] { -1, 1 }.Select(end => new Way { t = t, end = end })).GroupBy(w => p.Stub(w.t, w.end)).ToList())
            {
                Func<Way, double> tip = w => w.t.p[w.end < 0 ? 0 : w.t.Count - 1].Length; double most = g.Max(tip); var ways = g.Where(w => tip(w) > most / 2).ToList(); // a highway in two halves has other ends in the middle
                double far = p.Looks(ways[0].t, ways[0].end); if (far <= 0 || !ways.All(w => Begin(p, w, ways))) continue;
                foreach (var w in ways)
                {
                    int last = w.end < 0 ? 0 : w.t.Count - 1; if (w.t.kind == Kind.Road) last = w.t.Index(w.end < 0 ? w.t.begin : w.t.end); // behind its next junction it stays as it is
                    w.to = w.auto; while ((last - w.to) * w.end > 0 && w.t.p[w.to].Length < far - w.t.step / 2) w.to += w.end;
                }
                if (ways.Any(w => (w.to - w.auto) * w.end * w.t.step < 10)) continue;
                foreach (double share in kShares)
                {
                    if (!ways.All(w => Line(p, w, share)) || share > 0 && Hits(p, ways)) continue;
                    foreach (var w in ways) { w.t.y = w.t.y.ToArray(); for (int k = 0; k < w.y.Length; k++) w.t.y[w.from + w.end * k] = w.y[k]; if (!until.TryGetValue(w.t, out var u)) until[w.t] = u = new double[2]; u[w.end < 0 ? 0 : 1] = w.t.Station(w.to); }
                    break;
                }
            }
        }

        /// <summary>Where nothing needs it any more, on neither of its two directions, and where it is back by itself.</summary>
        private static bool Begin(Plan p, Way w, List<Way> ways)
        {
            if (p.Tied(w.t, w.end) || !p.Needs(w.t, true, out double lo, out double hi) || !p.Built(w.t, out double a, out double b)) return false; double from = w.end < 0 ? lo : hi, auto = w.end < 0 ? a : b;
            foreach (var o in ways) if (o.t != w.t && p.Needs(o.t, true, out double x, out double z) && p.Built(o.t, out double c, out double d))
            {
                from = w.end * Math.Max(w.end * from, w.end * w.t.Nearest(o.t.At(o.end < 0 ? x : z, out _))); auto = w.end * Math.Max(w.end * auto, w.end * w.t.Nearest(o.t.At(o.end < 0 ? c : d, out _)));
            }
            w.from = w.t.Index(from); w.auto = w.t.Index(auto); return true;
        }

        /// <summary>One even curve that begins and ends in the slope of the road there. False where it would be too steep, or too high.</summary>
        private static bool Line(Plan p, Way w, double share)
        {
            var t = w.t; int n = (w.to - w.from) * w.end; w.y = new double[n + 1]; Func<double[], int, double> at = (l, i) => l[Math.Max(0, Math.Min(t.Count - 1, i))];
            double y0 = t.y[w.from], y1 = t.floor[w.to], s0 = y0 - at(t.y, w.from - w.end), s1 = at(t.floor, w.to + w.end) - y1, most = 0; for (int i = w.from; i != w.to; i += w.end) most = Math.Max(most, p.Rise(t, i)); // where it is as steep already, it may be so
            for (int k = 0; k <= n; k++)
            {
                double u = k / (double)n, v = u * u * (3 - 2 * u); w.y[k] = y0 + (y1 - y0) * v + n * (s0 * u * (1 - u) * (1 - u) - s1 * u * u * (1 - u)); int i = w.from + w.end * k; w.y[k] = w.y[k] * share + t.y[i] * (1 - share);
                if (share > 0 && (k > 0 && Math.Abs(w.y[k] - w.y[k - 1]) > most + 0.001 || w.y[k] - p.Real(t, i) > Math.Max(p.highest, t.floor[i] - p.Real(t, i) + 0.5))) return false;
            }
            return true;
        }

        /// <summary>Whether it would come too close over or under another road, where it doesn't now.</summary>
        private static bool Hits(Plan p, List<Way> ways)
        {
            foreach (var w in ways) foreach (var o in p.tracks)
            {
                if (o.y == null || ways.Any(x => x.t == o)) continue; double wide = (w.t.width + o.width) / 2, clear = (o.kind == Kind.Fixed ? p.limits.clearFixed : p.limits.clear) - 0.3;
                for (int k = 0; k < w.y.Length; k++) for (int i = 0; i < o.Count; i++)
                {
                    V q = w.t.p[w.from + w.end * k]; double off = (q - o.p[i]).Length; if (off > wide) { i += Math.Max(0, (int)((off - wide) / o.step) - 1); continue; }
                    double was = w.t.y[w.from + w.end * k] - o.y[i], now = w.y[k] - o.y[i]; if (Math.Abs(now) < clear && Math.Abs(now) < Math.Abs(was) - 0.1 || now * was < 0) return true;
                }
            }
            return false;
        }
    }
}
