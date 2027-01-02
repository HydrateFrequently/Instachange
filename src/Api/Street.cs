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

        /// <summary>It was followed up to a place where only its type changes: see Mainline.goesOn, which says for both roads whether they go on there.</summary>
        public bool changes;

        /// <summary>A road that an interchange can take the place of: with as many lanes each way, and no tramway, which would be lost.</summary>
        public static bool Suits(Segment s) => !s.owned && !s.track && s.type.road && !s.type.highway && !s.type.oneway && s.ahead > 0 && s.ahead == s.back;

        /// <summary>A normal one-way road, that the end of a one-way street beside a highway can go on in.</summary>
        public static bool One(Segment s) => !s.owned && !s.track && s.type.road && !s.type.highway && s.type.oneway;
        /// <summary>A normal two-way road that a new one can go on from at an open end.</summary>
        public static bool Goes(Segment s) => !s.owned && !s.track && s.type.road && !s.type.highway && !s.type.oneway;

        /// <summary>From then on the highway runs through the crossing. Fails when the road does not cross it.</summary>
        public Street(ICity city, Id id, Mainline highway, string what, double far)
        {
            if (!city.Alive(id)) throw new Refusal("place", $"{what}: {id} is not there any more. Look at the area again.");
            var e = city.Segment(id); if (e == null) throw new Refusal("place", $"{what}: {id} is not a road segment."); type = e.type;
            if (!Suits(e)) throw new Refusal("place", $"{what}: {id} is a {e.type.name}. Give a normal two-way road with as many lanes in each direction, without a tramway, that is no part of a building.");
            var back = Follow(city, e, false, far, highway.goesOn); var all = Enumerable.Reverse(back).Concat(Follow(city, e, true, far, highway.goesOn).Skip(1)).ToList(); var whole = Mainline.Joined(city, all);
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
            old = Mainline.Joined(city, all.GetRange(first, last - first)); old.middle = next - first; highway.pass = new HashSet<Id>(old.edges);
            old.looseFirst = Mainline.Loose(city, old.nodes[0].Key); old.looseLast = Mainline.Loose(city, old.nodes[old.nodes.Count - 1].Key);
            // A road that ends at the far side of the highway only meets it.
            if (!old.looseFirst && here - place[first] < highway.Gap / 2 + 15 || !old.looseLast && place[last] - here < highway.Gap / 2 + 15) throw new Refusal("place", $"{what}: {id} ends at the highway and does not cross it.");
        }

        /// <summary>Follows the road as long as it stays the same, or where it goes on also as another road that suits, straight through every highway that it crosses on its level.</summary>
        private List<KeyValuePair<Segment, bool>> Follow(ICity city, Segment e, bool with, double far, bool goesOn)
        {
            var r = new List<KeyValuePair<Segment, bool>>(); bool up = with; var from = e.curve.At(0.5).Flat;
            for (int guard = 0; guard < 100; guard++)
            {
                r.Add(new KeyValuePair<Segment, bool>(e, up == with)); var node = city.Node(up ? e.end : e.start); if (node.border || (node.at.Flat - from).Length >= far) break;
                var on = node.ends.Where(x => !x.Equals(e.id)).Select(city.Segment).Where(s => s != null && !s.type.highway).ToList(); if (on.Count != 1 || !Suits(on[0]) || r.Any(x => x.Key.id.Equals(on[0].id))) break;
                if (on[0].type.name != e.type.name) { if (!Mainline.Onward(e, up, on[0], on[0].start.Equals(node.id))) break; changes = true; if (!goesOn) break; }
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

        /// <summary>The road as it runs, around the place where it crosses the highway, with distance 0 there.</summary>
        public Track Line { get { var l = old.line.Part(old.line.first, old.line.Last); l.name = "road"; l.kind = Kind.Road; l.p = l.p.Select(v => v - at).ToArray(); l.first = 0; l.first = -l.Nearest(new V()); return l; } }

        /// <summary>The road as the solver sees it, around the place where it crosses the highway: with its heights as the least, and drawn on past its ends, though only past a loose one anything can be built. land: at a place around the crossing.</summary>
        public Track Road(Func<V, double> land, double slope, double dig)
        {
            var l = old.line.Part(old.line.first, old.line.Last); l.name = "road"; l.kind = Kind.Road; l.p = l.p.Select(v => v - at).ToArray(); var t = Mainline.Longer(l, true, true, land, slope, dig); t.floor = t.y.ToArray();
            if (!old.looseFirst) t.begin = t.Nearest(old.nodes[0].Value.Flat - at); if (!old.looseLast) t.end = t.Nearest(old.nodes[old.nodes.Count - 1].Value.Flat - at); return t;
        }
    }
}
