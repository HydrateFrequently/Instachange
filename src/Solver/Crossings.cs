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
            // The flyovers of a Stack bend far wider where they lie side by side through the middle.
            s_WideFly = new Knob("flyover_radius", 100, 180, 500, s_Fly.about),
            s_Middle = new Knob(kMiddle, 0, 0, 100, "percent: 0 leads all flyovers through the middle, those for opposite directions side by side, and the more, the wider they leave it open") { hard = true, preset = true },
            s_Gap = new Knob(kGap, 50, 66, 90, "between two flyovers for opposite directions where they lie side by side in the middle") { least = 40 },
            // Beside other kinds of ramps a flyover has it only when it came from a Stack, and flyover_lead without it.
            s_OwnMiddle = new Knob(kMiddle, kNone, kNone, 100, s_Middle.about) { hard = true, preset = true, rare = true },
            s_OwnGap = new Knob(kGap, s_Gap.from, s_Gap.usual, s_Gap.to, s_Gap.about) { least = s_Gap.least, rare = true },
            s_Sweep = new Knob("sweep_size", 160, 190, 400, "from the middle to where the sweeps cross the highways") { least = 130, gives = true },
            s_SweepRound = new Knob("sweep_roundness", 10, 30, 100, "percent: 0 makes each sweep a long oval loop, 100 lays them on nearly one circle around the middle") { least = 0, high = 50, hard = true, gives = true },
            s_SweepSwing = new Knob("swing", 16, 22, 65, "degrees that a sweep first turns away from the highway, or less where it would get too far away") { least = 10, gives = true },
            // Beside flyovers and loops the sweeps need more room.
            s_OwnSweep = new Knob("sweep_size", 228, 240, 400, s_Sweep.about) { least = 130, gives = true },
            s_OwnRound = new Knob("sweep_roundness", 0, 50, 100, s_SweepRound.about) { hard = true, preset = true, gives = true },
            s_OwnSwing = new Knob("sweep_swing", 10, 22, 65, s_SweepSwing.about) { least = 10, gives = true },
            s_Split = new Knob("split", 70, 110, 190, "from the exit to where a two-lane ramp splits"),
            s_Share = new Knob("shared_exits", 1, 1, 1, "1: an outer ramp and a flyover share one two-lane exit, 0: each has its own") { whole = true, least = 0 };

        /// <summary>
        /// On a slant some mixes only fit with outer ramps that leave the highway more than a kilometre before the crossing, up to where the road ends. Nobody means that
        /// when changing one ramp.
        /// </summary>
        private const double kFurthest = 1200;

        /// <summary>The settings that only the types of Mixed have: where flyovers and sweeps meet in one interchange, each kind keeps its own swing.</summary>
        internal static readonly Knob[] Extra = { s_OwnSwing, s_OwnMiddle };

        public static IEnumerable<Recipe> All()
        {
            yield return New("Cloverstack", "two loops and two flyovers", new[] { "LFLF", "FLFL" }, s_Loop, s_Stretch, s_Outer, s_Fly, s_Lead, s_Swing, s_SwingR, s_Split, s_Share);
            var stack = New(kStack, "four flyovers", new[] { "FFFF" }, s_Outer, s_WideFly, s_Middle, s_Gap, new Knob("swing", 0, 8, 30, s_Swing.about), s_SwingR, s_Split, s_Share); stack.shapes = kMiddle; stack.second = kJump;
            yield return stack;
            yield return New("Turbine", "four ramps that sweep around the middle, on few levels", new[] { "SSSS" }, s_Outer, s_Sweep, s_SweepRound,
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
            if (loops) knobs.AddRange(new[] { s_Loop, s_Stretch }); knobs.Add(s_Outer); if (flyovers) knobs.AddRange(new[] { s_Fly, loops || sweeps ? s_Lead : s_LongLead, s_OwnMiddle, s_OwnGap }); if (sweeps) knobs.AddRange(new[] { s_OwnSweep, s_OwnRound, s_OwnSwing });
            if (flyovers || sweeps) { if (flyovers) knobs.Add(s_Swing); knobs.AddRange(new[] { s_SwingR, s_Split, s_Share }); }
            return new Recipe { name = name, about = "two highways whose left turns have ramps of their own kind", joins = "cross", weaves = Mixed.Beside(lefts) > 0, knobs = knobs.ToArray(), build = (s, k) =>
            {
                var b = Build(name, s, k, lefts, s_OwnSwing.name, middle: flyovers && k(kMiddle) > kNone); var far = b.plan?.mouths.FirstOrDefault(m => Math.Abs(m.station) > kFurthest);
                return far == null ? b : FormattableString.Invariant($"{far.ramp.name}: has to go {Math.Abs(far.station):0} m out to get around the others, and {kFurthest:0} m is the most");
            } };
        }
        /// <summary>The kinds of the left turns of each type, for each of its values of "corners".</summary>
        internal static readonly Dictionary<string, string[]> Lefts = new Dictionary<string, string[]>();

        /// <summary>lefts: for each left turn a Loop, a Flyover or a Sweep. Where there are several, they put the loops in different corners, and the search picks.</summary>
        private static Recipe New(string name, string about, string[] lefts, params Knob[] knobs)
        {
            Lefts[name] = lefts; if (lefts.Length > 1) knobs = knobs.Concat(new[] { new Knob("corners", 0, 0, lefts.Length - 1, "which corners the loops are in, counted from 0") { whole = true } }).ToArray();
            return new Recipe { name = name, about = about, joins = "cross", knobs = knobs, build = (s, k) => Build(name, s, k, lefts[lefts.Length > 1 ? (int)k("corners") : 0], middle: knobs.Any(x => x.name == kMiddle), roads: knobs.Any(x => x.name == Collector.kRoads) ? (int)k(Collector.kRoads) : 0) };
        }

        internal static Built Build(string name, Site site, Func<string, double> k, string lefts, string sweepSwing = "swing", int roads = 0, bool middle = false)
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
            var made = new Track[4]; plan.later = true; var bends = new List<double>(); var swings = new List<double>();
            for (int i = 0; i < 4; i++)
            {
                var (from, to, turn) = left[i]; string n = "left" + (i + 1);
                if (lefts[i] == 'L')
                {
                    double r = k(Solver.One("loop_radius", n));
                    made[i] = plan.Fit(n, from, to, turn - 2 * Math.PI, Loop(r, k("loop_stretch"), turn - 2 * Math.PI), r * 1.3 + 20, -r * 1.3 - 20, 0.5, out why, lanes: 1);
                    if (made[i] != null && !(plan.Out(made[i]).station > 0 && plan.In(made[i]).station < 0)) return $"{n}: the loop does not fit in its corner";
                    // At a slant the loop would part from the road beside its highway right where the other one crosses: no room there for a node, a pillar or the mouth of a tunnel.
                    if (made[i] != null && from.collector && to.collector && Math.Min(Off(to, made[i].p[0]), Off(from, made[i].p[made[i].Count - 1])) < (from.width + to.width) / 4 + plan.limits.lane + kBridge) return $"{n}: the loop begins right beside the crossing";
                }
                else
                {
                    bool sweep = lefts[i] == 'S';
                    double r, lead, swing = k(sweep ? sweepSwing : "swing") * deg, r1 = k("swing_radius");
                    if (!sweep)
                    {
                        r = k(Solver.One("flyover_radius", n));
                        if (!middle) lead = k("flyover_lead"); else
                        {
                            Lead(plan, from, to, turn, k(Solver.One(kMiddle, n)) < kJump ? -k(kGap) / 2 : Aside(k(Solver.One(kMiddle, n)), turn), ref r, r1, ref swing, out lead);
                            // On a slant the sharper turns need bends of a kilometre for that. Held or asked for it is made, and with a size to reach, but nothing begins so large.
                            if (r > kBegins && !site.given.ContainsKey(kMiddle) && !site.given.ContainsKey(Settings.kSize)) return $"{n}: too little room to go through the middle";
                            if (!site.given.TryGetValue(Solver.One("flyover_radius", n), out var own)) bends.Add(r); else if (r > own[own.Length - 1] + 1) return Narrow(n, r); swings.Add(swing / deg);
                        }
                    }
                    else if (!Sweep(plan, from, to, k(Solver.One(s_Sweep.name, n)), k(Solver.One(s_SweepRound.name, n)) / 100, r1, ref swing, out r, out lead)) return $"{n}: no room between the highway and the sweep";
                    var parts = new List<Part>();
                    if (swing > kStraight) parts.Add(Part.Bend(-swing, r1));
                    parts.Add(Part.Straight(lead)); parts.Add(Part.Rest(r)); parts.Add(Part.Straight(lead));
                    if (swing > kStraight) parts.Add(Part.Bend(-swing, r1));
                    double far = r + lead + r1 * Math.Sin(swing) + 60;
                    made[i] = plan.Fit(n, from, to, turn, parts, -far, far, 0, out why);
                    if (made[i] != null)
                    {
                        if (!(plan.Out(made[i]).station < 0 && plan.In(made[i]).station > 0)) return $"{n}: leaves after the crossing";
                        // Beside each highway two sweeps cross. The one that comes from the lower highway goes below the other: then each climbs, or comes down, all the way.
                        double own = 0.01 + i * 0.001 + (sweep && i % 2 == 0 == (plan.limits.layers > 0 && Layers.FirstOver(plan.limits.layers)) ? 0.01 : 0), ra = plan.Rank(from, 0) + own, rb = plan.Rank(to, 0) + own, high = 2 + i % 2 + 0.1 * i;
                        // A sweep goes under the road it does not yet belong to, and over the one it has left.
                        if (sweep) plan.ranks[n] = (x, q) => q < x.Count / 2 ? ra : rb; else plan.ranks[n] = (x, q) => high;
                    }
                }
                if (made[i] == null) return why;
            }
            // Where all had to bend wider, or swung out less, that is what they have.
            if (bends.Count > 0) { double least = bends.Min(); if (site.given.TryGetValue("flyover_radius", out var asked) && least > asked[asked.Length - 1] + 1) return Narrow("the flyovers", least); plan.lies["flyover_radius"] = Math.Round(least, 3); }
            if (swings.Count > 0) { double most = swings.Max(); if (site.given.TryGetValue("swing", out var asked) && most < asked[0] - 0.5) return $"the flyovers can't swing out by {asked[0]:0} degrees so close to the middle"; plan.lies["swing"] = Math.Round(most, 3); }
            // Pulled only now that all are there, because the end of one may not come closer to the next one.
            foreach (var m in made) Pull.Apply(plan, m);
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
                string first = null; Func<List<Track>, Track> pick = others =>
                {
                    Track x = null; if (lefts.IndexOf('S') >= 0 && Math.PI - Math.Abs(turn) < kWide) x = Beside(plan, n, from, to, turn, k(Solver.One("outer_radius", n)), fa, fb, k("split"), others, least(Settings.kOuter), least(Settings.kOuterRun), lefts == "SSSS" && !others.Any(o => o.without != null), out first); if (first != null) return null;
                    foreach (int way in new[] { 3, 2, 1, 0 })
                    {
                        if (x != null) break;
                        Track sa = (way & 2) != 0 ? fa : null, sb = (way & 1) != 0 ? fb : null;
                        if (way != 0 && sa == null && sb == null || way == 3 && (fa == null || fb == null)) continue;
                        double split = sa == null && sb == null ? 0 : k("split"), radius = k(Solver.One("outer_radius", n)), wanted = least(Settings.kOuter);
                        // First where it was asked to run, or the nearest place to it that works. Without that, as close around the others as it can.
                        if (wanted > 0) foreach (double off in s_Near) if ((x = Outer(plan, n, from, to, turn, radius, sa, sb, split, others, wanted + off, least(Settings.kOuterRun), out _)) != null) break;
                        if (x == null) { x = Outer(plan, n, from, to, turn, radius, sa, sb, split, others, 0, 0, out string no); first = first ?? no; }
                        if (x != null) break;
                    }
                    return x;
                };
                Track r = Pull.Beside(plan, made, () => pick(around), x => Free(x, around, plan.Out(x).host, plan.In(x).host) && Apart(plan, x)) ?? pick(around); if (r == null) return first ?? $"{n}: no room beside the other ramps";
                Pull.Apply(plan, r);
            }
            foreach (var x in beside) { string no = Collector.Finish(plan, x.road, x.host, k); if (no != null) return no; }
            Func<Track, string> of = x => x.collector ? x.name.Substring(Collector.kName.Length) : x.name;
            for (int i = 0; i < 4; i++) { plan.ways.Add($"{of(right[i].Item1)} to {of(right[i].Item2)}"); plan.ways.Add($"{of(left[i].Item1)} to {of(left[i].Item2)}"); }
            return plan;
        }

        /// <summary>
        /// The bend of the longest oval and of the roundest shape, as a part of how far out it reaches halfway. At 1 all four would lie on exactly one circle, where one ramp
        /// runs along above the next: they need a little off it to cross each other at an angle that leaves room for pillars.
        /// </summary>
        private const double kOval = 0.31, kRound = 0.84;

        /// <summary>
        /// The bend of a sweep and the straights beside it, so that it crosses the middles of both highways size metres from the crossing in every shape. Round, its bend lies nearly
        /// around the middle of the crossing; the more oval, the tighter the bend and the longer the straights, and the further it reaches out between the highways.
        /// Where even without straights it would get too far away, it swings out less. Worked out for straight highways at a right angle.
        /// On a slant all four keep that bend and those straights, which takes the least land, so they cross the highways somewhat nearer or further out.
        /// </summary>
        private static bool Sweep(Plan plan, Track from, Track to, double size, double roundness, double r1, ref double swing, out double r, out double lead)
        {
            const double turn = Math.PI / 2; double part = kOval + (kRound - kOval) * roundness, most = swing, away = plan.limits.stubAngle, bend = 0, turned = 0, straight = 0;
            double beside = Beside(plan, from, to);
            // How far to the right of its highway it gets from its first bend and half of its second one. The other half is the mirror of that.
            Func<double, double> takes = s => -(Path.End(-s) * r1).Turn(-away).z - (Path.Middle(turn + 2 * (away + s)) * bend).Turn(-away - s).z;
            Func<double, bool> shape = far =>
            {
                bend = Math.Max(plan.limits.ramp, far * part); double want = far * Math.Cos(turn / 2) - beside; turned = most; straight = 0; if (takes(0) > want) return false;
                double least = takes(most); if (least <= want) { straight = (want - least) / Math.Sin(away + most); return true; }
                double low = 0, high = most; for (int i = 0; i < 20; i++) { turned = (low + high) / 2; if (takes(turned) > want) high = turned; else low = turned; } turned = low; return true;
            };
            // It is furthest out halfway. That distance is looked for, and grows nearly evenly with the size.
            double reach = size * 1.2; bool fits = false;
            for (int i = 0; i < 12; i++) { fits = shape(reach); double at = Crosses(reach, bend, turn, away + turned); if (Math.Abs(at - size) < 0.05) break; reach *= Math.Max(0.5, Math.Min(2, size / at)); }
            r = bend; lead = straight; swing = turned; return fits;
        }

        /// <summary>The setting that shapes the open Stack into the one whose flyovers all pass through the middle.</summary>
        internal const string kMiddle = "open_middle", kStack = "Stack";
        /// <summary>How far apart those are there.</summary>
        internal const string kGap = "flyover_gap";
        /// <summary>
        /// So many metres outside the middle of the crossing a flyover is halfway, from kJump percent on. Below that the two for opposite directions lie side by side and do not cross. Between
        /// the two shapes they would lie above each other for so long that there is no room for pillars and none to climb, so the setting leaves that out: there is one jump. On a slant the sharper turns stay closer to the middle than the others: that has the most room.
        /// </summary>
        internal static double Aside(double percent, double turn = Math.PI / 2) => kOut + (kWidest - kOut) * (percent - kJump) / (100 - kJump) * Slant(turn);
        internal static double Slant(double turn) => Math.Sqrt(Math.Cos(turn / 2) / Math.Cos(Math.PI / 4));
        internal const double kJump = 5;
        /// <summary>Not shaped by this setting at all: see s_OwnMiddle.</summary>
        internal const double kNone = -1;
        private static string Narrow(string which, double r) => FormattableString.Invariant($"{which}: so close to the middle the bend has to be {r:0} m wide");
        /// <summary>Bends wider than this are only made for one who asked for that shape: see Recipe.shapes.</summary>
        private const double kBegins = 360;
        /// <summary>A swing by less than this is left out.</summary>
        private const double kStraight = 0.03;
        private const double kOut = 42, kWidest = 340;

        /// <summary>
        /// The straights before and after the bend of a flyover with which it passes the middle so many metres outside of it. Where it would get further away even without them, it swings out less.
        /// Where only a wider bend gets so near to the middle, or past it, it bends wider: the more, the less it turns. Worked out for straight highways.
        /// </summary>
        private static void Lead(Plan plan, Track from, Track to, double turn, double aside, ref double r, double r1, ref double swing, out double lead)
        {
            double most = swing, away = plan.limits.stubAngle, beside = Beside(plan, from, to), want = aside * Math.Cos(turn / 2) - beside; lead = 0;
            Func<double, double> first = s => -(Path.End(-s) * r1).Turn(-away).z, half = s => -Path.Middle(turn + 2 * (away + s)).Turn(-away - s).z; // the second one for a radius of 1
            // With no more digits than the answer tells, so that the same shape comes out when that is asked for.
            if (first(0) + half(0) * r > want) { most = swing = 0; if (half(0) < -0.01) r = Math.Max(r, Math.Ceiling(want / half(0) * 1000) / 1000); }
            if (first(most) + half(most) * r > want) { double low = 0, high = most; for (int i = 0; i < 20; i++) { swing = (low + high) / 2; if (first(swing) + half(swing) * r > want) high = swing; else low = swing; } swing = low; }
            swing = swing <= kStraight ? 0 : Math.Floor(swing * 180 / Math.PI * 1000 + 1e-6) / 1000 * Math.PI / 180;
            lead = Math.Max(0, (want - first(swing) - half(swing) * r) / Math.Sin(away + swing));
        }

        /// <summary>How far to the right of the middle of its highway a ramp begins to bend, the mean of both highways.</summary>
        private static double Beside(Plan plan, Track from, Track to)
        {
            from.At(0, out double hf); to.At(0, out double ht);
            return (from.At(0, out _).Dot(V.Right(hf)) + plan.Aside(from, plan.limits.RampLanes) + to.At(0, out _).Dot(V.Right(ht)) + plan.Aside(to, plan.limits.RampLanes)) / 2 + plan.limits.stub * Math.Sin(plan.limits.stubAngle);
        }

        /// <summary>How far from the crossing a sweep crosses the highway that it leaves, when it reaches so many metres out halfway. aside: how far it turns away from both highways.</summary>
        private static double Crosses(double reach, double bend, double turn, double aside)
        {
            // The highway runs along x. From halfway on the sweep comes back to it from its right side.
            var half = Path.Half(turn + 2 * aside); Func<V, V> place = q => V.Right(turn / 2) * reach + (q * bend).Turn(turn / 2); V last = place(half[0]);
            foreach (var q in half) { var at = place(q); if (at.z >= 0) return at.z > last.z ? last.x + (at.x - last.x) * -last.z / (at.z - last.z) : at.x; last = at; }
            return last.x - last.z / Math.Tan(turn + aside);
        }

        internal static Part[] Loop(double r, double stretch, double turn) => stretch < 5 ? new[] { Part.Rest(r) } : new[] { Part.Bend(turn / 2, r), Part.Straight(stretch), Part.Rest(r) };

        /// <summary>So far from the border of the road that crosses begins a loop between two roads beside highways.</summary>
        private const double kBridge = 15;
        private static double Off(Track t, V at) => (t.At(t.Nearest(at), out _) - at).Length;

        /// <summary>How soon after leaving the highway a ramp can split, for an outer ramp that is asked to run further out.</summary>
        private const double kSplit = 60;
        private static readonly double[] s_Asides = { 14, 24, 40, 65 }, s_Bends = { 1.6, 1, 0.6, 0.4 }, s_Splits = { 1, 1.15, 1.3, 1.45, 1.6, 1.8, 0.8, 0.6, 0.4 }, s_Near = { 0, 4, -4, 9, -9, 16, -16, 26, -26, 40, -40 };

        /// <summary>Any: whatever fits first. Direct: in one bend from the one ramp to the other. Around: on the outside of the others, and not between them and the crossing.</summary>
        internal enum How { Any, Direct, Around }

        /// <summary>In a corner wider than this, a right turn has room between the crossing and the sweeps. The way around them would make the whole interchange half as wide again.</summary>
        private const double kWide = 110 * Math.PI / 180;

        /// <summary>
        /// A right turn beside sweeps, or null. One of them goes around its corner, and passes close by the two that it shares its ends with. The rounder they are, the later. So it splits off
        /// a little later too, or before that, or else it goes around on the shortest way with ends of its own.
        /// wanted, run: where it was asked to run, or 0. compact: not around the outside where that can be avoided. It gets there from the nearest of the same shapes, so asked for the place it already has, it stays as it is.
        /// </summary>
        private static Track Beside(Plan plan, string name, Track from, Track to, double turn, double radius, Track fa, Track fb, double split, IList<Track> around, double wanted, double run, bool compact, out string why)
        {
            why = null; Func<double, double> later = part => Math.Max(kSplit, split * part); Func<double, double, Track> direct = (part, at) => Outer(plan, name, from, to, turn, radius, fa, fb, later(part), around, at, 0, out _, How.Direct);
            Func<double> runs = () => plan.ramps[Solver.One(Settings.kOuter, name)];
            if (fa != null && fb != null)
            {
                double near = 1e9, start = 0, was = 0;
                foreach (double part in s_Splits) { var t = direct(part, 0); if (t == null) continue; if (wanted <= 0) return t; double at = runs(); if (Math.Abs(at - wanted) < near) { near = Math.Abs(at - wanted); start = part; was = at; } Drop(plan, t); }
                if (near < kNear) foreach (double way in new[] { 1, 0.75, 0.5, 0.25, 0 }) { var t = direct(start, was + (wanted - was) * way); if (t != null) return t; } // as far that way as it finds room
                // Beside straight highways other sizes of a Turbine have room for that, and they are far smaller than one with ramps around the outside. A level for one ramp can need those, and ramps with two lanes too.
                if (compact && plan.limits.RampLanes < 2 && Straight(from) && Straight(to) && plan.stack.Count == 0) { why = $"{name}: no room beside the left turns"; return null; }
            }
            Func<int, double, Track> go = (way, at) => Outer(plan, name, from, to, turn, radius, (way & 2) != 0 ? fa : null, (way & 1) != 0 ? fb : null, way == 0 ? 0 : split, around, at, at > 0 ? run : 0, out _, How.Around); int best = -1; double least = 1e9, place = 0;
            for (int way = 3; way >= 0; way--) { if ((way & 2) != 0 && fa == null || (way & 1) != 0 && fb == null) continue; var t = go(way, 0); if (t == null) continue; double far = t.p.Max(q => q.Length); if (far < least) { least = far; best = way; place = runs(); } Drop(plan, t); }
            return best < 0 ? null : go(best, wanted <= 0 || Math.Abs(place - wanted) < 0.5 ? 0 : wanted);
        }

        /// <summary>A highway that hardly bends where the interchange lies.</summary>
        private static bool Straight(Track t) { t.At(-500, out double before); t.At(500, out double after); return Math.Abs(Math.IEEERemainder(after - before, 2 * Math.PI)) < 0.05; }

        /// <summary>A right turn that is asked to run at most this far from where one of the usual shapes would lie keeps that shape.</summary>
        private const double kNear = 30;

        /// <summary>
        /// A right turn on the outside of everything in its corner. fa, fb: the ramps it splits from and merges into, or null for the highway itself.
        /// </summary>
        internal static Track Outer(Plan plan, string name, Track from, Track to, double turn, double radius, Track fa, Track fb, double split, IList<Track> around, double wanted, double run, out string why, How how = How.Any)
        {
            why = null; var l = plan.limits;
            from.At(0, out double h0); double m = h0 + turn / 2; V axis = V.Right(m);
            // How far out it crosses the middle of its corner.
            Func<Track, double> Out = t => { V along = V.Along(m), mid = t.p[0]; foreach (var q in t.without?.p ?? t.p) if (Math.Abs(q.Dot(along)) < Math.Abs(mid.Dot(along))) mid = q; return mid.Dot(axis); };
            Func<Track, double, double, bool> done = (t, far, at) =>
            {
                if (at == 0) at = Out(t); if (Math.Abs(at - wanted) > 1 && wanted > 0) return false;
                plan.ramps[Solver.One(Settings.kOuter, name)] = at; plan.ramps[Solver.One(Settings.kOuterRun, name)] = far; return true;
            };
            if (fa == null && fb == null && how != How.Around)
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
            foreach (double way in how == How.Direct ? new[] { 0.0 } : new[] { 0.0, 1.0, 1.25, 1.55 })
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
            double x0 = 1e18, z0 = 1e18, x1 = -1e18, z1 = -1e18; var p = t.p; foreach (var q in p) { if (q.x < x0) x0 = q.x; if (q.x > x1) x1 = q.x; if (q.z < z0) z0 = q.z; if (q.z > z1) z1 = q.z; }
            foreach (var o in others)
            {
                double near = (t.width + o.width) / 2 + 3; int skip = o == a || o == b ? (int)(90 / t.step) : 0;
                int from = o == a ? skip : 0, to = p.Length - (o == b ? skip : 0);
                for (int j = 0; j < o.Count; j += 2)
                {
                    double ox = o.p[j].x, oz = o.p[j].z; if (ox < x0 - near || ox > x1 + near || oz < z0 - near || oz > z1 + near) continue;
                    for (int i = from; i < to; i += 2) { double x = p[i].x - ox; if (x >= near || x <= -near) continue; double z = p[i].z - oz; if (z < near && z > -near && Math.Sqrt(x * x + z * z) < near) return false; }
                }
            }
            return true;
        }
    }
}
