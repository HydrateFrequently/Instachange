using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>One carriageway that is there: its roads in the direction of its traffic, and the nodes between them. Or a highway with both directions on one road, in either direction. Its line is around the crossing, as the solver sees it.</summary>
    internal sealed class Old
    {
        public readonly List<Id> edges = new List<Id>();
        public readonly List<KeyValuePair<Id, P>> nodes = new List<KeyValuePair<Id, P>>();
        public Track line;
        /// <summary>One of its roads runs back over the one before it. The line leaves that out, and the nodes there lie in another order along it than along the road.</summary>
        public bool folded;
        /// <summary>Both directions on one road: the lanes along the line and against it, and how far to its right in the city the middle of each group lies. Otherwise 0.</summary>
        public int ahead, back;
        public double aheadAt, backAt;
        public bool Both => ahead > 0;
        /// <summary>The lanes of a carriageway.</summary>
        public int lanes;
        /// <summary>The lanes of each of its roads, like edges. At the ramps of the next interchange they are more.</summary>
        public readonly List<int> counts = new List<int>();
        /// <summary>The direction of the line at each node, in the city. Only for such a highway.</summary>
        public readonly List<V> ways = new List<V>();
        /// <summary>Where something crosses it on its level: whether nothing else is at its first and at its last node, so that what is new may go on from there.</summary>
        public bool looseFirst, looseLast;
        /// <summary>Whether it was followed up to a ramp of the next interchange: one that comes in from the right at its first node, or leaves to the right at its last one.</summary>
        public bool entry, exit;
        /// <summary>The number of the first node behind the crossing.</summary>
        public int middle;
    }

    /// <summary>An existing highway around a place on it: both carriageways, or the one road that has both directions, followed along the way as far as needed.</summary>
    internal sealed class Mainline
    {
        public sealed class Way { public Segment edge; public double t; public P at; }

        public Way mine, twin;
        public V centre, dir;
        /// <summary>Both directions are one road. Then there is no twin.</summary>
        public bool Both => mine.edge.Both;
        public Way[] Ways => Both ? new[] { mine } : new[] { mine, twin };
        private readonly ICity m_City;
        /// <summary>The roads that cross it on its level and make way: it runs on where only they meet it. See Street.</summary>
        public HashSet<Id> pass;
        /// <summary>The nodes that it shares with another highway that crosses it on its level: there it runs straight on. See Through.</summary>
        public Func<Id, bool> cross;
        /// <summary>
        /// Whether one that has both directions on one road was followed up to a place where nothing but its type or its lanes change, and whether it goes on there, as two carriageways do. It ended there, and a leg went straight on beside a highway that bent away
        /// ("playtesting decided to throw the solver a curved ball", owner, 1 January 2027). What is new takes its place up to a node behind that, so it is asked only where nothing fits before it: see Solving.
        /// </summary>
        public bool changes, goesOn;
        /// <summary>Whether something crosses it on its level and makes way.</summary>
        public bool Crossed => pass != null || cross != null;

        /// <summary>Between the middles of the two carriageways, 0 when they are one road.</summary>
        public double Gap => Both ? 0 : (mine.at.Flat - twin.at.Flat).Length;

        /// <summary>So far apart are the two directions of a highway at most: one that an interchange stands on, and one that a leg runs into, which has the way to it to come together.</summary>
        internal const double kNear = 70, kNearEnd = 100;

        /// <summary>what: how the question calls it. avenue: whether it may be a normal road too. Fails when it is nothing that an interchange can be built on.</summary>
        public Mainline(ICity city, Id id, double t, string what, bool avenue = false, double near = kNear)
        {
            m_City = city;
            if (!city.Alive(id)) throw new Refusal("place", $"{what}: {id} is not there any more. Look at the area again.");
            var e = city.Segment(id); if (e == null) throw new Refusal("place", $"{what}: {id} is not a road segment.");
            if (e.owned) throw new Refusal("place", $"{what}: {id} is part of a building.");
            if (!e.type.highway && avenue && !e.Both) throw new Refusal("place", $"{what}: {id} is a {e.type.name}. Give a highway, or a two-way road with at least two lanes in each direction and no tramway.");
            if (!e.type.highway && !avenue) throw new Refusal("place", $"{what}: {id} is a {e.type.name}, not a highway. Give a highway segment.");
            if (e.type.lanes < 1 || !e.type.oneway && !e.Both) throw new Refusal("place", $"{what}: {id} is a {e.type.name}, without lanes in both directions.");
            mine = new Way { edge = e, t = t, at = e.curve.At(t) }; dir = e.curve.Along(t);
            if (Both) { centre = mine.at.Flat; return; }
            twin = Opposite(near) ?? throw new Refusal("place", $"{what}: no carriageway in the other direction within {near:0} m of {id}. An interchange needs both; build the other one first.");
            centre = (mine.at.Flat + twin.at.Flat) * 0.5;
        }

        /// <summary>The nearest one-way highway beside it, with traffic the other way.</summary>
        private Way Opposite(double near)
        {
            Way best = null; var at = mine.at; var far = new V(near, near);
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
        private List<KeyValuePair<Segment, bool>> Follow(Way w, bool with, double far)
        {
            // With each road whether it runs the way that the first one does.
            var r = new List<KeyValuePair<Segment, bool>>(); var e = w.edge; bool up = with; var way = w.edge.curve.Along(w.t) * (with ? 1 : -1);
            for (int guard = 0; guard < 60; guard++)
            {
                r.Add(new KeyValuePair<Segment, bool>(e, up == with)); var node = m_City.Node(up ? e.end : e.start);
                var ends = pass == null ? node.ends : node.ends.Where(x => !pass.Contains(x)).ToList(); if (ends.Count == 4 && cross != null && cross(node.id)) ends = Straight(e, node, up); if (node.border || ends.Count != 2 || (node.at.Flat - centre).Dot(way) >= far) break;
                var next = m_City.Segment(ends[0].Equals(e.id) ? ends[1] : ends[0]);
                if (Both)
                {
                    // Such a highway goes on as long as it has the same lanes, whichever way its roads were drawn. Past that only when asked to: see goesOn.
                    if (next == null || next.owned || !next.Both && !Street.Suits(next) || r.Any(x => x.Key.id.Equals(next.id))) break; bool on = next.start.Equals(node.id);
                    if (!next.Both || next.type.highway != e.type.highway || (on == up ? next.ahead : next.back) != e.ahead || (on == up ? next.back : next.ahead) != e.back) { if (!Onward(e, up, next, on)) break; changes = true; if (!goesOn) break; }
                    up = on; e = next; continue;
                }
                // Two one-way roads that both begin or both end at a node are no highway that goes on.
                if (next == null || next.owned || !next.type.highway || !next.type.oneway || (up ? !next.start.Equals(node.id) : !next.end.Equals(node.id))) break;
                if (r.Any(x => x.Key.id.Equals(next.id))) break; // a ring
                e = next;
            }
            return r;
        }

        /// <summary>
        /// Whether a road that changes its type goes on as the next one, and doesn't end at a corner with it. A street at the end of a highway, square to it, was taken for its next part: a ramp then had to go round the corner, and a place with too short
        /// a highway was refused for a bend of 5 m. up, on: whether this one is left at its end, and the next one entered at its start.
        /// </summary>
        internal static bool Onward(Segment e, bool up, Segment next, bool on) => (e.curve.Along(up ? 1 : 0) * (up ? 1 : -1)).Dot(next.curve.Along(on ? 0 : 1) * (on ? 1 : -1)) > kOnward;
        /// <summary>A turn by up to 50 degrees: one of 45 is still a highway that bends.</summary>
        private const double kOnward = 0.64;

        /// <summary>Of the roads at a junction of two highways this one and the one that goes on from it, or only this one.</summary>
        private List<Id> Straight(Segment e, Node node, bool up)
        {
            var r = new List<Id> { e.id }; V way = e.curve.Along(up ? 1 : 0) * (up ? 1 : -1); double best = 0.85;
            foreach (var s in node.ends.Where(x => !x.Equals(e.id)).Select(m_City.Segment))
            {
                if (s == null || s.owned || !s.type.highway || s.Both != Both) continue; bool starts = s.start.Equals(node.id); if (!Both && starts != up) continue;
                double on = (s.curve.Along(starts ? 0 : 1) * (starts ? 1 : -1)).Dot(way); if (on > best) { best = on; r = new List<Id> { e.id, s.id }; }
            }
            return r;
        }

        /// <summary>Lets two highways that cross on the same level run through their junction, and through no other one that they share. Nothing changes where one passes above the other.</summary>
        public static void Through(Mainline one, Mainline two, double far)
        {
            one.cross = two.cross = n => true; Func<Mainline, List<KeyValuePair<Id, P>>> nodes = m => m.Ways.SelectMany(w => m.Line(w, far).nodes).ToList(); var other = new HashSet<Id>(nodes(two).Select(n => n.Key));
            var shared = nodes(one).Where(n => other.Contains(n.Key)).OrderBy(n => (n.Value.Flat - one.centre).Length).ToList(); if (shared.Count == 0) { one.cross = two.cross = null; return; }
            var here = new HashSet<Id>(shared.Where(n => (n.Value.Flat - shared[0].Value.Flat).Length < (one.Gap + two.Gap) * 1.4 + 40).Select(n => n.Key)); one.cross = two.cross = here.Contains;
        }

        /// <summary>A line that goes on, straight, past one or both of its ends: up and down with the land, as steep as it may be, and never so deep that it would be a tunnel. Its places and those of the land are around the crossing.</summary>
        public static Track Longer(Track line, bool first, bool last, Func<V, double> land, double slope, double dig)
        {
            const double far = 1200; var p = line.p.ToList(); var y = line.y.ToList();
            foreach (bool start in new[] { true, false })
            {
                if (start ? !first : !last) continue; V u = V.Along(line.heading[start ? 0 : line.Count - 1]) * (start ? -5 : 5);
                for (int i = 0; i < far / 5; i++)
                {
                    int k = start ? 0 : p.Count - 1; V q = p[k] + u; double g = land(q), h = Math.Max(g - dig, Math.Max(y[k] - slope * 5, Math.Min(y[k] + slope * 5, g)));
                    if (start) { p.Insert(0, q); y.Insert(0, h); } else { p.Add(q); y.Add(h); }
                }
            }
            var t = Track.Through(line.name, line.kind, p, 5, y); t.first = -t.Nearest(new V()); return t;
        }

        public static bool Loose(ICity city, Id node) { var n = city.Node(node); return !n.border && n.ends.Count == 1; }

        /// <summary>A carriageway as far as it runs freely, in places of the city.</summary>
        public Old Line(Way w, double far)
        {
            var back = Follow(w, false, far); var old = Joined(m_City, Enumerable.Reverse(back).Concat(Follow(w, true, far).Skip(1)));
            old.lanes = w.edge.type.lanes;
            if (Both) { old.ahead = w.edge.ahead; old.back = w.edge.back; old.aheadAt = w.edge.aheadAt; old.backAt = w.edge.backAt; }
            else { old.entry = Ramp(old, true); old.exit = Ramp(old, false); }
            return old;
        }

        /// <summary>Whether a one-way road joins a carriageway at its first node, or leaves it at its last one, on the side of the ramps.</summary>
        private bool Ramp(Old old, bool first)
        {
            int last = old.nodes.Count - 1; var node = m_City.Node(old.nodes[first ? 0 : last].Key); var others = node.ends.Where(x => !old.edges.Contains(x)).Select(m_City.Segment).ToList();
            // The highway itself goes on there, and besides it there is only the ramp.
            if (others.Count != 2 || others.Any(s => s == null || s.owned || !s.type.oneway || (first ? s.end : s.start).Equals(node.id) == false)) return false;
            V way = old.ways[first ? 0 : last], right = V.Right(Math.Atan2(way.z, way.x)) * (m_City.Left ? -1 : 1);
            Func<Segment, double> aside = s => (s.curve.At(0.5).Flat - node.at.Flat).Dot(right); var a = others[0]; var b = others[1]; var ramp = aside(a) > aside(b) ? a : b; var on = ramp == a ? b : a;
            return on.type.highway && aside(ramp) > aside(on) + 1 && ramp.type.lanes <= on.type.lanes;
        }

        /// <summary>The middle line between the two carriageways, from the lines of Ways. It is worked out from the last one.</summary>
        public Track Middle(List<Old> ways, bool left) { var l = ways[ways.Count - 1].line; return Both ? l : l.Beside("", (left ? 1 : -1) * Gap / 2, false); }

        /// <summary>
        /// Takes out where a road turns on the spot, runs back over itself for a few metres and goes on again, which cities have. A plan that followed that got a small loop there, which crossed
        /// the other carriageway, so that the highway had to climb over itself (owner, 27 December 2026). Gives whether there was such a place. One that is longer than kFold stays.
        /// </summary>
        private static bool Unfold(List<P> pts)
        {
            bool any = false;
            for (int i = 1; i + 1 < pts.Count; i++)
            {
                V u = pts[i].Flat - pts[i - 1].Flat; if (u.Length < 0.01 || (pts[i + 1].Flat - pts[i].Flat).Dot(u) >= 0) continue; double run = 0;
                for (int k = i + 1; k < pts.Count && run < kFold; k++)
                {
                    run += (pts[k].Flat - pts[k - 1].Flat).Length; var v = pts[k].Flat - pts[i].Flat; if (v.Length < 1 || v.Dot(u) < 0.9 * v.Length * u.Length) continue;
                    pts.RemoveRange(i + 1, k - i - 1); any = true; break;
                }
            }
            return any;
        }
        /// <summary>There and back again.</summary>
        private const double kFold = 120;

        /// <summary>Roads that follow each other as one line, each with whether it runs along it.</summary>
        public static Old Joined(ICity city, IEnumerable<KeyValuePair<Segment, bool>> roads)
        {
            var old = new Old(); var pts = new List<P>(); Func<Id, KeyValuePair<Id, P>> Place = n => new KeyValuePair<Id, P>(n, city.Node(n).at);
            foreach (var x in roads)
            {
                var e = x.Key; bool with = x.Value; Func<double, V> way = t => e.curve.Along(with ? t : 1 - t) * (with ? 1 : -1);
                if (old.nodes.Count == 0) { old.nodes.Add(Place(with ? e.start : e.end)); old.ways.Add(way(0)); } old.nodes.Add(Place(with ? e.end : e.start)); old.ways.Add(way(1)); old.edges.Add(e.id); old.counts.Add(e.type.lanes);
                for (int i = pts.Count == 0 ? 0 : 1; i <= 12; i++) pts.Add(e.curve.At(with ? i / 12.0 : 1 - i / 12.0));
            }
            old.folded = Unfold(pts); old.line = Track.Through("", Kind.Main, pts.Select(p => p.Flat).ToList(), 5, pts.Select(p => p.y).ToList());
            return old;
        }
    }
}
