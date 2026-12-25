using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>One carriageway that is there: its roads in the direction of its traffic, and the nodes between them. Its line is around the crossing, as the solver sees it.</summary>
    internal sealed class Old
    {
        public readonly List<Id> edges = new List<Id>();
        public readonly List<KeyValuePair<Id, P>> nodes = new List<KeyValuePair<Id, P>>();
        public Track line;
    }

    /// <summary>An existing highway around a place on it: both carriageways, followed along the way as far as needed.</summary>
    internal sealed class Mainline
    {
        public sealed class Way { public Segment edge; public double t; public P at; }

        public Way mine, twin;
        public V centre, dir;
        public Way[] Ways => new[] { mine, twin };
        private readonly ICity m_City;

        /// <summary>Between the middles of the two carriageways.</summary>
        public double Gap => (mine.at.Flat - twin.at.Flat).Length;

        /// <summary>what: how the question calls it. Fails when it is no highway with two one-way carriageways.</summary>
        public Mainline(ICity city, Id id, double t, string what)
        {
            m_City = city;
            if (!city.Alive(id)) throw new Refusal("place", $"{what}: {id} is not there any more. Look at the area again.");
            var e = city.Segment(id); if (e == null) throw new Refusal("place", $"{what}: {id} is not a road segment.");
            if (e.owned) throw new Refusal("place", $"{what}: {id} is part of a building.");
            if (!e.type.highway) throw new Refusal("place", $"{what}: {id} is a {e.type.name}, not a highway. Give a highway segment.");
            if (!e.type.oneway || e.type.lanes < 1) throw new Refusal("place", $"{what}: {id} is a {e.type.name}. The highway needs two one-way carriageways.");
            mine = new Way { edge = e, t = t, at = e.curve.At(t) }; dir = e.curve.Along(t);
            twin = Opposite() ?? throw new Refusal("place", $"{what}: no carriageway in the other direction within 70 m of {id}. An interchange needs both; build the other one first.");
            centre = (mine.at.Flat + twin.at.Flat) * 0.5;
        }

        /// <summary>The nearest one-way highway beside it, with traffic the other way.</summary>
        private Way Opposite()
        {
            Way best = null; double near = 70; var at = mine.at; var far = new V(near, near);
            foreach (var e in m_City.Near(at.Flat - far, at.Flat + far))
            {
                if (e.owned || !e.type.highway || !e.type.oneway) continue;
                double d = e.curve.Distance(at.Flat, out double t); if (d >= near || d < 1 || e.curve.Along(t).Dot(dir) > -0.94) continue;
                var p = e.curve.At(t); if (Math.Abs((p.Flat - at.Flat).Dot(dir)) > 10 || Math.Abs(p.y - at.y) > 6) continue; // beside it, and not a ramp passing over
                near = d; best = new Way { edge = e, t = t, at = p };
            }
            return best;
        }

        /// <summary>
        /// Follows a carriageway from the middle, with its traffic or against it, to the first node that is at least so far away in that direction: only
        /// whole segments are replaced. The end of the highway, a ramp, a junction or the edge of the map ends it before that.
        /// </summary>
        private List<Segment> Follow(Way w, bool with, double far)
        {
            var r = new List<Segment>(); var e = w.edge; bool up = with; var way = w.edge.curve.Along(w.t) * (with ? 1 : -1);
            for (int guard = 0; guard < 60; guard++)
            {
                r.Add(e); var node = m_City.Node(up ? e.end : e.start);
                if (node.border || node.ends.Count != 2 || (node.at.Flat - centre).Dot(way) >= far) break;
                var next = m_City.Segment(node.ends[0].Equals(e.id) ? node.ends[1] : node.ends[0]);
                // Two one-way roads that both begin or both end at a node are no highway that goes on.
                if (next == null || next.owned || !next.type.highway || !next.type.oneway || (up ? !next.start.Equals(node.id) : !next.end.Equals(node.id))) break;
                if (r.Any(x => x.id.Equals(next.id))) break; // a ring
                e = next;
            }
            return r;
        }

        /// <summary>A carriageway as far as it runs freely, in places of the city.</summary>
        public Old Line(Way w, double far)
        {
            var back = Follow(w, false, far); var on = Follow(w, true, far); var old = new Old(); var pts = new List<P>();
            foreach (var e in Enumerable.Reverse(back).Concat(on.Skip(1)))
            {
                if (old.nodes.Count == 0) old.nodes.Add(Place(e.start)); old.nodes.Add(Place(e.end)); old.edges.Add(e.id);
                for (int i = pts.Count == 0 ? 0 : 1; i <= 12; i++) pts.Add(e.curve.At(i / 12.0));
            }
            old.line = Track.Through("", Kind.Main, pts.Select(p => p.Flat).ToList(), 5, pts.Select(p => p.y).ToList());
            return old;
        }

        private KeyValuePair<Id, P> Place(Id node) => new KeyValuePair<Id, P>(node, m_City.Node(node).at);
    }
}
