using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// The city with one difference: two two-way highways that run side by side are the two directions of one highway. The owner drew a highway that way (29 December 2026), and an interchange that took the place of
    /// one of them had the other in its way. Each is read as the one-way type with as many lanes, with its traffic on the right side of the pair, and that is how the interchange builds it again.
    /// A two-way highway alone stays what it is.
    /// </summary>
    internal sealed class Paired : ICity
    {
        /// <summary>From and up to so many metres apart they are a pair, so far apart in height, and so much in one direction, as the cosine.</summary>
        private const double kLeast = 8, kMost = 40, kHigh = 6, kAlong = 0.94, kAhead = 10, kSame = 5;
        private readonly ICity m_City; private readonly Dictionary<Id, Segment> m_Known = new Dictionary<Id, Segment>(); private readonly HashSet<Id> m_Turned = new HashSet<Id>();
        private Paired(ICity city) { m_City = city; }
        public static Paired Of(ICity city) => city as Paired ?? new Paired(city);

        /// <summary>A place on a road as the city has it, or back again: one that is read against its line counts from its other end.</summary>
        public double Place(Id id, double t) { Segment(id); return m_Turned.Contains(id) ? 1 - t : t; }

        public Segment Segment(Id id) => m_Known.TryGetValue(id, out var s) ? s : As(m_City.Segment(id));
        public List<Segment> Near(V from, V to) => m_City.Near(from, to).Select(As).ToList();

        private Segment As(Segment s)
        {
            if (s == null || s.owned || !s.type.highway || !s.Both) return s; if (m_Known.TryGetValue(s.id, out var was)) return was;
            var r = s; if (Beside(s, out bool turned) && m_City.Cheap().FirstOrDefault(k => k.highway && k.oneway && k.lanes == s.type.lanes) is RoadType one)
            {
                var c = s.curve; r = new Segment { id = s.id, start = turned ? s.end : s.start, end = turned ? s.start : s.end, type = one, curve = turned ? new Curved(c.d, c.c, c.b, c.a) : c, owned = s.owned, track = s.track, width = s.width }; if (turned) m_Turned.Add(s.id);
            }
            return m_Known[s.id] = r;
        }

        /// <summary>Whether exactly one such highway runs beside this one. turned: then the traffic of this side of the pair runs against its line. The middle of the road tells, or a place nearer to an end where the other one is shorter.</summary>
        private bool Beside(Segment s, out bool turned)
        {
            turned = false;
            foreach (double part in new[] { 0.5, 0.2, 0.8 })
            {
                var at = s.curve.At(part); V way = s.curve.Along(part), far = new V(kMost, kMost); var there = new List<double>();
                foreach (var o in m_City.Near(at.Flat - far, at.Flat + far))
                {
                    if (o.id.Equals(s.id) || o.owned || !o.type.highway || !o.Both || o.type.lanes != s.type.lanes || o.curve.Distance(at.Flat, out double t) > kMost) continue;
                    // Two that were drawn by hand are never quite parallel, so the nearest place of the other one lies a little ahead or behind. The next piece of this one lies only ahead.
                    var p = o.curve.At(t); V off = p.Flat - at.Flat; double right = off.Dot(V.Right(Math.Atan2(way.z, way.x)));
                    if (Math.Abs(right) < kLeast || Math.Abs(off.Dot(way)) > kAhead || Math.Abs(o.curve.Along(t).Dot(way)) < kAlong || Math.Abs(p.y - at.y) > kHigh) continue;
                    if (!there.Any(x => Math.Abs(x - right) < kSame)) there.Add(right); // two pieces of the other one, where they meet
                }
                if (there.Count > 1) return false; if (there.Count == 0) continue;
                // With traffic on the right the other direction lies to the left.
                turned = there[0] > 0 != Left; return true;
            }
            return false;
        }

        public int Number => m_City.Number; public bool Left => m_City.Left; public bool Alive(Id id) => m_City.Alive(id); public Node Node(Id id) => m_City.Node(id);
        public List<Curved> Wires(V from, V to) => m_City.Wires(from, to); public List<Curved> Buried(V from, V to) => m_City.Buried(from, to); public double Ground(V p) => m_City.Ground(p); public double? Water(V p) => m_City.Water(p);
        public IReadOnlyList<RoadType> Roads => m_City.Roads; public RoadType Named(string name, out bool locked) => m_City.Named(name, out locked); public TurnFlags Turns => m_City.Turns;
    }
}
