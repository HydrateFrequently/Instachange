using System;
using System.Collections.Generic;
using System.Linq;
using Line = System.Collections.Generic.KeyValuePair<RampSolver.V, double>;

namespace RampSolver
{
    /// <summary>
    /// A diamond whose highway runs between two streets of its own, one on each side: frontage roads. They cross the road, and the ramps lead to them instead of to the road.
    /// After the types L-4 to L-6 of California's Highway Design Manual, figure 502.2. Worked out for one side of the highway, and once more for the other, as in Roads.
    /// </summary>
    internal static class Frontage
    {
        internal const string kName = "Diamond with frontage roads", kRamps = "frontage_ramps", kRoad = "frontage ";
        /// <summary>What the ramps do, see s_Ramps.</summary>
        private const int kSlip = 1, kStreet = 2, kHook = 3;
        private const double kPi = Math.PI;
        /// <summary>The least from where a ramp has merged to the junction with the road, for the lanes to sort themselves. And from a hook to that junction: the manual has 122 m from a ramp to the next junction.</summary>
        private const double kSort = 70, kNext = 122;
        /// <summary>By how much a hook's end leans from a right angle to its street, so that its two ramps lie apart there. The straight before that street, and its tightest bend, both 46 m in the manual.</summary>
        private const double kLean = 28 * kPi / 180, kStop = 46, kTight = 46;
        /// <summary>The angle at which a ramp comes to the junction, seen from the street beside it: five roads meet there, and the game needs room between them.</summary>
        private const double kBetween = 42 * kPi / 180;

        internal static Recipe Make() => new Recipe
        {
            name = kName, about = "a street on each side of the highway, and ramps between those and the highway", joins = "road", named = true, least = 65, most = 115, build = Build, knobs = new[]
            {
                new Knob("reach", 260, 330, 620, "from the crossing to where the outer ramps leave and join the highway"),
                new Knob("road_distance", 55, 75, 160, "from the crossing to where the streets beside the highway cross the road"),
                new Knob(kRamps, kSlip, kSlip, kHook, "1: the ramps merge into one-way streets, 2: they end where one-way streets cross the road, 3: they hook into two-way streets") { whole = true, hard = true, preset = true },
                new Knob("hook_radius", kTight, 50, 90, "with hooks, the bend before the street") { street = true, least = 30 }
            }
        };

        private static Built Build(Site site, Func<string, double> k)
        {
            var plan = Roads.Begin(site, kName, out var halves); int ramps = (int)Math.Round(k(kRamps)); double j = k("road_distance"); var l = plan.limits; bool both = ramps == kHook; string why;
            var road = halves[0].road; double most = Math.Min(-road.first, road.Last) - 40; if (j > most) return FormattableString.Invariant($"{kName}: the road is {j - most:0} m too short for the streets beside the highway");
            Roads.Lay(plan, site, road, "road", road.first, road.Last);
            foreach (var h in halves)
            {
                // The street lies beside its carriageway all along, also where that bends.
                var host = h.host; V cross = h.road.At(-j, out _); double b = host.Nearest(cross), right = (cross - host.At(b, out _)).Length, width = both ? site.roadWidth : l.wayWidth, clear = host.width / 2 + width / 2 + 10;
                if (right < clear) return FormattableString.Invariant($"road_distance has to be at least {(clear - right) / Math.Sin(h.angle) + j:0} m, or the streets lie on the highway");
                var line = host.Beside(h.Name("frontage"), right, false); double at = line.Nearest(cross); double far = k("reach") + 150; var parts = new[] { Exact(line, Math.Min(line.first + 5, at - far), at), Exact(line, at, Math.Max(line.Last - 5, at + far)) }; // also beside a highway that is too short, so that there is something to see
                for (int i = 0; i < 2; i++) { var t = parts[i]; t.name = h.Name("frontage") + (i == 0 ? " in" : " out"); t.kind = Kind.Road; t.y = t.floor = null; t.width = width; t.lanes = both ? Math.Max(1, (int)((width - 4) / 3.5)) : (int)l.wayLanes; t.twoWay = both; plan.Add(t, 2); }
                plan.lights.Add(cross); string off = h.Name("off"), on = h.Name("on");
                why = ramps == kSlip ? Slips(plan, h, parts, k, off, on, b) : ramps == kStreet ? Ends(plan, h, k, cross, off, on, b) : Hooks(plan, h, parts[0], k, cross, off, on, right); if (why != null) return why;
                var names = new List<string> { "road", parts[0].name, parts[1].name }; if (ramps == kStreet) names.AddRange(new[] { off, on }); plan.Join(cross, 45, names.ToArray());
                foreach (var t in parts) plan.ways.Add((t == parts[0] ? t.name : host.name) + " to " + (t == parts[0] ? host.name : t.name));
            }
            return plan;
        }

        /// <summary>A part of a line that begins and ends right there, and not at the next of its places.</summary>
        private static Track Exact(Track line, double from, double to)
        {
            int n = Math.Max(4, (int)Math.Round((to - from) / line.step)); var t = Track.Through(line.name, Kind.Road, Enumerable.Range(0, n + 1).Select(i => line.At(from + (to - from) * i / n, out _)).ToList(), (to - from) / n);
            t.first = from; double turn = line.heading[line.Index(from)]; turn = 2 * kPi * Math.Round((turn - t.heading[0]) / (2 * kPi)); for (int i = 0; i < t.Count; i++) t.heading[i] += turn; return t;
        }

