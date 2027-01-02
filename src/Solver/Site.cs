using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>A highway: its middle line with distance 0 at the interchange, and what its two carriageways are like.</summary>
    public sealed class Highway
    {
        public Track middle;
        public int lanes = 3;
        /// <summary>From the middle of one carriageway to the middle of the other.</summary>
        public double gap = 24;
        /// <summary>The same where its legs end, the one it runs to and the one it comes from, or 0 for no change: what should join there may lie wider or closer.</summary>
        public double ahead, behind;
        /// <summary>So far from the crossing its legs stay straight, if there is any way, when they run into a highway that is there. 0: as it suits the bend. See Stumps.Join.</summary>
        public double keepAhead, keepBehind;
        /// <summary>For a new highway whose two directions close into one two-way road at both ends: the lanes that each direction has there, and how far from
        /// its middle those lie. 0: they end as two one-way roads.</summary>
        public int one; public double oneAt;
        /// <summary>The same for the direction that runs against its line, where that has another number of lanes.</summary>
        public int oneBack; public double oneBackAt;
        /// <summary>The lanes there of one of its carriageways, and how far from the middle they lie.</summary>
        internal int OneOf(Track t) => t.name[1] == '-' ? oneBack : one;
        internal double OneAt(Track t) => t.name[1] == '-' ? oneBackAt : oneAt;
        /// <summary>Both directions are one road and stay so, or null for a road for each. Then lanes and gap are those of the two directions on it. See Whole.</summary>
        public Whole whole;
        /// <summary>It is there already and keeps its heights.</summary>
        public bool stays;
        /// <summary>The two carriageways that are there, where they are one road each. The middle line has the heights of only one of them, and on land that falls across them the other one lies up to some metres higher or lower.</summary>
        internal Track[] there;
        private readonly Dictionary<Tuple<double, bool>, double[]> m_Lies = new Dictionary<Tuple<double, bool>, double[]>(); private Track m_LiesOf;
        /// <summary>The heights of a new carriageway that takes the place of one of those: of the nearer one at each place, and beyond its end from there over to those of the middle line.</summary>
        internal double[] Lies(Track t, double off, bool back)
        {
            if (there == null) return t.y.ToArray();
            lock (m_Lies)
            {
                if (m_LiesOf != middle) { m_Lies.Clear(); m_LiesOf = middle; } var key = Tuple.Create(off, back); if (m_Lies.TryGetValue(key, out var known) && known.Length == t.Count) return known.ToArray();
                int n = t.Count; var y = t.y.ToArray(); var by = new double[n]; var on = new bool[n]; Track near = null; double least = 1e9;
                foreach (var x in there) { double d = 0; for (int k = 1; k < 4; k++) { V p = t.p[n * k / 4]; d += Math.Min(200, (x.At(x.Nearest(p), out _) - p).Length); } if (d < least) { least = d; near = x; } }
                for (int i = 0; i < n; i++) { double s = near.Nearest(t.p[i]); if (s <= near.first + 0.01 || s >= near.Last - 0.01 || (near.At(s, out _) - t.p[i]).Length > kFar) continue; by[i] = near.Height(s) - y[i]; on[i] = true; }
                for (int i = 0, last = -1; i < n; i++) { if (on[i]) last = i; else if (last >= 0) by[i] = by[last] * Math.Max(0, 1 - (i - last) * t.step / kFade); }
                for (int i = n - 1, next = -1; i >= 0; i--) { if (on[i]) next = i; else if (next >= 0) { double b = by[next] * Math.Max(0, 1 - (next - i) * t.step / kFade); if (Math.Abs(b) > Math.Abs(by[i])) by[i] = b; } }
                for (int i = 0; i < n; i++) y[i] += by[i];
                // Where what is new goes on into another highway each direction ends exactly as high as its road there.
                foreach (var s in stumps)
                {
                    int end = (t.p[n - 1] - s.at).Length < (t.p[0] - s.at).Length ? 1 : -1, last = t.Index(t.Nearest(end > 0 ? s.right : s.left)); double lacks = (end > 0 ? s.rightY : s.leftY) - y[last];
                    for (int i = 0; i < n; i++) y[i] += lacks * Math.Max(0, Math.Min(1, 1 - (last - i) * end * t.step / kMeets));
                }
                m_Lies[key] = y; return y.ToArray();
            }
        }
        /// <summary>So far beside the old carriageway a new one may lie and still take its heights, and over so many metres beyond its end they fade out.</summary>
        private const double kFar = 40, kFade = 100, kMeets = 60;
        /// <summary>And it ends loosely, so that what is new may go on from there: then its two directions end side by side.</summary>
        public bool loose;
        /// <summary>Highways that are there and that its legs run into, at most one for each leg. See Stumps.</summary>
        public readonly List<Stump> stumps = new List<Stump>();
        public static Highway Bent(string name, V at, double heading, double radius = 0, double half = 1500, int lanes = 3, double gap = 24, double? behind = null) => new Highway { middle = Track.Arc(name, at, heading, behind ?? radius, radius, half, 5), lanes = lanes, gap = gap };
    }

    /// <summary>One thing that can be set: a number, or a range to look in. Metres, degrees or counts, as people say them.</summary>
    public sealed class Knob
    {
        public string name, about;
        public double from, to, usual;
        /// <summary>Only whole numbers: a choice, not a size.</summary>
        public bool whole;
        /// <summary>The bend of a turn at a junction: the least radius of ramps is not for it.</summary>
        public bool street;
        /// <summary>Nothing lies beyond its range, like more than 100 percent.</summary>
        public bool hard;
        /// <summary>Which of its shapes the search came to. A plan says it, and given back it is tried first, so that nothing jumps while the player changes something else. Not for the panel.</summary>
        public bool silent;
        /// <summary>Its usual value is what the type is known for: the search keeps it, and only what was asked for changes it.</summary>
        public bool preset;
        /// <summary>With a wish for the size of the whole interchange, or for the order of its roads, the search looks through all of its range: from least on, past high, and also when it is a preset. Other shapes can get smaller or have more room.</summary>
        public bool gives;
        /// <summary>The smallest value that may be asked for, where the search itself does not go that low.</summary>
        public double least;
        /// <summary>The search itself does not go higher than this, or 0. Up to the end of the range may be asked for.</summary>
        public double high;
        /// <summary>For a space beside loops: how many metres of it a loop takes that gets a metre larger in its bend. See Choice.Keeps.</summary>
        public double loops;
        /// <summary>Whether a larger value makes the interchange larger, rather than turning or choosing something.</summary>
        public bool Grows => !whole && !about.StartsWith("degrees", StringComparison.Ordinal) && !about.StartsWith("percent", StringComparison.Ordinal);
        /// <summary>The smallest value where bends may be unrealistically tight (see Site.Tighter). The checks still hold, so most plans stop before that.</summary>
        public double Tightest => !Grows || hard ? least : Math.Min(least, name.EndsWith("_radius", StringComparison.Ordinal) ? street || name == "ring_radius" && least < 40 ? least : name == "ring_radius" ? 40 : Limits.kTightest : Math.Round(least / 2));
        public Knob(string name, double from, double usual, double to, string about) { this.name = name; this.from = from; this.usual = usual; this.to = to; this.about = about; least = from; }
    }

    /// <summary>
    /// One of the legs of a star, where any number of highways and roads meet in one place. Its line runs outward from the middle, with distance 0 there. A road has both
    /// directions on it, a highway has a carriageway for each.
    /// </summary>
    public sealed class Spoke
    {
        public Highway highway;
        public Track road; public double roadWidth = 16;
        /// <summary>1: it is one half of the first highway, which runs through (Site.a). 2: of the second one. 0: it ends in the middle.</summary>
        public int half;
        /// <summary>The direction in which it leaves the middle.</summary>
        public double Heading { get { var t = highway?.middle ?? road; var v = t.At(Math.Min(300, t.Last), out _) - t.At(0, out _); return Math.Atan2(v.z, v.x); } }
        /// <summary>A leg in a direction, as a new highway or, with a width, as a new road. number: from 0 on, each its own.</summary>
        public static Spoke New(int number, double heading, int half = 0, double road = 0, int lanes = 3, double gap = 24, double length = 1500)
        {
            var t = Track.Through(Name(number, road > 0), road > 0 ? Kind.Road : Kind.Main, new[] { new V(), V.Along(heading) * length }); return road > 0 ? new Spoke { road = t, roadWidth = road, half = half } : new Spoke { highway = new Highway { middle = t, lanes = lanes, gap = gap }, half = half };
        }
        /// <summary>What its roads are called: highways by a letter, because A and B are those that run through.</summary>
        public static string Name(int number, bool road) => road ? "road " + (number + 1) : ((char)('C' + number)).ToString();
        /// <summary>Both halves of a highway that runs through, as two legs. number: of the first, the other one gets the next. half: 1 for Site.a, 2 for Site.b.</summary>
        public static Spoke[] Of(Highway h, int half, int number)
        {
            var on = h.middle.Part(0, h.middle.Last); var back = Ends.Turned(h.middle.Part(h.middle.first, 0)); on.first = back.first = 0; on.name = Name(number, false); back.name = Name(number + 1, false);
            return new[] { on, back }.Select(t => new Spoke { highway = new Highway { middle = t, lanes = h.lanes, gap = h.gap, stays = h.stays, whole = h.whole }, half = half }).ToArray();
        }
        internal Spoke Mirrored() => new Spoke { highway = highway == null ? null : Site.Mirrored(highway), road = road?.Mirrored(), roadWidth = roadWidth, half = half };
    }

    /// <summary>The place, and everything that was asked for.</summary>
    public sealed class Site
    {
        public Highway a, b;
        /// <summary>The road that crosses or ends at the highway, for the types with a normal road.</summary>
        public Track road;
        public double roadWidth = 16;
        /// <summary>Open ends of normal roads that are there and that the new road runs into, at most one on each side. See Stumps.</summary>
        public readonly List<Stump> roadEnds = new List<Stump>();
        /// <summary>All legs of a star, for the types that take any number of them. Those that run through are here too, as halves of a and b.</summary>
        public readonly List<Spoke> spokes = new List<Spoke>();
        public bool Star => spokes.Count > 0;
        /// <summary>The angles between each leg of a star and the next one to the left, with the legs in that order.</summary>
        internal double[] Between(out Spoke[] legs)
        {
            var l = legs = spokes.OrderBy(s => (s.Heading + 2 * Math.PI) % (2 * Math.PI)).ToArray(); int n = l.Length;
            return Enumerable.Range(0, n).Select(i => ((l[(i + 1) % n].Heading - l[i].Heading) % (2 * Math.PI) + 2 * Math.PI) % (2 * Math.PI)).ToArray();
        }
        public Limits limits = new Limits();
        public Func<V, double> land;
        /// <summary>The land as it really is, or null when it is the same. See Raise.</summary>
        public Func<V, double> real;

        /// <summary>
        /// Raises or lowers the whole interchange by Limits.raise. It is worked out for land that lies so much higher or lower, so it keeps its shape, and its road ends go along. Only what the game
        /// makes of each road depends on the real land: Plan.real. Call it once land and limits are there. to: that other land, where it is not simply so much higher everywhere.
        /// </summary>
        public void Raise(Func<V, double> to = null)
        {
            if (limits.raise == 0 || real != null) return; var was = land; double by = limits.raise; real = was ?? (v => 0); land = to ?? (v => real(v) + by); graded = null;
            limits.layers = Layers.With((int)limits.layers, by);
        }
        /// <summary>The land as roads would like it, or null for as it is. See Grade.</summary>
        public Func<V, double> graded;
        /// <summary>Where single legs end that were bent by themselves. The middle lines lead there already.</summary>
        public List<Goal> goals = new List<Goal>();
        /// <summary>Where the roads that are there end with nothing behind them.</summary>
        public List<OldEnd> oldEnds = new List<OldEnd>();
        /// <summary>The ends that bend by themselves, of streets that a type adds. See Sides.</summary>
        public List<SideEnd> sides = new List<SideEnd>();
        /// <summary>The legs that are bent with everything beside them. The recipes don't see that: see Warp.</summary>
        public List<Bent> bends = new List<Bent>();
        /// <summary>For the bent arms of a Y: how many degrees lie between the two. 180 where the first highway runs through.</summary>
        public double arms = 180;
        /// <summary>It is enough to know that nothing fits, without the whole reason: a try that can't fit ends as soon as that is seen. The answers are the same.</summary>
        public bool hurry;
        /// <summary>Where sizes stay near a value, first each alone goes further and further from it, and the first shape that fits is enough. Nothing else is tried.</summary>
        public bool firstFit;
        /// <summary>A shape that stands above the land as a whole counts as a poor one, and the search goes on for another. See Levels.Aloft and Planner.Down.</summary>
        public bool onGround;
        /// <summary>At once with the slopes that are otherwise only taken when nothing fits with the usual ones: with those one road can lie on the land, or the shape that is changed has them.</summary>
        public bool steep;
        /// <summary>At once with the steepest street: the shape that is changed has it.</summary>
        public bool steepStreet;
        /// <summary>
        /// The new roads of a type with a street begin on the land: see Plan.street. So it is where nothing is there yet. Beside a highway that is there only where nothing else fits, and for a shape that has it already: it also shut out shapes that leave that highway
        /// where it is, and at 9 of 129 places on R's map it went up by 1.5 to 2.9 m instead (30 December 2026).
        /// </summary>
        public bool onLand;
        /// <summary>Only plans where the highway that is there keeps its line count: see Plan.pinned. What would raise it is refused at once, so the search goes through all lengths of ramps quickly.</summary>
        public bool holds;
        /// <summary>The shape that is shown doesn't fit itself, or its right turns differ already because nothing else had room. Then each may take its own kind of shape where nothing alike fits, see loose.</summary>
        public bool anyTurns;
        /// <summary>The change begins at a shape that fits and whose right turns are all of one kind. Then all of them stay of one kind, also where earlier pulls left them at different distances.</summary>
        public bool alike;
        /// <summary>No shape is shown that this one follows on.</summary>
        public bool anew;
        /// <summary>Nothing fits with right turns that are alike: now each may take its own kind of shape, and one beside a sweep may fold in wherever that has room.</summary>
        internal bool loose;
        /// <summary>A size that gave way stays where it fitted, and no time goes into bringing it nearer to its value.</summary>
        public bool asFound;
        /// <summary>The sizes of the shape that is shown, where all may change and only the best counts. The search begins there, so fewer tries are enough once one fits.</summary>
        public Dictionary<string, double> beginAt;
        /// <summary>By its name the shape of each right turn of the interchange that is shown, as Plan.turns has them: they stay so and move nothing else (see RightTurns). moving: that one is being changed right now.</summary>
        public Dictionary<string, double[]> turns;
        /// <summary>The same for those that once had to go elsewhere: the shapes that they had before. They go back there once there is room again, or an interchange that grows and shrinks would keep its long ways around.</summary>
        public Dictionary<string, double[]> homes;
        public bool moving;
        /// <summary>So many metres a right turn may go to where it has room while it is shaped, see RightTurns.</summary>
        public double aside = RightTurns.kFar;
        /// <summary>Of those turns the ones that keep exactly their shape and place. Where one of them has no room there, nothing fits.</summary>
        public HashSet<string> still;
        public bool Still(string ramp) => still != null && still.Contains(ramp);
        /// <summary>Railways and roads that pass through without joining. They keep their place and height.</summary>
        public readonly List<Track> through = new List<Track>();
        /// <summary>For a Spiral: the roads that are there and that it may not pass over, see Spiral.Under. It is laid as if they weren't there, so the red one has the shape of the good one beside them.</summary>
        public readonly List<Track> under = new List<Track>();
        /// <summary>Cables, pipes and tunnels in the ground, each as high as its top. Only read where a street may pass under the highway that is there: see Limits.cut.</summary>
        public readonly List<Track> buried = new List<Track>();
        /// <summary>An outline that ramps should stay inside, and whether they must.</summary>
        public V[] inside;
        public bool mustStayInside;
        /// <summary>Plan.swapped of a plan whose crossings are to be passed in the same order again, or null: then the search is free to choose.</summary>
        public IReadOnlyList<string> swapped;
        /// <summary>The ramps with a level, by name as in Solver.One, that come first where two levels contradict each other. Null: then such a plan is refused. See Stack.Set.</summary>
        public IReadOnlyList<string> levelOrder;
        /// <summary>Values that were given: name to a value, or to a range, or to a range with the value in its middle that the search stays as near to as it can.</summary>
        public Dictionary<string, double[]> given { get; private set; } = new Dictionary<string, double[]>();
        public int tries = 160, seed = 1;
        public double flow = 1, size = 1, height = 1;

        /// <summary>From the first highway's direction to the right, to the second one's: 90 crosses it squarely.</summary>
        public double Angle { get { if (Star || b == null && road == null) return Math.PI / 2; a.middle.At(0, out double x); double y; if (b != null) b.middle.At(0, out y); else road.At(0, out y); return ((x - y) % (2 * Math.PI) + 2 * Math.PI) % (2 * Math.PI); } }

        /// <summary>One of the slopes was given: then no plan with steeper ones takes its place.</summary>
        internal bool slopesGiven;

        /// <summary>The same place with slopes that are only taken when nothing fits with the usual ones, or null when slopes were asked for, also the usual ones.</summary>
        public Site Steeper()
        {
            var usual = new Limits(); if (slopesGiven || limits.rampSlope != usual.rampSlope || limits.highwaySlope != usual.highwaySlope) return null;
            var r = (Site)MemberwiseClone(); r.limits = limits.Copy(); r.limits.rampSlope = 0.09; r.limits.highwaySlope = 0.06; r.limits.junctionSlope = Math.Max(limits.junctionSlope, 0.08); r.limits.roadSlope = Math.Max(limits.roadSlope, limits.streetSlope); r.graded = null; return r;
        }

        /// <summary>The same place with the steepest street that is allowed, and all else as usual. Null when a slope was given, or it is so already.</summary>
        internal Site Steeply()
        {
            if (slopesGiven || limits.roadSlope >= limits.streetSlope) return null; var r = (Site)MemberwiseClone(); r.limits = limits.Copy(); r.limits.roadSlope = limits.streetSlope; return r;
        }

        /// <summary>Bends and lanes may get smaller than on real roads, where the usual ones don't fit or are larger than was asked for.</summary>
        public bool tight;
        /// <summary>Without a look at real roads first.</summary>
        public bool atOnce;
        /// <summary>This is the place in that second search.</summary>
        internal bool tighter;
        /// <summary>The general settings that were given, by name: they stay as they are when others give way.</summary>
        internal HashSet<string> set = new HashSet<string>();

        /// <summary>How large the whole should be, in metres, or 0.</summary>
        internal double Wanted => given.TryGetValue(Settings.kSize, out var v) ? v[0] : 0;
        /// <summary>Whether a plan is small enough for that, or nearly.</summary>
        internal bool Reaches(Plan p) => p != null && (Wanted <= 0 || p.across <= Wanted * 1.05);

        /// <summary>The same place with the smallest bends, joints and lanes that the game takes, and steeper slopes. What was asked for stays. Null when that is not allowed, or is so already.</summary>
        public Site Tighter()
        {
            if (!tight || tighter) return null; var r = Copy(); r.tighter = true; r.graded = null; var l = r.limits; Func<string, double, double, double> small = (name, now, to) => set.Contains(name) ? now : Math.Min(now, to);
            l.ramp = small("least_ramp_radius", l.ramp, Limits.kTightest); l.loop = small("least_loop_radius", l.loop, Limits.kTightest); l.extra = small("extra_lane", l.extra, 80); l.entry = small("entry_lane", l.entry, 80); l.stub = small("joint_length", l.stub, 20);
            if (!slopesGiven) { l.rampSlope = Math.Max(l.rampSlope, 0.09); l.highwaySlope = Math.Max(l.highwaySlope, 0.06); l.junctionSlope = Math.Max(l.junctionSlope, 0.08); l.roadSlope = Math.Max(l.roadSlope, l.streetSlope); }
            return r;
        }

        /// <summary>The interchange as its mirror image on the same roads: its ramps, their levels and its road ends change sides, and all traffic goes the other way, so that it keeps to its side
        /// of the road. Across the first highway, so what lies before the crossing comes to lie behind it. Every name stays with its ramp, so "off A+" leads onto the highway then.</summary>
        public bool flipped;
        /// <summary>This is the place in that mirror, for the recipes.</summary>
        internal bool turned;
        /// <summary>The first highway is driven the other way here than in the finished plan. Where it gets narrower for good, it has to do so at its other end.</summary>
        internal bool driven;

        /// <summary>Plans that break rules are taken too: see Nearest.</summary>
        public bool lenient;
        /// <summary>Only for lenient ones: nobody waits for the answer any more, so a try that takes long may end with nothing.</summary>
        internal Func<bool> dropped;
        internal Site Copy() { var r = (Site)MemberwiseClone(); r.limits = limits.Copy(); return r; }

        /// <summary>The same place with one more setting, or with another value for it. Null when it cannot have that value.</summary>
        public Site With(string name, double value)
        {
            var r = (Site)MemberwiseClone(); r.limits = limits.Copy(); r.given = new Dictionary<string, double[]>(given); r.set = new HashSet<string>(set); if (Settings.Set(r, name, new[] { value }) != null) return null;
            if (r.limits.rampSlope != limits.rampSlope || r.limits.highwaySlope != limits.highwaySlope) r.graded = null; return r;
        }

        /// <summary>The same place with a road for each direction of its highways in the interchange, for types that can't be built on one two-way road, or null when all are like that.</summary>
        public Site Parted()
        {
            if (a?.whole == null && b?.whole == null) return null; var r = Copy(); r.a = a?.whole == null ? a : a.whole.Parted(a); r.b = b?.whole == null ? b : b.whole.Parted(b);
            // An avenue under the new street of a Single point parts to let the pillars stand between its directions. In a city its next junction is near, and with the lanes and bends of a highway there was no room even with 350 m on each side.
            if (a?.whole != null && a.whole.street && a.stays && given.TryGetValue("road_over", out var over) && over[0] > 0.5)
            {
                var l = r.limits; l.avenue = true; if (!set.Contains("extra_lane")) l.extra = Math.Min(l.extra, 40); if (!set.Contains("entry_lane")) l.entry = Math.Min(l.entry, 40); if (!set.Contains("leg_radius")) l.legBend = Math.Min(l.legBend, 200);
            }
            if (new[] { r.a, r.b }.Any(h => h != null && !h.stays && h.one > 0)) r.limits.legToGround = 1; return r; // the two close into one road at their ends, so at one height
        }

        /// <summary>The leg that lies in a direction from the crossing ends with another gap. Gives its highway, or null when none goes there.</summary>
        public Highway Leg(double heading, double gap)
        {
            Highway best = null; bool on = false; double near = 0.7; // 45 degrees
            foreach (var h in new[] { a, b }) foreach (int way in new[] { 1, -1 })
            {
                if (h == null || h == b && way > 0 && ends) continue;
                int goes = way; var side = h == a && arms < 180 ? Ends.OneSide(this, way, out goes) : h.middle; var v = side.At(goes * 400, out _) - side.At(0, out _); double c = v.Dot(V.Along(heading)) / v.Length; if (c > near) { near = c; best = h; on = way > 0; }
            }
            if (best == null) return null;
            if (on) best.ahead = gap; else best.behind = gap; return best;
        }
        /// <summary>The second highway comes from behind and ends at the first.</summary>
        public bool ends;

        /// <summary>
        /// Whether the right lane of a highway ends as an exit. Two lanes are left at least. Not where the highway ends here itself or closes into one road for both directions, and not
        /// where a highway that is there would go on with a lane less, because it has no entry behind the exit.
        /// </summary>
        private bool Drops(Highway h, string type) => ((int)limits.laneDrop & (h.middle.name == "A" ? 1 : 2)) != 0 && h.lanes > 2 && h.one == 0 && !(ends && h.middle.name != "A") && !h.stumps.Any(s => s.One) && !(type == "Half diamond" && (h.stays || h.stumps.Count > 0));

        /// <summary>The two carriageways of a highway, each in the direction of its traffic.</summary>
        public Track[] Carriageways(Highway h, Plan plan, double rank)
        {
            if (h.whole != null) return h.whole.Lay(h, plan, rank);
            // Without its right lane a carriageway lies half a lane nearer to the other one. Where it has that lane, before the exit and behind the entry, it is as it was asked for.
            bool less = Drops(h, plan.type); int lanes = h.lanes - (less ? 1 : 0); double off = h.gap / 2 - (less ? limits.lane / 2 : 0); string name = h.middle.name;
            if (less) { bool away = driven && h.middle.name == "A", back = limits.laneBack > 0 || h.stays || h.stumps.Count > 0; plan.outer[name + "+"] = back ? 3 : away ? 2 : 1; plan.outer[name + "-"] = back ? 3 : away ? 1 : 2; }
            var r = new[] { h.middle.Beside(name + "+", off, false), h.middle.Beside(name + "-", -off, true) };
            foreach (var t in r) { t.kind = Kind.Main; t.lanes = lanes; t.width = limits.Width(lanes); if (h.stays && t.y != null) { t.y = h.Lies(t, off, t == r[1]); t.floor = t.y.ToArray(); } else t.y = null; plan.Add(t, rank); }
            return r;
        }

        /// <summary>The same place in a mirror: how a place with traffic on the left looks to the solver, which knows only the right.</summary>
        public Site Mirrored()
        {
            var r = new Site { a = Mirrored(a), b = Mirrored(b), road = road?.Mirrored(), roadWidth = roadWidth, limits = limits, mustStayInside = mustStayInside, ends = ends, tries = tries, seed = seed, flow = flow, size = size, height = height, slopesGiven = slopesGiven, tight = tight, atOnce = atOnce, tighter = tighter, set = set,
                hurry = hurry, firstFit = firstFit, onGround = onGround, steep = steep, steepStreet = steepStreet, onLand = onLand, holds = holds, anyTurns = anyTurns, alike = alike, anew = anew, loose = loose, asFound = asFound, beginAt = beginAt, turns = turns, homes = homes, moving = moving, aside = aside, still = still };
            if (land != null) { var l = land; r.land = v => l(new V(-v.x, v.z)); } if (real != null) { var l = real; r.real = v => l(new V(-v.x, v.z)); }
            foreach (var t in through) r.through.Add(t.Mirrored()); foreach (var t in buried) r.buried.Add(t.Mirrored());
            r.swapped = swapped; r.levelOrder = levelOrder; r.flipped = flipped;
            foreach (var g in given) r.given[g.Key] = g.Value;
            foreach (var s in spokes) r.spokes.Add(s.Mirrored());
            foreach (var s in roadEnds) r.roadEnds.Add(s.Mirrored()); r.goals.AddRange(goals.Select(x => x.Mirrored())); r.oldEnds.AddRange(oldEnds.Select(x => x.Mirrored())); r.bends.AddRange(bends.Select(x => x.Mirrored())); r.sides.AddRange(sides.Select(x => x.Mirrored())); r.arms = arms;
            r.inside = inside?.Select(v => new V(-v.x, v.z)).ToArray();
            return r;
        }
        /// <summary>The same place as the recipes see it when the interchange is flipped: in a mirror, with the first highway driven the other way.</summary>
        internal Site Turned()
        {
            var r = Mirrored(); r.flipped = false; r.turned = !turned; r.driven = !driven; r.lenient = lenient; r.a = Turned(a); r.b = Swapped(r.b); if (graded != null) { var g = graded; r.graded = v => g(new V(-v.x, v.z)); }
            foreach (var x in given) r.given[x.Key] = x.Value.Select(v => Pull.Turned(x.Key, v)).ToArray(); return r;
        }
        /// <summary>The second highway keeps its line in the mirror, so there its two directions stand for each other.</summary>
        private static Highway Swapped(Highway h)
        {
            if (h == null) return null; int n = h.one; double at = h.oneAt; h.one = h.oneBack; h.oneAt = h.oneBackAt; h.oneBack = n; h.oneBackAt = at; h.whole = h.whole?.Turned(); return h;
        }
        internal static Highway Turned(Highway h)
        {
            if (h == null) return null; var r = Mirrored(h); r.middle = h.middle.Flipped(h.middle.name); r.ahead = h.behind; r.behind = h.ahead; return r;
        }
        internal static Highway Mirrored(Highway h)
        {
            if (h == null) return null; var r = new Highway { middle = h.middle.Mirrored(), lanes = h.lanes, gap = h.gap, ahead = h.ahead, behind = h.behind, one = h.one, oneAt = h.oneAt, oneBack = h.oneBack, oneBackAt = h.oneBackAt, stays = h.stays, loose = h.loose, whole = h.whole, there = h.there?.Select(t => t.Mirrored()).ToArray() };
            foreach (var s in h.stumps) r.stumps.Add(s.Mirrored()); return r;
        }

        public Plan Begin(string type)
        {
            var p = new Plan(limits) { type = type, street = onLand && Solver.Grounded(Solver.Find(type)), moving = moving, land = land, real = real, graded = graded, turned = turned, tightest = tighter ? limits : Tighter()?.limits }; p.goals.AddRange(goals); p.oldEnds.AddRange(oldEnds); p.buried = buried;
            foreach (var t in through) { var c = t.Part(t.first, t.Last); c.kind = Kind.Fixed; p.tracks.Add(c); }
            foreach (var g in given) if (g.Key.StartsWith(Lookout.kSet + "@", StringComparison.Ordinal)) p.looks[g.Key.Substring(Lookout.kSet.Length + 1)] = g.Value[0]; else if (g.Key.StartsWith(Settings.kStub + "@", StringComparison.Ordinal)) p.stubs[g.Key.Substring(Settings.kStub.Length + 1)] = g.Value[0]; else if (g.Key.StartsWith(EndHeight.kSet + "@", StringComparison.Ordinal)) p.heights[g.Key.Substring(EndHeight.kSet.Length + 1)] = g.Value[0];
            foreach (var g in given) if (g.Key.StartsWith(Stack.kLevel + "@", StringComparison.Ordinal)) p.stack[g.Key.Substring(Stack.kLevel.Length + 1)] = (int)g.Value[0];
            p.levelOrder = levelOrder;
            foreach (var g in given)
            {
                bool aside = g.Key.StartsWith(Pull.kMoveAside + "@", StringComparison.Ordinal); if (!aside && !g.Key.StartsWith(Pull.kMoveAhead + "@", StringComparison.Ordinal)) continue;
                string ramp = g.Key.Substring(g.Key.IndexOf('@') + 1); p.moves.TryGetValue(ramp, out V by); p.moves[ramp] = by + (aside ? new V(g.Value[0], 0) : new V(0, g.Value[0]));
            }
            foreach (var g in given) if (g.Key.StartsWith(Pull.kAside + "@", StringComparison.Ordinal)) { string ramp = g.Key.Substring(Pull.kAside.Length + 1); p.pulls[ramp] = new KeyValuePair<double, double>(given.TryGetValue(Pull.kAt + "@" + ramp, out var at) ? at[0] : 0.5, g.Value[0]); }
            return p;
        }
    }

    /// <summary>A way to build an interchange: what it is called, what can be set, and how its roads run for given values.</summary>
    public sealed class Recipe
    {
        public string name, about;
        /// <summary>cross: two highways. end: the second highway ends at the first. road: a normal road crosses. star: three legs or more, for the types with spokes.</summary>
        public string joins;
        public double least = 60, most = 120;
        /// <summary>The same where the first highway runs through, for a type that lays it as two arms otherwise. Null: no other.</summary>
        public double[] through;
        /// <summary>The least and the most angle at a place.</summary>
        internal double[] Angles(Site s)
        {
            bool runs = through != null && s.a != null && (s.a.stays || s.a.stumps.Count > 0 || s.given.TryGetValue(Ends.kArms, out var arms) && arms[0] >= Ends.kThrough); return runs ? through : new[] { least, most };
        }
        public Knob[] knobs = new Knob[0];
        /// <summary>Whether it takes a star as well: from three legs on up to so many. 0: it does not.</summary>
        public int spokes;
        /// <summary>How the size of the ring follows from the angle between two legs, for a type whose sides get shorter with every leg.</summary>
        internal bool grows;
        /// <summary>The same type with the sizes that suit legs so many degrees apart. Its own are for a right angle.</summary>
        public Recipe At(double between)
        {
            if (!grows || Math.Abs(between - 90) < 1) return this; double k = 1 / Math.Tan(Math.Max(30, Math.Min(150, between)) * Math.PI / 360); var r = (Recipe)MemberwiseClone();
            r.knobs = knobs.Select(x => x.name != "ring_size" ? x : new Knob(x.name, Math.Round(x.from * k), Math.Round(x.usual * k), Math.Round(x.to * k), x.about) { least = Math.Round(x.least * k) }).ToArray(); return r;
        }
        public Func<Site, Func<string, double>, Built> build;
        /// <summary>For a type that lays the first highway in a way of its own: the directions of its two sides from the crossing. Null: they lie as the place says. See Leg.</summary>
        internal Func<Site, Func<string, double>, V[]> arms;
        /// <summary>Directions it leaves out on purpose.</summary>
        public int missing;
        public bool weaves;
        /// <summary>Its ramps end in junctions or rings that lie squarely on the street. So a street that is bent (see Warp) is so before the interchange is laid beside it: bent afterwards, they would get out of shape.</summary>
        public bool squarely;
        /// <summary>Whether a size is about roads that this type does not have now. now: the value of another setting.</summary>
        public bool Idle(string knob, Func<string, double> now)
        {
            Func<string, bool> none = name => knobs.Any(k => k.name == name) && now(name) < 1;
            if (knob.StartsWith(Spiral.kPhase, StringComparison.Ordinal)) return int.Parse(knob.Substring(Spiral.kPhase.Length)) > now(Spiral.kLegs);
            if (knob == "hook_radius" && knobs.Any(k => k.name == Frontage.kRamps)) return now(Frontage.kRamps) < 2.5;
            if (name == Ends.kFork && (knob == "lead" || knob == "swing") && now(Ends.kArms) < Ends.kThrough) return now(Ends.kArms) >= Ends.kNarrow || knob == "lead" && now("swing") < 2; // there only the turn back has such straights
            return knob == Collector.Lanes.name || knob == Collector.Gap.name || knob == Collector.Lead.name ? none(Collector.kRoads) : knob == "ring_radius" && none(Roads.kRings);
        }
        /// <summary>It lays the first highway in a way of its own, or repeats another type with other sizes: only tried when it is asked for by name.</summary>
        public bool named;
        /// <summary>The orders of its through roads that it can have: see Layers.</summary>
        public int[] layers = { 1, 2, 3, 4, 5, 6, 7, 8 };
        /// <summary>Its crossings on one level cannot be cut into roads yet, so it is only drawn.</summary>
        public bool drawn;
    }

    /// <summary>A plan, or why there is none.</summary>
    public struct Built
    {
        public Plan plan; public string why;
        public static implicit operator Built(Plan p) => new Built { plan = p };
        public static implicit operator Built(string why) => new Built { why = why };
    }
}
