using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>
    /// Collector-distributor roads: beside a carriageway runs a road of its own for everybody who leaves or comes in. It leaves the highway once, before the first ramp, and
    /// joins it once, behind the last one. So traffic that weaves between the loops of a cloverleaf does so there, and the highway has one exit and one entry.
    /// It has the height of its highway all along (see Levels.Meetings).
    /// </summary>
    public static class Collector
    {
        public const string kRoads = "cd_roads", kName = "side ";
        /// <summary>The bend from the slanted piece to the line beside the highway, some metres more for bent highways, and what is left at least before the first ramp.</summary>
        private const double kBend = 220, kSpare = 20, kLeft = 10;

        public static readonly Knob
            Roads = new Knob(kRoads, 0, 0, 3, "which highways have roads beside them for traffic that leaves and comes in; 0: none, 1: the first, 2: the second, 3: both") { whole = true, hard = true, preset = true },
            Lanes = new Knob("cd_lanes", 2, 2, 2, "lanes of the roads beside the highway") { whole = true, least = 1 },
            Gap = new Knob("cd_gap", 10, 10, 30, "between the borders of the highway and of the road beside it") { least = 6 },
            // The guide of Massachusetts, table 7-1, has 800 ft from one exit to the next on such a road, and as much from entry to entry.
            Lead = new Knob("cd_lead", 245, 245, 400, "from where the road beside the highway leaves it to its first exit, and from its last entry back to the highway") { least = 120 };

        /// <summary>A line beside a carriageway for the ramps to be laid from and to. Finish makes the road of it.</summary>
        public static Track Begin(Plan plan, Track host, int lanes, Func<string, double> size)
        {
            string name = kName + host.name; double gap = size(Solver.One(Gap.name, name)); var l = plan.limits; double width = l.Width(lanes); var t = host.Beside(name, (host.width + width) / 2 + gap, false);
            t.kind = Kind.Ramp; t.collector = true; t.lanes = lanes; t.width = width; t.y = t.floor = null; double rank = plan.Rank(host, 0); return plan.Add(t, rank);
        }

        /// <summary>Cuts the line off so far before its first ramp and behind its last one, and leads its ends to the highway. Null, or why that can't be.</summary>
        public static string Finish(Plan plan, Track t, Track host, Func<string, double> size)
        {
            double lead = size(Solver.One(Lead.name, t.name)); var on = plan.mouths.Where(m => m.host == t).ToList(); double from = on.Min(m => m.station) - lead, to = on.Max(m => m.station) + lead, tan = Math.Tan(plan.limits.stubAngle);
            // Both ends of the way over: as long as the slanted piece takes from beside the highway to the line, and the bend at its end.
            double over = (t.At(0, out _) - host.At(host.Nearest(t.At(0, out _)), out _)).Length - plan.Aside(host, t.lanes), room = over / tan + kBend * Path.Tangent(plan.limits.stubAngle) + kSpare;
            if (lead < room + kLeft) return FormattableString.Invariant($"{Lead.name} has to be at least {Math.Ceiling(room + kLeft):0} m with a {Gap.name} as wide as this");
            double a = 0, b = 0, s0 = 0, s1 = 0, h0 = 0, h1 = 0, g0 = 0, g1 = 0; Track into = null, back = null; var radius = new[] { kBend };
            for (int round = 0; round < 2; round++)
            {
                a = Along(host, t.At(from, out _)); b = Along(host, t.At(to, out _)); plan.Start(host, a, Side.Right, out var p, out h0, t.lanes); plan.Stop(host, b, Side.Right, out var q, out h1, t.lanes);
                s0 = from + room; s1 = to - room; V p0 = t.At(s0, out g0), q0 = t.At(s1, out g1);
                into = Path.Corners(t.name, new[] { new KeyValuePair<V, double>(p, h0), new KeyValuePair<V, double>(p0, g0) }, radius, plan.limits.ramp, out string why); if (into == null) return why;
                back = Path.Corners(t.name, new[] { new KeyValuePair<V, double>(q0, g1), new KeyValuePair<V, double>(q, h1) }, radius, plan.limits.ramp, out why); if (back == null) return why;
                // Pillars are looked for at every step. Between the roads below there may be 3 m for one, so the steps are counted from the middle, and not from the ends, which go along with the ramps: both ends lie a little further out for that.
                if (round == 0) { double first = s0 - into.Length, last = s1 + back.Length; from -= first - Math.Floor(first / t.step + 1e-6) * t.step; to += Math.Ceiling(last / t.step - 1e-6) * t.step - last; }
            }
            int n = Math.Max(1, (int)Math.Round((s1 - s0) / t.step)); var line = into.p.Concat(Enumerable.Range(1, n - 1).Select(i => t.At(s0 + (s1 - s0) * i / n, out _))).Concat(back.p).ToList();
            var r = Track.Through(t.name, Kind.Ramp, line, t.step); double turn = 2 * Math.PI * Math.Round((g0 - r.heading[r.Index(into.Length)]) / (2 * Math.PI));
            for (int i = 0; i < r.Count; i++) r.heading[i] += turn; r.heading[0] = g0 + Track.Wrap(h0 - g0); r.heading[r.Count - 1] = g1 + Track.Wrap(h1 - g1);
            // The ramps that are there know this track, and their places along it stay the same.
            t.radius = Math.Min(t.radius, Math.Min(into.radius, back.radius)); t.rough = into.rough + back.rough; t.turned = into.turned + back.turned + Math.Abs(g1 - g0);
            t.p = r.p; t.heading = r.heading; t.step = r.step; t.first = s0 - into.Length; plan.Attach(t, host, a, host, b); return null;
        }

        /// <summary>How far along the highway a place lies, also beyond its ends, where it goes on straight: Solver.Judge says that it is too short then, and by how much.</summary>
        private static double Along(Track host, V at)
        {
            double s = host.Nearest(at); if (s > host.first + 1 && s < host.Last - 1) return s; V end = host.At(s, out double h); return s + (at - end).Dot(V.Along(h));
        }
    }
}
