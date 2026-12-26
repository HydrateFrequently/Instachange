using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// A normal two-way road that crosses a highway already, on the same level or on a bridge: an interchange takes the place of the crossing and joins the road on both
    /// sides. On the same level the road and the highway share nodes, and there both are followed as if the other was not there.
    /// </summary>
    internal sealed class Street
    {
        /// <summary>How far the road is drawn on, straight, past its ends: only where it ends loosely anything can be built there.</summary>
        private const double kOn = 1200;
        /// <summary>How far from the crossing the road and the highway may still share a node of it, besides the gap of the highway.</summary>
        private const double kShared = 40;
        /// <summary>The highway and the road cross at 45 degrees at least.</summary>
        private const double kSlant = 0.71;

        public readonly RoadType type;
        /// <summary>The road as far as it runs freely, and the place where it crosses the middle of the highway.</summary>
        public readonly Old old;
        public readonly V at;
        /// <summary>Its direction there.</summary>
        public readonly double heading;
        /// <summary>The number of its first node behind the crossing.</summary>
        public readonly int middle;
        /// <summary>Whether nothing else is at its first and at its last node, so that a new road may go on from there.</summary>
        public readonly bool looseFirst, looseLast;

        /// <summary>A road that an interchange can take the place of: with as many lanes each way, and no tramway, which would be lost.</summary>
        public static bool Suits(Segment s) => !s.owned && !s.track && s.type.road && !s.type.highway && !s.type.oneway && s.ahead > 0 && s.ahead == s.back;

        /// <summary>From then on the highway runs through the crossing. Fails when the road does not cross it.</summary>
        public Street(ICity city, Id id, Mainline highway, string what, double far)
        {
            if (!city.Alive(id)) throw new Refusal("place", $"{what}: {id} is not there any more. Look at the area again.");
            var e = city.Segment(id); if (e == null) throw new Refusal("place", $"{what}: {id} is not a road segment."); type = e.type;
            if (!Suits(e)) throw new Refusal("place", $"{what}: {id} is a {e.type.name}. Give a normal two-way road with as many lanes in each direction, without a tramway, that is no part of a building.");
            var back = Follow(city, e, false, far); var all = Enumerable.Reverse(back).Concat(Follow(city, e, true, far).Skip(1)).ToList(); var whole = Mainline.Joined(city, all);
            highway.pass = new HashSet<Id>(whole.edges); var ways = highway.Ways.Select(w => highway.Line(w, far)).ToList();

            // Where it crosses the middle of the highway, the place that is nearest to the road that was given.
            var line = highway.Middle(ways, city.Left); double near = 1e9, course = 0; bool found = false;
            for (int i = 1; i < whole.line.Count; i++) for (int k = 1; k < line.Count; k++)
            {
                if (!Cross(whole.line.p[i - 1], whole.line.p[i], line.p[k - 1], line.p[k], out var x)) continue; double d = e.curve.Distance(x, out _); if (d >= near) continue;
                double h = whole.line.heading[i], g = line.heading[k]; if (Math.Abs(Math.Cos(h - g)) > kSlant) continue; near = d; at = x; course = h; found = true;
            }
            if (!found) throw new Refusal("place", $"{what}: {id} does not cross the highway at an angle that an interchange can have.");
            heading = course;

            // It ends before the next highway, and before it meets this one again.
            double here = whole.line.Nearest(at), shared = (highway.Gap + kShared) * 1.4; var own = new HashSet<Id>(ways.SelectMany(w => w.nodes).Select(n => n.Key));
            var place = whole.nodes.Select(n => whole.line.Nearest(n.Value.Flat)).ToList(); Func<int, bool> ends = i => city.Node(whole.nodes[i].Key).ends.Any(x => city.Segment(x)?.type.highway == true) && !(own.Contains(whole.nodes[i].Key) && Math.Abs(place[i] - here) < shared);
            int next = place.FindIndex(s => s > here); if (next < 1) throw new Refusal("place", $"{what}: {id} ends at the highway and does not cross it.");
            int first = next - 1, last = next; while (first > 0 && !ends(first)) first--; while (last < place.Count - 1 && !ends(last)) last++;
            old = Mainline.Joined(city, all.GetRange(first, last - first)); middle = next - first; highway.pass = new HashSet<Id>(old.edges);
            looseFirst = Loose(city, old.nodes[0].Key); looseLast = Loose(city, old.nodes[old.nodes.Count - 1].Key);
            // A road that ends at the far side of the highway only meets it.
            if (!looseFirst && here - place[first] < highway.Gap / 2 + 15 || !looseLast && place[last] - here < highway.Gap / 2 + 15) throw new Refusal("place", $"{what}: {id} ends at the highway and does not cross it.");
        }

        private static bool Loose(ICity city, Id node) { var n = city.Node(node); return !n.border && n.ends.Count == 1; }

        /// <summary>Follows the road as long as it stays the same, straight through every highway that it crosses on its level.</summary>
        private static List<KeyValuePair<Segment, bool>> Follow(ICity city, Segment e, bool with, double far)
        {
            var r = new List<KeyValuePair<Segment, bool>>(); bool up = with; var from = e.curve.At(0.5).Flat;
            for (int guard = 0; guard < 100; guard++)
            {
                r.Add(new KeyValuePair<Segment, bool>(e, up == with)); var node = city.Node(up ? e.end : e.start); if (node.border || (node.at.Flat - from).Length >= far) break;
                var on = node.ends.Where(x => !x.Equals(e.id)).Select(city.Segment).Where(s => s != null && !s.type.highway).ToList(); if (on.Count != 1 || on[0].type.name != e.type.name || !Suits(on[0]) || r.Any(x => x.Key.id.Equals(on[0].id))) break;
                e = on[0]; up = e.start.Equals(node.id);
            }
            return r;
        }

        /// <summary>Where two straight pieces cross.</summary>
        internal static bool Cross(V a, V b, V c, V d, out V at)
        {
            V u = b - a, v = d - c; double det = u.Cross(v); at = a; if (Math.Abs(det) < 1e-9) return false;
            double x = (c - a).Cross(v) / det, y = (c - a).Cross(u) / det; at = a + u * x; return x >= 0 && x <= 1 && y >= 0 && y <= 1;
        }

        /// <summary>The road as the solver sees it, around the place where it crosses the highway: with its heights as the least, and drawn on past its ends. land: at a place around the crossing.</summary>
        public Track Road(Func<V, double> land, double slope, double dig)
        {
            var l = old.line; var p = l.p.Select(v => v - at).ToList(); var y = l.y.ToList(); int n = (int)(kOn / 5);
            foreach (bool start in new[] { true, false })
            {
                V u = V.Along(l.heading[start ? 0 : l.Count - 1]) * (start ? -5 : 5);
                for (int i = 0; i < n; i++)
                {
                    // Up and down with the land, as steep as a road may be, and never so deep that it would be a tunnel.
                    int k = start ? 0 : p.Count - 1; V q = p[k] + u; double g = land(q), h = Math.Max(g - dig, Math.Max(y[k] - slope * 5, Math.Min(y[k] + slope * 5, g)));
                    if (start) { p.Insert(0, q); y.Insert(0, h); } else { p.Add(q); y.Add(h); }
                }
            }
            var t = Track.Through("road", Kind.Road, p, 5, y); t.first = -t.Nearest(new V()); t.floor = t.y.ToArray();
            if (!looseFirst) t.begin = t.Nearest(old.nodes[0].Value.Flat - at); if (!looseLast) t.end = t.Nearest(old.nodes[old.nodes.Count - 1].Value.Flat - at); return t;
        }
    }
}
