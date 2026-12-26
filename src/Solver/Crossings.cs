using System;
using System.Collections.Generic;
using System.Linq;
using Line = System.Collections.Generic.KeyValuePair<RampSolver.V, double>;

namespace RampSolver
{
    /// <summary>
    /// Two highways cross. Every right turn is an outer ramp. Every left turn is a loop (to the right all the way round), a flyover (over the
    /// middle) or a sweep (around the middle), and the well-known types are just different choices of those four.
    /// The four quarters: left turn i, when it is a loop, lies in the quarter of right turn 3 - i.
    /// </summary>
    internal static class Crossings
    {
        private static readonly Knob
            s_Loop = new Knob("loop_radius", 50, 65, 90, "bend of the loops"),
            s_Stretch = new Knob("loop_stretch", 0, 0, 140, "straight in the middle of the loops, which moves them away from the crossing"),
            s_Outer = new Knob("outer_radius", 80, 160, 260, "bend of the outer ramps"),
            s_Fly = new Knob("flyover_radius", 100, 180, 320, "bend of the flyovers"),
            s_Lead = new Knob("flyover_lead", 0, 60, 260, "straight before and after a flyover's bend"),
            s_Swing = new Knob("swing", 0, 8, 45, "degrees that a flyover first turns away from the highway"),
            s_SwingR = new Knob("swing_radius", 140, 220, 360, "bend of that first turn"),
            s_LongLead = new Knob("flyover_lead", 20, 160, 320, s_Lead.about),
            s_Sweep = new Knob("sweep_radius", 110, 170, 260, "bend around the middle"),
            s_SweepLead = new Knob("sweep_lead", 0, 60, 200, "straight before and after the sweep"),
            s_SweepSwing = new Knob("swing", 20, 42, 65, "degrees that a sweep first turns away from the highway"),
            s_OwnSwing = new Knob("sweep_swing", 20, 42, 65, s_SweepSwing.about),
            s_Split = new Knob("split", 70, 110, 190, "from the exit to where a two-lane ramp splits"),
            s_Share = new Knob("shared_exits", 1, 1, 1, "1: an outer ramp and a flyover share one two-lane exit, 0: each has its own") { whole = true, least = 0 };

        /// <summary>
        /// On a slant some mixes only fit with outer ramps that leave the highway more than a kilometre before the crossing, up to where the road ends. Nobody means that
        /// when changing one ramp.
        /// </summary>
        private const double kFurthest = 1200;

        /// <summary>The settings that only the types of Mixed have: where flyovers and sweeps meet in one interchange, each kind keeps its own swing.</summary>
        internal static readonly Knob[] Extra = { s_OwnSwing };

        public static IEnumerable<Recipe> All()
        {
            yield return New("Cloverstack", "two loops and two flyovers", new[] { "LFLF", "FLFL" }, s_Loop, s_Stretch, s_Outer, s_Fly, s_Lead, s_Swing, s_SwingR, s_Split, s_Share);
            yield return New("Stack", "four flyovers", new[] { "FFFF" }, s_Outer, s_Fly, s_LongLead, s_Swing, s_SwingR, s_Split, s_Share);
            yield return New("Turbine", "four ramps that sweep around the middle, on few levels", new[] { "SSSS" }, s_Outer, s_Sweep, s_SweepLead,
                s_SweepSwing, s_SwingR, s_Split, s_Share);
            yield return New("Three flyovers and a loop", "for a corner with less room", new[] { "LFFF", "FLFF", "FFLF", "FFFL" }, s_Loop, s_Stretch, s_Outer, s_Fly, s_Lead, s_Swing, s_SwingR, s_Split, s_Share);
            // One interchange with two presets: with and without the roads beside the highways.
            var beside = new[] { Collector.Roads, Collector.Lanes, Collector.Gap, Collector.Lead };
            var leaf = New("Cloverleaf", "four loops, traffic weaves between them", new[] { "LLLL" }, new[] { s_Loop, s_Stretch, s_Outer }.Concat(beside).ToArray());
            leaf.weaves = true;
            yield return leaf;
            leaf = New("Cloverleaf with C-D roads", "four loops, and traffic weaves on roads of its own beside the highways", new[] { "LLLL" }, new[] { s_Loop, s_Stretch, s_Outer }.Concat(beside.Select(k => k.name == Collector.kRoads ? new Knob(k.name, k.from, 3, k.to, k.about) { whole = true, hard = true, preset = true } : k)).ToArray());
            leaf.named = true;
            yield return leaf;
        }

