using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// Finds out which roads of the city now are the ones that carried a median from the Median Controller mod before something was built or taken back. That mod knows roads by
    /// their entity, and an interchange replaces even the parts of a road that it leaves as they were. So they are found by where they run. Knows nothing of the game or of that mod.
    /// </summary>
    internal sealed class Medians
    {
        /// <summary>A node counts as the same one up to so far away, and above or below, in metres.</summary>
        private const double kOff = 1, kHigh = 2;

        /// <summary>One end of a road: the road, which end of it, and the node there.</summary>
        internal struct End { public Id road, node; public bool end; public P at; }

        private sealed class Was { public string type; public Former road; }
        private readonly Dictionary<Id, Was> m_Roads = new Dictionary<Id, Was>();

        /// <summary>Notes the roads that go, and all others at their nodes.</summary>
        public Medians(IEnumerable<Id> gone, IEnumerable<Id> joins, ICity city)
        {
            var roads = gone.Select(city.Segment).Where(s => s != null).ToList();
            var nodes = roads.SelectMany(s => new[] { s.start, s.end }).Concat(joins).Distinct().Where(city.Alive).Select(city.Node).ToList();
            foreach (var s in roads.Concat(nodes.SelectMany(n => n.ends).Select(city.Segment).Where(s => s != null)))
                if (!m_Roads.ContainsKey(s.id)) m_Roads[s.id] = new Was { type = s.type.name, road = new Former { id = s.id, curve = s.curve, start = city.Node(s.start).at, end = city.Node(s.end).at } };
        }

        public bool Knows(Id road) => m_Roads.ContainsKey(road);

        /// <summary>Where the node at an end of a road was.</summary>
        public P At(Id road, bool end) => end ? m_Roads[road].road.end : m_Roads[road].road.start;

        /// <summary>The road of the same type that comes to the same place from the same side, or null. It can run the other way round.</summary>
        public End? Now(Id road, bool end, ICity city)
        {
            if (!m_Roads.TryGetValue(road, out var was)) return null; P at = At(road, end); V way = was.road.curve.Along(end ? 1 : 0) * (end ? 1 : -1); var box = new V(kOff + 4, kOff + 4); End? best = null; double least = 0.97;
            foreach (var s in city.Near(at.Flat - box, at.Flat + box))
            {
                if (s.owned || s.type.name != was.type) continue;
                foreach (bool e in new[] { false, true })
                {
                    var node = city.Node(e ? s.end : s.start); if ((node.at.Flat - at.Flat).Length > kOff || Math.Abs(node.at.y - at.y) > kHigh) continue;
                    double same = (s.curve.Along(e ? 1 : 0) * (e ? 1 : -1)).Dot(way); if (s.id.Equals(road)) same += 1; if (same <= least) continue; least = same; best = new End { road = s.id, end = e, node = node.id, at = node.at };
                }
            }
            return best;
        }

        /// <summary>All pieces of the same type whose middle lies where a road ran, each with whether it runs the other way round. Only the middle: an interchange cuts its road at other places, so most pieces lie on two of the old ones, and it can lift it.</summary>
        public List<KeyValuePair<Id, bool>> Along(Id road, ICity city)
        {
            var r = new List<KeyValuePair<Id, bool>>(); if (!m_Roads.TryGetValue(road, out var was)) return r; var c = was.road.curve; var x = new[] { c.a.x, c.b.x, c.c.x, c.d.x }; var z = new[] { c.a.z, c.b.z, c.c.z, c.d.z };
            foreach (var s in city.Near(new V(x.Min() - kOff, z.Min() - kOff), new V(x.Max() + kOff, z.Max() + kOff)))
            {
                if (s.owned || s.type.name != was.type || c.Distance(s.curve.At(0.5).Flat, out double t) >= kOff) continue; double same = c.Along(t).Dot(s.curve.Along(0.5)); if (Math.Abs(same) > 0.97) r.Add(new KeyValuePair<Id, bool>(s.id, same < 0));
            }
            return r;
        }
    }
}
