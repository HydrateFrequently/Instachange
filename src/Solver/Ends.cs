using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>
    /// The second highway ends at the first. It is always worked out with the stem coming from the right of A+: A+ is the near carriageway,
    /// A- the far one, B+ comes in and B- goes out.
    /// </summary>
    internal static class Ends
    {
        private static readonly Knob
            s_Loop = new Knob("loop_radius", 50, 65, 110, "bend of the loop"),
            s_Outer = new Knob("outer_radius", 80, 170, 300, "bend of the two right turns"),
            s_Left = new Knob("left_radius", 90, 170, 320, "bend of the two left turns");

        public static IEnumerable<Recipe> All()
        {
            var trumpet = new[] { s_Loop, s_Outer, new Knob("around", 12, 17, 105, "from the loop to the ramp around it") { high = 45, loops = 1 }, new Knob("swing", 20, 60, 105, "degrees that the ramp around the loop first turns away from the highway"),
                new Knob("swing_radius", 100, 170, 340, "bend of that first turn"), new Knob("loop_stretch", 0, 40, 110, "straight in the middle of the loop, which moves it away from the stem"), new Knob("loop_reach", 0, 10, 160, "straight across the highway before the loop") };
            yield return New("Trumpet", "a loop into the highway, and a ramp around it out of the highway", 50, 130, trumpet, (s, k) => Trumpet(s, k, false));
            yield return New("Trumpet, other way round", "a loop out of the highway, and a ramp around it into the highway", 50, 130, trumpet, (s, k) => { var b = Trumpet(Flip(s), k, true); return b.plan != null ? new Built { plan = b.plan.Flipped() } : b; });
            // One interchange with three presets: kArms shapes one into the other.
            yield return New(kTee, "two flyovers that leave and join on the right", 60, 120, Arms(180, false, s_Left, s_Outer), (s, k) => Wye(s, k, false), Ways);
            yield return Named(New("Evenly split Y", "three highways that meet a third of a turn apart; every ramp leaves and joins on the right", 70, 110, Arms(120, false, Wide(s_Left, 160, 220, 450), Wide(s_Outer, 160, 260, 450)), (s, k) => Wye(s, k, false), Ways));
            yield return Named(New("Narrow Y", "a highway that splits in two; from one arm to the other traffic goes a long way around on the outside, and all ramps leave and join on the right", 80, 100, Arms(40, true, Wide(s_Left, 200, 320, 600), Wide(s_Outer, 200, 400, 800)), (s, k) => Wye(s, k, false), Ways));
            // After the types F-7 and F-8 of California's Highway Design Manual. Where the first highway is there and runs through, the second one leaves it on a slant.
            var fork = Named(New(kFork, "a highway that splits in two; there is no way from one of the two to the other, so one bridge is enough", 80, 100, Arms(40, false, Wide(s_Left, 160, 320, 800), Wide(s_Outer, 160, 320, 800)).Where(x => x.name != "around_radius" && x.name != "outside").ToArray(), (s, k) => Wye(s, k, true), Ways)); fork.through = new double[] { 45, 135 }; fork.missing = 2; yield return fork;
            yield return New("Full Y", "two flyovers that leave and join on the left, between the two directions, which move apart for it", 70, 105, new[] { s_Left, s_Outer, new Knob("spread", 30, 60, 130, "how far the two directions of the highway move apart"), new Knob("lead", 0, 20, 160, "straight before and after the bends") }, (s, k) => Tee(s, k, true));
        }

        internal const string kFork = "Fork";
        private const string kTee = "Semi-directional T";
        /// <summary>The angle between the two arms of a Y: the directions of the first highway, seen from the crossing.</summary>
        public const string kArms = "arms";
        /// <summary>From here on, in degrees, the first highway runs through. Below it all three highways are alike: each splits in two and is joined from two.</summary>
        internal const double kThrough = 135;
        /// <summary>Below this angle the traffic between the arms no longer goes the way that the highway goes, but leaves it on the right.</summary>
        internal const double kNarrow = 90;
        /// <summary>The sizes of the T and the Y: the same ones, each beginning with other arms.</summary>
        private static Knob Wide(Knob k, double from, double usual, double to) => new Knob(k.name, from, usual, to, k.about) { least = k.from };
        private static Knob[] Arms(double arms, bool outside, Knob left, Knob outer) => new[]
        {
            left, outer, new Knob("swing", 0, 6, 40, "degrees that the flyovers first turn away from the highway"), new Knob("swing_radius", 140, 220, 360, "bend of that first turn"), new Knob("lead", 0, 40, 200, "straight before and after the bends"),
            new Knob(kArms, 25, arms, 180, "degrees between the two arms: 180 is a T, 120 an even split, and less a narrow Y") { hard = true, preset = true },
            new Knob("around_radius", 80, 130, 260, "in a narrow Y, bend of the ramps from one arm to the other"),
            new Knob("outside", 0, outside ? 1 : 0, 1, "1: in a narrow Y both ramps between the arms go around on the outside, 0: one of them turns between the arms") { whole = true, preset = true }
        };

        private static Recipe Named(Recipe r) { r.named = true; return r; }
        private static Recipe New(string name, string about, double least, double most, Knob[] knobs, Func<Site, Func<string, double>, Built> build, Func<Site, Func<string, double>, V[]> arms = null) => new Recipe { arms = arms, name = name, about = about, joins = "end", least = least, most = most, knobs = knobs, build = build };

        private static Site Flip(Site s)
        {
            var r = new Site { a = Flip(s.a), b = Flip(s.b), limits = s.limits, turned = s.turned, driven = !s.driven };
            if (s.land != null) { var land = s.land; r.land = q => land(new V(-q.x, q.z)); }
            if (s.real != null) { var real = s.real; r.real = q => real(new V(-q.x, q.z)); }
            if (s.graded != null) { var graded = s.graded; r.graded = q => graded(new V(-q.x, q.z)); }
            foreach (var t in s.through) r.through.Add(t.Flipped(t.name)); r.goals.AddRange(s.goals.Select(x => x.Mirrored())); r.oldEnds.AddRange(s.oldEnds.Select(x => x.Mirrored()));
            foreach (var g in s.given) r.given[g.Key] = g.Value.Select(v => Pull.Turned(g.Key, v)).ToArray();
            return r;
        }
        /// <summary>The stem comes from the same side as before: only then is the way in the way out.</summary>
        private static Highway Flip(Highway h) { var r = Turned(h); r.middle = Turned(h.middle.Flipped(h.middle.name)); return r; }
        internal static Highway Turned(Highway h) => new Highway { middle = Turned(h.middle), lanes = h.lanes, gap = h.gap, one = h.oneBack, oneAt = h.oneBackAt, oneBack = h.one, oneBackAt = h.oneAt, stays = h.stays, loose = h.loose, whole = h.whole?.Turned() };
        /// <summary>The same line driven the other way.</summary>
        internal static Track Turned(Track t) { var r = t.Beside(t.name, 0, true); r.radius = t.radius; r.begin = -t.end; r.end = -t.begin; if (t.floor != null) r.floor = Enumerable.Reverse(t.floor).ToArray(); return r; }

        /// <summary>The four one-way roads, and how far the stem turns to the left of A+ (between 0 and half a turn).</summary>
        private static Plan Begin(Site site, string type, double spread, out Track near, out Track far, out Track way, out Track back, out double angle)
        {
            var plan = site.Begin(type); var a = site.a; double t = 2 * Math.PI - site.Angle;
            if (t > Math.PI) { a = Turned(a); t -= Math.PI; }
            angle = t;
            var A = site.Carriageways(a, plan, 0); near = A[0]; far = A[1];
            if (spread > 0)
            {
                // The far carriageway swings out and back, gently enough for a highway.
                double half = 260 + spread * 2, ease = 180 + spread * 3;
                var f = far; var moved = f.Moved(s => { double u = Math.Max(0, Math.Min(1, (half + ease - Math.Abs(s)) / ease)); return spread * u * u * u * (10 - 15 * u + 6 * u * u); });
                plan.tracks[plan.tracks.IndexOf(far)] = moved; far = moved; plan.bent[far.name] = half + ease;
            }
            var B = site.Carriageways(site.b, plan, 0.3); way = B[0]; back = B[1];
            return plan;
        }

        private static Built Finish(Plan plan, Track way, Track back, Track into, Track outof, double right, double rightOut)
        {
            // What is left of the stem ends where its ramps begin.
            double end = plan.Out(into).station, start = plan.In(outof).station;
            if (end < right + 40 || start > rightOut - 40) return "the ramps of the stem are in each other's way";
            plan.Cut(way, way.first, end); plan.Cut(back, start, back.Last);
            foreach (string w in new[] { "B+ to A+", "B+ to A-", "A+ to B-", "A- to B-" }) plan.ways.Add(w);
            return plan;
        }

        private static Built Trumpet(Site site, Func<string, double> k, bool turned)
        {
            var plan = Begin(site, "Trumpet", 0, out var near, out var far, out var way, out var back, out double t); string why; plan.turned ^= turned;
            double r = k("loop_radius"), al = k("swing") * Math.PI / 180;
            var loop = plan.Fit("loop", way, far, Math.PI - t - 2 * Math.PI, new[] { Part.Straight(k("loop_reach")) }.Concat(Crossings.Loop(r, k("loop_stretch"), -Math.PI - t)).ToArray(), 40, -r - 20, 0.5, out why, Side.On, lanes: 1);
            if (loop == null) return why;
            if (plan.In(loop).station > -30) return "loop: no room for it beside the stem";
            double rr = r + k("around");
            // The straight part of the ramp around the loop decides how far out it passes: long enough to clear the loop.
            double want = 0; string swings = Solver.One(Settings.kSwings, "around"); bool stays = site.given.TryGetValue(swings, out var asked); double least = stays ? asked[0] / kWider : 0;
            Func<double, bool, Track> with = (more, first) => plan.Fit("around", far, back, t, new[] { Part.Bend(-al, k("swing_radius")), Part.Straight(30), Part.Rest(rr + more * kWider), Part.Straight(20 + more * 14) }, -rr * 2 - (first ? 150 : 200), -40, 0.4, out why, Side.Right, Side.On);
            Func<Track, bool> clear = x => { want = (loop.width + x.width) / 2 + 3; return Gap(x, loop) >= want; };
            Func<Track> lay = () =>
            {
                double before = -1; for (int i = -1; i < 13; i++)
                {
                    double more = least + Math.Max(0, i < 5 ? i + (stays ? 0 : 1) : 2 * i - 3); var x = with(more, i < 0); if (x == null) return null;
                    if (!clear(x)) { Crossings.Drop(plan, x); before = more; continue; }
                    // While a player changes the loop this ramp makes way only as much as it has to, not by the whole step.
                    if (stays && before >= least && more > before) { Crossings.Drop(plan, x); double few = before, enough = more; while (enough - few > 0.04) { double mid = (few + enough) / 2; var y = with(mid, false); if (y != null && clear(y)) enough = mid; else few = mid; if (y != null) Crossings.Drop(plan, y); } more = enough; x = with(more, false); if (x == null) return null; clear(x); }
                    plan.ramps[swings] = Math.Round(more * kWider + 0.0005, 3); return x;
                }
                why = "around: runs into the loop"; return null;
            };
            // Where the loop was pulled this keeps its place, and makes way from there. Then it is pulled itself.
            plan.later = true; var around = Pull.Beside(plan, new[] { loop }, lay, x => Gap(x, loop) >= want) ?? lay(); plan.later = false; if (around == null) return why; Pull.Apply(plan, around); if (Gap(around, loop) < want) return "around: runs into the loop";
            return Rights(plan, near, way, back, loop, around, t, k);
        }

        /// <summary>How many metres wider the bend of the ramp around the loop gets with each step further out.</summary>
        private const double kWider = 9;
        private static double Gap(Track a, Track b) { double d = 1e9; for (int i = 0; i < a.Count; i += 2) for (int j = 0; j < b.Count; j += 2) d = Math.Min(d, (a.p[i] - b.p[j]).Length); return d; }

        private static Built Rights(Plan plan, Track near, Track way, Track back, Track into, Track outof, double t, Func<string, double> k)
        {
            string why;
            double radius = k(Solver.One("outer_radius", "right in")), other = k(Solver.One("outer_radius", "right out"));
            var right = plan.Fit("right in", way, near, -t, new[] { Part.Rest(radius) }, -radius - 100, radius + 100, 0.2, out why); if (right == null) return why;
            var left = plan.Fit("right out", near, back, -(Math.PI - t), new[] { Part.Rest(other) }, -other - 100, other + 100, 0.2, out why); if (left == null) return why;
            return Finish(plan, way, back, into, outof, plan.Out(right).station, plan.In(left).station);
        }

        private static Built Tee(Site site, Func<string, double> k, bool y)
        {
            var plan = Begin(site, y ? "Full Y" : "Semi-directional T", y ? k("spread") : 0, out var near, out var far, out var way, out var back, out double t); string why;
            double r = k(Solver.One("left_radius", "left in")), ro = k(Solver.One("left_radius", "left out")), lead = k("lead"), swing = y ? 0 : k("swing") * Math.PI / 180, r1 = y ? 0 : k("swing_radius"); var on = y ? Side.Left : Side.Right;
            var a = new List<Part> { Part.Straight(lead), Part.Rest(r), Part.Straight(lead) }; var b = new List<Part> { Part.Straight(lead), Part.Rest(ro), Part.Straight(lead) };
            if (swing > 0.03) { a.Add(Part.Bend(-swing, r1)); b.Insert(0, Part.Bend(-swing, r1)); }
            var into = plan.Fit("left in", way, far, Math.PI - t, a, -r, r + 60, 0.6, out why, Side.On, on); if (into == null) return why;
            var outof = plan.Fit("left out", far, back, t, b, -ro - 60, ro, 0.5, out why, on, Side.On); if (outof == null) return why;
            return Rights(plan, near, way, back, into, outof, t, k);
        }

        // ---- the T and the Y ----

        private static double Rad(double degrees) => degrees * Math.PI / 180;

        /// <summary>A highway whose two sides lie closer together: it turns by so much to the left on its way through, half of that on each side of the crossing.</summary>
        private static Highway Bowed(Highway h, double turn)
        {
            // Never tighter than 510 m, which is a bend for a highway.
            double w = Math.Max(150, 382 * Math.Abs(turn)); var m = h.middle; int n = m.Count, zero = m.Index(0); var by = Enumerable.Range(0, n).Select(i => { double x = Math.Max(-1, Math.Min(1, m.Station(i) / w)); return turn * (0.75 * x - 0.25 * x * x * x); }).ToArray();
            var t = m.Part(m.first, m.Last); t.p = new V[n]; t.heading = new double[n]; t.y = t.floor = null;
            for (int i = 0; i < n; i++) t.heading[i] = m.heading[i] + by[i];
            t.p[zero] = m.p[zero]; for (int i = zero + 1; i < n; i++) t.p[i] = t.p[i - 1] + (m.p[i] - m.p[i - 1]).Turn((by[i] + by[i - 1]) / 2); for (int i = zero - 1; i >= 0; i--) t.p[i] = t.p[i + 1] + (m.p[i] - m.p[i + 1]).Turn((by[i] + by[i + 1]) / 2);
            t.radius = Math.Min(m.radius, turn == 0 ? 1e9 : w / (0.75 * Math.Abs(turn))); return Like(h, t);
        }
        private static Highway Like(Highway h, Track middle) { var r = new Highway { middle = middle, lanes = h.lanes, gap = h.gap, ahead = h.ahead, behind = h.behind, one = h.one, oneAt = h.oneAt, oneBack = h.oneBack, oneBackAt = h.oneBackAt, stays = h.stays, loose = h.loose, whole = h.whole, there = h.there }; r.stumps.AddRange(h.stumps); return r; }

        /// <summary>One arm of a new highway: the part before the crossing or behind it, turned, and straight on for a while past the crossing.</summary>
        private static Track Arm(Track m, bool ahead, double turn)
        {
            const int kPast = 80; int zero = m.Index(0), n = ahead ? m.Count - zero : zero + 1; V at = m.p[zero]; double h = m.heading[zero];
            var t = m.Part(m.first, m.Last); t.p = new V[n + kPast]; t.heading = new double[n + kPast]; t.y = t.floor = null; t.first = ahead ? -kPast * m.step : m.Station(0);
            for (int i = 0; i < t.p.Length; i++)
            {
                int k = ahead ? zero - kPast + i : i; bool on = ahead ? k >= zero : k <= zero;
                t.p[i] = at + ((on ? m.p[k] - at : V.Along(h) * ((k - zero) * m.step))).Turn(turn); t.heading[i] = (on ? m.heading[k] : h) + turn;
            }
            return t;
        }

        /// <summary>
        /// The first highway of a Y as its arms lie: one that runs through and bows, or, below kThrough, no highway but the two halves, each on its own line: the one before the crossing and the one behind it.
        /// The plan is made of these, and what the player sees before there is one shows them.
        /// </summary>
        private static Highway Laid(Site site, double arms, out Track[] halves)
        {
            var h = site.a; double bow = Math.PI - Rad(arms), t = 2 * Math.PI - site.Angle; halves = null; // away from the highway that ends
            if (arms >= kThrough) return bow > 0.001 ? Bowed(h, t > Math.PI ? -bow : bow) : h;
            var m = t > Math.PI ? Turned(h.middle) : h.middle; halves = new[] { Arm(m, false, -bow / 2), Arm(m, true, bow / 2) }; return null;
        }

        /// <summary>The line of one side of the first highway of a Y, before (-1) or behind (1) the crossing, and in which direction it goes out there along that line. See Laid.</summary>
        internal static Track OneSide(Site site, int way, out int on)
        {
            var through = Laid(site, site.arms, out var halves); on = way; if (through != null) return through.middle; bool turned = 2 * Math.PI - site.Angle > Math.PI; on = turned ? -way : way; return halves[on < 0 ? 0 : 1];
        }
        /// <summary>By how much each of the two turns away from the highway that ends, as half of Plan.bow.</summary>
        internal static double Half(Site site) => (Math.PI - Rad(site.arms)) / 2 * (2 * Math.PI - site.Angle > Math.PI ? -1 : 1);

        /// <summary>What is there, or runs into what is there, lies as it lies. Not the arms of a Y that bend into it with everything beside them: see Warp.Join.</summary>
        private static bool Lies(Site site) => site.a.stays || site.a.stumps.Count > 0 && site.arms >= 180;

        /// <summary>The directions of the two arms from the crossing.</summary>
        private static V[] Ways(Site site, Func<string, double> k)
        {
            Track[] halves = null; var h = Lies(site) ? site.a : Laid(site, k(kArms), out halves);
            return halves != null ? new[] { Leg.Way(halves[0], false), Leg.Way(halves[1], true) } : new[] { Leg.Way(h.middle, true), Leg.Way(h.middle, false) };
        }

        /// <summary>From a T to a narrow Y: the angle between the arms decides which.</summary>
        private static Built Wye(Site site, Func<string, double> k, bool fork)
        {
            var h = site.a; double arms = k(kArms);
            if (Lies(site)) { V x = h.middle.At(500, out _) - h.middle.At(0, out _), z = h.middle.At(-500, out _) - h.middle.At(0, out _); arms = Math.Round(Math.Acos(Math.Max(-1, Math.Min(1, x.Dot(z) / x.Length / z.Length))) * 180 / Math.PI, 1); var there = fork ? Branch(site, k) : Tee(site, k, false); if (there.plan != null) there.plan.lies[kArms] = arms; return there; }
            double bow = Math.PI - Rad(arms), t = 2 * Math.PI - site.Angle; int side = t > Math.PI ? -1 : 1; // away from the highway that ends
            Built r; var through = Laid(site, arms, out var halves);
            if (through != null) { if (through != h) { site = site.Copy(); site.a = h = through; } r = fork ? Branch(site, k) : Tee(site, k, false); }
            else
            {
                // Where the ways around come back too close to the other ramps, they get longer.
                Func<Built, bool> shorter = x => x.plan == null && x.why.Contains(" across") && x.why.EndsWith("too close together", StringComparison.Ordinal);
                double longer = 0; r = Split(site, k, halves, bow, 0, fork); while (!fork && arms < kNarrow && longer < 180 && shorter(r)) r = Split(site, k, halves, bow, longer += 60);
                if (r.plan != null && longer > 0) for (double few = longer - 60, enough = longer; enough - few > 1;) { double mid = (few + enough) / 2; var x = Split(site, k, halves, bow, mid); if (x.plan == null) few = mid; else { enough = mid; r = x; } }
            }
            if (r.plan != null) { r.plan.legs.Add(h); r.plan.bow = bow * side; } return r;
        }

        /// <summary>
        /// The first highway runs through and the second one branches off it: two ramps between it and the side of the first that it goes on from without a sharp turn. The one that turns to the left passes over the highway,
        /// and both join on the right.
        /// </summary>
        private static Built Branch(Site site, Func<string, double> k)
        {
            var plan = Begin(site, kFork, 0, out var near, out var far, out var way, out var back, out double t); string why; double lead = k("lead"), swing = k("swing") * Math.PI / 180, r1 = k("swing_radius"); int two = site.b.lanes == 2 || site.b.lanes == 3 ? 2 : 1;
            Func<Track, int> lanes = host => Math.Max(site.limits.RampLanes, host.both ? Math.Min(two, host.lanes) : two); // a two-way highway gets no extra lanes for a ramp, so one of two lanes needs as many there
            bool ahead = t <= Math.PI / 2 + 1e-6; string left = ahead ? "left out" : "left in", right = ahead ? "right in" : "right out"; double r = k(Solver.One("left_radius", left)), o = k(Solver.One("outer_radius", right)), turn = ahead ? t : Math.PI - t, reach = r * Math.Tan(turn / 2) + 60, far1 = o * Math.Tan(turn / 2) + 60;
            var parts = new List<Part> { Part.Straight(lead), Part.Rest(r), Part.Straight(lead) }; if (swing > 0.03) parts.Insert(ahead ? 0 : 3, Part.Bend(-swing, r1));
            var over = ahead ? plan.Fit(left, far, back, turn, parts, -reach, reach, 0.5, out why, Side.Right, Side.On, lanes(far)) : plan.Fit(left, way, far, turn, parts, -reach, reach, 0.6, out why, Side.On, Side.Right, lanes(far)); if (over == null) return why;
            var beside = ahead ? plan.Fit(right, way, near, -turn, new[] { Part.Rest(o) }, -far1, far1, 0.2, out why, Side.On, Side.Right, lanes(near)) : plan.Fit(right, near, back, -turn, new[] { Part.Rest(o) }, -far1, far1, 0.2, out why, Side.Right, Side.On, lanes(near)); if (beside == null) return why;
            plan.Cut(way, way.first, plan.Out(ahead ? beside : over).station); plan.Cut(back, plan.In(ahead ? over : beside).station, back.Last);
            plan.ways.Add(ahead ? "B+ to A+" : "B+ to A-"); plan.ways.Add(ahead ? "A- to B-" : "A+ to B-"); return plan;
        }

        /// <summary>
        /// Three highways that all end in the middle. Each goes on as one ramp and gives off the other one on its right, and begins as one ramp and is joined
        /// by the other one on its right. lines: the two arms, see Laid. bow: how much less than half a turn lies between them. longer: added to the straights of the ways around. fork: without any way from one arm to the other.
        /// </summary>
        private static Built Split(Site site, Func<string, double> k, Track[] lines, double bow, double longer, bool fork = false)
        {
            var plan = site.Begin("Y"); var h = site.a; double t = 2 * Math.PI - site.Angle, half = bow / 2; string why; if (t > Math.PI) t -= Math.PI;
            if (site.limits.layers > 0) return FormattableString.Invariant($"a Y whose arms are less than {kThrough:0} degrees apart has no road that runs through, so layers can only be 0");
            double least = Rad(6); if (Math.PI - t - half < least || t - half < least) return "the highway that ends lies too close to one of the arms: turn it more to the middle between them";
            bool narrow = Math.PI - bow < Rad(kNarrow) - 1e-6, outside = narrow && !fork && k("outside") > 0.5;
            var roads = new Track[4];
            for (int i = 0; i < 4; i++)
            {
                // Into the crossing on the first arm, out on the second, in on the second, out on the first.
                bool back = i > 1; var line = lines[i == 0 || i == 3 ? 0 : 1]; var x = roads[i] = line.Beside(h.middle.name + (back ? "-" : "+") + (i % 2 == 1 ? " on" : ""), (back ? -1 : 1) * h.gap / 2, back);
                x.kind = Kind.Main; x.lanes = h.lanes; x.width = site.limits.Width(h.lanes); x.y = null; plan.Add(x, 0);
            }
            Track inOne = roads[0], outTwo = roads[1], inTwo = roads[2], outOne = roads[3]; var B = site.Carriageways(site.b, plan, 0); Track way = B[0], back2 = B[1];
            double rl = k(Solver.One("left_radius", "left in")), rm = k(Solver.One("left_radius", "left out")), rr = k(Solver.One("outer_radius", "right in")), rs = k(Solver.One("outer_radius", "right out")), swing = Rad(k("swing")), r1 = k("swing_radius"), lead = k("lead");
            // Two lanes for each way where the highway has three; more lanes than five does the game not have beside each other.
            Func<Highway, int> lanes = x => x.lanes == 2 || x.lanes == 3 ? 2 : 1; int two = Math.Max(site.limits.RampLanes, Math.Min(lanes(h), lanes(site.b))), one = Math.Max(site.limits.RampLanes, narrow ? 1 : lanes(h));
            double tl = Math.PI - t - half, tm = t - half; // how much the flyovers from and to the highway that ends turn to the left. The right turns turn as much on the other side.
            // Where they hardly turn they would cross each other at a flat angle, on a bridge too long for its pillars: they turn further, and back.
            Func<double, double, Part[]> left = (turn, r) => narrow && swing > 0.03 ? new[] { Part.Rest(r), Part.Straight(lead / 2), Part.Bend(-swing, r1) } : new[] { Part.Rest(r) };
            Func<double, double, Part[]> other = (turn, r) => narrow && swing > 0.03 ? new[] { Part.Bend(-swing, r1), Part.Straight(lead / 2), Part.Rest(r) } : new[] { Part.Rest(r) };
            var li = plan.Fit("left in", way, outOne, tl, left(tl, rl), -rl * tl / 2 - 60, rl * tl / 2 + 60, 0.5, out why, Side.On, Side.On, two, true); if (li == null) return why;
            var lo = plan.Fit("left out", inTwo, back2, tm, other(tm, rm), -rm * tm / 2 - 60, rm * tm / 2 + 60, 0.7, out why, Side.On, Side.On, two, true); if (lo == null) return why;
            // Which way is a road's own and which one leaves it on the right, or joins it there: in a narrow Y the long way around is the ramp, otherwise the right turn.
            Side own = narrow || fork ? Side.On : Side.Right; double ra1 = fork ? 0 : k(narrow ? Solver.One("around_radius", "left across") : Solver.One("left_radius", "left across")), ra2 = fork ? 0 : k(narrow ? Solver.One("around_radius", "right across") : Solver.One("outer_radius", "right across"));
            // One that turns hardly more than its joint does would run beside its highway for long: it turns away a little further, and back. One that turns
            // no more than that, or that has no room so, runs beside its highway like a road of its own for as long as it has to.
            Func<string, Track, Track, double, double, double, bool, int, Side, Side, Track> right = (name, from, to, turn, r, len, beside, n, off, on) =>
            {
                if (beside) return plan.Fit(name, from, to, turn, on == Side.On ? new[] { Part.Bend(plan.limits.stubAngle, r1), Part.Straight(len), Part.Rest(r) } : new[] { Part.Rest(r), Part.Straight(len), Part.Bend(plan.limits.stubAngle, r1) }, -r, r, 0.2, out why, off, on, n, true);
                double more = off == on ? 0 : Math.Max(0, Math.Min(Rad(12), Rad(30) + turn)); var parts = new List<Part> { Part.Straight(len), Part.Rest(r), Part.Straight(len) };
                if (more > 0.01) { if (on == Side.On) parts.Insert(1, Part.Bend(-more, r1)); else parts.Insert(2, Part.Bend(-more, r1)); }
                return plan.Fit(name, from, to, turn, parts, -r, r, 0.2, out why, off, on, n, true);
            };
            Track la = null, ra;
            if (fork) { }
            else if (!narrow) la = plan.Fit("left across", inOne, outTwo, bow, new[] { Part.Rest(ra1) }, -ra1, ra1, 0.9, out why, Side.On, Side.On, one, true);
            else
            {
                // Out to the side first, then in one wide bend past the end of the arms and over or under the highway that ends, and in again from the side. The closer the arms, the further out.
                double by = Rad(Math.Max(8, Math.Min(35, 25 + (40 - 180 + bow * 180 / Math.PI) * 0.4))), reach = ra1 * 2.5; la = plan.Fit("left across", inOne, outTwo, bow, new[] { Part.Straight(lead + longer), Part.Bend(-by, r1), Part.Rest(ra1), Part.Bend(-by, r1), Part.Straight(lead + longer) }, -reach, reach, 0.9, out why, Side.Right, Side.Right, one);
            }
            if (la == null && !fork) return why;
            if (outside) { double by = Rad(40), reach = ra2 * 3.5; ra = plan.Fit("right across", inTwo, outOne, -bow, new[] { Part.Straight(lead + longer), Part.Bend(by, r1), Part.Rest(ra2), Part.Bend(by, r1), Part.Straight(lead + longer) }, -reach, reach, 1.1, out why, Side.Right, Side.Right, one); if (ra == null) return why; }
            // A right turn leaves before the road goes on as the other ramp, and joins after that has come in. Where its bend is too short for that, it gets a wider one.
            // By how much is found to a fraction of a metre, so that the ramp follows when another size changes.
            Func<string, Track, Track, double, double, int, Side, Side, Track> around = (name, from, to, turn, r, n, off, on) =>
            {
                string own1 = Solver.One("lead", name); double start = site.given.TryGetValue(own1, out var given) ? given[0] : 0, wide = r, len = start; bool can = off != on && -turn < Rad(60), beside = can && -turn < Rad(24), none = false; string no = null;
                Func<double, Track> with = u =>
                {
                    r = beside ? wide : Math.Round(wide * Math.Pow(1.08, u), 3); len = Math.Round(beside ? 15 * u : start + 12 * u, 3);
                    var x = right(name, from, to, turn, r, len, beside, n, off, on); none = x == null; no = none ? why : Room(plan, from, true) ?? Room(plan, to, false); if (x != null && no != null) Crossings.Drop(plan, x); return no == null ? x : null;
                };
                plan.later = true; Track best = null; double u1 = 0;
                foreach (bool second in beside ? new[] { true } : can ? new[] { false, true } : new[] { false })
                {
                    beside = second;
                    for (u1 = 0; best == null && u1 <= (second ? 40 : 14); u1++) { best = with(u1); if (none && (second || !can)) { plan.later = false; return null; } if (none) break; }
                    if (best != null) break;
                }
                if (best == null) { plan.later = false; why = no; return null; }
                if (--u1 > 0)
                {
                    // Between the last that has no room and the first that has.
                    Crossings.Drop(plan, best); double few = u1 - 1, enough = u1; for (int i = 0; i < 6; i++) { double mid = (few + enough) / 2; var x = with(mid); if (x == null) few = mid; else { enough = mid; Crossings.Drop(plan, x); } }
                    best = with(enough);
                }
                if (r != wide) { plan.ramps[Solver.One("outer_radius", name)] = r; plan.ramps[own1] = len; } plan.later = false; Pull.Apply(plan, best); return best; // with these two the same ramp comes out at once
            };
            if (around("right in", way, outTwo, -tm, rr, two, Side.Right, own) == null || around("right out", inOne, back2, -tl, rs, two, own, Side.Right) == null) return why;
            if (!outside && !fork && around("right across", inTwo, outOne, -bow, ra2, one, Side.Right, Side.Right) == null) return why;
            foreach (var x in new[] { way, inOne, inTwo }) { string no = Room(plan, x, true); if (no != null) return no; plan.Cut(x, x.first, plan.mouths.First(q => q.host == x && q.leaves && q.side == Side.On).station); }
            foreach (var x in new[] { back2, outOne, outTwo }) { string no = Room(plan, x, false); if (no != null) return no; plan.Cut(x, plan.mouths.First(q => q.host == x && !q.leaves && q.side == Side.On).station, x.Last); }
            // The arms are laid only so far out, and the extra lanes need their room there too.
            foreach (var q in plan.mouths) if (q.side != Side.On && (q.leaves ? q.station - q.host.first : q.host.Last - q.station) < plan.Lane(q.leaves) + 40) return $"{q.ramp.name}: reaches too far out, take a smaller size";
            foreach (string w in new[] { "B+ to A+ on", "B+ to A- on", "A+ to B-", "A- to B-", "A+ to A+ on", "A- to A- on" }.Take(fork ? 4 : 6)) plan.ways.Add(w);
            return plan;
        }

        /// <summary>What is left of each highway ends where the last ramp takes it over, after the other one has left, and the same where it begins. Null, or that there is no room for it.</summary>
        private static string Room(Plan plan, Track road, bool leaves)
        {
            var all = plan.mouths.Where(m => m.host == road && m.leaves == leaves).ToList(); var on = all.FirstOrDefault(m => m.side == Side.On); var off = all.FirstOrDefault(m => m.side != Side.On); if (on == null || off == null) return null;
            return (leaves ? on.station - off.station : off.station - on.station) >= 40 ? null : $"{off.ramp.name} and {on.ramp.name} {(leaves ? "leave" : "join")} too close together";
        }
    }
}