        /// <summary>
        /// Two highways whose left turns are chosen one by one, see Mixed. Two loops side by side weave: traffic from one crosses the traffic to the other.
        /// </summary>
        internal static Recipe Mix(string name, string lefts)
        {
            bool loops = lefts.IndexOf('L') >= 0, flyovers = lefts.IndexOf('F') >= 0, sweeps = lefts.IndexOf('S') >= 0; var knobs = new List<Knob>();
            if (loops) knobs.AddRange(new[] { s_Loop, s_Stretch }); knobs.Add(s_Outer); if (flyovers) knobs.AddRange(new[] { s_Fly, loops || sweeps ? s_Lead : s_LongLead }); if (sweeps) knobs.AddRange(new[] { s_Sweep, s_SweepLead, s_OwnSwing });
            if (flyovers || sweeps) { if (flyovers) knobs.Add(s_Swing); knobs.AddRange(new[] { s_SwingR, s_Split, s_Share }); }
            return new Recipe { name = name, about = "two highways whose left turns have ramps of their own kind", joins = "cross", weaves = Mixed.Beside(lefts) > 0, knobs = knobs.ToArray(), build = (s, k) =>
            {
                var b = Build(name, s, k, lefts, s_OwnSwing.name); var far = b.plan?.mouths.FirstOrDefault(m => Math.Abs(m.station) > kFurthest);
                return far == null ? b : FormattableString.Invariant($"{far.ramp.name}: has to go {Math.Abs(far.station):0} m out to get around the others, and {kFurthest:0} m is the most");
            } };
        }
        /// <summary>The kinds of the left turns of each type, for each of its values of "corners".</summary>
        internal static readonly Dictionary<string, string[]> Lefts = new Dictionary<string, string[]>();

        /// <summary>lefts: for each left turn a Loop, a Flyover or a Sweep. Where there are several, they put the loops in different corners, and the search picks.</summary>
        private static Recipe New(string name, string about, string[] lefts, params Knob[] knobs)
        {
            Lefts[name] = lefts; if (lefts.Length > 1) knobs = knobs.Concat(new[] { new Knob("corners", 0, 0, lefts.Length - 1, "which corners the loops are in, counted from 0") { whole = true } }).ToArray();
            return new Recipe { name = name, about = about, joins = "cross", knobs = knobs, build = (s, k) => Build(name, s, k, lefts[lefts.Length > 1 ? (int)k("corners") : 0], roads: knobs.Any(x => x.name == Collector.kRoads) ? (int)k(Collector.kRoads) : 0) };
        }

