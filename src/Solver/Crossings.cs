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
            s_Sweep = new Knob("sweep_size", 160, 190, 400, "from the middle to where the sweeps cross the highways") { least = 130, gives = true },
            s_SweepRound = new Knob("sweep_roundness", 10, 30, 100, "percent: 0 makes each sweep a long oval loop, 100 lays them on nearly one circle around the middle") { least = 0, high = 50, hard = true, gives = true },
            s_SweepSwing = new Knob("swing", 16, 22, 65, "degrees that a sweep first turns away from the highway, or less where it would get too far away") { least = 10, gives = true },
            // Beside flyovers and loops the sweeps need more room.
            s_OwnSweep = new Knob("sweep_size", 228, 240, 400, s_Sweep.about) { least = 130, gives = true },
            s_OwnRound = new Knob("sweep_roundness", 0, 50, 100, s_SweepRound.about) { hard = true, preset = true, gives = true },
            s_OwnSwing = new Knob("sweep_swing", 10, 22, 65, s_SweepSwing.about) { least = 10, gives = true },
            s_Split = new Knob("split", 70, 110, 190, "from the exit to where a two-lane ramp splits"),
            s_Share = new Knob(kExits, 1, 1, 1, "1: an outer ramp and a flyover share one two-lane exit, 0: each has its own") { whole = true, least = 0 },
            s_ShareIn = new Knob(kEntries, 1, 1, 1, "the same for their entries; left out it is as shared_exits says") { whole = true, least = 0 };
        /// <summary>Whether outer ramps and flyovers leave their highway together, and whether they join the other one together. Until 0.2.1 the first counted for both, so it still does where nothing is said about the second.</summary>
        public const string kExits = "shared_exits", kEntries = "shared_entries";

        /// <summary>
        /// On a slant some mixes only fit with outer ramps that leave the highway more than a kilometre before the crossing, up to where the road ends. Nobody means that
        /// when changing one ramp.
        /// </summary>
        private const double kFurthest = 1200;

        /// <summary>The settings that only the types of Mixed have: where flyovers and sweeps meet in one interchange, each kind keeps its own swing.</summary>
        internal static readonly Knob[] Extra = { s_OwnSwing };

        public static IEnumerable<Recipe> All()
        {
            yield return New("Cloverstack", "two loops and two flyovers", new[] { "LFLF", "FLFL" }, s_Loop, s_Stretch, s_Outer, s_Fly, s_Lead, s_Swing, s_SwingR, s_Split, s_Share, s_ShareIn);
            yield return New("Stack", "four flyovers", new[] { "FFFF" }, s_Outer, s_Fly, s_LongLead, s_Swing, s_SwingR, s_Split, s_Share, s_ShareIn);
            yield return New("Turbine", "four ramps that sweep around the middle, on few levels", new[] { "SSSS" }, s_Outer, s_Sweep, s_SweepRound,
                s_SweepSwing, s_SwingR, s_Split, s_Share); // no s_ShareIn: with one end shared there is no room beside the sweeps
            yield return New("Three flyovers and a loop", "for a corner with less room", new[] { "LFFF", "FLFF", "FFLF", "FFFL" }, s_Loop, s_Stretch, s_Outer, s_Fly, s_Lead, s_Swing, s_SwingR, s_Split, s_Share, s_ShareIn);
            // One interchange with two presets: with and without the roads beside the highways.
            var beside = new[] { Collector.Roads, Collector.Lanes, Collector.Gap, Collector.Lead };
            var leaf = New("Cloverleaf", "four loops, traffic weaves between them", new[] { "LLLL" }, new[] { s_Loop, s_Stretch, s_Outer }.Concat(beside).ToArray());
            leaf.weaves = true;
            yield return leaf;
            leaf = New("Cloverleaf with C-D roads", "four loops, and traffic weaves on roads of its own beside the highways", new[] { "LLLL" }, new[] { s_Loop, s_Stretch, s_Outer }.Concat(beside.Select(k => k.name == Collector.kRoads ? new Knob(k.name, k.from, 3, k.to, k.about) { whole = true, hard = true, preset = true } : k)).ToArray());
            leaf.named = true;
            yield return leaf;
            // Type F-2 of California's Highway Design Manual: for one turn with too much traffic for a loop, or a corner without room for one.
            leaf = New(kThree, "a cloverleaf with a flyover in place of one loop; the loops that are left lie on roads beside the highways", new[] { "FLLL", "LFLL", "LLFL", "LLLF" }, new[] { s_Loop, s_Stretch, s_Outer, s_Fly, s_Lead, s_Swing, s_SwingR, s_Split, s_Share, s_ShareIn }.Concat(beside.Select(k => k.name == Collector.kRoads ? new Knob(k.name, k.from, 3, k.to, k.about) { whole = true, hard = true, preset = true } : k)).ToArray());
            leaf.named = true;
            yield return leaf;
        }
        internal const string kThree = "Three loops and a flyover";

        /// <summary>
        /// Two highways whose left turns are chosen one by one, see Mixed. Two loops side by side weave: traffic from one crosses the traffic to the other.
        /// </summary>
        internal static Recipe Mix(string name, string lefts)
        {
            bool loops = lefts.IndexOf('L') >= 0, flyovers = lefts.IndexOf('F') >= 0, sweeps = lefts.IndexOf('S') >= 0; var knobs = new List<Knob>();
            if (loops) knobs.AddRange(new[] { s_Loop, s_Stretch }); knobs.Add(s_Outer); if (flyovers) knobs.AddRange(new[] { s_Fly, loops || sweeps ? s_Lead : s_LongLead }); if (sweeps) knobs.AddRange(new[] { s_OwnSweep, s_OwnRound, s_OwnSwing });
            if (flyovers || sweeps) { if (flyovers) knobs.Add(s_Swing); knobs.AddRange(new[] { s_SwingR, s_Split, s_Share, s_ShareIn }); }
            return new Recipe { name = name, about = "two highways whose left turns have ramps of their own kind", joins = "cross", weaves = Mixed.Beside(lefts) > 0, knobs = knobs.ToArray(), build = (s, k) =>
            {
                var b = Build(name, s, k, lefts, s_OwnSwing.name); var far = b.plan?.mouths.FirstOrDefault(m => Math.Abs(m.station) > kFurthest);
                return far == null ? b : FormattableString.Invariant($"{far.ramp.name}: has to go {Math.Abs(far.station):0} m out to get around the others, and {kFurthest:0} m is the most");
            } };
        }
        /// <summary>The kinds of the left turns of each type, for each of its values of "corners".</summary>
        internal static readonly Dictionary<string, string[]> Lefts = new Dictionary<string, string[]>();

        /// <summary>Whether right turns run in different kinds of shapes in a type whose corners are all alike.</summary>
        internal static bool Differ(string type, IEnumerable<double[]> turns) => type != null && Lefts.TryGetValue(type, out var lefts) && lefts.All(l => l.Distinct().Count() == 1) && turns.Select(Corner.Way).Distinct().Count() > 1;

        /// <summary>lefts: for each left turn a Loop, a Flyover or a Sweep. Where there are several, they put the loops in different corners, and the search picks.</summary>
        private static Recipe New(string name, string about, string[] lefts, params Knob[] knobs)
        {
            Lefts[name] = lefts; if (lefts.Length > 1) knobs = knobs.Concat(new[] { new Knob("corners", 0, 0, lefts.Length - 1, "which corners the loops are in, counted from 0") { whole = true } }).ToArray();
            bool apart = knobs.Any(x => x.name == kEntries); // where the entries have no setting of their own they go with the exits
            return new Recipe { name = name, about = about, joins = "cross", knobs = knobs, build = (s, k) => Build(name, s, apart ? k : n => k(n == kEntries ? kExits : n), lefts[lefts.Length > 1 ? (int)k("corners") : 0], roads: knobs.Any(x => x.name == Collector.kRoads) ? (int)k(Collector.kRoads) : 0) };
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
            bool one = (roads & 1) != 0, two = (roads & 2) != 0; an = side(an, one); ax = side(ax, one); be = side(be, two); bw = side(bw, two); if (Mixed.Beside(lefts) > 0) plan.weaves = roads != 3;
            var right = new[] { (an, be, -t), (be, ax, -u), (ax, bw, -t), (bw, an, -u) };
            var left = new[] { (an, bw, u), (bw, ax, t), (ax, be, u), (be, an, t) };
            var made = new Track[4]; plan.later = true;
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
                    if (!sweep) { r = k(Solver.One("flyover_radius", n)); lead = k("flyover_lead"); }
                    else if (!Sweep(plan, from, to, k(Solver.One(s_Sweep.name, n)), k(Solver.One(s_SweepRound.name, n)) / 100, r1, ref swing, out r, out lead)) return $"{n}: no room between the highway and the sweep";
                    var parts = new List<Part>();
                    if (swing > 0.03) parts.Add(Part.Bend(-swing, r1));
                    parts.Add(Part.Straight(lead)); parts.Add(Part.Rest(r)); parts.Add(Part.Straight(lead));
                    if (swing > 0.03) parts.Add(Part.Bend(-swing, r1));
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
            // Pulled only now that all are there, because the end of one may not come closer to the next one.
            foreach (var m in made) Pull.Apply(plan, m);
            // The left turns whose exit and whose entry a right turn can share, or null. In a flipped interchange traffic runs the other way, so what is an exit here is an entry then.
            bool turned = site.turned;
            // Shared at one end only is a wish of its own: then a right turn that has no room for it does not quietly get two ends of its own. Asked for both, it may (see below).
            bool single = lefts.Any(x => x != 'L') && k(kExits) >= 0.5 != k(kEntries) >= 0.5;
            Func<Track, Track, Track[]> shared = (from, to) =>
            {
                Track fa = null, fb = null; for (int j = 0; j < 4; j++) if (lefts[j] != 'L') { if (left[j].Item1 == from && k(turned ? kEntries : kExits) >= 0.5) fa = made[j]; if (left[j].Item2 == to && k(turned ? kExits : kEntries) >= 0.5) fb = made[j]; }
                return new[] { fa, fb };
            };
            // An ordinary right turn, which crosses none of the others.
            Func<Corner, IList<Track>, double, double, (Track, string)> plain = (c, others, wanted, run) =>
            {
                string n = c.name, first = null; Track from = c.from, to = c.to, fa = c.fa, fb = c.fb, x = null; double turn = c.turn, split = c.split; double radius = k(Solver.One("outer_radius", n)); if (lefts.IndexOf('S') >= 0 && Math.PI - Math.Abs(turn) < kWide) x = Beside(plan, n, from, to, turn, radius, fa, fb, k("split"), others, wanted, run, lefts == "SSSS" && !others.Any(o => o.without != null), Outside(site, n), out first); if (first != null) return (null, first);
                foreach (int way in new[] { 3, 2, 1, 0 })
                {
                    if (x != null || way == 0 && single && (fa != null || fb != null)) break;
                    Track sa = (way & 2) != 0 ? fa : null, sb = (way & 1) != 0 ? fb : null;
                    if (way != 0 && sa == null && sb == null || way == 3 && (fa == null || fb == null)) continue;
                    double apart = sa == null && sb == null ? 0 : split;
                    // First where it was asked to run, or the nearest place to it that works. Without that, as close around the others as it can.
                    if (wanted > 0) foreach (double off in s_Near) if ((x = Outer(plan, n, from, to, turn, radius, sa, sb, apart, others, wanted + off, run, out _)) != null) break;
                    if (x == null) { x = Outer(plan, n, from, to, turn, radius, sa, sb, apart, others, 0, 0, out string no); first = first ?? no; }
                }
                return (x, first);
            };
            var inside = Insides(plan, site, right, made, k, (c, wanted) =>
            {
                Track[] at = shared(c.from, c.to); var others = made.Where(m => !at.Contains(m)).Concat(at.Where(m => m != null)).ToList();
                var o = new Corner { plan = plan, name = c.name, from = c.from, to = c.to, turn = c.turn, radius = c.radius, fa = at[0], fb = at[1], split = at[0] == null && at[1] == null ? 0 : k("split") };
                Func<double, double> place = where => { var x = plain(o, others, where, where > 0 ? c.held : 0).Item1; if (x == null) return 1e9; double r = plan.ramps[Solver.One(Settings.kOuter, c.name)]; Drop(plan, x); plan.turns.Remove(c.name); return r; };
                return place(0) < wanted + kStays || place(wanted) < wanted + kStays;
            });
            // Where one can't keep its shape, all are laid anew: else it alone would get another one.
            bool even = !site.loose && lefts.Distinct().Count() == 1; if (even && site.alike && inside.Count < 4) inside.Clear(); var same = even ? Same(plan, site, right, inside, k, (c, wanted, run) =>
            {
                Track[] at = shared(c.from, c.to); c.fa = at[0]; c.fb = at[1]; c.split = at[0] == null && at[1] == null ? 0 : k("split"); c.around = made.Where(m => !at.Contains(m)).Concat(at.Where(m => m != null)).ToList(); plan.corners[c.name] = c;
                var x = plain(c, c.around, wanted, run).Item1; int way = x != null && plan.turns.TryGetValue(c.name, out var s) ? Corner.Way(s) : -1; if (x != null) Drop(plan, x); plan.turns.Remove(c.name); plan.corners.Remove(c.name); return way;
            }) : new Dictionary<string, int>();
            if (same == null) return Solver.kUneven;
            for (int i = 0; i < 4; i++)
            {
                var (from, to, turn) = right[i]; string n = "right" + (i + 1);
                Track[] ends = shared(from, to); Track fa = ends[0], fb = ends[1];
                var around = made.Where(m => m != fa && m != fb).ToList(); if (fa != null) around.Add(fa); if (fb != null) around.Add(fb);
                Func<string, double> least = what => site.given.TryGetValue(Solver.One(what, n), out var own) || site.given.TryGetValue(what, out own) ? own[0] : 0;
                // Both ends shared saves the most room. Where the shapes do not allow it, one end, or none, gets its own place on the highway.
                string first = null; Func<List<Track>, Track> pick = others =>
                {
                    var c = plan.corners[n] = new Corner { plan = plan, name = n, from = from, to = to, turn = turn, radius = k(Solver.One("outer_radius", n)), fa = fa, fb = fb, split = fa == null && fb == null ? 0 : k("split"), around = others, held = least(Settings.kOuterRun), only = same.TryGetValue(n, out int alike) ? alike : -1 }; plan.carried.Remove(n);
                    if (site.turns != null && least(Settings.kOuter) <= 0 && site.turns.TryGetValue(n, out var shown))
                    {
                        var y = c.Lay(shown, out _) ?? (site.Still(n) ? null : c.Tighter(shown)); if (y != null) { plan.carried.Add(n); return y; } if (site.moving || even || site.Still(n)) { first = $"{n} {RightTurns.kOther}"; return null; }
                    }
                    if (inside.TryGetValue(n, out var within)) { var y = c.Lay(within, out bool lies); if (y == null || !lies) first = $"{n}: no room inside the other ramps"; return lies ? y : null; }
                    var x = plain(c, others, least(Settings.kOuter), least(Settings.kOuterRun)); first = first ?? x.Item2; return x.Item1;
                };
                // One inside crosses the others anyway, so it doesn't make way for them.
                bool over = inside.ContainsKey(n) || least(Settings.kOuter) <= 0 && site.turns != null && site.turns.TryGetValue(n, out var was) && Corner.Crosses(was);
                Track r = (over ? null : Pull.Beside(plan, made, () => pick(around), x => Free(x, around, plan.Out(x).host, plan.In(x).host) && Apart(plan, x))) ?? pick(around); if (r == null) return first ?? $"{n}: no room beside the other ramps";
                double most = least(Settings.kOuterMost); if (most > 0 && (!Corner.Crosses(plan.turns[n]) || !site.loose && least(Settings.kInside) == kBeside) && plan.ramps[Solver.One(Settings.kOuter, n)] > most) return $"{n}: no room further in";
                string how = Solver.One(Settings.kInside, n); if (plan.corners[n].Ring() <= 0 || plan.turns[n][0] != 0) plan.ramps.Remove(how); else plan.ramps[how] = Corner.Crosses(plan.turns[n]) ? 1 : plan.ramps[Solver.One(Settings.kOuter, n)] < plan.corners[n].Ring() - kOver ? kBeside : 0;
                Pull.Apply(plan, r); if (plan.carried.Contains(n) && !(Free(r, around, plan.Out(r).host, plan.In(r).host, over) && Apart(plan, r))) plan.unfit.Add(n);
            }
            foreach (var x in beside) { string no = Collector.Finish(plan, x.road, x.host, k); if (no != null) return no; }
            Func<Track, string> of = x => x.collector ? x.name.Substring(Collector.kName.Length) : x.name;
            for (int i = 0; i < 4; i++) { plan.ways.Add($"{of(right[i].Item1)} to {of(right[i].Item2)}"); plan.ways.Add($"{of(left[i].Item1)} to {of(left[i].Item2)}"); }
            return plan;
        }

        /// <summary>
        /// Which right turns run inside the loops and sweeps of their corners, and in what shape: those that were asked to run further in than the edge of the loops, once an ordinary one has no room there.
        /// Those that go alike change over together, and only when all of them have room, so that an interchange stays as even as it is.
        /// </summary>
        private static Dictionary<string, double[]> Insides(Plan plan, Site site, (Track, Track, double)[] right, Track[] made, Func<string, double> k, Func<Corner, double, bool> outside)
        {
            var r = new Dictionary<string, double[]>(); var asks = new List<(string name, Corner corner, double wanted, double[] shown, double off)>();
            Func<string, string, double> given = (what, n) => site.given.TryGetValue(Solver.One(what, n), out var own) || site.given.TryGetValue(what, out own) ? own[0] : -1;
            for (int i = 0; i < 4; i++)
            {
                string n = "right" + (i + 1); double wanted = given(Settings.kOuter, n);
                var (from, to, turn) = right[i]; if (wanted <= 0 || given(Settings.kInside, n) < 0) continue;
                var c = new Corner { plan = plan, name = n, from = from, to = to, turn = turn, radius = k(Solver.One("outer_radius", n)), around = made, held = Math.Max(0, given(Settings.kOuterRun, n)) }; if (c.Ring() > 0) asks.Add((n, c, wanted, site.turns != null && site.turns.TryGetValue(n, out var now) ? now : null, wanted - c.Ring()));
            }
            var left = asks; while (left.Count > 0)
            {
                var alike = left.Where(a => Math.Abs(a.off - left[0].off) < kAlike).ToList(); left = left.Except(alike).ToList(); double over = alike.Average(a => a.shown != null ? Corner.Crosses(a.shown) ? -Corner.kSlack : Corner.kSlack : 0) + kOver; if (alike.Average(a => a.off) > -over) continue;
                // Those that lie beside a sweep from the start stay ordinary ones as long as there is room.
                if (alike.All(a => given(Settings.kInside, a.name) >= kBeside && outside(a.corner, a.wanted))) continue;
                var shapes = alike.Select(a => a.corner.Inside(Math.Max(kDeepest * a.corner.Ring(), Math.Min(a.wanted, a.corner.Ring() - kDeep)))).ToList(); if (shapes.All(s => s != null)) for (int i = 0; i < alike.Count; i++) r[alike[i].name] = shapes[i];
            }
            return r;
        }
        /// <summary>
        /// In what kind of shape right turns run that go alike, by their names. Each on its own takes the first one that has room, so on a slight slant two of the four got another curve than the other two
        /// (owner, 28 December 2026). Named are those that all have room in the same kind. Null when they have not.
        /// </summary>
        private static Dictionary<string, int> Same(Plan plan, Site site, (Track, Track, double)[] right, Dictionary<string, double[]> inside, Func<string, double> k, Func<Corner, double, double, int> way)
        {
            var r = new Dictionary<string, int>(); var all = new List<(Func<int, int> lay, string name, double turn, double off, int way)>(); Func<string, string, double> given = (what, n) => site.given.TryGetValue(Solver.One(what, n), out var own) || site.given.TryGetValue(what, out own) ? own[0] : 0;
            for (int i = 0; i < 4; i++)
            {
                string n = "right" + (i + 1); var (from, to, turn) = right[i]; double wanted = given(Settings.kOuter, n), run = given(Settings.kOuterRun, n);
                if (inside.ContainsKey(n) || wanted <= 0 && site.turns != null && site.turns.ContainsKey(n)) continue;
                Func<int, int> lay = only => way(new Corner { plan = plan, name = n, from = from, to = to, turn = turn, radius = k(Solver.One("outer_radius", n)), held = run, only = only }, wanted, run); all.Add((lay, n, Math.Abs(turn), wanted, lay(-1)));
            }
            while (all.Count > 0)
            {
                var alike = all.Where(a => site.alike || Math.Abs(a.turn - all[0].turn) < kSlant && Math.Abs(a.off - all[0].off) < kAlike).ToList(); all = all.Except(alike).ToList(); var ways = alike.Select(a => a.way).Distinct().OrderByDescending(w => alike.Count(a => a.way == w)).ToList(); if (ways.Contains(-1)) continue;
                int one = ways.Where(w => alike.All(a => a.way == w || a.lay.Invoke(w) == w)).DefaultIfEmpty(-1).First(); if (one >= 0) foreach (var a in alike) r[a.name] = one;
                // Another size has room for all of them, or a pull stops there.
                else return null;
            }
            return r;
        }
        /// <summary>Corners that differ by less than this count as alike.</summary>
        private const double kSlant = 25 * Math.PI / 180;

        /// <summary>It stays outside where it gets so near to the place that it was asked for, or further in: then it was pulled outwards.</summary>
        private const double kStays = 5;
        /// <summary>The value of Settings.kInside for one beside a sweep.</summary>
        private const double kBeside = 2;
        /// <summary>Whether a right turn has exits of its own already, in the interchange that is shown or where the player has pulled it. Not one that is folded in: pulled outward it stops where it would have to unfold, because its exits would jump then.</summary>
        private static bool Outside(Site site, string n) => site.turns != null && site.turns.TryGetValue(n, out var lies) ? lies[0] == 0 && !Corner.Crosses(lies) : site.given.TryGetValue(Solver.One(Settings.kInside, n), out var held) && held[0] != 1;
        /// <summary>So much closer to the middle than the outside of a loop a right turn goes inside it, at least so far inside it lies then, and so little apart two of them go alike.
        /// Further in than kDeepest of the way it does not go: there two of them come so close to the middle that a highway between them has no room for its pillars.</summary>
        private const double kDeepest = 0.55, kOver = 10, kDeep = 22, kAlike = 40;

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
            from.At(0, out double hf); to.At(0, out double ht);
            double beside = (from.At(0, out _).Dot(V.Right(hf)) + plan.Aside(from, plan.limits.RampLanes) + to.At(0, out _).Dot(V.Right(ht)) + plan.Aside(to, plan.limits.RampLanes)) / 2 + plan.limits.stub * Math.Sin(away);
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
        internal const double kSplit = 60;
        private static readonly double[] s_Asides = { 14, 24, 40, 65 }, s_Bends = { 1.6, 1, 0.6, 0.4 }, s_Splits = { 1, 1.15, 1.3, 1.45, 1.6, 1.8, 0.8, 0.6, 0.4 }, s_Near = { 0, 4, -4, 9, -9, 16, -16, 26, -26, 40, -40 };

        /// <summary>Any: whatever fits first. Direct: in one bend from the one ramp to the other. Around: on the outside of the others, and not between them and the crossing.</summary>
        internal enum How { Any, Direct, Around }

        /// <summary>In a corner wider than this, a right turn has room between the crossing and the sweeps. The way around them would make the whole interchange half as wide again.</summary>
        private const double kWide = 110 * Math.PI / 180;

        /// <summary>
        /// A right turn beside sweeps, or null. One of them goes around its corner, and passes close by the two that it shares its ends with. The rounder they are, the later. So it splits off
        /// a little later too, or before that, or else it goes around on the shortest way with ends of its own.
        /// wanted, run: where it was asked to run, or 0. compact: not around the outside where that can be avoided. It gets there from the nearest of the same shapes, so asked for the place it already has, it stays as it is.
        /// outside: it has exits of its own already. Then it keeps them wherever it finds room with them, or it would not even find the place that it has.
        /// </summary>
        private static Track Beside(Plan plan, string name, Track from, Track to, double turn, double radius, Track fa, Track fb, double split, IList<Track> around, double wanted, double run, bool compact, bool outside, out string why)
        {
            why = null; Func<int, double, Track> go = (way, at) => Outer(plan, name, from, to, turn, radius, (way & 2) != 0 ? fa : null, (way & 1) != 0 ? fb : null, way == 0 ? 0 : split, around, at, at > 0 ? run : 0, out _, How.Around);
            Func<double, double> later = part => Math.Max(kSplit, split * part); Func<double, double, Track> direct = (part, at) => Outer(plan, name, from, to, turn, radius, fa, fb, later(part), around, at, 0, out _, How.Direct);
            Func<double> runs = () => plan.ramps[Solver.One(Settings.kOuter, name)];
            if (fa != null && fb != null)
            {
                double near = 1e9, start = 0, was = 0;
                foreach (double part in s_Splits) { var t = direct(part, 0); if (t == null) continue; if (wanted <= 0) return t; double at = runs(); if (Math.Abs(at - wanted) < near) { near = Math.Abs(at - wanted); start = part; was = at; } Drop(plan, t); }
                if (near < kNear)
                {
                    // As far that way as it finds room: in quarters first, and from the best of them on in halves, so that it follows the mouse up to its limit.
                    Func<double, Track> there = way => direct(start, was + (wanted - was) * way); double most = 1; Track t = there(most); for (double way = 0.75; t == null && way >= 0; way -= 0.25) if ((t = there(way)) != null) most = way;
                    if (t != null && most == 1) return t; double low = most, high = most + 0.25;
                    if (t != null) { while ((high - low) * Math.Abs(wanted - was) > 0.5) { Drop(plan, t); double way = (low + high) / 2; if ((t = there(way)) != null) low = way; else { high = way; t = there(low); } } return t; }
                }
                if (outside && wanted > 0) { var t = go(0, wanted); if (t != null) return t; }
                // Beside straight highways other sizes of a Turbine have room for that, and they are far smaller than one with ramps around the outside. A level for one of the left turns can need those, and ramps with two lanes too.
                if (compact && plan.limits.RampLanes < 2 && Straight(from) && Straight(to) && plan.stack.Keys.All(x => x.StartsWith("right", StringComparison.Ordinal))) { why = $"{name}: no room beside the left turns"; return null; }
            }
            int best = -1; double least = 1e9, place = 0;
            for (int way = 3; way >= 0; way--) { if ((way & 2) != 0 && fa == null || (way & 1) != 0 && fb == null || way == 0 && fa == null != (fb == null)) continue; var t = go(way, 0); if (t == null) continue; double far = t.p.Max(q => q.Length); if (far < least) { least = far; best = way; place = runs(); } Drop(plan, t); }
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
            why = null; var l = plan.limits; int only = plan.corners.TryGetValue(name, out var asks) ? asks.only : -1;
            // Asked for in one kind of shape, the others need no try.
            if (only >= 0 && only / 10 != (fa != null ? 2 : 0) + (fb != null ? 1 : 0)) { why = $"{name}: no room beside the other ramps"; return null; }
            Func<int, bool> skips = kind => only >= 0 && only % 10 != kind;
            from.At(0, out double h0); double m = h0 + turn / 2; V axis = V.Right(m);
            // How far out it crosses the middle of its corner.
            Func<Track, double> Out = t => { V along = V.Along(m), mid = t.p[0]; foreach (var q in t.without?.p ?? t.p) if (Math.Abs(q.Dot(along)) < Math.Abs(mid.Dot(along))) mid = q; return mid.Dot(axis); };
            // from, to and bend: what Corner needs to lay it again, around with a line across its corner.
            Func<Track, double, double, int, double, double, double, bool> done = (t, far, at, kind, begins, ends, bend) =>
            {
                double line = at; if (at == 0) at = Out(t); if (Math.Abs(at - wanted) > 1 && wanted > 0) return false; if (plan.corners.TryGetValue(name, out var c)) { var s = c.Tell(fa != null, fb != null, kind, begins, ends, line, bend); if (c.only >= 0 && Corner.Way(s) != c.only) return false; plan.turns[name] = s; }
                plan.ramps[Solver.One(Settings.kOuter, name)] = at; plan.ramps[Solver.One(Settings.kOuterRun, name)] = Math.Max(0, Math.Min(Settings.kFarthest, far)); return true; // held for the next question, so it has to be one that can be given
            };
            if (fa == null && fb == null && how != How.Around && !skips(Corner.kBend))
                foreach (double r in new[] { radius, radius * 1.4, radius * 0.7, l.ramp })
                {
                    var t = plan.Fit(name, from, to, turn, new[] { Part.Rest(Math.Max(l.ramp, r)) }, -r, r, 0.1, out why);
                    if (t == null) continue;
                    if (plan.Out(t).station < -40 && plan.In(t).station > 40 && Free(t, around, from, to) && Apart(plan, t) && done(t, 0, 0, Corner.kBend, 0, 0, r)) return t;
                    Drop(plan, t); why = $"{name}: no room beside the other ramps";
                }
            double reach = 0; // of what it has to go around, along the middle of its corner
            foreach (var t in around) { var at = t.p.Select(q => q.Dot(axis)).ToArray(); double side = t.p.Average(q => q.Dot(axis)); if (side > 0) reach = Math.Max(reach, at.Max()); }
            Track a = fa ?? from, b = fb ?? to; var room = new Room(name, plan.limits.Width(l.RampLanes), around, a, b);
            foreach (double way in how == How.Direct ? new[] { 0.0 } : new[] { 0.0, 1.0, 1.25, 1.55 })
            {
                if (skips(way == 0 ? Corner.kStraight : Corner.kAround)) continue;
                double sa = fa != null ? split * way : 0, sb = fb != null ? fb.Last - split * way : 0;
                if (way == 0) { sa = fa != null ? split : 0; sb = fb != null ? fb.Last - split : 0; }
                foreach (double more in new[] { 0.0, 60, 140, 240, 380 })
                {
                    double far = Math.Max(run > 0 ? run : (wanted - 14) / Math.Max(0.3, Math.Cos(turn / 2)) + 160, reach / Math.Max(0.3, Math.Cos(turn / 2)) + 160 + more);
                    if (fa == null) sa = -far; if (fb == null) sb = far;
                    Track t = null; double wide = radius * 3;
                    if (way == 0)
                    {
                        t = plan.Link(name, a, sa, b, sb, null, new[] { wide }, l.ramp, 0.1, out why);
                        // Further out it is the same shape, only larger. Where it splits from another ramp, that is closer to the highway then.
                        for (int i = 0; i < 10 && t != null && wanted > 0 && Out(t) > 1 && Math.Abs(Out(t) - wanted) > 0.5; i++)
                        {
                            double by = wanted / Out(t), step = (wanted - Out(t)) / Math.Max(0.3, Math.Cos(turn / 2)); Drop(plan, t); wide *= by; far *= by;
                            sa = fa == null ? -far : Math.Max(kSplit, sa - step); sb = fb == null ? far : Math.Min(fb.Last - kSplit, sb + step); t = plan.Link(name, a, sa, b, sb, null, new[] { wide }, l.ramp, 0.1, out why);
                        }
                    }
                    else foreach (double aside in wanted > 0 ? s_Bends : s_Asides)
                    {
                        double line = wanted > 0 ? wanted : reach + aside, bend = radius * (wanted > 0 ? aside : 1.6);
                        t = plan.Link(name, a, sa, b, sb, new[] { new Line(axis * line, m) }, new[] { bend, bend }, l.ramp, 0.1, room.On(line, axis, m), out why);
                        if (t == null) continue;
                        if (Free(t, around, a, b) && Apart(plan, t) && done(t, far, line, Corner.kAround, sa, sb, bend)) return t;
                        Drop(plan, t); t = null; why = $"{name}: no room beside the other ramps";
                    }
                    if (t != null) { if (Free(t, around, a, b) && Apart(plan, t) && done(t, far, 0, Corner.kStraight, sa, sb, wide)) return t; Drop(plan, t); why = $"{name}: no room beside the other ramps"; }
                    if (fa != null && fb != null) break;
                }
            }
            return null;
        }

        /// <summary>Its own exit and entry are far enough from the others on the highway, the exit before every entry and the entry after every exit.</summary>
        internal static bool Apart(Plan plan, Track t)
        {
            foreach (var m in plan.mouths) if (m.ramp == t && (m.host.kind == Kind.Main || m.host.collector)) foreach (var o in plan.mouths) if (o != m && o.host == m.host && o.side == m.side && (Math.Abs(o.station - m.station) < (o.leaves == m.leaves ? 120 : 20) || o.leaves != m.leaves && o.station < m.station == m.leaves)) return false;
            return true;
        }

        /// <summary>The sine of the least angle at which a right turn passes over or under another ramp.</summary>
        private const double kAcross = 0.5;

        /// <summary>The others in the way of an ordinary right turn around its corner, as Free sees them. Many are tried along the same line, so what stands in the way of that line is only looked up once.</summary>
        private sealed class Room : Path.IRoom
        {
            private readonly string m_Name; private readonly double m_Width; private readonly IList<Track> m_Around; private readonly Track m_A, m_B; private double m_At = double.NaN; private V m_Axis, m_Way; private double[] m_Inside = new double[0];
            public Room(string name, double width, IList<Track> around, Track a, Track b) { m_Name = name; m_Width = width; m_Around = around; m_A = a; m_B = b; }
            public string Why => $"{m_Name}: no room beside the other ramps";
            /// <summary>For a line so far out along the middle of the corner.</summary>
            public Room On(double at, V axis, double heading)
            {
                if (at == m_At) return this; m_At = at; m_Axis = axis; m_Way = V.Along(heading); var l = new List<double>();
                foreach (var o in m_Around)
                {
                    if (o == m_A || o == m_B) continue; double near = (m_Width + o.width) / 2 + 3, most = Math.Sqrt(Math.Max(0, near * near - kStep * kStep)) - 0.01;
                    for (int j = 0; j < o.Count; j += 2) if (Math.Abs(o.p[j].Dot(axis) - at) < most) l.Add(o.p[j].Dot(m_Way));
                }
                m_Inside = l.ToArray(); return this;
            }
            /// <summary>Free looks at every second place of a ramp, and they lie about 5 m apart, so along a straight one of them is always so near.</summary>
            private const double kStep = 6;
            public bool Blocked(int line, V from, V to) { double u = from.Dot(m_Way) + kStep, v = to.Dot(m_Way) - kStep; if (u < v) foreach (double x in m_Inside) if (x > u && x < v) return true; return false; }
            public bool Hits(V[] places, double step) => !Free(places, null, step, m_Width, m_Around, m_A, m_B, false);
        }

        internal static void Drop(Plan plan, Track t) { plan.tracks.Remove(t); plan.mouths.RemoveAll(m => m.ramp == t); plan.joints.RemoveAll(j => j.names[0] == t.name); }

        /// <summary>It touches none of these, except the ones it splits from or merges into, near its ends. over: it may pass over or under them, unless they run nearly side by side there.</summary>
        internal static bool Free(Track t, IEnumerable<Track> others, Track a, Track b, bool over = false) => Free(t.p, t.heading, t.step, t.width, others, a, b, over);
        private static bool Free(V[] p, double[] heading, double step, double width, IEnumerable<Track> others, Track a, Track b, bool over)
        {
            double x0 = 1e18, z0 = 1e18, x1 = -1e18, z1 = -1e18; foreach (var q in p) { if (q.x < x0) x0 = q.x; if (q.x > x1) x1 = q.x; if (q.z < z0) z0 = q.z; if (q.z > z1) z1 = q.z; }
            foreach (var o in others)
            {
                double near = (width + o.width) / 2 + 3; int skip = o == a || o == b ? (int)(90 / step) : 0;
                int from = o == a ? skip : 0, to = p.Length - (o == b ? skip : 0);
                for (int j = 0; j < o.Count; j += 2)
                {
                    double ox = o.p[j].x, oz = o.p[j].z; if (ox < x0 - near || ox > x1 + near || oz < z0 - near || oz > z1 + near) continue;
                    for (int i = from; i < to; i += 2) { double x = p[i].x - ox; if (x >= near || x <= -near) continue; double z = p[i].z - oz; if (z < near && z > -near && Math.Sqrt(x * x + z * z) < near && !(over && Math.Abs(Math.Sin(heading[i] - o.heading[j])) > kAcross)) return false; }
                }
            }
            return true;
        }
    }
}
