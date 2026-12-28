using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// A place where three legs or more meet: highways, with both directions on one road or on two, and normal roads. Either it is there already, drawn on one level to
    /// show where the roads come in and go out, or its legs are given as directions.
    /// </summary>
    internal sealed class Star
    {
        /// <summary>The fewest and the most legs.</summary>
        public const int kLeast = 3, kMost = 8;
        /// <summary>Two legs that are bent by less than this, in degrees, are one highway that runs through.</summary>
        private const double kStraight = 30;
        /// <summary>How far from the middle the roads of a junction may still meet each other, and the parts of a road between two of its nodes.</summary>
        private const double kWide = 130, kPart = 90, kRoad = 30;
        /// <summary>From here on a leg lies where it was drawn. Nearer to the middle it runs straight there.</summary>
        private const double kInner = 150;
        /// <summary>A loose leg with both directions on one road is taken for a new one when it is shorter.</summary>
        private const double kShort = 700;

        /// <summary>One leg, with its line outward from the middle, in places of the city.</summary>
        public sealed class Leg
        {
            public string name;
            public bool road, stays, loose;
            public RoadType type;
            public int lanes;
            public double gap;
            public List<P> line = new List<P>();
            /// <summary>What is there: the direction away from the middle and the one towards it, or one road for both.</summary>
            public Old off, on;
            public bool Both => off != null && on == null;
            /// <summary>Its direction, as the solver has it.</summary>
            public double heading;
            /// <summary>The number of the highway that runs through and that it is a half of, or 0.</summary>
            public int half;
        }

        public readonly List<Leg> legs = new List<Leg>();
        public V at;
        public double height;
        /// <summary>The roads in the middle, which always make way, and those of loose legs that are built anew.</summary>
        public readonly List<Id> gone = new List<Id>();
        /// <summary>Its nodes.</summary>
        public readonly HashSet<Id> nodes = new HashSet<Id>();

        // ---- what is there ----

        private sealed class Strand { public List<KeyValuePair<Segment, bool>> roads; public Old old; public bool away; public V at; public double heading; public bool loose; }

        private static bool Junction(ICity city, Id node) => Ends(city, node).Count > 2;
        private static List<Segment> Ends(ICity city, Id node) => city.Node(node).ends.Select(city.Segment).Where(s => s != null && !s.owned && s.type.road).ToList();
        private static bool OneWay(Segment s) => s.type.highway && s.type.oneway;

        /// <summary>The junction nearest to a place, with all roads that meet there. Where nodes of it lie close together, as when two highways cross with four carriageways, they count as one.</summary>
        public static Star Read(ICity city, V near, double reach)
        {
            var r = new Star(); Id first = default; double best = 120;
            foreach (var s in city.Near(near - new V(best, best), near + new V(best, best))) if (!s.owned && s.type.road) foreach (var n in new[] { s.start, s.end }) { double d = (city.Node(n).at.Flat - near).Length; if (d < best && Junction(city, n)) { best = d; first = n; } }
            if (best == 120) throw new Refusal("place", "star: no junction within 120 m of this place.");
            var middle = city.Node(first).at.Flat; var open = new Queue<Id>(); open.Enqueue(first); r.nodes.Add(first); var starts = new List<KeyValuePair<Segment, Id>>(); var inner = new HashSet<Id>();
            while (open.Count > 0 || Beside(city, r, middle, inner, open))
            {
                var node = open.Dequeue(); if (city.Node(node).roundabout) throw new Refusal("place", "star: this junction is a roundabout. Give a place where the roads just meet.");
                foreach (var s in Ends(city, node))
                {
                    // To the next junction, if that belongs to this one.
                    var way = new List<Segment> { s }; var to = s.start.Equals(node) ? s.end : s.start; double far = s.curve.Length;
                    while (far < kPart && !Junction(city, to)) { var next = Ends(city, to).FirstOrDefault(x => !x.id.Equals(way[way.Count - 1].id)); if (next == null || way.Any(x => x.id.Equals(next.id))) break; way.Add(next); far += next.curve.Length; to = next.start.Equals(to) ? next.end : next.start; }
                    bool same = !to.Equals(node) && Junction(city, to) && (city.Node(to).at.Flat - middle).Length < kWide && far < (OneWay(s) || Ends(city, to).Any(OneWay) && Ends(city, node).Any(OneWay) ? kPart : kRoad);
                    if (!same) { starts.Add(new KeyValuePair<Segment, Id>(s, node)); continue; }
                    foreach (var x in way) if (inner.Add(x.id)) r.gone.Add(x.id); if (r.nodes.Add(to)) open.Enqueue(to);
                }
            }
            r.at = r.nodes.Aggregate(new V(), (v, n) => v + city.Node(n).at.Flat) * (1.0 / r.nodes.Count); r.height = r.nodes.Average(n => city.Node(n).at.y);
            var strands = new List<Strand>();
            foreach (var x in starts.Where(x => !inner.Contains(x.Key.id)))
            {
                var s = x.Key; bool up = s.start.Equals(x.Value); if (!OneWay(s) && !(s.type.highway && s.Both) && !Street.Suits(s)) throw new Refusal("place", $"star: {s.id} is a {s.type.name}. Give a junction of highways and of normal two-way roads with as many lanes in each direction, without a tramway.");
                // A road that went a little too far over the last one is no leg.
                var to = Follow(city, r, s, up, reach); if (to.loose && to.old.line.Length < 30) r.gone.AddRange(to.old.edges); else strands.Add(to);
            }
            r.Pair(city, strands); if (r.legs.Count < kLeast || r.legs.Count > kMost) throw new Refusal("place", $"star: {r.legs.Count} roads meet here, and an interchange with spokes takes {kLeast} to {kMost}."); return r;
        }

        /// <summary>A road that ends at the near side of a highway meets only one of its two directions. The other one belongs to the junction all the same: its piece beside the middle is added, with the nodes at both ends. Gives whether there was one.</summary>
        private static bool Beside(ICity city, Star r, V middle, HashSet<Id> inner, Queue<Id> open)
        {
            var around = new V(50, 50); var near = city.Near(middle - around, middle + around).Where(s => !s.owned && OneWay(s)).ToList(); Func<Segment, V> way = s => { s.curve.Distance(middle, out double t); return s.curve.Along(t); };
            var mine = near.Where(s => r.nodes.Contains(s.start) || r.nodes.Contains(s.end)).ToList();
            foreach (var s in near.Except(mine).OrderBy(s => s.curve.Distance(middle, out _)))
            {
                double off = s.curve.Distance(middle, out double t); if (off > 50) continue; var at = s.curve.At(t);
                if (!mine.Any(m => way(m).Dot(way(s)) < -0.94 && Math.Abs(m.curve.At(0.5).y - at.y) < 6)) continue;
                if (Math.Min(t, 1 - t) * s.curve.Length < 1) { var n = t < 0.5 ? s.start : s.end; r.nodes.Add(n); open.Enqueue(n); return true; } // there is a node just there
                inner.Add(s.id); r.gone.Add(s.id); foreach (var n in new[] { s.start, s.end }) if (r.nodes.Add(n)) open.Enqueue(n); return true;
            }
            return false;
        }

        /// <summary>A road from the junction outward, as long as nothing else meets it and it stays the same.</summary>
        private static Strand Follow(ICity city, Star star, Segment e, bool up, double reach)
        {
            var r = new List<KeyValuePair<Segment, bool>>(); bool away = up, one = e.type.oneway; bool loose = false;
            for (int guard = 0; guard < 60; guard++)
            {
                r.Add(new KeyValuePair<Segment, bool>(e, up)); var node = city.Node(up ? e.end : e.start); loose = !node.border && node.ends.Count == 1; if (node.border || node.ends.Count != 2 || (node.at.Flat - star.at).Length >= reach) break;
                var next = city.Segment(node.ends[0].Equals(e.id) ? node.ends[1] : node.ends[0]); if (next == null || next.owned || !next.type.road || next.type.highway != e.type.highway || next.type.oneway != one || r.Any(x => x.Key.id.Equals(next.id))) break;
                bool on = next.start.Equals(node.id); if (one ? on != up : (on == up ? next.ahead : next.back) != e.ahead || (on == up ? next.back : next.ahead) != e.back || !e.type.highway && !Street.Suits(next)) break;
                up = on; e = next;
            }
            // The line of a carriageway runs with its traffic, the one of a road for both directions outward.
            var x1 = new Strand { away = away || !one, loose = loose, roads = r }; if (!x1.away) r = Enumerable.Reverse(r).Select(x => new KeyValuePair<Segment, bool>(x.Key, !x.Value)).ToList();
            var o = x1.old = Mainline.Joined(city, r); var l = o.line; double s = Math.Min(100, l.Length * 0.6); x1.at = l.At(x1.away ? l.first + s : l.Last - s, out double h); x1.heading = x1.away ? h : h + Math.PI;
            if (!one && r[0].Key.type.highway) { bool with = r[0].Value; var f = r[0].Key; o.ahead = with ? f.ahead : f.back; o.back = with ? f.back : f.ahead; o.aheadAt = with ? f.aheadAt : -f.backAt; o.backAt = with ? f.backAt : -f.aheadAt; }
            // The end at the junction always makes way.
            o.looseFirst = x1.away || loose; o.looseLast = !x1.away || loose; o.middle = x1.away ? 0 : o.nodes.Count; return x1;
        }

        /// <summary>Two carriageways side by side are one leg.</summary>
        private void Pair(ICity city, List<Strand> strands)
        {
            var one = strands.Where(s => s.roads[0].Key.type.oneway).ToList(); var pairs = new List<Tuple<double, Strand, Strand>>();
            foreach (var a in one.Where(s => s.away)) foreach (var b in one.Where(s => !s.away))
            {
                // Traffic that comes in is on the left of what goes out, seen from the middle, or on the right where traffic keeps left.
                double side = (b.at - a.at).Dot(V.Right(a.heading)) * (city.Left ? 1 : -1); if (Math.Cos(a.heading - b.heading) > 0.9 && side > 3 && side < 70) pairs.Add(Tuple.Create(side, a, b));
            }
            foreach (var p in pairs.OrderBy(p => p.Item1)) if (one.Contains(p.Item2) && one.Contains(p.Item3))
            {
                one.Remove(p.Item2); one.Remove(p.Item3); var type = p.Item2.roads[0].Key.type; double gap = p.Item1; var l = p.Item2.old.line.Beside("", (city.Left ? 1 : -1) * gap / 2, false);
                legs.Add(new Leg { off = p.Item2.old, on = p.Item3.old, stays = true, loose = p.Item2.loose && p.Item3.loose, type = type, lanes = Math.Max(type.lanes, p.Item3.roads[0].Key.type.lanes), gap = gap, line = l.p.Select((v, i) => new P(v, l.y[i])).ToList(), heading = p.Item2.heading });
                if (!(p.Item2.loose && p.Item3.loose)) { p.Item2.old.looseLast = false; p.Item3.old.looseFirst = false; }
            }
            if (one.Count > 0) throw new Refusal("place", $"star: the highway {one[0].roads[0].Key.id} has no other direction beside it that reaches the junction. Each highway needs both.");
            foreach (var s in strands.Where(s => !s.roads[0].Key.type.oneway))
            {
                var e = s.roads[0].Key; var l = s.old.line; bool road = !e.type.highway; var leg = new Leg { road = road, off = s.old, stays = true, loose = s.loose, type = road ? e.type : city.Pair(Math.Max(e.ahead, e.back)) ?? throw new Refusal("locked", "This city has no one-way highway unlocked yet."), line = l.p.Select((v, i) => new P(v, l.y[i])).ToList(), heading = s.heading };
                leg.lanes = leg.type.lanes; leg.gap = Math.Max(24, Place.Apart(leg.type)); legs.Add(leg); if (road) continue; s.old.looseLast = leg.loose = false; if (!s.loose || l.Length > kShort) continue;
                leg.loose = true; leg.stays = false; leg.off = null; gone.AddRange(s.old.edges); // built anew
            }
        }

        // ---- the directions that were given ----

        /// <summary>New legs in compass directions, around a place.</summary>
        public static Star New(V at, IEnumerable<KeyValuePair<double, bool>> spokes, RoadType highway, RoadType road, double gap)
        {
            var r = new Star { at = at };
            foreach (var s in spokes)
            {
                double h = Math.PI / 2 - s.Key * Math.PI / 180; var type = s.Value ? road : highway;
                r.legs.Add(new Leg { road = s.Value, type = type, lanes = type.lanes, gap = Math.Max(gap, Place.Apart(type)), heading = h, line = Enumerable.Range(0, 31).Select(i => new P(at + V.Along(h) * (50 * i), 0)).ToList() });
            }
            return r;
        }

        // ---- for the solver ----

        /// <summary>Works out which highways run through, where the middle is, and gives the site its highways and spokes, around the middle.</summary>
        public void Into(Site site)
        {
            // A name stays with its leg when that is turned.
            for (int i = 0; i < legs.Count; i++) legs[i].name = Spoke.Name(i, legs[i].road);
            legs.Sort((x, y) => Turn(x.heading).CompareTo(Turn(y.heading)));
            for (int i = 0; i < legs.Count; i++)
            {
                double between = Turn(legs[(i + 1) % legs.Count].heading - legs[i].heading) * 180 / Math.PI; if (between < 25) throw new Refusal("place", FormattableString.Invariant($"star: two of its legs lie only {between:0} degrees apart, and 25 is the least."));
            }
            // The straightest highway first. One with the same lanes on both sides is better than one that changes.
            for (int half = 1; half <= 2; half++)
            {
                Leg a = null, b = null; double best = kStraight;
                foreach (var x in legs) foreach (var y in legs)
                {
                    if (x == y || x.road || y.road || x.half > 0 || y.half > 0 || Turn(x.heading) > Turn(y.heading) || x.Both != y.Both || x.Both && (x.off.ahead != y.off.back || x.off.back != y.off.ahead) || x.stays != y.stays || Math.Abs(x.gap - y.gap) > 30) continue;
                    double bent = Math.Abs(Track.Wrap(x.heading - y.heading - Math.PI)) * 180 / Math.PI + (x.lanes != y.lanes ? 8 : 0); if (bent < best) { best = bent; a = x; b = y; }
                }
                if (a != null) a.half = b.half = half;
            }
            Middle(); var through = new List<Highway>();
            for (int half = 1; half <= 2; half++)
            {
                var pair = legs.Where(l => l.half == half).ToList(); if (pair.Count == 0) break; Leg a = pair[0], b = pair[1]; List<P> on = Outer(a), back = Outer(b); P p = back[0], q = on[0]; double d = (q.Flat - p.Flat).Length * 0.4;
                V u = Towards(back) * -1, w = Towards(on); var c = new Curved(p, new P(p.Flat + u * d, p.y), new P(q.Flat - w * d, q.y), q); var line = Enumerable.Reverse(back).Concat(Enumerable.Range(1, 39).Select(i => c.At(i / 40.0))).Concat(on).ToList();
                var t = Line(half == 1 ? "A" : "B", Kind.Main, line, a.stays); through.Add(new Highway { middle = t, lanes = Math.Max(a.lanes, b.lanes), gap = Math.Max(a.type.width, (a.gap + b.gap) / 2), stays = a.stays });
            }
            // All other legs run to where these are.
            if (through.Count == 1) { var t = through[0].middle; at = t.At(t.Nearest(at), out _); }
            else if (through.Count == 2)
            {
                bool met = false; var p = through[0].middle.p; var q = through[1].middle.p; for (int i = 1; i < p.Length && !met; i++) for (int k = 1; k < q.Length && !met; k++) if (Street.Cross(p[i - 1], p[i], q[k - 1], q[k], out var x) && (x - at).Length < 200) { at = x; met = true; }
            }
            foreach (var h in through) { var t = h.middle; for (int i = 0; i < t.Count; i++) t.p[i] -= at; t.first = 0; t.first = -t.Nearest(new V()); if (h == through[0]) site.a = h; else site.b = h; }
            foreach (var l in legs)
            {
                var line = Outer(l); line.Insert(0, new P(at, height)); var t = Line(l.name, l.road ? Kind.Road : Kind.Main, line, l.stays); for (int i = 0; i < t.Count; i++) t.p[i] -= at; t.first = 0;
                site.spokes.Add(l.road ? new Spoke { road = t, roadWidth = l.type.width } : new Spoke { highway = new Highway { middle = t, lanes = l.lanes, gap = Math.Max(l.gap, l.type.width), stays = l.stays }, half = l.half });
            }
        }

        /// <summary>The same around a highway that is there and runs through, with this heading.</summary>
        public void Around(Site site, double heading)
        {
            int n = 0; site.spokes.AddRange(Spoke.Of(site.a, 1, legs.Count));
            foreach (var l in legs)
            {
                l.name = Spoke.Name(n++, l.road); var t = Line(l.name, l.road ? Kind.Road : Kind.Main, l.line.Select(p => new P(p.Flat - at, 0)).ToList(), false); t.first = 0; double beside = Math.Abs(Math.Sin(l.heading - heading));
                if (beside < Math.Sin(25 * Math.PI / 180)) throw new Refusal("question", "spokes: a spoke lies less than 25 degrees beside the highway."); site.spokes.Add(l.road ? new Spoke { road = t, roadWidth = l.type.width } : new Spoke { highway = new Highway { middle = t, lanes = l.lanes, gap = l.gap } });
            }
        }

        /// <summary>Draws the lines of loose legs on past their ends, once the land is known.</summary>
        public void Longer(Site site, Func<Track, bool, bool, Track> longer)
        {
            for (int half = 1; half <= 2; half++)
            {
                var pair = legs.Where(l => l.half == half).ToList(); if (pair.Count == 0) continue; var h = half == 1 ? site.a : site.b; if (!h.stays) { h.middle = On(h.middle); continue; }
                h.loose = pair[0].loose || pair[1].loose; h.middle = longer(h.middle, pair[1].loose, pair[0].loose);
            }
            for (int i = 0; i < legs.Count; i++)
            {
                var l = legs[i]; var s = site.spokes.First(x => (x.highway?.middle ?? x.road).name == l.name); if (l.off == null) { if (s.highway != null) s.highway.middle = On(s.highway.middle); continue; }
                if (s.highway != null) { s.highway.loose = l.loose; s.highway.middle = longer(s.highway.middle, false, l.loose); continue; }
                s.road = longer(s.road, false, l.loose); s.road.floor = s.road.y.ToArray(); if (!l.loose) s.road.end = s.road.Last;
            }
        }

        /// <summary>A new highway along a short line, drawn on straight so that there is room for everything. What is not needed is cut away later.</summary>
        private static Track On(Track t)
        {
            const double far = 1500; var p = t.p.ToList(); double end = t.Last, start = -t.first; V u = V.Along(t.heading[t.Count - 1]), w = V.Along(t.heading[0]);
            if (end < far) p.Add(t.p[t.Count - 1] + u * (far - end)); if (start > 1 && start < far) p.Insert(0, t.p[0] - w * (far - start)); var r = Track.Through(t.name, t.kind, p); r.first = 0; if (start > 1) r.first = -r.Nearest(new V()); return r;
        }

        /// <summary>Two parts of a highway that runs through the middle as one, the second one behind the first, with nothing between them. both: with both directions on one road, whose first part runs the other way.</summary>
        public static Old Whole(Old x, Old y, bool both)
        {
            var r = new Old { folded = x.folded || y.folded, ahead = y.ahead, back = y.back, aheadAt = y.aheadAt, backAt = y.backAt, looseFirst = both ? x.looseLast : x.looseFirst, looseLast = y.looseLast }; Func<Track, IEnumerable<P>> points = t => t.p.Select((v, i) => new P(v, t.y[i]));
            r.nodes.AddRange(both ? Enumerable.Reverse(x.nodes) : x.nodes); r.ways.AddRange(both ? Enumerable.Reverse(x.ways).Select(v => v * -1) : x.ways); r.edges.AddRange(both ? Enumerable.Reverse(x.edges) : x.edges); r.middle = r.nodes.Count;
            r.edges.Add(default); r.nodes.AddRange(y.nodes); r.ways.AddRange(y.ways); r.edges.AddRange(y.edges);
            var p = (both ? points(x.line).Reverse() : points(x.line)).Concat(points(y.line)).ToList(); r.line = Track.Through("", Kind.Main, p.Select(v => v.Flat).ToList(), 5, p.Select(v => v.y).ToList()); return r;
        }

        private static double Turn(double angle) => (angle % (2 * Math.PI) + 2 * Math.PI) % (2 * Math.PI);
        private static V Towards(List<P> line) { var v = line[Math.Min(3, line.Count - 1)].Flat - line[0].Flat; return v * (1 / v.Length); }
        private static Track Line(string name, Kind kind, List<P> line, bool stays) => Track.Through(name, kind, line.Select(p => p.Flat).ToList(), 5, stays ? line.Select(p => p.y).ToList() : null);

        /// <summary>The line of a leg without its part near the middle.</summary>
        private List<P> Outer(Leg l)
        {
            double all = 0; for (int i = 1; i < l.line.Count; i++) all += (l.line[i].Flat - l.line[i - 1].Flat).Length;
            double inner = Math.Min(kInner, all / 2); var r = l.line.SkipWhile(p => (p.Flat - at).Length < inner).ToList(); return r.Count > 1 ? r : l.line.Skip(Math.Max(0, l.line.Count - 2)).ToList();
        }

        /// <summary>The place that all legs point at, as well as one place can.</summary>
        private void Middle()
        {
            double xx = 0, xz = 0, zz = 0, bx = 0, bz = 0;
            foreach (var l in legs) { var o = Outer(l); var n = V.Right(l.heading); var p = o[0].Flat - at; double c = p.Dot(n); xx += n.x * n.x; xz += n.x * n.z; zz += n.z * n.z; bx += n.x * c; bz += n.z * c; }
            double det = xx * zz - xz * xz; if (det < 0.05) return; var v = new V((bx * zz - bz * xz) / det, (bz * xx - bx * xz) / det); if (v.Length < 60) at += v;
        }
    }
}
