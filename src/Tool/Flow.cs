using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// How the junctions of one interchange work together. Where ramps fill the road between two junctions with traffic lights, as at a diamond, both get
    /// one round of lights: whatever stops between them is followed by a green light that empties it. The green times fit the lanes, and the lanes
    /// for a turn begin where drivers can still choose. Works on Rules, knows nothing of the game: src/Mod/RulesSystem.cs sets it. See docs/movements.md.
    /// </summary>
    internal sealed class Flow
    {
        /// <summary>One time of a round. For each junction the number of its own phase, and how Traffic Manager is to time it.</summary>
        public sealed class Stage
        {
            public int[] phase;
            /// <summary>The next one has to follow, because this one leaves cars standing between the junctions.</summary>
            public bool linked;
            /// <summary>Seconds of green, at least and at most.</summary>
            public int least, most;
            /// <summary>Seconds of green for each car that passes in a second. The green light lasts while more pass than that asks for.</summary>
            public double stretch;
            /// <summary>What one lane with waiting cars counts, and one crosswalk with people, when the next stage is chosen. With all of them waiting every stage counts the same.</summary>
            public double cars, walks;
        }

        /// <summary>Junctions that share one round of lights, or one alone.</summary>
        public sealed class Group { public List<Rules.Meeting> members; public List<Stage> stages; }

        /// <summary>The road from one junction with lights to the next: it leaves the first on arm out and comes to the second on arm into.</summary>
        internal sealed class Between { public Rules.Meeting from, to; public int out_, into; public double length; }

        /// <summary>Junctions farther apart than this, in metres of road, go on their own.</summary>
        private const double kFar = 400;
        /// <summary>Cars that pass in a second for each lane with a green light, metres of road for each car that stands, metres that a junction takes from the road between, and metres a second for cars and for people.</summary>
        private const double kRate = 0.5, kCar = 8, kInside = 20, kDrive = 14, kWalk = 1.4;
        /// <summary>One lane, in metres; how long a whole round may last, in seconds; and the seconds that Traffic Manager gives on top of the least.</summary>
        private const double kLane = 3; private const int kRound = 120, kEnd = 4, kLeast = 3;
        /// <summary>The longest green for a turn across the other direction where no ramp waits: whoever drives straight on beside it would hold it for the full time, and the other direction stands.</summary>
        private const int kTurn = 15;
        private const Rules.Turn kAll = Rules.Turn.Left | Rules.Turn.Right | Rules.Turn.Straight;

        public readonly List<Group> groups = new List<Group>();
        private readonly Rules m_Rules; private readonly Drawn m_Plan; private readonly bool m_Left;
        internal readonly List<Between> m_Between = new List<Between>();

        public Flow(Rules rules, Drawn plan, bool left)
        {
            m_Rules = rules; m_Plan = plan; m_Left = left; var lit = rules.meetings.Where(m => m.phases != null).ToList();
            foreach (var m in lit) for (int i = 0; i < m.arms.Count; i++) { var b = Next(m, i); if (b != null) m_Between.Add(b); }
            var open = new List<Rules.Meeting>(lit);
            while (open.Count > 0)
            {
                var near = new List<Rules.Meeting> { open[0] }; for (int k = 0; k < near.Count; k++) foreach (var b in m_Between.Where(b => b.from == near[k] && !near.Contains(b.to))) near.Add(b.to);
                open.RemoveAll(near.Contains); var one = near.Count > 1 ? Together(near) : null; if (one != null) groups.Add(one); else groups.AddRange(near.Select(Alone));
            }
        }

        // ---- the road between ----

        /// <summary>Along the road on arm i to the next junction with lights, over those without. Null when there is none, or it is far.</summary>
        private Between Next(Rules.Meeting m, int i)
        {
            var from = m; int out_ = i; double length = 0;
            for (int guard = 0; guard < m_Plan.roads.Count; guard++)
            {
                var a = m.arms[i]; if (a.road < 0 || !a.Two) return null; var r = m_Plan.roads[a.road]; length += new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]).Length; if (length > kFar) return null;
                int there = a.starts ? r.to : r.from; m = m_Rules.all.First(x => x.node == there); if (m.arms.Count > 2 && !m_Rules.meetings.Contains(m)) return null; int into = m.arms.FindIndex(x => x.road == a.road && x.starts != a.starts); if (m == from) return null;
                if (m.phases != null) return new Between { from = from, to = m, out_ = out_, into = into, length = length };
                var on = Enumerable.Range(0, m.arms.Count).Where(j => j != into && m.arms[j].Two).ToList(); if (on.Count != 1) return null; i = on[0];
            }
            return null;
        }

        // ---- lights ----

        private static bool Full(Rules.Phase p, int i) => p.go[i] == kAll;
        /// <summary>Whether the way from arm i to arm j has a green light in this phase.</summary>
        internal static bool Green(Rules.Meeting m, Rules.Phase p, int i, int j) => m.may[i, j] && p.go[i] != Rules.Turn.None && (Full(p, i) || !Turns(m, i).Contains(j));
        /// <summary>The ramps that arm i turns onto across the other direction, where it has to wait for a green light of its own.</summary>
        internal static List<int> Turns(Rules.Meeting m, int i) => m.phases == null || !m.phases.Any(p => p.go[i] != Rules.Turn.None && !Full(p, i)) ? new List<int>() : Enumerable.Range(0, m.arms.Count).Where(j => m.may[i, j] && !m.arms[j].Two && Rules.Across(m.arms[i], m.arms[j], m.left)).ToList();
        private static bool Empties(Rules.Meeting m, Rules.Phase p, int i) => Enumerable.Range(0, m.arms.Count).All(j => !m.may[i, j] || Green(m, p, i, j));

        /// <summary>First roads, then ramps, then people alone: so that the junctions do the same at the same time.</summary>
        private static int Kind(Rules.Meeting m, Rules.Phase p) => Enumerable.Range(0, m.arms.Count).Any(i => m.arms[i].Two && p.go[i] != Rules.Turn.None) ? 0 : p.go.Any(g => g != Rules.Turn.None) ? 1 : 2;

        /// <summary>A round for one junction: its own phases, in its own time.</summary>
        public static Group Alone(Rules.Meeting m)
        {
            var g = new Group { members = new List<Rules.Meeting> { m }, stages = Enumerable.Range(0, m.phases.Count).Select(k => new Stage { phase = new[] { k } }).ToList() }; Time(g, new List<Between>()); return g;
        }

        /// <summary>
        /// One round for all of them. Null when a junction has no phase that empties the roads between, and when no ramp leads onto those: then there is
        /// room enough, and in the model of tests/Api/FlowTest.cs traffic waits less when each junction keeps its own time.
        /// </summary>
        private Group Together(List<Rules.Meeting> members)
        {
            var between = m_Between.Where(b => members.Contains(b.from) && members.Contains(b.to)).ToList(); var empty = new int[members.Count]; var own = new List<int>[members.Count];
            for (int k = 0; k < members.Count; k++)
            {
                var m = members[k]; var inner = between.Where(b => b.to == m).Select(b => b.into).ToList(); empty[k] = m.phases.FindIndex(p => inner.All(i => Empties(m, p, i))); if (empty[k] < 0) return null;
                own[k] = Enumerable.Range(0, m.phases.Count).Where(p => p != empty[k]).ToList();
            }
            var g = new Group { members = members, stages = new List<Stage>() };
            var kinds = Enumerable.Range(0, 3).Select(kind => members.Select((m, k) => own[k].Where(p => Kind(m, m.phases[p]) == kind).ToList()).ToList()).ToList(); var many = kinds.Select(x => x.Max(y => y.Count)).ToList();
            // With only two turns to choose from, the ramps are always followed by the road and what empties it: they need no time of their own for that.
            bool two = many[0] == 1 && many[1] == 1 && many[2] == 0;
            for (int kind = 0; kind < 3; kind++)
            {
                var mine = kinds[kind];
                for (int n = 0; n < many[kind]; n++)
                {
                    var s = new Stage { phase = mine.Select((x, k) => n < x.Count ? x[n] : empty[k]).ToArray() }; g.stages.Add(s);
                    if (!(two && kind == 1 && g.stages.Any(x => x.linked)) && between.Any(b => Standing(g, s, b) > 0)) { s.linked = true; g.stages.Add(new Stage { phase = (int[])empty.Clone() }); }
                }
            }
            if (!g.stages.Any(s => between.Any(b => { int f = members.IndexOf(b.from); return Kind(b.from, b.from.phases[s.phase[f]]) == 1 && Standing(g, s, b) > 0; }))) return null;
            if (g.stages.Count > 16) return null; // more than Traffic Manager has
            Time(g, between); return g;
        }

        /// <summary>How many lanes of cars come into the road between and have to stop at its other end.</summary>
        private static double Standing(Group g, Stage s, Between b)
        {
            int f = g.members.IndexOf(b.from), t = g.members.IndexOf(b.to); Rules.Phase here = b.from.phases[s.phase[f]], there = b.to.phases[s.phase[t]]; if (Empties(b.to, there, b.into)) return 0;
            double come = Enumerable.Range(0, b.from.arms.Count).Where(i => Green(b.from, here, i, b.out_)).Sum(i => Lanes(b.from, i, b.out_)); return there.go[b.into] == Rules.Turn.None ? come : Math.Min(come, 0.5); // only those who turn there
        }

        /// <summary>The lanes on which traffic from arm i can go to arm j.</summary>
        internal static int Lanes(Rules.Meeting m, int i, int j) { var a = m.arms[i]; var turns = Turns(m, i); int own = turns.Count > 0 ? Own(a.lanes, turns.Max(k => m.arms[k].lanes)) : 0; return turns.Contains(j) ? Math.Max(1, own) : a.lanes - own; }

        private static void Time(Group g, List<Between> between)
        {
            int full = Math.Max(20, Math.Min(40, kRound / g.stages.Count(s => g.members.Select((m, k) => m.phases[s.phase[k]]).Any(p => p.go.Any(x => x != Rules.Turn.None))))); var one = g.members[0]; bool ramps = g.members.Count > 1 || one.arms.Any(a => a.comes && !a.Two);
            for (int n = 0; n < g.stages.Count; n++)
            {
                int most = !ramps && Enumerable.Range(0, one.arms.Count).Any(i => one.arms[i].lanes > 1 && Full(one.phases[g.stages[n].phase[0]], i) && Turns(one, i).Count > 0) ? kTurn : full;
                var s = g.stages[n]; double cross = 0, busy = 0, all = 0; int walks = 0; bool after = n > 0 && g.stages[n - 1].linked;
                for (int k = 0; k < g.members.Count; k++)
                {
                    var m = g.members[k]; var p = m.phases[s.phase[k]];
                    for (int i = 0; i < m.arms.Count; i++)
                    {
                        if (p.walk[i]) { walks++; cross = Math.Max(cross, m.arms[i].lanes * (m.arms[i].Two ? 2 : 1) * kLane / kWalk); }
                        var to = Enumerable.Range(0, m.arms.Count).Where(j => Green(m, p, i, j)).ToList(); if (to.Count == 0) continue;
                        var turns = Turns(m, i); double lanes = m.arms[i].lanes - (turns.Count > 0 && !to.Any(turns.Contains) ? m.arms[i].lanes - to.Max(j => Lanes(m, i, j)) : 0); busy = Math.Max(busy, lanes); all += lanes;
                    }
                }
                s.least = Math.Max(kLeast, (int)Math.Ceiling(cross) - kEnd); s.cars = all > 0 ? 1 / all : 1; s.walks = walks > 0 ? 1.0 / walks : 1;
                if (after) s.least = Math.Max(s.least, Math.Min(10, (int)Math.Ceiling(between.Max(b => b.length) / kDrive) + 2 - kEnd)); // time to get there
                if (busy == 0) { s.most = s.least + kEnd; s.stretch = 1; continue; }
                double fits = most; foreach (var b in between) { double stand = Standing(g, s, b); if (stand > 0) fits = Math.Min(fits, Math.Max(0, b.length - kInside) / kCar * (stand < 1 ? 1 : b.to.arms[b.into].lanes) / (stand * kRate)); }
                s.most = Math.Max(s.least + kEnd, (int)fits); s.stretch = Math.Round(s.most / (kRate * busy), 1);
            }
        }

        // ---- lanes ----

        /// <summary>How many of the lanes of a road are only for a turn that has a green light of its own: none when there is just one lane.</summary>
        private static int Own(int lanes, int ramp) => lanes < 2 ? 0 : Math.Min(ramp, lanes >= 4 ? 2 : 1);

        /// <summary>For arm i of a junction whether its turn across the other direction gets lanes of its own.</summary>
        public bool Apart(Rules.Meeting m, int i) => Turns(m, i).Count > 0;

        /// <summary>For arm j of a junction how many lanes, from the middle of the road, only lead to a turn at the next lights. Who comes from a ramp stays out of them.</summary>
        public int Kept(Rules.Meeting m, int j) { var b = Next(m, j); if (b == null) return 0; var turns = Turns(b.to, b.into); return turns.Count == 0 ? 0 : Own(b.to.arms[b.into].lanes, turns.Max(k => b.to.arms[k].lanes)); }

        /// <summary>
        /// Sorts the lanes at a junction, after Rules.Tidy: a turn with a green light of its own has its own lanes, so that who waits for it blocks nobody,
        /// and from a ramp one gets beside the lanes that only turn at the next lights. Returns null when there is nothing to change.
        /// </summary>
        public static List<Rules.Link> Sort(IList<Rules.Link> links, IList<Rules.Arm> arms, int[] comes, int[] goes, bool[] apart, int[] kept, bool left)
        {
            var r = links.ToList(); Func<int, int, int> side = (k, n) => left ? n - 1 - k : k; // to and from a count that begins at the middle of the road
            for (int i = 0; i < arms.Count; i++)
            {
                if (!apart[i]) continue; Func<Rules.Link, bool> turns = l => l.from == i && !arms[l.to].Two && Rules.Across(arms[i], arms[l.to], left); if (!r.Any(turns)) continue; int ramp = r.First(turns).to, own = Own(comes[i], goes[ramp]); if (own == 0) continue;
                var on = r.Where(l => l.from == i && !turns(l)).ToList(); if (!on.Any(l => side(l.lane, comes[i]) >= own)) continue; // nobody else would get on
                foreach (var l in on.Where(l => side(l.lane, comes[i]) < own)) { r.Remove(l); if (!r.Any(o => o.from == i && o.to == l.to)) r.Add(new Rules.Link(i, side(own, comes[i]), l.to, l.into, l.rare)); }
                r.RemoveAll(l => turns(l) && side(l.lane, comes[i]) >= own); for (int k = 0; k < own; k++) if (!r.Any(l => l.from == i && l.lane == side(k, comes[i]))) r.Add(new Rules.Link(i, side(k, comes[i]), ramp, side(k, goes[ramp])));
            }
            for (int i = 0; i < arms.Count; i++) for (int j = 0; j < arms.Count; j++)
            {
                if (arms[i].Two || !arms[j].Two || kept[j] == 0 || !Rules.Across(arms[i], arms[j], left)) continue; var from = r.Where(l => l.from == i && l.to == j).OrderBy(l => side(l.lane, comes[i])).ToList(); int first = Math.Min(kept[j], goes[j] - from.Count); if (first <= 0) continue;
                for (int k = 0; k < from.Count; k++) { int at = side(from[k].into, goes[j]); r.Remove(from[k]); r.Add(new Rules.Link(i, from[k].lane, j, side(Math.Max(at, first + k), goes[j]), from[k].rare)); }
            }
            return r.Count == links.Count && links.All(r.Contains) ? null : r;
        }
    }
}
