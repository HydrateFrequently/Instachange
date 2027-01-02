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
        public const string kName = "Spiral", kJoins = "climb", kHeight = "climb_height", kRadius = "spiral_radius", kLegs = "spiral_legs", kStart = "start_phase", kPhase = "leg_phase_", kOver = "legs_over", kShape = "spiral_shape";
        /// <summary>The names of the ends, as leg_length has them: of the bridge, and of a leg before its number.</summary>
        public const string kBridge = "A_bridge", kLeg = "A_leg_";
        /// <summary>Behind the name of a road in Plan.begins: the node at its leg.</summary>
        internal const string kEnd = "@";
        public const int kMost = 12;
        /// <summary>So much further out than the lowest turn a leg passes the middle, about.</summary>
        internal const double kSeen = 25;
        /// <summary>Where the legs leave when nobody says so: each further one goes into a gap between those before it.</summary>
        private static readonly double[] s_Phases = { 270, 360, 450, 180, 315, 225, 405, 135, 292.5, 337.5, 247.5, 382.5 };
        /// <summary>The least phase of a leg after that of the bridge, in degrees, and the greatest of all.</summary>
        public const double kFirst = 45, kLast = 1080;
        private const double kEase = 40, kSoft = 20, kSpare = 0.1, kWider = 80, kTurnAll = 2 * Math.PI, kTries = 60, kTriesWhole = 300, kFine = 1, kStep = 5, kHighest = 60, kWidest = 270, kSwing = 35, kOpens = 30;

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
                    new Knob(kOver, 0, 0, 1, "1: a leg close behind another one leaves at once instead of a turn lower, and its way up passes over that leg") { whole = true, preset = true, hard = true },
                    new Knob(kShape, 0, 0, 19999999, "which of the shapes the search came to, as the plan gave it: it is tried first") { whole = true, preset = true, silent = true },
                }.Concat(s_Phases.Select((at, i) => new Knob(kPhase + (i + 1), kFirst, at, kLast, i == 0 ? "degrees on the circle where the first leg goes out, a full turn more is one turn lower" : $"degrees on the circle where leg {i + 1} goes out, a full turn more is one turn lower") { preset = true, hard = true })).ToArray()
            };
        }

        /// <summary>
        /// How far each turn may lie outside the one below, and how far apart the two directions on the circles are then: first what takes the least room, with every edge of a lower road right at the posts
        /// of the higher ones, and then wider and wider. The posts of a turn stand outside both directions of the one below. Between the two they had no place next to the ramps in most tries.
        /// Third, by how much wider the bend is with which the bridge comes in: it crosses what leaves below it sooner then.
        /// Fifth, how much more room there is over the legs that leave near the end of the way up. Fourth, whether a turn comes in where the one below has lost its way up, which is the tightest, or keeps so far out all the way round.
        /// least: between the two directions. over: how many turns lie over the lowest one, both: how many of them over one that has both directions.
        /// </summary>
        internal static List<double[]> Tight(Limits l, Highway h, double least, int over, int both)
        {
            var one = h.whole; double w = Wide(l, h), post = one != null ? l.Post(new Track { street = one.street, all = w, allLanes = one.ahead + one.back }) : l.Post(new Track { kind = Kind.Main, width = w }, h.lanes); var r = new List<double[]>();
            for (int more = 0; more <= kWider; more++)
            {
                double need = w / 2 + l.pillar + post + kSpare + more; bool closes = both > 0; double low = one != null ? l.Width(Ramp(l, h)) / 2 + l.pillar + post + kSpare : w / 2 + l.pillar + post + kSpare; // on one road only a ramp goes on below
                if (closes && s_Close.Contains(more)) foreach (double beside in s_Beside1) r.Add(new[] { low + more, least, 0, 1, beside });
                double shift = closes && one == null ? least + need : need; r.Add(new[] { shift, least, 0, 0, 0 }); if (more % 6 == 5) r.Add(new[] { shift, least, kOpens, 0, 0 });
            }
            return r.OrderBy(x => x[3] > 0 ? 0 : 1).ThenBy(x => over * x[0] + x[1] + x[2] / 4 + x[4] / 3).ToList();
        }

        /// <summary>
        /// So much more room than elsewhere a pillar has to have here: the turns below are bridges too, which the game builds 1 m wider than the same road on the ground. In the owner's first Spiral (1 January 2027)
        /// it refused the pillars that stood 0.1 to 0.2 m clear of an extra lane by the plan's widths, and took those with 0.8 m.
        /// </summary>
        private const double kClear = 0.8;
        /// <summary>From this part of a piece on its joints take too much of it. With a road for each direction the game refused 0.71 to 0.88, between two exits, and took up to 0.62. On one road, where a ramp parts slowly from it, it took up to 0.85.</summary>
        private const double kJoint = 0.65, kJointWhole = 0.86;
        private static bool Folds(Pieces bits) => Corners.Worst(bits.bits, bits.plan.limits.bridge, q => q.y - bits.plan.Ground(q.Flat)) > (bits.bits.Any(b => b.twoWay) ? kJointWhole : kJoint) || Edgy(bits);
        /// <summary>Whether a joint on uneven land lies so near 4 m above it that the game may cut the road right beside it, into a part that is all joint: it takes the height of the land a little differently. On hills it refused a joint 3.9 to 4.1 m up, and took the same one
        /// 0.5 m higher or lower (2 January 2027). On level land it took 11 such presets.</summary>
        private static bool Edgy(Pieces bits)
        {
            Func<P, double> land = q => bits.plan.Ground(q.Flat); double most = bits.bits.Any(b => b.twoWay) ? kJointWhole : kJoint; Dictionary<int, List<Bit>> at = null;
            foreach (var b in bits.bits)
            {
                if (Math.Abs(land(b.a) - land(b.d)) <= kUneven) continue;
                foreach (bool end in new[] { false, true })
                {
                    var q = end ? b.d : b.a; if (Math.Abs(q.y - land(q) - kBank) >= kAbout) continue;
                    if (at == null) { at = new Dictionary<int, List<Bit>>(); foreach (var x in bits.bits) foreach (int n in new[] { x.from, x.to }) { if (!at.TryGetValue(n, out var l)) at[n] = l = new List<Bit>(); l.Add(x); } }
                    var others = at[end ? b.to : b.from]; if (others.Count > 2 && b.Run() >= 1 && Corners.Back(b, end, others) / kCutPart > most) return true;
                }
            }
            return false;
        }
        /// <summary>A road is on a bank below kBank and on a bridge above it, and no part that the game cuts is shorter than kCutPart: see Corners.Worst.</summary>
        private const double kBank = 4, kCutPart = 12, kAbout = 0.3, kUneven = 0.1;

        /// <summary>The metres more that are tried with turns that come in where the way up has ended below them.</summary>
        private static readonly int[] s_Close = { 0, 1, 2, 4 };
        /// <summary>And so much more only over the legs that leave below, where the pillars have the least room.</summary>
        private static readonly double[] s_Beside1 = { 0, 4, 9, 14 };

        private sealed class Leg
        {
            public int number;
            /// <summary>In radians from the bridge: where up joins, and where down leaves.</summary>
            public double up, down;
            /// <summary>So many metres longer it stays high than it has to, to pass over a leg beside it.</summary>
            public double hold;
            /// <summary>Whether its way up passes over the leg that ends the way up, and joins at another place then. And so many metres further out it runs there.</summary>
            public bool over; public double joins, aside;
            /// <summary>The highway that is there and that it runs into, or null, and why it can't.</summary>
            public Stump into; public string no;
            /// <summary>By how much the land beside the circles is too high for a ramp of this leg to get up to it from there.</summary>
            public double under;
        }

        /// <summary>Between the middles of the two directions on the circles: with more than one leg, a ramp has to fit between them where it leaves the inner one.</summary>
        private static double Apart(Limits l, Highway h, int legs) { int lanes = Ramp(l, h); return legs < 2 || h.whole != null ? h.gap : Math.Max(h.gap, (h.lanes + lanes) * l.lane / 2 + (l.Width(h.lanes) + l.Width(lanes)) / 2 + 2); }
        private static double Wide(Limits l, Highway h) => h.whole?.width ?? l.Width(h.lanes);
        private static int Ramp(Limits l, Highway h) => Math.Max(1, Math.Min(h.lanes, l.RampLanes));

        /// <summary>How large a size may become where the shape needs it: no more than what was asked for.</summary>
        private static double Most(Site site, string name, double most) => site.given.TryGetValue(name, out var g) ? g[g.Length - 1] : most;

        /// <summary>
        /// The directions of the bridge and of the legs, seen from the middle. They end close by, so they lie well to the side. How far out each one ends and how far to the side comes from the lanes, from how many turns there
        /// are and from how many of them lie below it: measured on the squares of all highways on 1 January 2027, and nearly always within 5 degrees of them.
        /// </summary>
        private static V[] Arms(Site site, Func<string, double> k)
        {
            var h = site.a; double heading = h.middle.heading[h.middle.Index(0)] + (site.turned ? Math.PI : 0), inner = k(kRadius), lanes = h.whole != null ? (h.whole.ahead + h.whole.back) / 2.0 : h.lanes, more = site.limits.leg - 30;
            var phases = Phases(site, k, (int)Math.Round(k(kLegs))); var up = phases.OrderBy(x => x).ToList(); double start = k(kStart), last = up[Ending(up.Select(x => (x - start) * Math.PI / 180).ToList(), k(kOver) > 0.5)], turns = lanes * (last - start) / 360; bool one = phases.Length < 2;
            Func<double, double, double, V> at = (phase, far, side) => { V way = V.Along(heading - phase * Math.PI / 180); return way * far + way.Turn(Math.PI / 2) * (inner + side); };
            Func<double, V> leg = x =>
            {
                double below = lanes * (last - x) / 360; if (one) return at(x, inner + more + 123 + 15 * lanes, -15 - 3 * lanes); if (x == last) return last < up[up.Count - 1] ? at(x, inner + more + 65 + 23 * lanes, 25) : at(x, inner + more + 52 + 15 * lanes + 20 * turns, 24 - 1.5 * lanes - turns);
                return x > last ? at(x, inner + more + 88 + 12 * lanes, 46 + 14 * lanes) /* with fewer turns those behind the end of the way up swing out over it */ : at(x, inner + more + 64 + 9 * lanes - 7 * below + 13 * turns, 14 - lanes + 18 * below - turns);
            };
            var r = new List<V> { at(start, -more - 94 - 2 * lanes, one ? 18 + 11 * lanes : 33 + 13 * turns) }; r.AddRange(phases.Select(leg)); return r.Select(v => v * (1 / v.Length)).ToArray();
        }

        private static string Say(FormattableString s) => kName + ": " + FormattableString.Invariant(s);

        private static Built Build(Site site, Func<string, double> k)
        {
            if (k(kOver) > 0.5)
            {
                // One leg after the other may leave at once. Where that has no room, all go a turn lower as usual.
                int lays = 0; var r = Build(site, k, 0, 0, 0, true, ref lays); if (r.plan == null ? lays == 0 : Fits(site, r.plan)) return r;
            }
            int all = int.MinValue; var b = Build(site, k, 0, 0, 0, false, ref all); return b.plan != null && !site.lenient && Judge(site, b.plan) == null && Faults(Bits(site, b.plan)) > 0 ? Say($"{Full(k)}") : b; // the game would refuse it
        }
        /// <summary>So many legs have room on every highway, in the places that they get by themselves.</summary>
        internal const int kSure = 7;
        /// <summary>Why nothing fits. With more legs than that, the number is the reason that helps.</summary>
        private static string Full(Func<string, double> k) => Math.Round(k(kLegs)) > kSure ? $"no room for {Math.Round(k(kLegs))} legs, choose fewer" : "the turns are too close over each other";
        /// <summary>The pieces as they will be built. A flipped Spiral is laid out in the mirror, and its roads are cut from their other end when they are turned back: then some pillars stand elsewhere, and one stood in a leg (2 January 2027).</summary>
        private static Pieces Bits(Site site, Plan p) => Solver.Bits(site.turned ? p.Flipped() : p);
        /// <summary>The pillars that are too near a road, where the plan has them.</summary>
        private static List<Post> Near(Site site, Pieces bits)
        {
            var r = PostList.Of(bits, kClear, true).Where(q => q.room < kClear).ToList(); if (site.turned) foreach (var q in r) q.at.x = -q.at.x; return r;
        }
        private static bool Fits(Site site, Plan p) => Judge(site, p) == null && Faults(Bits(site, p)) == 0;
        /// <summary>How many things the game would refuse: pillars too near a road, two roads in each other, and a piece that is all joint.</summary>
        internal static int Faults(Pieces bits) => PostList.Of(bits, kClear, true).Count(q => q.room < kClear) + (Touch.First(bits) == null ? 0 : 1) + (Folds(bits) ? 1 : 0);
        /// <summary>So often a shape with legs over each other is laid out before it is given up.</summary>
        private const int kLays = 600;
        /// <summary>Where the legs leave, in degrees. One whose place wasn't asked for makes way for the others: to the nearest place that is free, and a turn lower where the bridge comes in too late for it.</summary>
        private static double[] Phases(Site site, Func<string, double> k, int count)
        {
            var r = Enumerable.Range(1, count).Select(i => k(kPhase + i)).ToArray(); double first = k(kStart) + kFirst; var had = new List<double>(); var set = Enumerable.Range(1, count).Select(i => site.given.ContainsKey(kPhase + i)).ToArray();
            foreach (var s in Goes(site, k, r)) if (s.Key > 0 && !set[s.Key - 1]) { double at = r[s.Key - 1] + Off(site, k, s.Value, r[s.Key - 1]); while (at < first) at += 360; while (at > kLast) at -= 360; r[s.Key - 1] = at; set[s.Key - 1] = true; }
            for (int i = 0; i < count; i++) if (set[i]) had.Add(r[i]);
            for (int i = 0; i < count; i++)
            {
                if (set[i]) continue; double usual = r[i];
                foreach (double by in s_Beside) { double at = usual + by; while (at < first) at += 360; if (at > kLast || had.Any(x => Math.Abs(Math.IEEERemainder(x - at, 360)) < kNear * 180 / Math.PI - 1e-6)) continue; r[i] = at; break; }
                had.Add(r[i]);
            }
            return r;
        }
        /// <summary>By how many degrees a leg would have to go round to lead straight to an open end.</summary>
        private static double Off(Site site, Func<string, double> k, Stump s, double phase)
        {
            V v = s.at - site.a.middle.At(0, out double heading); double side = Math.Min(0.9, (k(kRadius) + kSeen) / Math.Max(1, v.Length)); return Math.IEEERemainder((heading + (site.turned ? Math.PI : 0) + Math.Asin(side) - Math.Atan2(v.z, v.x)) * 180 / Math.PI - phase, 360);
        }

        /// <summary>Which end runs into which highway that is there: 0 for the bridge, or the number of a leg. Where nobody said it, the one that points there best.</summary>
        private static SortedDictionary<int, Stump> Goes(Site site, Func<string, double> k, double[] phases)
        {
            var r = new SortedDictionary<int, Stump>(); foreach (var s in site.a.stumps) if (s.leg != null) { int at = s.leg == kBridge ? 0 : int.Parse(s.leg.Substring(kLeg.Length)); if (at <= phases.Length) r[at] = s; }
            foreach (var s in site.a.stumps.Where(s => s.leg == null))
            {
                var free = Enumerable.Range(0, phases.Length + 1).Where(i => !r.ContainsKey(i)).ToList(); if (free.Count == 0) break;
                V v = s.at - site.a.middle.At(0, out double heading); double bridge = Math.IEEERemainder((Math.Atan2(v.z, v.x) - heading - (site.turned ? 0 : Math.PI)) * 180 / Math.PI, 360); r[free.OrderBy(i => Math.Abs(i == 0 ? bridge : Off(site, k, s, phases[i - 1]))).First()] = s;
            }
            return r;
        }

        private static readonly double[] s_Beside = Enumerable.Range(0, 73).Select(i => (i % 2 == 0 ? -1 : 1) * ((i + 1) / 2) * 2.5).ToArray();

        /// <summary>The number of the leg that takes the highway, as far as a question says it.</summary>
        internal static int Last(Func<string, double?> given)
        {
            var legs = Enumerable.Range(1, Math.Max(1, Math.Min(kMost, (int)Math.Round(given(kLegs) ?? 3)))).Select(i => new KeyValuePair<int, double>(i, given(kPhase + i) ?? s_Phases[i - 1])).OrderBy(x => x.Value).ToList(); double start = given(kStart) ?? 0;
            return legs[Ending(legs.Select(x => (x.Value - start) * Math.PI / 180).ToList(), (given(kOver) ?? 0) > 0.5)].Key;
        }

        /// <summary>least: the bridge is so high at least. wider: so much wider the turns are than asked for, because the pillars found no place with less. apart: so much further from each other the two directions are on the circles, because two legs add a lane at the same place.</summary>
        private static Built Build(Site site, Func<string, double> k, double least, double wider, double apart, bool overs, ref int lays)
        {
            var h = site.a; var l = site.limits; double height = Math.Max(least, k(kHeight)), inner = k(kRadius) + wider, start = k(kStart), slope = l.highwaySlope; var legs = new List<Leg>(); int count = (int)Math.Round(k(kLegs));
            var phases = Phases(site, k, count); for (int i = 1; i <= count; i++) { double at = (phases[i - 1] - start) * Math.PI / 180; if (at < kFirst * Math.PI / 180 - 1e-9) return Say($"leg {i} leaves before the spiral has begun to turn"); legs.Add(new Leg { number = i, up = at }); }
            var goes = Goes(site, k, phases); foreach (var x in legs) if (goes.TryGetValue(x.number, out var there)) x.into = there; goes.TryGetValue(0, out var before0); foreach (var s in site.a.stumps) if (!goes.ContainsValue(s)) return Say($"there is no {(s.leg == null ? "leg" : "leg " + s.leg.Substring(kLeg.Length))} for {s.id}");
            legs = legs.OrderBy(x => x.up).ToList(); foreach (var x in legs) x.joins = x.up; var last = legs[Ending(legs.Select(x => x.up).ToList(), overs)]; last.down = last.up; { int i = 0; foreach (var x in legs) if (x.up > last.up) { x.over = true; x.joins = last.up - kBefore * ++i; } } var entry = new Leg { into = before0 }; foreach (var x in new[] { entry, last }) if (x.into != null && x.into.One != (h.whole != null)) return Say($"{x.into.id} has {(x.into.One ? "both directions on one road" : "a road for each direction")}, and the highway of the spiral has {(x.into.One ? "a road for each" : "both on one")}: give a prefab like it");
            for (int i = 0; i < legs.Count; i++) for (int j = 0; j < i; j++) if (Math.Abs(Track.Wrap(legs[i].up - legs[j].up)) < kNear - 1e-6) return Say($"legs {Math.Min(legs[i].number, legs[j].number)} and {Math.Max(legs[i].number, legs[j].number)} are too close together");
            foreach (var x in legs) if (x != last) { x.down = x.up; while (!x.over && x.down < last.up + Math.PI / 3) x.down += kTurnAll; }
            Func<string> no = () => legs.Concat(new[] { entry }).Select(x => x.no).FirstOrDefault(x => x != null);
            double all = legs.Max(x => x.down); int over = (int)Math.Floor(all / kTurnAll + 1e-6); double highest = Most(site, kHeight, kHighest), widest = Most(site, kRadius, kWidest); height = Math.Max(height, Math.Min(highest, Math.Ceiling(l.clear * 1.08 * (all + kBelow) / kTurnAll))); double fall = height / (all + kBelow); // more turns need a higher bridge
            if (all > kTurnAll * 0.9 && fall * kTurnAll < l.clear * 1.03) return Say($"a turn climbs only {fall * kTurnAll:0.#} m, and it has to pass {l.clear:0.#} m over itself");
            // The inner direction is the shorter one, so it is the steeper one.
            double wide = fall / (slope * 0.97); if (wide > inner) { if (wide > widest + 1e-6) return Say($"too steep to climb {height:0} m"); inner = wide; }
            // Ends of another length change nothing else: the place is looked for with the usual ones.
            Plan first = null, bad = null; bool longer = false; { var own = site.Begin(kName).stubs; longer = own.ContainsKey(kBridge) || legs.Any(x => own.ContainsKey(kLeg + x.number)); } double raise = 0; int tries = 0, other = 0, lifts = 0; double swing = 0; h.middle.At(0, out double heading);
            int shape = (int)k(kShape) - 1; if (shape >= 0) { int digit = shape / kRooms / s_Others.Length / kWays / kRaises; if (digit >= kWholes != (h.whole != null)) shape = -1; /* of the other kind of highway: nothing in it fits */ else if (h.whole == null) apart = Math.Max(apart, digit * kApart); }
            var room = Tight(l, h, Apart(l, h, legs.Count) + apart, over, (int)Math.Floor(last.up / kTurnAll + 1e-6));
            int begins = shape < 0 || shape % kRooms >= room.Count ? 0 : 1; if (begins > 0) { other = Math.Min(shape / kRooms % s_Others.Length, s_Others.Length - 1); swing = shape / kRooms / s_Others.Length % kWays * kWay; raise = shape / kRooms / s_Others.Length / kWays % kRaises * 0.5; }
            // What the plan before had comes first. When that no longer fits, it looks for the shape that moves the ends least: with the turns near to where they were, and its last leg going on round for about as long. Only then everything is tried.
            double kept = swing, keptRaise = raise; int other0 = Math.Max(0, other - 1); int given = shape % kRooms, wide1 = begins > 0 ? given : 0, place = wide1; int way0 = (int)Math.Round(kept / kWay); var near = Enumerable.Range(0, room.Count).SelectMany(i => Enumerable.Range(0, kWays).Select(w => new { i, w })).OrderBy(c => Math.Abs(c.i - given) * kStepOut + Math.Abs(c.w - way0) * kWayOut + (c.w > 0 == way0 > 0 ? 0 : kWayOut)).ThenBy(c => c.i).Take(kNearest).ToList(); Action afresh = () => { place = 0; other = begins == 3 ? other0 : 0; swing = begins == 3 ? kept : 0; raise = begins == 3 ? keptRaise : 0; foreach (var x in legs) x.aside = 0; };
            Func<bool> again = () => { if (begins == 1 || begins == 2) return true; bool some = begins == 3 ? place < near.Count : place < room.Count && (room[place][3] > 0 || tries++ < (h.whole != null ? kTriesWhole : kTries)); if (some || begins != 3) return some; begins = tries = 0; afresh(); return true; };
            Action skip = () => { if (begins == 3) { other = other0; place++; } else { other = 0; swing = Next(swing); } };
            for (; again(); place += begins == 3 || other > 0 || swing > 0 ? 0 : 1)
            {
                if (Pull.s_Stop != null && Pull.s_Stop()) throw new Pull.Late(); if (site.dropped != null && (first ?? bad) != null && site.dropped()) return first ?? bad; // time is up: of the nearest ones, what there is
                if (begins == 2) { begins = 3; afresh(); } else if (begins == 1) begins = 2; if (begins == 3) swing = near[place].w * kWay; wide1 = begins == 3 ? near[place].i : place;
                double shift = room[wide1][0], wideGap = room[wide1][1];  foreach (var x in legs) x.hold = 0; Plan p = null; Meeting low = null; bool sunk = false;
                for (int i = 0; i < (legs[legs.Count - 1].over ? 40 : 12); i++)
                {
                     if (++lays > kLays) return Say($"{Full(k)}"); p = Lay(site, h, height, all, fall, inner, shift, wideGap, room[wide1][2], room[wide1][3] > 0, room[wide1][4], swing, start * Math.PI / 180, s_Others[other], raise, legs, entry, longer); if (no() != null) return no(); double under = legs.Max(y => y.under); foreach (var y in legs) y.under = 0; if (under > 0 && site.land != null && raise + under >= kRaises / 2 - 1) { sunk = true; break; } if (under > 0 && site.land != null && raise < kRaise) { raise = Math.Ceiling((raise + under + 0.3) * 2) / 2; continue; } Levels.Again(p); low = p.meetings.FirstOrDefault(m => !m.same && Crowded(p, m)); if (low == null) break;
                    var x = legs.FirstOrDefault(y => low.Over.name == Name(site, y, true) || y == last && low.Over.kind == Kind.Main && low.Over.name == Up(site)); // Where the lower one lies on higher land, all circles go up. Otherwise the leg that passes over it stays high for longer.
                    bool lies = site.land != null && raise < kRaise && (!legs.Any(y => y.over) && (x == null || low.a == low.b) || (low.Under == low.a ? low.ia : low.ib).Any(n => low.Under.y[n] < p.Ground(low.Under.p[n]) + 2));
                    if (!lies && x != null) { if (x.over && x.aside < kAside) x.aside += 10; else x.hold += 20; continue; } if (!lies) break; raise = Math.Ceiling(2 * raise + 2 * Math.Max(0.5, Enumerable.Range(0, low.ia.Length).Max(n => p.Clear(low.Under, low.Over) - Math.Abs(low.a.y[low.ia[n]] - low.b.y[low.ib[n]])))) / 2;
                }
                if (sunk) { bad = bad ?? p; raise = begins == 3 ? keptRaise : 0; if (begins != 2) skip(); continue; } // a leg would begin far below the land
                if (begins == 2 && low != null && Crowded(p, low)) continue;
                if (low != null && Crowded(p, low) && swing > 0) { skip(); continue; }
                if (begins == 3 && low != null && Crowded(p, low)) { skip(); continue; }
                if (low != null && Crowded(p, low) && height + 1.5 <= highest + 1e-6) return Build(site, k, height + 1.5, wider, apart, overs, ref lays);
                if (low != null && Crowded(p, low)) return low.a.kind == Kind.Main && low.b.kind == Kind.Main && site.land == null ? Say($"{Full(k)}") : (Built)p; // wider circles don't help
                if (Solver.Spans(p) != null) { bad = bad ?? p; skip(); continue; } var bits = Bits(site, p); var on = Near(site, bits); if (on.Count == 0 && longer) { p = Lay(site, h, height, all, fall, inner, shift, wideGap, room[wide1][2], room[wide1][3] > 0, room[wide1][4], swing, start * Math.PI / 180, s_Others[other], raise, legs, entry); if (no() != null) return no(); Levels.Again(p); bits = Bits(site, p); on = Near(site, bits); if (Solver.Spans(p) != null) { bad = bad ?? p; skip(); continue; } } 
                var touch = on.Count > 0 ? null : Touch.First(bits); bool folds = on.Count == 0 && Folds(bits); if (touch != null && h.whole == null && touch.Item1.track.Length == 2 && touch.Item2.track.Length == 2 /* its two directions, A+ and A- */ && apart + kApart <= kAparts) return Build(site, k, least, wider, apart + kApart, overs, ref lays);
                if (begins == 2 && (on.Count > 0 || touch != null || folds || Judge(site, p) != null)) continue; if (folds && touch == null && site.land != null && begins != 2)
                {
                    // Mostly the game cuts the road there where it comes down to 4 m above the land. All circles a metre or two higher, and that lies elsewhere.
                    if (++lifts <= kLifts) { first = first ?? p; raise++; if (begins != 3 && other == 0 && swing == 0) place--; continue; } lifts = 0; raise -= kLifts;
                }
                if (touch != null || folds) { first = first ?? p; if (h.whole == null || begins == 3) skip(); else { other = 0; swing = 0; place += 2; } continue; } /* on one road a ramp and the highway have not parted yet: only wider turns help */ if (on.Count == 0) { p.lies[kShape] = 1 + wide1 + kRooms * (other + s_Others.Length * ((int)Math.Round(swing / kWay) + kWays * ((int)Math.Round(raise * 2) + kRaises * (h.whole != null ? kWholes : (int)Math.Round(apart / kApart))))); return p; } first = first ?? p;
                // The bridge has a pillar where the circles begin and one at its end. A little further out that may stand beside the road that it stood on.
                bool before = on.All(q => p.begins.TryGetValue(q.track, out V at) && (q.at.Flat - at).Dot(V.Along(heading)) * (site.turned ? -1 : 1) < 8); other = before && entry.into == null /* a joined one keeps its length */ && other + 1 < (begins == 3 ? Math.Min(other0 + kFew, s_Others.Length) : s_Others.Length) ? other + 1 : 0; if (other == 0) skip();
            }
            return wider < kWidens && inner + kWiden <= widest + 1e-6 ? Build(site, k, least, wider + kWiden, apart, overs, ref lays) : first ?? bad;
        }

        private const int kRooms = 200, kNearest = 100, kFew = 4;
        /// <summary>About so many metres an end moves by one more step of room, and that of the last leg by one more step round.</summary>
        private const double kStepOut = 2, kWayOut = 5;
        /// <summary>In such steps the turns get wider where many legs or wide roads leave the pillars no place, and so much at most.</summary>
        private const double kWiden = 10, kWidens = 80;

        /// <summary>By how much longer the bridge before the circles is, in the order in which it is tried.</summary>
        private static readonly double[] s_Others = Enumerable.Range(0, 11).Select(a => a * 10.0).ToArray();
        /// <summary>So much further than its leg the highway goes round where the posts above need it, before it bends back.</summary>
        private const double kWay = 4 * Math.PI / 180, kSwings = 4 * kWay, kSwung = 6 * kWay;
        /// <summary>In so many steps of kWay from 0 on.</summary>
        private const int kWays = 8;
        /// <summary>The steps of the height that the shape's number has room for, and by how much the two directions move apart at a time, and at most: two legs that leave near each other add two lanes.</summary>
        private const int kRaises = 100, kWholes = 5 /* stands there instead of how far they are apart where both are one road */; private const double kApart = 2, kAparts = 8;
        private static double Next(double swing) => swing == 0 ? kSwings : swing == kSwings ? kSwung : 0;
        /// <summary>The least angle between two legs seen from above.</summary>
        private const double kNear = 20 * Math.PI / 180;
        /// <summary>So many radians further down than its end the lowest turn would come to the ground: a leg goes on down until it is out from under the others.</summary>
        private const double kBelow = 1.1;
        /// <summary>So far a ramp has the height of the road that it leaves.</summary>
        private const double kBeside = 75;
        /// <summary>A leg is long enough for its two directions to come together from so far apart, also where they are nearer: then it keeps its length when another leg moves.</summary>
        private const double kSpreads = 45;
        /// <summary>So much longer a leg gets at most, to come down to land that falls away below it.</summary>
        private const double kFollow = 800;
        /// <summary>So much higher the circles go at most, to pass over a leg on higher land.</summary>
        private const double kRaise = 25;
        /// <summary>So many metres more are tried where a joint would be cut short.</summary>
        private const int kLifts = 3;

        /// <summary>So far behind the end of the way up a turn above still keeps clear of it, and over so much of the way round it comes in then.</summary>
        private const double kPast = 0.25, kNarrows = 1.9;
        /// <summary>So much earlier than the leg that it passes over a way up joins, and each further one as much again.</summary>
        private const double kBefore = 35 * Math.PI / 180;
        /// <summary>So far behind that leg the others may be, and so far aside their ways up may run.</summary>
        private const double kBehind = 100 * Math.PI / 180, kAside = 200;
        /// <summary>So much such a way up rises at most on its way over, and so steeply.</summary>
        private const double kRises = 8, kUphill = 0.03;

        /// <summary>Which leg ends the way up, of those in their order: the last one, or an earlier one where fewer turns do then.</summary>
        private static int Ending(List<double> up, bool over)
        {
            int r = up.Count - 1; if (!over) return r; double least = double.MaxValue;
            for (int i = up.Count - 1; i >= 0; i--)
            {
                int behind = up.Count - 1 - i; if (up[up.Count - 1] - up[i] > kBehind) break; double first = up[i] - kBefore * behind; if (behind > 0 && (first < kFirst * Math.PI / 180 || i > 0 && first - up[i - 1] < kNear - 1e-6)) continue;
                double all = up[up.Count - 1]; for (int j = 0; j < i; j++) { double down = up[j]; while (down < up[i] + Math.PI / 3) down += kTurnAll; all = Math.Max(all, down); } if (all < least - 0.1) { least = all; r = i; }
            }
            return r;
        }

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

        private static Plan Lay(Site site, Highway h, double height, double all, double fall, double inner, double shift, double wide, double opens, bool closes, double over1, double swing, double start, double longer, double raise, List<Leg> legs, Leg entry, bool usual = false)
        {
            var l = site.limits; var plan = site.Begin(kName); plan.winds = true; if (usual) { plan.stubs.Remove(kBridge); foreach (var x in legs) plan.stubs.Remove(kLeg + x.number); } plan.lies[kHeight] = height; plan.lies[kRadius] = inner; plan.lies[kStart] = Math.Round(start * 180 / Math.PI, 4); foreach (var x in legs) plan.lies[kPhase + x.number] = Math.Round(x.up * 180 / Math.PI + start * 180 / Math.PI, 4); var one = h.whole; double w = Wide(l, h), c = shift / kTurnAll, stub = l.stubAngle; var last = legs.Last(x => !x.over); int lanes = Ramp(l, h);
            double parts0 = Math.Max(0, last.up - 1.4); // side by side, until the first ramp has to fit between them
            Func<double, double> gap = a => { double t = Math.Max(0, Math.Min(1, (a - parts0) / 1.2)); return h.gap + (wide - h.gap) * t * t * (3 - 2 * t); };
            // A turn needs more room only above one that still has both directions. A change of how far out it lies has to go through the bend: how far out, and how fast that changes.
            double aside = one == null ? wide : (w - l.Width(lanes)) / 2, rimIn = one == null ? 0 : site.turned ? one.Rim(plan, one.backAt, one.back) : one.Rim(plan, one.aheadAt, one.ahead), out1 = legs.Where(x => x.over).Select(x => x.down).Concat(new[] { last.up }).Max() + kPast * 2;
            Func<double, double, double, double> comes = (b, to, by) => { double t = Math.Max(0, Math.Min(1, (to + kNarrows - b) / kNarrows)); return by * (t * t * t * (10 - 15 * t + 6 * t * t) + 60 * t * (1 - t) * (1 - 2 * t) / (kNarrows * kNarrows)); };
            Func<double, double> more = a => { double sum = 0; if (!closes) return 0; for (double b = a + kTurnAll; b - kNarrows < out1; b += kTurnAll) sum += comes(b, last.up + kPast, aside + (one == null ? 0 : rimIn)) + (over1 > 0 ? comes(b, out1, over1) : 0); return sum - (one == null || all <= last.up ? 0 : rimIn * Math.Min(1, (all - Math.Min(all, a)) / kTurnAll)); };
            Func<double, double> round = a => inner + c * Math.Max(0, all - a) + more(Math.Max(0, a)) + opens * Math.Pow(Math.Max(0, 1 - Math.Max(0, a) / 1.6), 2), level = a => a <= 0 ? height : Math.Max(0, height - fall * a);
            double end = one != null ? last.up : all; // on one road both directions go to the last leg, and what else goes down leaves it as a ramp that goes on around
            double own, before = (plan.stubs.TryGetValue(kBridge, out own) && own > l.leg ? Math.Max(own, l.leg + longer) : (own > 0 ? own : l.leg) + longer) + kEase, tail = kEase / inner / 2; plan.stubs[kBridge] = before - kEase;
            // Down: from the bridge to its last leg. Up runs beside it, and ends sooner.
            var down = new Line(); var up = new Line(); down.Add(new V(), 0); down.Straight(before); double s0 = 0;
            while (down.a < end + swing - tail) down.On(1 / round(down.a) * Math.Min(1, (s0 += kFine) / kEase));
            for (int i = 0; i < down.p.Count && down.turned[i] < last.up + swing - tail; i++) up.Add(down.p[i] + V.Along(-down.turned[i] + Math.PI / 2) * gap(down.turned[i]), down.turned[i]);
            down.Open(end + swing, 1 / round(end)); up.Open(last.up + swing, 1 / (round(last.up) + gap(last.up))); int bentDown = down.p.Count, bentUp = up.p.Count; down.Swing(end, 1 / round(end)); up.Swing(last.up, 1 / (round(last.up) + gap(last.up)));
            var ring = down; int longUp = 0, longDown = 0; int bentRing = bentDown, parts = 0; double rimUp = (h.lanes + lanes) * l.lane / 2;
            if (one != null)
            {
                Func<bool, double> rim = isUp => isUp != site.turned ? one.Rim(plan, one.backAt, one.back) : one.Rim(plan, one.aheadAt, one.ahead); rimUp = rim(true);
                if (all > end)
                {
                    // Ramps on the two sides of one road leave and join it at the same place, or well apart.
                    double at = end + swing - 0.1, from1 = at, room = Whole.kApart * 1.1 + (rimUp < 1 ? 25 : 0) /* with one lane each way they run close beside each other */; for (double by = 0; by < 0.7 && legs.Any(x => x != last && Math.Abs(x.up + stub - at) * round(at) < room); by += 0.03) at = from1 - by;
                    if (legs.Any(x => x != last && Math.Abs(x.up + stub - at) * round(at) < room)) at = legs.Where(x => x != last && (x.up + stub <= from1 || x == legs[0])).Max(x => x.up) + stub;
                    parts = down.turned.FindIndex(x => x >= at); ring = new Line(); ring.Add(down.p[parts] + V.Along(-down.turned[parts] - Math.PI / 2) * rim(false), down.turned[parts] + stub); ring.Straight(round(ring.a) * Math.Sin(stub)); while (ring.a < all - tail) ring.On(1 / round(ring.a)); ring.Open(all, 1 / round(all)); bentRing = ring.p.Count;
                }
            }
            // The middle is that of the lowest turn.
            V o = new V(); int many = 0; for (int i = 0; i < bentRing; i++) if (ring.turned[i] > 0.4 && ring.turned[i] > all - kTurnAll && ring.turned[i] < all - 0.4) { o += ring.p[i] + V.Along(-ring.turned[i] - Math.PI / 2) * round(ring.turned[i]); many++; } o = o * (1.0 / Math.Max(1, many));
            double far = round(0) + wide + w; h.middle.At(0, out double heading); double turn = heading + (site.turned ? Math.PI : 0) - start;
            Func<V, V> put = q => (q - o).Turn(turn); double land = 0;
            // The circles stand on the highest land that is below them, and each leg comes down to the land where it is.
            if (plan.land != null) { land = -1e9; foreach (var x in ring == down ? new[] { down } : new[] { down, ring }) for (int i = 0; i < (x == down ? bentDown : bentRing); i += 5) if (x.turned[i] > 0) land = Math.Max(land, plan.Ground(put(x.p[i])) - level(x.turned[i])); land += raise; }
            Func<V, double> ground = q => plan.land == null ? 0 : plan.Ground(put(q)) - land;
            var lines = new List<Tuple<string, Line, bool, Leg, int>>(); // name, line, whether it is up, its leg, where it leaves

            if (entry.into != null)
            {
                // The bridge bends to the highway that is there, seen from the circles, where up goes away on the right.
                int from = (int)(before - kEase - 20); var found = Join(l, entry, kBridge, down.p[from] + V.Along(Math.PI / 2) * (h.gap / 2), Math.PI, h.gap, 0, one != null, true, q => (q.Turn(-turn) + o), turn); if (found == null) return plan;
                foreach (var x in new[] { Tuple.Create(up, found.Item1), Tuple.Create(down, found.Item2) }) { x.Item1.p.RemoveRange(0, from); x.Item1.turned.RemoveRange(0, from); x.Item2.Reverse(); x.Item1.p.InsertRange(0, x.Item2); x.Item1.turned.InsertRange(0, x.Item2.Select(q => 0.0)); }
                bentUp += found.Item1.Count - from; bentDown += found.Item2.Count - from; if (ring == down) bentRing = bentDown; else parts += found.Item2.Count - from; plan.joined[kBridge] = entry.into.id; plan.stubs[kBridge] = found.Item2.Count;
                longUp = found.Item1.Count; longDown = found.Item2.Count;
            }

            // Each leg: up and down side by side, and down has to come out from under the turns above.
            foreach (var x in legs)
            {
                bool mainUp = x == last, mainDown = one != null ? x == last : x.down == all, goesOn = !mainDown && x.down == all; Line a = mainUp ? up : new Line(), b = mainDown ? down : goesOn ? ring : new Line(); int ia = bentUp - 1, ib = goesOn ? parts : bentDown - 1, swung = down.p.Count - bentDown;
                if (!mainUp) ia = Off(a, up, x.joins + stub, rimUp, x.joins); if (goesOn) swung = 0; else if (!mainDown) { double too = x == last ? swing : 0; ib = Off(b, ring, x.down + too + stub, ring == down ? (h.lanes + lanes) * l.lane / 2 : lanes * l.lane, x.down + too); swung = b.p.Count; b.Swing(x.down, 1 / round(x.down)); swung = b.p.Count - swung; }
                V way = V.Along(-x.up), right = V.Right(-x.up); double beyond = one != null && x != last ? Math.Max(h.gap, l.Width(lanes) + 8) : Math.Max(h.gap, l.Width(lanes) + 2); if (x.over) Over(a, x, b.End, right, beyond, stub); V ea = a.End, eb = b.End; double Ga = level(mainUp ? x.up + swing : x.joins + stub), gb = level(x.down + (mainDown || x == last ? swing : 0) + (mainDown || goesOn ? 0 : stub));
                // Until down is out from under everything. All in metres along the leg.
                double sb = eb.Dot(way), sa = ea.Dot(way), beside = (eb - o).Dot(right * -1), clear = o.Dot(way) + Math.Sqrt(Math.Max(0, far * far - beside * beside)) + 10; double steepUp = (mainUp ? l.highwaySlope : l.rampSlope) * 0.93, steepDown = (mainDown ? l.highwaySlope : l.rampSlope) * 0.93, easyUp = fall / (round(x.up) + wide), easyDown = fall / round(x.down);
                if (mainUp && x.hold > 0 || x.over) easyUp = 0; if (x.over) { int n = a.p.Count - 1; double rise = Math.Min(kRises, Math.Max(0, n - kBeside) * kUphill) * x.aside / kAside; for (int i = 0; i <= n; i++) { double t = Math.Max(0, (i - kBeside) / Math.Max(1, n - kBeside)); a.y.Add(Ga + rise * t); } Ga += rise; } double along0 = mainUp && legs[legs.Count - 1].over ? 0 : kBeside;
                Ga -= mainUp ? easyUp * (up.p.Count - bentUp) * kFine : 0; gb -= easyDown * swung * kFine;
                bool brief = l.legToGround < 0.5 && x.into == null; double apart = (eb - ea).Dot(right) - beyond; if (brief && apart > 0 && !(one != null && x == last)) apart = 0; double over = Math.Abs(apart) < 0.3 ? 0 : Math.Sqrt(6 * Math.Abs(apart) * Math.Min(l.legBend, 400));
                double ends = Math.Max(Math.Max(sa + kBeside + x.hold + Ga / steepUp, sb + kBeside + gb / steepDown) + 2 * kSoft, Math.Max(clear, sb + 70) + Math.Max(over, Math.Sqrt(6 * kSpreads * Math.Min(l.legBend, 400)))) + l.leg; if (brief) ends = Math.Max(clear + l.leg, Math.Max(sa + (mainUp ? kSoft : kBeside + 2 * kSoft + l.leg), sb + (mainDown ? kSoft : Math.Max(kSoft, kBeside + 2 * kSoft + l.leg - (x == last ? swung * kFine : 0))))) + over; /* what follows is the player's: the leg ends where nothing lies over it or beside it any more */ string name = kLeg + x.number;
                double fromA = sa, fromB = sb; Func<bool, double, double> sinks = (isUp, s) => { s -= isUp ? fromA : fromB; double by = isUp ? along0 : kBeside; return (isUp ? Ga : gb) - (isUp ? easyUp : easyDown) * Math.Min(s, by) - (isUp ? steepUp : steepDown) * Math.Max(0, s - by - (isUp ? x.hold : 0)); };
                Tuple<List<V>, List<V>> into = null; if (x.into != null) ends = Math.Max(clear, sb + 70);
                for (double most = ends + kFollow; x.into == null && !brief && plan.land != null && ends < most; ends += 4) { var q = way * (ends - 2 * kSoft) + right * ea.Dot(right); if (ground(q) >= Math.Max(sinks(true, ends - 2 * kSoft), sinks(false, ends - 2 * kSoft))) break; }
                // What a leg is longer goes on behind a node, so it moves no pillar before that.
                if (x.into == null) plan.begins[(mainUp ? Up(site) : Name(site, x, true)) + kEnd] = put(way * ends + right * ea.Dot(right)); if (x.into == null) plan.begins[(mainDown ? Down(site) : Name(site, x, false)) + kEnd] = put(way * ends + right * (eb.Dot(right) - apart));
                if (x.into == null && plan.stubs.TryGetValue(name, out own) && own > l.leg) ends += own - l.leg;
                a.Straight(ends - sa); int n0 = b.p.Count; b.Straight(ends - sb); double from = Math.Max(clear, sb + 70);
                for (int i = n0; i < b.p.Count; i++) { double t = over == 0 ? 0 : Math.Max(0, Math.Min(1, (b.p[i].Dot(way) - from) / over)); b.p[i] -= right * (apart * t * t * (3 - 2 * t)); }
                if (x.into != null)
                {
                    double side = eb.Dot(right) - ea.Dot(right); into = Join(l, x, name, way * ends + right * (ea.Dot(right) + side / 2), -x.up, side, 0, one != null && x == last, x == last, q => (q.Turn(-turn) + o), turn); if (into == null) return plan;
                    // Every step is a metre, or the slope would change there.
                    foreach (var z in new[] { a, b }) { z.p.RemoveAt(z.p.Count - 1); z.turned.RemoveAt(z.turned.Count - 1); }
                    into = Tuple.Create(Steps(b.End, new[] { way * ends + right * eb.Dot(right) }.Concat(into.Item1).ToList()), Steps(a.End, new[] { way * ends + right * ea.Dot(right) }.Concat(into.Item2).ToList()));
                    foreach (V q in into.Item2) a.Add(q, a.a); foreach (V q in into.Item1) b.Add(q, b.a); plan.joined[name] = x.into.id; plan.stubs[name] = into.Item1.Count;
                }
                lines.Add(Tuple.Create(mainUp ? Up(site) : Name(site, x, true), a, true, x, ia)); lines.Add(Tuple.Create(mainDown ? Down(site) : Name(site, x, false), b, false, x, ib));
                foreach (bool isUp in new[] { true, false })
                {
                    var q = isUp ? a : b; bool main = isUp ? mainUp : mainDown; double grade = isUp ? steepUp : steepDown;
                    if (main || goesOn && !isUp) foreach (double t in q.turned.Take(isUp ? bentUp : main ? bentDown : bentRing)) q.y.Add(level(t));
                    if (main && entry.into != null) { int n = isUp ? longUp : longDown; double end1 = isUp ? entry.into.rightY : entry.into.leftY; for (int i = 0; i < n; i++) q.y[i] = Within(q.y[i], end1 - land, entry.into.grade, grade, i); if (Math.Abs(q.y[n] - q.y[n - 1]) > 1) { entry.no = Lacks(kBridge, entry.into, Math.Abs(q.y[n] - q.y[n - 1]) / grade); return plan; } }
                    double low = 0; int bent = q.y.Count, five = (int)(kStep / kFine); double g0 = 0, g1 = bent < q.p.Count ? ground(q.p[bent]) : 0;
                    for (int i = bent; i < q.p.Count; i++) { int n = (i - bent) % five; if (n == 0) { g0 = g1; g1 = ground(q.p[Math.Min(q.p.Count - 1, i + five)]); } int past = into == null ? 0 : i - (q.p.Count - 1 - (isUp ? into.Item2 : into.Item1).Count); double at1 = Math.Max(g0 + (g1 - g0) * n / five, sinks(isUp, past > 0 ? q.p[i - past].Dot(way) + past * kFine : q.p[i].Dot(way))); q.y.Add(into == null ? at1 : Within(at1, (isUp ? x.into.leftY : x.into.rightY) - land, x.into.grade, grade, q.p.Count - 1 - i)); if (i - bent < kBeside + 60) low = Math.Max(low, at1 - q.y[i]); }
                    if (low > 0.2) { x.no = Lacks(name, x.into, low / grade); return plan; } // it would have to go down before it has left the circles
                    for (int i = Math.Max(1, bent); i < q.y.Count; i++) q.y[i] = Math.Max(q.y[i], q.y[i - 1] - grade * kFine); for (int i = q.y.Count - 2; i >= bent; i--) q.y[i] = Math.Max(q.y[i], q.y[i + 1] - grade * kFine);
                    if (into != null) { double off = q.y[q.y.Count - 1] - ((isUp ? x.into.leftY : x.into.rightY) - land); if (Math.Abs(off) > 0.3) { x.no = Lacks(name, x.into, Math.Abs(off) / grade); return plan; } }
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
                if (main) { t.first = -t.Length / 2; plan.tops[t.name] = new KeyValuePair<int, double>(back ? -1 : 1, before - kEase + (entry.into == null ? 0 : (back ? longUp : longDown) - (int)(before - kEase - 20))); plan.begins[t.name] = put(V.Along(0) * (before - kEase) + (x.Item3 ? V.Along(Math.PI / 2) * h.gap : new V())); continue; }
                bool under = !x.Item3 && !around && ring != down; var host = tracks[x.Item3 ? Up(site) : under ? lines.First(z => z.Item2 == ring).Item1 : Down(site)]; var line = x.Item3 ? up : under ? ring : down; double along = 0; for (int i = 1; i <= x.Item5; i++) along += (line.p[i] - line.p[i - 1]).Length; double station = back ? host.Last - along : host.first + along;
                int far70 = Math.Min(t.Count - 1, (int)(70 / t.step)); double lift = host.Height(station + (back ? -1 : 1) * far70 * t.step) - t.y[back ? t.Count - 1 - far70 : far70]; if (!x.Item3 || !x.Item4.over) x.Item4.under = Math.Max(x.Item4.under, -lift - 0.5); double fades = Math.Max(60, Math.Abs(lift) * 300); for (int i = 0; i < t.Count; i++) { double s = (back ? t.Count - 1 - i : i) * t.step; t.y[i] = s < 70 ? host.Height(station + (back ? -s : s)) : t.y[i] + lift * Math.Max(0, 1 - (s - 70) / fades); }
                int tip = back ? t.Count - 1 : 0; t.heading[tip] += Track.Wrap(host.heading[host.Index(station)] + (around ? -stub : stub) - t.heading[tip]); // the first metres are straight
                if (back) plan.Attach(t, null, 0, host, station, Side.Right, Side.Right); else plan.Attach(t, host, station, null, 0, around ? Side.Right : Side.Left);
            }
            if (one != null) foreach (string e in new[] { "", kEnd }) if (plan.begins.ContainsKey("A+" + e)) plan.begins["A+-" + e] = (plan.begins["A+" + e] + plan.begins["A-" + e]) * 0.5; plan.highest = Math.Max(plan.highest, site.set.Contains("max_height") ? 0 : 1000); plan.ways.Add("A+ to A+"); plan.ways.Add("A- to A-"); return plan;
        }

        /// <summary>Metres that an end lacks before the highway that is there.</summary>
        private static string Lacks(string name, Stump s, double by) => FormattableString.Invariant($"{name} is {Math.Max(1, by):0} m too short: the interchange needs more room before the highway {s.id}");

        /// <summary>A height so far before a road that is there that it can still be reached: the last metres climb as that one does.</summary>
        private static double Within(double y, double to, double grade, double slope, double far) { double g = Math.Max(-slope, Math.Min(slope, grade)), last = Math.Min(far, kSoft * 2), more = slope * Math.Max(0, far - last); return Math.Max(to - g * last - more, Math.Min(to - g * last + more, y)); }

        /// <summary>
        /// The two directions of an end from a place between them to the highway that is there: what goes away on the right first, then what comes in. Every metre has a place. side: how far apart the two are there, keep: how long
        /// it goes straight on at least, one: they come together on one road, main: the highway itself and no ramps. Null when there is no way, and then x.no says why.
        /// </summary>
        private static Tuple<List<V>, List<V>> Join(Limits l, Leg x, string name, V from, double heading, double side, double keep, bool one, bool main, Func<V, V> local, double turn)
        {
            var s = x.into; x.no = null; double on = s.heading - turn; V right = local(s.right), left = local(s.left), to = (right + left) * 0.5, along = V.Along(on), across = V.Right(on); double wide = (right - left).Dot(across), off = (side - wide) / 2, angle = Math.Min(kCloses, l.stubAngle / 2);
            // On one road the two directions come together at an angle, so they part before the next node. Else they run on side by side.
            bool closes = s.One && !one; double big = Math.Abs(off), bend = main ? Math.Min(l.legBend, 400) : kPart, last = Math.Min(big / 2, kClose * angle), steep = Math.Sqrt((big - last) / bend + angle * angle / 2), more = Math.Max(0, steep - angle) * bend; if (steep < angle) steep = angle;
            double needs = big < 0.05 ? 0 : closes ? last / angle + more + steep * bend : Math.Sqrt(6 * big * bend);
            V away = to - from; if (away.Dot(V.Along(heading)) < needs + 20) { x.no = Lacks(name, s, needs + 20 - away.Dot(V.Along(heading))); return null; }
            var middle = Stumps.Into(from, heading, to, on, keep, !main); if (middle == null) { x.no = FormattableString.Invariant($"no bend of at least {Stumps.Least(!main):0} m radius leads from the crossing into {s.id}, {away.Length:0} m away: turn {name} more towards it, or move the crossing"); return null; }
            for (int i = 1; i <= 6; i++) middle.Add(to + along * (i * 5)); var p = new List<V>(); double left1 = 0; for (int i = 1; i < middle.Count; i++) { V v = middle[i] - middle[i - 1]; double d = v.Length; while (left1 <= d) { p.Add(middle[i - 1] + v * (left1 / d)); left1 += kFine; } left1 -= d; }
            double all = p.Count - 1 - 30 / kFine; if (all < needs) { x.no = Lacks(name, s, needs - all); return null; } var r = new[] { new List<V>(), new List<V>() };
            for (int k = 0; k < 2; k++)
            {
                V node = k == 0 ? right : left; for (int i = 1; i < p.Count; i++)
                {
                    V go = p[Math.Min(p.Count - 1, i + 1)] - p[i - 1]; double far = Math.Max(0, all - i), at = Math.Abs(off); if (needs > 0) { if (closes) { double u = far - last / angle, v = u - more, d = needs - far; at = u <= 0 ? far * angle : d <= 0 ? big : v <= 0 ? last + u * angle + u * u / (2 * bend) : big - d * d / (2 * bend); at = Math.Min(big, at); } else { double u = Math.Min(1, far / needs); at *= u * u * (3 - 2 * u); } }
                    V q = p[i] + V.Right(Math.Atan2(go.z, go.x)) * ((k == 0 ? 1 : -1) * (wide / 2 + Math.Sign(off) * at)); if ((q - node).Dot(along) > -0.5 && far < 40) break; r[k].Add(q);
                }
                r[k].Add(node); r[k] = Steps(from + V.Right(heading) * ((k == 0 ? 1 : -1) * side / 2), r[k]);
            }
            return Tuple.Create(r[0], r[1]);
        }
        /// <summary>The same line with places that are a metre apart.</summary>
        private static List<V> Steps(V from, List<V> line)
        {
            var r = new List<V>(); double all = 0; V was = from; foreach (V q in line) { all += (q - was).Length; was = q; } int n = Math.Max(1, (int)Math.Round(all / kFine)); double step = all / n, on = 0; was = from;
            foreach (V q in line) { V v = q - was; double d = v.Length; while (r.Count < n - 1 && (r.Count + 1) * step <= on + d) r.Add(was + v * (((r.Count + 1) * step - on) / d)); on += d; was = q; }
            r.Add(was); return r;
        }

        /// <summary>So many metres before the node they have that angle, and the bend before that is so wide.</summary>
        private const double kClose = 30, kPart = 250;
        /// <summary>The angle of each direction where two one-lane roads come together on one road.</summary>
        private const double kCloses = 0.11;

        /// <summary>Begins a line beside another one, where that has turned so far, on the outer side and straight on in a direction. Gives where that is.</summary>
        private static int Off(Line line, Line host, double at, double aside, double turned)
        {
            int i = host.turned.FindIndex(x => x >= at); if (i < 0) i = host.p.Count - 1; line.Add(host.p[i] + V.Along(-host.turned[i] + Math.PI / 2) * aside, turned); return i;
        }

        /// <summary>Lays a way up that passes over the leg before it: out from under the turns, and then around to its own leg, beside the way down.</summary>
        private static void Over(Line a, Leg x, V down, V right, double beyond, double stub)
        {
            int at = a.p.Count; Action<double> lay = far => { a.p.RemoveRange(at, a.p.Count - at); a.turned.RemoveRange(at, a.turned.Count - at); a.a = x.joins; a.Straight(far); double s = 0, tail = kEase / kPart0 / 2; while (a.a < x.up - tail) a.On(Math.Min(1, (s += kFine) / kEase) / kPart0); a.Open(x.up, 1 / kPart0); };
            lay(kLeast); double off = (down - a.End).Dot(right) - beyond - x.aside, by = Math.Sin(Math.Min(Math.PI / 2, x.up - x.joins)); if (off < -1) lay(kLeast - off / by);
        }
        /// <summary>The bend of such a way up, and how long it runs straight on at least before it.</summary>
        private const double kPart0 = 110, kLeast = 40;

        private static void Soft(List<double> y)
        {
            int n = y.Count, r = (int)(kSoft / kFine); var sum = new double[n + 1]; for (int i = 0; i < n; i++) sum[i + 1] = sum[i] + y[i];
            for (int i = 0; i < n; i++) { int k = Math.Min(r, Math.Min(i, n - 1 - i)); y[i] = (sum[i + k + 1] - sum[i - k]) / (2 * k + 1); }
        }

        /// <summary>Whether two ramps lie so close to each other because they run into the same node of a road that is there.</summary>
        internal static bool Together(Plan plan, Track a, Track b, IEnumerable<V> at)
        {
            if (plan.joined.Count == 0 || a.kind != Kind.Ramp || b.kind != Kind.Ramp || !plan.goes.TryGetValue(a.name, out int leg) || !plan.goes.TryGetValue(b.name, out int other) || leg != other || !plan.joined.ContainsKey(kLeg + leg)) return false;
            V p = a.p[0], q = b.p[b.Count - 1]; if ((a.p[a.Count - 1] - b.p[0]).Length < (p - q).Length) { p = a.p[a.Count - 1]; q = b.p[0]; } return (p - q).Length < 25 && at.Any(x => (x - p).Length < 50);
        }

        /// <summary>Whether a road goes around the circles: the highway, and the ramp that goes on below it.</summary>
        internal static bool Winds(Plan plan, Track t) => t.kind == Kind.Main || plan.rounds.ContainsKey(t.name);

        /// <summary>Where the road lies over itself: one meeting for each turn between the two, upper road first.</summary>
        internal static void Meet(Plan plan, List<Meeting> to)
        {
            var own = plan.tracks.Where(t => Winds(plan, t)).ToList(); var turned = own.ToDictionary(t => t, t => Turned(plan, t));
            foreach (var a in own) foreach (var b in own)
            {
                double near = (a.width + b.width) / 2 + 1.5; var found = new SortedDictionary<int, List<KeyValuePair<int, int>>>();
                for (int i = 0; i < a.Count; i++)
                {
                    var least = new Dictionary<int, KeyValuePair<double, int>>();
                    for (int j = 0; j < b.Count; j++)
                    {
                        if (a.y[i] < b.y[j] + 0.1) continue; double x = a.p[i].x - b.p[j].x, z = a.p[i].z - b.p[j].z, d = x * x + z * z; if (d > near * near) continue;
                        int k = (int)Math.Round((turned[b][j] - turned[a][i]) / kTurnAll); if (k < 1) continue; if (!least.TryGetValue(k, out var was) || d < was.Key) least[k] = new KeyValuePair<double, int>(d, j);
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

        /// <summary>How far a road has turned from the bridge down to each of its places, always counted as more.</summary>
        private static double[] Turned(Plan plan, Track t)
        {
            plan.rounds.TryGetValue(t.name, out double at); int n = t.Count - 1, from = 0; bool ahead = t.y[0] > t.y[n]; if (plan.tops.TryGetValue(t.name, out var top)) { ahead = top.Key > 0; from = Math.Min(n, (int)(top.Value / t.step)); } if (!ahead) from = n - from;
            return Enumerable.Range(0, t.Count).Select(i => at + ((ahead ? i < from : i > from) ? 0 : Math.Abs(t.heading[i] - t.heading[from]))).ToArray(); // the bridge may bend before its circles
        }

        /// <summary>The ends that are there to pull: that of the bridge, and one for each leg.</summary>
        internal static void Tips(Plan plan)
        {
            foreach (var t in plan.tracks)
            {
                if (!plan.goes.TryGetValue(t.name, out int leg)) continue; bool main = t.kind == Kind.Main, down = main ? plan.tops[t.name].Key > 0 : plan.Out(t) != null;
                foreach (var tip in new[] { main ? Tuple.Create(kBridge, t.name, down ? -1 : 1) : null, Tuple.Create(kLeg + leg, t.name, down ? 1 : -1) })
                    if (tip == null) continue; else if (plan.joined.TryGetValue(tip.Item1, out string id)) plan.snapped.Add(new KeyValuePair<Tuple<string, string, int>, string>(tip, id)); else plan.tips.Add(tip);
            }
        }

        /// <summary>What a reason says where a road that is there lies under it, for the advice in the panel.</summary>
        internal const string kVacant = "its pillars need vacant land";
        /// <summary>
        /// A road that is there and that one of its roads passes over, or null. The pillars stand where the circles need them, so the game refused 30 of 54 over a highway (1 January 2027). Until they can make way for such a road every place
        /// like that is refused, also where no pillar would hit it. The highways that its ends run into are not among those roads.
        /// </summary>
        internal static string Under(Site site, Plan p)
        {
            foreach (var o in site.under)
            {
                double x0 = o.p.Min(q => q.x), x1 = o.p.Max(q => q.x), z0 = o.p.Min(q => q.z), z1 = o.p.Max(q => q.z);
                foreach (var t in p.tracks)
                {
                    if (t.kind == Kind.Fixed) continue; double near = (o.width + t.width) / 2 + kBeyond;
                    foreach (V q in t.p)
                    {
                        if (q.x < x0 - near || q.x > x1 + near || q.z < z0 - near || q.z > z1 + near) continue;
                        for (int i = 1; i < o.p.Length; i++)
                        {
                            V a = o.p[i - 1], d = o.p[i] - a; double l = d.Dot(d), at = l < 1e-9 ? 0 : Math.Max(0, Math.Min(1, (q - a).Dot(d) / l));
                            if ((q - a - d * at).Length < near) return FormattableString.Invariant($"{kName}: {t.name} passes over {o.name} at {q}, and {kVacant}");
                        }
                    }
                }
            }
            return null;
        }
        /// <summary>A bridge is 1 m wider than the plan says, and its first posts stand up to its borders.</summary>
        private const double kBeyond = 2;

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