        internal static Built Build(string name, Site site, Func<string, double> k, string lefts, string sweepSwing = "swing", int roads = 0)
        {
            var plan = site.Begin(name);
            var b = site.b; double t = site.Angle;
            if (t > Math.PI) { b = Ends.Turned(b); t -= Math.PI; }
            Track[] A = site.Carriageways(site.a, plan, 0), B = site.Carriageways(b, plan, 1);
            double u = Math.PI - t, deg = Math.PI / 180; string why;
            Track an = A[0], ax = A[1], be = B[0], bw = B[1];
            var beside = new List<(Track road, Track host)>(); int lanes = roads > 0 ? (int)k("cd_lanes") : 0;
            Func<Track, bool, Track> side = (host, has) => { if (!has) return host; var r = Collector.Begin(plan, host, lanes, k); beside.Add((r, host)); return r; };
            // Turned round it is still the second highway.
            bool one = (roads & 1) != 0, two = (roads & 2) != 0; an = side(an, one); ax = side(ax, one); be = side(be, two); bw = side(bw, two); if (lefts == "LLLL") plan.weaves = roads != 3;
            var right = new[] { (an, be, -t), (be, ax, -u), (ax, bw, -t), (bw, an, -u) };
            var left = new[] { (an, bw, u), (bw, ax, t), (ax, be, u), (be, an, t) };
            var made = new Track[4];
            for (int i = 0; i < 4; i++)
            {
                var (from, to, turn) = left[i]; string n = "left" + (i + 1);
                if (lefts[i] == 'L')
                {
                    double r = k(Solver.One("loop_radius", n));
                    made[i] = plan.Fit(n, from, to, turn - 2 * Math.PI, Loop(r, k("loop_stretch"), turn - 2 * Math.PI), r * 1.3 + 20, -r * 1.3 - 20, 0.5, out why);
                    if (made[i] != null && !(plan.Out(made[i]).station > 0 && plan.In(made[i]).station < 0)) return $"{n}: the loop does not fit in its corner";
                    // At a slant the loop would part from the road beside its highway right where the other one crosses: no room there for a node, a pillar or the mouth of a tunnel.
                    if (made[i] != null && from.collector && to.collector && Math.Min(Off(to, made[i].p[0]), Off(from, made[i].p[made[i].Count - 1])) < (from.width + to.width) / 4 + plan.limits.lane + kBridge) return $"{n}: the loop begins right beside the crossing";
                }
                else
                {
                    bool sweep = lefts[i] == 'S';
                    double r = k(Solver.One(sweep ? "sweep_radius" : "flyover_radius", n)), lead = k(sweep ? "sweep_lead" : "flyover_lead"), swing = k(sweep ? sweepSwing : "swing") * deg, r1 = k("swing_radius");
                    var parts = new List<Part>();
                    if (swing > 0.03) parts.Add(Part.Bend(-swing, r1));
                    parts.Add(Part.Straight(lead)); parts.Add(Part.Rest(r)); parts.Add(Part.Straight(lead));
                    if (swing > 0.03) parts.Add(Part.Bend(-swing, r1));
                    double far = r + lead + r1 * Math.Sin(swing) + 60;
                    made[i] = plan.Fit(n, from, to, turn, parts, -far, far, 0, out why);
                    if (made[i] != null)
                    {
                        if (!(plan.Out(made[i]).station < 0 && plan.In(made[i]).station > 0)) return $"{n}: leaves after the crossing";
                        double ra = plan.Rank(from, 0) + 0.01 + i * 0.001, rb = plan.Rank(to, 0) + 0.01 + i * 0.001, high = 2 + i % 2 + 0.1 * i;
                        // A sweep goes under the road it does not yet belong to, and over the one it has left.
                        if (sweep) plan.ranks[n] = (x, q) => q < x.Count / 2 ? ra : rb; else plan.ranks[n] = (x, q) => high;
                    }
                }
                if (made[i] == null) return why;
            }
            for (int i = 0; i < 4; i++)
            {
                var (from, to, turn) = right[i]; string n = "right" + (i + 1);
                Track fa = null, fb = null;
                for (int j = 0; j < 4; j++) if (lefts[j] != 'L') { if (left[j].Item1 == from) fa = made[j]; if (left[j].Item2 == to) fb = made[j]; }
                bool share = !site.given.TryGetValue("shared_exits", out var g) || g[0] >= 0.5;
                if (!share) fa = fb = null;
                var around = made.Where(m => m != fa && m != fb).ToList(); if (fa != null) around.Add(fa); if (fb != null) around.Add(fb);
                Func<string, double> least = what => site.given.TryGetValue(Solver.One(what, n), out var own) || site.given.TryGetValue(what, out own) ? own[0] : 0;
                // Both ends shared saves the most room. Where the shapes do not allow it, one end, or none, gets its own place on the highway.
                Track r = null; string first = null;
                foreach (int way in new[] { 3, 2, 1, 0 })
                {
                    Track sa = (way & 2) != 0 ? fa : null, sb = (way & 1) != 0 ? fb : null;
                    if (way != 0 && sa == null && sb == null || way == 3 && (fa == null || fb == null)) continue;
                    double split = sa == null && sb == null ? 0 : k("split"), radius = k(Solver.One("outer_radius", n)), wanted = least(Settings.kOuter);
                    // First where it was asked to run, or the nearest place to it that works. Without that, as close around the others as it can.
                    if (wanted > 0) foreach (double off in s_Near) if ((r = Outer(plan, n, from, to, turn, radius, sa, sb, split, around, wanted + off, least(Settings.kOuterRun), out _)) != null) break;
                    if (r == null) { r = Outer(plan, n, from, to, turn, radius, sa, sb, split, around, 0, 0, out string no); first = first ?? no; }
                    if (r != null) break;
                }
                if (r == null) return first;
            }
            foreach (var x in beside) { string no = Collector.Finish(plan, x.road, x.host, k); if (no != null) return no; }
            Func<Track, string> of = x => x.collector ? x.name.Substring(Collector.kName.Length) : x.name;
            for (int i = 0; i < 4; i++) { plan.ways.Add($"{of(right[i].Item1)} to {of(right[i].Item2)}"); plan.ways.Add($"{of(left[i].Item1)} to {of(left[i].Item2)}"); }
            return plan;
        }

