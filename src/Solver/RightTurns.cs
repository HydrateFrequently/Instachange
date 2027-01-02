using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>
    /// The heights of right turns while an interchange is being shaped. They move nothing else: all other roads get their heights as if there were none, and then each right turn climbs between them as it can.
    /// Before, a right turn on the outside could lift a flyover, that one made another ramp longer, and so on around the interchange. One that has no room moves itself, to the nearest place that has.
    /// </summary>
    internal sealed class RightTurns
    {
        /// <summary>While something is pulled no right turn goes further than this to where it has room. Else nothing fits, and the next question is one without them.</summary>
        public const double kFar = 50;
        internal const string kNoRoom = "has no room to go along", kOther = "would have to get another shape";
        private const double kBeside = 15, kLoose = 0.3; private const int kHalvings = 5, kCrossings = 6;

        private readonly Plan m_Plan; private readonly bool m_Weaves; private readonly double m_Most; private readonly bool m_Loose;
        private readonly List<Track> m_Turns; private readonly List<Mouth> m_Mouths = new List<Mouth>(); private readonly List<Joint> m_Joints = new List<Joint>();

        public static bool Is(Track t) => t.kind == Kind.Ramp && t.name.StartsWith("right", StringComparison.Ordinal);

        /// <summary>still: those that keep their place, see Site.still. weaves: whether its highways may weave. most: how far one may go to where it has room. loose: see Site.loose.</summary>
        public RightTurns(Plan plan, double most, bool weaves, bool loose, HashSet<string> still = null) { m_Still = still; m_Loose = loose; m_Plan = plan; m_Weaves = weaves; m_Most = most; m_Turns = plan.tracks.Where(t => plan.carried.Contains(t.name)).ToList(); foreach (var t in m_Turns) if (plan.turns.TryGetValue(t.name, out var s)) m_Began[t.name] = Corner.Way(s); }

        /// <summary>Those that lie in the way of something go to the nearest place where they don't. What is wrong, or null.</summary>
        public string Aside()
        {
            for (int i = 0; i < m_Turns.Count; i++) if (m_Plan.unfit.Contains(m_Turns[i].name)) { m_Turns[i] = Moved(m_Turns[i], t => Beside(t)); if (m_Turns[i] == null) return m_Why; }
            return m_Loose ? null : Alike(t => Beside(t));
        }

        /// <summary>Takes them out of the plan, so that the others get their heights without them.</summary>
        public void Out()
        {
            var p = m_Plan; foreach (var t in m_Turns) { m_Mouths.AddRange(p.mouths.Where(m => m.ramp == t)); m_Joints.AddRange(p.joints.Where(j => j.names[0] == t.name)); }
            foreach (var t in m_Turns) Crossings.Drop(p, t);
        }

        /// <summary>Puts them back once all others have their heights. What is wrong, or null.</summary>
        public string Back()
        {
            var p = m_Plan; p.mouths.AddRange(m_Mouths); p.joints.AddRange(m_Joints);
            for (int i = 0; i < m_Turns.Count; i++) { var t = m_Turns[i]; p.tracks.Add(t); if (Climbs(t)) continue; var u = Moved(t, Climbs); if (u == null) return m_Why; if (!Climbs(u)) return Why(u); m_Turns[i] = u; }
            return m_Loose ? null : Alike(Climbs, t => Climbs(t));
        }

        /// <summary>In what kind of shape each one ran before it had to go elsewhere, see Corner.Way.</summary>
        private readonly Dictionary<string, int> m_Began = new Dictionary<string, int>();

        /// <summary>
        /// Those that ran alike still do, also where only some of them had to go elsewhere: then the others go along, or those find a place that keeps their shape. Each on its own took what was nearest, and two of the four
        /// got another curve than the other two (owner, 28 December 2026). What is wrong, or null.
        /// </summary>
        private string Alike(Func<Track, bool> does, Action<Track> then = null)
        {
            var p = m_Plan; foreach (var group in Enumerable.Range(0, m_Turns.Count).Where(i => m_Turns[i].without == null && m_Began.ContainsKey(m_Turns[i].name)).GroupBy(i => m_Began[m_Turns[i].name]).Select(g => g.ToList()).ToList())
            {
                Func<int, int> way = i => Corner.Way(p.turns[m_Turns[i].name]); var ways = group.Select(way).Distinct().OrderBy(w => w == m_Began[m_Turns[group[0]].name] ? 0 : 1).ThenByDescending(w => group.Count(i => way(i) == w)).ToList(); if (ways.Count < 2) continue;
                bool all = false; foreach (int w in ways)
                {
                    all = true; foreach (int i in group) if (way(i) != w)
                    {
                        var was = m_Turns[i]; var c = p.corners[was.name]; double[] shape = p.turns[was.name]; var u = Moved(was, does, w); if (u == null) { u = Lay(c, shape, true, out _); all = false; if (u == null) return m_Why; } then?.Invoke(u); m_Turns[i] = u; if (!all) break;
                    }
                    if (all) break;
                }
                if (!all) return $"{m_Turns[group[0]].name} {kOther}";
            }
            return null;
        }

        private readonly HashSet<string> m_Still; private string m_Why; private static string Why(Track t) => $"{t.name} {kNoRoom} beside the other roads";

        /// <summary>The same right turn at the nearest place that will do, or null. way: only in such a shape.</summary>
        private Track Moved(Track t, Func<Track, bool> does, int way = -1)
        {
            // Where the player pulled it, it stays.
            var p = m_Plan; if (t.without != null || m_Still != null && m_Still.Contains(t.name)) { m_Why = Why(t); return null; } var c = p.corners[t.name]; double[] was = p.turns[t.name], good = null;
            // In a mirror image the shapes are still laid as in the plan that it is the mirror of.
            Track there = c.plan == p ? t : c.plan.tracks.First(x => x.name == t.name); var line = Corner.Places(there); m_Were = p.mouths.Where(m => m.ramp == t && m.host.collector).ToList(); Crossings.Drop(p, t); if (there != t) Crossings.Drop(c.plan, there);
            Func<double[], bool> fits = s => { var x = Lay(c, s, false, out bool free); if (x == null) return false; int n = p.meetings.Count; free = free && Beside(x) && does(x); if (p.meetings.Count > n) p.meetings.RemoveRange(n, p.meetings.Count - n); Crossings.Drop(p, x); return free; };
            foreach (var s in c.Others(line, m_Most)) if ((way < 0 || Corner.Way(s) == way) && fits(s)) { good = s; break; } if (good == null) { m_Why = Why(t); return null; }
            // As far back as it still fits. So it moves no further than it has to.
            var end = good; double no = 0, yes = 1; if (Corner.Between(was, end, 0) != null) for (int i = 0; i < kHalvings; i++) { double mid = (no + yes) / 2; var s = Corner.Between(was, end, mid); if (fits(s)) { yes = mid; good = s; } else no = mid; }
            return Lay(c, good, true, out _);
        }

        /// <summary>Whether its ends lie well among the others.</summary>
        private bool Beside(Track t)
        {
            var p = m_Plan; if (!m_Weaves && Solver.Weaves(p) != null || Whole.Near(p) != null) return false;
            foreach (var m in p.mouths) if (m.ramp == t && m.host.collector && !m_Were.Any(h => h.host == m.host && h.leaves == m.leaves && Math.Abs(m.station) <= Math.Abs(h.station) + 1)) return false; return true;
        }
        /// <summary>The ends that the ramp had beside a highway, on a road that is only as long as its ramps needed.</summary>
        private List<Mouth> m_Were;

        /// <summary>stays: it is the one, so in the plan of which this is a mirror image it stays as well.</summary>
        private Track Lay(Corner c, double[] s, bool stays, out bool fits)
        {
            var t = c.Lay(s, out fits); var p = m_Plan; if (t == null || c.plan == p) return t; var r = t.Flipped(t.name); p.tracks.Add(r); p.turns[t.name] = s;
            foreach (var m in c.plan.mouths) if (m.ramp == t) p.mouths.Add(m.Flipped(r, p.tracks.First(x => x.name == m.host.name))); foreach (var j in c.plan.joints) if (j.names[0] == t.name) p.joints.Add(j.Flipped());
            string far = Solver.One(Settings.kOuter, t.name); p.ramps[far] = c.plan.ramps[far]; if (!stays) Crossings.Drop(c.plan, t); return r;
        }

        /// <summary>Gives one its heights, the lowest that there are, and adds where it meets the others. False when it has no room, and then nothing is added.</summary>
        private bool Climbs(Track t)
        {
            var p = m_Plan; var meets = new List<Meeting>(); foreach (var o in p.tracks) if (o != t && o.y != null) Levels.With(p, t, o, meets);
            int n = t.Count; double g = p.Slope(t) * t.step, wide = p.Uneven ? kBeside : kBeside / 2; double[] ground = p.Grounds(t), floor = p.Floors(t), least = new double[n], most = new double[n];
            for (int i = 0; i < n; i++) { least[i] = ground[i] - p.limits.dig; most[i] = ground[i] + p.highest; }
            // Where it is one surface with another road it is as high as that.
            foreach (var m in meets) if (m.same) for (int k = 0; k < m.ia.Length; k++) least[m.ia[k]] = most[m.ia[k]] = m.b.y[m.ib[k]];
            var cross = meets.Where(m => !m.same).ToList(); if (cross.Count > kCrossings) return false; double low = 1e18; double[] found = null; int over = 0;
            for (int way = 0; way < 1 << cross.Count; way++)
            {
                double[] lo = (double[])least.Clone(), hi = (double[])most.Clone(); for (int c = 0; c < cross.Count; c++) Clear(cross[c], (way >> c & 1) == 0, wide, lo, hi);
                Slope(hi, g, -1); for (int i = 0; i < n; i++) lo[i] = Math.Max(lo[i], Math.Min(floor[i], hi[i])); Slope(lo, g, 1);
                double cost = 0; for (int i = 0; i < n && cost < low; i++) cost = lo[i] > hi[i] + kLoose ? 1e18 : cost + Math.Abs(lo[i] - ground[i]); if (cost < low) { low = cost; found = lo; over = way; }
            }
            if (found == null) return false; t.y = found; for (int c = 0; c < cross.Count; c++) cross[c].aOver = (over >> c & 1) == 0;
            int before = p.meetings.Count; p.meetings.AddRange(meets); if (meets.All(m => Levels.Sound(p, m)) && Solver.Spans(p) == null) return true; p.meetings.RemoveRange(before, p.meetings.Count - before); return false;
        }

        /// <summary>What a road that it crosses asks of its heights there.</summary>
        private void Clear(Meeting m, bool over, double wide, double[] lo, double[] hi)
        {
            double a = wide / m.a.step, b = wide / m.b.step, y = over ? -1e9 : 1e9; int b0 = Math.Max(0, (int)Math.Floor(m.alongIb[0] - b)), b1 = Math.Min(m.b.Count - 1, (int)Math.Ceiling(m.alongIb[1] + b));
            for (int i = b0; i <= b1; i++) y = over ? Math.Max(y, m.b.y[i]) : Math.Min(y, m.b.y[i]); y += over ? m_Plan.Clear(m.b, m.a) : -m_Plan.Clear(m.a, m.b);
            for (int i = Math.Max(0, (int)Math.Floor(m.alongIa[0] - a)), e = Math.Min(lo.Length - 1, (int)Math.Ceiling(m.alongIa[1] + a)); i <= e; i++) if (over) lo[i] = Math.Max(lo[i], y); else hi[i] = Math.Min(hi[i], y);
        }

        /// <summary>side 1: lifts what lies too low beside a higher place for the slope. -1: lowers what lies too high.</summary>
        private static void Slope(double[] y, double g, int side)
        {
            for (int i = 1; i < y.Length; i++) { double v = y[i - 1] - side * g; if ((y[i] - v) * side < 0) y[i] = v; } for (int i = y.Length - 2; i >= 0; i--) { double v = y[i + 1] - side * g; if ((y[i] - v) * side < 0) y[i] = v; }
        }
    }
}
