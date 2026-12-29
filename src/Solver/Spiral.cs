using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>
    /// A highway that winds down in circles from a high bridge, and legs that leave the circles, as at the Nanpu Bridge in Shanghai. Each leg has a phase: how far the highway has turned from the
    /// bridge down to it, counted over all turns, so 90 and 450 degrees are the same place seen from above, one turn apart. Down is the direction from the bridge, and it runs inside; up runs outside.
    /// Up, a leg joins at its phase, from the outside. Down, it leaves one turn later, so it passes below everything that is in its way, and no leg needs a flyover of its own. Only the last leg takes both
    /// directions at its phase, because up has no circle behind it.
    /// Lines and heights are laid out together, because each follows from the other, so it doesn't go through Levels: that knows no road over itself. The game puts posts straight down from a deck,
    /// 2 to 7 m from its middle, and never onto a road. So one turn can't stand right over another one: each lies as far outside the one below as its posts need.
    /// </summary>
    internal static class Spiral
    {
        public const string kName = "Spiral", kJoins = "climb", kHeight = "climb_height", kRadius = "spiral_radius", kLegs = "spiral_legs", kStart = "start_phase", kPhase = "leg_phase_";
        /// <summary>The names of the ends, as leg_length has them: of the bridge, and of a leg before its number.</summary>
        public const string kBridge = "A_bridge", kLeg = "A_leg_";
        /// <summary>Behind the name of a road in Plan.begins: the node at its leg.</summary>
        internal const string kEnd = "@";
        public const int kMost = 12;
        /// <summary>Where the legs leave when nobody says so: each further one goes into a gap between those before it.</summary>
        private static readonly double[] s_Phases = { 270, 360, 450, 180, 315, 225, 405, 135, 292.5, 337.5, 247.5, 382.5 };
        /// <summary>The least phase of a leg after that of the bridge, in degrees, and the greatest of all.</summary>
        public const double kFirst = 45, kLast = 1080;
        private const double kEase = 40, kSoft = 20, kSpare = 0.1, kWider = 80, kTurnAll = 2 * Math.PI, kTries = 60, kTriesWhole = 300, kFine = 1, kStep = 5, kHighest = 60, kSeen = 25, kWidest = 200, kSwing = 35, kOpens = 30;

        public static IEnumerable<Recipe> All()
        {
            yield return new Recipe
            {
                name = kName, about = "a highway that winds down in circles from a high bridge, with legs that leave the circles", joins = kJoins, least = -1e9, most = 1e9, layers = new int[0], build = Build, arms = Arms,
                knobs = new[]
                {
                    new Knob(kHeight, 20, 30, kHighest, "from the lowest leg up to the bridge") { preset = true },
                    new Knob(kRadius, 80, 80, kWidest, "bend of the lowest and tightest turn") { preset = true, gives = true },
                    new Knob(kLegs, 1, 3, kMost, "how many legs leave the circles") { whole = true, preset = true, hard = true },
                    new Knob(kStart, 0, 0, 359, "degrees on the circle where the bridge comes in") { preset = true, hard = true },
                }.Concat(s_Phases.Select((at, i) => new Knob(kPhase + (i + 1), kFirst, at, kLast, i == 0 ? "degrees on the circle where the first leg goes out, a full turn more is one turn lower" : $"the same for leg {i + 1}") { preset = true, hard = true })).ToArray()
            };
        }

        /// <summary>
        /// How far each turn may lie outside the one below, and how far apart the two directions on the circles are then: first what takes the least room, with every edge of a lower road right at the posts
        /// of the higher ones, and then wider and wider. The posts of a turn stand outside both directions of the one below. Between the two they had no place next to the ramps in most tries.
        /// Third, by how much wider the bend is with which the bridge comes in: it crosses what leaves below it sooner then.
        /// least: between the two directions. over: how many turns lie over the lowest one, both: how many of them over one that has both directions.
        /// </summary>
        internal static List<double[]> Tight(Limits l, Highway h, double least, int over, int both)
        {
            var one = h.whole; double w = Wide(l, h), post = one != null ? l.Post(new Track { street = one.street, all = w, allLanes = one.ahead + one.back }) : l.Post(new Track { kind = Kind.Main, width = w }, h.lanes); var r = new List<double[]>();
            for (int more = 0; more <= kWider; more++)
            {
                double need = w / 2 + l.pillar + post + kSpare + more, shift = one != null || both == 0 ? need : least + need; r.Add(new[] { shift, least, 0 }); if (more % 6 == 5) r.Add(new[] { shift, least, kOpens });
            }
            return r.OrderBy(x => over * x[0] + x[1] + x[2] / 4).ToList();
        }

        private sealed class Leg
        {
            public int number;
            /// <summary>In radians from the bridge: where up joins, and where down leaves.</summary>
            public double up, down;
            /// <summary>So many metres longer it stays high than it has to, to pass over a leg beside it.</summary>
            public double hold;
        }

        /// <summary>Between the middles of the two directions on the circles: with more than one leg, a ramp has to fit between them where it leaves the inner one.</summary>
        private static double Apart(Limits l, Highway h, int legs) { int lanes = Ramp(l, h); return legs < 2 || h.whole != null ? h.gap : Math.Max(h.gap, (h.lanes + lanes) * l.lane / 2 + (l.Width(h.lanes) + l.Width(lanes)) / 2 + 2); }
        private static double Wide(Limits l, Highway h) => h.whole?.width ?? l.Width(h.lanes);
        private static int Ramp(Limits l, Highway h) => Math.Max(1, Math.Min(h.lanes, l.RampLanes));

        /// <summary>How large a size may become where the shape needs it: no more than what was asked for.</summary>
        private static double Most(Site site, string name, double most) => site.given.TryGetValue(name, out var g) ? g[g.Length - 1] : most;

        /// <summary>The directions of the bridge and of the legs, seen from the middle. The bridge starts close by, so it lies well to the side.</summary>
        private static V[] Arms(Site site, Func<string, double> k)
        {
            double heading = site.a.middle.heading[site.a.middle.Index(0)] + (site.turned ? Math.PI : 0), inner = k(kRadius); Func<double, double, bool, V> at = (phase, round, back) => { V way = V.Along(heading - phase * Math.PI / 180); return way * (back ? -site.limits.leg - kEase : Math.Sqrt(Far * Far - round * round)) + way.Turn(Math.PI / 2) * round; };
            var r = new List<V> { at(k(kStart), inner + kSeen * 2, true) }; foreach (double x in Phases(site, k, (int)Math.Round(k(kLegs)))) r.Add(at(x, inner + kSeen, false)); return r.Select(v => v * (1 / v.Length)).ToArray();
        }
        private static double Far => RampSolver.Leg.kFar;

        private static string Say(FormattableString s) => kName + ": " + FormattableString.Invariant(s);

        private static Built Build(Site site, Func<string, double> k) => Build(site, k, 0, 0);
        /// <summary>Where the legs leave, in degrees. One whose place wasn't asked for makes way for the others: to the nearest place that is free, and a turn lower where the bridge comes in too late for it.</summary>
        private static double[] Phases(Site site, Func<string, double> k, int count)
        {
            var r = Enumerable.Range(1, count).Select(i => k(kPhase + i)).ToArray(); double first = k(kStart) + kFirst; var had = new List<double>(); for (int i = 0; i < count; i++) if (site.given.ContainsKey(kPhase + (i + 1))) had.Add(r[i]);
            for (int i = 0; i < count; i++)
            {
                if (site.given.ContainsKey(kPhase + (i + 1))) continue; double usual = r[i];
                foreach (double by in s_Beside) { double at = usual + by; while (at < first) at += 360; if (at > kLast || had.Any(x => Math.Abs(Math.IEEERemainder(x - at, 360)) < kNear * 180 / Math.PI - 1e-6)) continue; r[i] = at; break; }
                had.Add(r[i]);
            }
            return r;
        }
        private static readonly double[] s_Beside = Enumerable.Range(0, 73).Select(i => (i % 2 == 0 ? -1 : 1) * ((i + 1) / 2) * 2.5).ToArray();

        /// <summary>least: the bridge is so high at least. wider: so much wider the turns are than asked for, because the pillars found no place with less.</summary>
        private static Built Build(Site site, Func<string, double> k, double least, double wider)
        {
            var h = site.a; var l = site.limits; double height = Math.Max(least, k(kHeight)), inner = k(kRadius) + wider, start = k(kStart), slope = l.highwaySlope; var legs = new List<Leg>(); int count = (int)Math.Round(k(kLegs));
            var phases = Phases(site, k, count); for (int i = 1; i <= count; i++) { double at = (phases[i - 1] - start) * Math.PI / 180; if (at < kFirst * Math.PI / 180 - 1e-9) return Say($"leg {i} leaves before the spiral has begun to turn"); legs.Add(new Leg { number = i, up = at }); }
            legs = legs.OrderBy(x => x.up).ToList(); var last = legs[legs.Count - 1]; last.down = last.up;
            for (int i = 0; i < legs.Count; i++) for (int j = 0; j < i; j++) if (Math.Abs(Track.Wrap(legs[i].up - legs[j].up)) < kNear - 1e-6) return Say($"legs {Math.Min(legs[i].number, legs[j].number)} and {Math.Max(legs[i].number, legs[j].number)} are too close together");
            foreach (var x in legs) if (x != last) { x.down = x.up; while (x.down < last.up + Math.PI / 3) x.down += kTurnAll; }
            double all = legs.Max(x => x.down); int over = (int)Math.Floor(all / kTurnAll + 1e-6); double highest = Most(site, kHeight, kHighest), widest = Most(site, kRadius, kWidest); height = Math.Max(height, Math.Min(highest, Math.Ceiling(l.clear * 1.08 * (all + kBelow) / kTurnAll))); double fall = height / (all + kBelow); // more turns need a higher bridge
            if (all > kTurnAll * 0.9 && fall * kTurnAll < l.clear * 1.03) return Say($"a turn climbs only {fall * kTurnAll:0.#} m, and it has to pass {l.clear:0.#} m over itself");
            // The inner direction is the shorter one, so it is the steeper one.
            double wide = fall / (slope * 0.97); if (wide > inner) { if (wide > widest + 1e-6) return Say($"too steep to climb {height:0} m"); inner = wide; }
            // Ends of another length change nothing else: the place is looked for with the usual ones.
            Plan first = null, bad = null; bool longer = false; { var own = site.Begin(kName).stubs; longer = own.ContainsKey(kBridge) || legs.Any(x => own.ContainsKey(kLeg + x.number)); } double raise = 0; int tries = 0, other = 0; double swing = 0; h.middle.At(0, out double heading);
            var room = Tight(l, h, Apart(l, h, legs.Count), over, (int)Math.Floor(last.up / kTurnAll + 1e-6));
            for (int wide1 = 0; wide1 < room.Count && tries++ < (h.whole != null ? kTriesWhole : kTries); wide1 += other > 0 || swing > 0 ? 0 : 1)
            {
                double shift = room[wide1][0], wideGap = room[wide1][1];  foreach (var x in legs) x.hold = 0; Plan p = null; Meeting low = null;
                for (int i = 0; i < 12; i++)
                {
                     p = Lay(site, h, height, all, fall, inner, shift, wideGap, room[wide1][2], swing, start * Math.PI / 180, s_Others[other], raise, legs, longer); Levels.Again(p); low = p.meetings.FirstOrDefault(m => !m.same && Crowded(p, m)); if (low == null) break;
                    var x = legs.FirstOrDefault(y => low.Over.name == Name(site, y, true) || y == last && low.Over.kind == Kind.Main && low.Over.name == Up(site)); // Where the lower one lies on higher land, all circles go up. Otherwise the leg that passes over it stays high for longer.
                    int at = low.Under == low.a ? low.ia[low.ia.Length / 2] : low.ib[low.ib.Length / 2]; bool lies = site.land != null && raise < kRaise && (x == null || low.a == low.b || low.Under.y[at] < p.Ground(low.Under.p[at]) + 2);
                    if (!lies && x != null) { x.hold += 20; continue; } if (!lies) break; raise += Math.Max(0.5, Enumerable.Range(0, low.ia.Length).Max(n => p.Clear(low.Under, low.Over) - Math.Abs(low.a.y[low.ia[n]] - low.b.y[low.ib[n]])));
                }
                if (low != null && Crowded(p, low) && swing > 0) { other = 0; swing = Next(swing); continue; }
                if (low != null && Crowded(p, low) && height + 1.5 <= highest + 1e-6) return Build(site, k, height + 1.5, wider);
                if (low != null && Crowded(p, low)) return low.a.kind == Kind.Main && low.b.kind == Kind.Main && site.land == null ? Say($"the turns are too close over each other") : (Built)p; // wider circles don't help
                if (Solver.Spans(p) != null) { bad = bad ?? p; other = 0; swing = Next(swing); continue; } var on = PostList.Of(Solver.Bits(p), 0).Where(q => q.room < 0).ToList(); if (on.Count == 0 && longer) { p = Lay(site, h, height, all, fall, inner, shift, wideGap, room[wide1][2], swing, start * Math.PI / 180, s_Others[other], raise, legs); Levels.Again(p); on = PostList.Of(Solver.Bits(p), 0).Where(q => q.room < 0).ToList(); if (Solver.Spans(p) != null) { bad = bad ?? p; other = 0; swing = Next(swing); continue; } } if (on.Count == 0) return p; first = first ?? p;
                // The bridge has a pillar where the circles begin and one at its end. A little further out that may stand beside the road that it stood on.
                bool before = on.All(q => p.begins.TryGetValue(q.track, out V at) && (q.at.Flat - at).Dot(V.Along(heading)) * (site.turned ? -1 : 1) < 8); other = before && other + 1 < s_Others.Length ? other + 1 : 0; if (other == 0) swing = Next(swing);
            }
            return wider < kWidens && inner + kWiden <= widest + 1e-6 ? Build(site, k, least, wider + kWiden) : first ?? bad;
        }

        /// <summary>In such steps the turns get wider where many legs or wide roads leave the pillars no place, and so much at most.</summary>
        private const double kWiden = 10, kWidens = 80;

        /// <summary>By how much longer the bridge before the circles is, in the order in which it is tried.</summary>
        private static readonly double[] s_Others = Enumerable.Range(0, 11).Select(a => a * 10.0).ToArray();
        /// <summary>So much further than its leg the highway goes round where the posts above need it, before it bends back.</summary>
        private const double kSwings = 16 * Math.PI / 180, kSwung = 24 * Math.PI / 180;
        private static double Next(double swing) => swing == 0 ? kSwings : swing == kSwings ? kSwung : 0;
        /// <summary>The least angle between two legs seen from above.</summary>
        private const double kNear = 20 * Math.PI / 180;
        /// <summary>So many radians further down than its end the lowest turn would come to the ground: a leg goes on down until it is out from under the others.</summary>
        private const double kBelow = 1.1;
        /// <summary>So far a ramp has the height of the road that it leaves.</summary>
        private const double kBeside = 75;
        /// <summary>So much longer a leg gets at most, to come down to land that falls away below it.</summary>
        private const double kFollow = 800;
        /// <summary>So much higher the circles go at most, to pass over a leg on higher land.</summary>
        private const double kRaise = 25;

        private static bool Crowded(Plan p, Meeting m) { for (int n = 0; n < m.ia.Length; n++) if (Math.Abs(m.a.y[m.ia[n]] - m.b.y[m.ib[n]]) < p.Clear(m.Under, m.Over) - 0.05) return true; return false; }

        // In the mirror the highway is driven the other way: what is worked out as down there is up in the end.
        private static string Up(Site site) => site.turned ? "A+" : "A-";
        private static string Down(Site site) => site.turned ? "A-" : "A+";
        private static string Name(Site site, Leg x, bool up) => (up != site.turned ? "up " : "down ") + x.number;

        /// <summary>A line that is laid from the bridge outwards: its places, how far it has turned at each, and its height.</summary>
        private sealed class Line
        {
            public readonly List<V> p = new List<V>(); public readonly List<double> turned = new List<double>(), y = new List<double>(); public double a;
            public V End => p[p.Count - 1];
            public void On(double bend) { double by = bend * kFine; Add(End + V.Along(-(a + by / 2)) * kFine, a + by); }
            public void Add(V q, double turn) { a = turn; p.Add(q); turned.Add(turn); }
            /// <summary>Opens the bend until it has turned so far.</summary>
            public void Open(double to, double bend) { double tail = kEase * bend / 2; while (to - a > 1e-4) On(Math.Min(bend * Math.Sqrt(Math.Min(1, Math.Max(0, (to - a) / tail))) + 1e-5, (to - a) / kFine)); a = to; }
            /// <summary>Bends the other way, back to a direction: so a road that leaves the circles gets out from beside them sooner than straight on.</summary>
            public void Swing(double to, double bend)
            {
                double by = a - to, ease = kSwing; if (by < 1e-6) return; double most = Math.Min(bend, by / ease); int n = (int)Math.Ceiling((by / most + ease) / kFine); double length = n * kFine, sum = 0; Func<int, double> part = i => Math.Min(1, Math.Min(i + 0.5, n - i - 0.5) * kFine / ease);
                for (int i = 0; i < n; i++) sum += part(i) * kFine; for (int i = 0; i < n; i++) On(-by * part(i) / sum); a = to;
            }
            public void Straight(double far) { for (double s = 0; s < far; s += kFine) On(0); }
        }

        private static Plan Lay(Site site, Highway h, double height, double all, double fall, double inner, double shift, double wide, double opens, double swing, double start, double longer, double raise, List<Leg> legs, bool usual = false)
        {
            var l = site.limits; var plan = site.Begin(kName); plan.winds = true; if (usual) { plan.stubs.Remove(kBridge); foreach (var x in legs) plan.stubs.Remove(kLeg + x.number); } plan.lies[kHeight] = height; plan.lies[kRadius] = inner; foreach (var x in legs) plan.lies[kPhase + x.number] = Math.Round(x.up * 180 / Math.PI + start * 180 / Math.PI, 4); var one = h.whole; double w = Wide(l, h), c = shift / kTurnAll, stub = l.stubAngle; var last = legs[legs.Count - 1]; int lanes = Ramp(l, h);
            Func<double, double> gap = a => { double t = Math.Max(0, Math.Min(1, a / 1.2)); return h.gap + (wide - h.gap) * t * t * (3 - 2 * t); };
            Func<double, double> round = a => inner + c * Math.Max(0, all - a) + opens * Math.Pow(Math.Max(0, 1 - Math.Max(0, a) / 1.6), 2), level = a => a <= 0 ? height : Math.Max(0, height - fall * a);
            double end = one != null ? last.up : all; // on one road both directions go to the last leg, and what else goes down leaves it as a ramp that goes on around
            double own, before = (plan.stubs.TryGetValue(kBridge, out own) && own > l.leg ? Math.Max(own, l.leg + longer) : (own > 0 ? own : l.leg) + longer) + kEase, tail = kEase / inner / 2; plan.stubs[kBridge] = before - kEase;
            // Down: from the bridge to its last leg. Up runs beside it, and ends sooner.
            var down = new Line(); var up = new Line(); down.Add(new V(), 0); down.Straight(before); double s0 = 0;
            while (down.a < end + swing - tail) down.On(1 / round(down.a) * Math.Min(1, (s0 += kFine) / kEase));
            for (int i = 0; i < down.p.Count && down.turned[i] < last.up + swing - tail; i++) up.Add(down.p[i] + V.Along(-down.turned[i] + Math.PI / 2) * gap(down.turned[i]), down.turned[i]);
            down.Open(end + swing, 1 / round(end)); up.Open(last.up + swing, 1 / (round(last.up) + gap(last.up))); int bentDown = down.p.Count, bentUp = up.p.Count; down.Swing(end, 1 / round(end)); up.Swing(last.up, 1 / (round(last.up) + gap(last.up)));
            var ring = down; int bentRing = bentDown, parts = 0; double rimUp = (h.lanes + lanes) * l.lane / 2;
            if (one != null)
            {
                Func<bool, double> rim = isUp => isUp != site.turned ? one.Rim(plan, one.backAt, one.back) : one.Rim(plan, one.aheadAt, one.ahead); rimUp = rim(true);
                if (all > end)
                {
                    // Ramps on the two sides of one road leave and join it at the same place, or well apart.
                    double at = end + swing - 0.2, from1 = at, room = Whole.kApart * 1.1; for (double by = 0; by < 0.7 && legs.Any(x => x != last && Math.Abs(x.up + stub - at) * round(at) < room); by += 0.03) at = from1 - by;
                    if (legs.Any(x => x != last && Math.Abs(x.up + stub - at) * round(at) < room)) at = legs.Where(x => x != last && (x.up + stub <= from1 || x == legs[0])).Max(x => x.up) + stub;
                    parts = down.turned.FindIndex(x => x >= at); ring = new Line(); ring.Add(down.p[parts] + V.Along(-down.turned[parts] - Math.PI / 2) * rim(false), down.turned[parts] + stub); ring.Straight(round(ring.a) * Math.Sin(stub)); while (ring.a < all - tail) ring.On(1 / round(ring.a)); ring.Open(all, 1 / round(all)); bentRing = ring.p.Count;
                }
            }
            // The middle is that of the lowest turn.
            V o = new V(); int many = 0; for (int i = 0; i < bentRing; i++) if (ring.turned[i] > 0.4 && ring.turned[i] > all - kTurnAll && ring.turned[i] < all - 0.4) { o += ring.p[i] + V.Along(-ring.turned[i] - Math.PI / 2) * round(ring.turned[i]); many++; } o = o * (1.0 / Math.Max(1, many));
            double far = round(0) + wide + w; h.middle.At(0, out double heading); double turn = heading + (site.turned ? Math.PI : 0) - start;
            Func<V, V> put = q => (q - o).Turn(turn); double land = 0;
            // The circles stand on the highest land that is below them, and each leg comes down to the land where it is.
            if (plan.land != null) { land = -1e9; for (int i = 0; i < bentDown; i += 5) if (down.turned[i] > 0) land = Math.Max(land, plan.Ground(put(down.p[i])) - level(down.turned[i])); land += raise; }
            Func<V, double> ground = q => plan.land == null ? 0 : plan.Ground(put(q)) - land;
            var lines = new List<Tuple<string, Line, bool, Leg, int>>(); // name, line, whether it is up, its leg, where it leaves

            // Each leg: up and down side by side, and down has to come out from under the turns above.
            foreach (var x in legs)
            {
                bool mainUp = x == last, mainDown = one != null ? x == last : x.down == all, goesOn = !mainDown && x.down == all; Line a = mainUp ? up : new Line(), b = mainDown ? down : goesOn ? ring : new Line(); int ia = bentUp - 1, ib = goesOn ? parts : bentDown - 1, swung = down.p.Count - bentDown;
                if (!mainUp) ia = Off(a, up, x.up + stub, rimUp, x.up); if (goesOn) swung = 0; else if (!mainDown) { double too = x == last ? swing : 0; ib = Off(b, ring, x.down + too + stub, ring == down ? (h.lanes + lanes) * l.lane / 2 : lanes * l.lane, x.down + too); swung = b.p.Count; b.Swing(x.down, 1 / round(x.down)); swung = b.p.Count - swung; }
                V way = V.Along(-x.up), right = V.Right(-x.up); V ea = a.End, eb = b.End; double Ga = level(mainUp ? x.up + swing : x.up + stub), gb = level(x.down + (mainDown || x == last ? swing : 0) + (mainDown || goesOn ? 0 : stub));
                // Until down is out from under everything. All in metres along the leg.
                double sb = eb.Dot(way), sa = ea.Dot(way), beside = (eb - o).Dot(right * -1), clear = o.Dot(way) + Math.Sqrt(Math.Max(0, far * far - beside * beside)) + 10; double steepUp = (mainUp ? l.highwaySlope : l.rampSlope) * 0.93, steepDown = (mainDown ? l.highwaySlope : l.rampSlope) * 0.93, easyUp = fall / (round(x.up) + wide), easyDown = fall / round(x.down);
                if (mainUp && x.hold > 0) easyUp = 0;
                Ga -= mainUp ? easyUp * (up.p.Count - bentUp) * kFine : 0; gb -= easyDown * swung * kFine;
                double apart = (eb - ea).Dot(right) - (one != null && x != last ? Math.Max(h.gap, l.Width(lanes) + 8) : h.gap), over = Math.Abs(apart) < 0.3 ? 0 : Math.Sqrt(6 * Math.Abs(apart) * Math.Min(l.legBend, 400));
                double ends = Math.Max(Math.Max(sa + kBeside + x.hold + Ga / steepUp, sb + kBeside + gb / steepDown) + 2 * kSoft, Math.Max(clear, sb + 70) + over + l.leg); string name = kLeg + x.number;
                double fromA = sa, fromB = sb; Func<bool, double, double> sinks = (isUp, s) => { s -= isUp ? fromA : fromB; return (isUp ? Ga : gb) - (isUp ? easyUp : easyDown) * Math.Min(s, kBeside) - (isUp ? steepUp : steepDown) * Math.Max(0, s - kBeside - (isUp ? x.hold : 0)); };
                for (double most = ends + kFollow; plan.land != null && ends < most; ends += 20) { var q = way * (ends - 2 * kSoft) + right * ea.Dot(right); if (ground(q) >= Math.Max(sinks(true, ends - 2 * kSoft), sinks(false, ends - 2 * kSoft))) break; }
                // What a leg is longer goes on behind a node, so it moves no pillar before that.
                plan.begins[(mainUp ? Up(site) : Name(site, x, true)) + kEnd] = put(way * ends + right * ea.Dot(right)); plan.begins[(mainDown ? Down(site) : Name(site, x, false)) + kEnd] = put(way * ends + right * (eb.Dot(right) - apart));
                if (plan.stubs.TryGetValue(name, out own) && own > l.leg) ends += own - l.leg;
                a.Straight(ends - sa); int n0 = b.p.Count; b.Straight(ends - sb); double from = Math.Max(clear, sb + 70);
                for (int i = n0; i < b.p.Count; i++) { double t = over == 0 ? 0 : Math.Max(0, Math.Min(1, (b.p[i].Dot(way) - from) / over)); b.p[i] -= right * (apart * t * t * (3 - 2 * t)); }
                lines.Add(Tuple.Create(mainUp ? Up(site) : Name(site, x, true), a, true, x, ia)); lines.Add(Tuple.Create(mainDown ? Down(site) : Name(site, x, false), b, false, x, ib));
                foreach (bool isUp in new[] { true, false })
                {
                    var q = isUp ? a : b; bool main = isUp ? mainUp : mainDown; double grade = isUp ? steepUp : steepDown;
                    if (main || goesOn && !isUp) foreach (double t in q.turned.Take(isUp ? bentUp : main ? bentDown : bentRing)) q.y.Add(level(t));
                    int bent = q.y.Count, five = (int)(kStep / kFine); double g0 = 0, g1 = bent < q.p.Count ? ground(q.p[bent]) : 0;
                    for (int i = bent; i < q.p.Count; i++) { int n = (i - bent) % five; if (n == 0) { g0 = g1; g1 = ground(q.p[Math.Min(q.p.Count - 1, i + five)]); } q.y.Add(Math.Max(g0 + (g1 - g0) * n / five, sinks(isUp, q.p[i].Dot(way)))); }
                    for (int i = Math.Max(1, bent); i < q.y.Count; i++) q.y[i] = Math.Max(q.y[i], q.y[i - 1] - grade * kFine); for (int i = q.y.Count - 2; i >= bent; i--) q.y[i] = Math.Max(q.y[i], q.y[i + 1] - grade * kFine);
                }
            }
            // Softly over each change of slope. A ramp begins at the height of the road that it leaves.
            foreach (var x in lines.ToList()) Soft(x.Item2.y);
            var tracks = new Dictionary<string, Track>(); var starts = new Dictionary<string, double>();
            foreach (var x in lines.OrderBy(x => x.Item1[0] == 'A' ? 0 : x.Item2 == ring ? 1 : 2))
            {
                bool main = x.Item1[0] == 'A', back = x.Item3; var p = x.Item2.p.Select(put).ToList(); var y = x.Item2.y.Select(v => v + land).ToList();
                if (back) { p.Reverse(); y.Reverse(); }
                var t = Track.Through(x.Item1, main ? Kind.Main : Kind.Ramp, p, kStep, y); t.lanes = main ? h.lanes : lanes; t.width = l.Width(t.lanes); t.radius = main ? inner + (x.Item3 ? h.gap : 0) : 1e9; plan.Add(t, 0); plan.goes[t.name] = x.Item4.number; tracks[x.Item1] = t; if (main && one != null) { bool on = x.Item1 == "A+"; t.both = true; t.lanes = on ? one.ahead : one.back; t.beside = on ? one.aheadAt : one.backAt; t.rim = one.Rim(plan, t.beside, t.lanes); t.width = one.width - 2 * t.beside; t.all = one.width; t.allLanes = one.ahead + one.back; t.street = one.street; }
                bool around = !main && x.Item2 == ring; if (around) { t.collector = true; t.radius = inner; plan.rounds[t.name] = ring.turned[0]; }
                if (main) { t.first = -t.Length / 2; plan.begins[t.name] = put(V.Along(0) * (before - kEase) + (x.Item3 ? V.Along(Math.PI / 2) * h.gap : new V())); continue; }
                bool under = !x.Item3 && !around && ring != down; var host = tracks[x.Item3 ? Up(site) : under ? lines.First(z => z.Item2 == ring).Item1 : Down(site)]; var line = x.Item3 ? up : under ? ring : down; double along = 0; for (int i = 1; i <= x.Item5; i++) along += (line.p[i] - line.p[i - 1]).Length; double station = back ? host.Last - along : host.first + along;
                int far70 = Math.Min(t.Count - 1, (int)(70 / t.step)); double lift = host.Height(station + (back ? -1 : 1) * far70 * t.step) - t.y[back ? t.Count - 1 - far70 : far70]; for (int i = 0; i < t.Count; i++) { double s = (back ? t.Count - 1 - i : i) * t.step; t.y[i] = s < 70 ? host.Height(station + (back ? -s : s)) : t.y[i] + lift * Math.Max(0, 1 - (s - 70) / 60); }
                int tip = back ? t.Count - 1 : 0; t.heading[tip] += Track.Wrap(host.heading[host.Index(station)] + (around ? -stub : stub) - t.heading[tip]); // the first metres are straight
                if (back) plan.Attach(t, null, 0, host, station, Side.Right, Side.Right); else plan.Attach(t, host, station, null, 0, around ? Side.Right : Side.Left);
            }
            if (one != null) foreach (string e in new[] { "", kEnd }) plan.begins["A+-" + e] = (plan.begins["A+" + e] + plan.begins["A-" + e]) * 0.5; plan.highest = Math.Max(plan.highest, site.set.Contains("max_height") ? 0 : 1000); plan.ways.Add("A+ to A+"); plan.ways.Add("A- to A-"); return plan;
        }

        /// <summary>Begins a line beside another one, where that has turned so far, on the outer side and straight on in a direction. Gives where that is.</summary>
        private static int Off(Line line, Line host, double at, double aside, double turned)
        {
            int i = host.turned.FindIndex(x => x >= at); if (i < 0) i = host.p.Count - 1; line.Add(host.p[i] + V.Along(-host.turned[i] + Math.PI / 2) * aside, turned); return i;
        }

        private static void Soft(List<double> y)
        {
            int n = y.Count, r = (int)(kSoft / kFine); var sum = new double[n + 1]; for (int i = 0; i < n; i++) sum[i + 1] = sum[i] + y[i];
            for (int i = 0; i < n; i++) { int k = Math.Min(r, Math.Min(i, n - 1 - i)); y[i] = (sum[i + k + 1] - sum[i - k]) / (2 * k + 1); }
        }

        /// <summary>Whether a road goes around the circles: the highway, and the ramp that goes on below it.</summary>
        internal static bool Winds(Plan plan, Track t) => t.kind == Kind.Main || plan.rounds.ContainsKey(t.name);

        /// <summary>Where the road lies over itself: one meeting for each turn between the two, upper road first.</summary>
        internal static void Meet(Plan plan, List<Meeting> to)
        {
            var own = plan.tracks.Where(t => Winds(plan, t)).ToList();
            foreach (var a in own) foreach (var b in own)
            {
                double near = (a.width + b.width) / 2 + 1.5; var found = new SortedDictionary<int, List<KeyValuePair<int, int>>>();
                for (int i = 0; i < a.Count; i++)
                {
                    var least = new Dictionary<int, KeyValuePair<double, int>>();
                    for (int j = 0; j < b.Count; j++)
                    {
                        if (a.y[i] < b.y[j] + 0.1) continue; double x = a.p[i].x - b.p[j].x, z = a.p[i].z - b.p[j].z, d = x * x + z * z; if (d > near * near) continue;
                        int k = (int)Math.Round((Turned(plan, b, j) - Turned(plan, a, i)) / kTurnAll); if (k < 1) continue; if (!least.TryGetValue(k, out var was) || d < was.Key) least[k] = new KeyValuePair<double, int>(d, j);
                    }
                    foreach (var x in least) { if (!found.TryGetValue(x.Key, out var l)) found[x.Key] = l = new List<KeyValuePair<int, int>>(); l.Add(new KeyValuePair<int, int>(i, x.Value.Value)); }
                }
                foreach (var l in found.Values) for (int i = 0, n; i < l.Count; i = n)
                {
                    n = i + 1; while (n < l.Count && l[n].Key == l[n - 1].Key + 1) n++; var part = l.Skip(i).Take(n - i).ToList(); var m = new Meeting { a = a, b = b, aOver = true, ia = part.Select(x => x.Key).ToArray(), ib = part.Select(x => x.Value).ToArray() };
                    m.at = a.p[m.ia[m.ia.Length / 2]]; m.alongIa = new[] { (double)m.ia.Min(), m.ia.Max() }; m.alongIb = new[] { (double)m.ib.Min(), m.ib.Max() }; m.beside = m.alongIb; m.alongA = m.ia.Length * a.step; m.alongB = (m.ib.Max() - m.ib.Min() + 1) * b.step; to.Add(m);
                }
            }
        }

        /// <summary>How far the road has turned from the bridge down to a place, always counted as more.</summary>
        private static double Turned(Plan plan, Track t, int i) => (plan.rounds.TryGetValue(t.name, out double at) ? at : 0) + Math.Abs(t.heading[i] - t.heading[t.y[0] > t.y[t.Count - 1] ? 0 : t.Count - 1]);

        /// <summary>The ends that are there to pull: that of the bridge, and one for each leg.</summary>
        internal static void Tips(Plan plan)
        {
            foreach (var t in plan.tracks)
            {
                if (!plan.goes.TryGetValue(t.name, out int leg)) continue; bool main = t.kind == Kind.Main, down = main ? t.y[0] > t.y[t.Count - 1] : plan.Out(t) != null;
                if (main) plan.tips.Add(Tuple.Create(kBridge, t.name, down ? -1 : 1)); plan.tips.Add(Tuple.Create(kLeg + leg, t.name, down ? 1 : -1));
            }
        }

        /// <summary>The checks that Levels makes for other plans, and the score.</summary>
        internal static string Judge(Site site, Plan p)
        {
            Levels.Again(p); var l = p.limits;
            foreach (var t in p.tracks.Where(t => t.kind != Kind.Fixed)) for (int i = 0; i < t.Count; i++)
            {
                if (i > 0 && Math.Abs(t.y[i] - t.y[i - 1]) > (p.Slope(t) + 0.002) * t.step) return FormattableString.Invariant($"too steep: {t.name} climbs {Math.Abs(t.y[i] - t.y[i - 1]) / t.step * 100:0.0}% at {t.p[i]}");
                double over = t.y[i] - p.Ground(t, i); if (over < -l.dig - 0.01) return FormattableString.Invariant($"{t.name} would lie {-over:0} m below the land at {t.p[i]}"); if (over > p.highest) return FormattableString.Invariant($"too high: {t.name} is {over:0} m above the ground at {t.p[i]}");
            }
            foreach (var m in p.meetings) if (!m.same) for (int n = 0; n < m.ia.Length; n++)
            {
                double d = m.a.y[m.ia[n]] - m.b.y[m.ib[n]], need = p.Clear(m.Under, m.Over); if (Math.Abs(d) < need - 0.05) return FormattableString.Invariant($"{m.Over.name} passes only {Math.Abs(d):0.0} m over {m.Under.name} at {m.at}, and {need:0.#} are needed");
            }
            string why = Solver.Spans(p); if (why != null) return why; double length = p.tracks.Where(t => t.kind != Kind.Fixed).Sum(t => t.Length); p.score = p.malus + length / 2500; return null;
        }
    }
}
