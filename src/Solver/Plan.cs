using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>A place where tracks are one surface: they share a node, or lie side by side until they are apart.</summary>
    public sealed class Joint
    {
        public string[] names;
        public V at;
        public double reach = 30;
        /// <summary>One junction for several ramps: they end beside the middle of the road, each on its own side, and not in it.</summary>
        public bool beside;
        public bool Has(Track a, Track b) => Array.IndexOf(names, a.name) >= 0 && Array.IndexOf(names, b.name) >= 0;
        internal Joint Flipped() => new Joint { at = new V(-at.x, at.z), reach = reach, beside = beside, names = names.ToArray() };
    }

    /// <summary>Which side of a road a ramp leaves or joins on. On: the road ends there and the ramp is its continuation.</summary>
    public enum Side { Right, Left, On }

    /// <summary>Where a ramp leaves (or joins) another road: that road has extra lanes before (or after) it.</summary>
    public sealed class Mouth
    {
        /// <summary>The same in the mirror of the plan, where all tracks run the other way.</summary>
        internal Mouth Flipped(Track ramp, Track host) => new Mouth { ramp = ramp, host = host, station = -station, leaves = !leaves, side = side, lanes = lanes };
        public Track ramp, host;
        public double station;
        public bool leaves;
        public Side side;
        /// <summary>Lanes of the ramp there: two when another ramp shares it.</summary>
        public int lanes = 1;
        /// <summary>One lane goes on past the extra lane, to where the highway begins or ends: it is a lane of the highway that leads off at this exit, or begins at this entry. See Plan.outer.</summary>
        public bool runs;
        /// <summary>Length of the extra lane, or below 0 for the usual one.</summary>
        public double extra = -1;
        /// <summary>For an entry with an exit soon after it, and for that exit: the other one. One extra lane runs from the first to the second.</summary>
        public Mouth mate;
        /// <summary>The road has both directions, and the ramp belongs to the traffic that runs against its line.</summary>
        public bool against;
        /// <summary>To which side of the joint the ramp lies, along the line of the road: 1 is on.</summary>
        internal int Way => leaves != against ? 1 : -1;
    }

    [Flags] public enum Turning { None = 0, Left = 1, Right = 2, Straight = 4 }

    /// <summary>A turn that traffic of a road may not make where it arrives at a junction. heading: only traffic that drives about that way, for a two-way road.</summary>
    public sealed class Ban { public string track; public V at; public Turning turns; public double? heading; }

    /// <summary>One interchange while it is being worked out: its roads, where they join, and in the end their heights.</summary>
    public sealed class Plan
    {
        public string type;
        public readonly List<Track> tracks = new List<Track>();
        public readonly List<Joint> joints = new List<Joint>();
        public readonly List<Mouth> mouths = new List<Mouth>();
        public readonly HashSet<string> locked = new HashSet<string>();
        public List<Meeting> meetings = new List<Meeting>();
        public readonly Dictionary<string, Func<Track, int, double>> ranks = new Dictionary<string, Func<Track, int, double>>();
        /// <summary>Which directions it connects: from, to.</summary>
        public readonly List<string> ways = new List<string>();
        public Limits limits;
        /// <summary>Height of the land, or null for flat land at 0.</summary>
        public Func<V, double> land;
        /// <summary>The land as it really is, where the whole interchange is raised or lowered (Limits.raise): land is so much higher or lower then, and all heights are worked out from that. Null when it is the same.</summary>
        public Func<V, double> real;
        /// <summary>The land as it is shaped for these roads: they lie on it, and only cut so deep into the real one as the limits allow.</summary>
        public Func<V, double> graded;
        /// <summary>The crossings where the road that is usually the lower one passes over the other, as upper/lower, with #2 for the second time that the same two meet.</summary>
        public readonly List<string> swapped = new List<string>();
        /// <summary>The same as it was asked for, or null. Where nothing fits that way, the order is chosen anew.</summary>
        public IReadOnlyList<string> order;
        /// <summary>Its ranks follow the order of the through roads that was asked for. The heights are worked out more than once, and a second time would turn them back.</summary>
        internal bool ordered;
        public double highest = 40, score;
        /// <summary>How many posts of pillars would stand on a road below, which the game refuses.</summary>
        public int onRoads;
        public readonly Dictionary<string, double> used = new Dictionary<string, double>();
        /// <summary>Sizes of one ramp alone as they came out, by names of Solver.One: how far out an outer ramp runs, and a reach that had to be longer than its setting.</summary>
        public readonly Dictionary<string, double> ramps = new Dictionary<string, double>();
        /// <summary>Settings that are not as they were asked for, because the roads that are there lie otherwise.</summary>
        public readonly Dictionary<string, double> lies = new Dictionary<string, double>();

        /// <summary>It was bent, see Warp, and another way to do that could help.</summary>
        internal bool warped;
        /// <summary>One of its legs is bent, so it is no longer even: its ends only go along with what needs the road, whatever is changed.</summary>
        internal bool legsBend;
        /// <summary>The same, or a leg was led to a place by itself: then two new roads can cross far out as well, where neither is built.</summary>
        private bool Astray => legsBend || goals.Count > 0;
        /// <summary>The tightest bend that each highway and street had before the legs were bent.</summary>
        internal readonly Dictionary<string, double> unbent = new Dictionary<string, double>();
        /// <summary>How often two directions of highways crossed before the legs were bent: see Warp.Over.</summary>
        internal readonly Dictionary<string, int> over = new Dictionary<string, int>();
        /// <summary>Which way a leg that bends takes its ramps along, see Warp.kWays.</summary>
        internal int bends;
        /// <summary>A pull is going on.</summary>
        internal bool moving;
        /// <summary>The levels of single ramps that were asked for, and how high those then lie at least. See Stack.</summary>
        internal readonly Dictionary<string, int> stack = new Dictionary<string, int>();
        /// <summary>The ramps that were pulled aside: where along them, and by how much. By name, as in Solver.One. And how that came out. See Pull.</summary>
        internal readonly Dictionary<string, KeyValuePair<double, double>> pulls = new Dictionary<string, KeyValuePair<double, double>>();
        /// <summary>The ramps that were moved as a whole: how far to the right, and ahead.</summary>
        internal readonly Dictionary<string, V> moves = new Dictionary<string, V>();
        internal readonly Dictionary<string, Pull.Done> pulled = new Dictionary<string, Pull.Done>();
        /// <summary>The names of the ramps that can be pulled.</summary>
        internal readonly HashSet<string> can = new HashSet<string>();
        /// <summary>While several ways are tried for a ramp: it is pulled when one of them is picked, or another way would move the line that it is pulled from.</summary>
        internal bool later;
        internal readonly Dictionary<Track, double[]> arches = new Dictionary<Track, double[]>();

        /// <summary>How far single ends of the roads go on, by names of Stub, where that is not Limits.leg.</summary>
        public readonly Dictionary<string, double> stubs = new Dictionary<string, double>();
        /// <summary>By the name of a road's end how far along it the land counts, where that was asked for. See Lookout.</summary>
        public readonly Dictionary<string, double> looks = new Dictionary<string, double>();
        internal double Looks(Track t, int end) => looks.TryGetValue(Stub(t, end), out double far) && far > 0 ? far : limits.lookout;
        /// <summary>How high single ends lie above the ground, by names of Stub: see EndHeight. stopped: those that stay as they were, because another road is in the way.</summary>
        public readonly Dictionary<string, double> heights = new Dictionary<string, double>();
        public readonly HashSet<string> stopped = new HashSet<string>();
        /// <summary>See Site.goals.</summary>
        public readonly List<Goal> goals = new List<Goal>();
        /// <summary>The ends of the highways and the road that belong to nothing else, known once the plan is trimmed: the name of its stub, the track, and 1 for its end or -1 for its beginning.</summary>
        public readonly List<Tuple<string, string, int>> tips = new List<Tuple<string, string, int>>();
        /// <summary>The same for the ends that run into a road which is there, each with the id of its Stump.</summary>
        public readonly List<KeyValuePair<Tuple<string, string, int>, string>> snapped = new List<KeyValuePair<Tuple<string, string, int>, string>>();
        /// <summary>See Site.roadEnds.</summary>
        public readonly List<Stump> roadEnds = new List<Stump>();
        /// <summary>The name of an end, one for both directions of a highway: "A_ahead" is where the traffic of A+ leaves and that of A- comes in.</summary>
        public string Stub(Track t, int end) { bool two = t.kind == Kind.Main && t.name.Length > 1; return (two ? t.name.Substring(0, 1) : t.name.Replace(' ', '_')) + ((end > 0) == !(two && t.name[1] == '-') != mirror ? "_ahead" : "_behind"); }
        /// <summary>It is a mirror image (Site.flipped), in which all tracks run the other way. The names of its ends stay with them, as those of its ramps do.</summary>
        public bool mirror;
        /// <summary>How far a road goes on at one of its ends after the last thing that needs it.</summary>
        private double Stands(Track t, int end) => Math.Max(kLeast, Asked(Stub(t, end)));
        private double Asked(string end) => stubs.TryGetValue(end, out double l) ? l : limits.leg;
        /// <summary>By how many metres less it goes on than where it was before (see Rest): what is asked below the shortest stub. So an end that is pulled inwards follows the mouse without a jump.</summary>
        private double Gives(Track t, int end) => Math.Max(0, kLeast - Asked(Stub(t, end)));
        private readonly Dictionary<string, double> m_Level = new Dictionary<string, double>();
        /// <summary>By how many metres an end of a trimmed plan goes on, or would, only because it did so before.</summary>
        internal double Level(string end) => m_Level.TryGetValue(end, out double level) ? level : 0;
        /// <summary>How long an end of a trimmed plan came out, as leg_length counts it: no shorter than it can be.</summary>
        internal double Length(string end) => Math.Max(Asked(end), kLeast - Level(end));
        /// <summary>Where it ends then. lo and hi: from where to where something needs it. A leg that was bent by itself ends where it was led to, or later when something needs it there.</summary>
        private double Ends(Track t, int end, double lo, double hi)
        {
            double need = end > 0 ? hi : lo, stands = Stands(t, end); foreach (var g in goals)
            {
                if (!Leads(g, t, end, lo, hi)) continue; double s = t.Nearest(g.at); var closes = Closes(t);
                s += end * (stands - g.was - (closes != null ? Room(closes, t) : 0)); double least = need + end * Math.Min(stands, kLeast); return end > 0 ? Math.Max(s, least) : Math.Min(s, least);
            }
            return need + end * stands;
        }
        /// <summary>Whether this end of a road was led to a place by itself.</summary>
        private bool Leads(Goal g, Track t, int end, double lo, double hi) { if (!Whose(g, t)) return false; double s = t.Nearest(g.at); return (s - (lo + hi) / 2) * end > 0 && (t.At(s, out _) - g.at).Length <= kBeside; }
        /// <summary>Whether that place is the end of this road, and not of another one that comes close to it, such as the other arm of a Y. Both directions of its own road lie about as far from it.</summary>
        private bool Whose(Goal g, Track t)
        {
            if (!g.Of(t)) return false; Func<Track, double> far = o => (o.At(o.Nearest(g.at), out _) - g.at).Length; double off = far(t);
            return off > kBeside || tracks.All(o => o == t || o.kind != t.kind || !g.Of(o) || far(o) > off - kOwn);
        }
        private const double kBeside = 60, kLeast = 30, kOwn = 15;

        /// <summary>What is wrong with a plan that is shown although it does not fit, or null for a plan that has to fit. See Nearest.</summary>
        public List<Fault> faults;
        /// <summary>See Site.hurry. rough: what Rough works with, until the lowest heights change.</summary>
        internal bool hurry; internal Rough rough;
        /// <summary>The shape of each right turn that has one of its own, see Corner. carried: those that kept the shape that is shown. unfit: and that are in the way of something now, or have no room. held: and that go inside the loops where they were pulled, all alike, so they don't move aside one by one.</summary>
        public readonly Dictionary<string, double[]> turns = new Dictionary<string, double[]>();
        /// <summary>See Site.homes.</summary>
        public readonly Dictionary<string, double[]> homes = new Dictionary<string, double[]>();
        internal readonly Dictionary<string, Corner> corners = new Dictionary<string, Corner>(); internal readonly HashSet<string> carried = new HashSet<string>(), unfit = new HashSet<string>();
        /// <summary>For such a plan: the crossing that keeps the heights from coming to an end, and those where one road runs through the other for that.</summary>
        internal Meeting stuck; internal readonly List<Meeting> through = new List<Meeting>();
        internal bool Runs(Meeting m) => through.Any(x => x.a.name == m.a.name && x.b.name == m.b.name && (x.at - m.at).Length < 60);

        /// <summary>Where junctions get traffic lights, and which turns are forbidden.</summary>
        public readonly List<V> lights = new List<V>();
        public readonly List<Ban> bans = new List<Ban>();

        /// <summary>Added to the score of a layout that is only for places where the usual one does not fit.</summary>
        public double malus;
        /// <summary>The highways should stay on the ground: each metre that they are lifted counts.</summary>
        public bool low;
        /// <summary>By the name of a carriageway: 1 when its right lane ends as its first exit, 2 when it gets one as its last entry, 3 for both. The carriageway itself has a lane less then.</summary>
        internal readonly Dictionary<string, int> outer = new Dictionary<string, int>();
        /// <summary>How far to the right of a carriageway its middle lies at one of its ends, because of a lane that it only has there.</summary>
        internal double Shift(Track t, int end) => mouths.Any(m => m.host == t && m.runs && m.leaves == end < 0) ? limits.lane / 2 : 0;
        /// <summary>
        /// Where the next interchange on a highway that is there has its nearest ramp, by the name of the carriageway and its end, -1 or 1: the extra lane of our own ramp runs through to
        /// that one, so the two can stand close together and traffic does not merge twice.
        /// </summary>
        private readonly Dictionary<Tuple<string, int>, double> m_Ties = new Dictionary<Tuple<string, int>, double>();
        /// <summary>From one ramp to the next up to which one lane joins them: 1,500 feet, as the Massachusetts guide asks for.</summary>
        internal const double kTied = 457;
        private const double kTiedLeast = 80;

        /// <summary>Joins our first exit or last entry with the ramp of the next interchange at a place on a carriageway, if they are near enough. most: the lanes of the widest highway.</summary>
        internal bool Tie(Track t, int end, double station, double height, int most)
        {
            var on = mouths.Where(m => m.host == t && m.side != Side.On); var m0 = end < 0 ? on.OrderBy(m => m.station).FirstOrDefault() : on.OrderBy(m => -m.station).FirstOrDefault();
            if (m0 == null || m0.side != Side.Right || m0.leaves != end < 0 || t.lanes >= most) return false; double apart = (station - m0.station) * end; int bit = end < 0 ? 1 : 2;
            outer.TryGetValue(t.name, out int was); if (apart < kTiedLeast || apart > kTied || (was & bit) != 0 || Math.Abs(t.y[t.Index(station)] - height) > 0.5) return false; // and up on a bridge it can't meet the other one
            outer[t.name] = was | bit; m_Ties[Tuple.Create(t.name, end)] = station; Mate(); return true;
        }

        /// <summary>Whether traffic weaves on a highway, where that depends on the sizes. Null: as it is for the type.</summary>
        public bool? weaves;
        /// <summary>A roundabout with a highway above it and one below.</summary>
        internal bool three;

        /// <summary>Stretches of highways that are not where the highway would be by itself: they belong to the interchange.</summary>
        public readonly Dictionary<string, double> bent = new Dictionary<string, double>();

        /// <summary>Where carriageways run into a highway with both directions on one road. Known once the plan is trimmed.</summary>
        public readonly List<Narrow> narrows = new List<Narrow>();

        /// <summary>By how much the first highway turns to the left from its beginning to its end where it is laid as the arms of a Y, half of it on each side of the crossing.</summary>
        public double bow;
        /// <summary>The highways as they were asked for, with the gaps where their legs end.</summary>
        public readonly List<Highway> legs = new List<Highway>();

        /// <summary>The highway of a new carriageway that closes into one road with the other direction, or null.</summary>
        private Highway Closes(Track t) => t.kind == Kind.Main && t.floor == null ? legs.FirstOrDefault(h => h.one > 0 && h.middle.name[0] == t.name[0]) : null;
        /// <summary>A carriageway that is there and may go on past its end.</summary>
        private bool Loose(Track t) => t.kind == Kind.Main && t.floor != null && legs.Any(h => h.loose && h.middle.name[0] == t.name[0]);
        /// <summary>How far to its right it has to go for that, and the metres that it takes. On uneven land the two also have to come to one height.</summary>
        private double Aside(Highway h, Track t) => h.oneAt + (t.lanes - h.one) * limits.lane / 2 - h.gap / 2;
        private double Room(Highway h, Track t) => Math.Max(Narrow.Room(limits, Aside(h, t), t.lanes, h.one), Narrow.kStep) + (Uneven ? Narrow.kStep : 0);

        /// <summary>How far to its right a carriageway has to go until its leg ends at a distance along it.</summary>
        private double Leg(Track t, double s)
        {
            var at = t.At(s, out _); Highway best = null; double near = 1e9, station = 0;
            foreach (var h in legs) { double q = h.middle.Nearest(at), d = (h.middle.At(q, out _) - at).Length; if (d < near) { near = d; best = h; station = q; } }
            if (best == null) return 0;
            double gap = station > 0 ? best.ahead : best.behind; return gap > 0 ? (gap - best.gap) / 2 : 0;
        }

        /// <summary>How tight a ramp may be pulled, where bends may be unrealistic (see Site.Tighter), or null.</summary>
        internal Limits tightest;
        /// <summary>It was laid out with the limits of Site.Tighter.</summary>
        public bool tighter;
        public Plan(Limits l) { limits = l; highest = l.highest; }

        public Track Add(Track t, double rank) { tracks.Add(t); ranks[t.name] = (x, i) => rank; return t; }
        public Track Add(Track t, Func<Track, int, double> rank) { tracks.Add(t); ranks[t.name] = rank; return t; }
        /// <summary>So much room there is nowhere: see Track.Wire.</summary>
        private const double kNever = 200;
        public double Rank(Track t, int i) => t.kind == Kind.Fixed && !ranks.ContainsKey(t.name) ? (t.Wire ? 50 : land != null && t.y[i] - Math.Max(Ground(t.p[i]), Real(t.p[i])) > 5 ? 50 : -1) : ranks[t.name](t, i);
        public void Join(V at, double reach, params string[] names) => joints.Add(new Joint { at = at, reach = reach, names = names });

        public double Slope(Track t) => t.level ? 0 : t.kind == Kind.Main ? limits.highwaySlope : t.kind == Kind.Ramp ? limits.rampSlope : limits.roadSlope;
        /// <summary>The most that a road may climb or drop from the place before to this one.</summary>
        internal double Rise(Track t, int i) { var own = Own(t); return own == null ? Slope(t) * t.step : own[i]; }
        /// <summary>The same for each place of a highway that is there and is steeper somewhere than the limit: around there it may stay as steep as it is, or it would run on high above land that falls faster (owner, 27 December 2026).
        /// Null for every other road.</summary>
        internal double[] Own(Track t)
        {
            if (t.kind != Kind.Main || t.floor == null || t.level) return null; double usual = limits.highwaySlope * t.step; if (m_Own.TryGetValue(t, out var was) && was.floor == t.floor && was.usual == usual) return was.rise;
            // Between two places heights can jump a little, so a slope is one over kOwnOver metres.
            var y = t.floor; int n = y.Length, over = Math.Min(n - 1, Math.Max(1, (int)Math.Round(kOwnOver / t.step))), near = (int)Math.Ceiling(kOwnNear / t.step); double[] r = null;
            for (int k = over; k < n; k++)
            {
                double g = Math.Abs(y[k] - y[k - over]) / over; if (g <= usual) continue; if (r == null) r = Enumerable.Repeat(usual, n).ToArray();
                for (int i = Math.Max(0, k - over - near), e = Math.Min(n - 1, k + near); i <= e; i++) if (g > r[i]) r[i] = g;
            }
            m_Own[t] = new Steep { floor = y, usual = usual, rise = r }; return r;
        }
        private sealed class Steep { public double[] floor, rise; public double usual; }
        private readonly Dictionary<Track, Steep> m_Own = new Dictionary<Track, Steep>();
        private const double kOwnOver = 40, kOwnNear = 60;
        private double[] Land(Track t) { if (!m_Land.TryGetValue(t, out var y) || y.Length != t.Count) m_Land[t] = y = t.p.Select(q => land == null ? 0 : land(q)).ToArray(); return y; }
        private readonly Dictionary<Track, double[]> m_Land = new Dictionary<Track, double[]>(), m_Real = new Dictionary<Track, double[]>();
        /// <summary>Whether the land around the middle is anything but level.</summary>
        public bool Uneven { get { if (m_Uneven == null) { double y = Ground(new V()); m_Uneven = land != null && Enumerable.Range(0, 48).Any(i => Math.Abs(Ground(V.Along(i % 12 * Math.PI / 6) * (100 + i / 12 * 120)) - y) > 0.5); } return m_Uneven.Value; } }
        private bool? m_Uneven;
        public double Ground(V q) => land == null ? 0 : land(q);
        public double Ground(Track t, int i) => t.kind == Kind.Fixed ? t.y[i] : Land(t)[i];
        /// <summary>Ground and Low for all places of a track at once.</summary>
        internal double[] Grounds(Track t) => t.kind == Kind.Fixed ? t.y : Land(t);
        internal double[] Lows(Track t) => sunk.TryGetValue(t, out var y) || lifted.TryGetValue(t, out y) ? y : Floors(t);
        public double Floor(Track t, int i) => Floors(t)[i];
        /// <summary>Like Ground, for the land as it really is. What the game takes a road for depends on this: on the ground, in a cutting, or a bridge.</summary>
        public double Real(V q) => real == null ? Ground(q) : real(q);
        public double Real(Track t, int i) => Reals(t)[i];
        internal double[] Reals(Track t) { if (real == null || t.kind == Kind.Fixed) return Grounds(t); if (!m_Real.TryGetValue(t, out var y) || y.Length != t.Count) m_Real[t] = y = t.p.Select(real).ToArray(); return y; }
        /// <summary>Highways and roads that are there, where they are raised or lowered with the interchange. See Layers.Lift.</summary>
        internal readonly Dictionary<Track, double[]> lifted = new Dictionary<Track, double[]>();
        /// <summary>How low a road lies before anything is dug: its floor, or the height that it is raised or lowered to.</summary>
        internal double Base(Track t, int i) => lifted.TryGetValue(t, out var y) ? y[i] : Floors(t)[i];
        /// <summary>What the heights begin with: the floor, or lower on the way into a tunnel. See Layers.Dig.</summary>
        public double Low(Track t, int i) => Lows(t)[i];
        /// <summary>For the lines of two highways side by side: for each place of the first the place of the second beside it, or -1. Only Layers.Dig uses it.</summary>
        internal readonly Dictionary<Tuple<V[], V[]>, int[]> beside = new Dictionary<Tuple<V[], V[]>, int[]>();
        internal readonly Dictionary<Track, double[]> sunk = new Dictionary<Track, double[]>();
        private readonly Dictionary<Track, double[]> m_Ends = new Dictionary<Track, double[]>();
        private readonly Dictionary<Track, double[]> m_Floor = new Dictionary<Track, double[]>();
        /// <summary>Whether two carriageways are the two directions of one highway: A+ and A-, also where one goes on as "A+ on" behind the interchange.</summary>
        internal static bool Opposite(Track a, Track b) => a.kind == Kind.Main && b.kind == Kind.Main && a.name.Length > 1 && b.name.Length > 1 && a.name[0] == b.name[0] && (a.name[1] == '+' && b.name[1] == '-' || a.name[1] == '-' && b.name[1] == '+');

        /// <summary>The lowest that a road may lie. Far out a new highway is as high as where the interchange ends: that part is cut away later.</summary>
        internal double[] Floors(Track t)
        {
            if (t.floor != null) return t.floor;
            if (m_Floor.TryGetValue(t, out var y) && y.Length == t.Count) return y;
            var g = Land(t); y = new double[t.Count]; for (int i = 0; i < y.Length; i++) y[i] = graded == null ? g[i] : Math.Max(g[i] - (t.kind == Kind.Ramp ? Math.Min(kSunk, limits.dig) : limits.dig), Math.Min(g[i] + kBank, graded(t.p[i])));
            if (limits.layers > 0 && Uneven && t.kind != Kind.Fixed) for (int i = 0; i < y.Length; i++) y[i] -= Layers.kBed * (t.kind == Kind.Ramp || t.level ? 1 : Math.Max(0, Math.Min(1, (400 - Math.Abs(t.Station(i))) / 100)));
            if (t.kind == Kind.Main || t.kind == Kind.Road && !t.level)
            {
                var at = mouths.Where(m => m.host == t || m.ramp == t).Select(m => m.host == t ? m.station : m.leaves ? t.first : t.Last).ToList();
                // The other direction of the same highway counts too, so that both are cut off at the same place.
                at.AddRange(mouths.Where(m => Opposite(t, m.host)).Select(m => t.Nearest(m.host.At(m.station, out _))));
                if (limits.legToGround < 0.5) at.AddRange(mouths.Where(m => m.side != Side.On && (m.host == t || Opposite(t, m.host))).Select(m => t.Nearest(m.host.At(m.station + (m.leaves ? -1 : 1) * Lane(m.leaves), out _))).ToList()); // the extra lane is built too
                // Ramps meet a street at junctions. Without those the whole line of the street counted, and it rose by 70 m to be up in time on a mountain that began 300 m behind its end (owner, 29 December 2026).
                if (t.kind == Kind.Road) foreach (var j in joints) if (Array.IndexOf(j.names, t.name) >= 0) { double s = t.Nearest(j.at); if ((t.At(s, out _) - j.at).Length < Math.Min(100, j.reach + 1)) at.Add(s); } // a roundabout is one junction as large as it is, and the street ends at its edge
                // On a Pinavia no ramp leaves the highways: they meet its ramps, and each other, at junctions as well.
                if (t.kind == Kind.Main && at.Count == 0)
                {
                    foreach (var j in joints) if (Array.IndexOf(j.names, t.name) >= 0) at.Add(t.Nearest(j.at));
                    foreach (var r in tracks) if (r.kind == Kind.Ramp) foreach (var p in new[] { r.p[0], r.p[r.Count - 1] }) { double s = t.Nearest(p); if ((t.At(s, out _) - p).Length < t.width / 2 + 5) at.Add(s); }
                }
                if (t.kind == Kind.Main && bent.Count > 0) { double far = bent.Values.Max(); at.Add(-far); at.Add(far); }
                double legs = limits.legToGround < 0.5 ? Math.Min(kLegs, limits.look + (limits.layers > 0 ? Layers.kTunnel / Slope(t) : 0)) : kLegs + (this.legs.Any(h => h.one > 0) || !Uneven ? 300 : 0); // on level land a high one may take as long as it needs to come down. A leg that joins goes to its end anyway, and the others are no longer for that
                Func<int, double> more = end => Math.Max(0, Stands(t, end) - kUsual) * (Uneven ? 1.4 : 1) + (t.kind == Kind.Main ? Over(Leg(t, end * 400)) : 0); /* on hills there is no more room than that to come down */ // a longer stub is not cut short by that
                Meet from = Stumps.At(this, t, -1), to = Stumps.At(this, t, 1);
                bool looks = this.land != null && (Looks(t, -1) > 0 || Looks(t, 1) > 0); var whole = looks ? y.ToArray() : null; // also where the middle is level: a hill further out counts too
                if (at.Count > 0) { int a = from != null ? 0 : t.Index(Math.Min(0, at.Min()) - legs - more(-1)), b = to != null ? t.Count - 1 : t.Index(Math.Max(0, at.Max()) + legs + more(1)); foreach (var goal in goals) { if (!Whose(goal, t)) continue; double s = t.Nearest(goal.at); if ((t.At(s, out _) - goal.at).Length > kBeside) continue; double on = Math.Max(0, Stands(t, Math.Sign(s)) - goal.was) + kLeast; if (s < 0) a = Math.Min(a, t.Index(s - on)); else b = Math.Max(b, t.Index(s + on)); } m_Ends[t] = new[] { t.Station(a), t.Station(b) }; for (int i = 0; i < a; i++) y[i] = y[a]; for (int i = b + 1; i < y.Length; i++) y[i] = y[b]; }
                if (looks) Look(t, from != null, to != null, whole, y);
                foreach (var m in new[] { from, to }) if (m != null) for (int i = 0; i < y.Length; i++) y[i] = m.Floor(t.Station(i), y[i], g[i] - limits.dig, Slope(t));
            }
            return m_Floor[t] = y;
        }
        /// <summary>
        /// Where the player said how far to look at an end of a new road (see Lookout), it follows the land that far and is level from there on: the rest is cut away later. But it always looks as far
        /// as it is built and a little further, which is up to kNearer less than it does by itself (Limits.look), and all the way where it joins a road that is there.
        /// </summary>
        private void Look(Track t, bool joinsFirst, bool joinsLast, double[] land, double[] y)
        {
            m_Ends.TryGetValue(t, out var ends); bool whole = ends == null; if (whole) ends = new[] { t.Station(0), t.Station(t.Count - 1) }; // no ramp leaves it, as on a Pinavia
            var met = new List<double>(); if (whole) foreach (var j in joints) if (Array.IndexOf(j.names, t.name) >= 0) met.Add(t.Nearest(j.at)); if (whole) foreach (var r in tracks) if (r.kind == Kind.Ramp) foreach (var p in new[] { r.p[0], r.p[r.Count - 1] }) { double s = t.Nearest(p); if ((t.At(s, out _) - p).Length < t.width / 2 + 5) met.Add(s); }
            foreach (int end in new[] { -1, 1 })
            {
                double far = Looks(t, end); if (far <= 0 || (end < 0 ? joinsFirst : joinsLast)) continue; double last = Math.Max(0, whole ? limits.look + Stands(t, end) + met.Select(x => x * end).DefaultIfEmpty(0).Max() : ends[end < 0 ? 0 : 1] * end - kNearer);
                foreach (var goal in goals) { if (!Whose(goal, t)) continue; double s = t.Nearest(goal.at); if (s * end > 0 && (t.At(s, out _) - goal.at).Length <= kBeside) last = Math.Max(last, s * end + kLeast); }
                int n = t.Index(end * last); while (n + end >= 0 && n + end < t.Count && t.p[n].Length < far - t.step / 2) n += end; // a part of a street can begin beyond the first ones
                for (int i = t.Index(0); i != n; i += end) y[i] = land[i]; double level = y[n] = land[n]; for (int i = n + end; i >= 0 && i < t.Count; i += end) y[i] = level; ends[end < 0 ? 0 : 1] = t.Station(n);
            }
            m_Ends[t] = ends;
        }
        private const double kNearer = 45;
        /// <summary>An end of a road, by its name (see Stub): how far it follows the land, or for one that is there, where it is back on its old line. The two directions of a highway have one each.</summary>
        public struct Seen { public double limit; public string end, track; public int side; public V at; public bool there; }
        /// <summary>All of them. Asked before Trim, which cuts the roads off.</summary>
        public List<Seen> Looked()
        {
            var r = new List<Seen>(); Action<Track, int, double> add = (t, end, s) => { V v = t.At(s, out _); while (t.floor != null && v.Length < Lookout.kLeast && s > t.first && s < t.Last) v = t.At(s += end * t.step, out _); r.Add(new Seen { end = Stub(t, end), track = t.name, side = end, at = v.Length > Lookout.kMost ? v * (Lookout.kMost / v.Length) : v, there = t.floor != null, limit = Looks(t, end) }); };
            foreach (var t in tracks.Where(t => t.kind == Kind.Main || t.kind == Kind.Road && !t.level))
            {
                if (t.floor != null) { if (Built(t, out double lo, out double hi)) foreach (int end in new[] { -1, 1 }) if (!Tied(t, end) && (end < 0 ? t.first < -Lookout.kLeast : t.Last > Lookout.kLeast)) add(t, end, end < 0 ? lo : hi); continue; }
                Floors(t); m_Ends.TryGetValue(t, out var e); foreach (int end in new[] { -1, 1 }) add(t, end, e != null ? e[end < 0 ? 0 : 1] : end < 0 ? t.first : t.Last);
            }
            return r;
        }
        /// <summary>A ramp follows the land and lies this far below it at most, unless it passes under a road: from 4 m on the game puts walls beside it, and a ramp through a hill then lay in a long trench for no reason.</summary>
        private const double kSunk = 3.5;
        private const double kLegs = 500, kDown = 450, kBank = 4; // no bank is higher just to be level
        /// <summary>The usual length of a stub.</summary>
        private const double kUsual = 30;
        /// <summary>Whether this place of a road can be part of what is built, and not of the long rest of a highway.</summary>
        public bool Counts(Track t, int i)
        {
            if (t.kind == Kind.Ramp) return true; double s = t.Station(i);
            if (Math.Abs(s) < 300) return true; for (int k = 0; k < mouths.Count; k++) if (mouths[k].host == t && Math.Abs(mouths[k].station - s) < Lane(mouths[k].leaves) + 60) return true; return false;
        }
        /// <summary>From the surface of the lower road to the surface of the upper one.</summary>
        public double Clear(Track low, Track up) => up.Wire ? 0 : low.Wire || low.Pylon ? kNever : low.kind == Kind.Fixed ? Math.Max(limits.clear, limits.clearFixed) : limits.clear;
        /// <summary>The first of two roads on one surface that the other follows.</summary>
        public bool Leads(Track a, Track b)
        {
            if (a.kind != b.kind) return a.kind == Kind.Main || a.kind == Kind.Road && b.kind == Kind.Ramp;
            return !mouths.Any(m => m.ramp == a && m.host == b && m.side != Side.On);
        }

        /// <summary>Whether a ramp leaves or joins a highway that is an avenue and stays one road.</summary>
        private bool OffStreet(Track t) { for (int i = 0; i < mouths.Count; i++) if (mouths[i].ramp == t && mouths[i].host.street) return true; return false; }

        /// <summary>Lanes of a road at a place with those that ramps add there, and how far its middle moves to the right for them. most: the most it can have.
        /// Where a ramp of two lanes forks into two such ramps, and where a road gives off three lanes, one of them leads both ways, as the rules of lane balance have it.</summary>
        public int Lanes(Track t, double s, out double right, int most, int deep = 0)
        {
            int n = t.lanes; right = 0; if (t.both) return n;
            // Lanes end, or begin, on the outer side.
            foreach (var w in narrows) if (w.track == t.name) { int d = w.Passed(s) * Math.Sign(w.lanes - t.lanes); n += d; right += d * limits.lane / 2; }
            if (deep < 5)
                foreach (var m in mouths)
                {
                    if (m.host != t || m.side == Side.On || m.mate != null && m.leaves) continue;
                    if (!t.Carries && OffStreet(t)) break; // one lane leads both ways: the avenue has no extra lane for a second one
                    double far = !t.Carries ? 1e6 : m.mate != null ? m.extra : (m.extra < 0 ? Extra(m) : m.extra) + Pieces.kShortest / 2;
                    if (m.leaves ? s > m.station : s < m.station) continue; bool past = Math.Abs(s - m.station) > far; if (past && !m.runs) continue;
                    int own = Lanes(m.ramp, m.leaves ? m.ramp.first + 1 : m.ramp.Last - 1, out _, most, deep + 1), more = Math.Min(own - (own > 2 || own == 2 && t.lanes > 1 && !t.Carries ? 1 : 0), most - n); if (past) more = Math.Min(more, 1); if (more <= 0) continue;
                    n += more; right += (m.side == Side.Left ? -1 : 1) * more * limits.lane / 2;
                }
            return n;
        }

        /// <summary>
        /// Where an exit follows an entry so closely that their extra lanes would meet, as between the loops of a cloverleaf, one lane runs through. Two lanes
        /// that overlap begin and end a few tens of metres from the joints, and the game refuses such short pieces between wide nodes (rc7, 2026-12-25).
        /// </summary>
        public void Mate()
        {
            foreach (var m in mouths) { m.mate = null; m.runs = false; }
            foreach (var x in outer)
            {
                var on = mouths.Where(m => m.host.name == x.Key && m.side == Side.Right).ToList(); Mouth exit = on.Where(m => m.leaves).OrderBy(m => m.station).FirstOrDefault(), entry = on.Where(m => !m.leaves).OrderBy(m => -m.station).FirstOrDefault();
                if ((x.Value & 1) != 0 && exit != null) exit.runs = true; if ((x.Value & 2) != 0 && entry != null) entry.runs = true;
            }
            foreach (var g in mouths.Where(m => m.side != Side.On && !m.host.both && (m.host.kind == Kind.Main || m.host.collector)).GroupBy(m => Tuple.Create(m.host, m.side)))
            {
                var l = g.OrderBy(m => m.station).ToList();
                for (int i = 1; i < l.Count; i++)
                {
                    Mouth a = l[i - 1], b = l[i]; double apart = b.station - a.station; if (a.leaves || !b.leaves || a.runs || b.runs || apart > 1.1 * (limits.extra + limits.entry) || Lanes(a.ramp, a.ramp.Last - 1, out _, 5) != Lanes(b.ramp, b.ramp.first + 1, out _, 5)) continue;
                    a.mate = b; b.mate = a; a.extra = b.extra = apart;
                }
            }
        }

        /// <summary>Traffic is slower beside the highway than on it: there an extra lane is no longer than this.</summary>
        private const double kExtraBeside = 80;
        /// <summary>The usual length of the extra lane at a ramp.</summary>
        internal double Extra(Mouth m) => m.host.collector ? Math.Min(Lane(m.leaves), kExtraBeside) : Lane(m.leaves);
        /// <summary>The same by whether the ramp leaves, which is the other way round in the mirror. See turned.</summary>
        internal double Lane(bool leaves) => leaves != turned ? limits.extra : limits.entry;

        /// <summary>How far behind a joint its two roads have to stay in one piece.</summary>
        public double Beside(Mouth m) => m.host.beside > 0 ? limits.Apart(limits.Width(Math.Max(1, m.ramp.lanes)) / 2 + m.host.width / 2 - m.host.rim) : limits.Beside(Lanes(m.ramp, m.leaves ? m.ramp.first + 1 : m.ramp.Last - 1, out _, 5), m.host.lanes);

        /// <summary>From the middle of a road to the middle of a ramp's lane beside it, once the extra lane has become the ramp.</summary>
        public double Aside(Track host, int lanes = 1) => host.both ? Math.Max(0, host.rim - (lanes - 1) * limits.lane / 2) : !host.Carries && limits.RampLanes < 2 ? limits.lane : (host.lanes + lanes) * limits.lane / 2;

        /// <summary>
        /// How far to the right of the middle of a highway a ramp goes on from its end, or comes in at its beginning. Lanes end, or begin,
        /// on one side only: with both sides at once traffic would weave into one lane from the left and from the right. Where the highway ends, its
        /// left lanes become the ramp and the right ones end, so that traffic merges to the left, as design manuals ask for. Where it begins, the ramp
        /// becomes its right lanes and the others open to the left of it. See turned.
        /// </summary>
        private double Over(Track host, bool leaves, int lanes) => (leaves != turned ? -1 : 1) * Math.Max(0, host.lanes - lanes) * limits.lane / 2;
        /// <summary>The plan is flipped when it is done: what leaves a road now joins it then.</summary>
        internal bool turned;

        internal void Start(Track host, double s, Side side, out V at, out double heading, int lanes = 1)
        {
            at = host.Beside(s, side == Side.On ? Over(host, true, lanes) : side == Side.Left ? -Aside(host, lanes) : Aside(host, lanes), out double h);
            heading = h + (side == Side.On ? 0 : side == Side.Left ? limits.stubAngle : -limits.stubAngle);
        }

        internal void Stop(Track host, double s, Side side, out V at, out double heading, int lanes = 1)
        {
            at = host.Beside(s, side == Side.On ? Over(host, false, lanes) : side == Side.Left ? -Aside(host, lanes) : Aside(host, lanes), out double h);
            heading = h + (side == Side.On ? 0 : side == Side.Left ? -limits.stubAngle : limits.stubAngle);
        }

        /// <summary>
        /// A ramp of a given shape from one road to another: finds the two places along them where it fits exactly. turn: the whole turn between the
        /// two roads at distance 0. lanes: 0 for what ramps have here. from, to: where to begin looking. The stubs come on top of the parts. back: a ramp that turns less than its stubs do may bend back.
        /// </summary>
        public Track Fit(string name, Track a, Track b, double turn, IList<Part> parts, double from, double to, double rank, out string why, Side outOn = Side.Right, Side inOn = Side.Right, int lanes = 0, bool back = false)
        {
            why = null; if (lanes < 1) lanes = limits.RampLanes;
            var all = new List<Part> (); if (outOn != Side.On) all.Add(Part.Straight(limits.stub)); all.AddRange(parts); if (inOn != Side.On) all.Add(Part.Straight(limits.stub));
            a.At(0, out double ha); b.At(0, out double hb);
            Func<double, double, double> Whole = (hs, he) => turn + (he - hb) - (hs - ha);
            Func<double, double, V> Miss = (u, v) =>
            {
                V p, q; double hs, he; Start(a, u, outOn, out p, out hs, lanes); Stop(b, v, inOn, out q, out he, lanes);
                return p + Path.Reach(all, Whole(hs, he)).Turn(hs) - q;
            };
            double sa = 0, sb = 0; V m = new V();
            // A leg that was led away alone can throw the search off its way, so it begins nearer to the crossing, or further out, then.
            foreach (double part in a.keeps || b.keeps ? new[] { 1, 0.6, 0.3, 1.5 } : new[] { 1.0 })
            {
                sa = from * part; sb = to * part; m = Miss(sa, sb);
                for (int i = 0; i < 25 && m.Length > 0.002; i++)
                {
                    V du = (Miss(sa + 1, sb) - m), dv = (Miss(sa, sb + 1) - m); double det = du.Cross(dv);
                    if (Math.Abs(det) < 1e-4) break;
                    double x = -m.Cross(dv) / det, z = -du.Cross(m) / det, k = Math.Min(1, 200 / Math.Max(Math.Abs(x), Math.Abs(z)));
                    sa += x * k; sb += z * k;
                    if (Math.Abs(sa) > 4000 || Math.Abs(sb) > 4000) break;
                    m = Miss(sa, sb);
                }
                if (m.Length <= 0.002) break;
            }
            if (!(m.Length <= 0.002)) { why = $"{name}: no place where it fits both roads"; return null; }
            Start(a, sa, outOn, out var at, out double h0, lanes); Stop(b, sb, inOn, out _, out double h1, lanes);
            double whole = Whole(h0, h1); Path.Total(all, whole, out double rest);
            // The bend that takes the rest has to keep turning the way the ramp as a whole does.
            if (!back && Math.Abs(rest) > 0.01 && Math.Sign(rest) != Math.Sign(turn)) { why = $"{name}: its bends turn more than the roads do"; return null; }
            var t = Path.Lay(name, at, h0, all, whole); return Placed(Wide(t, lanes), a, sa, b, sb, rank, outOn, inOn);
        }

        /// <summary>A ramp between two given places, by way of given lines (a place and a heading each).</summary>
        public Track Link(string name, Track a, double sa, Track b, double sb, IList<KeyValuePair<V, double>> by, IList<double> radius, double least, double rank, out string why, Side outOn = Side.Right, Side inOn = Side.Right, IList<double> turns = null) => Link(name, a, sa, b, sb, by, radius, least, rank, null, out why, outOn, inOn, turns);

        /// <summary>The same, or null where it runs into something in that room. One that is pulled lies elsewhere in the end, so nothing is said about it before that.</summary>
        internal Track Link(string name, Track a, double sa, Track b, double sb, IList<KeyValuePair<V, double>> by, IList<double> radius, double least, double rank, Path.IRoom room, out string why, Side outOn = Side.Right, Side inOn = Side.Right, IList<double> turns = null)
        {
            if (!later && (pulls.Count > 0 || moves.Count > 0)) room = null;
            int lanes = limits.RampLanes; Start(a, sa, outOn, out var p, out double h0, lanes); Stop(b, sb, inOn, out var q, out double h1, lanes);
            var l = new List<KeyValuePair<V, double>> { new KeyValuePair<V, double>(p, h0) }; if (by != null) l.AddRange(by); l.Add(new KeyValuePair<V, double>(q, h1));
            var t = Path.Corners(name, l, radius, least, room, out why, turns, false);
            return t == null ? null : Placed(Wide(t, lanes), a, sa, b, sb, rank, outOn, inOn);
        }

        /// <summary>
        /// A ramp from a highway to a place on another road, or the other way round when it arrives there. Where it does not fit at this distance along
        /// the highway, the places near it are tried, up to slide metres on; below 0 only back, and with both set both ways.
        /// </summary>
        public Track Reach(string name, Track host, double s, bool leaves, IList<KeyValuePair<V, double>> by, IList<double> radius, double least, double rank, out string why, Side side = Side.Right, IList<double> turns = null, double slide = 240, bool both = true, int lanes = 0)
        {
            if (lanes < 1) lanes = limits.RampLanes; why = null; string first = null;
            // Where the highway and the first line run nearly side by side a single bend cannot join them: then over a slanted line between the two.
            foreach (double slant in turns == null ? new[] { 0.0, 8, 16, 26 } : new[] { 0.0 })
                for (double off = 0; off <= Math.Abs(slide); off += slant > 0 ? 24 : 12)
                    foreach (int way in off == 0 || !both ? new[] { Math.Sign(slide) } : new[] { 1, -1 })
                    {
                        var l = new List<KeyValuePair<V, double>>(by); var r = new List<double>(radius); V p; double h, at = Whole.Across(this, host, s + off * way);
                        if (leaves) Start(host, at, side, out p, out h, lanes); else Stop(host, at, side, out p, out h, lanes);
                        int end = leaves ? 0 : l.Count - 1;
                        if (slant > 0)
                        {
                            var to = leaves ? l[end].Key - p : p - l[end].Key; double chord = Math.Atan2(to.z, to.x), off0 = Track.Wrap(chord - h);
                            if (Math.Abs(off0) > 1) continue;
                            l.Insert(leaves ? 0 : l.Count, new KeyValuePair<V, double>((l[end].Key + p) * 0.5, chord + Math.Sign(off0) * slant * Math.PI / 180)); r.Insert(leaves ? 0 : r.Count, 160);
                        }
                        l.Insert(leaves ? 0 : l.Count, new KeyValuePair<V, double>(p, h));
                        var t = Path.Corners(name, l, r, least, out why, turns);
                        if (t != null) Wide(t, lanes); if (t != null) return leaves ? Placed(t, host, at, null, 0, rank, side, Side.Right) : Placed(t, null, 0, host, at, rank, Side.Right, side);
                        first = first ?? why;
                    }
            why = first;
            return null;
        }

        /// <summary>Gives a ramp its lanes.</summary>
        internal Track Wide(Track t, int lanes) { t.lanes = lanes; t.width = limits.Width(lanes); return t; }

        private Track Placed(Track t, Track a, double sa, Track b, double sb, double rank, Side outOn, Side inOn)
        {
            Add(t, rank); Attach(t, a, sa, b, sb, outOn, inOn); can.Add(t.name); if (!later) Pull.Apply(this, t); return t;
        }

        /// <summary>Notes where a ramp leaves one road and joins another.</summary>
        internal void Attach(Track t, Track a, double sa, Track b, double sb, Side outOn = Side.Right, Side inOn = Side.Right)
        {
            if (a != null) { mouths.Add(new Mouth { ramp = t, host = a, station = sa, leaves = true, side = outOn }); }
            if (b != null) { mouths.Add(new Mouth { ramp = t, host = b, station = sb, side = inOn }); }
            Join(t);
        }

        /// <summary>The ends of a ramp touch the roads that it leaves and joins.</summary>
        internal void Join(Track t) { Mouth a = Out(t), b = In(t); joints.RemoveAll(j => j.names[0] == t.name); if (a != null) Join(t.p[0], 30, t.name, a.host.name); if (b != null) Join(t.p[t.Count - 1], 30, t.name, b.host.name); }

        public Mouth Out(Track ramp) => mouths.FirstOrDefault(m => m.ramp == ramp && m.leaves);
        public Mouth In(Track ramp) => mouths.FirstOrDefault(m => m.ramp == ramp && !m.leaves);

        /// <summary>From where to where a highway or road is needed: by ramps, extra lanes, and with meetings by roads above and below it. False when nothing needs it. Of a ramp of two lanes whose first one runs on, the other still has to end.</summary>
        public bool Needs(Track t, bool above, out double from, out double to)
        {
            double lo = 1e9, hi = -1e9; Action<double> need = s => { if (s < lo) lo = s; if (s > hi) hi = s; };
            foreach (var m in mouths) if (m.host == t) { need(m.station); if (m.side != Side.On && (!m.runs || Lanes(m.ramp, m.leaves ? m.ramp.first + 1 : m.ramp.Last - 1, out _, 5) > 1) && !t.both) need(m.station + (m.leaves ? -1 : 1) * Lane(m.leaves)); }
            foreach (var j in joints) if (Array.IndexOf(j.names, t.name) >= 0) for (int i = 0; i < t.Count; i++) if ((t.p[i] - j.at).Length < Math.Min(20, j.reach)) need(t.Station(i));
            if (above) foreach (var m in meetings) if ((m.a == t || m.b == t) && !(m.a.both && m.b.both && Opposite(m.a, m.b))) /* the two directions of one road touch all along it, so a two-way highway was built anew for 1,500 m to both sides (owner, 29 December 2026) */ { var l = m.a == t ? m.ia : m.ib; need(t.Station(l.Min())); need(t.Station(l.Max())); }
            if (bent.TryGetValue(t.name, out double far)) { need(-far); need(far); }
            from = lo; to = hi; return lo <= hi;
        }

        /// <summary>The part of each new highway and road that roads passing through can be in the way of, from and to. The rest is cut away.</summary>
        private readonly Dictionary<string, double[]> m_Kept = new Dictionary<string, double[]>();
        /// <summary>How far off another interchange still counts.</summary>
        private const double kSpare = 15;

        /// <summary>Whether a road that passes through is met only where a new highway is cut away. Bent legs can also cross each other a second time out there: a Diamond's street got 710 m longer to be there for the highway, which ended before.</summary>
        internal bool Cut(Meeting m)
        {
            if (m.a.kind == Kind.Fixed == (m.b.kind == Kind.Fixed)) { if (!Astray) return false; bool one = Tail(m.a, m.ia), two = Tail(m.b, m.ib); if (!one && !two) return false; Tails = true; m_Far.Add(new Far { a = m.a.name, b = m.b.name, onA = Along(m.a, m.ia), onB = Along(m.b, m.ib), cutA = one, cutB = two }); return true; } bool a = m.a.kind != Kind.Fixed; var t = a ? m.a : m.b;
            if (!m_Kept.TryGetValue(t.name, out var k)) return false; var l = a ? m.ia : m.ib; return t.Station(l.Max()) < k[0] || t.Station(l.Min()) > k[1];
        }

        /// <summary>Whether all these places lie on the end of a new road that is cut away, well away from the middle.</summary>
        private bool Tail(Track t, int[] at) => (t.kind == Kind.Main || t.kind == Kind.Road) && m_Kept.TryGetValue(t.name, out var k) && (t.Station(at.Max()) < Math.Min(k[0], -kTail) || t.Station(at.Min()) > Math.Max(k[1], kTail));
        private const double kTail = 250;
        private static double[] Along(Track t, int[] at) => new[] { t.Station(at.Min()), t.Station(at.Max()) };
        /// <summary>Where two new roads cross and one is not built that far, or both: from where to where on each.</summary>
        private sealed class Far { public string a, b; public double[] onA, onB; public bool cutA, cutB; }
        private readonly List<Far> m_Far = new List<Far>();
        /// <summary>An end that stays longer than its road has to be, because it was shown so, stops before such a crossing: nobody has looked at the heights there.</summary>
        private void Before(Dictionary<Track, double[]> span)
        {
            Func<string, double[]> of = name => span.FirstOrDefault(x => x.Key.name == name).Value; Func<double[], double[], bool> there = (s, at) => s != null && at[1] > s[0] - kSpare && at[0] < s[1] + kSpare;
            Action<string, double[], double[]> stop = (name, s, at) => { if (!m_Kept.TryGetValue(name, out var k)) return; if (at[0] > k[1]) s[1] = Math.Min(s[1], k[1]); else if (at[1] < k[0]) s[0] = Math.Max(s[0], k[0]); };
            foreach (var x in m_Far) { double[] a = of(x.a), b = of(x.b); if (!there(a, x.onA) || !there(b, x.onB)) continue; if (x.cutA) stop(x.a, a, x.onA); if (x.cutB) stop(x.b, b, x.onB); }
        }
        /// <summary>Some of them were left out, so it matters when a part grows.</summary>
        internal bool Tails { get; private set; }

        /// <summary>Works out which part of new highways is built: from the ramps alone, or with the heights as they are now. True when a part grew.</summary>
        internal bool Keep(bool heights)
        {
            var now = new Dictionary<string, double[]>(); if (!heights) { m_Kept.Clear(); m_Far.Clear(); Tails = false; } bool passes = tracks.Any(t => t.kind == Kind.Fixed); if (!passes && (!Astray || heights && !Tails)) return false;
            foreach (var t in tracks)
            {
                if (t.kind != Kind.Main && t.kind != Kind.Road || t.level || t.kind == Kind.Main && t.floor != null && !Loose(t) || !(heights ? Built(t, out double lo, out double hi) : Needs(t, false, out lo, out hi))) continue;
                if (Stumps.At(this, t, -1) != null) lo = t.first; if (Stumps.At(this, t, 1) != null) hi = t.Last; now[t.name] = new[] { lo, hi };
            }
            // Both directions end side by side, and the way over to another gap comes after that.
            foreach (var t in tracks) if (now.TryGetValue(t.name, out var k)) foreach (var o in tracks) if (Opposite(t, o) && now.TryGetValue(o.name, out var w))
            {
                V far = o.At(w[1], out _), near = o.At(w[0], out _); double back = t.Nearest(far), on = t.Nearest(near);
                if ((t.At(back, out _) - far).Length < 120) k[0] = Math.Min(k[0], back); if ((t.At(on, out _) - near).Length < 120) k[1] = Math.Max(k[1], on);
            }
            bool grew = false;
            foreach (var t in tracks) if (now.TryGetValue(t.name, out var k))
            {
                double lo = Ends(t, -1, k[0], k[1]), hi = Ends(t, 1, k[0], k[1]); lo -= Over(Leg(t, lo)) + kSpare; hi += Over(Leg(t, hi)) + kSpare; var closes = Closes(t); if (closes != null) { lo -= Room(closes, t) + kStub; hi += Room(closes, t) + kStub; }
                if (t.floor != null) { lo = Math.Max(lo, t.begin); hi = Math.Min(hi, t.end); } // past its next junction it stays as it is
                if (m_Kept.TryGetValue(t.name, out var was)) { if (lo >= was[0] - 1 && hi <= was[1] + 1) continue; lo = Math.Min(lo, was[0]); hi = Math.Max(hi, was[1]); }
                m_Kept[t.name] = new[] { lo, hi }; grew = true;
            }
            if (grew) m_Far.Clear(); return grew;
        }

        /// <summary>The metres in which a carriageway goes over to another gap.</summary>
        private double Over(double aside) => Math.Abs(aside) > 0.3 ? Math.Max(60, Math.Sqrt(6 * Math.Abs(aside) * limits.legBend)) : 0;

        /// <summary>From where to where a road is built, without what comes after: as far as something needs it, and on until it has come down, or up, to where it would lie by itself.
        /// With legToGround 0 a new highway or road ends right there, also on a bridge and with one direction higher than the other (R, 29 December 2026), but still not in a cutting or a tunnel. level: only to measure by, as if both directions had to end at one height.</summary>
        internal bool Built(Track t, out double lo, out double hi, bool even = true, bool level = false)
        {
            if (!Needs(t, true, out lo, out hi)) return false;
            if (t.y != null)
            {
                bool high = limits.legToGround < 0.5 && t.floor == null; Func<int, bool> off = n => { double d = t.y[n] - Floor(t, n); return d < -0.3 || d > 0.3 && !high; };
                bool there = t.floor != null; // one that is there always goes back to its own height, or it would meet the rest with a step
                // On level land a high one goes on past kDown to where it is down; on hills the land may only fall away from it.
                Func<int, int, int> down = (from, way) => { int far = (int)(kDown / t.step), n = from; while ((way < 0 ? n > 0 : n < t.Count - 1) && Math.Abs(n - from) < (there ? t.Count : Uneven ? far : 2 * far) && off(n)) n += way; return there || !off(n) || Math.Abs(n - from) <= far ? n : from + way * far; };
                int a = t.Index(lo), b = t.Index(hi), c = down(a, -1), e = down(b, 1); if (!high || level || c != a) lo = Math.Min(lo, t.Station(c)); if (!high || level || e != b) hi = Math.Max(hi, t.Station(e)); // one that ends right there goes along with it evenly, not in steps of a place
                if (high && even && level) { lo = Even(t, -1, lo); hi = Even(t, 1, hi); }
            }
            return true;
        }
        /// <summary>Its line ends at the next interchange: its extra lane runs on to there.</summary>
        internal bool Tied(Track t, int end) => m_Ties.ContainsKey(Tuple.Create(t.name, end));

        /// <summary>From where to where a road would be built with the heights that it has now, if its two directions ended level, or null when nothing needs it. Arch measures by it how much further out a highway comes down: with the short ends it would see nothing of that, and a Cloverstack stood 5 m higher.</summary>
        internal double[] Reach(Track t) => Built(t, out double lo, out double hi, true, true) ? new[] { lo, hi } : null;
        /// <summary>The same with its ends: all that is built of it.</summary>
        internal double[] Stretch(Track t) => Built(t, out double lo, out double hi) ? new[] { Ends(t, -1, lo, hi), Ends(t, 1, lo, hi) } : null;

        /// <summary>How far apart in height the two directions of a highway may end.</summary>
        internal const double kEven = 0.5;
        /// <summary>
        /// Only for Reach: from s on, where both directions of a new highway would end at the same height if they had to. It is the first place behind which, after
        /// a stub of the usual length, they are level, or both on the ground. It does not depend on how long the stub is, so an end that is pulled moves at once.
        /// </summary>
        private double Even(Track t, int end, double s)
        {
            if (t.kind != Kind.Main || Stumps.At(this, t, end) != null) return s; var o = tracks.FirstOrDefault(x => x.floor == null && x.y != null && Opposite(t, x) && (x.At(x.Nearest(t.At(s, out _)), out _) - t.At(s, out _)).Length < 120); if (o == null) return s;
            if (Built(o, out double from, out double to, false, true)) foreach (double need in new[] { from, to }) { double on = t.Nearest(o.At(need, out _)); if ((t.At(on, out _) - o.At(need, out _)).Length < 120 && (on - s) * end > 0) s = on; }
            int first = t.Index(s), n = first, stub = (int)(kUsual / t.step), far = 2 * (int)(kDown / t.step), k = o.Index(o.Nearest(t.p[n]));
            for (; Math.Abs(n - first) <= far; n += end)
            {
                int i = n + end * stub; if (i < 0 || i >= t.Count) return s; while (true) { double now = (o.p[k] - t.p[i]).Length; if (k > 0 && (o.p[k - 1] - t.p[i]).Length < now) k--; else if (k < o.Count - 1 && (o.p[k + 1] - t.p[i]).Length < now) k++; else break; }
                if (Math.Abs(t.y[i] - o.y[k]) <= kEven || Math.Abs(t.y[i] - Floor(t, i)) <= kRests && Math.Abs(o.y[k] - Floor(o, k)) <= kRests) return n == first ? s : t.Station(n);
            }
            return s;
        }

        /// <summary>By how many metres a highway that is there is too short, or 0: where the next interchange begins it has to be back on its own height.</summary>
        internal double Short(Track t)
        {
            if (t.kind != Kind.Main || t.floor == null || Loose(t) || !Needs(t, false, out _, out _)) return 0;
            // Also where something needs it right up to its end: it met the rest with a step of 10 m and more there.
            Func<int, double> off = i => Math.Abs(t.y[i] - t.floor[i]) > 0.5 ? Math.Abs(t.y[i] - t.floor[i]) / (Rise(t, i) / t.step) : 0;
            // One that ends in the middle, like a leg of a roundabout, has only one end that goes on.
            int middle = t.Index(t.Nearest(new V())), near = Math.Min((int)(20 / t.step), (t.Count - 1) / 2 - 1); return Math.Max(middle > near ? off(0) : 0, middle < t.Count - 1 - near ? off(t.Count - 1) : 0);
        }

        /// <summary>By how many metres a normal road that is there is too short, or 0: it has to be back on its own height before it ends.</summary>
        internal double Lacks(Track t) => t.kind != Kind.Road || t.level || t.floor == null || !Built(t, out double lo, out double hi) ? 0 : Math.Max(0, Math.Max(t.begin - lo + Stands(t, -1), hi - t.end + Stands(t, 1)));

        /// <summary>By how many metres a road that is there would be built anew past the distance that the player has set for one of its ends (see Lookout), or 0. "I wanted a limit for the solver so we could control it" (R, 30 December 2026).</summary>
        internal double Past(Track t)
        {
            if (t.floor == null || t.level || t.kind != Kind.Main && t.kind != Kind.Road || looks.Count == 0 && limits.lookout <= 0 || !Built(t, out double lo, out double hi)) return 0; double most = 0;
            foreach (int end in new[] { -1, 1 }) { double far = Looks(t, end), s = end < 0 ? lo : hi; if (far > 0 && s * end > 0 && !Tied(t, end)) most = Math.Max(most, t.At(s, out _).Length - far); } return most > t.step ? most : 0;
        }

        /// <summary>From where to where a road goes when its two directions end side by side. span: where each would end alone.</summary>
        private static double[] Beside(Dictionary<Track, double[]> span, Track t)
        {
            double lo = span[t][0], hi = span[t][1];
            foreach (var o in span) if (Opposite(t, o.Key))
            {
                V far = o.Key.At(o.Value[1], out _), near = o.Key.At(o.Value[0], out _); double back = t.Nearest(far), on = t.Nearest(near);
                if ((t.At(back, out _) - far).Length < 120) lo = Math.Min(lo, back); if ((t.At(on, out _) - near).Length < 120) hi = Math.Max(hi, on); // not one that ends on the other side of the interchange
            }
            return new[] { lo, hi };
        }

        /// <summary>
        /// Ends the highways and roads a little after the last thing that needs them: a ramp, an extra lane, or a bridge that has to come down.
        /// After that a carriageway eases over to where its leg wants it. node: where such a road may end, for one that is there already: gets the road, a
        /// distance and a direction, and gives the next such distance. aside: how far to its right the old road lies there. into: the lanes that the old road has in
        /// this direction when it is one road for both, otherwise 0. shown: Plan.rests of the plan that is shown now, so that new roads end where they do there (see Rest). moving: that one is being changed. stay: only one end moves, so the others stay there as long as they can.
        /// </summary>
        public void Trim(Func<Track, double, int, double> node = null, Func<Track, double, double> aside = null, Func<Track, int> into = null, IReadOnlyDictionary<string, double[]> shown = null, bool moving = false, bool stay = false)
        {
            if (m_Trimmed) return; m_Trimmed = true; bool along = stay || legsBend;
            var span = new Dictionary<Track, double[]>(); var full = new Dictionary<Track, double[]>(); var shortest = new Dictionary<Track, double[]>(); // without a stub: where it ends now, and as far as something needs it
            foreach (var t in tracks.ToList())
            {
                if (t.kind != Kind.Main && t.kind != Kind.Road || t.level) continue;
                if (!Built(t, out double lo, out double hi)) continue;
                if (t.floor == null)
                {
                    if (Needs(t, true, out double least, out double most))
                    {
                        // It goes along with what needs the road, in and out, so nobody is left with a long end after making a size larger and smaller again.
                        if (shown != null && shown.TryGetValue(t.name, out var was)) 
                        {
                            // An end that was pulled counts from there also when it is let go, or it would jump then.
                            Func<int, bool> own = end => moving || along || Math.Abs(Asked(Stub(t, end)) - kLeast) > 0.05; bool on = own(-1), off = own(1); lo = Rest(t, -1, lo, least, was[0] + least - was[2], on); hi = Rest(t, 1, hi, most, was[1] + most - was[3], off);
                            // Only one end moves. The others stay in their place also when the ramps come nearer to them, as long as a short piece is left.
                            if (stay) { lo = Math.Min(lo + Math.Max(0, Stands(t, -1) - kNear), was[0]); hi = Math.Max(hi - Math.Max(0, Stands(t, 1) - kNear), was[1]); }
                        }
                        rests[t.name] = new[] { lo, hi, least, most };
                    }
                }
                double a = lo, b = hi; if (t.kind == Kind.Main && t.floor == null && Built(t, out double near, out double far, false)) { a = Math.Max(lo, near); b = Math.Min(hi, far); }
                full[t] = new[] { lo, hi }; shortest[t] = new[] { a, b }; if (goals.Any(g => Leads(g, t, -1, a, b))) lo = a; if (goals.Any(g => Leads(g, t, 1, a, b))) hi = b; lo = Math.Min(a, lo + Gives(t, -1)); hi = Math.Max(b, hi - Gives(t, 1)); span[t] = new[] { Ends(t, -1, lo, hi), Ends(t, 1, lo, hi) };
            }
            Before(span);
            foreach (var t in span.Keys) foreach (int end in new[] { -1, 1 })
            {
                double less = Math.Abs(Beside(full, t)[end < 0 ? 0 : 1] - Beside(shortest, t)[end < 0 ? 0 : 1]); string key = Stub(t, end); m_Level[key] = Math.Max(less, Level(key));
            }
            foreach (var x in span.ToList())
            {
                // Both directions of a new highway end side by side, so that it can go on from there.
                var t = x.Key; double lo = x.Value[0], hi = x.Value[1]; bool stays = node != null && t.floor != null; int one = stays && into != null ? into(t) : 0; var closes = Closes(t);
                if (!stays || one > 0 || t.both || Loose(t)) { var both = Beside(span, t); lo = both[0]; hi = both[1]; }
                if (m_Ends.TryGetValue(t, out var ends)) { lo = Math.Max(lo, ends[0]); hi = Math.Min(hi, ends[1]); }
                double from = lo, to = hi, before = 0, after = 0; int first = one, last = one; var joins = new bool[2];
                for (int end = -1; end <= 1; end += 2)
                {
                    var stump = stays ? null : Stumps.At(this, t, end); if (stump != null) snapped.Add(new KeyValuePair<Tuple<string, string, int>, string>(Tuple.Create(Stub(t, end), t.name, end), stump.stump.id));
                    if (stump != null && stump.stump.One)
                    {
                        double over = (stump.Aside(t) - Shift(t, end)), far = Narrow.Over(limits, over);
                        if (end < 0) { lo = stump.station; before = over; from = lo + far; first = stump.Lanes; } else { hi = stump.station; after = over; to = hi - far; last = stump.Lanes; }
                        continue;
                    }
                    if (stump != null)
                    {
                        // Into the highway that is there, over all the way that is left for it.
                        joins[end < 0 ? 0 : 1] = true;
                        if (end < 0) { lo = stump.station; before = (stump.Aside(t) - Shift(t, end)); from = Math.Min(from, x.Value[0]); if (before != 0) from = Math.Max(from, lo + stump.Room(this, t)); }
                        else { hi = stump.station; after = (stump.Aside(t) - Shift(t, end)); to = Math.Max(to, x.Value[1]); if (after != 0) to = Math.Min(to, hi - stump.Room(this, t)); }
                        continue;
                    }
                    double s = end < 0 ? lo : hi, was = s; if (end < 0 ? s <= t.first : s >= t.Last)
                    {
                        // The highway ends in the interchange, or it was pulled as far as it is drawn: then its end can still be pulled back.
                        if (!stays && rests.TryGetValue(t.name, out var need) && Math.Abs((end < 0 ? t.first - need[2] : t.Last - need[3])) > kNear) tips.Add(Tuple.Create(Stub(t, end), t.name, end)); continue;
                    }
                    if (!stays) tips.Add(Tuple.Create(Stub(t, end), t.name, end)); // a road that goes on there has no end to drag
                    if (stays && m_Ties.TryGetValue(Tuple.Create(t.name, end), out double tie))
                    {
                        double over = aside(t, tie) - Shift(t, end), far = Math.Min(Math.Max(60, Math.Sqrt(6 * Math.Abs(over) * limits.legBend)), Math.Abs(mouths.Where(m => m.host == t && m.runs && m.leaves == end < 0).Select(m => m.station).First() - tie));
                        if (end < 0) { lo = Math.Max(t.first, tie); before = over; from = lo + far; } else { hi = Math.Min(t.Last, tie); after = over; to = hi - far; }
                        continue;
                    }
                    if (one > 0)
                    {
                        s = node(t, s + end * Narrow.Room(limits, aside(t, s), t.lanes, one), end); double over = aside(t, s), far = Narrow.Over(limits, over);
                        if (end < 0) { lo = Math.Max(t.first, s); before = over; from = lo + far; } else { hi = Math.Min(t.Last, s); after = over; to = hi - far; }
                        continue;
                    }
                    if (closes != null)
                    {
                        s += end * Room(closes, t); double over = Aside(closes, t), far = Narrow.Over(limits, over);
                        if (end < 0) { lo = Math.Max(t.first, s); before = over; from = lo + far; first = closes.one; } else { hi = Math.Min(t.Last, s); after = over; to = hi - far; last = closes.one; }
                        continue;
                    }
                    if (stays) s = node(t, s, end);
                    double off = t.kind != Kind.Main ? 0 : stays ? (aside?.Invoke(t, s) ?? 0) - Shift(t, end) : Leg(t, s);
                    if (Math.Abs(off) > 0.3)
                    {
                        s = was + end * Math.Max(60, Math.Sqrt(6 * Math.Abs(off) * limits.legBend));
                        if (stays) { s = node(t, s, end); off = aside(t, s) - Shift(t, end); }
                    }
                    else off = 0;
                    if (end < 0) { lo = Math.Max(t.first, s); before = off; } else { hi = Math.Min(t.Last, s); after = off; }
                }
                var c = Cut(t, Math.Max(t.first, t.Station(t.Index(lo))), Math.Min(t.Last, t.Station(t.Index(hi))));
                if (c == null) continue;
                if (before != 0 || after != 0) c.Aside(s => s < from ? before * Over((from - s) / Math.Max(1, from - c.first), first, joins[0]) : s > to ? after * Over((s - to) / Math.Max(1, c.Last - to), last, joins[1]) : 0);
                if (first > 0) narrows.Add(new Narrow(c, -1, first)); if (last > 0) narrows.Add(new Narrow(c, 1, last));
            }
            Together(); EndHeight.Put(this);
        }

        /// <summary>From where to where each new highway and road is built, before its stubs, and from where to where something needs it. Between the two it goes on until it lies on the ground.</summary>
        public readonly Dictionary<string, double[]> rests = new Dictionary<string, double[]>();

        /// <summary>
        /// Where a new road ends when it is shown with an end already. On hills it meets the ground at several places, and the first of them comes and goes with every small change, by hundreds of metres.
        /// So the end stays as far from what needs the road as it is while the road lies on the ground there, or else goes to the nearest place where it does. moving: until the change is over it stays also where the road is a bridge.
        /// usual: where it would end by itself. need: as far as something needs the road. was: where it is shown, moved along with the need.
        /// </summary>
        private double Rest(Track t, int end, double usual, double need, double was, bool moving)
        {
            if (t.y == null || Stumps.At(this, t, end) != null) return usual; double want = end < 0 ? Math.Min(was, need) : Math.Max(was, need); if (want < t.first || want > t.Last) return usual;
            // It ends where the last ramp joins, whatever was shown before. Also while a size is moving, or the ends would go there with a jump after letting go.
            if (limits.legToGround < 0.5) return usual;
            Func<int, double> off = n => t.y[n] - Floor(t, n); int from = t.Index(want); double r = usual;
            if (Math.Abs(off(from)) <= kRests) r = want;
            else if (moving) { int n = from; while (n > 0 && n < t.Count - 1 && off(n) < -kRests) n += end; r = n == from ? want : t.Station(n); }
            else for (int n = t.Index(need), far = (int)(kDown / t.step), i = 0; i <= far && n >= 0 && n < t.Count; i++, n += end) if (Math.Abs(off(n)) <= kRests && Math.Abs(t.Station(n) - was) < Math.Abs(r - was)) r = t.Station(n);
            // Further out than usual the search has not looked at what is in the way.
            if ((r - usual) * end > 0) for (int n = t.Index(usual); (t.Station(n) - r) * end < Math.Max(kLeast, limits.leg) && n >= 0 && n < t.Count; n += end) { V at = t.p[n]; if (tracks.Any(o => o.kind == Kind.Fixed && o.p.Any(q => (q - at).Length < (o.width + t.width) / 2 + kFree))) return usual; if (n == 0 || n == t.Count - 1) break; }
            return r;
        }
        private const double kRests = 0.3, kFree = 12;
        /// <summary>The shortest piece that an end keeps after the last thing that needs its road, while another end is pulled: shorter, and the last lane would go on to the end.</summary>
        private const double kNear = Pieces.kShortest + 1;

        /// <summary>How long the piece of the two-way road is that a new highway closes into.</summary>
        public const double kStub = 48;

        /// <summary>Where the two directions of a new highway close into one road, they come to the same height: all the way to where they are apart, and from there over to their own.</summary>
        private void Together()
        {
            foreach (var t in tracks.Where(t => t.name.EndsWith("+", StringComparison.Ordinal) && Closes(t) != null).ToList())
            {
                var o = tracks.FirstOrDefault(x => Opposite(t, x)); if (o == null) continue; double room = Room(Closes(t), t);
                foreach (int end in new[] { -1, 1 })
                {
                    if (!narrows.Any(w => w.track == t.name && w.end == end) || !narrows.Any(w => w.track == o.name && w.end == -end)) continue;
                    var was = new[] { t.y.ToArray(), o.y.ToArray() };
                    for (int k = 0; k < 2; k++)
                    {
                        Track x = k == 0 ? t : o, z = k == 0 ? o : t; double last = k == 0 == end > 0 ? x.Last : x.first;
                        for (int i = 0; i < x.Count; i++)
                        {
                            double d = Math.Abs(x.Station(i) - last); if (d > room) continue; int j = z.Index(z.Nearest(x.p[i]));
                            x.y[i] += ((was[k][i] + was[1 - k][j]) / 2 - was[k][i]) * (d <= Narrow.kStep ? 1 : Soft((room - d) / (room - Narrow.kStep)));
                        }
                    }
                }
            }
        }

        private bool m_Trimmed;
        /// <summary>The way over to another line: back to the old direction, or, into one road for both directions, with the angle that the bend has then.</summary>
        private static double Ease(double f, int one) => one > 0 ? Math.Max(0, Math.Min(1, f)) * Math.Max(0, Math.Min(1, f)) : Soft(f);
        private static double Over(double f, int one, bool joins) => joins ? Glide(f) : Ease(f, one);
        /// <summary>The way over to a highway with another space between its directions. It begins and ends without a jerk, and bends less than Soft on the same way.</summary>
        internal static double Glide(double f) { f = Math.Max(0, Math.Min(1, f)); return f * f * f * (f * (6 * f - 15) + 10); }
        private static double Soft(double f) { f = Math.Max(0, Math.Min(1, f)); return f * f * (3 - 2 * f); }

        /// <summary>Takes away the part of a road that nothing uses, for a highway that ends here.</summary>
        public Track Cut(Track t, double from, double to)
        {
            var c = t.Part(from, to); if (c == null) return null;
            tracks[tracks.IndexOf(t)] = c;
            foreach (var m in mouths) { if (m.host == t) m.host = c; if (m.ramp == t) m.ramp = c; }
            // Places along it are counted from its beginning.
            int off = (int)Math.Round((c.first - t.first) / t.step);
            foreach (var m in meetings) { if (m.a == t) { m.a = c; m.ia = m.ia.Select(i => Math.Max(0, Math.Min(c.Count - 1, i - off))).ToArray(); } if (m.b == t) { m.b = c; m.ib = m.ib.Select(i => Math.Max(0, Math.Min(c.Count - 1, i - off))).ToArray(); } }
            return c;
        }

        /// <summary>The same interchange in a mirror with all traffic going the other way, which keeps it on the right.</summary>
        public Plan Flipped()
        {
            var r = new Plan(limits) { type = type, highest = highest, score = score }; if (land != null) r.land = q => land(new V(-q.x, q.z)); if (graded != null) r.graded = q => graded(new V(-q.x, q.z)); if (real != null) r.real = q => real(new V(-q.x, q.z));
            var to = new Dictionary<Track, Track>();
            foreach (var t in tracks) { var f = to[t] = t.Flipped(Other(t.name)); r.tracks.Add(f); if (ranks.TryGetValue(t.name, out var k)) { var was = t; r.ranks[f.name] = (x, i) => k(was, was.Count - 1 - i); } }
            foreach (var j in joints) r.joints.Add(j.Flipped());
            foreach (var m in mouths) r.mouths.Add(m.Flipped(to[m.ramp], to[m.host]));
            foreach (var x in bent) r.bent[Other(x.Key)] = x.Value; foreach (var x in outer) r.outer[Other(x.Key)] = (x.Value & 1) << 1 | x.Value >> 1; foreach (var x in stubs) r.stubs[x.Key] = x.Value; foreach (var x in looks) r.looks[x.Key] = x.Value; foreach (var x in heights) r.heights[x.Key] = x.Value; foreach (var x in stack) r.stack[x.Key] = x.Value; foreach (var x in pulled) r.pulled[Other(x.Key)] = x.Value.Flipped(); foreach (string x in can) r.can.Add(Other(x)); r.faults = faults?.ToList(); r.swapped.AddRange(swapped);
            foreach (var x in ramps) r.ramps[x.Key] = x.Value; foreach (var x in turns) r.turns[x.Key] = x.Value; foreach (var x in corners) r.corners[x.Key] = x.Value; r.carried.UnionWith(carried); r.unfit.UnionWith(unfit); foreach (var x in lies) r.lies[x.Key] = x.Value; r.moving = moving; r.malus = malus; r.low = low; r.weaves = weaves; r.three = three; r.bow = bow; r.mirror = mirror; r.legs.AddRange(legs.Select(Site.Turned)); r.roadEnds.AddRange(roadEnds.Select(s => s.Mirrored())); r.goals.AddRange(goals.Select(x => x.Mirrored())); r.locked.UnionWith(locked);
            foreach (var v in lights) r.lights.Add(new V(-v.x, v.z));
            // Who may not turn left where the exit ends may not where the entry begins: in the mirror the one is the other.
            foreach (var x in bans) r.bans.Add(new Ban { track = x.track.StartsWith("off ", StringComparison.Ordinal) ? "on " + x.track.Substring(4) : x.track.StartsWith("on ", StringComparison.Ordinal) ? "off " + x.track.Substring(3) : x.track, at = new V(-x.at.x, x.at.z), turns = x.turns, heading = Math.PI - x.heading });
            foreach (var x in over) r.over[x.Key] = x.Value;
            foreach (var x in m_Kept) r.m_Kept[Other(x.Key)] = new[] { -x.Value[1], -x.Value[0] };
            foreach (var x in m_Far) r.m_Far.Add(new Far { a = Other(x.a), b = Other(x.b), onA = new[] { -x.onA[1], -x.onA[0] }, onB = new[] { -x.onB[1], -x.onB[0] }, cutA = x.cutA, cutB = x.cutB });
            foreach (string w in ways) { int i = w.IndexOf(" to ", StringComparison.Ordinal); r.ways.Add(Other(w.Substring(i + 4)) + " to " + Other(w.Substring(0, i))); }
            return r;
        }
        /// <summary>The carriageway with the traffic of A+ is on the other side in the mirror, but it is still A+ when the highway is turned round as well.</summary>
        private static string Other(string name) => name;

        public IEnumerable<Track> Ramps => tracks.Where(t => t.kind == Kind.Ramp);
        public double Top => tracks.Where(t => t.kind != Kind.Fixed).Max(t => Enumerable.Range(0, t.Count).Max(i => Counts(t, i) ? t.y[i] - Ground(t, i) : 0));
        /// <summary>The highest road above the land as it really is.</summary>
        public double High => real == null ? Top : tracks.Where(t => t.kind != Kind.Fixed).Max(t => Enumerable.Range(0, t.Count).Max(i => Counts(t, i) ? t.y[i] - Real(t, i) : 0));
        /// <summary>How wide and how deep all ramps together are.</summary>
        public V Size { get { var q = Ramps.SelectMany(t => t.p).ToList(); return new V(q.Max(v => v.x) - q.Min(v => v.x), q.Max(v => v.z) - q.Min(v => v.z)); } }
        /// <summary>The same along and across a highway with this heading, and of the two the larger: one number for how large the interchange is.</summary>
        public double Across(double heading)
        {
            V u = V.Along(heading), r = V.Right(heading); double left = 1e9, right = -1e9, back = 1e9, front = -1e9;
            foreach (var q in Ramps.SelectMany(t => t.p)) { double x = q.Dot(r), z = q.Dot(u); left = Math.Min(left, x); right = Math.Max(right, x); back = Math.Min(back, z); front = Math.Max(front, z); }
            return Math.Max(right - left, front - back);
        }
        /// <summary>Across along the first highway: what the setting "size" steers.</summary>
        public double across;
    }

    /// <summary>What the game and good taste allow. Everything can be set by whoever asks.</summary>
    public sealed class Limits
    {
        public Limits Copy() => (Limits)MemberwiseClone();
        public double lane = 4, border = 4;
        /// <summary>Metres that a new highway or road goes on after the last thing that needs it, and whether they come down to the ground before they end (1) or may end on a bridge (0). R, 27 December 2026: shorter ends after the last ramp, so 0.</summary>
        public double leg = 30, legToGround = 0;
        /// <summary>So many metres behind the last ramp or junction a new highway or street still follows the land when it may end right there (legToGround 0). What an end is pulled further out comes on top, and the way over to another gap or out of a tunnel. It is more than the usual stub, so that the end lies as the land does.
        /// It was 500 m, and a mountain far behind the end lifted the whole interchange (owner, 29 December 2026: "this is a case of the solver looking too far out").</summary>
        public double look = 120;
        /// <summary>The joint of a ramp: a short straight at an angle from the node where the highway loses its extra lane.</summary>
        /// <summary>The bend with which the two directions of a highway go over to another gap at the end of a leg.</summary>
        public double legBend = 700;
        public double stub = 30, stubAngle = 15 * Math.PI / 180, extra = 140;
        /// <summary>The length of the extra lane after an entry. That before an exit is extra.</summary>
        public double entry = 140;
        public double rampSlope = 0.06, highwaySlope = 0.04, roadSlope = 0.06;
        public double clear = 11, clearFixed = 11, highest = 40;
        /// <summary>How deep a road may lie below the ground. From about 12 m the game makes a tunnel of it.</summary>
        public double dig = 9;
        /// <summary>So much higher, or lower, the whole interchange lies than it would by itself. See Site.Raise.</summary>
        public double raise;
        /// <summary>So many metres from the middle new roads follow the land, or 0: as far as each one needs it. See Lookout.</summary>
        public double lookout;
        /// <summary>So far it can be lowered and raised.</summary>
        public const double kLowest = -20, kHighest = 50;
        /// <summary>Which through road lies above the other, and whether the lower one is a tunnel: see Layers. 0: as the type has it.</summary>
        public double layers = 0;
        /// <summary>The longest piece of a bridge, and how far beside a road below a pillar has to stand.</summary>
        public double bridge = 80, pillar = 3.5;
        /// <summary>
        /// How far from the middle of a road its posts stand: one below the middle of a narrow road, two below a wide one (0: one). The game chooses the
        /// frame that is nearest to the road's width less 1 m, and the frame says where its posts are; it does not look at what lies below. The frame
        /// itself ends 3 m under the surface, clear of the road below. Read from the game's code and road types on 2026-12-25 (SubObjectSystem).
        /// Seen on rc7 and rc8: two lanes stand on two posts 2 m from the middle, and the game wants 3 m from the middle of a post to a road.
        /// </summary>
        public double Post(Track t, int lanes) => Post(t.kind == Kind.Road || t.level || t.street, t.width, lanes);
        /// <summary>For one direction of a two-way road, from the middle of that road.</summary>
        internal double Post(Track half) => Post(half.street, half.all, half.allLanes);
        public double Post(Bit b) => Post(b.kind == Kind.Road || b.ring || b.street, b.width, b.lanes);
        /// <summary>
        /// A street is narrower on a bridge than on the ground, because its sidewalks shrink to 3.5 m: with two lanes it has one post in the middle, with
        /// four two at 6 m, with six or eight two at 10 m. Read from the game's prefabs and AlignSystem on 2026-12-25, not seen in the game.
        /// </summary>
        private static double Post(bool street, double width, int lanes) => street ? width < 14 ? 2 : width < 20 ? 0 : width < 28 ? 6 : 10 : lanes <= 1 ? 0 : lanes == 2 ? 2 : lanes == 3 ? 4 : lanes == 4 ? 5.75 : 7.25;
        /// <summary>How wide the road of a roundabout is.</summary>
        public double ringWidth = 12;
        /// <summary>The one-way streets that a road parts into: their width and lanes, and how far beside the middle of the road its lanes of one direction lie.</summary>
        public double wayWidth = 16, wayAside = 3, wayLanes = 2;
        public double loop = 50, ramp = 65;
        /// <summary>The tightest bend that can be asked for: a road of two lanes still has a clear inner border there.</summary>
        public const double kTightest = 25;
        /// <summary>The least distance between an entry and the next exit on the same side; closer than this traffic weaves.</summary>
        public double weave = 600;
        /// <summary>
        /// How far behind a joint both roads have to stay in one piece: until their facing borders meet, and a little more. The game cuts the roads of a node
        /// back to there. When a node or a change from the ground to a bridge comes before, it refuses the joint as InvalidShape: 22 of 26 refused joints
        /// had such a change 30 to 55 m behind them, and only 5 % of the accepted ones (2026-12-25).
        /// </summary>
        public double Beside(int ramp, int host) => Apart((Width(ramp) + Width(host)) / 2);
        /// <summary>The same for two roads whose borders meet once their middles are so far apart.</summary>
        internal double Apart(double middles) => Math.Min(90, middles / Math.Sin(Math.Max(0.05, stubAngle)) + 12);
        /// <summary>The lanes of all ramps but loops: in a bend as tight as theirs two lanes side by side are slow, and beside another loop there is no room to weave.</summary>
        public double rampLanes = 1;
        internal int RampLanes => (int)rampLanes;
        /// <summary>Highways whose right lane ends as an exit, 1: the first, 2: the second, 3: both; and whether it begins again at the entry.</summary>
        public double laneDrop, laneBack = 1;
        public double Width(int lanes) => lanes * lane + border;
    }
}
