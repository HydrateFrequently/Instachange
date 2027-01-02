using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>
    /// Which roads a single ramp passes over, when that was asked for ("level@left_out"): so many of the roads that it crosses, the lowest first, and it passes
    /// under the others. Its ends stay at the height of the roads that they join, so it is highest halfway between them and comes down evenly to both sides.
    /// </summary>
    public static class Stack
    {
        /// <summary>The setting, followed by "@" and the name of the ramp as in Solver.One.</summary>
        public const string kLevel = "level";
        internal const int kMost = 12;
        /// <summary>So much may the road at an end of the ramp come to lie higher for it than without it, in metres.</summary>
        private const double kEnds = 0.8;

        /// <summary>One ramp that crosses something: the level that it has, and from which to which it can get with the length that it has.</summary>
        public struct Level { public string ramp; public int now, least, most; }

        private static string Plain(string ramp) => ramp.Replace(' ', '_');

        /// <summary>The road that a track belongs to: both directions of a highway are one, and so are those of each half of one that ends in the middle.</summary>
        private static string Road(Plan p, Track t)
        {
            if (t.level) return "ring"; if (t.collector && t.name.StartsWith(Collector.kName, StringComparison.Ordinal)) return t.name.Substring(Collector.kName.Length, 1); if (t.kind != Kind.Main || t.name.Length < 2) return t.name; string h = t.name.Substring(0, 1);
            if (!p.tracks.Any(x => x.kind == Kind.Main && x.name[0] == t.name[0] && x.name.EndsWith(" on", StringComparison.Ordinal))) return h;
            return h + (t.name[1] == '+' != t.name.EndsWith(" on", StringComparison.Ordinal) ? "<" : ">");
        }

        /// <summary>The roads that a ramp crosses, each with the places where it does. Railways and roads that stay are left out: there the solver decides.</summary>
        private static List<KeyValuePair<string, List<Meeting>>> Crossed(Plan p, Track t) => p.meetings.Where(m => !m.same && (m.a == t || m.b == t) && m.a.kind != Kind.Fixed && m.b.kind != Kind.Fixed)
            .GroupBy(m => Road(p, m.a == t ? m.b : m.a)).Select(g => new KeyValuePair<string, List<Meeting>>(g.Key, g.ToList())).ToList();

        /// <summary>
        /// Puts the ramps on the levels that were asked for. Gives the crossings that are decided with that; why: what can't be. Where two of these ramps cross and want it differently, the one that comes first in
        /// Site.levelOrder has it, and the other one gives way at that crossing alone. Without that list it can't be.
        /// </summary>
        internal static HashSet<Meeting> Set(Plan p, out string why)
        {
            var r = new HashSet<Meeting>(); why = null;
            p.gave.Clear(); Func<string, int> place = n => { for (int i = 0; i < p.levelOrder.Count; i++) if (p.levelOrder[i] == n) return i; return p.levelOrder.Count; };
            foreach (var x in p.levelOrder == null ? p.stack : p.stack.OrderBy(x => place(x.Key)).AsEnumerable())
            {
                var t = p.tracks.FirstOrDefault(q => q.kind == Kind.Ramp && !q.collector && Plain(q.name) == x.Key); var all = t == null ? null : Crossed(p, t); int to = x.Value;
                // A right turn that was put on a level inside the loops crosses nothing while it is pulled outside again. The level waits until it goes back in.
                if (t != null && p.corners.ContainsKey(t.name)) { if (all.Count == 0 && p.moving) continue; to = Math.Min(to, Math.Max(1, all.Count)); }
                // Another order of the ramps, or other sizes, can leave an earlier one less to cross than its level says. That is no reason to refuse the last one.
                if (p.levelOrder != null && p.levelOrder.Count > 0 && p.levelOrder[0] != x.Key && t != null && to > all.Count) { to = all.Count; p.gave.Add(x.Key); if (to == 0) continue; }
                if (all == null || all.Count == 0) { why = $"{kLevel}@{x.Key}: {(t == null ? "there is no ramp with this name here" : "this ramp crosses no other road")}"; return r; }
                if (to > all.Count) { why = $"{kLevel}@{x.Key}: 0 to {all.Count}, because it crosses {all.Count} road{(all.Count == 1 ? "" : "s")}"; return r; }
                int n = 0;
                foreach (var g in Sorted(p, t, all))
                {
                    bool over = n++ < to;
                    foreach (var m in g.Value)
                    {
                        bool a = over == (m.a == t); if (m.aOver != a && p.levelOrder != null && r.Contains(m) && !Layers.Keeps(p, m)) { p.gave.Add(x.Key); continue; }
                        if (m.aOver != a && (r.Contains(m) || Layers.Keeps(p, m))) { var o = m.a == t ? m.b : m.a; why = $"{kLevel}@{x.Key}: {t.name} can't pass {(over ? "over" : "under")} {o.name}, because the order of the two is set otherwise"; return r; }
                        m.aOver = a; r.Add(m);
                    }
                }
            }
            return r;
        }

        /// <summary>How high the roads at both ends of the ramps with a level lie.</summary>
        internal static Dictionary<Mouth, double> Ends(Plan p) => p.mouths.Where(m => p.stack.ContainsKey(Plain(m.ramp.name))).ToDictionary(m => m, m => m.leaves ? m.ramp.y[0] : m.ramp.y[m.ramp.Count - 1]);

        /// <summary>Why an end does not stay where it was, or null.</summary>
        internal static string Lifted(Plan p, Dictionary<Mouth, double> was)
        {
            var now = Ends(p); foreach (var x in was) if (now.TryGetValue(x.Key, out double y) && y > x.Value + kEnds) return FormattableString.Invariant($"too steep to fit: {x.Key.ramp.name} is too short for this level, it would lift {x.Key.host.name} by {y - x.Value:0.0} m where it {(x.Key.leaves ? "leaves" : "joins")}"); return null;
        }

        /// <summary>For each ramp that was put over something: the lowest that it lies, up from both ends to its highest place halfway.</summary>
        internal static Dictionary<Track, double[]> Arches(Plan p)
        {
            var r = new Dictionary<Track, double[]>();
            foreach (var t in p.tracks.Where(t => t.kind == Kind.Ramp && p.stack.TryGetValue(Plain(t.name), out int k) && k > 0))
            {
                double a = t.y[0], b = t.y[t.Count - 1], g = 0.8 * p.Slope(t), half = t.Length / 2, top = Math.Min(t.y.Max(), Math.Min(a, b) + g * half / 1.5); if (top < Math.Max(a, b) + 1) continue;
                r[t] = Enumerable.Range(0, t.Count).Select(i => { double s = i * t.step, u = Math.Min(s, t.Length - s) / half, e = s < half ? a : b; return e + (top - e) * u * u * (3 - 2 * u); }).ToArray();
            }
            return r;
        }

        /// <summary>
        /// All ramps of a plan that cross something, with the levels that the order of the highways leaves them. The way up to a level may need a longer ramp.
        /// In a turbine whose lower highway is dug in none of the sweeps can change its place: each is held by the next one.
        /// </summary>
        public static List<Level> Of(Plan p)
        {
            var r = new List<Level>(); bool pinned = Layers.Digs(p) && p.used.ContainsKey("sweep_size");
            foreach (var t in p.tracks.Where(t => t.kind == Kind.Ramp && !t.level && !t.collector))
            {
                var all = Crossed(p, t); if (all.Count == 0) continue; int now = all.Count(g => g.Value.Count(m => m.Over == t) * 2 > g.Value.Count), least = 0, most = all.Count, n = 0;
                foreach (var g in Sorted(p, t, all))
                {
                    n++; foreach (var m in g.Value.Where(m => Layers.Keeps(p, m))) if (m.Over == t) least = Math.Max(least, n); else most = Math.Min(most, n - 1);
                }
                r.Add(new Level { ramp = Plain(t.name), now = now, least = pinned ? now : Math.Min(now, least), most = pinned ? now : Math.Max(now, most) });
            }
            return r;
        }

        /// <summary>The roads that a ramp crosses, the lowest first.</summary>
        private static IEnumerable<KeyValuePair<string, List<Meeting>>> Sorted(Plan p, Track t, List<KeyValuePair<string, List<Meeting>>> all) =>
            all.OrderBy(g => g.Value.Min(m => m.a == t ? p.Rank(m.b, m.ib[m.ib.Length / 2]) : p.Rank(m.a, m.ia[m.ia.Length / 2]))).ThenBy(g => g.Key, StringComparer.Ordinal);
    }
}
