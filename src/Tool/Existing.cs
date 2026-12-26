using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// The roads of a city as they lie there, and what each of them is: a road, a highway, a ramp, a street with one direction, or a ring. A plan knows this from its names;
    /// here it follows from how the roads run into each other. Knows nothing of the game.
    /// </summary>
    internal sealed class Streets
    {
        public enum Kind { Road, Street, Highway, Ramp, Ring }

        /// <summary>A road at a node.</summary>
        public struct Arm
        {
            public Segment road; public bool end;
            public bool Comes => !road.type.oneway || end;
            public bool Goes => !road.type.oneway || !end;
            public V Way => road.curve.Along(end ? 1 : 0) * (end ? -1 : 1);
            public Id Other => end ? road.start : road.end;
        }

        /// <summary>A highway is longer than this from where it begins to where it ends in another. A ring is not. The flyovers of a wide open Stack come to 1,900 m. The way around on the outside of a narrow Y can be longer, but has one lane.</summary>
        private const double kLong = 2000, kLongOne = 2500, kRing = 1500, kTurnsRing = 720;
        /// <summary>A road beside a highway, for traffic that leaves and comes in, can be longer: it ends in the highway in which it begins. So much further that highway may be at most.</summary>
        private const double kLongBeside = 4000, kFurther = 1.2;
        private const int kPieces = 80;

        private readonly ICity m_City;
        private readonly bool m_Whole;
        private readonly Dictionary<Id, Segment> m_Roads = new Dictionary<Id, Segment>();
        private readonly Dictionary<Id, Node> m_Nodes = new Dictionary<Id, Node>();
        private readonly Dictionary<Id, List<Arm>> m_Arms = new Dictionary<Id, List<Arm>>();
        private readonly Dictionary<Id, double> m_Lengths = new Dictionary<Id, double>();
        private readonly Dictionary<Id, int> m_Rings = new Dictionary<Id, int>();
        private readonly Dictionary<Id, Dictionary<Id, Id>> m_Pairs = new Dictionary<Id, Dictionary<Id, Id>>();
        /// <summary>Where a street with one direction begins and where it ends, by its number.</summary>
        private readonly Dictionary<int, Id[]> m_Ends = new Dictionary<int, Id[]>();
        private readonly Dictionary<Id, Tuple<Kind, int>> m_Kinds = new Dictionary<Id, Tuple<Kind, int>>();
        public readonly bool left;

        /// <summary>whole: everything is read at once, and after that the city is not needed any more. Otherwise each road is read when it is asked for.</summary>
        public Streets(ICity city, bool whole = false)
        {
            m_City = city; left = city.Left; if (!whole) return; const double far = 1e5;
            foreach (var s in city.Near(new V(-far, -far), new V(far, far))) { m_Roads[s.id] = s; foreach (var n in new[] { s.start, s.end }) if (!m_Nodes.ContainsKey(n) && city.Alive(n)) m_Nodes[n] = city.Node(n); }
            m_Whole = true;
        }

        public IEnumerable<Segment> All => m_Roads.Values;
        public Segment Road(Id id) { if (!m_Roads.TryGetValue(id, out var s) && !m_Whole) m_Roads[id] = s = m_City.Segment(id); return s; }
        public Node Node(Id id) { if (!m_Nodes.TryGetValue(id, out var n) && !m_Whole) m_Nodes[id] = n = m_City.Alive(id) ? m_City.Node(id) : null; return n; }
        public double Length(Segment s) { if (!m_Lengths.TryGetValue(s.id, out double l)) m_Lengths[s.id] = l = s.curve.Length; return l; }

        /// <summary>The roads at a node, without paths and railways.</summary>
        public List<Arm> Arms(Id node)
        {
            if (m_Arms.TryGetValue(node, out var r)) return r; m_Arms[node] = r = new List<Arm>(); var n = Node(node); if (n == null) return r;
            foreach (var id in n.ends) { var s = Road(id); if (s != null && s.type.road) r.Add(new Arm { road = s, end = s.end.Equals(node) }); }
            return r;
        }

        private static double Turn(V from, V to) => Math.Atan2(from.Cross(to), from.Dot(to)) * 180 / Math.PI;

        // ---- rings ----

        /// <summary>The number of the ring that a road belongs to, or 0. Who keeps to the inside of a ring comes back to where they were, all in gentle bends.</summary>
        private int Ring(Segment s)
        {
            if (!s.type.oneway) return 0; if (m_Rings.TryGetValue(s.id, out int known)) return known;
            var on = new List<Segment>(); double turned = 0, all = 0, length = 0; int side = left ? -1 : 1; var at = s; bool closed = false;
            while (on.Count < kPieces && length < kRing)
            {
                on.Add(at); length += Length(at); for (int i = 0; i < 6; i++) { double t = Turn(at.curve.Along(i / 6.0), at.curve.Along((i + 1) / 6.0)); turned += t; all += Math.Abs(t); }
                var arms = Arms(at.end); var from = at.curve.Along(1); double best = -1e9; Segment next = null;
                foreach (var a in arms) { if (a.end || !a.road.type.oneway) continue; double t = Turn(from, a.Way) * side; if (Math.Abs(t) < 50 && t > best) { best = t; next = a.road; } }
                if (next == null) break; turned += best * side; all += Math.Abs(best); if (next.id.Equals(s.id)) { closed = true; break; } if (on.Contains(next)) break; at = next;
            }
            bool ring = closed && length < kRing && Math.Abs(turned * side - 360) < 20 && all < kTurnsRing; int number = ring ? on.Min(x => x.id.index) : 0;
            if (ring) foreach (var x in on) m_Rings[x.id] = number; else m_Rings[s.id] = 0; return number;
        }

        // ---- what runs on as what ----

        /// <summary>For each road at a node the one that it runs on as, where there is one.</summary>
        private Dictionary<Id, Id> Pairs(Id node)
        {
            if (m_Pairs.TryGetValue(node, out var r)) return r; m_Pairs[node] = r = new Dictionary<Id, Id>(); var arms = Arms(node); var fits = new List<Tuple<double, Segment, Segment>>(); bool two = arms.Any(a => !a.road.type.oneway);
            foreach (var a in arms) foreach (var b in arms)
            {
                if (a.road == b.road || !a.Comes || !b.Goes || a.road.type.oneway != b.road.type.oneway) continue; double off = Math.Abs(Turn(a.Way * -1, b.Way)); int ring = Ring(a.road);
                if (ring != 0 && ring == Ring(b.road)) off = 0; else if (arms.Count > 2 && (off > 50 || two && a.road.type.oneway)) continue; // where a road crosses, ramps end
                fits.Add(Tuple.Create(off + 12 * Math.Abs(a.road.type.lanes - b.road.type.lanes) + (a.road.type.highway != b.road.type.highway ? 30 : 0) + (a.road.type.name != b.road.type.name ? 3 : 0) + (Ring(a.road) != Ring(b.road) ? 200 : 0), a.road, b.road));
            }
            foreach (var f in fits.OrderBy(f => f.Item1)) if (!r.ContainsKey(f.Item2.id) && !r.ContainsKey(f.Item3.id)) { r[f.Item2.id] = f.Item3.id; r[f.Item3.id] = f.Item2.id; }
            return r;
        }

        /// <summary>The road that this one runs on as behind a node, or null.</summary>
        public Segment On(Segment s, Id node) => Pairs(node).TryGetValue(s.id, out var id) ? Road(id) : null;

        /// <summary>What a road is, and a number that all pieces of the same one share.</summary>
        public Kind Of(Segment s, out int number)
        {
            if (m_Kinds.TryGetValue(s.id, out var known)) { number = known.Item2; return known.Item1; }
            number = Ring(s); if (number != 0) { m_Kinds[s.id] = Tuple.Create(Kind.Ring, number); return Kind.Ring; }
            // All pieces from where it begins to where it ends. Ways through the whole city end after a while, but then all of the pieces get one number.
            var on = new List<Segment> { s }; var had = new HashSet<Id> { s.id }; var ends = new List<Id>();
            foreach (bool forward in new[] { false, true })
            {
                var at = s; var node = forward ? s.end : s.start;
                while (true) { var next = On(at, node); if (next == null) { ends.Add(node); break; } if (!had.Add(next.id)) break; on.Add(next); node = next.start.Equals(node) ? next.end : next.start; at = next; }
            }
            var kind = Kind.Road;
            if (s.type.oneway)
            {
                bool highway = on.Any(x => x.type.highway); double length = on.Sum(Length);
                bool meets = ends.Any(n => Arms(n).Any(a => !had.Contains(a.road.id) && (highway || a.road.type.highway)));
                kind = meets && length < (on.All(x => x.type.lanes == 1) ? kLongOne : kLong) || length < kLongBeside && Beside(ends, had, length * kFurther) ? Kind.Ramp : highway ? Kind.Highway : Kind.Street;
            }
            number = on.Min(x => x.id.index); if (kind == Kind.Street && ends.Count == 2) m_Ends[number] = ends.ToArray(); foreach (var x in on) m_Kinds[x.id] = Tuple.Create(kind, number); return kind;
        }
        public Kind Of(Segment s) => Of(s, out _);

        /// <summary>Whether another highway runs from where a road begins to where it ends. ends: those two places. own: its pieces. most: how long the highway is at most.</summary>
        private bool Beside(List<Id> ends, HashSet<Id> own, double most)
        {
            if (ends.Count < 2) return false;
            foreach (var a in Arms(ends[0]))
            {
                if (a.end || !a.road.type.highway || !a.road.type.oneway || own.Contains(a.road.id)) continue; var at = a.road;
                for (double left = most; at != null && !own.Contains(at.id) && (left -= Length(at)) > 0; at = On(at, at.end)) if (at.end.Equals(ends[1])) return true;
            }
            return false;
        }

        /// <summary>Whether two streets that meet at a node are the two directions of one road that parts and closes again: each begins where the other one ends, as at a diverging diamond.</summary>
        private bool Parted(List<Arm> arms)
        {
            var on = new HashSet<int>(); foreach (var a in arms) if (a.road.type.oneway) { if (Of(a.road, out int number) != Kind.Street) return false; on.Add(number); }
            return on.Count == 2 && on.All(m_Ends.ContainsKey) && m_Ends[on.First()][0].Equals(m_Ends[on.Last()][1]) && m_Ends[on.First()][1].Equals(m_Ends[on.Last()][0]) && !m_Ends[on.First()][0].Equals(m_Ends[on.First()][1]) && m_Ends[on.First()].All(n => Arms(n).Any(a => !a.road.type.oneway));
        }

        /// <summary>
        /// Whether a node is a junction of an interchange that gets rules: where ramps, a ring or one side of a highway meet something. Left out are the game's own roundabouts, which are
        /// a single node, and level crossings.
        /// </summary>
        public bool Junction(Id node)
        {
            var n = Node(node); if (n == null || n.border || n.roundabout) return false; var arms = Arms(node); if (arms.Count < 3 || arms.Any(a => a.road.track && !a.road.type.road)) return false;
            foreach (var id in n.ends) { var s = Road(id); if (s != null && !s.type.road && s.track) return false; }
            return Parted(arms) || arms.Any(a => { var k = Of(a.road); return k == Kind.Ramp || k == Kind.Ring || k == Kind.Highway && arms.Any(b => !b.road.type.oneway); });
        }
    }

    /// <summary>
    /// An interchange that is already in the city, whoever built it, with the traffic rules that it would have had from a plan. Beginning at one road it follows every ramp from junction to
    /// junction, and roads and highways as long as the next ramp is near.
    /// </summary>
    internal sealed class Existing
    {
        /// <summary>How far a road and a highway are followed to the next ramp, and how many pieces one interchange may have at most.</summary>
        private const double kNext = 500, kNextOnHighway = 1300;
        private const int kMost = 1200;

        /// <summary>Its roads as a plan, whose names say what each of them is.</summary>
        public readonly Drawn plan = new Drawn();
        public Rules rules { get; private set; }
        public readonly HashSet<Id> junctions = new HashSet<Id>();
        /// <summary>The numbers of its ramps and rings in the plan, to be shown.</summary>
        public readonly List<int> ramps = new List<int>();

        /// <summary>The interchange that a road belongs to, or null when there is none near.</summary>
        public static Existing At(Streets city, Id road)
        {
            var s = city.Road(road); if (s == null || !s.type.road) return null; var e = new Existing(); e.Grow(city, new[] { Tuple.Create(s, s.start), Tuple.Create(s, s.end) }); return e.Draw(city, null);
        }

        /// <summary>Every interchange of the city. A junction that belongs to two of them only counts for the first.</summary>
        public static List<Existing> All(Streets city, Func<bool> stop = null)
        {
            var r = new List<Existing>(); var done = new HashSet<Id>();
            foreach (var s in city.All.Where(s => s.type.road && s.type.oneway).OrderBy(s => s.id.index).ToList()) foreach (var n in new[] { s.start, s.end })
            {
                if (stop != null && stop()) return r; if (done.Contains(n) || !city.Junction(n)) continue; var e = new Existing(); e.Grow(city, new[] { Tuple.Create(s, n) }); var had = e.Draw(city, done); done.Add(n); if (had == null) continue;
                done.UnionWith(had.junctions); r.Add(had);
            }
            return r;
        }

        private readonly Dictionary<Id, Segment> m_In = new Dictionary<Id, Segment>();

        private void Grow(Streets city, IEnumerable<Tuple<Segment, Id>> from)
        {
            var left = new Dictionary<Tuple<Id, Id>, double>(); var next = new Queue<Tuple<Segment, Id, double>>();
            Action<Segment, Id, double> go = (s, n, far) => { var key = Tuple.Create(s.id, n); if (left.TryGetValue(key, out double was) && was >= far || m_In.Count >= kMost && !m_In.ContainsKey(s.id)) return; left[key] = far; m_In[s.id] = s; next.Enqueue(Tuple.Create(s, n, far)); };
            foreach (var f in from) go(f.Item1, f.Item2, 1);
            while (next.Count > 0)
            {
                var t = next.Dequeue(); var s = t.Item1; var n = t.Item2; var kind = city.Of(s); bool ramp = kind == Streets.Kind.Ramp || kind == Streets.Kind.Ring; double far = ramp ? 1 : t.Item3 - city.Length(s) / (kind == Streets.Kind.Highway ? kNextOnHighway : kNext); if (far < 0) continue;
                if (city.Junction(n)) { if (junctions.Add(n)) foreach (var a in city.Arms(n)) go(a.road, a.Other, 1); continue; }
                var on = city.On(s, n); if (on != null) go(on, on.start.Equals(n) ? on.end : on.start, far);
            }
            // Where two of its roads meet, all others that meet them there belong to the picture too.
            var open = new Queue<Id>(m_In.Values.SelectMany(s => new[] { s.start, s.end }).GroupBy(n => n).Where(g => g.Count() > 1).Select(g => g.Key)); var had = new HashSet<Id>();
            while (open.Count > 0) { var n = open.Dequeue(); if (!had.Add(n)) continue; foreach (var a in city.Arms(n)) if (!m_In.ContainsKey(a.road.id)) { m_In[a.road.id] = a.road; if (city.Arms(a.Other).Count(b => m_In.ContainsKey(b.road.id)) > 1) open.Enqueue(a.Other); } }
        }

        private Existing Draw(Streets city, HashSet<Id> done)
        {
            var numbers = new Dictionary<Id, int>(); var ids = new List<Id>(); var types = new Dictionary<string, RoadType>();
            Func<Id, P, int> at = (id, p) => { if (!numbers.TryGetValue(id, out int i)) { numbers[id] = i = plan.nodes.Count; ids.Add(id); plan.nodes.Add(new Drawn.Joint { at = city.Node(id)?.at ?? p }); } return i; };
            foreach (var s in m_In.Values.OrderBy(s => s.id.index))
            {
                var kind = city.Of(s, out int number); if (kind == Streets.Kind.Ramp || kind == Streets.Kind.Ring) ramps.Add(plan.roads.Count); types[s.type.name] = s.type;
                plan.roads.Add(new Drawn.Road { prefab = s.type.name, track = kind.ToString().ToLowerInvariant() + " " + number, from = at(s.start, s.curve.a), to = at(s.end, s.curve.d), curve = new[] { s.curve.a, s.curve.b, s.curve.c, s.curve.d } });
            }
            if (done != null) junctions.ExceptWith(done); if (junctions.Count == 0 || !m_In.Values.Any(s => city.Of(s) == Streets.Kind.Ramp)) return null;
            rules = Rules.Of(plan, name => types[name], city.left, n => junctions.Contains(ids[n])); return this;
        }
    }
}
