using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// The traffic rules that go with a plan. The game lets traffic turn from every road into every other one at a junction. What each ramp is for is
    /// known from the plan, so this works out for every junction which ways are meant, who gives way, how the traffic lights go round and how fast a
    /// ramp can be driven. It holds for every type and size, and for both sides of traffic. Knows nothing of the game: src/Mod/RulesSystem.cs sets it.
    /// </summary>
    internal sealed class Rules
    {
        /// <summary>How the names of roads begin that are no ramps. The last two are only in a city that is there (see Existing).</summary>
        private static readonly string[] s_Through = { "road", "frontage", "second street", "between", "highway", "street" };

        /// <summary>A road where it meets a node.</summary>
        public sealed class Arm
        {
            /// <summary>Its number in the plan, or -1 for the roads that were there before.</summary>
            public int road;
            public bool starts;
            public string track;
            /// <summary>Away from the node: where it begins, and where it is some way out. The second tells the sides of roads that begin side by side.</summary>
            public V way, lean;
            /// <summary>Whether traffic comes to the node on it, and leaves on it.</summary>
            public bool comes, goes;
            /// <summary>Its lanes in one direction: those that come to the node where it has both.</summary>
            public int lanes;
            /// <summary>Those that leave it. A two-way highway can have more lanes one way.</summary>
            public int leaving;
            public bool Two => comes && goes;
            public bool Ramp => track != null && !Main && !Ring && !s_Through.Any(n => track.StartsWith(n, StringComparison.Ordinal));
            public bool Main => track != null && track.Length > 1 && track[0] >= 'A' && track[0] <= 'Z' && (track[1] == '+' || track[1] == '-');
            /// <summary>One direction of a road that has parted into two one-way streets.</summary>
            public bool Street => !Two && track != null && !Ramp && !Main && !Ring && road >= 0 && !track.StartsWith("highway", StringComparison.Ordinal);
            public bool Ring => track != null && (track.StartsWith("ring", StringComparison.Ordinal) || track.StartsWith("dogbone", StringComparison.Ordinal));
        }

        public enum Way { None, First, Yield, Stop }
        [Flags] public enum Turn { None = 0, Left = 1, Right = 2, Straight = 4 }

        /// <summary>One green light: for each arm the turns that may go, and the arms where people may cross the road.</summary>
        public sealed class Phase { public Turn[] go; public bool[] walk; }

        public sealed class Meeting
        {
            public int node;
            /// <summary>Traffic keeps left.</summary>
            public bool left;
            public readonly List<Arm> arms = new List<Arm>();
            /// <summary>may[i, j]: from arm i to arm j is a way that is meant. Without a road one way or the other it is false.</summary>
            public bool[,] may;
            /// <summary>Who gives way, for each arm on which traffic comes. All None where nobody has to.</summary>
            public Way[] gives;
            /// <summary>The order of the traffic lights where the game's own would let traffic cross that should not, or null.</summary>
            public List<Phase> phases;
            /// <summary>A junction with a road that has both directions: there the game allows more than is meant.</summary>
            public bool Junction => Crosses || arms.Count > 2 && arms.Any(a => a.Two) || arms.Count > 1 && arms[arms.Count - 1].road < 0 && arms.Count(a => a.road >= 0) > 1;
            /// <summary>The game's own rules are not enough here: it would allow ways that are not meant, or nobody would know who goes first. Where one-way roads part and join with all their lanes going on, they are.</summary>
            public bool Needs => Junction || gives != null && gives.Any(g => g != Way.None);
            /// <summary>Two one-way streets cross here and are two directions of one road, as at a diverging diamond: everybody goes straight on.</summary>
            public bool Crosses;
            /// <summary>Only traffic lights help here when no other rule can be set: a ramp ends across a road, and the game would let the road wait for it.</summary>
            public bool lamps;
            /// <summary>No way that is meant crosses another here, as at every entry of a ring. The game puts traffic lights on it all the same when a road with four lanes or more meets it. With lamps as well: they go when signs can be set instead.</summary>
            public bool calm;
        }

        /// <summary>From one lane to another. Lanes are counted from the left as the driver sees them, on each arm those that come and those that go for themselves.</summary>
        public struct Link
        {
            public int from, lane, to, into;
            /// <summary>What the game marks as a way that traffic only takes when it has to.</summary>
            public bool rare;
            public Link(int from, int lane, int to, int into, bool rare = false) { this.from = from; this.lane = lane; this.to = to; this.into = into; this.rare = rare; }
            public override string ToString() => $"{from}.{lane}>{to}.{into}{(rare ? "?" : "")}";
        }

        public readonly List<Meeting> meetings = new List<Meeting>();
        /// <summary>Also those that get no rules, because the road only passes there or somebody else set them.</summary>
        internal List<Meeting> all;
        /// <summary>For each road of the plan the turns that are not meant at its end and at its start, where the game can forbid them.</summary>
        public Turn[] banTo, banFrom;
        /// <summary>For each road of the plan how fast its bends can be driven, in km/h, or 0 when it needs no limit.</summary>
        public int[] speeds;

        /// <summary>How the junctions work together: one round of lights, its times, and the lanes that lead there.</summary>
        public Flow flow;

        private readonly bool m_Left;
        private readonly Drawn m_Plan;
        private Func<int, bool> m_There;
        private Turn Near => m_Left ? Turn.Left : Turn.Right;

        /// <summary>The nodes that get traffic lights, and those that lose what the game puts there. The preview and Build both go by this. rules: or null. realistic, tidy: as the player has set them. lanes: the Traffic mod is there and sets who gives way.</summary>
        public static void Lamps(Drawn plan, Rules rules, bool realistic, bool tidy, bool lanes, out HashSet<int> lit, out HashSet<int> dark)
        {
            lit = new HashSet<int>(plan.lights); dark = new HashSet<int>(plan.dark); if (rules == null || !realistic) return;
            if (!lanes) lit.UnionWith(rules.meetings.Where(m => m.lamps).Select(m => m.node)); if (tidy) dark.UnionWith(rules.meetings.Where(m => m.calm && (lanes || !m.lamps)).Select(m => m.node));
        }

        /// <summary>Everything for a plan. type: the road types by name; left: traffic keeps left. there: for roads that are there already, which nodes get rules; the others only lead on.</summary>
        public static Rules Of(Drawn plan, Func<string, RoadType> type, bool left, Func<int, bool> there = null)
        {
            var r = new Rules(plan, left) { m_There = there }; var types = plan.roads.Select(x => type(x.prefab)).ToList(); r.Meet(types); r.Mean(); r.all = r.meetings.ToList(); if (there != null) r.meetings.RemoveAll(m => !there(m.node)); r.Forbid(); r.GiveWay(); r.Light(); r.Calm(types); r.Speed(types); r.flow = new Flow(r, plan, left); return r;
        }

        private Rules(Drawn plan, bool left) { m_Plan = plan; m_Left = left; }

        private static Curved Line(Drawn.Road r) => new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]);
        private static V One(V v) { double l = v.Length; return l < 1e-6 ? new V(0, 1) : v * (1 / l); }

        /// <summary>Where a curve is some metres from one of its ends, as a direction from there.</summary>
        public static V Lean(Curved c, bool starts, double far = 25) { double l = c.Length, t = l > far ? far / l : 1; return One(c.At(starts ? t : 1 - t).Flat - (starts ? c.a : c.d).Flat); }

        private void Meet(List<RoadType> types)
        {
            for (int n = 0; n < m_Plan.nodes.Count; n++)
            {
                var m = new Meeting { node = n, left = m_Left };
                for (int i = 0; i < m_Plan.roads.Count; i++)
                {
                    var r = m_Plan.roads[i]; if (r.from != n && r.to != n) continue; bool one = types[i] == null || types[i].oneway, starts = r.from == n; var c = Line(r);
                    m.arms.Add(new Arm { road = i, starts = starts, track = r.track, way = c.Along(starts ? 0 : 1) * (starts ? 1 : -1), lean = Lean(c, starts), comes = !one || !starts, goes = !one || starts, lanes = Math.Max(1, types[i] == null ? 1 : one ? types[i].lanes : r.Lanes(types[i], starts)), leaving = Math.Max(1, types[i] == null ? 1 : one ? types[i].lanes : r.Lanes(types[i], !starts)) });
                }
                if (m.arms.Count == 0) continue;
                if (m_Plan.nodes[n].joins != null) { var v = new V(0, 0); foreach (var a in m.arms) v = v - a.way; m.arms.Add(new Arm { road = -1, way = One(v), lean = One(v), comes = true, goes = true, lanes = 1, leaving = 1 }); }
                m.Crosses = (m_There == null || m_There(n)) && m.arms.Count == 4 && m.arms.All(a => a.Street) && m.arms.Count(a => a.comes) == 2; m.may = new bool[m.arms.Count, m.arms.Count]; m.gives = new Way[m.arms.Count]; meetings.Add(m);
            }
        }

        /// <summary>By how much one turns from arm i to arm j, in degrees: above 0 to the left.</summary>
        public static double Angle(Arm i, Arm j) { var h = i.way * -1; return Math.Atan2(h.Cross(j.way), h.Dot(j.way)) * 180 / Math.PI; }
        /// <summary>To which side arm j leads, also when both begin in one direction.</summary>
        private static double Side(Arm i, Arm j) { var h = i.way * -1; double a = Angle(i, j); return Math.Abs(a) > 21 ? a : Math.Atan2(h.Cross(j.lean), h.Dot(j.lean)) * 180 / Math.PI; }

        /// <summary>Whether who turns from arm i to arm j has to cross the other direction.</summary>
        internal static bool Across(Arm i, Arm j, bool left) => Side(i, j) > 0 == !left;

        // ---- what is meant ----

        /// <summary>
        /// Every way is meant, except turning round, crossing from one ramp to another, and turns that lead where another ramp leads better: the right
        /// turn has a ramp for right turns. The sharpest go first, and nothing goes that somebody needs to get from one road to another.
        /// </summary>
        private void Mean()
        {
            foreach (var m in meetings)
                for (int i = 0; i < m.arms.Count; i++) for (int j = 0; j < m.arms.Count; j++) { var a = m.arms[i]; var b = m.arms[j]; m.may[i, j] = a.comes && b.goes && i != j && !(a.Main && b.Main && a.track != b.track) && !Against(a, b); }
            var need = m_There == null ? null : Reached(); var spare = new List<Tuple<double, Meeting, int, int>>();
            foreach (var m in meetings.Where(m => m.Junction && m.arms.Any(a => a.Two) && (m_There == null || m_There(m.node)))) Each(m, (i, j) =>
            {
                Arm a = m.arms[i], b = m.arms[j]; if (a.Two || b.Two || !(a.Ramp && b.Ramp) && (m_There == null || a.Ring || b.Ring || Math.Abs(Angle(a, b)) < 150)) return;
                // A plan has a better way for everybody. In a city it may be the only one from a highway to another, but nobody turns round for that.
                if (m_There == null || Math.Abs(Angle(a, b)) >= 150) { if (Others(m, i, j)) m.may[i, j] = false; } else spare.Add(Tuple.Create(Math.Abs(Angle(a, b)), m, i, j));
            });
            // Where a road parts into two one-way streets nobody turns round, and where these cross everybody goes straight on.
            foreach (var m in meetings.Where(m => m.Junction && (m_There == null || m_There(m.node)))) Each(m, (i, j) => { Arm a = m.arms[i], b = m.arms[j]; if (a.Street && b.Street && a.track != b.track && (m.Crosses ? Math.Abs(Angle(a, b)) > 27 : Math.Abs(Angle(a, b)) >= 150) && Others(m, i, j)) m.may[i, j] = false; });
            Drop(spare, need); need = need ?? Reached(); spare.Clear();
            foreach (var m in meetings.Where(m => m.Junction && (m_There == null || m_There(m.node)))) Each(m, (i, j) =>
            {
                Arm a = m.arms[i], b = m.arms[j]; if (!(a.Ramp && b.Two || a.Two && b.Ramp)) return;
                double turn = Angle(a, b); spare.Add(Tuple.Create(Math.Round(Math.Abs(turn) / 10) * 10 + (turn > 0 == !m_Left ? 1 : 0), m, i, j)); // of two alike the one across the other direction goes
            });
            Drop(spare, need);
        }

        /// <summary>Takes these ways out, the first number first, except those without which somebody no longer gets where they got before, or a ramp leads nowhere: with loops in all corners one could also go round three of them.</summary>
        private void Drop(List<Tuple<double, Meeting, int, int>> ways, HashSet<string> need)
        {
            foreach (var s in ways.OrderByDescending(s => s.Item1)) { if (!Others(s.Item2, s.Item3, s.Item4)) continue; s.Item2.may[s.Item3, s.Item4] = false; if (!need.IsSubsetOf(Reached())) s.Item2.may[s.Item3, s.Item4] = true; }
        }

        /// <summary>Between a ramp and the other direction of a road that has both: that is turning round, and nobody does it there, also where there is no other way to go. On a highway of a plan any turn against the traffic counts.</summary>
        internal static bool Against(Arm a, Arm b) => (a.Two && b.Ramp && !b.Two || a.Ramp && !a.Two && b.Two) && Math.Abs(Angle(a, b)) > (a.Main || b.Main ? 90 : 150);

        private static void Each(Meeting m, Action<int, int> f) { for (int i = 0; i < m.arms.Count; i++) for (int j = 0; j < m.arms.Count; j++) if (m.may[i, j]) f(i, j); }
        /// <summary>Whether traffic from arm i can go anywhere else than to arm j, and arm j is reached from elsewhere.</summary>
        private static bool Others(Meeting m, int i, int j) => Enumerable.Range(0, m.arms.Count).Any(k => k != j && m.may[i, k]) && Enumerable.Range(0, m.arms.Count).Any(k => k != i && m.may[k, j]);

        /// <summary>From which ends of the plan one gets to which others. Turning round, back on the same highway or road, is left out.</summary>
        internal HashSet<string> Reached()
        {
            var at = meetings.ToDictionary(m => m.node); Func<Meeting, bool> end = m => m.arms.Count(a => a.road >= 0) == 1 || m.arms.Any(a => a.road < 0); var r = new HashSet<string>();
            foreach (var from in meetings.Where(end)) foreach (var first in from.arms.Where(a => a.road >= 0 && a.goes))
            {
                var seen = new HashSet<Tuple<int, bool>>(); var next = new Queue<Tuple<int, bool>>(); Action<Arm> go = a => { var t = Tuple.Create(a.road, a.starts); if (seen.Add(t)) next.Enqueue(t); }; go(first);
                while (next.Count > 0)
                {
                    var t = next.Dequeue(); var road = m_Plan.roads[t.Item1]; var m = at[t.Item2 ? road.to : road.from]; int i = m.arms.FindIndex(a => a.road == t.Item1 && a.starts != t.Item2);
                    if (end(m)) { if (m != from && !(m_There == null ? Back(first.track, road.track) : Home(first, m.arms[i]))) r.Add($"{from.node} {first.track} > {m.node} {road.track}"); continue; }
                    for (int j = 0; j < m.arms.Count; j++) if (m.may[i, j]) go(m.arms[j]);
                }
            }
            return r;
        }

        internal static bool Back(string a, string b) => a.Length > 1 && b.Length > 1 && a[0] == b[0] && (a[1] == '+' && b[1] == '-' || a[1] == '-' && b[1] == '+');

        /// <summary>The same without names: one leaves beside where one came in, in the opposite direction.</summary>
        private bool Home(Arm from, Arm to)
        {
            V a = m_Plan.nodes[from.starts ? m_Plan.roads[from.road].from : m_Plan.roads[from.road].to].at.Flat, b = m_Plan.nodes[to.starts ? m_Plan.roads[to.road].from : m_Plan.roads[to.road].to].at.Flat, d = b - a;
            return from.way.Dot(to.way) > 0.7 && Math.Abs(d.Dot(from.way)) < 400 && Math.Abs(d.Cross(from.way)) < 100;
        }

        // ---- in the game's own terms ----

        /// <summary>What the game takes a turn for (NetUtils.IsTurn), with everything that it could be where that is close.</summary>
        internal static Turn Kind(double angle)
        {
            double a = Math.Abs(angle); var side = angle > 0 ? Turn.Left : Turn.Right; return a > 165 ? Turn.Left | Turn.Right : a > 27 ? side : a > 15 ? side | Turn.Straight : Turn.Straight;
        }

        /// <summary>The game can only forbid all left turns of a road, all right turns, or straight on. Turning round counts as a turn across the other direction.</summary>
        private void Forbid()
        {
            banTo = new Turn[m_Plan.roads.Count]; banFrom = new Turn[m_Plan.roads.Count];
            foreach (var m in meetings.Where(m => m.Junction && m.arms.All(a => a.road >= 0)))
            {
                // Ramps along a road that has both directions end in line with its lanes: there straight on is no turn, and turning round is one.
                var both = m.arms.Where(a => a.Two).ToList(); bool beside = both.Count == 2 && both[0].way.Dot(both[1].way) < -0.89 && m.arms.All(a => Math.Abs(a.way.Dot(both[0].way)) > 0.89);
                for (int i = 0; i < m.arms.Count; i++)
                {
                    var a = m.arms[i]; if (!a.comes) continue; Turn meant = Turn.None, not = Turn.None; Func<Arm, bool> twin = x => !beside && m.arms.Any(o => o != x && o.way.Dot(x.way) > 0.89);
                    for (int j = 0; j < m.arms.Count; j++) if (m.arms[j].goes) { var k = i == j ? (m_Left ? Turn.Right : Turn.Left) : Kind(Angle(a, m.arms[j])); if (m.may[i, j]) meant |= twin(a) || twin(m.arms[j]) ? Turn.Left | Turn.Right | Turn.Straight : beside ? k | (a.Two || Aside(a, m.arms[j]) == Turn.None ? Aside(a, m.arms[j]) : Turn.Left | Turn.Right) : k; else not |= k; } // where two run side by side the game may see a turn; a ramp in the middle ends beside the road's end, and there the way on can be a turn round to either side
                    if (meant == Turn.None) continue; if (a.starts) banFrom[a.road] = not & ~meant; else banTo[a.road] = not & ~meant;
                }
            }
        }

        /// <summary>So far to the side of a road's middle a ramp ends in line with its lanes, in metres. At 10 m, in the middle of a single point, the game sees a turn although both go the same way.</summary>
        private const double kInLine = 7;

        /// <summary>The turn that the game sees from arm i to arm j when j begins well to one side of where i ends.</summary>
        private Turn Aside(Arm i, Arm j) { var h = i.way * -1; double off = h.Cross(End(j) - End(i)); return Math.Abs(off) < kInLine ? Turn.None : off > 0 ? Turn.Left : Turn.Right; }
        private V End(Arm a) { var c = m_Plan.roads[a.road].curve; return (a.starts ? c[0] : c[3]).Flat; }

        // ---- who gives way ----

        private static readonly double kSteep = Math.Cos(60 * Math.PI / 180);

        /// <summary>
        /// Who runs through goes first: the highway before the ramps, a ring before everything that enters it. Everything else gives way, as the Vienna
        /// Conventions have it. A stop sign belongs where drivers can't see far enough, which a plan doesn't know, so there is none. Where a lane begins
        /// for the ramp nobody has to wait. docs/movements.md names the law behind each rule.
        /// </summary>
        private void GiveWay()
        {
            foreach (var m in meetings)
            {
                if (m_Plan.lights.Contains(m.node) || m.arms.Any(a => a.road < 0)) continue;
                var through = m.arms.Where(a => a.comes && m.arms.Any(b => b != a && b.goes && b.track == a.track)).ToList(); if (through.Count == 0 || through.Select(a => a.track).Distinct().Count() > 1) continue; string track = through[0].track;
                var comes = m.arms.Where(a => a.comes && a.track != track).ToList(); if (comes.Count == 0) continue; bool two = through.Any(a => a.Two), ring = through[0].Ring;
                if (!two && !ring && m.arms.Where(a => a.goes).Sum(a => a.leaving) >= m.arms.Where(a => a.comes).Sum(a => a.lanes)) continue;
                if (m_There != null && !two && through[0].Ramp && comes.All(a => a.lanes >= through[0].lanes)) continue; // two ramps alike become one, and which of them runs on is only a guess
                foreach (var a in comes) { bool steep = two && Math.Abs(a.way.Dot(through[0].way)) < kSteep; m.gives[m.arms.IndexOf(a)] = Way.Yield; m.lamps |= steep; }
                foreach (var a in through) m.gives[m.arms.IndexOf(a)] = Way.First;
            }
        }

        // ---- traffic lights ----

        /// <summary>
        /// Where a road turns onto a ramp across its other direction, those who turn get a green light of their own. When both directions turn, each has
        /// its own. Ramps go last, together where their ways do not cross, which is so when there are ramps from two sides that both turn.
        /// </summary>
        private void Light()
        {
            foreach (var m in meetings)
            {
                int n = m.arms.Count; if (m.Crosses) { Cross(m); continue; } var roads = Enumerable.Range(0, n).Where(i => m.arms[i].Two).ToList(); if (roads.Count != 2 || !m.Junction || m.arms.Any(a => a.road < 0)) continue;
                var ramps = Enumerable.Range(0, n).Where(i => m.arms[i].comes && !m.arms[i].Two).ToList();
                Func<int, int, bool> across = (i, j) => m.may[i, j] && !m.arms[j].Two && Side(m.arms[i], m.arms[j]) > 0 == !m_Left; var turn = roads.Where(i => Enumerable.Range(0, n).Any(j => across(i, j))).ToList(); if (turn.Count == 0) continue;
                const Turn all = Turn.Left | Turn.Right | Turn.Straight; var green = new List<Turn[]>(); Func<IEnumerable<int>, Turn, Turn[]> only = (on, what) => { var g = new Turn[n]; foreach (int i in on) g[i] = what; return g; };
                if (turn.Count == 1) { green.Add(only(roads, Turn.Straight | Near)); green.Add(only(turn, all)); } else foreach (int i in roads) green.Add(only(new[] { i }, all));
                if (turn.Count == 2) { if (ramps.Count > 0) green.Add(only(ramps, all)); } else foreach (int i in ramps)
                {
                    // A ramp that only turns to the near side is in the way of one direction. The other one drives on.
                    var g = only(new[] { i }, all); if (!Enumerable.Range(0, n).Any(j => across(i, j) || m.may[i, j] && !m.arms[j].Two)) foreach (int k in roads.Where(k => !Enumerable.Range(0, n).Any(j => m.may[i, j] && m.may[k, j]))) if (!Enumerable.Range(0, n).Any(j => m.may[i, j] && across(k, j))) g[k] = Turn.Straight | Near; green.Add(g);
                }
                m.phases = green.Select(g => new Phase { go = g, walk = Enumerable.Range(0, n).Select(k => g[k] == Turn.None && !Enumerable.Range(0, n).Any(i => g[i] != Turn.None && m.may[i, k] && Math.Abs(Angle(m.arms[i], m.arms[k])) < 27)).ToArray() }).ToList();
                // Nobody may wait for ever. A crossing without a time of its own goes with the ramps that turn into it, or gets a light for people alone.
                for (int k = 0; k < n; k++) if (!m.phases.Any(p => p.walk[k])) { var p = m.phases.FirstOrDefault(q => ramps.Any(i => q.go[i] != Turn.None) && roads.All(i => q.go[i] == Turn.None) && !ramps.Contains(k)); if (p != null) p.walk[k] = true; }
                if (Enumerable.Range(0, n).Any(k => !m.phases.Any(p => p.walk[k]))) m.phases.Add(new Phase { go = new Turn[n], walk = Enumerable.Repeat(true, n).ToArray() });
            }
        }

        /// <summary>Two streets cross: each has its green light, and meanwhile people walk across the other one.</summary>
        private static void Cross(Meeting m)
        {
            int n = m.arms.Count; m.phases = Enumerable.Range(0, n).Where(i => m.arms[i].comes).Select(i => new Phase { go = Enumerable.Range(0, n).Select(k => k == i ? Turn.Left | Turn.Right | Turn.Straight : Turn.None).ToArray(), walk = Enumerable.Range(0, n).Select(k => k != i && !m.may[i, k]).ToArray() }).ToList();
        }

        private void Calm(List<RoadType> types)
        {
            foreach (var m in meetings.Where(m => m.arms.Count > 2 && m.phases == null && !m_Plan.lights.Contains(m.node) && m.arms.All(a => a.road >= 0) && m.arms.Any(a => types[a.road] != null && !types[a.road].highway)))
            {
                m.calm = true; Each(m, (i, j) => { Arm a = m.arms[i], b = m.arms[j]; if (a.Two != b.Two && m.arms.Count(x => x.Two) > 1 && Side(a, b) > 0 == !m_Left) m.calm = false; });
            }
        }

        // ---- bends ----

        /// <summary>The speeds that the game has signs for, as far as bends need them, in km/h, and how much a sign has to take off to be worth it.</summary>
        private static readonly int[] s_Signs = { 30, 40, 50, 60, 80 };
        private const int kWorth = 10;

        /// <summary>The speed at which a car is pushed aside with about 0.22 g, as ramps are signed: 40 in a bend of 60 m, 60 in one of 130 m.</summary>
        internal static int Fast(double radius) => s_Signs.OrderBy(s => Math.Abs(s - 5.3 * Math.Sqrt(radius))).First();

        private void Speed(List<RoadType> types)
        {
            speeds = new int[m_Plan.roads.Count];
            for (int i = 0; i < speeds.Length; i++)
            {
                var r = m_Plan.roads[i]; var a = new Arm { track = r.track }; if (!a.Ramp && !a.Ring || types[i] != null && !types[i].oneway) continue;
                double tight = Radius(Line(r)); if (tight < 400) speeds[i] = Fast(tight);
            }
        }

        /// <summary>The tightest bend that lasts for some metres.</summary>
        internal static double Radius(Curved c)
        {
            const int n = 12; double l = c.Length, r = 1e9; if (l < 1) return r; double step = Math.Max(1, Math.Min(n, Math.Ceiling(10 / (l / n))));
            for (int i = 0; i + step <= n; i++) { V a = c.Along(i / (double)n), b = c.Along((i + step) / n); double turn = Math.Abs(Math.Atan2(a.Cross(b), a.Dot(b))); double long_ = (c.At((i + step) / n).Flat - c.At(i / (double)n).Flat).Length; if (turn > 1e-6) r = Math.Min(r, long_ / turn); }
            return r;
        }

        /// <summary>Whether a sign helps on a road with this limit.</summary>
        public static bool Slower(int speed, double limit) => speed > 0 && speed <= limit - kWorth;

        // ---- lane by lane ----

        /// <summary>
        /// The game's own connections of lanes at a junction, without those that are not meant: straight on each lane keeps to itself, and a ramp has the
        /// lane beside it on the road, in and out. A lane that would lead nowhere goes on in its place. Returns null when there is nothing to change.
        /// </summary>
        public static List<Link> Tidy(IList<Link> links, IList<Arm> arms, Func<int, int, bool> may, int[] comes, int[] goes)
        {
            var r = links.Where(l => may(l.from, l.to)).Distinct().ToList();
            Func<Link, bool> ends = l => { double s = Side(arms[l.from], arms[l.to]); return s > 0; };
            // From a lane to one road only the best way: not a rare one beside a usual one, and in the same place, counted from the side to which it turns.
            foreach (var g in r.GroupBy(l => Tuple.Create(l.from, l.lane, l.to)).Where(g => g.Count() > 1).ToList())
            {
                bool left = ends(g.First()), twin = arms[g.Key.Item1].Two && arms[g.Key.Item3].Two; var best = g.OrderBy(l => l.rare ? 1 : 0).ThenBy(l => left && !twin ? Math.Abs(l.into - l.lane) : Math.Abs((goes[l.to] - l.into) - (comes[l.from] - l.lane))).First();
                foreach (var l in g) if (!l.Equals(best)) r.Remove(l);
            }
            // Into a lane of a ramp only from the lane beside it, as long as the others lead somewhere else.
            foreach (var g in r.Where(l => !arms[l.to].Two).GroupBy(l => Tuple.Create(l.from, l.to, l.into)).Where(g => g.Count() > 1).ToList())
            {
                bool left = ends(g.First()); var best = g.OrderBy(l => left ? l.lane : -l.lane).First(); foreach (var l in g) if (!l.Equals(best) && r.Any(o => o.from == l.from && o.lane == l.lane && o.to != l.to)) r.Remove(l);
            }
            // Off a ring only from its outer lane: from the others one would cross those who go on beside.
            foreach (var l in r.Where(l => arms[l.from].Ring && !arms[l.to].Ring && l.lane != (ends(l) ? 0 : comes[l.from] - 1)).ToList()) if (r.Any(o => o.from == l.from && o.lane == l.lane && o.to != l.to) && r.Any(o => o.from == l.from && o.lane != l.lane && o.to == l.to)) r.Remove(l);
            // A rare way that crosses to a lane which has its own traffic, as long as another one leads there.
            foreach (var l in r.Where(l => l.rare).ToList()) if (r.Any(o => o.from == l.from && o.to == l.to && !o.Equals(l)) && r.Any(o => o.from == l.from && o.lane == l.lane && !o.Equals(l)) && r.Any(o => o.to == l.to && o.into == l.into && !o.Equals(l))) r.Remove(l);
            // The game calls a turn of more than 139 degrees, as from the road back onto a loop, turning round, and that is rare for it. A way that is meant and has no other lane is a usual one.
            for (int i = 0; i < r.Count; i++) if (r[i].rare && !r.Any(o => !o.rare && o.from == r[i].from && o.to == r[i].to)) r[i] = new Link(r[i].from, r[i].lane, r[i].to, r[i].into);
            // Every lane leads on.
            for (int i = 0; i < arms.Count; i++) for (int k = 0; k < comes[i]; k++)
            {
                if (!links.Any(l => l.from == i && l.lane == k) || r.Any(l => l.from == i && l.lane == k)) continue;
                int to = Enumerable.Range(0, arms.Count).Where(j => goes[j] > 0 && may(i, j)).OrderBy(j => Math.Abs(Angle(arms[i], arms[j]))).DefaultIfEmpty(-1).First(); if (to < 0) return null; // cannot be told: leave it to the game
                bool left = Side(arms[i], arms[to]) > 0; int into = arms[i].Two && arms[to].Two || !left ? goes[to] - (comes[i] - k) : k; r.Add(new Link(i, k, to, Math.Max(0, Math.Min(goes[to] - 1, into))));
            }
            // Lanes that lead to the same road each get a lane of their own there, as long as it has as many.
            for (int i = 0; i < arms.Count; i++) for (int j = 0; j < arms.Count; j++)
            {
                var on = r.Where(l => l.from == i && l.to == j).OrderBy(l => l.lane).ToList(); int n = on.Count; if (n < 2 || n > goes[j] || on.Select(l => l.lane).Distinct().Count() < n || on.Select(l => l.into).Distinct().Count() == n) continue;
                int first = Enumerable.Range(0, goes[j] - n + 1).OrderBy(f => Enumerable.Range(0, n).Sum(k => Math.Abs(f + k - on[k].into))).First(); for (int k = 0; k < n; k++) { r.Remove(on[k]); r.Add(new Link(i, on[k].lane, j, first + k, on[k].rare)); }
            }
            return r.Count == links.Count && links.All(r.Contains) ? null : r;
        }
    }
}