        internal static Part[] Loop(double r, double stretch, double turn) => stretch < 5 ? new[] { Part.Rest(r) } : new[] { Part.Bend(turn / 2, r), Part.Straight(stretch), Part.Rest(r) };

        /// <summary>So far from the border of the road that crosses begins a loop between two roads beside highways.</summary>
        private const double kBridge = 15;
        private static double Off(Track t, V at) => (t.At(t.Nearest(at), out _) - at).Length;

        /// <summary>How soon after leaving the highway a ramp can split, for an outer ramp that is asked to run further out.</summary>
        private const double kSplit = 60;
        private static readonly double[] s_Asides = { 14, 24, 40, 65 }, s_Bends = { 1.6, 1, 0.6, 0.4 }, s_Near = { 0, 4, -4, 9, -9, 16, -16, 26, -26, 40, -40 };

        /// <summary>
        /// A right turn on the outside of everything in its corner. fa, fb: the ramps it splits from and merges into, or null for the highway itself.
        /// </summary>
        internal static Track Outer(Plan plan, string name, Track from, Track to, double turn, double radius, Track fa, Track fb, double split, IList<Track> around, double wanted, double run, out string why)
        {
            why = null; var l = plan.limits;
            from.At(0, out double h0); double m = h0 + turn / 2; V axis = V.Right(m);
            // How far out it crosses the middle of its corner.
            Func<Track, double> Out = t => { V along = V.Along(m), mid = t.p[0]; foreach (var q in t.p) if (Math.Abs(q.Dot(along)) < Math.Abs(mid.Dot(along))) mid = q; return mid.Dot(axis); };
            Func<Track, double, double, bool> done = (t, far, at) =>
            {
                if (at == 0) at = Out(t); if (Math.Abs(at - wanted) > 1 && wanted > 0) return false;
                plan.ramps[Solver.One(Settings.kOuter, name)] = at; plan.ramps[Solver.One(Settings.kOuterRun, name)] = far; return true;
            };
            if (fa == null && fb == null)
                foreach (double r in new[] { radius, radius * 1.4, radius * 0.7, l.ramp })
                {
                    var t = plan.Fit(name, from, to, turn, new[] { Part.Rest(Math.Max(l.ramp, r)) }, -r, r, 0.1, out why);
                    if (t == null) continue;
                    if (plan.Out(t).station < -40 && plan.In(t).station > 40 && Free(t, around, from, to) && Apart(plan, t) && done(t, 0, 0)) return t;
                    Drop(plan, t); why = $"{name}: no room beside the other ramps";
                }
            double reach = 0; // of what it has to go around, along the middle of its corner
            foreach (var t in around) { var at = t.p.Select(q => q.Dot(axis)).ToArray(); double side = t.p.Average(q => q.Dot(axis)); if (side > 0) reach = Math.Max(reach, at.Max()); }
            Track a = fa ?? from, b = fb ?? to;
            foreach (double way in new[] { 0.0, 1.0, 1.25, 1.55 })
            {
                double sa = fa != null ? split * way : 0, sb = fb != null ? fb.Last - split * way : 0;
                if (way == 0) { sa = fa != null ? split : 0; sb = fb != null ? fb.Last - split : 0; }
                foreach (double more in new[] { 0.0, 60, 140, 240, 380 })
                {
                    double far = Math.Max(run > 0 ? run : (wanted - 14) / Math.Max(0.3, Math.Cos(turn / 2)) + 160, reach / Math.Max(0.3, Math.Cos(turn / 2)) + 160 + more);
                    if (fa == null) sa = -far; if (fb == null) sb = far;
                    Track t = null;
                    if (way == 0)
                    {
                        t = plan.Link(name, a, sa, b, sb, null, new[] { radius * 3 }, l.ramp, 0.1, out why);
                        // Further out it is the same shape, only larger. Where it splits from another ramp, that is closer to the highway then.
                        double size = radius * 3;
                        for (int i = 0; i < 10 && t != null && wanted > 0 && Math.Abs(Out(t) - wanted) > 0.5; i++)
                        {
                            double by = wanted / Out(t), step = (wanted - Out(t)) / Math.Max(0.3, Math.Cos(turn / 2)); Drop(plan, t); size *= by; far *= by;
                            sa = fa == null ? -far : Math.Max(kSplit, sa - step); sb = fb == null ? far : Math.Min(fb.Last - kSplit, sb + step); t = plan.Link(name, a, sa, b, sb, null, new[] { size }, l.ramp, 0.1, out why);
                        }
                    }
                    else foreach (double aside in wanted > 0 ? s_Bends : s_Asides)
                    {
                        double line = wanted > 0 ? wanted : reach + aside, bend = radius * (wanted > 0 ? aside : 1.6);
                        t = plan.Link(name, a, sa, b, sb, new[] { new Line(axis * line, m) }, new[] { bend, bend }, l.ramp, 0.1, out why);
                        if (t == null) continue;
                        if (Free(t, around, a, b) && Apart(plan, t) && done(t, far, line)) return t;
                        Drop(plan, t); t = null; why = $"{name}: no room beside the other ramps";
                    }
                    if (t != null) { if (Free(t, around, a, b) && Apart(plan, t) && done(t, far, 0)) return t; Drop(plan, t); why = $"{name}: no room beside the other ramps"; }
                    if (fa != null && fb != null) break;
                }
            }
            return null;
        }