        /// <summary>One ramp from the highway into the street before the road, and one from the street to the highway behind it. Both run straight from one to the other, on its left side.</summary>
        private static string Slips(Plan plan, Roads.Half h, Track[] street, Func<string, double> k, string off, string on, double b)
        {
            string why;
            foreach (bool leaves in new[] { true, false })
            {
                var t = street[leaves ? 0 : 1]; string name = leaves ? off : on; int way = leaves ? -1 : 1, lanes = plan.limits.RampLanes; double s = b + way * k(Solver.One("reach", name)); Track ramp;
                // Straight over at the angle of the joints, or, where the highway bends, as nearly so as it can be.
                V p; double g; if (leaves) plan.Start(h.host, s, Side.Right, out p, out g, lanes); else plan.Stop(h.host, s, Side.Right, out p, out g, lanes);
                double near = t.Nearest(p), beside = plan.Aside(t, lanes), over = ((t.At(near, out _) - p).Length - beside) / Math.Tan(plan.limits.stubAngle), q = near - way * over, room = leaves ? t.Last - q : q - t.first;
                if (room < kSort) return FormattableString.Invariant($"{name}: {kSort - room:0} m too little room before the road, take a larger reach");
                V e; double f; if (leaves) plan.Stop(t, q, Side.Left, out e, out f, lanes); else plan.Start(t, q, Side.Left, out e, out f, lanes);
                V line = leaves ? e - p : p - e; double straight = Math.Atan2(line.z, line.x);
                if (Math.Abs(Track.Wrap(straight - f)) < 0.002 && Math.Abs(Track.Wrap(straight - g)) < 0.002) { ramp = plan.Wide(Path.Lay(name, leaves ? p : e, leaves ? g : f, new[] { Part.Straight(line.Length) }, 0), lanes); plan.Lay(ramp, leaves ? h.host : t, leaves ? s : q, leaves ? t : h.host, leaves ? q : s, 0.5, leaves ? Side.Right : Side.Left, leaves ? Side.Left : Side.Right); }
                else { ramp = plan.Reach(name, h.host, s, leaves, new[] { new Line(e, f) }, new[] { 400.0 }, plan.limits.ramp, 0.5, out why, slide: 60); if (ramp == null) return why; plan.mouths.Add(new Mouth { ramp = ramp, host = t, station = q, leaves = !leaves, side = Side.Left }); plan.Join(ramp); }
            }
            return null;
        }

        /// <summary>The ramps of a plain diamond, that come to the junction between the road and the street.</summary>
        private static string Ends(Plan plan, Roads.Half h, Func<string, double> k, V cross, string off, string on, double b)
        {
            double g = h.Along(b), least = plan.limits.ramp;
            if (plan.Reach(off, h.host, b - k(Solver.One("reach", off)), true, new[] { new Line(cross, g - kBetween) }, new[] { 220.0 }, least, 0.5, out string why) == null) return why;
            return plan.Reach(on, h.host, b + k(Solver.One("reach", on)), false, new[] { new Line(cross, g + kBetween) }, new[] { 220.0 }, least, 0.5, out why) == null ? why : null;
        }

        /// <summary>Both ramps end at one place of the street before the road, each with a bend of nearly a right angle and a straight.</summary>
        private static string Hooks(Plan plan, Roads.Half h, Track street, Func<string, double> k, V cross, string off, string on, double right)
        {
            double r0 = k(Solver.One("hook_radius", off)), r1 = k(Solver.One("hook_radius", on)), turn = kPi / 2 - kLean, tan = Math.Tan(plan.limits.stubAngle);
            // How far beside the highway the bend and the straight reach. What is left of the way to it the ramp comes at the angle of its joint.
            double need = Math.Max(r0, r1) * Path.Tangent(turn) * Math.Sin(turn) + kStop * Math.Sin(turn) + h.host.width / 2 + 16; if (right < need) return FormattableString.Invariant($"the hooks have {need - right:0} m too little room beside the highway, take a larger road_distance");
            Func<double, double> back = r => { double corner = kStop + r * Path.Tangent(turn), beside = right - corner * Math.Sin(turn) - plan.Aside(h.host, plan.limits.RampLanes); return corner * Math.Cos(turn) + Math.Max(beside, 0) / tan; };
            double at = street.Last - Math.Max(kNext, k(Solver.One("reach", off)) - back(r0)), b; V q = street.At(at, out double g); double a = g - turn, c = g + turn; b = h.host.Nearest(q);
            if (plan.Reach(off, h.host, b - back(r0), true, new[] { new Line(q, a) }, new[] { r0 }, Math.Min(r0, plan.limits.ramp), 0.5, out string why, slide: 120) == null) return why;
            // Both end at one place of the street, so a size of its own only says where along the highway the entry joins it: pulled away from the crossing sooner, as far as its bend leaves room, and else later.
            string one = Solver.One("reach", on); double own = k(one) - k("reach"), usual = b + back(r1); var ramp = plan.Reach(on, h.host, usual - own, false, new[] { new Line(q, c) }, new[] { r1 }, Math.Min(r1, plan.limits.ramp), 0.5, out why, slide: 120); if (ramp == null) return why;
            if (Math.Abs(own) > 0.05) plan.ramps[one] = k("reach") + usual - h.host.Nearest(ramp.At(ramp.Last, out _));
            plan.Join(q, 40, street.name, off, on); return null;
        }
    }
}
