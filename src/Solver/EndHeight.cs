using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>
    /// How high or how deep the open end of a new road lies, where the player set that. Only the part of the road behind the last thing that needs it changes, so nothing else moves. It gets as near to
    /// the height as the steepest slope of its kind allows, and further once the end is pulled further out.
    /// </summary>
    public static class EndHeight
    {
        /// <summary>Metres above the ground, below 0 under it. With "@" and the name of an end, see Plan.Stub.</summary>
        public const string kSet = "end_height";
        public const double kLeast = -30, kMost = 100;
        /// <summary>Where the arrows lead: a tunnel, a cutting, the ground, over a road on the ground, and over another one above that.</summary>
        internal static readonly double[] s_Steps = { -13, -8, 0, 11, 22 };
        /// <summary>Slopes begin and end over so many metres to each side, like Levels.Smooth. Nearer than kNear it is there. Two steps lie further apart than kStep.</summary>
        private const double kSmooth = 15, kNear = 0.3, kStep = 1.5;

        /// <summary>What an arrow at an end leads to, or why it leads nowhere: "steep", then with about how many metres more the end has to go out, "road", or "high" and "deep" when there is nothing further.</summary>
        internal struct Way { public double? to; public string why; public int lacks; }

        /// <summary>One road at the end: its places from the last one that something needs outwards, and what is under them.</summary>
        private sealed class Tail { public Track t; public int end, from, count; public double[] land; public int At(int k) => from + end * k; }

        /// <summary>Gives the ends their heights, once the plan is trimmed.</summary>
        internal static void Put(Plan p)
        {
            foreach (string key in p.heights.Keys.Intersect(p.tips.Select(x => x.Item1)).ToList())
            {
                var tails = Tails(p, key); if (tails == null) continue; double want = p.heights[key];
                var y = Lines(p, tails, want); if (y == null) continue;
                if (Hits(p, tails, y)) { p.stopped.Add(key); continue; } // as if it wasn't set
                for (int n = 0; n < tails.Count; n++) for (int k = 0; k <= tails[n].count; k++) { int i = tails[n].At(k); tails[n].t.y[i] = y[n][k]; if (tails[n].t.floor != null) tails[n].t.floor[i] = y[n][k]; /* new road behind an old one, which nothing raises */ }
            }
        }

        /// <summary>How far above the ground an end lies now.</summary>
        internal static double Now(Plan p, string key) { var l = Tails(p, key); return l == null ? 0 : l.Average(x => x.t.y[x.At(x.count)] - x.land[x.count]); }

        /// <summary>
        /// Where the end can go from where it is now, up or down. A height that another road is in the way of is passed over. Up it also goes to a height between the steps where the slope allows no other: both directions
        /// have to come to one height, and on a long leg down a slope that was above the next step, so the arrow was grey (owner, 30 December 2026).
        /// </summary>
        internal static Way Next(Plan p, string key, bool up)
        {
            var tails = Tails(p, key); if (tails == null) return new Way { why = "steep", lacks = (int)(2 * kSmooth) }; double now = Now(p, key); string why = null;
            foreach (double to in s_Steps.Where(s => up ? s > now + kStep : s < now - kStep).OrderBy(s => Math.Abs(s - now)))
            {
                if (to > p.highest) return new Way { why = why ?? "high" }; var y = Lines(p, tails, to); double off = y == null ? 1e9 : tails.Select((x, n) => Math.Abs(y[n][x.count] - x.land[x.count] - to)).Max();
                if (off > kNear && up && to > 0 && y != null)
                {
                    double most = tails.Select((x, n) => y[n][x.count] - x.land[x.count]).Average(), got = Math.Round(most, 1); if (got > now + kStep && got <= p.highest && !Hits(p, tails, y)) return new Way { to = got };
                }
                if (off > kNear) return why != null ? new Way { why = why } : new Way { why = "steep", lacks = 10 * (int)Math.Ceiling(tails.Max(x => Lacks(p, x, to)) / 10) };
                if (!Hits(p, tails, y)) return new Way { to = to }; why = "road";
            }
            return new Way { why = why ?? (up ? "high" : "deep") };
        }

        private static List<Tail> Tails(Plan p, string key)
        {
            var r = new List<Tail>(); foreach (var x in p.tips.Where(x => x.Item1 == key))
            {
                var t = p.tracks.FirstOrDefault(q => q.name == x.Item2); if (t?.y == null || !p.rests.TryGetValue(t.name, out var rest)) return null; int end = x.Item3, last = end > 0 ? t.Count - 1 : 0, from = t.Index(rest[end > 0 ? 3 : 2]);
                if ((last - from) * end < 2) return null; r.Add(new Tail { t = t, end = end, from = from, count = (last - from) * end });
            }
            if (r.Count == 0) return null;
            // Both directions lie equally high over the land between them.
            foreach (var x in r) { x.land = new double[x.count + 1]; for (int k = 0; k <= x.count; k++) { V at = x.t.p[x.At(k)]; double sum = 0; foreach (var o in r) { V q = o == x ? at : o.t.p[o.At(o.count)]; if (o != x) q = o.t.At(o.t.Nearest(at), out _); sum += p.Real(q); } x.land[k] = sum / r.Count; } }
            return r;
        }

        /// <summary>The heights of the roads at an end from where nothing needs them any more, as near to a height as the slope allows, and all equally near. Null when there is no room for any change.</summary>
        private static double[][] Lines(Plan p, List<Tail> tails, double want)
        {
            for (int again = 0; again < 3; again++)
            {
                var r = tails.Select(x => Line(p, x, want)).ToArray(); if (r.Any(y => y == null)) return null;
                var off = tails.Select((x, n) => r[n][x.count] - x.land[x.count] - want).ToArray(); double worst = off.OrderByDescending(Math.Abs).First(), got = want + worst;
                if (Math.Abs(worst) <= kNear) return r;
                // Not deep enough for a tunnel it would be a cutting so deep that no road could ever pass over it.
                if (want <= -Layers.kTunnel && got > -Layers.kTunnel - kNear && got < s_Steps[1] - kNear) got = s_Steps[1];
                if (Math.Abs(got - want) < 0.05) return r; want = got;
            }
            return null;
        }

        /// <summary>About how many metres a road is too short for a height, if the land goes on as it is at the end.</summary>
        private static double Lacks(Plan p, Tail x, double to)
        {
            double y0 = x.t.y[x.from], was = y0 - x.t.y[Math.Max(0, Math.Min(x.t.Count - 1, x.At(-1)))], step = x.t.step, off = x.land[x.count] + to - y0 - was * Math.Round(kSmooth / step); return Math.Max(step, Math.Abs(off) / p.Slope(x.t) + kSmooth - x.count * step);
        }

        private static double[] Line(Plan p, Tail x, double want)
        {
            var t = x.t; double step = t.step, most = p.Slope(t) * step; int n = x.count, w = Math.Max(1, (int)Math.Round(kSmooth / step)); if (n <= 2 * w || most <= 0) return null;
            // The land with the height on it, no steeper than the road may be: a road that is not under the ground stays above all of it, and one under it below.
            var to = x.land.Select(v => v + want).ToArray(); int side = want < -kNear ? -1 : 1;
            for (int k = 1; k <= n; k++) to[k] = side * Math.Max(side * to[k], side * to[k - 1] - most); for (int k = n - 1; k >= 0; k--) to[k] = side * Math.Max(side * to[k], side * to[k + 1] - most);
            // What counts is the end. Where the land there falls or climbs steeper than the road can, it leaves the land before that.
            double last = x.land[n] + want; for (int k = 0; k <= n; k++) to[k] = side * Math.Min(side * to[k], side * last + most * (n - k));
            Func<int, double> was = k => t.y[Math.Max(0, Math.Min(t.Count - 1, x.At(k)))]; double y0 = was(0), slope = Math.Max(-most, Math.Min(most, y0 - was(-1))), start = y0 + slope * w; var raw = new double[n + 1];
            for (int k = 0; k <= n; k++) raw[k] = k <= w ? y0 + slope * k : Math.Max(start - most * (k - w), Math.Min(start + most * (k - w), to[k]));
            var r = new double[n + 1];
            for (int k = 0; k <= n; k++) { int c = Math.Min(w, n - k); double sum = 0; for (int j = k - c; j <= k + c; j++) sum += j < 0 ? y0 + slope * j : raw[j]; r[k] = sum / (2 * c + 1); }
            return r;
        }

        /// <summary>Whether the roads at an end would come too close over or under another one, where they don't now.</summary>
        private static bool Hits(Plan p, List<Tail> tails, double[][] y)
        {
            foreach (var x in tails)
            {
                int n = tails.IndexOf(x); double x0 = 1e9, x1 = -1e9, z0 = 1e9, z1 = -1e9; for (int k = 0; k <= x.count; k++) { V q = x.t.p[x.At(k)]; x0 = Math.Min(x0, q.x); x1 = Math.Max(x1, q.x); z0 = Math.Min(z0, q.z); z1 = Math.Max(z1, q.z); }
                foreach (var o in p.tracks)
                {
                    if (o.y == null || tails.Any(q => q.t == o)) continue; double wide = (x.t.width + o.width) / 2, clear = (o.kind == Kind.Fixed ? p.limits.clearFixed : p.limits.clear) - kNear;
                    for (int i = 0; i < o.Count; i++)
                    {
                        V q = o.p[i]; if (q.x < x0 - wide || q.x > x1 + wide || q.z < z0 - wide || q.z > z1 + wide) continue;
                        for (int k = 0; k <= x.count; k++) { if ((x.t.p[x.At(k)] - q).Length > wide) continue; double off = Math.Abs(y[n][k] - o.y[i]); if (off < clear && off < Math.Abs(x.t.y[x.At(k)] - o.y[i]) - 0.1) return true; if (off < clear && (y[n][k] - o.y[i]) * (x.t.y[x.At(k)] - o.y[i]) < 0) return true; }
                    }
                }
            }
            return false;
        }
    }
}