        /// <summary>Its own exit and entry are far enough from the others on the highway, the exit before every entry and the entry after every exit.</summary>
        private static bool Apart(Plan plan, Track t)
        {
            foreach (var m in plan.mouths) if (m.ramp == t && (m.host.kind == Kind.Main || m.host.collector)) foreach (var o in plan.mouths) if (o != m && o.host == m.host && o.side == m.side && (Math.Abs(o.station - m.station) < (o.leaves == m.leaves ? 120 : 20) || o.leaves != m.leaves && o.station < m.station == m.leaves)) return false;
            return true;
        }

        internal static void Drop(Plan plan, Track t) { plan.tracks.Remove(t); plan.mouths.RemoveAll(m => m.ramp == t); plan.joints.RemoveAll(j => j.names[0] == t.name); }

        /// <summary>It touches none of these, except the ones it splits from or merges into, near its ends.</summary>
        private static bool Free(Track t, IEnumerable<Track> others, Track a, Track b)
        {
            foreach (var o in others)
            {
                double near = (t.width + o.width) / 2 + 3; int skip = o == a || o == b ? (int)(90 / t.step) : 0;
                for (int i = o == a ? skip : 0; i < t.Count - (o == b ? skip : 0); i += 2)
                    for (int j = 0; j < o.Count; j += 2) { var d = t.p[i] - o.p[j]; if (d.x < near && d.x > -near && d.z < near && d.z > -near && d.Length < near) return false; }
            }
            return true;
        }
    }
}
