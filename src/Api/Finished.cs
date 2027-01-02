using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// A plan of the solver as roads with road types, joined to what is there: one entry of "plans" in an answer. Cutting a plan into roads changes
    /// it, so this is made once for each plan and kept.
    /// </summary>
    internal sealed class Finished
    {
        public JObject json;
        /// <summary>Why the plan does not go with the roads that are there, or null.</summary>
        public string why;
        private const double kTunnel = 11.95;
        /// <summary>For a plan that breaks rules (Plan.faults): whether all its ends meet the roads that they should. Otherwise it is only to be looked at.</summary>
        private bool m_Joined = true;
        /// <summary>What has to be there still when the plan is built.</summary>
        public readonly List<Id> needs = new List<Id>();

        private sealed class Joined { public P at; public Id? node; public Halved split; }
        private sealed class Road
        {
            public Bit bit; public RoadType type; public P a, b, c, d;
            /// <summary>It has more lanes one way, and the one that the plan needs is the other one: it has to be laid from its end to its beginning.</summary>
            public bool Against => bit.kind == Kind.Main && bit.twoWay && type.Uneven && bit.forward != type.Lanes(false);
        }

        public static Finished Of(Place place, Recipe recipe, Plan plan, bool diagnostics)
        {
            var r = new Finished(); r.why = r.Make(place, recipe, plan, diagnostics); return r;
        }

        /// <summary>
        /// Where a highway is replaced up to the next interchange, it keeps the lanes that it has at the ramps there, and lies on its old line: with fewer a ramp would end on a highway without
        /// its lane. Only behind our own outermost ramp, and only where more lanes are there than the plan lays anyway.
        /// </summary>
        private static void Kept(Place place, Plan plan, Dictionary<string, Old> own)
        {
            foreach (var t in plan.tracks.Where(t => t.kind == Kind.Main && !t.both).ToList())
            {
                if (!own.TryGetValue(t.name, out var o) || o.Both || o.folded || o.lanes < 1 || o.counts.Count != o.nodes.Count - 1 || o.counts.Count == 0 || o.counts.Max() <= o.lanes) continue;
                var at = o.nodes.Select(n => { var v = place.Local(n.Value.Flat); return t.Nearest(place.left ? new V(-v.x, v.z) : v); }).ToList(); var ramps = plan.mouths.Where(m => m.host == t).Select(m => m.station).ToList();
                foreach (int end in new[] { -1, 1 })
                {
                    // From the middle outwards. Right beside our own ramp nothing changes.
                    double ours = ramps.Count == 0 ? 0 : (end < 0 ? ramps.Min() : ramps.Max()) + end * Plan.kBehind, last = end < 0 ? t.first : t.Last; var wide = new List<Plan.Broad>();
                    for (int k = 0; k < o.counts.Count; k++)
                    {
                        int i = end < 0 ? o.counts.Count - 1 - k : k; double from = Math.Min(at[i], at[i + 1]), to = Math.Max(at[i], at[i + 1]); int lanes = Math.Min(o.counts[i], place.most); if (end < 0) { from = Math.Max(from, last); to = Math.Min(to, ours); } else { from = Math.Max(from, ours); to = Math.Min(to, last); }
                        if (to - from < Pieces.kShortest || lanes <= o.lanes || lanes <= plan.Lanes(t, (from + to) / 2, out _, place.most)) continue;
                        wide.Add(new Plan.Broad { track = t.name, from = from, to = to, lanes = lanes });
                    }
                    plan.Widen(t, end, wide, s => { var v = t.At(s, out double h); return (o.line.At(o.line.Nearest(v), out _) - v).Dot(V.Right(h)); });
                }
            }
        }

        private string Make(Place place, Recipe recipe, Plan plan, bool diagnostics)
        {
            // Existing highways are replaced from node to node. Which carriageway a track is, its place says: a type may have turned the highway round.
            var own = new Dictionary<string, Old>();
            foreach (var t in plan.tracks.Where(t => t.kind == Kind.Main && t.floor != null))
            {
                var at = t.At(place.loosened.Count > 0 ? Math.Max(t.first, Math.Min(t.Last, 0)) /* a part that is new can go any other way */ : t.first + t.Length / 2, out double h);
                var o = place.old.Where(x => { x.line.At(x.line.Nearest(at), out double g); return (x.Both ? Math.Abs(Math.Cos(g - h)) : Math.Cos(g - h)) > 0.5; }).OrderBy(x => (x.line.At(x.line.Nearest(at), out _) - at).Length).FirstOrDefault();
                if (place.joins == "star") place.named.TryGetValue(t.name, out o); if (o != null) own[t.name] = o;
            }
            if (place.joins == "star" && place.site.flipped) foreach (var h in own.Keys.Where(n => n.Length == 2 && n[0] != 'A' && (n[1] == '+' || n[1] == '-')).GroupBy(n => n[0]).ToList())
            {
                // On a leg that was flipped the traffic of the two directions has changed places.
                string on = h.Key + "+", off = h.Key + "-"; own.TryGetValue(on, out var x); own.TryGetValue(off, out var y); own.Remove(on); own.Remove(off); if (y != null) own[on] = y; if (x != null) own[off] = x;
            }
            if (place.joins == "star") foreach (var t in plan.tracks) if (t.kind == Kind.Road && place.named.TryGetValue(t.name, out var o)) own[t.name] = o;
            // The same for the road that crosses it, whose parts before and behind roundabouts are tracks of their own.
            var street = place.street?.old; if (street != null) foreach (var t in plan.tracks.Where(t => t.kind == Kind.Road && t.floor != null)) own[t.name] = street;
            // On a highway with both directions on one road a carriageway runs along the line of it or against it, and joins the middle of its own lanes.
            Func<Track, Old, bool> along = (t, o) => { var at = t.At(place.loosened.Count > 0 ? Math.Max(t.first, Math.Min(t.Last, 0)) : t.first + t.Length / 2, out double h); o.line.At(o.line.Nearest(at), out double g); return Math.Cos(g - h) > 0; };
            Func<Track, int> into = t => !t.both && own.TryGetValue(t.name, out var o) ? o.Both ? along(t, o) ? o.ahead : o.back : t.kind == Kind.Main && o.lanes > 0 && o.lanes != t.lanes ? o.lanes : 0 : 0; // a carriageway may get other lanes than it had
            Func<Track, double, double> aside = (t, s) =>
            {
                if (t.both || !own.TryGetValue(t.name, out var o)) return 0; // on its lanes all along
                var at = t.At(s, out double h); double x = !o.Both ? into(t) > 0 ? (t.lanes - into(t)) * plan.limits.lane / 2 : 0 : ((along(t, o) ? o.aheadAt : -o.backAt) * (place.left ? -1 : 1) + (t.lanes - into(t)) * plan.limits.lane / 2); return x + (o.line.At(o.line.Nearest(at), out _) - at).Dot(V.Right(h));
            };
            // Both directions end at the same node, so the one that needs more room to get there decides. A road can have more lanes one way.
            Func<Track, double> room = t => t.both ? 0 : Narrow.Room(plan.limits, aside(t, place.loosened.Count > 0 ? Math.Max(t.first, Math.Min(t.Last, 0)) : t.first + t.Length / 2), t.lanes, into(t));
            var most = own.Where(x => x.Value.Both).GroupBy(x => x.Value).ToDictionary(g => g.Key, g => g.Max(x => room(plan.tracks.First(t => t.name == x.Key))));
            var taken = new Dictionary<Tuple<Old, bool>, int>();
            // An extra lane that runs on to the next interchange, where that one is near.
            foreach (var t in plan.tracks.Where(t => t.kind == Kind.Main).ToList()) if (own.TryGetValue(t.name, out var o) && !o.Both)
            {
                Func<int, double> to = i => { var v = place.Local(o.nodes[i].Value.Flat); return t.Nearest(place.left ? new V(-v.x, v.z) : v); };
                if (o.entry && !o.looseFirst) plan.Tie(t, -1, to(0), o.nodes[0].Value.y, place.most); if (o.exit && !o.looseLast) plan.Tie(t, 1, to(o.nodes.Count - 1), o.nodes[o.nodes.Count - 1].Value.y, place.most);
            }
            // Where a road runs back over itself, only the last node of that place, seen from the middle, has nothing of the old road left on what is new.
            Func<Track, Old, Func<int, double>, int, int, bool> last = (t, o, to, i, way) => !o.folded || Enumerable.Range(0, o.nodes.Count).All(k => (k - i) * (along(t, o) ? way : -way) <= 0 || (to(k) - to(i)) * way > 0);
            var looked = plan.Looked();
            plan.Trim((t, s, way) =>
            {
                if (!own.TryGetValue(t.name, out var o)) return s;
                if (o.Both)
                {
                    Func<int, double> to = i => { var v = place.Local(o.nodes[i].Value.Flat); return t.Nearest(place.left ? new V(-v.x, v.z) : v); }; var end = Tuple.Create(o, along(t, o) == way > 0); s += way * (most[o] - room(t));
                    if (taken.TryGetValue(end, out int was) && (to(was) - s) * way > -10) return to(was);
                    int next = Enumerable.Range(0, o.nodes.Count).Where(i => (to(i) - s) * way >= 0 && last(t, o, to, i, way)).OrderBy(i => (to(i) - s) * way).DefaultIfEmpty(-1).First(); if (next < 0) return s; // too short, which is told below
                    taken[end] = next; return to(next);
                }
                double best = 1e9;
                Func<int, double> at = i => { var v = place.Local(o.nodes[i].Value.Flat); return t.Nearest(place.left ? new V(-v.x, v.z) : v); };
                for (int i = 0; i < o.nodes.Count; i++) { double x = (at(i) - s) * way; if (x >= 0 && x < best && last(t, o, at, i, way)) best = x; }
                return s + way * (best < 1e9 ? best : 0);
            }, aside, into, place.rests, place.moving, place.endsStay);
            if (plan.legsBend) { string sharp = Warp.Sharp(plan, false); if (sharp != null && !Apart(plan, sharp)) return sharp; }
            string near = Short(place, plan); if (near != null && !Apart(plan, near)) return near;
            Kept(place, plan, own);
            var cut = new Pieces(plan, place.most); foreach (var t in plan.tracks) if (t.both && own.TryGetValue(t.name.Substring(0, 2), out var o3)) own[t.name] = o3; var posts = diagnostics ? PostList.Of(cut) : null;
            // As it is drawn a street can lie some decimetres deeper than it was worked out, and from 12 m on the game makes a tunnel of it: see Limits.cut.
            if (plan.limits.cut > 0 && plan.limits.raise == 0) foreach (var b in cut.bits)
            {
                if (own.ContainsKey(b.track)) continue; var c = new Curved(b.a, b.b, b.c, b.d); for (int i = 0; i <= 10; i++) { var at = c.At(i / 10.0); double deep = plan.Ground(at.Flat) - at.y; if (deep > kTunnel) return FormattableString.Invariant($"too steep to fit: {b.track} would be {deep:0.0} m deep at {at.Flat}, and that is a tunnel"); }
            }
            if (place.left) { cut.Mirror(); if (posts != null) foreach (var p in posts) p.at.x = -p.at.x; }
            var joints = diagnostics ? Looks.Of(plan, cut) : null;

            // Everything into the city, with the precision that the game has.
            Func<P, P> world = p => new P(new V((float)(p.x + place.origin.x), (float)(p.z + place.origin.z)), (float)p.y);
            var nodes = cut.nodes.Select(n => new Joined { at = world(n) }).ToList(); var roads = new List<Road>(); var used = new Dictionary<Old, List<int>>(); int met = 0;
            var splits = new Dictionary<Halved, Joined>();
            Action<Road, bool, Id, P, P, Halved> join = (x, start, id, at, end, split) =>
            {
                // The road is moved to the node, or to its lanes beside it, with its handle, so that it keeps its direction there.
                if (start) { x.b = Moved(x.b, x.a, end); x.a = end; } else { x.c = Moved(x.c, x.d, end); x.d = end; }
                int which = start ? x.bit.from : x.bit.to; var n = nodes[which]; n.at = at; if (split == null) { n.node = id; return; }
                // Nothing is there yet: both directions come to one new node, from which the highway's two go on.
                n.split = split; if (splits.TryGetValue(split, out var same)) nodes[which] = same; else splits[split] = n;
            };
            var joinedSides = new HashSet<string>(plan.snapped.Where(x => Sides.Is(x.Key.Item1)).Select(x => x.Key.Item2));
            // Two directions that close into one road at an open end get a node of their own there, also where one of the old road lies: that one goes. See Close.
            Func<string, int, bool> shuts = (name, end) => plan.tips.Any(x => x.Item2 == name && x.Item3 == end) && plan.tracks.FirstOrDefault(t => t.name == name) is Track t1 && plan.Shuts(t1) != null;
            foreach (var b in cut.bits)
            {
                var type = b.kind == Kind.Main && b.twoWay ? place.Both(b.track) : b.kind == Kind.Main ? place.Highway(b.track, b.lanes) : b.ring ? place.ring : b.kind == Kind.Ramp ? place.Ramp(b.lanes) ?? place.ramp : place.road != null && b.twoWay ? place.Road(b.track) : place.way ?? place.ring;
                if (type == null) return "this city has no one-way road unlocked for the roundabout";
                var x = new Road { bit = b, type = type, a = world(b.a), b = world(b.b), c = world(b.c), d = world(b.d) }; roads.Add(x);
                if (b.kind != Kind.Main && !(plan.winds && place.meets.Count > 0) && !(b.twoWay && (own.ContainsKey(b.track) || place.site.roadEnds.Count > 0)) && !joinedSides.Contains(b.track)) continue;
                foreach (bool start in new[] { true, false })
                {
                    int node = start ? b.from : b.to; if (cut.bits.Count(o => o.from == node || o.to == node) > 1) continue; // only the ends of what is new
                    var place2 = (start ? x.a : x.d).Flat; int i = -1; if (own.TryGetValue(b.track, out var o2) && !shuts(b.track, start ? -1 : 1)) { i = Enumerable.Range(0, o2.nodes.Count).OrderBy(k => (o2.nodes[k].Value.Flat - place2).Length).First(); if ((o2.nodes[i].Value.Flat - place2).Length >= 9) i = -1; }
                    if (i >= 0)
                    {
                        if (!used.TryGetValue(o2, out var at)) used[o2] = at = new List<int>();
                        var node2 = o2.nodes[i].Value; var end = node2;
                        if (o2.Both && !b.twoWay)
                        {
                            // Which direction it is, its own curve says: in the city, also where traffic keeps left.
                            bool with = (x.d.Flat - x.a.Flat).Dot(o2.ways[i]) > 0; end = new P(node2.Flat + V.Right(Math.Atan2(o2.ways[i].z, o2.ways[i].x)) * (with ? o2.aheadAt : o2.backAt), node2.y);
                        }
                        at.Add(i); join(x, start, o2.nodes[i].Key, node2, end, null);
                    }
                    else
                        // Traffic leaves the interchange where a new road ends, and comes in where one begins.
                        foreach (var m in place.meets)
                        {
                            // Where its lanes ended or began one by one on the way, it comes in at the node itself.
                            var tip = (start ? x.a : x.d).Flat; P to = b.twoWay && !m.road || !m.road && (m.at.Flat - tip).Length < (m.end.Flat - tip).Length ? m.at : m.end; if (m.road != (b.kind != Kind.Main && !plan.winds) || !(b.twoWay && !m.road) && !m.road && m.leaves == start || (to.Flat - tip).Length > 6) continue;
                            met += b.twoWay && !m.road ? 2 : 1; join(x, start, m.node, m.at, to, m.split); break;
                        }
                }
            }
            if (met < place.meets.Count) { string no = "a leg does not end at the road that it should run into: " + string.Join(", ", place.meets.Select(m => m.highway).Distinct()); if (!Apart(plan, no)) return no; }
            var remove = new List<Id>();
            foreach (var o in own.Values.Distinct())
            {
                if (o == street || o.looseFirst || o.looseLast)
                {
                    // Past a loose end what is new goes on by itself, and all of the old one makes way.
                    if (!used.TryGetValue(o, out var met2)) met2 = new List<int>(); int end = o.nodes.Count - 1, a = met2.Where(i => i < o.middle).DefaultIfEmpty(o.looseFirst ? 0 : -1).Min(), b = met2.Where(i => i >= o.middle).DefaultIfEmpty(o.looseLast ? end : -1).Max();
                    if (a < 0 || b < 0) { string no = o == street ? "the road that crosses the highway is not free for long enough on both sides of it" : "the highway is not free for long enough on both sides of the middle"; if (!Apart(plan, no)) return no; if (a < 0) a = 0; if (b < 0) b = end; }
                    for (int i = a; i < b; i++) remove.Add(o.edges[i]); continue;
                }
                if (!used.TryGetValue(o, out var at) || at.Count < 2 || o.Both && (at.Count != (plan.tracks.Any(t => t.both && own.TryGetValue(t.name, out var x) && x == o) ? 2 : 4) || at.Distinct().Count() != 2))
                {
                    const string kNo = "the highway is not free for long enough on both sides of the middle, or its two directions do not run side by side"; if (!Apart(plan, kNo)) return kNo;
                    // What the new one lies on goes all the same, or the game would call all of it an overlap.
                    at = at ?? new List<int>(); var over = plan.tracks.Where(t => own.TryGetValue(t.name, out var x) && x == o).ToList();
                    for (int i = 0; i < o.nodes.Count; i++) { var v = place.Local(o.nodes[i].Value.Flat); if (place.left) v = new V(-v.x, v.z); if (over.Any(t => { double s = t.Nearest(v); return s > t.first + 1 && s < t.Last - 1 && (t.At(s, out _) - v).Length < 40; })) at.Add(i); }
                    if (at.Count == 0) continue;
                }
                for (int i = at.Min(); i < at.Max(); i++) remove.Add(o.edges[i]);
            }
            remove.RemoveAll(e => e.Equals(default)); remove.AddRange(place.gone); remove = remove.Distinct().ToList();
            var parts = splits.SelectMany(s => Halves(place, s.Key, nodes.IndexOf(s.Value), nodes)).ToList(); if (place.blocked != null && !Apart(plan, place.blocked)) return place.blocked;
            needs.AddRange(remove); needs.AddRange(nodes.Where(n => n.node != null).Select(n => n.node.Value));

            var stubs = Close(place, plan, cut, roads, nodes); var closed = stubs.Select(x => x.Item3).ToList(); stubs.AddRange(parts);
            // Where both directions run into one road, they share its node.
            var number = new int[nodes.Count]; var shared = new List<Joined>();
            for (int i = 0; i < nodes.Count; i++)
            {
                int k = shared.FindIndex(n => ReferenceEquals(n, nodes[i]) || n.node != null && nodes[i].node != null && n.node.Value.Equals(nodes[i].node.Value)); if (k < 0) { k = shared.Count; shared.Add(nodes[i]); } number[i] = k;
            }
            nodes = shared; var dark = number.GroupBy(k => k).Where(g => g.Count() > 1).Select(g => g.Key).ToList(); // no traffic meets there
            // A ramp at an avenue is no crossing either, though the game would put lights on it.
            for (int n = 0; n < cut.nodes.Count; n++) { var at = cut.bits.Where(b => b.from == n || b.to == n).ToList(); if (at.Any(b => b.street) && at.Any(b => b.kind == Kind.Ramp) && !dark.Contains(number[n])) dark.Add(number[n]); }
            foreach (var x in parts) foreach (int k in new[] { number[x.Item1], number[x.Item2] }) if (nodes[k].node == null && !dark.Contains(k)) dark.Add(k);

            Func<V, V> real = v => place.left ? new V(-v.x, v.z) : v;
            Func<Tuple<string, string, int>, Place.Loose> looseOf = e => { var t = plan.tracks.FirstOrDefault(x => x.name == e.Item2); if (t?.floor == null || t.Extra) return null; return place.loosened.FirstOrDefault(o => (o.road == "road" ? t.kind == Kind.Road : t.kind == Kind.Main && t.name[0] == o.road[0]) && o.line.Nearest(real(t.p[e.Item3 > 0 ? t.Count - 1 : 0])) * o.way > 0); };
            // Both directions of a highway share an end.
            Func<IGrouping<string, Tuple<string, string, int>>, JObject> endOf = g =>
            {
                var at = g.Select(e => { var t = plan.tracks.First(x => x.name == e.Item2); int i = e.Item3 > 0 ? t.Count - 1 : 0; return new P(place.left ? new V(-t.p[i].x, t.p[i].z) : t.p[i], t.y[i]); }).ToList();
                // Where both close into one road a piece of that goes on after them, and the point stands on its end.
                if (closed.Count > 0 && g.Any(e => plan.tracks.First(x => x.name == e.Item2) is Track t && t.kind == Kind.Main && plan.Closes(t) != null))
                {
                    var mid = world(new P(new V(at.Average(p => p.x), at.Average(p => p.z)), at.Average(p => p.y))); var last = closed.OrderBy(c => (c[0].Flat - mid.Flat).Length).First();
                    if ((last[0].Flat - mid.Flat).Length < 40) { var zero = world(new P(new V(), 0)); at = new List<P> { new P(last[3].Flat - zero.Flat, last[3].y - zero.y) }; }
                }
                if (place.joins == "star")
                {
                    // Each leg can lie in another direction, so its end turns it.
                    var end = new V(at.Average(p => p.x), at.Average(p => p.z)); double more = 0; if (!plan.tips.Contains(g.First())) { var e = g.First(); var t = plan.tracks.First(x => x.name == e.Item2); if (place.site.oldEnds.Where(o => o.Of(t)).Select(o => (V?)real(o.at)).OrderByDescending(v => v.Value.Dot(end)).FirstOrDefault() is V rest) { more = Math.Max(0, rest.Length - end.Length); end = rest; } } return new JObject { ["setting"] = Settings.kStub + "@" + g.Key, ["heading_deg"] = Math.Round(((90 - Math.Atan2(end.z, end.x) * 180 / Math.PI) % 360 + 360) % 360, 2), ["at"] = At(world(new P(end, at.Average(p => p.y)))), ["length_m"] = Math.Round(plan.Length(g.Key) + more, 1), ["level_m"] = Math.Round(plan.Level(g.Key), 1) };
                }
                if (Sides.Is(g.Key) && plan.bases.TryGetValue(g.Key, out var from))
                {
                    // It counts from where it may begin to bend. Traffic: 1 leaves the interchange there, -1 comes in, 0 both.
                    var t = plan.tracks.First(x => x.name == g.First().Item2); int end = g.First().Item3; double goes = place.left ? Math.PI - from.way : from.way, need = plan.rests.TryGetValue(t.name, out var rest) ? (end > 0 ? rest[1] : rest[0]) : from.station;
                    return new JObject { ["setting"] = Settings.kStub + "@" + g.Key, ["leg"] = g.Key, ["track"] = t.name, ["from"] = At(world(new P(place.left ? new V(-from.at.x, from.at.z) : from.at, at[0].y))), ["needs_m"] = Math.Round((need - from.station) * end, 1), ["traffic"] = t.twoWay ? 0 : end, ["heading_deg"] = Math.Round(((90 - goes * 180 / Math.PI) % 360 + 360) % 360, 2), ["at"] = At(world(at[0])), ["length_m"] = Math.Round(plan.Length(g.Key), 1), ["level_m"] = Math.Round(plan.Level(g.Key), 1) };
                }
                if (looseOf(g.First()) is Place.Loose old)
                {
                    // An open end of a road that is there: it counts from where what is new may begin to bend, behind the last ramp and never on the old road.
                    var need = g.Select(e => { var t = plan.tracks.First(x => x.name == e.Item2); return plan.rests.TryGetValue(t.both ? t.name.Substring(0, 2) : t.name, out var rest) ? old.line.Nearest(real(t.At(e.Item3 > 0 ? rest[1] : rest[0], out _))) * old.way : 0; }).Max(); double last = g.Select(e => { var t = plan.tracks.First(x => x.name == e.Item2); return old.line.Nearest(real(t.p[e.Item3 > 0 ? t.Count - 1 : 0])) * old.way + (shuts(e.Item2, e.Item3) ? Plan.kStub : 0); }).Max();
                    // Where the interchange ends before that, the point stands on the open end.
                    if (last < old.last) last = old.last; double begins = Math.Max(old.last, old.from ?? Math.Ceiling(need + Sides.kRamp)), s = old.line.Station(old.line.Index(begins * old.way)); V begin = old.line.At(s, out double goes), tip = old.line.At(last * old.way, out _); if (old.way < 0) goes += Math.PI;
                    double high = last > old.last ? at.Average(p => p.y) : old.line.Height(last * old.way); return new JObject { ["setting"] = Settings.kStub + "@" + g.Key, ["leg"] = old.leg, ["track"] = old.road, ["open_end"] = At(world(new P(old.line.At(old.last * old.way, out _), old.line.Height(old.last * old.way)))), ["from"] = At(world(new P(begin, old.line.Height(s)))), ["from_m"] = Math.Round(begins, 1), ["needs_m"] = Math.Round(need - s * old.way, 1), ["traffic"] = 0, ["heading_deg"] = Math.Round(((90 - goes * 180 / Math.PI) % 360 + 360) % 360, 2), ["at"] = At(world(new P(tip, high))), ["length_m"] = Math.Round(last - need, 1), ["level_m"] = 0.0 };
                }
                if (plan.winds)
                {
                    // Pulled around the circles, an end changes its phase. heading_deg is the direction from the middle of the place, as for a star, and goes_deg the one in which the road goes on.
                    var end = new V(at.Average(p => p.x), at.Average(p => p.z)); var first = g.First(); var road = plan.tracks.First(x => x.name == first.Item2); double goes = road.heading[first.Item3 > 0 ? road.Count - 1 : 0] + (first.Item3 > 0 ? 0 : Math.PI); goes = ((90 - (place.left ? Math.PI - goes : goes) * 180 / Math.PI) % 360 + 360) % 360;
                    return new JObject { ["setting"] = Settings.kStub + "@" + g.Key, ["goes_deg"] = Math.Round(goes, 2), ["phase"] = g.Key == Spiral.kBridge ? Spiral.kStart : Spiral.kPhase + g.Key.Substring(Spiral.kLeg.Length), ["heading_deg"] = Math.Round(((90 - Math.Atan2(end.z, end.x) * 180 / Math.PI) % 360 + 360) % 360, 2), ["at"] = At(world(new P(end, at.Average(p => p.y)))), ["length_m"] = Math.Round(plan.Length(g.Key), 1), ["level_m"] = 0 };
                }
                // Which way the road leaves the crossing towards this end, and the entry of the question that bends that side.
                bool second = g.Key[0] != 'A'; var line = second ? place.site.road ?? place.site.b?.middle : place.site.a.middle; var middle = line.At(0, out double way); double arm = second ? 0 : plan.bow / 2; var there = new V(at.Average(p => p.x), at.Average(p => p.z)); if (place.left) { way = Math.PI - way; arm = -arm; middle = new V(-middle.x, middle.z); }
                bool behind = (there - middle).Dot(V.Along(way)) < 0;
                // A short leg that was bent far can end on the other side of the crossing: there the direction in which its road goes at the crossing tells, for the arm of a Y as well.
                if (place.site.bends.Count + place.site.goals.Count > 0) { var e = g.First(); var t = plan.tracks.First(x => x.name == e.Item2); t.At(Math.Max(t.first, Math.Min(t.Last, 0)), out double goes); if (place.left) goes = Math.PI - goes; if (e.Item3 < 0) goes += Math.PI; behind = Math.Cos(goes - (way + Math.PI - arm)) > Math.Cos(goes - (way + arm)); }
                string leg = (!second ? "A" : place.site.road != null ? "road" : "B") + (behind ? "_behind" : "_ahead"); way += behind ? Math.PI - arm : arm;
                return new JObject { ["setting"] = Settings.kStub + "@" + g.Key, ["leg"] = leg, ["bend"] = (second ? "second_" : "") + (behind && !place.site.ends || behind && !second ? "bend_behind_radius" : "bend_radius"), ["heading_deg"] = Math.Round(((90 - way * 180 / Math.PI) % 360 + 360) % 360, 2), ["at"] = At(world(new P(new V(at.Average(p => p.x), at.Average(p => p.z)), at.Average(p => p.y)))), ["length_m"] = Math.Round(plan.Length(g.Key), 1), ["level_m"] = Math.Round(plan.Level(g.Key), 1) };
            };
            // One that somebody pulled or put on a height can go up and down as well.
            var ends = new JArray(plan.tips.Concat(plan.spare.Where(e => !plan.tips.Concat(plan.snapped.Select(x => x.Key)).Any(x => x.Item1 == e.Item1))).GroupBy(e => e.Item1).Select(g =>
            {
                var o = endOf(g); string leg = (string)o["leg"]; if (plan.winds /* its bridge has a height of its own, and its legs come down to the ground */ || !place.site.given.Keys.Any(k => k.IndexOf('@') is int i && i > 0 && (k.Substring(i + 1) == g.Key && (k.StartsWith(Settings.kStub, StringComparison.Ordinal) || k.StartsWith(EndHeight.kSet, StringComparison.Ordinal)) || leg != null && k.Substring(i + 1) == leg && !k.StartsWith(Settings.kStub, StringComparison.Ordinal) && k.StartsWith("leg_", StringComparison.Ordinal)))) return o;
                o["height_m"] = Math.Round(EndHeight.Now(plan, g.Key), 1); foreach (bool up in new[] { true, false }) { var way = EndHeight.Next(plan, g.Key, up); var w = new JObject(); if (way.to != null) w["to_m"] = way.to.Value; else { w["no"] = way.why; if (way.lacks > 0) w["lacks_m"] = way.lacks; if (way.lacks > 0 && leg != null && new V((double)o["at"][0] - place.origin.x, (double)o["at"][2] - place.origin.z).Length + way.lacks - 10 > Settings.kLedFar && place.site.given.Keys.Any(k => k.StartsWith("leg_", StringComparison.Ordinal) && !k.StartsWith(Settings.kStub, StringComparison.Ordinal) && k.EndsWith("@" + leg, StringComparison.Ordinal))) w["full"] = true; } o[up ? "up" : "down"] = w; } return o;
            }));
            // The same for those that run into a road which is there: where they meet it, and which one that is.
            var snapped = new JArray(plan.snapped.GroupBy(e => e.Key.Item1).Select(g =>
            {
                string id = g.First().Value; var o = endOf(g.Select(e => e.Key).GroupBy(e => e.Item1).First()); if (plan.winds)
                {
                    // It bends to that road, so where its line would go says where on the circles it is.
                    double round = (place.left != place.site.flipped ? -1 : 1) * plan.lies[g.Key == Spiral.kBridge ? Spiral.kStart : Spiral.kPhase + g.Key.Substring(Spiral.kLeg.Length)] + (g.Key == Spiral.kBridge ? 180 : 0); o["goes_deg"] = Math.Round(((place.heading + round) % 360 + 360) % 360, 2); o["aside_m"] = Math.Round((plan.lies[Spiral.kRadius] + Spiral.kSeen) * (place.left != place.site.flipped ? 1 : -1) * (g.Key == Spiral.kBridge ? -1 : 1), 1);
                }
                var at = place.meets.Where(m => m.highway.ToString() == id).SelectMany(m => m.split == null ? new[] { m.at } : new[] { m.split.rightAt, m.split.leftAt }).ToList(); if (at.Count == 0) return null; var apart = place.meets.First(m => m.highway.ToString() == id).split; if (apart != null) o["length_m"] = Math.Round((double)o["length_m"] + apart.back, 1);
                o["at"] = At(new P(new V(at.Average(p => p.x), at.Average(p => p.z)), at.Average(p => p.y))); o["joins"] = id; var both = place.meets.First(m => m.highway.ToString() == id).both; if (both != null) o["two_way"] = both.name; return o;
            }).Where(o => o != null));
            // How far out each new road follows the land. The line on the map goes through all of these (see Lookout). One that is there is built anew only as far as it has to be, and the line never lies nearer than that: a distance that is set is a limit and moves no road (R, 30 December 2026). Those without a setting can't be changed: one that is joined, and a side without a road.
            const double kPast = 120; var lookout = new JArray(); var legs = new List<KeyValuePair<double, double>>(); Func<V, double> wayOf = v => Math.Atan2(v.z, v.x);
            Func<double, double, double> reach = (way, wide) => plan.tracks.Where(t => t.kind != Kind.Fixed).SelectMany(t => t.p).Select(real).Where(v => v.Length > 1 && Math.Abs(Math.IEEERemainder(wayOf(v) - way, 2 * Math.PI)) < wide).Select(v => v.Length).DefaultIfEmpty(0).Max() + kPast;
            Action<string, double, double, bool> leg = (name, way, far, there) =>
            {
                V v = V.Along(way) * far; legs.Add(new KeyValuePair<double, double>(way, far)); var o = new JObject { ["heading_deg"] = Math.Round(((90 - way * 180 / Math.PI) % 360 + 360) % 360, 2), ["far_m"] = Math.Round(far, 1), ["at"] = At(world(new P(v, (place.site.real ?? place.site.land)(real(v))))) };
                if (name != null) o["setting"] = Lookout.kSet + "@" + name; if (there) o["there"] = true; lookout.Add(o);
            };
            Func<string, int, V> tipOf = (track, end) => { var t = plan.tracks.First(x => x.name == track); return real(t.p[end > 0 ? t.Count - 1 : 0]); };
            // A road in two halves has ends in the middle too. The two directions of a new two-way highway are one track by now, with a name of its own, so of those the places far out count.
            Func<Plan.Seen, bool, bool> open = (e, same) => !Sides.Is(e.end) && plan.tips.Any(x => x.Item1 == e.end && (!same || x.Item2 == e.track && x.Item3 == e.side));
            foreach (var g in looked.Where(e => e.there || open(e, false)).GroupBy(e => e.end))
            {
                var mine = g.Where(e => e.there || open(e, true)).ToList(); if (mine.Count == 0) { double farthest = g.Max(e => e.at.Length); mine = g.Where(e => e.at.Length > farthest / 2).ToList(); } var at = mine.Select(e => real(e.at)).ToList(); V v = at.Aggregate((a, b) => a + b) * (1.0 / at.Count); double far = v.Length;
                if (g.First().there) far = Math.Min(Lookout.kMost, plan.tracks.Where(t => t.floor != null && (t.kind == Kind.Main || t.kind == Kind.Road && !t.level)).SelectMany(t => new[] { tipOf(t.name, -1), tipOf(t.name, 1) }).Where(x => x.Length > 1 && Math.Abs(Math.IEEERemainder(wayOf(x) - wayOf(v), 2 * Math.PI)) < 0.3).Select(x => x.Length).Concat(new[] { far, g.Max(e => e.limit) }).Max());
                leg(g.Key, wayOf(v), far, g.First().there);
            }
            foreach (var t in plan.tracks.Where(t => t.kind == Kind.Main || t.kind == Kind.Road && !t.level).ToList())
                foreach (int end in new[] { -1, 1 }) { V v = tipOf(t.name, end); if (v.Length > kPast && legs.All(l => Math.Abs(Math.IEEERemainder(l.Key - wayOf(v), 2 * Math.PI)) > 0.3)) leg(null, wayOf(v), reach(wayOf(v), 0.2), false); }
            foreach (var l in legs.OrderBy(l => (l.Key + 4 * Math.PI) % (2 * Math.PI)).ToList())
            {
                double gap = legs.Select(x => ((x.Key - l.Key) % (2 * Math.PI) + 2 * Math.PI) % (2 * Math.PI)).Where(x => x > 1e-6).DefaultIfEmpty(2 * Math.PI).Min(); if (gap > 2.6) leg(null, l.Key + gap / 2, reach(l.Key + gap / 2, 0.8), false);
            }
            // The points to pull them lie beside the road and not on it, where it covered them (R, 30 December 2026): so far from its edge, or from that of a ramp right beside it, on either side.
            const double kAside = 20, kReach = 30; var ring = legs.Count == 0 ? null : new Lookout(legs);
            Func<double, double, int, double> edge = (way, far, side) =>
            {
                V u = V.Along(way), right = new V(u.z, -u.x) * side; double e = 0;
                double end = plan.tracks.Where(t => t.kind == Kind.Main || t.kind == Kind.Road).SelectMany(t => t.p).Select(real).Where(v => Math.Abs(v.Dot(right)) < 80).Select(v => v.Dot(u)).DefaultIfEmpty(far).Max(); far = Math.Min(far, end); // a new road ends before the line, and may be pulled out to it
                foreach (var x in plan.tracks.Where(t => t.kind != Kind.Fixed).SelectMany(t => t.p.Select(real).Where(v => Math.Abs(v.Dot(u) - far) < kReach).Select(v => new { own = t.kind == Kind.Main || t.kind == Kind.Road, at = v.Dot(right), half = t.width / 2 })).OrderBy(x => x.own ? 0 : 1).ThenBy(x => x.at))
                    if (x.own ? Math.Abs(x.at) < 80 : x.at > 0 && x.at - x.half < e + kAside + 7) e = Math.Max(e, x.at + x.half);
                return e;
            };
            foreach (JObject o in lookout) if (o["setting"] != null)
            {
                double way = (90 - (double)o["heading_deg"]) * Math.PI / 180, far = (double)o["far_m"];
                o["beside"] = new JArray(new[] { 1, -1 }.Select(side => { V v = ring.Beside(way, side * (edge(way, far, side) + kAside)); return At(world(new P(v, (place.site.real ?? place.site.land)(real(v))))); }));
            }
            int order = Layers.Of(plan); var size = plan.Size; var count = new Dictionary<string, int>();
            json = new JObject
            {
                ["type"] = recipe.name, ["about"] = recipe.about,
                ["size_m"] = new JArray((int)Math.Round(size.x), (int)Math.Round(size.z)), ["across_m"] = (int)Math.Round(plan.across), ["highest_road_m"] = (int)Math.Round(plan.High), ["elevation_m"] = Math.Round(plan.limits.raise, 2), ["tightest_ramp_m"] = (int)Math.Round(plan.Ramps.Min(t => t.radius)),
                ["extremes"] = Extremes(plan), ["steeper"] = plan.limits.rampSlope > place.site.limits.rampSlope + 1e-9, ["steep_street"] = plan.limits.roadSlope > place.site.limits.roadSlope + 1e-9, ["on_land"] = plan.street, ["goes_on"] = place.goesOn, ["tighter"] = plan.tighter, ["weaves"] = plan.weaves ?? recipe.weaves, ["flipped"] = place.site.flipped, ["lookout"] = lookout, ["layers"] = order, ["ramp_levels"] = new JObject((plan.winds ? new List<Stack.Level>() : Stack.Of(plan)).Select(l => new JProperty(l.ramp, new JArray(l.now, l.least, l.most)))), ["levels_gave"] = new JArray(plan.gave.OrderBy(x => x, StringComparer.Ordinal)), ["swapped"] = new JArray(plan.swapped), ["right_turns"] = new JObject(plan.turns.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => new JProperty(x.Key, new JArray((plan.homes.TryGetValue(x.Key, out var home) ? x.Value.Concat(home) : x.Value).Select(v => Math.Round(v, 4)))))), ["road_ends"] = new JObject(plan.rests.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => new JProperty(x.Key, new JArray(x.Value.Select(v => Math.Round(v, 2)))))),
                ["settings_used"] = new JObject(plan.used.Select(u => new JProperty(u.Key, u.Value))), ["can_pull"] = new JArray(plan.Ramps.Select(t => t.name).Where(plan.can.Contains)), ["ramp_pulls"] = new JObject(plan.pulled.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => new JProperty(x.Key, Pulled(place, x.Value)))), ["ramp_settings"] = new JObject(plan.ramps.Select(u => new JProperty(u.Key, Math.Round(u.Value, 3)))),
                ["nodes"] = new JArray(nodes.Select(n => { var o = new JObject { ["at"] = At(n.at) }; if (n.node != null) o["joins"] = n.node.Value.ToString(); return o; })),
                ["roads"] = new JArray(roads.Select(x =>
                {
                    count.TryGetValue(x.bit.track, out int k); count[x.bit.track] = ++k;
                    return Laid(x.Against, new JObject
                    {
                        ["prefab"] = x.type.name, ["from"] = number[x.bit.from], ["to"] = number[x.bit.to], ["curve"] = new JArray(At(x.a), At(x.b), At(x.c), At(x.d)), ["flags"] = Flags(place, x.bit, x.type),
                        ["name"] = FormattableString.Invariant($"{x.bit.track}\t{k}/{cut.bits.Count(o => o.track == x.bit.track)}")
                    });
                }).Concat(stubs.Select((x, i) => Laid(x.Item5, new JObject
                {
                    ["prefab"] = x.Item4.name, ["from"] = number[x.Item1], ["to"] = number[x.Item2], ["curve"] = new JArray(x.Item3.Select(At)), ["flags"] = new JObject { ["general"] = 0, ["left"] = 0, ["right"] = 0 }, ["name"] = FormattableString.Invariant($"stub {i + 1}\t1/1")
                })))),
                ["remove"] = new JArray(remove.Select(e => e.ToString())), ["lights"] = new JArray(cut.lights.Select(n => number[n]).Distinct()), ["no_lights"] = new JArray(dark), ["ends"] = ends, ["joined_ends"] = snapped,
                ["lanes"] = new JArray(plan.mouths.Where(m => m.host.kind == Kind.Main && !m.host.collector && m.side != Side.On && m.mate == null && !m.runs && !m.host.both && m.extra > 0).Select(m =>
                {
                    // Where the extra lane of the highway for this ramp begins, or ends, and which way it gets longer.
                    double s = m.station + (m.leaves ? -1 : 1) * m.extra; V on = m.host.At(s, out double h), away = V.Along(h) * (m.leaves ? -1 : 1); if (place.left) { on = new V(-on.x, on.z); away = new V(-away.x, away.z); } var there = At(world(new P(on, m.host.Height(s)))); var further = At(world(new P(on + away * 10, m.host.Height(s))));
                    return new JObject { ["ramp"] = m.ramp.name, ["at"] = there, ["away"] = further, ["length_m"] = Math.Round(plan.Lane(m.leaves), 1), ["entry"] = !m.leaves };
                }))
            };
            bool whole = plan.faults == null || plan.faults.Count == 0; // the search for the nearest shape finds some that have none
            if (whole && !recipe.drawn) Solver.Count(plan, recipe);
            if (plan.weak > 0)
            {
                json["weak_joints"] = plan.weak; // the tool looks further then: see Planner.Weak
                var weak = new List<P>(); Levels.Splits(plan, weak); json["weak_at"] = new JArray(weak.Select(q => At(world(place.left ? new P(new V(-q.x, q.z), q.y) : q))));
            }
            if (whole && Solver.Lifts(plan, recipe) is double lifts && lifts > 0) { json["old_raised_m"] = Math.Round(lifts, 1); json["old_on_walls_m"] = Math.Round(plan.OnWalls()); }
            if (plan.limits.cut > 0) json["cutting"] = true;
            if (plan.aloft > 0) json["raised_m"] = plan.aloft; if (plan.air > 0) { json["air_m"] = Math.Round(plan.air, 1); json["air_most_m"] = plan.AirMost; } // see Planner.Down
            if (plan.faults != null) { json["breaks"] = new JArray(plan.faults.OrderByDescending(f => f.weight).Select(f => { var x = new JObject { ["code"] = Solving.Code(f.text), ["text"] = f.text }; double metres = Solver.Miss(f.text); if (metres > 0) x["missing_m"] = (int)metres; return x; })); json["joined"] = m_Joined; }
            if (!diagnostics) return null;
            json["joints"] = new JArray(joints.Select(j => new JObject { ["ramp"] = j.ramp, ["road"] = j.host, ["leaves"] = j.leaves, ["at"] = At(world(j.at)), ["angle_deg"] = j.angle, ["angle_after_30_m_deg"] = j.later, ["ramp_slope_pct"] = j.rampSlope, ["road_slope_pct"] = j.hostSlope, ["slopes_apart_pct"] = j.slopeOff, ["heights_apart_m"] = j.step, ["ramp_piece_m"] = j.length }));
            json["posts"] = new JArray(posts.Select(p => new JObject { ["road"] = p.track, ["at"] = At(world(p.at)), ["between_nodes"] = p.between, ["room_m"] = p.room }));
            return null;
        }

        /// <summary>The pieces from the end of a normal road to a highway: see Halved.Pieces. Gives the numbers of their nodes as well.</summary>
        private static List<Tuple<int, int, P[], RoadType, bool>> Halves(Place place, Halved s, int from, List<Joined> nodes)
        {
            var r = new List<Tuple<int, int, P[], RoadType, bool>>(); var all = s.Pieces(place.site.limits.lane);
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i].Key; bool half = i >= s.steps.Count, last = half || !s.Splits && i == s.steps.Count - 1, right = !half || i == s.steps.Count; nodes.Add(last ? new Joined { at = c[3], node = right ? s.right : s.left } : new Joined { at = c[3] }); int end = nodes.Count - 1;
                // Traffic that leaves the interchange keeps to its side.
                r.Add(!half || right != place.left ? Tuple.Create(from, end, c, all[i].Value, false) : Tuple.Create(end, from, c.Reverse().ToArray(), all[i].Value, false)); if (!half) from = end;
            }
            return r;
        }

        /// <summary>
        /// Where a new highway closes into a two-way road: both directions get one node, each beside it on its own lanes, and a piece of that road goes on
        /// from there. Gives those pieces: numbers of their nodes and their curves.
        /// </summary>
        private static List<Tuple<int, int, P[], RoadType, bool>> Close(Place place, Plan plan, Pieces cut, List<Road> roads, List<Joined> nodes)
        {
            var r = new List<Tuple<int, int, P[], RoadType, bool>>();
            Func<string, bool, Road> last = (name, start) => roads.Where(x => x.bit.track == name).FirstOrDefault(x => { int n = start ? x.bit.from : x.bit.to; return nodes[n].node == null && nodes[n].split == null && cut.bits.Count(o => o.from == n || o.to == n) == 1; });
            foreach (string name in new[] { "A+", "A-", "B+", "B-" })
            {
                var one = place.Both(name); if (one == null) continue;
                // Out of the interchange on one of them, into it on the other. A leg that joins a highway which is there has its node already.
                string back = name.Substring(0, 1) + (name[1] == '+' ? "-" : "+"); Road off = last(name, false) ?? last(name + " on", false), on = last(back, true) ?? last(back + " on", true); if (off == null || on == null || (off.d.Flat - on.a.Flat).Length > 40) continue;
                V u = off.d.Flat - off.c.Flat, w = on.a.Flat - on.b.Flat; u = u * (1 / u.Length) + w * (1 / w.Length); u = u * (1 / u.Length); double rise = (off.d.y - off.c.y) / (off.d.Flat - off.c.Flat).Length, y = (off.d.y + on.a.y) / 2; var right = V.Right(Math.Atan2(u.z, u.x));
                Func<V, double, P> at = (v, h) => new P(new V((float)v.x, (float)v.z), (float)h); var node = at((off.d.Flat + on.a.Flat) * 0.5, y);
                bool against = place.Turned(name) == Along(place, name, node.Flat, u); double aside = one.Beside(against) * (place.left ? -1 : 1), beyond = one.Beside(!against) * (place.left ? -1 : 1);
                P outward = at(node.Flat + right * aside, y), inward = at(node.Flat - right * beyond, y);
                off.c = Moved(off.c, off.d, outward); off.d = outward; on.b = Moved(on.b, on.a, inward); on.a = inward;
                nodes[off.bit.to].at = node; nodes[on.bit.from] = nodes[off.bit.to];
                // It begins as steep as the two are there, and then goes to the ground, as far as it can without a steep piece in the middle.
                double third = Plan.kStub / 3, begin = y + rise * third, steep = 0.05 * third * 2; var far = node.Flat + u * Plan.kStub; var local = place.Local(far); double land = place.site.land(place.left ? new V(-local.x, local.z) : local), end = Math.Max(begin - steep, Math.Min(begin + steep, land));
                P c1 = at(node.Flat + u * third, begin), c2 = at(far - u * third, (begin + end) / 2), d = at(far, end); nodes.Add(new Joined { at = d }); r.Add(Tuple.Create(off.bit.to, nodes.Count - 1, new[] { node, c1, c2, d }, one, one.Uneven && against));
            }
            return r;
        }

        /// <summary>Notes that a plan which may break rules does not join what it should. False for any other.</summary>
        private bool Apart(Plan plan, string why) { if (plan.faults == null) return false; m_Joined = false; plan.Note(why, 3); return true; }

        private static P Moved(P handle, P from, P to) => new P(handle.Flat + to.Flat - from.Flat, handle.y + to.y - from.y);

        /// <summary>So many metres off along a road is still the same place, and so much steeper still as steep (the solver rounds).</summary>
        private const double kSamePlace = 50, kSameSlope = 0.005;

        /// <summary>
        /// The steepest grade of each kind of road in percent, and the tightest bend of loops and other ramps in metres, by the names of the settings that limit them.
        /// Grades hold for a stretch of about 24 m: a single step of the solver is rounded and says little.
        /// </summary>
        private static JObject Extremes(Plan plan)
        {
            var r = new JObject(); Action<string, double, bool> keep = (name, v, most) => { if (r[name] == null || (most ? v > (double)r[name] : v < (double)r[name])) r[name] = Math.Round(v, 1); };
            // How steeply it rises over 24 m up to each place, 0 where the plan doesn't count it.
            Func<Track, double[], int, double> rise = (t, y, i) => { int n = Math.Max(1, Math.Min(t.Count - 1, (int)Math.Round(24 / t.step))); return i >= n && i < t.Count && plan.Counts(t, i) && plan.Counts(t, i - n) ? (y[i] - y[i - n]) / (n * t.step) : 0; };
            // The road that was there ran as steeply, the same way and at about the same place. A steep part elsewhere excuses nothing.
            Func<Track, int, double, bool> before = (t, i, v) => { if (t.floor == null || t.floor.Length != t.Count) return false; int near = (int)Math.Round(kSamePlace / t.step); for (int k = Math.Max(0, i - near); k <= Math.Min(t.Count - 1, i + near); k++) if (rise(t, t.floor, k) * Math.Sign(v) >= Math.Abs(v) - kSameSlope) return true; return false; };
            foreach (var t in plan.tracks.Where(t => t.kind != Kind.Fixed))
            {
                if (t.kind == Kind.Ramp && t.radius > 0 && t.radius < 5000) keep(t.name.StartsWith("loop", StringComparison.Ordinal) || t.turned > 4 ? "least_loop_radius" : "least_ramp_radius", t.radius, false); if (t.level) continue;
                string name = t.kind == Kind.Main ? "highway_slope" : t.kind == Kind.Ramp ? "ramp_slope" : "road_slope"; double most = 0, added = 0; for (int i = 0; i < t.Count; i++) { double v = rise(t, t.y, i), v1 = Math.Abs(v); most = Math.Max(most, v1); if (v1 > added && !before(t, i, v)) added = v1; } keep(name, most * 100, true); if (t.kind != Kind.Ramp) keep(name + "_added", added * 100, true);
            }
            if (r["least_ramp_radius"] == null && r["least_loop_radius"] == null && plan.tracks.Any(t => t.kind == Kind.Ramp)) keep("least_ramp_radius", plan.lies.TryGetValue(Spiral.kRadius, out double circles) ? circles : 5000, false); // all of them are straight, and the panel always shows a number
            return r;
        }

        /// <summary>How a ramp was pulled: where the settings say, how far aside it could go, its tightest bend, where it is held, and how it would run without.</summary>
        private static JObject Pulled(Place place, Pull.Done d)
        {
            Func<V, JArray> at = v => new JArray(Math.Round((place.left ? -v.x : v.x) + place.origin.x, 2), Math.Round(v.z + place.origin.z, 2));
            return new JObject { [Pull.kAt] = Math.Round(d.at, 4), [Pull.kAside] = Math.Round(d.asked, 2), ["came"] = Math.Round(d.came, 2), [Pull.kMoveAside] = Math.Round(d.move.x, 2), [Pull.kMoveAhead] = Math.Round(d.move.z, 2), ["moved"] = new JArray(Math.Round(d.moved.x, 2), Math.Round(d.moved.z, 2)), ["ahead"] = new JArray(Math.Round(place.left ? -d.ahead.x : d.ahead.x, 5), Math.Round(d.ahead.z, 5)), ["tightest_m"] = (int)Math.Round(d.tightest), ["at"] = at(d.place), ["without"] = new JArray(d.before.Where((v, i) => i % 2 == 0 || i == d.before.Length - 1).Select(at)) };
        }
        private static JArray At(P p) => new JArray(new JValue((float)p.x), new JValue((float)p.y), new JValue((float)p.z));

        /// <summary>Whether this way runs along the line of a highway there. A type can count its two directions the other way round, so their names do not say it.</summary>
        private static bool Along(Place place, string track, V at, V way)
        {
            var line = (track[0] == 'B' ? place.site.b : place.site.a).middle; Func<V, V> to = v => place.left ? new V(-v.x, v.z) : v; line.At(line.Nearest(to(place.Local(at))), out double h); return V.Along(h).Dot(to(way)) > 0;
        }

        /// <summary>A road of a plan that has to be laid from its last point to its first one says so.</summary>
        private static JObject Laid(bool against, JObject road) { if (against) road["against"] = true; return road; }

        /// <summary>The turns that a road may not make at its ends, as the game marks them: for its end on its right side, for its start on its left, and
        /// the other way round where traffic keeps left.</summary>
        private static JObject Flags(Place place, Bit b, RoadType road)
        {
            var f = place.turns; Func<Turning, uint> side = t => (((t & Turning.Left) != 0 ? f.left : 0) | ((t & Turning.Right) != 0 ? f.right : 0) | ((t & Turning.Straight) != 0 ? f.straight : 0)) & road.sides;
            uint end = side(b.banTo), start = side(b.banFrom);
            return new JObject { ["general"] = 0, ["left"] = place.left ? end : start, ["right"] = place.left ? start : end };
        }

        /// <summary>Why a leg does not end before the highway that it should meet, or null.</summary>
        private static string Short(Place place, Plan plan)
        {
            foreach (var s in place.stumps)
            {
                double far = plan.tracks.Where(t => t.kind == Kind.Main).SelectMany(t => new[] { t.p[0], t.p[t.Count - 1] }).Where(p => p.Length > 1 && p.Dot(s.way) / p.Length > 0.8).Select(p => p.Dot(s.way)).DefaultIfEmpty(0).Max();
                if (far > s.far - 20) return FormattableString.Invariant($"its leg is {far:0} m long, and the highway {s.highway} that it should meet begins {s.far:0} m from the crossing");
            }
            return null;
        }
    }
}
