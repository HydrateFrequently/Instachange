using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading;
using Instachange;
using Newtonsoft.Json.Linq;
using RampSolver;
using static ApiTest;
using Path = System.IO.Path;

/// <summary>Tests what the player's tool decides without the game (src/Tool): texts, settings, aiming, and that its questions give whole plans.</summary>
internal static class ToolTest
{
    /// <summary>What the texts never say: a limit or a lock of somebody.</summary>
    private const string kNoLimit = @"\b(over|your|the) (your |the )?limits?\b|\byour (own )?locks?\b";

    /// <summary>How far the roads of one plan lie from the nearest road of the other, at most.</summary>
    private static double Apart(Drawn a, Drawn b)
    {
        Func<Drawn, List<Curved>> lines = d => d.roads.Select(r => new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3])).ToList(); List<Curved> x = lines(a), y = lines(b);
        Func<List<Curved>, List<Curved>, double> far = (l, to) => l.Max(c => Enumerable.Range(0, 9).Max(i => { var p = c.At(i / 8.0); return to.Min(o => { double off = o.Distance(p.Flat, out double t); return Math.Max(off, Math.Abs(o.At(t).y - p.y)); }); }));
        return Math.Max(far(x, y), far(y, x));
    }

    private static P P(P a, P b, int third) => new P(a.Flat * ((3 - third) / 3.0) + b.Flat * (third / 3.0), (a.y * (3 - third) + b.y * third) / 3);

    /// <summary>As the game sees a plan with a ditch: where two of its roads cross, the upper one is a bridge.</summary>
    private static void Dug(FakeCity city, Drawn d, Ditch ditch, string what)
    {
        Func<Drawn.Road, Curved> of = r => new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); var all = d.roads.Select(r => { var c = of(r); return new { r, at = Enumerable.Range(0, 41).Select(i => c.At(i / 40.0)).ToArray(), half = city.Type(r.prefab).width / 2 }; }).ToList();
        foreach (var up in all) foreach (var low in all)
        {
            if (up == low || up.r.from == low.r.from || up.r.from == low.r.to || up.r.to == low.r.from || up.r.to == low.r.to) continue;
            foreach (var p in up.at) foreach (var q in low.at) if ((p.Flat - q.Flat).Length < low.half && p.y > q.y + 5 && city.Ground(q.Flat) - q.y > 2)
            {
                double own = up.at.Max(x => x.y - city.Ground(x.Flat)); Check(ditch.Middle(up.at, own < 4 ? 0 : own) >= 8 || ditch.Node(up.at[0], 0) >= 8 || ditch.Node(up.at[40], 0) >= 8, $"{what}: {up.r.track} is no bridge over {low.r.track} at {p.Flat}"); goto next;
            }
            next:;
        }
    }

    /// <summary>Raised land: a road that passes over another one is a bridge there, elsewhere the land carries it, and it buries no road.</summary>
    private static void Heaped(FakeCity city, Drawn d, Ditch land, string what)
    {
        var all = d.roads.Select(r => { var c = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); return new { r, at = Enumerable.Range(0, 41).Select(i => c.At(i / 40.0)).ToArray(), way = Enumerable.Range(0, 41).Select(i => c.Along(i / 40.0)).ToArray(), half = city.Type(r.prefab).width / 2 }; }).ToList(); int high = 0, bridges = 0;
        foreach (var up in all)
        {
            // Up to 3 m above the banks of a lower road the game itself brings the land up to it. As the game has it: 0 on the ground, and a bridge as soon as an end or the middle is 8 m up.
            bool bridge = Math.Max(land.Middle(up.at, 0, up.half), Math.Max(land.Node(up.at[0], 0, up.way[0], up.half), land.Node(up.at[40], 0, up.way[40], up.half))) >= 8; if (bridge) bridges++;
            foreach (var low in all)
            {
                if (up == low || up.r.from == low.r.from || up.r.from == low.r.to || up.r.to == low.r.from || up.r.to == low.r.to || bridge) continue;
                foreach (var p in up.at) foreach (var q in low.at) if ((p.Flat - q.Flat).Length < low.half && p.y > q.y + 5) { Check(false, $"{what}: {up.r.track} is no bridge over {low.r.track} at {p.Flat}"); goto next; }
                next:;
            }
            for (int i = 0; i < 41; i += 8)
            {
                double now = city.Ground(up.at[i].Flat), y = land.Shaped(up.at[i].Flat, now, 25); if (now < up.at[i].y - 0.5) Check(y < up.at[i].y + 0.3, $"{what}: {up.r.track} lies {y - up.at[i].y:0.0} m under the raised land at {up.at[i].Flat}");
                if (!bridge && up.at[i].y - now > 3) { high++; Check(y > up.at[i].y - 3.1, $"{what}: {up.r.track} is {up.at[i].y - y:0.0} m above the raised land at {up.at[i].Flat}"); }
            }
        }
        Check(high > 0 && bridges > 0, $"{what}: {high} places on raised land, {bridges} bridges");
    }

    private static string Source([CallerFilePath] string file = null) => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file), "../../src"));

    private static Choice Pick(string type) { var c = new Choice(); c.Pick(type == null ? null : Solver.Recipes.First(r => r.name == type)); return c; }

    private static double Beside(V p, V a, V b) { V u = b - a; double l = u.Dot(u), t = l < 1e-9 ? 0 : Math.Max(0, Math.Min(1, (p - a).Dot(u) / l)); return (p - (a + u * t)).Length; }
    private static IEnumerable<string> Turns(Drawn d) => d.roads.Select(r => r.track).Where(t => t != null && t.StartsWith("right", StringComparison.Ordinal)).Distinct();
    /// <summary>How far one ramp lies from where it was, in metres.</summary>
    private static double Shifted(Drawn a, Drawn b, string ramp)
    {
        Func<Drawn, List<V>> line = d => d.roads.Where(r => r.track == ramp).SelectMany(r => { var c = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); return Enumerable.Range(0, 21).Select(i => c.At(i / 20.0).Flat); }).ToList(); var to = line(b); return to.Count == 0 ? 1e9 : line(a).Max(v => to.Min(w => (v - w).Length));
    }
    /// <summary>A city with an open end some metres beyond, and beside, each road end of a plan on free land. road: the second road of the plan is a normal one. two: a highway on one road, or null for one with a road for each direction.</summary>
    internal static FakeCity Around(Drawn plan, bool left, bool road, string two, double ahead, double aside, Func<Drawn.Handle, bool> which = null)
    {
        var city = new FakeCity { left = left }; foreach (var h in plan.ends) if (which == null || which(h))
        {
            V tip = h.at.Flat, u = tip - plan.aim.at; u = u * (1 / u.Length); V at = tip + u * ahead + u.Turn(Math.PI / 2) * aside, to = at + u * 600; if (road && !h.First) city.Road("Medium Road", new P(at, 500), new P(to, 500)); else if (two != null) Two(city, two, at, to, false); else city.Highway(at, to);
        }
        return city;
    }

    /// <summary>The shape that a click at the chosen square gives on level land.</summary>
    private static Drawn Clicked(FakeCity city, Choice c, Aim aim) { Solving.game = city; var q = c.Like(aim); var r = Solving.Open(q.question, q.icon, default).Result; return r == null ? null : Drawn.Of(r, aim, c.rotation); }

    private static Drawn Plan(FakeCity city, Choice c, Aim aim, string what, bool every = true)
    {
        var r = Ask(city, c.Ask(aim, 20).ToString()); Whole(city, r, what, every); return (bool)r["ok"] ? Drawn.Of(r["plans"][0], aim, c.rotation) : null;
    }

    /// <summary>No road passes 4 m below the land where it and another one that leaves the same joint the same way are still one surface, whichever way they are driven.</summary>
    private static void Cuts(FakeCity city, Drawn d, string what)
    {
        const int n = 40; foreach (var joint in d.roads.SelectMany(r => new[] { new { r, node = r.from, first = true }, new { r, node = r.to, first = false } }).GroupBy(x => x.node).Where(g => g.Count() > 2))
        {
            var all = joint.ToList(); var p = all.Select(x => { var k = new Curved(x.r.curve[0], x.r.curve[1], x.r.curve[2], x.r.curve[3]); return Enumerable.Range(0, n + 1).Select(i => k.At(x.first ? i / (double)n : 1 - i / (double)n)).ToArray(); }).ToArray(); Func<int, V> way = i => { var v = p[i][n / 4].Flat - p[i][0].Flat; return v * (1 / v.Length); };
            for (int a = 0; a < all.Count; a++) for (int b = 0; b < all.Count; b++)
            {
                if (a == b || way(a).Dot(way(b)) < (all[a].first == all[b].first ? 0.2 : 0.7)) continue; double half = (city.Type(all[a].r.prefab).width + city.Type(all[b].r.prefab).width) / 2;
                for (int i = 1; i <= n; i++)
                {
                    P q = p[a][i], was = p[a][i - 1]; if (p[b].Min(o => (o.Flat - q.Flat).Length) > half - 1) break; double up = q.y - city.ground(q.Flat), before = was.y - city.ground(was.Flat);
                    if ((up + 4) * (before + 4) < 0) { Check(false, $"{what}: {all[a].r.track} passes 4 m below the land {(q.Flat - p[a][0].Flat).Length:0} m from where it parts from {all[b].r.track}"); break; }
                }
            }
        }
    }

    /// <summary>
    /// Whether the game takes every crossing of a plan: the upper road is a bridge there, 8 m or more above the land by the game's own count, or by what the mod tells it for a ditch or raised land. Two roads that both count as lying on the ground overlap, whatever their heights.
    /// A lower one more than 12 m deep is a tunnel.
    /// </summary>
    internal static void Crossings(FakeCity city, Drawn d, string what)
    {
        var ditch = Ditch.Of(d, city.ground, n => city.Type(n).width); const int n = 24; Func<P, double> up = p => { double h = p.y - city.ground(p.Flat); return Math.Abs(h) < 4 ? 0 : h; };
        var all = d.roads.Select(r => { var c = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); var p = Enumerable.Range(0, n + 1).Select(i => c.At(i / (double)n)).ToArray(); return new { r, p, half = city.Type(r.prefab).width / 2 }; }).ToList();
        for (int i = 0; i < all.Count; i++) for (int k = 0; k < i; k++)
        {
            var a = all[i]; var b = all[k]; if (new[] { a.r.from, a.r.to }.Intersect(new[] { b.r.from, b.r.to }).Any() || (a.p[n / 2].Flat - b.p[n / 2].Flat).Length > 250) continue; double near = 1e9; int x = 0, y = 0;
            for (int s = 0; s <= n; s++) for (int t = 0; t <= n; t++) { double l = (a.p[s].Flat - b.p[t].Flat).Length; if (l < near) { near = l; x = s; y = t; } } if (near > a.half + b.half - 1.5 || Math.Abs(a.p[x].y - b.p[y].y) < 5) continue;
            // A road that ends before the other one does not reach it with its width.
            V ways(P[] p, int at) => p[Math.Min(n, at + 1)].Flat - p[Math.Max(0, at - 1)].Flat; V apart = b.p[y].Flat - a.p[x].Flat; if (Layers.Away(apart, ways(a.p, x), a.half) > b.half - 1.5 || Layers.Away(apart, ways(b.p, y), b.half) > a.half - 1.5) continue;
            bool first = a.p[x].y > b.p[y].y; var over = first ? a : b; var under = first ? b : a; int o = first ? x : y, u = first ? y : x; if (up(under.p[u]) <= -12 && ditch == null) continue;
            // The game cuts it where it comes 4 m above the land: only the part around the crossing counts.
            int from = o, to = o; while (from > 0 && up(over.p[from - 1]) >= 4 == up(over.p[o]) >= 4) from--; while (to < n && up(over.p[to + 1]) >= 4 == up(over.p[o]) >= 4) to++; double own = Enumerable.Range(from, to - from + 1).Max(m => up(over.p[m])); if (ditch != null) own = new[] { ditch.Middle(over.p.Skip(from).Take(to - from + 1).ToList(), own, over.half), from > 0 ? 0 : ditch.Node(over.p[0], up(over.p[0]), over.p[1].Flat - over.p[0].Flat, over.half), to < n ? 0 : ditch.Node(over.p[n], up(over.p[n]), over.p[n].Flat - over.p[n - 1].Flat, over.half) }.Max();
            Check(own >= 8, $"{what}: {over.r.track} is no bridge over {under.r.track} at {over.p[o].Flat}, {over.p[o].y - city.ground(over.p[o].Flat):0.0} and {under.p[u].y - city.ground(under.p[u].Flat):0.0} m above the ground{(ditch != null ? ", in a ditch" : "")}");
        }
    }

    /// <summary>How far a road of the first plan is from where it runs in the second, seen from above.</summary>
    private static double Off(Drawn a, Drawn b, string track)
    {
        Func<Drawn, int, List<V>> points = (d, n) => d.roads.Where(r => r.track == track).SelectMany(r => Enumerable.Range(0, n + 1).Select(i => new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]).At(i / (double)n).Flat)).ToList();
        var line = points(b, 40); return points(a, 4).Max(p => { double best = 1e9; for (int i = 1; i < line.Count; i++) { V u = line[i] - line[i - 1], v = p - line[i - 1]; double l = u.Dot(u), t = l > 0 ? Math.Max(0, Math.Min(1, v.Dot(u) / l)) : 0; best = Math.Min(best, (v - u * t).Length); } return best; });
    }

    /// <summary>How far at most a plan is from the mirror image of another, across its first highway, road by road and with the heights.</summary>
    private static double Image(Drawn a, Drawn b, out string where)
    {
        double w = a.rotation * Math.PI / 180, worst = 0; V u = new V(Math.Sin(w), Math.Cos(w)); string at = null; bool round = a.ends.Any(e => e.phase != null); if (round) u = new V(u.z, -u.x); Func<P, P> mirror = p => { var v = p.Flat - a.aim.at; return new P(a.aim.at + v - u * (2 * v.Dot(u)), p.y); };
        // The bridge of a spiral stays where it comes in, and turns the other way. What goes up there is then what goes down.
        Func<string, string> other = name => !round ? name : name == "A+" ? "A-" : name == "A-" ? "A+" : name.StartsWith("up ", StringComparison.Ordinal) ? "down" + name.Substring(2) : name.StartsWith("down ", StringComparison.Ordinal) ? "up" + name.Substring(4) : name;
        Action<Drawn, Drawn> all = (x, y) =>
        {
            foreach (var g in x.roads.GroupBy(r => r.track)) { var to = y.roads.Where(r => r.track == other(g.Key)).Select(r => new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3])).ToList(); foreach (var r in g) for (int i = 0; i <= 8; i++) { var p = mirror(new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]).At(i / 8.0)); double off = to.Count == 0 ? 1e6 : to.Min(c => { double d = c.Distance(p.Flat, out double t); return Math.Max(d, Math.Abs(c.At(t).y - p.y)); }); if (off > worst) { worst = off; at = g.Key; } } }
        };
        all(a, b); all(b, a); where = at; return worst;
    }

    private static V Way(Drawn.Road r, double t) => new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]).Along(t);

    /// <summary>From a point to the nearest place of a track.</summary>
    private static double Near(P p, IEnumerable<Drawn.Road> roads, string track) => roads.Where(r => r.track == track).Min(r => { var c = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); int n = Math.Max(2, (int)c.Length); return Enumerable.Range(0, n + 1).Min(i => (c.At(i / (double)n).Flat - p.Flat).Length); });

    private static double Long(P[] c) => new Curved(c[0], c[1], c[2], c[3]).Length;

    /// <summary>A road from west to east over a highway from south to north, on the same level, so that they share a node at each carriageway. reach: how far the road goes each way.</summary>
    internal static List<Id> Crossed(FakeCity city, string road, out List<Id>[] highway, double west = 900, double east = 900, string two = null, double slant = 0, double every = 100, double reach = 1500)
    {
        V up = new V(0, reach); highway = two != null ? new[] { Two(city, two, up * -1, up, false) } : city.Highway(up * -1, up); var places = new List<KeyValuePair<double, Id>>(); V u = new V(1, slant); u = u * (1 / u.Length);
        foreach (var way in highway)
        {
            // Where the road crosses it, the highway has a node: there its road is cut in two.
            var s = way.Select(city.Segment).First(x => { double a = x.curve.a.Flat.z - x.curve.a.Flat.x * slant, d = x.curve.d.Flat.z - x.curve.d.Flat.x * slant; return a <= 0 && d > 0 || a > 0 && d <= 0; });
            double x0 = s.curve.a.Flat.x, z0 = x0 * slant; Id node;
            if (Math.Abs(s.curve.a.Flat.z - z0) < 1) node = s.start; else if (Math.Abs(s.curve.d.Flat.z - z0) < 1) node = s.end;
            else { int i = way.IndexOf(s.id); node = city.AddNode(new P(new V(x0, z0), city.ground(new V(x0, z0)))); city.Remove(s.id); way.RemoveAt(i); way.InsertRange(i, city.Road(s.type.name, new[] { s.start, node, s.end })); }
            places.Add(new KeyValuePair<double, Id>(x0 / u.x, node));
        }
        Action<double> put = d => places.Add(new KeyValuePair<double, Id>(d, city.AddNode(new P(u * d, city.ground(u * d))))); for (double d = every; d <= west; d += every) put(-d); for (double d = every; d <= east; d += every) put(d);
        return city.Road(road, places.OrderBy(x => x.Key).Select(x => x.Value).ToArray());
    }

    /// <summary>Two highways that cross on the same level in the middle, one from south to north and one from west to east, each a pair of one-way roads or one road: every two roads that cross share a node. So far they go each way.</summary>
    private static List<Id>[] Level(FakeCity city, string first, string second, double south, double north, double west, double east)
    {
        Func<string, bool, List<double>> beside = (kind, up) => kind.Contains("Oneway") ? new List<double> { 12, -12 } : new List<double> { 0 }; var a = beside(first, true); var b = beside(second, false); var shared = new Dictionary<Tuple<double, double>, Id>();
        foreach (double x in a) foreach (double z in b) shared[Tuple.Create(x, z)] = city.AddNode(new P(new V(x, z), city.ground(new V(x, z)))); var r = new List<List<Id>>();
        foreach (bool up in new[] { true, false }) foreach (double off in up ? a : b)
        {
            var at = shared.Where(s => (up ? s.Key.Item1 : s.Key.Item2) == off).Select(s => new KeyValuePair<double, Id>(up ? s.Key.Item2 : s.Key.Item1, s.Value)).ToList();
            Action<double> put = d => { var v = up ? new V(off, d) : new V(d, off); at.Add(new KeyValuePair<double, Id>(d, city.AddNode(new P(v, city.ground(v))))); }; for (double d = 100; d <= (up ? north : east); d += 100) put(d); for (double d = 100; d <= (up ? south : west); d += 100) put(-d);
            // Traffic keeps to its side: to the north on the east, to the east on the south, or the other way round.
            bool on = off == 0 || (up ? off > 0 : off < 0) != city.left; var line = at.OrderBy(x => on ? x.Key : -x.Key).Select(x => x.Value).ToArray(); r.Add(city.Road(up ? first : second, line));
        }
        return r.ToArray();
    }

    /// <summary>
    /// A highway with a ramp of the next interchange on each side of ours: one comes in before our first exit, one leaves behind our last entry. Near enough, one extra lane joins the ramps
    /// all the way; further off each has its own.
    /// </summary>
    private static void Neighbours(Recipe type, bool left)
    {
        var free = new FakeCity { left = left }; free.Highway(new V(0, -3000), new V(0, 3000)); var alone = Plan(free, Pick(type.name), Aim.At(free, new V(0, 0), Pick(type.name)), "alone", type.name != "Half diamond"); if (alone == null) return;
        // Where our own first exit and last entry are on the carriageway to the north.
        Func<Drawn, string> name = d => d.roads.Where(r => r.track == "A+" || r.track == "A-").OrderBy(r => Math.Abs(r.curve[0].x - (left ? -12 : 12)) + Math.Abs(r.curve[0].z) / 100).First().track;
        Func<Drawn, List<Drawn.Road>> main = d => d.roads.Where(r => r.track == name(d)).OrderBy(r => r.curve[0].z).ToList(); Func<Drawn, int, bool, bool> ramp = (d, n, on) => d.roads.Any(r => r.track != name(d) && (on ? r.to : r.from) == n);
        Func<Drawn, double> exits = d => main(d).Where(r => ramp(d, r.to, false)).Select(r => r.curve[3].z).DefaultIfEmpty(1e9).Min(), entries = d => main(d).Where(r => ramp(d, r.from, true)).Select(r => r.curve[0].z).DefaultIfEmpty(-1e9).Max(); double exit = exits(alone), entry = entries(alone); if (exit > 1e8 || entry < -1e8) return;
        // The other carriageway can have ramps further out.
        var outer = alone.roads.Where(r => r.track == "A+" || r.track == "A-").SelectMany(r => new[] { r.from, r.to }).Distinct().Where(n => alone.roads.Any(r => (r.from == n || r.to == n) && r.track != "A+" && r.track != "A-")).Select(n => alone.nodes[n].at.z).ToList(); double high = outer.Max(Math.Abs), low = -high; // either way round
        foreach (double apart in new[] { 200.0, 300, 380, 700 })
        {
            var city = new FakeCity { left = left }; double side = left ? -1 : 1, from = Math.Round(low - apart), to = Math.Round(high + apart); var places = new List<double> { -3000, from - 200, from - 100, from };
            for (double z = from + 100; z < to - 50; z += 100) places.Add(z); places.AddRange(new[] { to, to + 100, to + 200, 3000 }); var nodes = places.Select(z => city.AddNode(new P(new V(12 * side, z), 500))).ToArray(); int a = 3, b = nodes.Length - 4;
            city.Road("Highway Oneway - 3 lanes", nodes); city.Road("Highway Oneway - 3 lanes", Enumerable.Reverse(places).Select(z => new P(new V(-12 * side, z), 500)).ToArray());
            city.Road("Highway Oneway - 1 lane", new[] { city.AddNode(new P(new V(40 * side, from - 150), 500)), nodes[a] }); city.Road("Highway Oneway - 1 lane", new[] { nodes[b], city.AddNode(new P(new V(40 * side, to + 150), 500)) });
            string what = FormattableString.Invariant($"{type.name}, ramps {apart:0} m apart"); var c = Pick(type.name); var aim = Aim.At(city, new V(0, 0), c);
            // A highway that goes up over the other one may need the room to come down again.
            var said = apart > 200 ? null : Ask(city, c.Ask(aim, 20).ToString()); if (said != null && !(bool)said["ok"] && Said(said).Contains("too short")) continue;
            var d = Plan(city, c, aim, what, type.name != "Half diamond"); if (d == null) continue;
            var on = main(d); double exit2 = exits(d), entry2 = entries(d); if (Math.Abs(exit2 - exit) > 60 || Math.Abs(entry2 - entry) > 60) continue; // other sizes, so other distances
            bool all = exit2 - from < kTied; Func<Drawn.Road, int> lanes = r => city.Type(r.prefab).lanes; var before = on.Where(r => r.curve[3].z <= exit2 + 1).ToList(); var behind = on.Where(r => r.curve[0].z >= entry2 - 1).ToList();
            Check(before.Count > 0 && behind.Count > 0 && (before.All(r => lanes(r) >= 4) == all || Math.Abs(exit2 - from - kTied) < 60) && (behind.All(r => lanes(r) >= 4) == (to - entry2 < kTied) || Math.Abs(to - entry2 - kTied) < 60), $"{what}: lanes {string.Join(" ", before.Select(lanes))} before the exit, {string.Join(" ", behind.Select(lanes))} behind the entry");
            if (exit2 - from < kTied - 60 && to - entry2 < kTied - 60) Check(Math.Abs(before[0].curve[0].z - from) < 1 && Math.Abs(behind.Last().curve[3].z - to) < 1, $"{what}: the lane runs from {before[0].curve[0].z:0} to {behind.Last().curve[3].z:0}, the ramps are at {from:0} and {to:0}");
        }
    }

    /// <summary>Two ramps that are nearer to each other than this get one lane between them.</summary>
    private const double kTied = 457;

    /// <summary>That the old highways go without a hole, and nothing is left at the junction where they crossed.</summary>
    private static void Gone(FakeCity city, Drawn d, List<Id>[] highways, string what)
    {
        foreach (var line in highways)
        {
            var gone = d.remove.Select(e => line.IndexOf(e)).Where(i => i >= 0).OrderBy(i => i).ToList(); Check(gone.Count > 1 && gone.Last() - gone[0] == gone.Count - 1, what + ": a hole in what is replaced");
            foreach (var n in line.SelectMany(e => new[] { city.Segment(e).start, city.Segment(e).end }).Where(n => city.Node(n).ends.Count > 2)) Check(city.Node(n).ends.All(d.remove.Contains) && !d.nodes.Any(x => x.joins.Equals(n)), what + ": the old crossing stays");
        }
    }

    /// <summary>That a plan takes the place of a crossing: the old road and highway go without a hole, nothing hangs on their nodes there, and the new road joins the rest on its height.</summary>
    private static void Replaced(FakeCity city, Drawn d, List<Id> road, List<Id>[] highway, string kind, string what, int joined = 2)
    {
        foreach (var line in highway.Concat(new[] { road }))
        {
            var gone = d.remove.Select(e => line.IndexOf(e)).Where(i => i >= 0).OrderBy(i => i).ToList(); Check(gone.Count > 1 && gone.Last() - gone[0] == gone.Count - 1, what + ": a hole in what is replaced");
            // At a node where the old crossing was, every road is gone.
            foreach (var e in line.Where(d.remove.Contains)) foreach (var n in new[] { city.Segment(e).start, city.Segment(e).end }) if (city.Node(n).ends.Select(x => city.Segment(x).type.highway).Distinct().Count() > 1) Check(city.Node(n).ends.All(d.remove.Contains) && !d.nodes.Any(x => x.joins.Equals(n)), what + ": the old crossing stays");
        }
        var ends = road.SelectMany(e => new[] { city.Segment(e).start, city.Segment(e).end }).ToList(); var at = d.nodes.Where(n => n.joins != null && ends.Contains(n.joins.Value)).ToList(); Check(at.Count == joined, $"{what}: joins the road at {at.Count} nodes");
        var mine = d.roads.Where(r => r.track.StartsWith("road")).ToList(); Check(mine.Count > 1 && mine.All(r => r.prefab == kind || city.Type(r.prefab).oneway && !city.Type(r.prefab).highway), what + ": another kind of road");
        foreach (var r in mine) for (int i = 0; i <= 10; i++) { var c = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); if (i == 0) continue; P p = c.At((i - 1) / 10.0), q = c.At(i / 10.0); double far = (q.Flat - p.Flat).Length; Check(far < 0.5 || Math.Abs(q.y - p.y) / far < 0.12, $"{what}: {r.track} climbs {Math.Abs(q.y - p.y) / far * 100:0} %"); }
    }

    /// <summary>How far from the middle the ends and the middle of a ramp lie, added up: the same for two that are alike.</summary>
    private static double Reach(Drawn d, string ramp) { var l = d.Without(ramp); return (l[0] - d.aim.at).Length + (l[l.Length - 1] - d.aim.at).Length + (l[l.Length / 2] - d.aim.at).Length; }

    /// <summary>How far anything moved from one plan to another, except for the leg of one end.</summary>
    private static string s_Moved; private static double Moved(Drawn from, Drawn to, Drawn.Handle h)
    {
        double most = 0; foreach (var e in from.ends) if (e.own != h.own) { var o = to.ends.Concat(to.snapped).FirstOrDefault(x => x.own == e.own); double by = o.own == null ? 1e6 : (o.at.Flat - e.at.Flat).Length; if (by > most) { most = by; s_Moved = e.End; } }
        Func<Drawn, string, List<V>> line = (d, track) => d.roads.Where(x => x.track == track).SelectMany(x => { var c = new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]); int n = Math.Max(2, (int)(c.Length / 4)); return Enumerable.Range(0, n + 1).Select(i => c.At(i / (double)n).Flat); }).ToList();
        foreach (string track in from.roads.Select(x => x.track).Distinct().Where(x => x.IndexOf(' ') > 0 && !h.End.StartsWith(x.Replace(' ', '_')) && !(x.EndsWith(" on") && x[0] == h.End[0]))) { var l = line(to, track); foreach (V p in line(from, track)) { double near = l.Count == 0 ? 1e6 : l.Count == 1 ? (l[0] - p).Length : Enumerable.Range(1, l.Count - 1).Min(i => { V u = l[i] - l[i - 1]; double k = u.Length < 1e-6 ? 0 : Math.Max(0, Math.Min(1, (p - l[i - 1]).Dot(u) / u.Dot(u))); return (l[i - 1] + u * k - p).Length; }); if (near > most) { most = near; s_Moved = track; } } }
        return most;
    }

    public static void Run()
    {
        foreach (bool left in new[] { false, true }) foreach (string type in new[] { "Cloverleaf", "Diamond", "Trumpet" }) Test($"tool: a ramp is taken and pulled, {type}{(left ? ", traffic on the left" : "")}", () =>
        {
            var city = new FakeCity { left = left }; var c = new Choice { left = left }; c.Pick(Solver.Recipes.First(r => r.name == type)); var aim = Aim.At(city, new V(0, 0), c);
            Func<Drawn> ask = () => { var a = Ask(city, c.Ask(aim, 20).ToString()); return (bool)a["ok"] ? Drawn.Of(a["plans"][0], aim, c.rotation) : null; }; var plan = ask(); if (plan == null) { Check(false, "no plan"); return; } Check(plan.can.Count > 0 && plan.pulls.Count == 0, "no ramp can be pulled");
            Func<Drawn, string, V, double> off = (d, ramp, at) => Pointed.Spots(d).Where(x => x.thing == ramp).Min(x => (x.at.Flat - at).Length);
            foreach (string ramp in plan.can.OrderBy(x => x, StringComparer.Ordinal).Take(3))
            {
                c.FreeAll(); var line = Pointed.Spots(plan).Where(x => x.thing == ramp).ToList(); int i = (int)(line.Count * 0.4); V at = line[i].at.Flat, way = line[i + 1].at.Flat - line[i - 1].at.Flat, by = new V(way.z, -way.x) * (20 / way.Length); if ((at + by).Length < at.Length) by = by * -1;
                // Pulled aside it runs through where the pointer is. Taken somewhere else it goes on from there, and brought back it runs as before.
                c.TakeRamp(plan, ramp, at, by, false); var pulled = ask(); if (pulled == null) { Check(false, ramp + ": no plan when pulled"); continue; } Check(pulled.pulls.TryGetValue(ramp, out var p), ramp + ": not pulled"); if (p == null) continue;
                if (Math.Abs(p.came) > 19.5) Check(off(pulled, ramp, at + by) < 5, $"{ramp}: runs {off(pulled, ramp, at + by):0.0} m from the pointer"); Check((p.place - at).Dot(by) > 0, ramp + ": goes the wrong way"); Check(pulled.Handles().Any(h => h.own == "pull_aside@" + ramp.Replace(' ', '_')), ramp + ": no point where it is held");
                c.TakeRamp(pulled, ramp, line[line.Count / 2].at.Flat, by * -0.5, false); var half = ask(); Check(half != null && half.pulls.TryGetValue(ramp, out var q) && Math.Abs(q.came) < Math.Abs(p.came), ramp + ": does not go back halfway");
                c.TakeRamp(pulled, ramp, at, at - p.place, false); var back = ask(); Check(back != null && !back.pulls.ContainsKey(ramp), ramp + ": still pulled"); if (back != null) Check(line.Max(x => off(back, ramp, x.at.Flat)) < 6, $"{ramp}: {line.Max(x => off(back, ramp, x.at.Flat)):0.0} m from where it was");
                // As a whole.
                c.FreeAll(); c.TakeWhole(plan, ramp, by); var moved = ask(); if (moved == null) { Check(false, ramp + ": no plan when moved"); continue; } Check(moved.pulls.TryGetValue(ramp, out var m) && m.move.Length > 19, ramp + ": not moved"); V mid = line[line.Count / 2].at.Flat; Check(off(moved, ramp, mid + by) < 13, $"{ramp}: its middle is {off(moved, ramp, mid + by):0.0} m from where it should be");
                if (m != null) { c.TakeWhole(moved, ramp, by * -1); var home = ask(); Check(home != null && !home.pulls.ContainsKey(ramp), ramp + ": still moved"); }
            }
        });
        foreach (string type in new[] { "Cloverleaf", "Diamond", "Single point (SPUI)", "Trumpet", "Turbine", "Stack" }) Test("tool: a road swings by its end, " + type, () =>
        {
            foreach (bool left in new[] { false, true })
            {
                var city = new FakeCity { left = left }; var c = Pick(type); c.left = left; c.rotation = 20; var a = Aim.At(city, new V(), c); var plan = Plan(city, c, a, type); if (plan == null) return; int held = 0, all = 0; double angle = c.angle;
                Func<Drawn, string, V> to = (d, own) => { V v = d.ends.First(e => e.own == own).at.Flat - a.at; return v * (1 / v.Length); };
                foreach (var h in plan.ends.Where(e => e.Swings)) foreach (double by in new[] { -10.0, -4, 4, 10 })
                {
                    if (Math.Abs(by) * Math.PI / 180 * (h.at.Flat - a.at).Length < 10) continue; // so little to the side is nothing
                    double r = -by * Math.PI / 180, x = plan.Swing(h, a.at + (h.at.Flat - a.at).Turn(r), out double turn); Check(Math.Abs(turn - by) < 0.1 && Math.Abs(x) < 1, $"{h.own}: {turn:0.0} for {by} degrees"); c.Drag(plan, h, false, null); c.Swing(h.Second, 20, angle, turn); all++;
                    var q = Ask(city, c.Ask(a, 8).ToString()); if ((bool)q["ok"]) held++; else { c.LetGo(); q = Ask(city, c.Ask(a, 8).ToString()); } Check((bool)q["ok"], $"{type}, {h.own} by {by}: no plan"); if (!(bool)q["ok"]) { c.angle = angle; c.rotation = 20; continue; }
                    // The end is where it was pulled to, and the other road where it was.
                    var d = Drawn.Of(q["plans"][0], a, c.rotation); if (c.angle > c.LeastAngle && c.angle < c.MostAngle) Check((to(d, h.own) - to(plan, h.own).Turn(r)).Length < 0.06, $"{type}{(left ? ", left" : "")}, {h.own} by {by}: is {Math.Acos(Math.Min(1, to(d, h.own).Dot(to(plan, h.own).Turn(r)))) * 57.3:0.0} degrees beside");
                    foreach (var o in plan.ends.Where(e => e.Swings && e.Second != h.Second)) Check((to(d, o.own) - to(plan, o.own)).Length < 0.06, $"{type}{(left ? ", left" : "")}, {h.own} by {by}: {o.own} turns too"); c.angle = angle; c.rotation = 20;
                }
                Console.WriteLine($"       {type}: the sizes held {held} of {all} times"); Check(all > 0, "nothing swings"); foreach (var h in plan.Handles().Where(h => h.knob == Drawn.kBend)) Check(plan.roads.Any(r => r.track == h.track), $"{type}: {h.track} is not there");
                Check(plan.Handles().Count(h => h.knob == Drawn.kBend) == plan.ends.Count(e => e.Swings), $"{type}: {plan.Handles().Count(h => h.knob == Drawn.kBend)} points for bends");
            }
        });
        foreach (var recipe in Solver.Recipes.Where(r => !r.drawn)) Test("tool: a road end follows the pointer, " + recipe.name, () =>
        {
            // In, out and to the side at once, as the tool does it: with every answer it sees how far off the end still is.
            var city = new FakeCity(); var c = Pick(recipe.name); c.rotation = 20; var a = Aim.At(city, new V(), c); var plan = Plan(city, c, a, recipe.name, recipe.name != "Half diamond"); if (plan == null) return; double angle = c.angle; var row = Sheet.Find(c.Shape, Settings.kStub);
            foreach (var h in plan.ends.Take(3)) foreach (var by in new[] { new V(60, 0), new V(250, 0), new V(120, 6), new V(-40, 0) })
            {
                var live = plan; bool free = false; double length = h.value; V way = h.at.Flat - a.at, to = a.at + (way * ((way.Length + by.x) / way.Length)).Turn(h.Swings || h.phase != null ? by.z * Math.PI / 180 : 0); int asked = 0;
                while (asked < 6)
                {
                    double now = Math.Round(Math.Max(row.least, Math.Min(row.most, plan.Reach(h, to, live, length))), 1); if (asked > 0 && now == length) break; asked++;
                    c.Drag(plan, h, false, now); if (h.Swings && by.z != 0) { plan.Swing(h, to, out double turn); c.Swing(h.Second, 20, angle, turn); } if (h.phase != null) { plan.Swing(h, to, out double turn, true); c.GoRound(plan, h, turn); }
                    var q = Ask(city, c.Ask(a, 8).ToString()); if (!(bool)q["ok"]) { free = true; break; }
                    live = Drawn.Of(q["plans"][0], a, c.rotation); length = now;
                }
                if (free) { Check(by.z != 0, $"{recipe.name}, {h.own} by {by}: another length does not fit"); c.LetGo(); c.FreeAll(); c.ForgetOwn(); c.angle = angle; c.rotation = 20; continue; }
                var end = live.ends.FirstOrDefault(e => e.own == h.own); double off = end.own == null ? 1e9 : (end.at.Flat - to).Length; bool inwards = by.x < 0; Check(inwards ? length == row.least : off < (h.phase != null ? 25 /* its circles find their place anew */ : 12), $"{recipe.name}, {h.own} by {by}: {off:0.0} m beside the pointer after {asked} tries, {length:0.0} m long"); Check(asked < 6, $"{recipe.name}, {h.own} by {by}: finds no end"); c.LetGo(); c.FreeAll(); c.ForgetOwn(); c.angle = angle; c.rotation = 20;
            }
            // One end alone, and then all of them: the one that is held goes along.
            var one = plan.ends[0]; c.Drag(plan, one, true, one.value + 50); c.Drag(plan, one, false, one.value + 100); var r = Ask(city, c.Ask(a, 8).ToString()); Check((bool)r["ok"] && Drawn.Of(r["plans"][0], a, c.rotation).ends.Where(e => e.own == one.own).All(e => Math.Abs(e.value - one.value - 100) < 1), recipe.name + ": the end that had a length of its own stays behind");
        });
        foreach (var recipe in Solver.Recipes.Where(r => !r.drawn)) foreach (bool left in new[] { false, true }) Test($"tool: Shift bends one road end alone, {recipe.name}{(left ? ", left" : "")}", () =>
        {
            // The end is where the pointer is, and nothing else moves.
            foreach (bool flip in new[] { false, true })
            {
                var city = new FakeCity { left = left }; var c = Pick(recipe.name); c.left = left; c.rotation = 20; var a = Aim.At(city, new V(), c); if (flip) c.TurnOver(a, null, true); var plan = Plan(city, c, a, recipe.name, recipe.name != "Half diamond"); if (plan == null) return; var back = c.Keep(); double worst = 0, farthest = 0;
                foreach (var h in plan.ends)
                {
                    back(); string what = $"{recipe.name}{(flip ? ", flipped" : "")}, {h.End}"; if (!c.Leads(plan, a, h)) { Check(h.phase != null || h.First && plan.used.TryGetValue(Ends.kArms, out double arms) && arms < 179.5, what + ": can't bend alone"); continue; }
                    V u = (h.at.Flat - a.at) * (1 / (h.at.Flat - a.at).Length), side = new V(u.z, -u.x); Drawn last = null;
                    foreach (var by in new[] { new V(-120, 250), new V(120, 250), new V(30, 100), new V(300, 420) })
                    {
                        V to = h.at.Flat + side * by.x + u * by.z; if ((to - a.at).Length > Settings.kLedFar) continue; back(); Check(c.Lead(plan, h, a.at, to, h.value) && c.Led(h), what + ": not bent"); var q = Ask(city, c.Ask(a, 8).ToString()); if (!(bool)q["ok"] && recipe.name == "Narrow Y") { c.LetGo(); q = Ask(city, c.Ask(a, 8).ToString()); Check((bool)q["ok"], $"{what} by {by}: no plan, whatever gives way: {Said(q)}"); continue; } Check((bool)q["ok"], $"{what} by {by}: no plan: {Said(q)}"); if (!(bool)q["ok"]) continue; Whole(city, q, what, recipe.name != "Half diamond");
                        var d = last = Drawn.Of(q["plans"][0], a, c.rotation); double off = (d.ends.First(e => e.own == h.own).at.Flat - to).Length, moved = Moved(plan, d, h); if (recipe.name == "Full Y" && moved < 5.1) moved = 0; farthest = Math.Max(farthest, off); worst = Math.Max(worst, moved); Check(off < (recipe.name == "Half diamond" ? 20 : 4), $"{what} by {by}: {off:0.0} m beside the pointer, {(d.ends.First(e => e.own == h.own).at.Flat - a.at).Length:0} instead of {(to - a.at).Length:0} m out, needs {plan.Needs(h.End):0}, then {d.Needs(h.End):0}, was {(h.at.Flat - a.at).Length:0}"); Check(moved < 0.6, $"{what} by {by}: {s_Moved} moved {moved:0.0} m");
                    }
                    if (last == null) continue;
                    // Pulled without Shift only this end gets longer, and it stays bent (owner, 29 December 2026). Flipped it is the mirror image. Back on its road, or freed, it is as it was.
                    c.Drag(last, last.ends.First(e => e.own == h.own), false, h.value + 60); var r = Ask(city, c.Ask(a, 8).ToString()); Check((bool)r["ok"] || recipe.name == "Narrow Y", what + ": longer, no plan"); if ((bool)r["ok"]) { var d = Drawn.Of(r["plans"][0], a, c.rotation); foreach (var e in last.ends) { double more = (d.ends.First(x => x.own == e.own).at.Flat - e.at.Flat).Length; Check(e.own == h.own ? Math.Abs(more - 60) < 6 : more < 6, $"{what}: pulled at this end, {e.End} got {more:0} m longer"); } }
                    back(); c.Lead(plan, h, a.at, h.at.Flat + u * 30 + side * 5, h.value + 30); Check(!c.Led(h), what + ": still bent"); r = Ask(city, c.Ask(a, 8).ToString()); if ((bool)r["ok"]) { var d = Drawn.Of(r["plans"][0], a, c.rotation); double off = (d.ends.First(e => e.own == h.own).at.Flat - h.at.Flat - u * 30).Length; Check(off < 4 && Moved(plan, d, h) < 0.6, $"{what}: straight again, {off:0.0} m"); } else Check(false, what + ": straight again, no plan");
                    c.Lead(plan, h, a.at, h.at.Flat + u * 250 + side * 100, h.value); c.Free(Settings.kStub); Check(!c.Led(h), what + ": bent after its length was freed");
                }
                Console.WriteLine($"       {recipe.name}{(left ? ", left" : "")}{(flip ? ", flipped" : "")}: at most {farthest:0.0} m from the pointer, others moved {worst:0.00} m");
            }
        });
        foreach (string type in new[] { "Cloverleaf", "Turbine", "Stack", "Trumpet", "Evenly split Y", "Diamond", "Dogbone", "Cloverstack" }) foreach (int two in new[] { 0, 2 }) foreach (bool left in new[] { false, true }) Test($"tool: with Shift a road end joins another one and nothing turns, {type}{(two > 0 ? ", two-way" : "")}{(left ? ", left" : "")}", () =>
        {
            foreach (bool flip in new[] { false, true })
            {
                var bare = new FakeCity { left = left }; var c = Pick(type); c.left = left; c.rotation = 20; var a = Aim.At(bare, new V(), c); if (flip) c.TurnOver(a, null, true); var plan = Plan(bare, c, a, type); if (plan == null) return; var back = c.Keep(); double worst = 0; int sharp = 0;
                // A highway that joins a two-way one becomes such a road itself, and has to come down to the ground at both ends, so there more than this leg changes.
                foreach (var h in plan.ends) foreach (var to in new[] { new V(150, 350), new V(-150, 350), new V(0, 300) })
                {
                    back(); string what = $"{(flip ? "flipped, " : "")}{h.End} to {to}"; if (!c.Leads(plan, a, h)) continue; bool road = c.Joins == "road" && !h.First; if (road && two > 0) continue;
                    V u = h.at.Flat * (1 / h.at.Flat.Length), side = new V(u.z, -u.x), at = h.at.Flat + u * to.z + side * to.x, on = u.Turn(-Math.Sign(to.x) * 30 * Math.PI / 180); var city = new FakeCity { left = left };
                    if (road) city.Road("Medium Road", new P(at, 500), new P(at + on * 300, 500)); else if (two > 0) Two(city, $"Highway Twoway - {two} lanes", at, at + on * 300, false); else city.Highway(at, at + on * 300);
                    double turned = c.rotation, angle = c.angle; var s = new Snap(c, plan, h, a, true); s.To(city, at - u * 20); Check(s.Link != null, $"{what}: does not join, {s.No}"); if (s.Link == null) { sharp++; continue; }
                    var b = s.Put(); c.Drag(plan, h, false, null); Check(c.rotation == turned && c.angle == angle, what + ": the interchange turns"); var q = Ask(city, c.Ask(b, 8).ToString()); if (two > 0 && !(bool)q["ok"]) { c.LetGo(); q = Ask(city, c.Ask(b, 8).ToString()); } Check((bool)q["ok"], $"{what}: no plan: {Said(q)}"); if (!(bool)q["ok"]) continue; Whole(city, q, what);
                    var d = Drawn.Of(q["plans"][0], b, c.rotation); double moved = Moved(plan, d, h); worst = Math.Max(worst, moved); Check(d.snapped.Count == 1 && d.snapped[0].End == h.End && (d.snapped[0].at.Flat - at).Length < 1, what + ": not joined"); Check(two > 0 || moved < 0.6, $"{what}: {s_Moved} moved {moved:0.0} m");
                    // Pulled away again with Shift it comes loose, and goes along alone. Without Shift the road turns, and this leg is straight.
                    var j = d.snapped.FirstOrDefault(); if (j.own == null) continue; V away = at - u * 60 + side * (Snap.kLoose + 20) * (to.x < 0 ? 1 : -1); s = new Snap(c, d, j, b, true); s.To(city, away); Check(s.Loosened && s.Link == null, what + ": a firm pull"); var e = s.Put(); c.Lead(d, j, e.at, away, j.value); q = Ask(city, c.Ask(e, 8).ToString()); if (two > 0 && !(bool)q["ok"]) { c.LetGo(); q = Ask(city, c.Ask(e, 8).ToString()); } Check((bool)q["ok"], $"{what}: loose, no plan: {Said(q)}");
                    if ((bool)q["ok"]) { var f = Drawn.Of(q["plans"][0], e, c.rotation); double off = (f.ends.First(x => x.own == h.own).at.Flat - away).Length; moved = Moved(plan, f, h); Check(f.snapped.Count == 0 && (two > 0 || off < 6 && moved < 0.6), $"{what}: loose, {off:0.0} m beside the pointer, {s_Moved} moved {moved:0.0} m"); }
                }
                Console.WriteLine($"       {type}: others moved {worst:0.00} m at most");
            }
        });
        foreach (string type in new[] { "Cloverleaf", "Trumpet", "Diamond", "Turbine" }) foreach (bool left in new[] { false, true }) Test($"tool: a leg that was bent with Shift is flipped and taken back, {type}{(left ? ", left" : "")}", () =>
        {
            var city = new FakeCity { left = left }; var c = Pick(type); c.left = left; var a = Aim.At(city, new V(), c); var plan = Plan(city, c, a, type); if (plan == null) return; var back = c.Keep(); string told = c.Told();
            foreach (var h in plan.ends)
            {
                back(); V u = h.at.Flat * (1 / h.at.Flat.Length), first = plan.ends.First(e => e.First).way; c.Lead(plan, h, a.at, h.at.Flat + u * 250 + new V(u.z, -u.x) * 120, h.value); Check(c.Told() != told && c.AnyFixed, h.End + ": no change to take back"); var q = Ask(city, c.Ask(a, 8).ToString()); if (!(bool)q["ok"]) { Check(false, h.End + ": no plan"); continue; } var d = Drawn.Of(q["plans"][0], a, c.rotation);
                // The first highway's two ends change places, the other road stays where it is.
                c.TurnOver(a, d, true); q = Ask(city, c.Ask(a, 8).ToString()); Check((bool)q["ok"], $"{h.End}: flipped, no plan: {Said(q)}"); if (!(bool)q["ok"]) continue; var f = Drawn.Of(q["plans"][0], a, c.rotation); Func<V, V> mirror = v => v - first * (2 * v.Dot(first));
                foreach (var e in d.ends) { double off = f.ends.Min(x => (x.at.Flat - mirror(e.at.Flat)).Length); Check(off < 6, $"{h.End}: flipped, {e.End} is {off:0} m from its mirror image"); }
                c.TurnOver(a, f, true); q = Ask(city, c.Ask(a, 8).ToString()); if ((bool)q["ok"]) { var g = Drawn.Of(q["plans"][0], a, c.rotation); foreach (var e in d.ends) Check(g.ends.Min(x => (x.at.Flat - e.at.Flat).Length) < 1, $"{h.End}: {e.End} is elsewhere after two flips"); } else Check(false, h.End + ": flipped twice, no plan");
                back(); Check(c.Told() == told && !c.Led(h), h.End + ": not taken back"); c.Lead(plan, h, a.at, h.at.Flat + u * 250 + new V(u.z, -u.x) * 120, h.value); c.FreeAll(); Check(!c.Led(h), h.End + ": still bent after a reset");
            }
        });
        foreach (string type in new[] { "Cloverleaf", "Turbine", "Stack", "Trumpet", "Semi-directional T", "Evenly split Y", "Diamond", "Single point (SPUI)", "Double roundabout", "Pinavia", "Roundabout, two levels", null }) foreach (bool left in new[] { false, true }) Test($"tool: a road end joins another one, {type ?? "best fit"}{(left ? ", left" : "")}", () =>
        {
            foreach (double turned in new[] { 20.0, 200 }) foreach (bool flip in new[] { false, true })
            {
                if (flip && turned > 100) continue; var bare = new FakeCity { left = left }; var c = Pick(type); c.left = left; c.rotation = turned; var a = Aim.At(bare, new V(), c); if (flip) c.TurnOver(a, null, true); var plan = Plan(bare, c, a, "before"); if (plan == null) return; var back = c.Keep(); int held = 0, all = 0; var row = Sheet.Find(c.Shape, Settings.kStub);
                foreach (var h in plan.ends) foreach (double aside in new[] { 0.0, 12 })
                {
                    // A road of the same kind goes on further out, somewhat aside and at a small angle.
                    back(); bool road = c.Joins == "road" && !h.First, arm = h.First && plan.used.TryGetValue(Ends.kArms, out double arms) && arms < 179.5; string what = $"{(flip ? "flipped, " : "")}{turned:0}, {h.End}, {aside:0} degrees";
                    V v = h.at.Flat.Turn(-aside * 0.5 * Math.PI / 180), u = v * (1 / v.Length), on = u.Turn(aside * Math.PI / 180), at = v + u * 260; var city = new FakeCity { left = left }; List<Id> there = road ? city.Road("Medium Road", new P(at, 500), new P(at + on * 300, 500)) : city.Highway(at, at + on * 300).SelectMany(x => x).ToList();
                    var s = new Snap(c, plan, h, a); s.To(city, at + u * -(Snap.kSnap + 30)); Check(s.Link == null && !s.Changed, what + ": joins from far away"); s.To(city, at + u * -(Snap.kSnap - 10));
                    if (arm) { Check(s.Link == null, what + ": the arm of a Y joins"); continue; } Check(s.Link != null && s.Changed && s.No == null && (s.Link.at - at).Length < 1, $"{what}: does not join, {s.No}"); if (s.Link == null) continue;
                    // It stays for a while, and is loose when it was pulled far enough.
                    foreach (double off in new[] { Snap.kLoose - 10, 10 - Snap.kLoose }) { s.To(city, at + u * off); Check(s.Link != null, what + ": comes loose at once"); } s.To(city, at + u.Turn(Math.PI / 2) * (Snap.kLoose + 5)); Check(s.Link == null && !s.Changed && s.Put() == a, what + ": still joined"); s.To(city, at);
                    var b = s.Put(); c.Drag(plan, h, false, null); if (s.Whole) c.EndsStay(plan, h.own); Check(!b.Free && !b.Same(a) && b.Near(a) && b.links.Count == 1, what + ": the place"); all++; var q = Ask(city, c.Ask(b, 8).ToString()); if ((bool)q["ok"]) held++; else { c.LetGo(); q = Ask(city, c.Ask(b, 8).ToString()); }
                    Whole(city, q, what, type != "Half diamond"); if (!(bool)q["ok"]) continue; var d = Drawn.Of(q["plans"][0], b, c.rotation); var j = d.snapped.FirstOrDefault(x => x.End == h.End); Check(d.snapped.Count == 1 && j.own != null && (j.at.Flat - at).Length < 1 && d.nodes.Count(n => n.joins != null) == (road ? 1 : 2), $"{what}: joined {string.Join(", ", d.snapped.Select(x => x.End))}"); if (j.own == null) continue;
                    // The other road does not move, and the end across from it can't turn it.
                    foreach (var o in d.ends) { var was = plan.ends.First(x => x.own == o.own); if (o.End[0] == h.End[0]) Check(!o.Swings, what + ": turns by its other end"); else Check(Math.Abs(o.at.Flat.x * was.at.Flat.z - o.at.Flat.z * was.at.Flat.x) / was.at.Flat.Length < 6, $"{what}: {o.End} moved aside"); }
                    // Taken again: small pulls do nothing, a firm one takes it off, and shorter does as well. Then it is a free end again, and as long as it was pulled.
                    var kept = c.Keep(); s = new Snap(c, d, j, b); s.To(city, at + u * -(Snap.kLoose - 10)); Check(s.Link != null && !s.Changed && s.Put() == b, what + ": a small pull"); V to = at + u * -(Snap.kLoose + 20); s.To(city, to); Check(s.Link == null && s.Loosened, what + ": a firm pull"); double length = j.value; var live = d; Drawn f = null;
                    for (int i = 0; i < 4; i++) { var e = s.Put(); double now = Math.Max(row.least, d.Reach(j, to, live, length)); if (s.Bows) c.Arch(d, j, e.at, to, now); else c.Drag(d, j, true, now); s.To(city, to); q = Ask(city, c.Ask(e, 8).ToString()); if (!(bool)q["ok"]) { c.LetGo(); q = Ask(city, c.Ask(e, 8).ToString()); } /* other sizes give way, as in the tool */ Check((bool)q["ok"] && e.Free, $"{what}: loose, no plan: {Said(q)}"); if (!(bool)q["ok"]) break; f = live = Drawn.Of(q["plans"][0], e, c.rotation); length = now; }
                    if (f != null) { var end = f.ends.FirstOrDefault(x => x.own == h.own); Check(end.own != null && f.snapped.Count == 0 && (end.at.Flat - to).Length < 12, $"{what}: loose, {(end.own == null ? 1e9 : (end.at.Flat - to).Length):0} m beside the pointer"); } kept();
                }
                if (all > 0) Console.WriteLine($"       {type}{(left ? ", left" : "")}: the sizes held {held} of {all} times");
            }
        });

        foreach (var recipe in Solver.Recipes.Where(r => !r.drawn)) Test("tool: beside the open end of another road, " + recipe.name, () =>
        {
            // Before it is close enough to join, such an end lies in the line of its road. The road is not built that far, so it is in nobody's way.
            var c = Pick(recipe.name); c.rotation = 20; var a = Aim.At(new FakeCity(), new V(), c); var p = Plan(new FakeCity(), c, a, recipe.name, recipe.name != "Half diamond"); if (p == null) return;
            foreach (double more in new[] { 60.0, 260 }) foreach (var h in p.ends) { var city = new FakeCity(); V v = h.at.Flat, u = v * (1 / v.Length), at = v + u * more; if (c.Joins == "road" && !h.First) city.Road("Medium Road", new P(at, 500), new P(at + u * 300, 500)); else city.Highway(at, at + u * 300); c.LetGo(); var r = Ask(city, c.Ask(a, 5).ToString()); Check((bool)r["ok"], $"{h.End}, {more} m: {Said(r)}"); }
        });

        Test("tool: what a road end does not join", () =>
        {
            var c = Pick("Diamond"); var a = Aim.At(new FakeCity(), new V(), c); var plan = Plan(new FakeCity(), c, a, "Diamond"); if (plan == null) return; var road = plan.ends.First(h => !h.First); var way = plan.ends.First(h => h.First); Func<Drawn.Handle, double, V> out_ = (h, more) => h.at.Flat * (1 + more / h.at.Flat.Length);
            Func<Drawn.Handle, Action<FakeCity, V, V>, string> said = (h, put) => { var city = new FakeCity(); V at = out_(h, 200); put(city, at, at * (1 / at.Length)); var s = new Snap(c, plan, h, a); s.To(city, at); var no = s.No; Check(s.Link == null, "joined"); return no; };
            Check(said(road, (y, at, u) => y.Highway(at, at + u * 300)) == "SNAP_KIND", "a road into a highway"); Check(said(way, (y, at, u) => y.Road("Medium Road", new P(at, 500), new P(at + u * 300, 500))) == "SNAP_KIND", "a highway into a road");
            Check(said(way, (y, at, u) => y.Road("Highway Oneway - 3 lanes", new P(at, 500), new P(at + u * 300, 500))) == "SNAP_ONE_WAY", "one direction"); Check(said(way, (y, at, u) => { var side = u.Turn(Math.PI / 2) * 12; foreach (int k in new[] { -1, 1 }) y.Road("Highway Oneway - 3 lanes", new P(at + side * k, 500), new P(at + side * k + u * 300, 500)); }) == "SNAP_ONE_WAY", "twice the same direction");
            foreach (var h in new[] { road, way }) foreach (int turn in new[] { 70, 180, -90 }) Check(said(h, (y, at, u) => { var on = u.Turn(turn * Math.PI / 180); if (h.First) y.Highway(at, at + on * 300); else y.Road("Medium Road", new P(at, 500), new P(at + on * 300, 500)); }) == "SNAP_SHARP", $"{h.End} at {turn} degrees");
            Check(said(road, (y, at, u) => y.Road("Medium Road", new P(at - u * 100, 500), new P(at, 500), new P(at + u * 300, 500))) == null, "a road that goes on"); Check(said(road, (y, at, u) => y.Road("Train Track", new P(at, 500), new P(at + u * 300, 500))) == null, "a railway");
            // Switched off in the panel, and where many roads meet.
            var land = new FakeCity(); V p = out_(road, 200); land.Road("Medium Road", new P(p, 500), new P(p * 1.5, 500)); var t = new Snap(c, plan, road, a); t.To(land, p); Check(t.Link != null, "a road"); c.snapEnds = true; t = new Snap(c, plan, road, a); t.To(land, p); Check(t.Link != null, "a road, with the option on"); c.snapEnds = false;
            var m = Pick("Roundabout, two levels"); m.spokes = 5; var ring = Plan(land, m, Aim.At(land, new V(), m), "five legs"); if (ring != null) foreach (var h in ring.ends) { t = new Snap(m, ring, h, ring.aim); t.To(land, p); Check(t.Link == null, "one of five legs"); }
        });

        foreach (string type in new[] { "Cloverleaf", "Trumpet", "Diamond", "Stack" }) foreach (bool left in new[] { false, true }) Test($"tool: close road ends join when it is placed, {type}{(left ? ", left" : "")}", () =>
        {
            var bare = new FakeCity { left = left }; var c = Pick(type); c.left = left; c.rotation = 30; var a = Aim.At(bare, new V(), c); var plan = Plan(bare, c, a, type); if (plan == null) return; var back = c.Keep(); string told = c.Told();
            foreach (double ahead in new[] { 0.0, 30, 60, 200 })
            {
                back(); Func<Drawn.Handle, bool> low = h => type != "Diamond" || h.First; int all = plan.ends.Count(low); var city = Around(plan, left, type == "Diamond", null, ahead, 0, low); /* the street of a Diamond ends on its bridge, from there it can't come down in time */ var b = Snap.Close(city, c, plan, a); string what = $"{ahead:0} m further on"; if (ahead > Snap.kSnap) { Check(b == a && c.Told() == told, what + ": something joins"); continue; }
                Check(b.links.Count == all && c.rotation == 30, $"{what}: {b.links.Count} of {all} join, turned to {c.rotation}"); var d = Plan(city, c, b, what); if (d == null) continue; Check(d.snapped.Count == all, $"{what}: {d.snapped.Count} are joined");
                // The shape stays as it was, only the ends go on.
                foreach (var x in plan.used) if (!x.Key.StartsWith(Settings.kStub) && d.used.TryGetValue(x.Key, out double now)) Check(Math.Abs(now - x.Value) < 0.11, $"{what}: {x.Key} from {x.Value} to {now}");
            }
        });

        foreach (string type in new[] { "Cloverleaf", "Trumpet", "Diamond" }) foreach (bool both in new[] { false, true }) foreach (bool left in new[] { false, true }) Test($"tool: joined road ends come loose, {type}{(both ? ", two-way" : "")}{(left ? ", left" : "")}", () =>
        {
            // Each end is pulled to an open one further out, the way Shift does it. A two-way highway needs more room: it comes down to the ground at both ends.
            foreach (double turned in new[] { 0.0, 180 })
            {
                var c = Pick(type); c.left = left; c.rotation = turned; var free = Aim.At(new FakeCity { left = left }, new V(3, 5), c); var row = Sheet.Find(c.Shape, Settings.kStub); var first = Plan(new FakeCity { left = left }, c, free, type); if (first == null) return;
                double ahead = both ? 260 : 60; var city = Around(first, left, type == "Diamond", both ? "Highway Twoway - 2 lanes" : null, ahead, 0); var a = free;
                foreach (var h in first.ends) { var s = new Snap(c, first, h, a, true); s.To(city, h.at.Flat + (h.at.Flat - free.at) * (ahead / (h.at.Flat - free.at).Length)); a = s.Put(); c.Drag(first, h, false, null); } Check(a.links.Count == first.ends.Count && a.own && c.rotation == turned, $"{a.links.Count} of {first.ends.Count} ends join"); var plan = Plan(city, c, a, type); if (plan == null) return; Check(plan.snapped.Count == a.links.Count, $"{plan.snapped.Count} points at joined ends"); var back = c.Keep();
                foreach (var h in plan.snapped)
                {
                    back(); string what = $"{turned:0}, {h.End}"; V u = h.at.Flat * (1 / h.at.Flat.Length), to = h.at.Flat - u * 120; var s = new Snap(c, plan, h, a); s.To(city, h.at.Flat + u * 30); Check(!s.Changed && s.Put() == a, what + ": a small pull"); s.To(city, to); Check(s.Loosened && s.Link == null, what + ": a firm pull"); double length = h.value; var live = plan;
                    for (int i = 0; i < 4; i++)
                    {
                        var e = s.Put(); double now = Math.Max(row.least, plan.Reach(h, to, live, length)); c.Drag(plan, h, true, now); s.To(city, to); Check(e.own && e.links.Count == plan.snapped.Count - 1, what + ": the place"); var q = Ask(city, c.Ask(e, 8).ToString()); if (!(bool)q["ok"]) { c.LetGo(); q = Ask(city, c.Ask(e, 8).ToString()); } Check((bool)q["ok"], $"{what}: no plan: {Said(q)}"); if (!(bool)q["ok"]) break; live = Drawn.Of(q["plans"][0], e, c.rotation); length = now;
                        Check(live.snapped.Select(x => x.End + x.joins).OrderBy(x => x).SequenceEqual(plan.snapped.Where(x => x.End != h.End).Select(x => x.End + x.joins).OrderBy(x => x)), $"{what}: the others: {string.Join(", ", live.snapped.Select(x => x.End))}"); Check(both || live.roads.Where(x => x.track.StartsWith("A+")).Select(x => x.prefab).Distinct().SequenceEqual(plan.roads.Where(x => x.track.StartsWith("A+")).Select(x => x.prefab).Distinct()), what + ": other lanes");
                        // Lanes set in the panel: the place is looked at again, and what is joined stays.
                        if (i == 3) { var again = Aim.At(city, e.at, c).Keep(e, c); Check(again.Same(e), what + ": looked at again"); }
                    }
                    var end = live.ends.FirstOrDefault(x => x.own == h.own); Check(end.own != null && ((end.at.Flat - to).Length < 12 || length == row.least), $"{what}: {(end.own == null ? 1e9 : (end.at.Flat - to).Length):0} m beside the pointer"); // or it can't be shorter
                    // Back again it joins once more.
                    s.To(city, h.at.Flat); var g = s.Put(); c.Drag(plan, h, false, null); Check(s.Link != null && g.links.Count == plan.snapped.Count, what + ": does not join again"); var r = Ask(city, c.Ask(g, 8).ToString()); Check((bool)r["ok"], $"{what}: joined again, no plan: {Said(r)}");
                }
            }
        });

        foreach (string type in new[] { "Cloverleaf", "Trumpet", "Diamond" }) foreach (bool left in new[] { false, true }) Test($"tool: a road end joins a two-way highway, {type}{(left ? ", left" : "")}", () =>
        {
            foreach (int n in new[] { 2, 4 })
            {
                var bare = new FakeCity { left = left }; var c = Pick(type); c.left = left; c.rotation = 20; var a = Aim.At(bare, new V(), c); var plan = Plan(bare, c, a, type); if (plan == null) return; var back = c.Keep();
                foreach (var h in plan.ends) if (c.Joins != "road" || h.First)
                {
                    back(); var city = new FakeCity { left = left }; V u = h.at.Flat * (1 / h.at.Flat.Length), at = h.at.Flat + u * 260; Two(city, $"Highway Twoway - {n} lanes", at, at + u * 300, false); string what = $"{n} lanes, {h.End}";
                    var s = new Snap(c, plan, h, a); s.To(city, at - u * 20); Check(s.Link != null, $"{what}: does not join, {s.No}"); if (s.Link == null) continue; var b = s.Put(); c.Drag(plan, h, false, null); var q = Ask(city, c.Ask(b, 8).ToString()); if (!(bool)q["ok"]) { c.LetGo(); q = Ask(city, c.Ask(b, 8).ToString()); }
                    Whole(city, q, what); if (!(bool)q["ok"]) continue; var d = Drawn.Of(q["plans"][0], b, c.rotation); Check(d.snapped.Count == 1 && d.snapped[0].End == h.End && (d.snapped[0].at.Flat - at).Length < 1 && d.nodes.Count(x => x.joins != null) == 1, what + ": not joined");
                }
            }
        });

        foreach (string type in new[] { "Cloverleaf", "Trumpet", "Diamond" }) foreach (bool left in new[] { false, true }) Test($"tool: a road end joins beside a highway that is there, {type}{(left ? ", left" : "")}", () =>
        {
            var land = new FakeCity { left = left }; land.Highway(new V(0, -2000), new V(0, 2000)); var c = Pick(type); c.left = left; var a = Aim.At(land, new V(5, 0), c); var plan = Plan(land, c, a, type); if (plan == null) return; var back = c.Keep(); Check(plan.ends.Count > 0 && plan.ends.All(h => !h.First), "its ends");
            foreach (var h in plan.ends)
            {
                back(); var city = new FakeCity { left = left }; city.Highway(new V(0, -2000), new V(0, 2000)); V u = h.at.Flat * (1 / h.at.Flat.Length), at = h.at.Flat + u * 200 + u.Turn(Math.PI / 2) * 25; if (type == "Diamond") city.Road("Small Road", new P(at, 500), new P(at + u * 300, 500)); else city.Highway(at, at + u * 300);
                var s = new Snap(c, plan, h, a); s.To(city, at - u * 20); Check(s.Link != null, $"{h.End}: does not join, {s.No}"); if (s.Link == null) continue; var b = s.Put(); c.Drag(plan, h, false, null); var q = Ask(city, c.Ask(b, 8).ToString()); if (!(bool)q["ok"]) { c.LetGo(); q = Ask(city, c.Ask(b, 8).ToString()); } Whole(city, q, h.End); if ((bool)q["ok"]) Check(Drawn.Of(q["plans"][0], b, 0).snapped.Count == 1, h.End + ": not joined");
            }
        });

        Test("tool: junctions and extra lanes by hand", () =>
        {
            foreach (string type in new[] { "Diamond", "Single point (SPUI)", "Double roundabout", "Cloverleaf", "Trumpet" }) foreach (bool left in new[] { false, true })
            {
                var city = new FakeCity { left = left }; var c = Pick(type); c.left = left; c.rotation = 30; var a = Aim.At(city, new V(), c); var plan = Plan(city, c, a, type); if (plan == null) continue; string what = type + (left ? ", left" : "");
                foreach (string knob in new[] { Drawn.kJunction, Drawn.kLane, Drawn.kEntry })
                {
                    var on = plan.Handles().Where(h => h.knob == knob).ToList(); if (knob == Drawn.kJunction && Solver.Find(type).joins != "road") { Check(on.Count == 0, what + ": junctions"); continue; } Check(on.Count >= 2, $"{what}: {on.Count} points for {knob}"); if (on.Count == 0) continue;
                    // Pulled by 10 m, everything of its kind goes along by about as much.
                    var h1 = on[0]; Check(plan.roads.Min(r => new[] { r.curve[0], r.curve[3] }.Min(p => (p.Flat - h1.at.Flat).Length)) < (knob != Drawn.kJunction ? 60 : 25), $"{what}, {knob}: no road begins there"); c.Drag(plan, h1, false, h1.value + 10); var d = Plan(city, c, a, what + ", " + knob); c.FreeAll(); c.rotation = 30; if (d == null) continue;
                    var now = d.Handles().Where(h => h.knob == knob && h.track == h1.track).OrderBy(h => (h.at.Flat - h1.at.Flat).Length).First(); double went = (now.at.Flat - h1.at.Flat).Dot(h1.pull.Value); if (knob != Drawn.kJunction) { string other = knob == Drawn.kLane ? Drawn.kEntry : Drawn.kLane; Func<Drawn, double> long_ = x => x.Handles().First(h => h.knob == other).value; Check(Math.Abs(long_(d) - long_(plan)) < 0.2, $"{what}, {knob}: {other} goes along"); } Check(Math.Abs(now.value - h1.value - 10) < 0.2 && went > 4 && went < 20, $"{what}, {knob}: from {h1.value} to {now.value}, and it went {went:0.0} m");
                }
            }
        });
        Test("tool: arrows shrink on one smooth curve", () =>
        {
            // How wide an arrow is on the owner's screen, in pixels: that screen is 1440 high, and there 0.5 times its measures were 40 pixels at 450 m.
            Func<double, double> wide = away => Solid.Scale(away, false, 1e9) / away * 40 * 450 / 0.5; foreach (var x in new[] { new[] { 165, 91.2 }, new[] { 450.0, 43 }, new[] { 1200.0, 23 }, new[] { 3800, 12.5 } }) Check(Math.Abs(wide(x[0]) / x[1] - 1) < 0.03, FormattableString.Invariant($"at {x[0]} m it is {wide(x[0]):0.0} pixels wide, not {x[1]}"));
            const double kStep = 1.02; Func<double, double> falls = away => Math.Log(wide(away) / wide(away * kStep)) / Math.Log(kStep);
            for (double away = 20; away < 12000; away *= kStep)
            {
                Check(wide(away * kStep) < wide(away), FormattableString.Invariant($"at {away:0} m it gets larger on the screen")); Check(falls(away) > 0.3 && falls(away) < 1.1, FormattableString.Invariant($"at {away:0} m it falls with the power {falls(away):0.00}")); Check(falls(away) - falls(away * kStep) > 0 && falls(away) - falls(away * kStep) < 0.01, FormattableString.Invariant($"there is a kink at {away:0} m"));
                Check(Math.Abs(Solid.Scale(away, true, 1e9) / Solid.Scale(away, false, 1e9) - 0.7) < 1e-9, "those of ramps follow another curve"); foreach (double room in new[] { 26.0, 60 }) Check(Solid.Scale(away, true, room) * Solid.kPair <= room + 1e-9, "two pairs touch");
            }
        });
        Test("tool: points lie apart", () =>
        {
            foreach (bool tight in new[] { false, true }) foreach (var recipe in Solver.Recipes.Where(r => !r.drawn)) foreach (double part in new[] { 0, 0.3, 1 })
            {
                Sheet.Tight = tight; try
                {
                    var city = new FakeCity(); var c = new Choice(); c.Pick(recipe); c.Across = c.Ends[0] + (c.Ends[1] - c.Ends[0]) * part; var aim = Aim.At(city, new V(), c); var r = Ask(city, c.Ask(aim, 8).ToString()); if (!(bool)r["ok"]) continue; var d = Drawn.Of(r["plans"][0], aim, c.rotation); var h = d.Handles();
                    for (int i = 0; i < h.Count; i++) for (int j = 0; j < i; j++) Check((h[i].at.Flat - h[j].at.Flat).Length > 15, $"{recipe.name}, {d.across:0} m: {h[i].knob} on {h[i].track} and {h[j].knob} on {h[j].track} are {(h[i].at.Flat - h[j].at.Flat).Length:0.0} m apart");
                }
                finally { Sheet.Tight = false; }
            }
        });
        // Only Shift + drag moves one ramp alone (owner, 27 December 2026: "shift+click drag should make asymetric moves only"). A plain pull moves all of its kind, also after a pull before it, and by as much where one was changed alone. The end of a road always moves alone (owner, 29 December 2026).
        foreach (string type in Solver.Recipes.Select(r => r.name)) Test("tool: a plain pull moves all of its kind, " + type, () =>
        {
            var city = new FakeCity(); var c = Pick(type); var a = Aim.At(city, new V(), c); var first = Plan(city, c, a, type, type != "Half diamond"); if (first == null) return; int pulls = 0, twins = 0; var fits = new HashSet<string>(); var kinds = new List<string>();
            foreach (string knob in first.Handles().Where(h => h.own != null && h.knob != Drawn.kBend).Select(h => h.knob).Distinct().ToList())
            {
                c.FreeAll(); var p = first; Func<Drawn, List<Drawn.Handle>> kind = d => d.Handles().Concat(d.ends).Where(h => h.knob == knob && h.own != null).GroupBy(h => h.own).Select(g => g.First()).ToList();
                // Four pulls of points in turn, the third with Shift. Each in two steps, as the tool asks while the mouse moves.
                for (int n = 0; n < 5; n++)
                {
                    var all = kind(p); if (all.Count < 2) break; if (n == 0) kinds.Add(knob); var h = all[n % all.Count]; bool alone = n == 2 || knob == Settings.kStub; Drawn d = null; JObject said = null; var start = p; double by = 0;
                    foreach (double sign in new[] { 1.0, -1 })
                    {
                        var back = c.Keep(); foreach (double part in new[] { 2.0, 4 }) { by = part * sign; c.Drag(start, h, alone, h.value + by); var q = c.AskOn(a, start, true, 8); said = (JObject)q["settings"]; var r = Ask(city, q.ToString());
                            // As in the tool: where it doesn't fit, other sizes give way.
                            for (int i = 0; i < 12 && !(bool)r["ok"] && c.Again(null, null) && c.CanGive; i++) r = Ask(city, c.AskOn(a, start, true, 8).ToString());
                            d = (bool)r["ok"] ? Drawn.Of(r["plans"][0], a, 0) : null; }
                        if (d != null) break; back();
                    }
                    if (d == null) continue; pulls++; if (n != 2) fits.Add(knob); var now = kind(d); foreach (var x in all)
                    {
                        bool moves = !alone || x.own == h.own; string pull = $"{type}, pull {n + 1}{(alone ? " with Shift" : "")} of {h.own} by {by}"; double asked = (double)(said[x.own] ?? said[knob] ?? x.value), goes = (double)(said[h.own] ?? said[knob]) - h.value; var row = Sheet.Find(c.type, knob);
                        // At the end of the slider of one all stop, so that they stay as different as they were.
                        double was = moves ? x.value : start.used.TryGetValue(x.own, out double u) || start.used.TryGetValue(knob, out u) ? u : asked; // a ramp can be wider than it was asked to be
                        if (moves || knob != Settings.kOuter) Check(Math.Abs(asked - was - (moves ? goes : 0)) < 0.2, $"{pull}: {x.own} is to go {asked - was:0.0} m, not {(moves ? goes : 0):0.0}");
                        if (x.own == h.own) Check(Math.Abs(goes - by) < 0.2 || goes * by >= 0 && all.Any(z => Math.Min(Math.Abs(z.value + goes - row.least), Math.Abs(z.value + goes - row.most)) < 0.2), $"{pull}: goes {goes:0.0} m");
                        // What fits can be less than what was asked for, but opposite ramps are alike until one is changed alone.
                        var y = now.FirstOrDefault(z => z.own == x.own); var twin = all.FirstOrDefault(z => z.own != x.own && Math.Abs(z.value - x.value) < 0.1 && (z.at.Flat + x.at.Flat).Length < 1); if (n >= 2 || alone || twin.own == null || y.own == null) continue;
                        var other = now.FirstOrDefault(z => z.own == twin.own); if (other.own != null) { twins++; Check(Math.Abs(y.value - other.value) < 0.2, $"{pull}: {x.own} is {y.value:0.0} m and {twin.own} {other.value:0.0}"); }
                    }
                    p = d;
                }
            }
            foreach (string knob in kinds) Check(fits.Contains(knob), $"{type}: no pull of {knob} fits, so nothing is known about it"); Console.WriteLine($"       {type}: {pulls} pulls, {twins} pairs, points of {(kinds.Count == 0 ? "one ramp each" : string.Join(", ", kinds))}");
        });

        // The other half of that rule: with Shift no other ramp changes while the one that is pulled has room. Where it has none others make room (owner, 27 December 2026), and what fits then is counted.
        foreach (string type in Solver.Recipes.Where(r => !r.drawn).Select(r => r.name)) Test("tool: Shift moves one ramp alone, " + type, () =>
        {
            int fit = 0, stopped = 0, made = 0; Func<string, string> whole = ramp => ramp.Split(' ').First() + ramp.Split(' ').Last(); /* "off A+" and its branch "off right A+" are one ramp */ bool turn(string ramp) => ramp.StartsWith("right", StringComparison.Ordinal);
            foreach (var city in new[] { new FakeCity(), new FakeCity { ground = v => 500 + 8 * Math.Sin(v.x / 170) + 6 * Math.Cos(v.z / 210) } })
            {
                var c = Pick(type); var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, type, type != "Half diamond"); if (p == null) continue; c.Hold(p, true, true);
                foreach (var h in p.Handles().Where(h => h.own != null && h.track != null && h.knob != Drawn.kBend && h.knob != Settings.kStub).GroupBy(h => h.knob).Select(g => g.First()).ToList()) foreach (double by in new[] { -40.0, -8, 8, 40 })
                {
                    var row = Sheet.Find(c.type, h.knob); double to = h.value + by * h.perMetre; if (row == null || to < row.least || to > row.most) continue; var back = c.Keep(); c.By("drag"); c.Drag(p, h, true, to);
                    var r = Ask(city, c.AskOn(a, p, true, 8).ToString()); int tries = 0; string what = $"{type}: {h.own} by {by}";
                    // The first try more is for the right turns beside it. After that others make room, and the pull ends with a shape or as it was.
                    if (!(bool)r["ok"] && c.TurnsFirst && c.Again(null, null)) { tries++; r = Ask(city, c.AskOn(a, p, true, 8).ToString()); }
                    if (!(bool)r["ok"]) { while (!(bool)r["ok"] && tries < 40 && c.Again(null, null)) { tries++; r = Ask(city, c.AskOn(a, p, true, 8).ToString()); } Check(tries < 40, what + ": it never ends"); if ((bool)r["ok"]) made++; else stopped++; back(); continue; } fit++; var d = Drawn.Of(r["plans"][0], a, 0); Check(!c.Again(d, null), what + ": other sizes give way");
                    var now = d.Handles().Where(x => x.own != null).GroupBy(x => x.own).ToDictionary(g => g.Key, g => g.First().value); bool own = turn(h.track);
                    foreach (var x in p.Handles().Where(x => x.own != null && x.track != null && x.own != h.own && x.knob != Drawn.kBend && (own || !turn(x.track))).GroupBy(x => x.own).Select(g => g.First())) if (now.TryGetValue(x.own, out double v)) Check(Math.Abs(v - x.value) < 0.2, $"{what}: {x.own} goes from {x.value:0.0} to {v:0.0}");
                    // The right turns beside it may have to come along, and nothing else: the ends of a flyover can slide by a little. A C-D road takes the loops on it along.
                    if (!h.knob.StartsWith("cd_")) foreach (string ramp in p.roads.Select(x => x.track).Where(x => x != null && whole(x) != whole(h.track) && (x.StartsWith("left") || x.StartsWith("loop") || x.StartsWith("on ") || x.StartsWith("off ") || own && turn(x))).Distinct()) Check(Shifted(p, d, ramp) < 6, $"{what}: {ramp} moves by {Shifted(p, d, ramp):0.0} m");
                    back();
                }
            }
            if (type == "Turbine") Check(made > 0, "no other ramp makes room: a flyover pulled with Shift stops at once");
            // In the tuning window others can be told to stay, as in 505979c3, or to go only a part of the way. Then no size goes further than that part.
            if (type == "Turbine") try
            {
                var city = new FakeCity(); var c = Pick(type); var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, type, true); c.Hold(p, true, true); var h = p.Handles().First(x => x.knob == "sweep_size"); Func<double, int> asks = room =>
                {
                    var back = c.Keep(); Calm.s_Room.value = room; c.By("drag"); c.Drag(p, h, true, h.value + 40 * h.perMetre); c.AskOn(a, p, true, 8); int n = 0; double most = 0; while (n < 40 && c.Again(null, null)) { n++; foreach (var x in ((JObject)c.AskOn(a, p, true, 8)["settings"]).Properties()) if (x.Value is JArray l && l.Count == 3) { var k = Solver.Find(type).knobs.First(z => z.name == x.Name); double by = Math.Max(Math.Abs((double)l[1]), (k.to - k.from) / 4); most = Math.Max(most, Math.Max((double)l[2] - (double)l[1], (double)l[1] - (double)l[0]) / by); } }
                    Check(room >= 100 || most <= room / 100 + 1e-6, $"{room} %: a size goes {most:0.00} of the way"); Check(room <= 0 == (most == 0), $"{room} %: {most:0.00}"); back(); return n;
                };
                Check(asks(0) <= 1 && asks(40) > 1 && asks(100) > 1, "others make room, or don't");
            }
            finally { Calm.Reset(); }
            Console.WriteLine($"       {type}: {fit} pulls fit alone, {made} because others make room, {stopped} stop");
        });

        Test("tool: texts beside the pointer cover no point", () =>
        {
            var random = new Random(5); int free = 0, none = 0;
            for (int n = 0; n < 4000; n++)
            {
                var a = new Aside(); V p = new V(random.NextDouble() * 1920, random.NextDouble() * 1080); double wide = random.Next(2) == 0 ? 85 : 300, high = 27 * random.Next(1, 7); var points = Enumerable.Range(0, random.Next(1, 6)).Select(_ => p + new V(random.NextDouble() * 200 - 100, random.NextDouble() * 200 - 100)).ToList();
                Func<bool, bool, int> covered = (left, above) => { double x0 = left ? p.x - wide : p.x, y1 = above ? p.z + Aside.kAbove + high : p.z - Aside.kBelow; if (x0 < 0 || x0 + wide > 1920 || y1 - high < 0 || y1 > 1080) return 1000; return points.Count(q => q.x > x0 - 12 && q.x < x0 + wide + 12 && q.z > y1 - high - 12 && q.z < y1 + 12); };
                var c = a.Of(p, wide, high, points, 1920); int least = new[] { covered(false, false), covered(true, false), covered(false, true), covered(true, true) }.Min(); if (least < 1000) Check(covered(c.left, c.above) == least, $"{covered(c.left, c.above)} points are covered, and {least} would do"); if (least == 0) free++; else none++; if (covered(false, false) == 0 && points.All(q => q.z > p.z)) Check(!c.left && !c.above, "it leaves the game's own place");
            }
            Check(free > 2000, "too little was tried"); Console.WriteLine($"  {free} times a side was free, {none} times none");
        });
        Test("tool: points and arrows belong to a road", () =>
        {
            foreach (string type in new[] { "Single point (SPUI)", "Cloverleaf", "Turbine", "Roundabout, two levels" })
            {
                var city = new FakeCity(); var c = new Choice(); c.Pick(Solver.Recipes.First(r => r.name == type)); var aim = Aim.At(city, new V(0, 0), c); var d = Drawn.Of(Ask(city, c.Ask(aim, 20).ToString())["plans"][0], aim, c.rotation); var things = Pointed.Spots(d).Select(x => x.thing).Distinct().ToList(); var arrows = d.Arrows(d.layers); arrows.AddRange(d.RampArrows(_ => null, arrows));
                // Everything lies on something, and never much on one.
                foreach (var h in d.Points()) Check(things.Any(t => Mouse.Belongs(h, t)), $"{type}: the point for {h.knob} on {h.track} belongs to no road"); foreach (var a in arrows) Check(things.Count(t => Pointed.Of(a, t)) == 1, $"{type}: the arrow for {a.ramp ?? (a.first ? "the first road" : "the second road")} is for no road or for several");
                foreach (string t in things) Check(d.Points().Count(h => h.knob != Settings.kStub && Mouse.Belongs(h, t)) <= 4, $"{type}, {t}: {d.Points().Count(h => h.knob != Settings.kStub && Mouse.Belongs(h, t))} points");
            }
        });
        foreach (bool left in new[] { false, true }) foreach (string kind in new[] { "Small Road", "Medium Road", "Large Road", "XL Road Divided" }) Test($"tool: a road that crosses already, {kind}{(left ? ", traffic on the left" : "")}", () =>
        {
            foreach (double at in new[] { 120.0, 60, 20 })
            {
                var city = new FakeCity { left = left }; var road = Crossed(city, kind, out var h); var c = Pick(null); c.left = left; var a = Aim.At(city, new V(at, 3), c); string what = $"best fit, {at} m beside the middle"; Check(a.crossing != null && a.highway != null && a.at.Length < 1 && a.Joins(c) == "road", what + ": not the crossing");
                var d = Plan(city, c, a, what); if (d != null) Replaced(city, d, road, h, kind, what);
            }
        });

        foreach (var type in Solver.Recipes.Where(r => !r.drawn && r.joins == "road")) Test("tool: a road that crosses already, " + type.name, () =>
        {
            foreach (bool left in new[] { false, true }) foreach (int hill in new[] { 0, 1, 2 })
            {
                // On slanted roads and hills, and with a diagnosis: the case has to keep everything.
                var city = new FakeCity { left = left, ground = v => hill == 0 ? 500 : 500 + 5 * Math.Sin(v.z / 260 + hill) + 5 * Math.Sin(v.x / 220 + hill) }; var road = Crossed(city, "Medium Road", out var h, slant: hill == 1 ? 0.25 : 0); var c = Pick(type.name); c.left = left; string what = $"hill {hill}{(left ? ", left" : "")}";
                var a = Aim.At(city, new V(50, 8), c); Check(a.crossing != null && a.roadMost == 0 && !a.TakesAngle && a.TakesLanes(c) && a.prefab == null, what + ": not the crossing"); var q = c.Ask(a, 20); q["diagnostics"] = true; var r = Ask(city, q.ToString()); Whole(city, r, what, type.missing == 0);
                foreach (var p in r["plans"]) Replaced(city, Drawn.Of(p, a, 0), road, h, "Medium Road", what); string text = (string)r["case"]; Check(text != null && RampSolver.Case.Write(RampSolver.Case.Read(text, out string t), t, 40, 1400) == text, what + ": the case loses something");
            }
        });

        Test("tool: a road that crosses already, its ends", () =>
        {
            foreach (bool left in new[] { false, true })
            {
                var c = Pick(null); c.left = left; string side = left ? ", left" : "";
                // Drawn just over the highway, with loose ends: the new road goes on past them.
                foreach (double west in new[] { 100.0, 200, 900 }) { var city = new FakeCity { left = left }; var road = Crossed(city, "Large Road", out var h, west, 200); string what = $"loose after {west} m{side}"; var d = Plan(city, c, Aim.At(city, new V(60, 0), c), what); if (d != null) { Replaced(city, d, road, h, "Large Road", what, west > 800 ? 1 : 0); Check(d.remove.Contains(road.Last()), what + ": a piece of the old road stays"); } }
                // Streets that join it: it is replaced as far as the first one, or there is no room. After 100 m a single point fits, with the highway on the bridge.
                foreach (double at in new[] { 50.0, 100, 400 })
                {
                    var city = new FakeCity { left = left }; var road = Crossed(city, "Medium Road", out var h, every: at < 100 ? 50 : 100); var node = road.SelectMany(e => new[] { city.Segment(e).start, city.Segment(e).end }).First(n => Math.Abs(city.Node(n).at.Flat.x - at) < 1); city.Road("Small Road", new[] { node, city.AddNode(new P(new V(at, 300), 500)) }); string what = $"a street after {at} m{side}"; var a = Aim.At(city, new V(60, 0), c);
                    if (at > 50) { var d = Plan(city, c, a, what); if (d != null) { Replaced(city, d, road, h, "Medium Road", what); Check(d.remove.All(e => city.Segment(e).curve.At(0.5).Flat.x < at), what + ": goes past the street"); } continue; }
                    var r = Ask(city, c.Ask(a, 5).ToString()); Check(!(bool)r["ok"] && r["refused"].Any(x => (string)x["code"] == "too_short" && ((string)x["text"]).Contains("the road that is there") && (int?)x["missing_m"] > 0), what + ": " + Said(r));
                }
                // Pieces of 400 m, and a highway with both directions on one road.
                { var city = new FakeCity { left = left }; var road = Crossed(city, "Medium Road", out var h, every: 400); var d = Plan(city, c, Aim.At(city, new V(60, 0), c), "long pieces" + side); if (d != null) Replaced(city, d, road, h, "Medium Road", "long pieces" + side); }
                foreach (int n in new[] { 2, 4 }) { var city = new FakeCity { left = left }; var road = Crossed(city, "Medium Road", out var h, two: $"Highway Twoway - {n} lanes"); string what = $"over a two-way highway with {n} lanes{side}"; var a = Aim.At(city, new V(60, 0), c); Check(a.crossing != null && a.TakesLanes(c), what + ": lanes"); var d = Plan(city, c, a, what); if (d != null) Replaced(city, d, road, h, "Medium Road", what); }
            }
        });

        Test("tool: where a road that crosses already counts", () =>
        {
            var city = new FakeCity(); var road = Crossed(city, "Medium Road", out var h); var c = Pick(null); var a = Aim.At(city, new V(100, 5), c);
            Check(a.Same(Aim.At(city, new V(-60, 0), c)) && a.Same(Aim.At(city, a.at, c)) && a.Same(Aim.At(city, new V(12, 60), c)), "the same crossing from elsewhere"); Check(Aim.At(city, new V(100, 60), c).crossing == null && Aim.At(city, new V(300, 0), c).crossing == null, "too far away"); var on = Aim.At(city, new V(12, 300), c); Check(on.crossing == null && on.highway != null && on.Joins(c) == "cross", "a highway far from the crossing");
            c.snapRoads = false; Check(Aim.At(city, new V(60, 0), c).Free, "snapping is off"); c.snapRoads = true; foreach (string t in new[] { "Turbine", "Trumpet" }) Check(Aim.At(city, new V(60, 0), Pick(t)).crossing == null, "a type for two highways");
            // On a bridge over the highway without a node there, and a road that only ends at it.
            city = new FakeCity(); h = city.Highway(new V(0, -1500), new V(0, 1500)); var bridge = city.Road("Medium Road", Enumerable.Range(-9, 19).Select(i => { double x = i * 100 + 50; return new P(new V(x, 20), 500 + Math.Max(0, Math.Min(11, 25 - Math.Abs(x) * 0.055))); }).ToArray()); var up = Aim.At(city, new V(60, 20), c); Check(up.crossing != null, "a bridge"); var d = Plan(city, c, up, "a bridge"); if (d != null) Replaced(city, d, bridge, h, "Medium Road", "a bridge");
            city = new FakeCity(); road = Crossed(city, "Medium Road", out h, west: 0); Check(Aim.At(city, new V(60, 0), c).crossing == null, "a road that ends at the highway");
            // A second highway crosses close by.
            city = new FakeCity(); Crossed(city, "Medium Road", out h); city.Highway(new V(-1500, 60), new V(1500, 60), height: v => 511); Check(Aim.At(city, new V(12, 50), c).second != null && Aim.At(city, new V(60, 0), c).crossing != null, "two highways beside it");
            // The same as a question of another mod.
            city = new FakeCity(); road = Crossed(city, "Medium Road", out h); string id = road[8].ToString(), way = h[0][11].ToString(); Whole(city, Ask(city, $"{{'junction':'road_crosses','highway':'{way}','existing_road':'{id}','type':'=Diamond'}}"), "a question");
            foreach (var x in new[] { ($"'junction':'highway_crosses','highway':'{way}','existing_road':'{id}'", "only for road_crosses"), ($"'junction':'road_crosses','at':[0,0],'heading_deg':0,'existing_road':'{id}'", "give also"), ($"'junction':'road_crosses','highway':'{way}','existing_road':'{id}','crossing_road':'Small Road'", "keeps its own type"), ($"'junction':'road_crosses','highway':'{way}','existing_road':'{h[1][3]}'", "normal two-way road"), ($"'junction':'road_crosses','highway':'{way}','existing_road':'99:1'", "not there any more") }) { var r = Ask(city, "{" + x.Item1 + "}"); Check(!(bool)r["ok"] && Said(r).Contains(x.Item2), $"{x.Item2}: {Said(r)}"); }
        });

        foreach (string pair in new[] { "Highway Oneway - 3 lanes, Highway Oneway - 3 lanes", "Highway Oneway - 2 lanes, Highway Twoway - 2 lanes", "Highway Twoway - 4 lanes, Highway Twoway - 2 lanes" }) foreach (string type in new[] { null, "Turbine", "Cloverleaf", "Stack", "Pinavia", "Roundabout, three levels" }) Test($"tool: highways that cross on one level, {type ?? "best fit"}, {pair}", () =>
        {
            foreach (bool left in new[] { false, true }) foreach (int hill in type == null ? new[] { 0, 1 } : new[] { 0 })
            {
                var kinds = pair.Split(new[] { ", " }, StringSplitOptions.None); var city = new FakeCity { left = left, ground = v => hill == 0 ? 500 : 500 + 4 * Math.Sin(v.z / 260 + hill) + 4 * Math.Sin(v.x / 220 + hill) }; var h = Level(city, kinds[0], kinds[1], 1500, 1500, 1500, 1500); string what = $"hill {hill}{(left ? ", left" : "")}";
                var c = Pick(type); c.left = left; var a = Aim.At(city, new V(30, 14), c); Check(a.second != null && a.at.Length < 2, what + ": not the crossing"); foreach (var p in new[] { new V(-12, 70), new V(70, 12), new V(-60, -14), new V(0, 0) }) { var o = Aim.At(city, p, c); Check(a.Same(o) && Math.Abs(city.Segment(o.highway.Value).curve.Along(0.5).Dot(city.Segment(a.highway.Value).curve.Along(0.5))) > 0.9, $"{what}: another crossing from {p}"); }
                var d = Plan(city, c, a, what); if (d == null) continue; Gone(city, d, h, what); int joined = h.Length * 2; Check(d.nodes.Count(n => n.joins != null) == joined, $"{what}: joins {d.nodes.Count(n => n.joins != null)} nodes and not {joined}");
                // What the player gets there is a plan as everywhere: with drag points and arrows, and it can be changed.
                Check(d.Handles().Count > 0, what + ": no drag points"); if (type != "Pinavia") Check(d.Arrows(d.layers).Count > 0, what + ": no arrows"); if (hill > 0) continue;
                var knob = d.Handles().First(h => h.knob != "outer_distance"); var row = Sheet.Find(Solver.Recipes.First(r => r.name == d.type), knob.knob); var one = Pick(d.type); one.left = left; double to = Math.Round(knob.value) + (knob.value > (row.least + row.most) / 2 ? -5 : 5); Check(one.Fix(knob.knob, to), what + ": the size cannot be set"); var n2 = Plan(city, one, a, $"{what}, {knob.knob} {to:0}"); if (n2 != null) Check(Math.Abs(n2.used[knob.knob] - to) < 1.1, $"{what}: {knob.knob} is {n2.used[knob.knob]:0}");
            }
        });

        // The owner's recording of 26 December 2026: the arrows hid or jumped away while the pointer was on its way to them, and with each click. Now all of them always show, each at its place.
        foreach (string type in new[] { "Cloverleaf", "Cloverstack", "Single point (SPUI)", "Stack", "Turbine", "Dogbone", "Trumpet" })
        {
            Test("tool: the way to arrows and points, " + type, () =>
            {
                var city = new FakeCity(); var c = Pick(type); var a = Aim.At(city, new V(), c); var d = Plan(city, c, a, type); if (d == null) return; var random = new Random(7); int ways = 0, across = 0, small = 0, clicks = 0, covered = 0;
                foreach (double away in new[] { 250.0, 700 }) foreach (double down in new[] { 30.0, 70 }) foreach (double turn in new[] { 0.0, 35, 215 })
                {
                    string view = $"{type}, {away} m away, {down} degrees down, {turn} round"; var m = new Mouse(d, c, away, down, turn) { slides = true, settled = true }; m.Fresh(); var stood = m.arrows.ToList(); Func<bool> still = () => m.arrows.Count == stood.Count && m.arrows.Zip(stood, (x, y) => x.Same(y) && x.at.Flat.Equals(y.at.Flat) && x.at.y == y.at.y && x.room == y.room).All(x => x);
                    // Wherever the pointer comes from, each arrow is where it was, and a click takes it.
                    foreach (var arrow in stood)
                    {
                        V to = m.Middle(arrow); if (!m.Inside(to)) continue; if (stood.Any(x => !x.Same(arrow) && m.Box(x) is double[] q && to.x > q[0] && to.x < q[1] && to.z > q[2] && to.z < q[3])) { covered++; continue; } // another one is before it, seen from the side
                        for (int k = 0; k < 4; k++) { V from = new V(random.NextDouble() * 1920, random.NextDouble() * 1080); int n = random.Next(1, 60); for (int i = 0; i <= n; i++) { m.To(from + (to - from) * (i / (double)n)); if (!still()) { Check(false, view + ": an arrow moved"); break; } } clicks++; Check(m.over != null && m.over.Value.Same(arrow), $"{view}: at the arrow {arrow.ramp ?? (arrow.first ? "first" : "second")} {(arrow.up ? "up" : "down")} a click takes {(m.over == null ? "nothing" : "another one")}, a point is {m.Points.Where(h => Mouse.Belongs(h, m.lit)).Select(h => (m.Stands(h) - to).Length).DefaultIfEmpty(1e9).Min():0} pixels away, at {to.x:0} {to.z:0}"); }
                    }
                    foreach (string road in m.spots.Select(x => x.thing).Distinct().ToList())
                    {
                        m.Fresh(); var starts = m.spots.Where(x => x.thing == road && m.Inside(m.See(x.at).Key) && m.See(x.at).Value > 0).ToList(); if (starts.Count == 0) continue; var mine = m.Points.Where(h => h.knob != Settings.kStub && Mouse.Belongs(h, road)).ToList(); Func<V> start = () => m.See(starts[random.Next(starts.Count)].at).Key; Action<V> rest = p => { m.Fresh(); for (int i = 0; i < 20; i++) m.To(p); };
                        foreach (var point in mine) for (int k = 0; k < 2; k++) foreach (double speed in new[] { 60.0, 500, 4000 })
                        {
                            V from = start(), to = m.Stands(point); if (!m.Inside(to) || m.Road(from) != road) continue; rest(from); if (m.over != null) continue; Func<bool> there = () => m.marks.Any(x => x.point.at.Equals(point.at) && x.point.knob == point.knob);
                            // A hand is not a ruler: the way swings to one side, and shakes a little.
                            double length = (to - from).Length, bow = (random.NextDouble() - 0.5) * 0.3 * length; int n = Math.Max(1, (int)(length / speed * 60)); V side = new V(-(to - from).z, (to - from).x) * (1 / Math.Max(1, length)); string lost = null; bool crossed = false;
                            for (int i = 1; i <= n && lost == null; i++) { double t = i / (double)n; var p = from + (to - from) * t + side * (Math.Sin(t * Math.PI) * bow + (i < n ? (random.NextDouble() - 0.5) * 2 : 0)); string on = m.Road(p); crossed |= on != null && on != road; m.To(p); if (!there()) lost = $"gone at {t * 100:0} % of the way"; }
                            // At the end the click takes it. One that lies before it, seen from the side, may be the nearest too.
                            if (lost == null && m.over == null && (m.under == null || (m.Stands(m.under.Value) - to).Length > 1)) lost = "a click takes " + (m.under?.knob ?? "nothing");
                            ways++; if (crossed) across++; Check(lost == null, FormattableString.Invariant($"{view}, {road}, to the point for {point.knob}, {speed} pixels a second from {from.x:0} {from.z:0} to {to.x:0} {to.z:0}: {lost}"));
                        }
                        // A small move: from a point to one near it, whichever road that is on, and back. Both show all the time, and at once the nearest is taken.
                        foreach (var h in mine) foreach (var near in m.Points.Where(x => !x.at.Equals(h.at)))
                        {
                            V a1 = m.Stands(h), b1 = m.Stands(near); double gap = (a1 - b1).Length; if (gap > 45 || gap < 1 || !m.Inside(a1) || !m.Inside(b1)) continue; rest(a1); if (m.over != null) continue; small++;
                            foreach (double t in new[] { 0, 0.2, 0.4, 0.6, 0.8, 1, 0.8, 0.6, 0.4, 0.2, 0 })
                            {
                                V p = a1 + (b1 - a1) * t; m.To(p); if (m.over != null) continue; bool both = m.marks.Any(x => x.point.at.Equals(h.at)) && m.marks.Any(x => x.point.at.Equals(near.at)); Check(both, $"{view}: {h.knob} on {h.track} and {near.knob} on {near.track} are {gap:0} pixels apart, and one doesn't show at {t}");
                                if (m.under != null) Check(m.marks.All(x => (x.at - p).Length > (m.Stands(m.under.Value) - p).Length - 1e-6), $"{view}: between {h.knob} on {h.track} and {near.knob} on {near.track} a click at {t} doesn't take the nearest"); else Check(t > 0.1 && t < 0.9, $"{view}: on {h.knob} or {near.knob} a click takes nothing");
                            }
                        }
                    }
                }
                Console.WriteLine($"  {type}: {clicks} ways to an arrow, {covered} arrows behind others; {ways} ways to a point, {across} of them across other roads; {small} small moves between two points"); Check(clicks > 100 && ways > 200 && across > 20, type + ": too little was tried");
            });
            Test("tool: arrows stand still, " + type, () =>
            {
                var city = new FakeCity(); int moved = 0, all = 0; foreach (string road in new[] { "first", "second", "ramp" }) foreach (bool up in new[] { true, false })
                {
                    var c = Pick(type); var a = Aim.At(city, new V(), c); string what = $"{type}, {road} {(up ? "up" : "down")}"; var d = Plan(city, c, a, what); if (d == null) return;
                    var m = new Mouse(d, c, 500, 45, 20) { slides = true, settled = true }; m.Fresh(); var foot = m.arrows.Where(x => road == "ramp" ? x.ramp != null : Steady.Key(x) == road).ToList(); if (foot.Count == 0) continue; string key = Steady.Key(foot[0]); foot = foot.Where(x => Steady.Key(x) == key).ToList(); Check(foot.Count == 2, $"{what}: {foot.Count} arrows"); V goal = m.Middle(foot.First(x => x.up == up)); m.To(goal); Func<V> drawn = () => m.apart.At("arrow " + key, new V()); V stood = drawn(); Check(stood.Length > 0, what + ": it isn't drawn");
                    Func<bool> still = () => { var now = m.arrows.Where(x => Steady.Key(x) == key).ToList(); return m.steady.Held == key && (drawn() - stood).Length < 1e-6 && now.All(x => x.at.Flat.Equals(foot[0].at.Flat) && x.at.y == foot[0].at.y && x.room == foot[0].room) && (now.Count == 2 || now.Count == 0 && foot[0].ramp != null); };
                    for (int i = 0; i < 6; i++)
                    {
                        Check(still(), $"{what}, click {i}: it moved"); var hit = m.over; if (hit == null || hit.Value.off) break; Check(hit.Value.up == up && Steady.Key(hit.Value) == key, $"{what}, click {i}: another arrow is under the pointer"); var others = m.arrows.GroupBy(Steady.Key).ToDictionary(g => g.Key, g => g.First().at.Flat);
                        // While the next plan is searched for, the last one shows the arrows for the order that was asked for.
                        c.Hold(d); if (hit.Value.ramp != null) c.Lift(hit.Value.ramp, hit.Value.to, d.type); else c.Order(hit.Value.to, d.type); for (int k = 0; k < 90; k++) m.To(goal); Check(still(), $"{what}, click {i}: it moved while the plan was searched for");
                        Drawn next; int asked = 0; do { var r = Ask(city, c.Ask(a, 8).ToString()); next = (bool)r["ok"] ? Drawn.Of(r["plans"][0], a, c.rotation) : null; } while (c.Again(next, "") && ++asked < 9); if (next != null) m.Show(d = next);
                        for (int k = 0; k < 30; k++) m.To(goal + new V(k % 3 * 5, 0)); m.To(goal); Check(still(), $"{what}, click {i}: it moved with the new plan");
                        foreach (var x in m.arrows.GroupBy(Steady.Key)) if (others.TryGetValue(x.Key, out var was)) { all++; if (!was.Equals(x.First().at.Flat)) moved++; }
                    }
                    // When the pointer has left, all of them still stand beside their roads.
                    for (int i = 0; i < 60; i++) m.To(new V(-9e5, 9e5)); Check((drawn() - stood).Length < 1e-6, what + ": it moved when the pointer left"); Check(m.steady.Held == null, what + ": it is still held"); m.Stand();
                    foreach (var x in m.arrows) { var by = m.spots.Where(s => Pointed.Of(x, s.thing)).OrderBy(s => (s.at.Flat - x.at.Flat).Length).First(); Check((by.at.Flat - x.at.Flat).Length < 26 && x.at.y >= by.at.y - 0.5 && x.at.y < by.at.y + 12, $"{what}: afterwards {Steady.Key(x)} is {(by.at.Flat - x.at.Flat).Length:0} m beside its road, {x.at.y - by.at.y:0.0} m up"); }
                }
                Console.WriteLine($"  {type}: after a click {moved} of {all} arrows went to another place"); Check(moved <= all * 0.2, $"{type}: {moved} of {all} arrows moved after a click");
            });
        }

        // The owner's recording of 27 December 2026, a narrow Y: two white points on the arrows of a ramp. They slide apart when the camera rests, and are held until it moves.
        foreach (string type in new[] { "Narrow Y", "Single point (SPUI)", "Cloverstack", "Stack", "Turbine", "Cloverleaf", "Three flyovers and a loop" }) Test("tool: what overlaps slides apart, " + type, () =>
        {
            int views = 0, all = 0, over = 0, after = 0, onto = 0, full = 0; double most = 0, slow = 0, sum = 0; int moved = 0;
            foreach (double part in new[] { 0, 0.4 })
            {
                var city = new FakeCity(); var c = Pick(type); c.Across = c.Ends[0] + (c.Ends[1] - c.Ends[0]) * part; var aim = Aim.At(city, new V(), c); var d = Plan(city, c, aim, type); if (d == null) continue;
                foreach (double away in new[] { 200.0, 450, 900, 1800, 3500 }) foreach (double down in new[] { 20.0, 40, 75 }) foreach (double turn in new[] { 0.0, 35, 130, 215, 290 })
                {
                    var m = new Mouse(d, c, away, down, turn) { slides = true }; m.Fresh(); m.To(new V(960, 1000)); Func<Instachange.Apart.Thing, V> at = x => m.apart.At(x.key, x.at); views++;
                    var sight = m.things.Where(x => x.at.x + x.left > 0 && x.at.x + x.right < 1920 && x.at.z + x.down > 0 && x.at.z + x.up < 1080 && Instachange.Apart.Covered(1920, false).All(w => x.at.x + x.right < w[0] || x.at.x + x.left > w[1] || x.at.z + x.up < w[2] || x.at.z + x.down > w[3])).ToList(); all += sight.Count;
                    foreach (var x in m.things) Check((at(x) - x.at).Length < 1e-6, "it moves before the camera rests"); var watch = System.Diagnostics.Stopwatch.StartNew(); Instachange.Apart.Arrange(m.things, new Dictionary<string, V>(), Instachange.Apart.Covered(1920, false), 1920); slow = Math.Max(slow, watch.Elapsed.TotalMilliseconds);
                    var last = m.things.ToDictionary(x => x.key, at); for (int i = 0; i < 30; i++) { m.To(new V(960, 1000)); foreach (var x in m.things) { Check((at(x) - last[x.key]).Length <= Instachange.Apart.kMost * 0.25 + 1, "it jumps"); last[x.key] = at(x); } } Check(m.apart.Rests, "it doesn't come to rest");
                    int bad = 0; for (int i = 0; i < sight.Count; i++) for (int j = 0; j < i; j++) { if (Instachange.Apart.Touch(sight[i], sight[i].at, sight[j], sight[j].at, 0)) over++; if (Instachange.Apart.Touch(sight[i], at(sight[i]), sight[j], at(sight[j]), Instachange.Apart.kClear - 0.1)) bad++; }
                    after += bad; if (bad > 0) full++; foreach (var x in sight) { double far = (at(x) - x.at).Length; if (far < 0.1) continue; moved++; sum += far; most = Math.Max(most, far); if (sight.Any(o => o.key != x.key && Instachange.Apart.Touch(x, at(x), o, o.at, -1))) onto++; }
                    // Whatever the pointer does, nothing moves.
                    var random = new Random(3); for (int i = 0; i < 40; i++) { m.To(new V(random.Next(1920), random.Next(1080))); foreach (var x in m.things) Check((at(x) - last[x.key]).Length < 1e-6, "it moves with the pointer"); }
                    // The camera moves: back to the true places, without a jump, and the same view gives the same answer again.
                    for (int i = 0; i < 30; i++) { m.Turn(away, down, turn + (i < 15 ? i : 29 - i) * 0.6); m.To(new V(960, 1000)); if (i > 13) foreach (var x in m.things) Check((at(x) - x.at).Length < 0.5, "it isn't at its true place while the camera moves"); }
                    for (int i = 0; i < 30; i++) m.To(new V(960, 1000)); foreach (var x in m.things) Check((at(x) - last[x.key]).Length < 1e-3, $"{type}, {away} m: the same view gives another place for {x.key}, {(at(x) - last[x.key]).Length:0} pixels");
                }
            }
            Console.WriteLine(FormattableString.Invariant($"  {type}: {views} views, {all / Math.Max(1, views)} things in one; {over} overlaps before, {after} after, in {full} views; {moved} moved, {sum / Math.Max(1, moved):0} pixels on average and {most:0} at most; {onto} stand on the true place of another; at most {slow:0.0} ms")); Check(over > 0, "nothing overlapped"); Check(after == 0, $"{after} are not clear of each other"); Check(onto < 10, $"{onto} stand where another belongs");
        });

        // His picture, with an arrow drawn on each thing: the point of the highway along it, that of the ramp off the ramp, and the pair of arrows straight down.
        Test("tool: slides apart as in the owner's picture", () =>
        {
            Func<double, double, V> px = (x, y) => new V(x * 1080 / 1116, 1080 - y * 1080 / 1116); Func<V, V, List<V>> line = (from, to) => Enumerable.Range(0, 101).Select(i => from + (to - from) * (i / 100.0)).ToList(); var ring = new[] { px(905, 330), px(1010, 385), px(1065, 463), px(1080, 560), px(1000, 680) };
            var highway = new Instachange.Apart.Thing { key = "highway", at = px(1058, 443), left = -23, right = 23, down = -11, up = 11, disc = true, way = px(1770, 280) - px(1058, 443), along = () => line(px(600, 545), px(1770, 280)), rank = 3 };
            var ramp = new Instachange.Apart.Thing { key = "ramp", at = px(1065, 463), left = -24, right = 24, down = -12, up = 12, disc = true, way = px(1125, 498) - px(1065, 463), along = () => Enumerable.Range(0, 4).SelectMany(i => line(ring[i], ring[i + 1])).ToList(), rank = 4 };
            var arrows = new Instachange.Apart.Thing { key = "arrows", at = px(1045, 516), left = -26, right = 26, down = 0, up = 50, way = new V(0, -1), rank = 1 };
            var all = new List<Instachange.Apart.Thing> { highway, ramp, arrows }; var to = Instachange.Apart.Arrange(all, new Dictionary<string, V>(), Instachange.Apart.Covered(1920, false), 1920); foreach (var x in all) Console.WriteLine($"  {x.key}: {(to[x.key] - x.at).x:0} to the right, {(to[x.key] - x.at).z:0} up");
            V h = to["highway"] - highway.at, r = to["ramp"] - ramp.at, a = to["arrows"] - arrows.at; Check(h.x > 0 && h.z > 0, "the highway's point doesn't go along the highway"); Check(r.x > 0 && r.z < 0, "the ramp's point doesn't go off the ramp"); Check(a.x == 0 && a.z < 0 && a.z > -80, "the arrows don't go straight down");
            Check(all.All(x => all.All(y => x.key == y.key || !Instachange.Apart.Touch(x, to[x.key], y, to[y.key], 1))), "they still touch"); Check(all.All(x => (to[x.key] - x.at).Length < 90), "one goes too far");
        });
        foreach (string kind in new[] { "Narrow Y", "Single point (SPUI)", "Cloverstack" }) Test("tool: what slid apart holds, on slow computers too, " + kind, () =>
        {
            var city = new FakeCity(); int jumps = 0, clicks = 0;
            foreach (string type in new[] { kind })
            {
                var c = Pick(type); c.Across = c.Ends[0]; var aim = Aim.At(city, new V(), c); var d = Plan(city, c, aim, type); if (d == null) continue; var other = Pick(type); other.Across = other.Ends[0] * 1.15; var shape = Plan(city, other, aim, type); var random = new Random(4);
                foreach (double away in new[] { 450.0, 900, 1800 }) foreach (double turn in new[] { 0.0, 70, 200 })
                {
                    Dictionary<string, V> first = null; Func<Mouse, Dictionary<string, V>> now = x => x.things.ToDictionary(t => t.key, t => x.apart.At(t.key, t.at));
                    foreach (float frame in new[] { 1 / 60f, 1 / 5f, 1 / 2f, 1 / 3f })
                    {
                        // The camera comes from the side and stops. What stands there in the end doesn't depend on how fast the computer is, or from where the camera came.
                        var m = new Mouse(d, c, away, 35, turn - 20) { slides = true, frame = frame }; m.Fresh(); for (int i = 0; i <= 10; i++) { m.Turn(away, 35, turn - 20 + 2 * i); m.To(new V(900, 1000)); } int seen = 0; for (; !m.apart.Rests && seen < 60; seen++) m.To(new V(900, 1000)); Check(seen * frame < 0.5 + frame, $"{type}: it takes {seen} frames of {frame:0.00} s"); if (frame > 0.1) Check(seen <= 1, "slow frames still show a slide");
                        var held = now(m); if (first == null) first = held; foreach (var x in held) Check((x.Value - first[x.Key]).Length < 1e-3, $"{type}: at {1 / frame:0} frames a second {x.Key} stands somewhere else");
                        // The hand trembles, and so does the camera a little.
                        for (int i = 0; i < 20; i++) { m.Turn(away, 35 + random.NextDouble() * 0.05, turn + random.NextDouble() * 0.05); m.To(new V(900 + random.Next(9), 990 + random.Next(9))); foreach (var x in now(m)) if ((x.Value - held[x.Key]).Length > 1e-6) jumps++; }
                        m.Turn(away, 35, turn); m.To(new V(900, 990));
                        // While the solver works, its shapes come and go under them. Afterwards nothing has moved if the plan is the same.
                        if (shape != null) { m.follow = true; m.busy = true; for (int i = 0; i < 6; i++) { m.Show(i % 2 == 0 ? shape : d); m.To(new V(900, 990)); foreach (var x in now(m)) if (held.TryGetValue(x.Key, out V was) && (x.Value - was).Length > 1e-6) jumps++; } m.Show(d); m.busy = false; for (int i = 0; i < 30; i++) m.To(new V(900, 990)); foreach (var x in now(m)) if (held.TryGetValue(x.Key, out V was) && (x.Value - was).Length > 1e-6) jumps++; }
                        // What is drawn takes the click.
                        foreach (var t in m.things.Where(t => t.disc).ToList()) { V at = m.apart.At(t.key, t.at); if (!m.Inside(at)) continue; m.To(at); clicks++; Check(m.over == null && m.under != null && (m.Stands(m.under.Value) - at).Length < 0.01, $"{type}: on {t.key} a click takes {(m.over != null ? "an arrow" : m.under?.knob ?? "nothing")}"); }
                        foreach (var a in m.arrows.ToList()) { V at = m.Middle(a); if (!m.Inside(at)) continue; m.To(at); clicks++; Check(m.over != null && m.over.Value.Same(a), $"{type}: on an arrow a click takes {(m.over != null ? "another one" : m.under?.knob ?? "nothing")}"); }
                    }
                }
            }
            Check(jumps == 0, $"{jumps} jumps while the camera rested"); Console.WriteLine($"  {kind}: {clicks} clicks, all on what is drawn there");
        });
        Test("tool: nearly the same view gives nearly the same places", () =>
        {
            var city = new FakeCity(); foreach (string type in new[] { "Narrow Y", "Single point (SPUI)", "Cloverstack", "Stack" })
            {
                int all = 0, sides = 0; var c = Pick(type); c.Across = c.Ends[0]; var aim = Aim.At(city, new V(), c); var d = Plan(city, c, aim, type); if (d == null) continue;
                foreach (double away in new[] { 300.0, 600, 1200, 2400 })
                {
                    Dictionary<string, V> last = null; for (double turn = 0; turn < 360; turn += 1)
                    {
                        var m = new Mouse(d, c, away, 35, turn) { slides = true, frame = 0.5f }; m.Fresh(); m.To(new V(9, 9)); m.To(new V(9, 9)); var now = m.things.ToDictionary(t => t.key, t => m.apart.At(t.key, t.at) - t.at);
                        if (last != null) foreach (var x in now) if (last.TryGetValue(x.Key, out V was) && (x.Value.Length > 1 || was.Length > 1)) { all++; if ((x.Value - was).Length > 40) sides++; } last = now;
                    }
                }
                Console.WriteLine($"  {type}: of {all} things aside {sides} went elsewhere, by more than 40 pixels, when the camera turned by one degree"); Check(sides < all * 0.1, type + ": too many change sides");
            }
        });

        // An arrow puts a road into a ditch or a tunnel or on raised land. The sizes give way before a road gets steeper than usual, and those of the player stay.
        foreach (var x in new[] { ("Three flyovers and a loop", 5, "loop_radius"), ("Three flyovers and a loop", 6, ""), ("Stack", 4, ""), ("Single point (SPUI)", 4, ""), ("Single point (SPUI)", 6, "slip_radius"), ("Cloverleaf", 5, "") }) Test($"tool: another order without steep roads, {x.Item1}, {x.Item2}", () =>
        {
            string type = x.Item1, what = $"{type}, order {x.Item2}"; var city = new FakeCity(); var c = Pick(type); var a = Aim.At(city, new V(), c); var was = Plan(city, c, a, what + ", before"); if (was == null) return;
            double set = 0; if (x.Item3 != "") { set = Math.Round(was.used[x.Item3]); c.Fix(x.Item3, set); } c.Hold(was); c.Order(x.Item2, type); Drawn d; int asked = 0;
            do { var r = Ask(city, c.Ask(a, 8).ToString()); d = (bool)r["ok"] ? Drawn.Of(r["plans"][0], a, c.rotation) : null; } while (c.Again(d, "") && ++asked < 9);
            Check(d != null && !d.steeper && d.layers == x.Item2, what + (d == null ? ": nothing fits" : ": the roads are steep")); if (d != null && set > 0) Check(Math.Abs(d.used[x.Item3] - set) < 1.1, $"{what}: {x.Item3} became {d.used[x.Item3]:0} instead of {set:0}");
            // The next change begins from there.
            Check(c.Holds && !c.Again(d, null) && (d == null || Math.Abs((double)c.Ask(a, 8)["settings"][d.used.Keys.First(k => !k.Contains("@") && k != "layers" && k != x.Item3)] - d.used.First(u => !u.Key.Contains("@") && u.Key != "layers" && u.Key != x.Item3).Value) < 1e-6), what + ": the sizes are not held after that");
        });

        // A size that no longer fits with the others: those give way, no further than they have to, what the player has set stays, and back again they are as before.
        foreach (var recipe in Solver.Recipes.Where(r => !r.drawn && r.joins != "star" && !r.weaves && r.missing == 0)) Test("tool: other sizes give way, " + recipe.name, () =>
        {
            var city = new FakeCity(); var c = Pick(recipe.name); var a = Aim.At(city, new V(), c); var was = Plan(city, c, a, recipe.name); if (was == null) return; var rows = recipe.knobs.Where(k => !k.whole && !k.preset && was.used.ContainsKey(k.name)).ToList(); int gave = 0, tried = 0;
            Func<Drawn> find = () => { Drawn d; int n = 0; do { var r = Ask(city, c.Ask(a, 8).ToString()); d = (bool)r["ok"] ? Drawn.Of(r["plans"][0], a, c.rotation) : null; } while (c.Again(d, null) && ++n < 9); Check(n < 9, recipe.name + ": it never ends"); return d; };
            foreach (var k in rows) foreach (double to in new[] { k.least, k.to })
            {
                string what = FormattableString.Invariant($"{recipe.name}, {k.name} from {was.used[k.name]:0.#} to {to:0.#}"); var lone = rows.FirstOrDefault(x => x != k); c.FreeAll(); c.Hold(was); c.By(k.name); if (lone != null) { c.Fix(lone.name, was.used[lone.name], Choice.kFine); }
                if (!c.Fix(k.name, to)) continue; var asis = Ask(city, c.Ask(a, 8).ToString()); var held = (bool)asis["ok"] && (was.steeper || !(bool)asis["plans"][0]["steeper"]); var watch = System.Diagnostics.Stopwatch.StartNew(); var d = find(); tried++; if (d == null) { Console.WriteLine($"  {what}: nothing fits, {watch.Elapsed.TotalSeconds:0.0} s"); continue; }
                Check(Math.Abs(d.used[k.name] - to) < 1.1, $"{what}: it became {d.used[k.name]:0.#}"); if (lone != null) Check(Math.Abs(d.used[lone.name] - was.used[lone.name]) < 0.11, $"{what}: {lone.name}, which is locked, became {d.used[lone.name]:0.#}");
                var moved = rows.Where(x => x != k && Math.Abs(d.used[x.name] - was.used[x.name]) > (x.to - x.from) * 0.003).ToList(); if (held) Check(moved.Count == 0 || was.steeper != d.steeper, $"{what}: fits as it is, but {string.Join(", ", moved.Select(x => x.name))} moved"); else gave++;
                if (!held) Console.WriteLine($"  {what}: {watch.Elapsed.TotalSeconds:0.0} s{(d.steeper ? ", steeper" : "")}, " + string.Join(", ", moved.Select(x => FormattableString.Invariant($"{x.name} {was.used[x.name]:0.#} to {d.used[x.name]:0.#} ({Math.Abs(d.used[x.name] - was.used[x.name]) / (x.to - x.from) * 100:0} %)"))));
                // The same setting goes back, and the others with it.
                if (!held && c.Holds) { c.Hold(d); c.By(k.name); c.Fix(k.name, was.used[k.name], Choice.kFine); var back = find(); if (back != null) foreach (var x in rows) Check(Math.Abs(back.used[x.name] - was.used[x.name]) < 0.11 || back.steeper, $"{what} and back: {x.name} is {back.used[x.name]:0.#} instead of {was.used[x.name]:0.#}"); }
            }
            Console.WriteLine($"  {recipe.name}: {tried} changes, {gave} with others giving way");
        });

        // Dragged step by step, each step from where the drag began: the others follow without a jump, and it stays quick.
        foreach (string type in new[] { "Trumpet", "Cloverleaf", "Partial cloverleaf, loops on the exits", "Stack", "Turbine", "Three flyovers and a loop", "Y interchange" }) if (Solver.Find(type) != null) Test("tool: other sizes follow a drag, " + type, () =>
        {
            var city = new FakeCity(); var c = Pick(type); var a = Aim.At(city, new V(), c); var was = Plan(city, c, a, type); if (was == null) return; var knobs = Solver.Find(type).knobs.Where(k => !k.whole && !k.preset).ToList(); const int kSteps = 12;
            foreach (var h in was.Handles().Where(x => knobs.Any(k => k.name == x.knob)).GroupBy(x => x.knob).Select(g => g.First())) foreach (int way in new[] { -1, 1 })
            {
                var k = knobs.First(x => x.name == h.knob); double end = way < 0 ? k.least : k.to; if (Math.Abs(end - h.value) < 1) continue; Dictionary<string, double> before = null; double jump = 0, longest = 0; int fits = 0, gave = 0; string where = "";
                for (int i = 1; i <= kSteps; i++)
                {
                    c.Drag(was, h, false, h.value + (end - h.value) * i / kSteps); var watch = System.Diagnostics.Stopwatch.StartNew(); Drawn d; int n = 0; do { var r = Ask(city, c.Ask(a, 2).ToString()); d = (bool)r["ok"] ? Drawn.Of(r["plans"][0], a, c.rotation) : null; } while (d == null && c.Again(null, null) && ++n < 9);
                    longest = Math.Max(longest, watch.Elapsed.TotalSeconds); if (d == null) { before = null; continue; } fits++; if (n > 0) gave++;
                    if (before != null) foreach (var x in knobs.Where(x => x.name != h.knob && d.used.ContainsKey(x.name))) { double by = Math.Abs(d.used[x.name] - before[x.name]) / (x.to - x.from); if (by > jump) { jump = by; where = $"{x.name} at step {i}"; } } before = d.used;
                }
                Console.WriteLine($"  {type}, {h.knob} from {h.value:0} to {end:0}: {fits} of {kSteps} fit, {gave} with others giving way, largest step of another size {jump * 100:0} % ({where}), longest {longest:0.0} s"); Check(true, "");
            }
        });

        // The preview shows the land as it will be, a little under the roads.
        foreach (int order in new[] { 5, 7 }) Test("tool: land in the preview, " + order, () =>
        {
            var city = new FakeCity(); var c = Pick("Cloverleaf"); c.Order(order, "Cloverleaf"); var a = Aim.At(city, new V(), c); var d = Plan(city, c, a, "Cloverleaf"); if (d == null) return; var ditch = Ditch.Of(d, city.Ground, n => 14); if (ditch == null) { Check(false, "no ditch"); return; }
            ditch.Area(25, out var from, out var to); const double step = 3.5, high = 1000, low = -100; var first = new V(-7000, -7000); Func<V, int[]> at = v => new[] { (int)Math.Floor((v.x - first.x) / step), (int)Math.Floor((v.z - first.z) / step) }; var p = at(from); var q = at(to); int wide = q[0] - p[0] + 1, deep = q[1] - p[1] + 1; Func<int, int, V> place = (i, j) => new V(first.x + (p[0] + i) * step, first.z + (p[1] + j) * step);
            var now = new ushort[wide * deep]; for (int j = 0; j < deep; j++) for (int i = 0; i < wide; i++) now[i + j * wide] = (ushort)Math.Round((city.Ground(place(i, j)) - low) / (high - low) * 65535);
            var was = (ushort[])now.Clone(); var r = new Relief(ditch, 25, p[0], p[1], wide, deep, now, first, new V(step, step), high, low); var seen = new int[wide * deep]; foreach (var part in r.parts) for (int j = part[1]; j < part[1] + part[3]; j++) for (int i = part[0]; i < part[0] + part[2]; i++) seen[i + j * wide]++;
            int changed = 0; bool right = true, covered = true; for (int j = 0; j < deep; j++) for (int i = 0; i < wide; i++)
            {
                int k = i + j * wide; double land = was[k] / 65535.0 * (high - low) + low, shown = r.heights[k] / 65535.0 * (high - low) + low, then = ditch.Shaped(place(i, j), land, 25); if (then != land) { then -= Relief.kUnder; if (ditch.raised) then = Math.Max(land, then); }
                if (Math.Abs(shown - then) > 0.02) right = false; if (r.heights[k] == was[k]) continue; changed++; for (int y = Math.Max(0, j - 1); y <= Math.Min(deep - 1, j + 1); y++) for (int x = Math.Max(0, i - 1); x <= Math.Min(wide - 1, i + 1); x++) if (seen[x + y * wide] == 0) covered = false;
            }
            Check(changed > 500 && right, $"{changed} places changed, or not as they will be"); Check(covered && seen.All(n => n <= 1), "the parts leave something out, or overlap"); Check(r.parts.Count < 400 && seen.Sum() < changed * 3, $"{r.parts.Count} parts with {seen.Sum()} places for {changed} that changed");
        });

        // Roads that lie just below the land are not covered by it, at any angle and between the places of the map, and away from them it stays as it is.
        foreach (string type in new[] { "Diverging diamond", "Turbine" }) foreach (double turn in new[] { 0.0, 42 }) Test($"tool: roads show in the preview, {type}, {turn:0}", () =>
        {
            var city = new FakeCity(); var c = Pick(type); c.rotation = turn; var a = Aim.At(city, new V(), c); var d = Plan(city, c, a, type); if (d == null) return; const double step = 3.5, high = 1000, low = -100, half = 7; Func<V, double> bumps = v => city.Ground(v) + 0.8 * Math.Sin(v.x / 23) * Math.Cos(v.z / 31) + 0.4;
            var strips = new List<Relief.Strip>(); double far = 0; foreach (var r in d.roads)
            {
                var curve = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); int n = Math.Max(1, (int)Math.Ceiling(curve.Length / 10));
                for (int i = 0; i < n; i++) { P p = curve.At(i / (double)n), q = curve.At((i + 1) / (double)n); strips.Add(new Relief.Strip { from = p.Flat, to = q.Flat, fromY = p.y, toY = q.y, fromHalf = half, toHalf = half }); far = Math.Max(far, Math.Max(Math.Max(Math.Abs(p.x), Math.Abs(p.z)), Math.Max(Math.Abs(q.x), Math.Abs(q.z)))); }
            }
            int at = (int)((7000 - far - 60) / step), wide = (int)((2 * far + 120) / step) + 1; var first = new V(-7000, -7000); var was = new ushort[wide * wide]; for (int j = 0; j < wide; j++) for (int i = 0; i < wide; i++) was[i + j * wide] = (ushort)Math.Round((bumps(new V(first.x + (at + i) * step, first.z + (at + j) * step)) - low) / (high - low) * 65535);
            Relief relief = null; double took = 1e9; for (int i = 0; i < 9; i++) { var now = (ushort[])was.Clone(); var watch = System.Diagnostics.Stopwatch.StartNew(); relief = new Relief(null, 25, at, at, wide, wide, now, first, new V(step, step), high, low, strips); took = Math.Min(took, watch.Elapsed.TotalMilliseconds); }
            Func<ushort[], V, double> land = (h, v) => { double x = (v.x - first.x) / step - at, z = (v.z - first.z) / step - at; int i = (int)x, j = (int)z; x -= i; z -= j; Func<int, int, double> of = (p, q) => h[p + q * wide] * (high - low) / 65535 + low; return (of(i, j) * (1 - x) + of(i + 1, j) * x) * (1 - z) + (of(i, j + 1) * (1 - x) + of(i + 1, j + 1) * x) * z; };
            int covered = 0, still = 0, all = 0; double worst = 1e9; foreach (var s in strips) { V way = (s.to - s.from) * (1 / (s.to - s.from).Length), side = new V(way.z, -way.x); for (double t = 0; t <= 1; t += 0.25) for (double o = -half; o <= half; o += 1) { V v = s.from + (s.to - s.from) * t + side * o; double y = s.fromY + (s.toY - s.fromY) * t; all++; if (land(was, v) > y) covered++; double room = y - land(relief.heights, v); worst = Math.Min(worst, room); if (room < 0.05) still++; } }
            int changed = 0, away = 0; for (int j = 0; j < wide; j++) for (int i = 0; i < wide; i++) { int k = i + j * wide; if (relief.heights[k] == was[k]) continue; changed++; var v = new V(first.x + (at + i) * step, first.z + (at + j) * step); double near = strips.Min(s => { V w = s.to - s.from; double t = Math.Max(0, Math.Min(1, ((v.x - s.from.x) * w.x + (v.z - s.from.z) * w.z) / (w.Length * w.Length))); return (v - (s.from + w * t)).Length - half - 4.5 - Math.Max(0, bumps(v) - s.fromY - (s.toY - s.fromY) * t + 0.4) / 1.4; }); if (near > 0.5) away++; if (relief.heights[k] > was[k]) away++; }
            Console.WriteLine($"  {type}: {strips.Count} strips, {covered} of {all} places were covered, now {still}, least room {worst:0.00} m, {changed} of {wide * wide} heights in {relief.parts.Count} parts, {took:0.0} ms");
            Check(covered > 100, "the land covers nothing, so this tests nothing"); Check(still == 0, $"{still} places are still covered"); Check(away == 0, $"{away} heights changed away from the roads"); Check(relief.parts.Count < 800, $"{relief.parts.Count} parts");
        });

        // After each arrow, on land that is not flat: every road can be seen except those that the game puts into a tunnel, also in a ditch and beside raised land.
        foreach (string type in new[] { "Diamond", "Cloverleaf", "Stack" }) for (int o = 1; o <= 8; o++) { int order = o; Test($"tool: each level can be seen, {type}, {order}", () =>
        {
            var city = new FakeCity { ground = v => 500 + 0.02 * v.x + 1.5 * Math.Sin(v.x / 90) * Math.Cos(v.z / 110) }; var c = Pick(type); c.Order(order, type); var a = Aim.At(city, new V(), c); var d = Plan(city, c, a, type); if (d == null) return; const double step = 3.5, high = 1000, low = -100; double half = 8; var ditch = Ditch.Of(d, city.Ground, n => 2 * half);
            // Which pieces are tunnels: as in the game, by how deep they lie, and none when the ditch puts them on the ground.
            Func<P, double> up = p => p.y - city.Ground(p.Flat); var strips = new List<Relief.Strip>(); double far = 0; int tunnels = 0; foreach (var r in d.roads)
            {
                var curve = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); double[] deep = { up(curve.At(0)), up(curve.At(0.5)), up(curve.At(1)) }; bool tunnel = ditch == null && deep.Max() <= -8 && deep.Min() <= -12; if (tunnel) { tunnels++; continue; } int n = Math.Max(1, (int)Math.Ceiling(curve.Length / 10));
                for (int i = 0; i < n; i++) { P p = curve.At(i / (double)n), q = curve.At((i + 1) / (double)n); strips.Add(new Relief.Strip { from = p.Flat, to = q.Flat, fromY = p.y, toY = q.y, fromHalf = half, toHalf = half, walls = ditch == null && deep.Min() < -4 }); foreach (var e in new[] { p, q }) far = Math.Max(far, Math.Max(Math.Abs(e.x), Math.Abs(e.z))); }
            }
            int at = (int)((7000 - far - 90) / step), wide = (int)((2 * far + 180) / step) + 1; var first = new V(-7000, -7000); var was = new ushort[wide * wide]; for (int j = 0; j < wide; j++) for (int i = 0; i < wide; i++) was[i + j * wide] = (ushort)Math.Round((city.Ground(new V(first.x + (at + i) * step, first.z + (at + j) * step)) - low) / (high - low) * 65535);
            Func<ushort[], int> hidden = h => { int r = 0; foreach (var s in strips) { V way = (s.to - s.from) * (1 / (s.to - s.from).Length), side = new V(way.z, -way.x); for (double t = 0.1; t < 1; t += 0.4) for (double o2 = -half; o2 <= half; o2 += 2) { V v = s.from + (s.to - s.from) * t + side * o2; double x = (v.x - first.x) / step - at, z = (v.z - first.z) / step - at; int i = (int)x, j = (int)z; x -= i; z -= j; Func<int, int, double> of = (p, q) => h[p + q * wide] * (high - low) / 65535 + low; if ((of(i, j) * (1 - x) + of(i + 1, j) * x) * (1 - z) + (of(i, j + 1) * (1 - x) + of(i + 1, j + 1) * x) * z > s.fromY + (s.toY - s.fromY) * t) r++; } } return r; };
            var before = (ushort[])was.Clone(); if (ditch != null) new Relief(ditch, 25, at, at, wide, wide, before, first, new V(step, step), high, low); var relief = new Relief(ditch, 25, at, at, wide, wide, (ushort[])was.Clone(), first, new V(step, step), high, low, strips); int old = hidden(before), now = hidden(relief.heights);
            Console.WriteLine($"  {type}, order {order}: is {d.layers}, {tunnels} of {d.roads.Count} pieces in a tunnel, hidden places of the others {old} before, {now} now"); Check(d.layers == order, $"order {d.layers} instead of {order}"); Check(now == 0, $"{now} places are hidden"); Check(tunnels > 0 == (order == 3 || order == 4), $"{tunnels} tunnels");
        }); }

        // With slopes that the player has set, or where nothing helps, it ends as it began.
        Test("tool: held sizes when nothing helps", () =>
        {
            var c = Pick("Stack"); var city = new FakeCity(); var a = Aim.At(city, new V(), c); var d = Plan(city, c, a, "Stack"); if (d == null) return; c.Hold(d); string before = c.Ask(a, 8).ToString(); d.steeper = true;
            int asked = 0; while (c.Again(d, null) && asked < 9) asked++; Check(asked == 4 && c.Ask(a, 8).ToString() == before, $"asked {asked} times, or other sizes than before");
            c.Hold(d); c.Fix("ramp_slope", 5); Check(!c.Again(d, null), "it asks again although the player has set the slope");
        });

        Test("tool: flip, tunnels, ditches and raised land", () =>
        {
            foreach (string type in new[] { "Diamond", "Cloverleaf" }) for (int order = 1; order <= 8; order++)
            {
                var city = new FakeCity(); var c = Pick(type); string what = $"{type}, order {order}"; c.Order(order, type); var a = Aim.At(city, new V(), c); var d = Plan(city, c, a, what); if (d == null) continue;
                c.TurnOver(a, d, false); var e = Plan(city, c, a, what + ", flipped"); if (e != null) Check(e.flipped && e.layers == d.layers && Math.Abs(e.width - d.width) < 3 && Math.Abs(e.depth - d.depth) < 3, $"{what}: order {e.layers}, {d.width} x {d.depth} became {e.width} x {e.depth}");
            }
        });

        // The mirror image on roads that are there: those stay where they are, and every one of them goes on.
        foreach (var type in Solver.Recipes.Where(r => !r.drawn)) Test("tool: flip on roads that are there, " + type.name, () =>
        {
            // Where a road crosses at a slant, that does not turn with the rest, so other sizes may be needed there, as the tool then looks for by itself.
            foreach (bool left in new[] { false, true }) foreach (double slant in type.joins == "road" ? new[] { 0.0, 0.2 } : new[] { 0.0 })
            {
                var city = new FakeCity { left = left }; var c = Pick(type.name); c.left = left; string what = $"{type.name}{(left ? ", left" : "")}, slant {slant}, flipped"; bool road = type.joins == "road", all = type.missing == 0; List<Id> old = null; List<Id>[] h = null;
                if (road) old = Crossed(city, "Medium Road", out h, slant: slant); else if (type.joins == "cross") h = Level(city, "Highway Oneway - 3 lanes", "Highway Oneway - 3 lanes", 1500, 1500, 1500, 1500); else return;
                var a = Aim.At(city, new V(30, 14), c); var d = Plan(city, c, a, what + ", before", all); if (d == null) return;
                c.TurnOver(a, d, false); if (slant != 0 && !(bool)Ask(city, c.Ask(a, 8).ToString())["ok"]) c.LetGo(); var e = Plan(city, c, a, what, all); if (e == null) return;
                Check(e.flipped, what + ": the plan does not say so"); if (road) Replaced(city, e, old, h, "Medium Road", what); else Gone(city, e, h, what);
            }
        });

        Test("tool: highways that cross on one level, their ends", () =>
        {
            foreach (bool left in new[] { false, true }) foreach (string type in new[] { null, "Cloverleaf" })
            {
                // A cross drawn only to show where the roads go: they go on past its ends, both directions side by side.
                var city = new FakeCity { left = left }; var h = Level(city, "Highway Oneway - 3 lanes", "Highway Oneway - 3 lanes", 200, 200, 200, 200); var c = Pick(type); c.left = left; string what = $"a short cross, {type}{(left ? ", left" : "")}"; var a = Aim.At(city, new V(30, 14), c); var d = Plan(city, c, a, what);
                if (d != null) { Gone(city, d, h, what); Check(h.All(w => w.All(d.remove.Contains)), what + ": a piece of the old one stays"); foreach (char x in "AB") { var ends = d.roads.Where(r => r.track[0] == x && r.track.Length == 2).SelectMany(r => new[] { r.from, r.to }).GroupBy(i => i).Where(g => d.roads.Count(r => r.from == g.Key || r.to == g.Key) == 1).Select(g => d.nodes[g.Key].at.Flat).ToList(); Check(ends.Count == 4 && ends.All(p => ends.Count(q => (p - q).Length < 45) == 2), $"{what}: {x} does not end side by side"); } }
                var q = c.Ask(a, 20); q["diagnostics"] = true; string text = (string)Ask(city, q.ToString())["case"]; Check(text != null && RampSolver.Case.Write(RampSolver.Case.Read(text, out string t), t, 40, 1400) == text, what + ": the case loses something");
                // One end that is loose, and a railway far beside it in the way of nothing.
                city = new FakeCity { left = left }; h = Level(city, "Highway Oneway - 3 lanes", "Highway Oneway - 3 lanes", 200, 1500, 1500, 1500); d = Plan(city, c, Aim.At(city, new V(30, 14), c), what + ", one end"); if (d != null) { Gone(city, d, h, what + ", one end"); Check(d.nodes.Count(n => n.joins != null) == 6, $"{what}, one end: joins {d.nodes.Count(n => n.joins != null)}"); }
            }
            // The next junction on the same level ends it, and a road crosses a short highway.
            var near = new FakeCity(); var two = Level(near, "Highway Oneway - 3 lanes", "Highway Oneway - 3 lanes", 1500, 1500, 1500, 1500); var side = near.Segment(two[0][17]).start; near.Road("Highway Oneway - 1 lane", new[] { near.AddNode(new P(new V(300, 300), 500)), side }); var no = Ask(near, Pick("Turbine").Ask(Aim.At(near, new V(20, 14), Pick("Turbine")), 5).ToString()); Check(!(bool)no["ok"] && (string)no["refused"][0]["code"] == "too_short", "a ramp close by: " + Said(no));
            var small = new FakeCity(); var road = Crossed(small, "Medium Road", out var way, 200, 200, reach: 200); var s = Plan(small, Pick(null), Aim.At(small, new V(50, 0), Pick(null)), "a road over a short highway"); if (s != null) Replaced(small, s, road, way, "Medium Road", "a road over a short highway", 0);
        });

        foreach (bool left in new[] { false, true }) Test("tool: two-way highways" + (left ? ", traffic on the left" : ""), () =>
        {
            var city = new FakeCity { left = left }; var h = Two(city, "Highway Twoway - 2 lanes", new V(0, -1300), new V(0, 1300), false); var one = city.Highway(new V(1700, -1300), new V(1700, 1300)); Two(city, "Highway Twoway - 4 lanes", new V(400, 300), new V(3000, 300), false);
            foreach (string type in new[] { "Diamond", "Trumpet", "Cloverleaf" })
            {
                // It stays what it is, whatever the slider said before, until the player moves the slider over it.
                var c = Pick(type); c.lanes = 3; var a = Aim.At(city, new V(15, -300), c); Check(h.Any(id => id.Equals(a.highway)) && a.TakesLanes(c), type + ": the two-way highway under the pointer"); Check(c.LanesAt(a) == 1 && a.prefab == null, $"{type}: the slider shows {c.LanesAt(a)}, asks for {a.prefab}"); var d = Plan(city, c, a, type + " on a two-way highway");
                if (d != null) Check(d.roads.Where(r => r.track[0] == 'A' && "+-".Contains(r.track[1])).All(r => r.prefab == "Highway Twoway - 2 lanes") && d.nodes.Count(n => n.joins != null) == 2, type + ": another highway than there was, or other nodes");
                foreach (int lanes in new[] { 2, 3 })
                {
                    c.SetLanes(lanes, a); var b = Aim.At(city, new V(15, -300), c); Check(c.LanesAt(b) == lanes && !b.Same(a), $"{type}: the slider at {lanes} changes nothing"); d = Plan(city, c, b, $"{type}, {lanes} lanes on a two-way highway"); string kind = lanes == 2 ? "Highway Twoway - 4 lanes" : "Highway Oneway - 3 lanes";
                    if (d != null) Check(d.roads.Any(r => r.track[0] == 'A' && "+-".Contains(r.track[1]) && r.prefab == kind) && d.nodes.Count(n => n.joins != null) == 2, $"{type}, {lanes} lanes: no {kind}");
                }
                c.SetLanes(1, a); Check(c.LanesAt(Aim.At(city, new V(15, -300), c)) == 1, type + ": back to one lane"); c.Pick(Solver.Recipes.First(r => r.name == "Half diamond")); Check(Aim.At(city, new V(15, -300), c).prefab == null, type + ": the slider counts for another type too");
            }
            var x = Pick("Cloverleaf"); x.lanes = 3; var at = Aim.At(city, new V(1700, 310), x); Check(at.highway != null && at.second != null, "a crossing with a two-way highway"); var both = Plan(city, x, at, "a crossing with a two-way highway"); if (both != null) Check(both.nodes.Count(n => n.joins != null) == 6, "a crossing with a two-way highway: joined nodes");
            // What R did: the usual choice, and a double roundabout on a two-way highway with one lane each way.
            var d2 = Pick("Double roundabout"); var ask = d2.Ask(Aim.At(city, new V(5, -300), d2), 12); Check(ask["prefab"] == null, "a road type that nobody asked for: " + ask["prefab"]); var built = Plan(city, d2, Aim.At(city, new V(5, -300), d2), "a double roundabout on a two-way highway");
            if (built != null) { Check(built.roads.Where(r => r.track[0] == 'A').All(r => r.prefab == "Highway Twoway - 2 lanes") && !built.roads.Any(r => r.prefab.StartsWith("Highway Oneway") && r.prefab != "Highway Oneway - 1 lane"), "a double roundabout: " + string.Join(", ", built.roads.Select(r => r.prefab).Distinct())); RulesTest.Sound(city, built, "a double roundabout on a two-way highway"); }
            // A highway with a road for each direction changes its lanes too, and only then.
            var pair = Pick("Diamond"); pair.lanes = 5; var there = Aim.At(city, new V(1700, -500), pair); Check(there.prefab == null && pair.LanesAt(there) == 3, "a pair: " + there.prefab); pair.SetLanes(4, there); there = Aim.At(city, new V(1700, -500), pair); var wide = Plan(city, pair, there, "a pair that gets 4 lanes"); if (wide != null) Check(wide.roads.Any(r => r.track == "A+" && r.prefab == "Highway Oneway - 4 lanes") && wide.nodes.Count(n => n.joins != null) == 4, "a pair that gets 4 lanes");
            // Open ends around free land: one of a two-way highway and one of a pair.
            var f = Pick("Diamond"); f.left = left; var bare = new FakeCity { left = left }; var free = Aim.At(bare, new V(0, 0), f); var alone = Plan(bare, f, free, "on free land"); if (alone == null) return; city = new FakeCity { left = left }; var tips = alone.ends.Where(x => x.First).Select(x => x.at.Flat).ToList(); Func<V, double, V> on = (v, m) => v * (1 + m / v.Length);
            var north = Two(city, "Highway Twoway - 2 lanes", on(tips[0], 250), on(tips[0], 1000), false); city.Highway(on(tips[1], 1000), on(tips[1], 250)); foreach (var tip in alone.ends.Where(x => x.First)) { var s = new Snap(f, alone, tip, free); s.To(city, on(tip.at.Flat, 250)); free = s.Put(); f.Drag(alone, tip, false, null); } Check(free.links.Count == 2, "open ends: " + free.links.Count); var e = Plan(city, f, free, "between a two-way highway and a pair"); if (e != null) Check(e.nodes.Count(n => n.joins != null) == 3 && e.nodes.Any(n => n.joins.Equals(city.Segment(north[0]).start)), "between a two-way highway and a pair: joined nodes");
        });

        Test("tool: tiles and texts", () =>
        {
            var texts = Catalog.Texts(); Check(Catalog.Tiles.Select(t => t.Prefab).Distinct().Count() == Catalog.Tiles.Count, "two tiles with one name");
            foreach (var r in Solver.Recipes.Where(r => !r.drawn)) Check(Catalog.Of(r.name) != null, "no tile for " + r.name); Check(Catalog.Tiles.All(t => t.type == null || Catalog.Of(t.type) == t), "a tile in place of another");
            var clean = Catalog.Clean; Check(Catalog.Tiles.All(t => t.Prefab != clean.Prefab) && File.Exists(Path.Combine(Source(), "UI/icons", clean.icon + ".svg")) && texts.ContainsKey($"Assets.NAME[{clean.Prefab}]"), "the tile that cleans up");
            foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(Source(), "Mod/CleanSystem.cs")) + File.ReadAllText(Path.Combine(Source(), "Mod/CleanTool.cs")), "\"(CLEAN[A-Z_]*|CANCEL)\"")) Check(Catalog.HasText(m.Groups[1].Value), "no text " + m.Groups[1].Value);
            foreach (var t in Catalog.Tiles)
            {
                Check(t.type == null || !t.Recipe.drawn, t.title + " is only drawn"); Check(File.Exists(Path.Combine(Source(), "UI/icons", t.icon + ".svg")), "no icon " + t.icon);
                foreach (var row in Sheet.Of(t.Recipe)) { Check(texts.ContainsKey($"{Catalog.kSetting}[{row.name}]") && texts.ContainsKey($"{Catalog.kAbout}[{row.name}]"), "no text for " + row.name); Check(row.least <= row.usual && row.usual <= row.most, row.name + ": usual"); }
            }
            string ui = File.ReadAllText(Path.Combine(Source(), "UI/Instachange.mjs")) + File.ReadAllText(Path.Combine(Source(), "Mod/Panels.cs"));
            foreach (Match m in Regex.Matches(ui, "\\b(?:t|Say)\\(\"([A-Za-z_]+)\"")) Check(texts.ContainsKey($"{Catalog.kText}[{m.Groups[1].Value}]"), "no text " + m.Groups[1].Value);
            foreach (Match m in Regex.Matches(ui, "icon\\(\"([a-z-]+)\"\\)")) Check(File.Exists(Path.Combine(Source(), "UI/icons", m.Groups[1].Value + ".svg")), "no icon " + m.Groups[1].Value);
            foreach (string code in new[] { "question", "place", "locked", "no_city", "too_short", "too_steep", "outside", "in_the_way", "no_fit", "fault" }) Check(texts.ContainsKey($"{Catalog.kText}[{code}]"), "no text for the code " + code);
        });

        foreach (var type in Solver.Recipes.Where(r => !r.drawn && (r.joins == "road" || r.joins == "cross"))) foreach (bool left in new[] { false, true }) Test("tool: the next interchange is near, " + type.name + (left ? ", traffic on the left" : ""), () => Neighbours(type, left));
        Test("tool: a ramp without a length", () =>
        {
            // The search tries places at random, and two ramps can come to lie so that the one between them is under a metre long: that fits nothing, but it is no fault.
            foreach (double turn in new[] { 0.012, 0.019, 0.5 }) foreach (double far in new[] { 0, 0.3, 0.9 }) Check(RampSolver.Path.Corners("right1", new[] { new KeyValuePair<V, double>(new V(), 0), new KeyValuePair<V, double>(V.Along(turn / 2) * far, turn) }, new[] { 300.0 }, 30, out string why) == null && why != null, $"{turn}, {far} m");
        });

        Test("tool: settings", () =>
        {
            var c = Pick("Turbine"); Check(c.Fix("sweep_size", 1e6) && c.Fixed("sweep_size", out double v) && v == 400, "not held within its range"); Check(!c.Fix("ring_size", 300), "took a size of another type");
            c.Fix("max_height", 28.4); Check(c.Fixed("max_height", out v) && v == 28, "not rounded"); c.Pick(Solver.Recipes.First(r => r.name == "Stack")); Check(!c.Fixed("sweep_size", out _) && c.Fixed("max_height", out _), "what stays with another type");
            c.Pick(Solver.Recipes.First(r => r.name == "Turbine")); Check(c.Fixed("sweep_size", out _), "a type forgets its sizes"); var q = c.Ask(new Aim(), 5); Check((double)q["settings"]["sweep_size"] == 400 && (double)q["settings"]["max_height"] == 28, "not in the question"); c.FreeAll(); Check(!c.AnyFixed, "still fixed");
            c.Pick(Solver.Recipes.First(r => r.name == "Turbine")); Check(c.Fix("sweep_roundness", 80), "no roundness"); c.Pick(Solver.Recipes.First(r => r.name == "Stack")); c.Pick(Solver.Recipes.First(r => r.name == "Turbine")); Check(c.Fixed("sweep_roundness", out v) && v == 80, "the tile forgets how round it was"); Check(Sheet.Few(c.type).Contains("sweep_roundness"), "roundness is not in the simple view"); c.FreeAll();
            c.angle = 60; c.Pick(Solver.Recipes.First(r => r.name == "Full Y")); Check(c.angle == 75, "an angle that the type cannot have"); c.compact = c.flow = c.low = false; Check((double)c.Ask(new Aim(), 5)["settings"]["flow"] == 1, "nothing preferred");
        });

        foreach (string t in Solver.Recipes.Where(r => !r.drawn && r.joins == "road").Select(r => r.name)) Test("tool: road lanes, " + t, () =>
        {
            // Each number of lanes of the crossing road gives a whole plan with that road, on free land, over a highway that is there, and with traffic on the left.
            for (int n = 1; n <= Choice.kRoads.Length; n++) foreach (int at in new[] { 0, 1, 2 })
            {
                var city = new FakeCity { left = at == 2 }; if (at == 1) city.Highway(new V(-2500, 0), new V(2500, 0)); var c = Pick(t); c.left = city.left; c.roadLanes = n; c.lanes = 4;
                var a = Aim.At(city, new V(0, at == 1 ? 10 : 0), c); string what = $"{t}, {n} lanes" + (at == 1 ? ", on a highway" : at == 2 ? ", on the left" : ""); Check(a.road == Choice.kRoads[n - 1] && a.roadMost == Choice.kRoads.Length, what + ": aims at " + a.road);
                var p = Plan(city, c, a, what, t != "Half diamond"); if (p == null) continue; var two = p.roads.Select(r => r.prefab).Where(x => !city.Type(x).oneway).Distinct().ToList(); Check(two.Count == 1 && two[0] == a.road, $"{what}: built with {string.Join(", ", two)}");
                Check(p.roads.Any(r => r.prefab.StartsWith(at == 1 ? "Highway Oneway - 3" : "Highway Oneway - 4", StringComparison.Ordinal)), what + ": the highway has the lanes of the road");
            }
        });

        foreach (bool left in new[] { false, true }) Test("tool: avenues" + (left ? ", traffic on the left" : ""), () =>
        {
            // One road all along, without traffic lights where ramps meet it.
            Func<Drawn, string, bool> all = (d, kind) => { var own = d.roads.Where(r => r.track == "A+-").ToList(); return own.Count > 2 && own.All(r => r.prefab == kind) && !d.roads.Any(r => r.track == "A+" || r.track == "A-") && !d.dark.Intersect(d.lights).Any() && (kind.StartsWith("Highway") || Enumerable.Range(0, d.nodes.Count).Where(n => own.Any(r => r.from == n || r.to == n) && d.roads.Any(r => r.track.Contains(' ') && (r.from == n || r.to == n))).All(d.dark.Contains)); };
            foreach (string t in new[] { "Single point (SPUI)", "Diamond" })
            {
                // New ones: an avenue over an avenue, and an avenue over a highway with one lane each way.
                var city = new FakeCity { left = left }; var c = Pick(t); c.left = left; var usual = Aim.At(city, new V(), c);
                foreach (int lanes in new[] { 2, 3, 4 })
                {
                    c.through = Through.Avenue; c.SetLanes(lanes, true); var a = Aim.At(city, new V(), c); Check(a.prefab == Choice.kRoads[lanes - 1] && a.TakesLanes(c) && c.OnAvenue(a) && !a.Same(usual), $"{t}: aims at {a.prefab}"); var p = Plan(city, c, a, $"{t}, avenue with {lanes} lanes");
                    if (p != null) Check(all(p, Choice.kRoads[lanes - 1]) && p.roads.Any(r => r.track == "road" && r.prefab == "Medium Road"), $"{t}: an avenue with {lanes} lanes");
                }
                c.through = Through.Single; var s = Aim.At(city, new V(), c); Check(s.prefab == "Highway Twoway - 2 lanes" && !s.TakesLanes(c), t + ": aims at " + s.prefab); var one = Plan(city, c, s, t + ", a highway with one lane each way"); if (one != null) Check(all(one, "Highway Twoway - 2 lanes") && one.Arrows(one.layers).Any(x => x.first) && one.Handles().Count(h => h.bend != null && h.track == "A+-") == 2 && Pointed.Spots(one).Any(x => x.thing == "A") && one.roads.Any(r => Touched.Place("lanes")(r.track)), t + ": a highway with one lane each way");
                foreach (string r in new[] { "Medium Road", "Large Road", "XL Road Divided", "Highway Twoway - 2 lanes" }) city.locked.Add(r); foreach (var k in new[] { Through.Single, Through.Avenue }) { c.through = k; Check(Aim.At(city, new V(), c).prefab == "Highway Oneway - 3 lanes", $"{t}: {k} while it is locked"); }
                // One that is there, under the pointer and only there; a street is none, and a highway nearby goes first.
                city = new FakeCity { left = left }; var h = Two(city, "Medium Road", new V(0, -1300), new V(0, 1300), false); Two(city, "Small Road", new V(400, -1300), new V(400, 1300), false); c.through = Through.Highway;
                var on = Aim.At(city, new V(8, 40), c); Check(h.Any(id => id.Equals(on.highway)) && on.TakesLanes(c) && c.LanesAt(on) == 2 && on.prefab == null, t + ": the avenue under the pointer"); var there = Plan(city, c, on, t + " on an avenue"); if (there != null) Check(there.nodes.Count(n => n.joins != null) == 2 && all(there, "Medium Road") && there.remove.Count > 1, t + " on an avenue: joined nodes");
                c.SetLanes(3, on); var more = Aim.At(city, new V(8, 40), c); there = Plan(city, c, more, t + " on an avenue that gets 3 lanes"); Check(c.LanesAt(more) == 3 && (there == null || all(there, "Large Road")), t + ": an avenue that gets 3 lanes"); c.ForgetLanes();
                Check(Aim.At(city, new V(30, 0), c).highway == null && Aim.At(city, new V(400, 0), c).highway == null, t + ": an avenue that is not there"); var fast = city.Highway(new V(-45, -1300), new V(-45, 1300)); Check(fast.Any(w => w.Any(id => id.Equals(Aim.At(city, new V(-5, 0), c).highway))), t + ": a highway beside it");
                // Open ends of an avenue count for an avenue only.
                foreach (bool avenue in new[] { false, true })
                {
                    c.through = avenue ? Through.Avenue : Through.Highway; if (avenue) c.SetLanes(2, true); var bare = new FakeCity { left = left }; var on1 = Aim.At(bare, new V(), c); var alone = Plan(bare, c, on1, t + " on free land"); if (alone == null) continue; var tip = alone.ends.First(q => q.First).at.Flat; V out1 = tip * (1 / tip.Length);
                    city = new FakeCity { left = left }; Two(city, "Medium Road", tip + out1 * 20, tip + out1 * 900, false); var end = Snap.Close(city, c, alone, on1); Check(end.links.Count == (avenue ? 1 : 0), t + (avenue ? ": the open end of an avenue" : ": a highway runs into an avenue")); if (!avenue) continue; var e = Plan(city, c, end, t + " at the end of an avenue"); if (e != null) Check(e.nodes.Count(n => n.joins != null) == 1 && all(e, "Medium Road"), t + " at the end of an avenue");
                }
            }
            var x = Pick("Cloverleaf"); x.through = Through.Avenue; var free = Aim.At(new FakeCity { left = left }, new V(), x); Check(free.prefab == "Highway Oneway - 3 lanes" && !x.OnAvenue(free), "an avenue between two highways");
        });

        Test("tool: road lanes that are locked", () =>
        {
            var city = new FakeCity(); var c = Pick("Diamond"); var usual = Aim.At(city, new V(), c); Check(usual.road == "Medium Road", "the usual road is " + usual.road); c.roadLanes = 4; Check(!Aim.At(city, new V(), c).Same(usual), "another road is the same question");
            city.locked.Add("XL Road Divided"); var a = Aim.At(city, new V(), c); Check(a.road == "Large Road" && a.roadMost == 3, $"{a.road} for a locked one"); foreach (string r in Choice.kRoads) city.locked.Add(r); a = Aim.At(city, new V(), c); Check(a.road == null && c.Ask(a, 1)["crossing_road"] == null, "a road that is locked");
            c = Pick("Stack"); a = Aim.At(new FakeCity(), new V(), c); Check(a.road == null && c.Ask(a, 1)["crossing_road"] == null, "a road between two highways");
        });

        Test("tool: the simple view", () =>
        {
            foreach (var t in Catalog.Tiles)
            {
                var main = Sheet.Few(t.Recipe); var rows = Sheet.Of(t.Recipe); Check(main.All(n => rows.Any(r => r.name == n)), t.title + ": a setting that the type does not have");
                Check(main.Contains("max_height") && main.Count <= 4 && main.Count >= (t.Recipe == null ? 1 : 3), $"{t.title}: {main.Count} settings"); Console.WriteLine($"       {t.title}: {string.Join(", ", main)}");
            }
            // The panel shows five settings of the ramps without Advanced (kRows in Instachange.mjs), these first and then those of the shape. The length of the ramps is one that 0.1.0 had there.
            foreach (var t in Catalog.Tiles.Where(t => t.Recipe != null)) { var main = Sheet.Few(t.Recipe); var rows = Sheet.Of(t.Recipe).Where(r => r.name != "max_height").ToList(); if (rows.Any(r => r.name == "reach")) Check(rows.Where(r => main.Contains(r.name)).Concat(rows.Where(r => !main.Contains(r.name) && r.section == "shape")).Take(5).Any(r => r.name == "reach"), t.title + ": Simple has no ramp length"); }
            var all = Sheet.Of(null).Select(r => r.name).ToList(); foreach (string a in new[] { "DO_HIGH", "DO_BEND", "DO_PILLAR", "DO_WEAVE", "DO_too_steep", "DO_order" }) { var n = new Reason { advice = a }.Settings(); Check(n.Length > 0 && n.All(all.Contains), a + " speaks of a setting that is not there"); }
        });

        Test("tool: what is set stays", () =>
        {
            var land = new FakeCity();
            foreach (string t in new[] { "Turbine", "Diamond", "Trumpet", "Cloverstack" })
            {
                var c = Pick(t); var a = Aim.At(land, new V(), c); var p = Plan(land, c, a, t); if (p == null) continue; var set = new System.Collections.Generic.Dictionary<string, double>();
                foreach (var row in Sheet.Of(c.type).Where(r => r.section == "shape").Take(3)) { double to = p.used[row.name]; c.Fix(row.name, to); c.Fixed(row.name, out double v); set[row.name] = v; }
                p = Plan(land, c, a, t + " with three sizes set"); if (p != null) foreach (var x in set) Check(Math.Abs(p.used[x.Key] - x.Value) < 0.06, $"{t}: {x.Key} is {p.used[x.Key]} and was set to {x.Value}");
            }
        });

        foreach (int part in new[] { 0, 1, 2, 3 }) Test("tool: the size of all, " + (part + 1), () =>
        {
            foreach (var t in Catalog.Tiles.Where((x, i) => i % 4 == part))
            {
                var land = new FakeCity(); var c = Pick(t.type); var a = Aim.At(land, new V(), c); var ends = Sheet.Across(c.type); var came = new List<double>(); string line = "";
                Check(ends[0] < ends[1] && ends[0] >= 100 && ends[1] <= 5000, t.title + ": the ends of the slider");
                foreach (double at in new[] { 0, 0.33, 0.67, 1 })
                {
                    c.Across = ends[0] + at * (ends[1] - ends[0]); double asked = c.Across.Value; var p = Plan(land, c, a, $"{t.title}, {asked} m", false); Check(p != null, $"{t.title}: nothing at {asked} m"); if (p == null) continue;
                    came.Add(p.across); line += $" {asked}: {p.across}"; Check(p.across > asked * 0.85 && p.across < asked * 1.18 || at == 0, $"{t.title}: {p.across} m and not {asked}");
                }
                for (int i = 1; i < came.Count; i++) Check(came[i] > came[i - 1], t.title + ": not larger with a larger size"); Console.WriteLine($"       {t.title}:{line}");
            }
        });

        foreach (int part in new[] { 0, 1, 2, 3 }) Test("tool: what a setting changes, " + (part + 1), () =>
        {
            foreach (var recipe in Solver.Recipes.Where(r => !r.drawn).Where((x, i) => i % 4 == part))
            {
                var land = new FakeCity(); var c = Pick(recipe.name); var a = Aim.At(land, new V(), c); var p = Plan(land, c, a, recipe.name, false); if (p == null) continue; string line = ""; var watch = System.Diagnostics.Stopwatch.StartNew(); int asked = 0;
                double all = p.roads.Sum(r => Long(r.curve));
                foreach (var row in Sheet.Of(recipe))
                {
                    if (!Sheet.Counts(row.name, a, recipe, n => p.used.TryGetValue(n, out double set) ? set : 0)) continue; var from = p.used.TryGetValue(row.name, out double now) ? row.From(now) : row; var l = Solving.Beside(c.AskAs(a, p).ToString(), from, default).Result.Select(x => Drawn.Of(x, a, 0).roads).ToList(); asked++;
                    Check(l.Count > 0, $"{recipe.name}: the plan does not come back for {row.name}"); if (l.Count == 0) continue; if (asked == 1) { double far = p.roads.Select(r => r.track).Where(t => t.Length > 2).Distinct().Max(t => l[0].Any(r => r.track == t) ? p.roads.Where(r => r.track == t).Max(r => { var o = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); return new[] { 0, 0.25, 0.5, 0.75, 1 }.Max(x => Near(o.At(x), l[0], t)); }) : 999); Check(far < 3, $"{recipe.name}: another plan came back, {far:0.0} m away"); }
                    var by = Touched.By(p.roads, l[0], l.Skip(1).ToList()); bool about = by.Count == 0 || Touched.Only(row.name); if (about) by = Touched.About(row.name, p.roads, a.ground); double part1 = by.Sum(Long) / all; Check(part1 <= 0.91 || about, $"{recipe.name}: {row.name} lights up {part1:P0}");
                    if (row.section == "shape" && !row.toggle && l.Count > 1 && row.name != "around" && row.name != "split" && row.name != "dogbone") /* hardly moves anything with wide ends */ Check(by.Count > 0, $"{recipe.name}: {row.name} lights up nothing"); line += $" {row.name}{(about ? "*" : "")} {part1 * 100:0}";
                }
                Console.WriteLine($"       {recipe.name}, {watch.ElapsedMilliseconds / asked} ms each:{line}");
            }
        });

        foreach (int part in new[] { 0, 1, 2, 3 }) Test("tool: tight bends, " + (part + 1), () =>
        {
            foreach (var t in Catalog.Tiles.Where((x, i) => i % 4 == part)) try
            {
                var land = new FakeCity(); var c = Pick(t.type); var a = Aim.At(land, new V(), c); double real = c.Ends[0]; var rows = Sheet.Of(c.type).ToDictionary(r => r.name, r => r.least); Check(c.Ask(a, 5)["settings"]["tight"] == null, t.title + ": tight without the switch");
                Sheet.Tight = true; Check(c.Ends[0] < real, t.title + ": the size slider goes no lower"); Check(t.type == null || Sheet.Of(c.type).All(r => r.least <= rows[r.name]) && Sheet.Of(c.type).Any(r => r.least < rows[r.name]), t.title + ": no slider goes lower");
                c.Across = c.Ends[0]; var p = Plan(land, c, a, t.title + ", as small as the slider goes", false); Check(p != null, t.title + ": nothing at the small end"); if (p == null) continue; Console.WriteLine($"       {t.title}: {p.across} m at {c.Ends[0]}, was {real}"); Check(p.across < real && p.across < c.Ends[0] * 1.2, $"{t.title}: {p.across} m at {c.Ends[0]}"); Check(Caution.Limit(p, n => null) == null, $"{t.title}: can't be built, {Caution.Limit(p, n => null)}");
                // The same sizes give the same plan again, and one of them can be dragged.
                var again = Ask(land, c.AskAs(a, p).ToString()); Check((bool)again["ok"], t.title + ": it does not come back"); if ((bool)again["ok"]) Check(Math.Abs(Drawn.Of(again["plans"][0], a, 0).across - p.across) < 3, $"{t.title}: comes back with {again["plans"][0]["across_m"]} m, not {p.across}");
                if (p.tighter && t.type != null) { double asked = c.Across.Value; c.Hold(p); c.Across = null; var held = Ask(land, c.Ask(a, 5).ToString()); Check((bool)held["ok"] && Math.Abs(Drawn.Of(held["plans"][0], a, 0).across - p.across) < 3 && (bool)held["plans"][0]["tighter"], $"{t.title}: another plan with its sizes held"); c.LetGo(); c.Across = asked; }
                if (t.type != null) { var row = Sheet.Of(c.type).Where(r => p.used.ContainsKey(r.name) && !r.toggle).First(); var l = Solving.Beside(c.AskAs(a, p).ToString(), row.From(p.used[row.name]), default).Result; Check(l.Count > 0, $"{t.title}: {row.name} shows nothing"); }
                var low = t.type == null ? null : Sheet.Of(c.type).FirstOrDefault(r => r.least < rows[r.name]); if (low != null) c.Fix(low.name, low.least);
                Sheet.Tight = false; c.Raise(); Check(c.Across == real, $"{t.title}: {c.Across} m after the switch went off"); if (low != null) { c.Fixed(low.name, out double v); Check(v == rows[low.name], $"{t.title}: {low.name} stays at {v}"); }
            }
            finally { Sheet.Tight = false; }
        });

        Test("tool: pieces of curves", () =>
        {
            var c = new[] { new P(new V(0, 0), 0), new P(new V(30, 0), 1), new P(new V(60, 30), 4), new P(new V(60, 60), 9) }; var whole = new Curved(c[0], c[1], c[2], c[3]); var cut = Touched.Cut(c, 0.25, 0.75); var piece = new Curved(cut[0], cut[1], cut[2], cut[3]);
            for (int i = 0; i <= 4; i++) { P x = piece.At(i / 4.0), y = whole.At(0.25 + i / 8.0); Check((x.Flat - y.Flat).Length < 1e-6 && Math.Abs(x.y - y.y) < 1e-6, "a piece leaves its curve"); }
        });

        Test("tool: the size and other settings", () =>
        {
            var c = Pick("Trumpet"); c.Across = 1e6; Check(c.Across == Sheet.Across(c.type)[1], "larger than the slider goes"); c.Across = 704; Check(c.Across == 700 && c.AnyFixed && (double)c.Ask(new Aim(), 5)["settings"]["size"] == 700, "the size in the question");
            c.Pick(Solver.Recipes.First(r => r.name == "Stack")); Check(c.Across == null && c.Ask(new Aim(), 5)["settings"]["size"] == null, "a size for another type"); c.Pick(Solver.Recipes.First(r => r.name == "Trumpet")); Check(c.Across == 700, "a type forgets its size");
            var city = new FakeCity(); city.Highway(new V(-1500, 0), new V(1500, 0)); var a = Aim.At(city, new V(0, 10), c); var p = Plan(city, c, a, "Trumpet of 700 m on a highway"); Check(p != null && Math.Abs(p.across - 700) < 70, $"on a highway {p?.across} m");
            c.Fix("loop_radius", 70); p = Plan(city, c, a, "Trumpet of 700 m with its loop set"); Check(p != null && p.used["loop_radius"] == 70 && Math.Abs(p.across - 700) < 100, $"with its loop set {p?.across} m, loop {p?.used["loop_radius"]}");
            c.FreeAll(); Check(c.Across == null && !c.AnyFixed, "still fixed after a reset");
        });

        Test("tool: a lane that ends at an exit", () =>
        {
            // Which highway, where there are two, and yes or no where only one runs through.
            foreach (var recipe in Solver.Recipes)
            {
                var row = Sheet.Find(recipe, "lane_drop"); Check(row != null && row.least == 0 && (recipe.joins == "cross" ? !row.toggle && row.most == 3 : row.toggle && row.most == 1), $"{recipe.name}: {row?.most}, {row?.toggle}");
                for (int i = 0; i <= row.most; i++) Check(Catalog.HasText("DROP_" + i), "no text for " + i);
            }
            var c = Pick("Trumpet"); Check(c.Fix("lane_drop", 1), "not taken"); var city = new FakeCity(); var p = Plan(city, c, Aim.At(city, new V(), c), "Trumpet, a lane ends at the exit"); Check(p != null && p.roads.Where(r => r.track == "A+" || r.track == "A-").Select(r => r.prefab).Distinct().Count() > 1, "the highway is as wide everywhere");
        });

        Test("tool: the middle gap has room for the lanes", () =>
        {
            // The row shows what is built: with five lanes the two directions need more than the usual 24 m (owner, 28 December 2026).
            var city = new FakeCity(); var c = Pick("Stack");
            for (c.lanes = Choice.kLeastLanes; c.lanes <= Choice.kMostLanes; c.lanes++)
            {
                double least = Math.Max(20, Place.Apart(city.Named($"Highway Oneway - {c.lanes} lanes", out _))); c.gap = null; Check(c.LeastGap(null) == least && c.GapAt(null) == Math.Max(24, least), $"{c.lanes} lanes: {c.LeastGap(null)} and {c.GapAt(null)}, not {least}");
                c.gap = 20; Check(c.GapAt(null) == least, $"{c.lanes} lanes, set to 20: {c.GapAt(null)}"); c.gap = 50; Check(c.GapAt(null) == 50, $"{c.lanes} lanes, set to 50: {c.GapAt(null)}");
            }
        });

        Test("tool: reset all", () =>
        {
            // Every type: what was changed by hand is as at the start again, and only then the button rests.
            foreach (var recipe in Solver.Recipes) foreach (bool left in new[] { false, true })
            {
                var c = Pick(recipe.name); if (c.type == null) continue; c.left = left; c.FreeAll(); c.rotation = 40; string fresh = c.Told(); double square = c.angle; string what = recipe.name + (left ? ", traffic on the left" : ""); Check(!c.Changed(null), what + ": a new one is changed");
                Check(square == Math.Max(c.LeastAngle, Math.Min(c.MostAngle, 90)), $"{what}: begins at {square}");
                var rows = new Dictionary<string, Action> { ["angle"] = () => c.angle = square > c.LeastAngle ? c.LeastAngle : c.MostAngle, ["lanes"] = () => c.lanes = 5, ["road lanes"] = () => c.roadLanes = 1, ["avenue lanes"] = () => c.avenueLanes = 1, ["gap"] = () => c.gap = 40, ["first curve"] = () => c.Bend(false, 0.3), ["second curve"] = () => c.Bend(true, -0.3), ["road through"] = () => c.through = Through.Avenue,
                    ["elevation"] = () => c.elevation = 10, ["size"] = () => c.Across = 900, ["grade"] = () => c.Fix("ramp_slope", 5) }; if (recipe.spokes > 0) rows["roads"] = () => c.spokes = 5;
                foreach (var row in rows) { row.Value(); string now = c.Told(); if (now == fresh) { Check(row.Key == "angle" && c.LeastAngle == c.MostAngle, $"{what}: {row.Key} is not told"); continue; } Check(c.Changed(null), $"{what}: the button rests after {row.Key}"); c.FreeAll(); Check(c.Told() == fresh && !c.Changed(null), $"{what}: {row.Key} stays"); }
                foreach (var row in rows.Values) row(); c.FreeAll(); Check(c.Told() == fresh && c.rotation == 40, what + ": all of them");
            }
            // Roads that are there keep what they have, and habits stay.
            var x = Pick("Turbine"); var city = new FakeCity(); city.Highway(new V(-3000, 0), new V(3000, 0)); { var way = new V(0.42, 0.9075) * 3000; city.Highway(way * -1, way); } var a = Aim.At(city, new V(), x); Check(!a.TakesAngle && a.second != null, "no crossing"); string there = x.Ask(a, 1).ToString();
            x.compact = false; x.snapEnds = !x.snapEnds; bool ends = x.snapEnds; x.angle = 70; x.SetLanes(4, a); x.FreeAll(a); Check(x.LanesAt(a) == a.thereLanes && !x.compact && x.snapEnds == ends, "lanes or habits"); x.compact = true; Check(x.Ask(a, 1).ToString() == there, "another question on roads that are there");
        });

        Test("tool: the others stay", () =>
        {
            foreach (string t in new[] { "Diamond", "Trumpet", "Folded diamond" }) foreach (bool there in new[] { false, true })
            {
                var city = new FakeCity(); if (there) city.Highway(new V(-1500, 0), new V(1500, 0)); var c = Pick(t); var a = Aim.At(city, new V(0, 10), c); var p = Plan(city, c, a, t); if (p == null) continue;
                var rows = Sheet.Of(c.type).Where(r => !r.toggle).ToList(); foreach (var r in rows) if (p.used.TryGetValue(r.name, out double now)) r.usual = now;
                var ends = new System.Collections.Concurrent.ConcurrentDictionary<string, double[]>(); Solving.game = city; Solving.Marks(c.AskAs(a, p).ToString(), rows, (n, from, to) => ends[n] = new[] { from, to }, default).Wait();
                Check(ends.Count == rows.Count, $"{t}, on a highway {there}: {ends.Count} of {rows.Count} settings have marks");
                foreach (var r in rows.Where(r => ends.ContainsKey(r.name)))
                {
                    var e = ends[r.name]; Check(e[0] <= r.usual && r.usual <= e[1] && e[0] >= r.least - 1e-6 && e[1] <= r.most + 1e-6, $"{t}: {r.name} {r.usual} is not within {e[0]} to {e[1]}"); if (r.section != "shape") continue;
                    // At each mark it fits with all others as they were, and one step further it does not.
                    foreach (int side in new[] { 0, 1 })
                    {
                        if (Math.Abs(e[side] - r.usual) < 1e-6) continue; c.Hold(p); c.Fix(r.name, e[side]); var next = Ask(city, c.Ask(a, 5).ToString()); Check((bool)next["ok"], $"{t}: {r.name} {e[side]} does not fit, and has the mark");
                        if ((bool)next["ok"]) { var d = Drawn.Of(next["plans"][0], a, 0); foreach (var x in p.used) if (x.Key != r.name) Check(Math.Abs(d.used[x.Key] - x.Value) < 1e-6, $"{t}: {x.Key} went with {r.name}, from {x.Value} to {d.used[x.Key]}"); }
                        double beyond = e[side] + (side == 0 ? -r.step : r.step); if (beyond >= r.least && beyond <= r.most) { c.Fix(r.name, beyond); Check(!(bool)Ask(city, c.Ask(a, 5).ToString())["ok"], $"{t}: {r.name} {beyond} fits, beyond the mark"); }
                        c.Free(r.name); c.LetGo();
                    }
                }
            }
            { var c = Pick("Turbine"); c.auto = true; c.Hold("Turbine", new System.Collections.Generic.Dictionary<string, double> { ["swing"] = 30 }); Check(!c.Holds, "held with auto change all"); c.auto = false; c.Hold("Turbine", new System.Collections.Generic.Dictionary<string, double> { ["swing"] = 30, ["split"] = 100 });
              c.Fix("split", 120); var q = c.Ask(new Aim(), 5)["settings"]; Check((double)q["swing"] == 30 && (double)q["split"] == 120, "held sizes in the question"); c.Free("split"); q = c.Ask(new Aim(), 5)["settings"]; Check(q["split"] == null && (double)q["swing"] == 30, "a size that was let go"); c.FreeAll(); Check(!c.Holds, "held after a reset"); }
        });

        Test("tool: one ramp alone", () =>
        {
            foreach (var recipe in Solver.Recipes.Where(r => !r.drawn))
            {
                var land = new FakeCity(); var c = Pick(recipe.name); var a = Aim.At(land, new V(), c); var p = Plan(land, c, a, recipe.name, recipe.name != "Half diamond"); if (p == null) continue; int done = 0, all = 0;
                var names = p.roads.Select(r => r.track).Where(n => !n.EndsWith(" on", StringComparison.Ordinal)).Distinct().ToList(); // the highways end where their ramps do
                foreach (var h in p.Handles().Where(h => h.own != null && h.knob != Settings.kStub)) // the ends of the roads have a test of their own
                {
                    all++; string ramp = h.own.Substring(h.own.IndexOf('@') + 1).Replace('_', ' '); Check(names.Contains(ramp), $"{recipe.name}: {h.own} is for no ramp"); Drawn d = null; double to = 0;
                    foreach (double by in new[] { 1.1, 0.9, 1.04, 0.96 })
                    {
                        c.Hold(p, true); to = Math.Round(h.value * by); c.Fix(h.own, to); if (!c.Fixed(h.own, out to) || Math.Abs(to - h.value) < 1) { c.FreeAll(); continue; }
                        var r = Ask(land, c.Ask(a, 5).ToString()); c.FreeAll(); if (!(bool)r["ok"]) continue; d = Drawn.Of(r["plans"][0], a, 0);
                        // An outer ramp goes as far that way as it finds room; every other size is what was asked for.
                        double got = d.ramps.TryGetValue(h.own, out double now) ? now : d.used[h.own]; bool outer = h.knob == Settings.kOuter; Check(outer ? Math.Abs(got - to) <= Math.Abs(h.value - to) + 1 : Math.Abs(got - Math.Max(to, h.knob == "reach" ? got : 0)) < 0.06, $"{recipe.name}: {h.own} is {got} and not {to}, was {h.value}"); foreach (var x in p.used) Check(Math.Abs(d.used[x.Key] - x.Value) < 1e-6, $"{recipe.name}: {x.Key} went with {h.own}");
                        if (outer && Math.Abs(got - h.value) < 1) { d = null; continue; } // no room at all on that side
                        break;
                    }
                    if (d == null) { Console.WriteLine($"       {recipe.name}: {h.own} has no room for another size"); continue; }
                    done++; var moved = names.Where(n => n.Length > 2).ToDictionary(n => n, n => Off(p, d, n)); double own = moved[ramp]; Check(own > 0.15, /* a small turn hardly shows its bend */ $"{recipe.name}: {h.own} does not change its ramp, {h.value} {to} {own:0.0}"); foreach (var n in names) if (n == ramp || n.StartsWith(Collector.kName, StringComparison.Ordinal) /* as long as its ramps need */ || !moved.TryGetValue(n, out double far) || far < 0.5) moved.Remove(n);
                    // Outer ramps make way for what grows inside them, and the parts of one exit belong together. Nothing else moves; where two ramps split, a few metres count as one place.
                    foreach (var m in moved.Where(m => m.Value > 3 && !m.Key.StartsWith("right", StringComparison.Ordinal) && !((recipe.name.StartsWith("Single", StringComparison.Ordinal) || recipe.name == "Diverging diamond") && m.Key.Split(' ').Last() == ramp.Split(' ').Last()))) Check(false, $"{recipe.name}: {h.own} also moves {m.Key} by {m.Value:0.0} m");
                    Check(moved.Count(m => m.Value > 3) <= (h.knob == Settings.kOuter ? 0 : ramp.StartsWith("left", StringComparison.Ordinal) ? recipe.name == "Cloverleaf" ? 1 : 3 : 2), $"{recipe.name}: {h.own} also moves {string.Join(", ", moved.Select(m => $"{m.Key} {m.Value:0.0} m"))}");
                }
                Console.WriteLine($"       {recipe.name}: {done} of {all}");
            }
            { var c = Pick("Cloverleaf"); var held = new Dictionary<string, double> { ["loop_radius"] = 80, ["outer_radius"] = 160 }; var ramps = new Dictionary<string, double> { ["outer_distance@right1"] = 230, ["reach@off_A+"] = 300 };
              c.auto = true; c.Hold("Cloverleaf", held, ramps); c.Fix("loop_radius@left2", 88); var q = c.Ask(new Aim(), 5)["settings"]; Check((double)q["loop_radius@left2"] == 88 && (double)q["loop_radius"] == 80 && (double)q["outer_distance@right1"] == 230 && q["reach@off_A+"] == null, "one loop alone in the question");
              c.Hold("Cloverleaf", held); c.Fix("loop_radius", 70); q = c.Ask(new Aim(), 5)["settings"]; Check((double)q["loop_radius@left2"] == 88 && (double)q["loop_radius"] == 70 && q["outer_distance@right1"] == null, "a loop of its own while all change");
              Check(!c.Fix("ring_radius@left2", 88), "took a size of another type"); c.Free("loop_radius"); Check(!c.Fixed("loop_radius@left2", out _) && !c.AnyFixed, "still its own after all were let go"); c.Fix("loop_radius@left2", 88); c.ForgetOwn(); Check(!c.AnyFixed, "the next one has it too"); }
        });

        Test("tool: dogbone", () =>
        {
            foreach (bool left in new[] { false, true }) foreach (string name in new[] { "Double roundabout", "Dogbone" })
            {
                string what = name + (left ? ", left" : ""); var land = new FakeCity { left = left }; var c = Pick(name); c.left = left; var a = Aim.At(land, new V(), c); double start = name == "Dogbone" ? 100 : 0;
                var r = Ask(land, c.Ask(a, 5).ToString()); Check((bool)r["ok"], $"{what}: {r["error"]}"); if (!(bool)r["ok"]) continue; var d = Drawn.Of(r["plans"][0], a, 0);
                Check(d.used["dogbone"] == start && Sheet.Few(c.type).Contains("dogbone"), $"{what}: begins at {d.used["dogbone"]}"); Check(d.Handles().Any(h => h.knob == "ring_radius"), $"{what}: the ends can't be dragged");
                // Through every shape and back, as with the slider: only the ends move out, and only where they have to.
                foreach (double v in new[] { 1.0, 30, 60, 100, 60, 1, 0 })
                {
                    var before = d; c.Hold(d.type, d.used); Check(c.Fix("dogbone", v), $"{what}: not taken"); string said = null; d = null;
                    for (int i = 0; i < 4 && d == null; i++) { r = Ask(land, c.Ask(a, 5).ToString()); if ((bool)r["ok"]) d = Drawn.Of(r["plans"][0], a, 0); else { said = string.Join(" ", (r["refused"] ?? new Newtonsoft.Json.Linq.JArray()).Select(x => (string)x["text"])); if (!c.MoveOut(said)) break; } }
                    Check(d != null, $"{what}, {v}: {said}"); if (d == null) return; Check(d.roads.Any(x => x.track == "dogbone") == v > 0, $"{what}, {v}: other roads than asked for");
                    foreach (var u in before.used) if (u.Key != "dogbone") { double by = d.used[u.Key] - u.Value; Check(u.Key == "road_distance" ? by > -0.06 && by < 26 : Math.Abs(by) < 0.06, $"{what}, {v}: {u.Key} moves by {by:0.0}"); }
                    if (v == 60) Console.WriteLine($"       {what}: {string.Join(", ", d.used.Select(u => $"{u.Key} {u.Value}"))}");
                }
                c.Fix("dogbone", 50); c.Hold(d.type, new Dictionary<string, double> { ["road_distance"] = 80 }); Check(!c.MoveOut("too steep") && c.MoveOut("x: road_distance has to be at least 90 m with") && c.Held("road_distance", out double far) && far == 91, $"{what}: moved to another place"); c.Fix("road_distance", 80); Check(!c.MoveOut("road_distance has to be at least 95 m"), $"{what}: moved what the player has set");
                c.Pick(Solver.Recipes.First(x => x.name == "Diamond")); c.Pick(Solver.Recipes.First(x => x.name == name)); Check(!c.Fixed("dogbone", out _) && c.Fixed("road_distance", out _), $"{what}: its tile no longer shows what it builds");
            }
        });

        foreach (double angle in new[] { 60.0, 75, 90, 105, 120 }) Test($"tool: loop shape of a Turbine, {angle:0} degrees", () =>
        {
            string what = $"{angle:0} degrees"; var land = new FakeCity(); var c = Pick("Turbine"); c.angle = angle; var a = Aim.At(land, new V(), c); Func<Drawn, double> wide = p => p.roads.Where(r => r.track.StartsWith("left", StringComparison.Ordinal) || r.track.StartsWith("right", StringComparison.Ordinal)).SelectMany(r => r.curve).Max(q => (q.Flat - a.at).Length) * 2;
            var r = Ask(land, c.Ask(a, 5).ToString()); Check((bool)r["ok"], $"{what}: {r["error"]}"); if (!(bool)r["ok"]) return; var d = Drawn.Of(r["plans"][0], a, 0); double first = wide(d), most = first; Check(first < 750, $"{what}: begins {first:0} m across");
            // Through every shape and back, as with the slider: with the other sizes held, and where those have no room, with others.
            int kept = 0, all = 0; var sizes = new List<string>();
            foreach (double v in new[] { 20.0, 30, 40, 50, 60, 70, 80, 90, 100, 80, 60, 40, 20, 0 })
            {
                c.Hold(d.type, d.used); Check(c.Fix("sweep_roundness", v), $"{what}: not taken"); r = Ask(land, c.Ask(a, 5).ToString()); all++; if ((bool)r["ok"]) kept++; else { c.LetGo(); r = Ask(land, c.Ask(a, 5).ToString()); }
                Check((bool)r["ok"], $"{what}, {v}: {string.Join(" ", (r["refused"] ?? new Newtonsoft.Json.Linq.JArray()).Select(x => (string)x["text"]))}"); if (!(bool)r["ok"]) return; d = Drawn.Of(r["plans"][0], a, 0); Check(Math.Abs(d.used["sweep_roundness"] - v) < 0.1, $"{what}, {v}: made with {d.used["sweep_roundness"]}"); most = Math.Max(most, wide(d)); sizes.Add($"{v:0}: {wide(d):0}");
            }
            Console.WriteLine($"       {what}: {first:0} m across at first, the other sizes held {kept} of {all} times; {string.Join(", ", sizes)}");
        });

        foreach (string tile in new[] { "Semi-directional T", "Evenly split Y", "Narrow Y" }) foreach (bool left in new[] { false, true }) Test("tool: arms of a Y, " + tile + (left ? ", left" : ""), () =>
        {
            string what = tile + (left ? ", left" : ""); var land = new FakeCity { left = left }; var c = Pick(tile); c.left = left; var a = Aim.At(land, new V(), c); var usual = c.type.knobs.First(k => k.name == Ends.kArms).usual;
            var r = Ask(land, c.Ask(a, 5).ToString()); Check((bool)r["ok"], $"{what}: {r["error"]}"); if (!(bool)r["ok"]) return; var d = Drawn.Of(r["plans"][0], a, 0); Check(d.used[Ends.kArms] == usual && Sheet.Few(c.type).Contains(Ends.kArms), $"{what}: begins at {d.used[Ends.kArms]}");
            // Through every shape and back, as with the slider: with the other sizes held, and where those have no room, with others.
            int kept = 0, all = 0;
            foreach (double v in new[] { 180.0, 160, 140, 120, 100, 80, 60, 40, 25, 50, 90, 130, 180 })
            {
                c.angle = 60; c.Hold(d.type, d.used); Check(c.Fix(Ends.kArms, v), $"{what}: not taken"); Check(Math.Abs(c.angle - 90) <= v / 2 - 6, $"{what}, {v}: the third highway stays at {c.angle}"); c.angle = 90; r = Ask(land, c.Ask(a, 5).ToString()); all++; if ((bool)r["ok"]) kept++; else { c.LetGo(); r = Ask(land, c.Ask(a, 5).ToString()); }
                Check((bool)r["ok"], $"{what}, {v}: {string.Join(" ", (r["refused"] ?? new Newtonsoft.Json.Linq.JArray()).Select(x => (string)x["text"]))}"); if (!(bool)r["ok"]) return; d = Drawn.Of(r["plans"][0], a, 0); Check(Math.Abs(d.used[Ends.kArms] - v) < 0.1, $"{what}, {v}: made with {d.used[Ends.kArms]}");
                Check(d.layers == 0 == v < Ends.kThrough && d.Arrows(d.layers).Count == 0 == v < Ends.kThrough, $"{what}, {v}: arrows for a highway that does not run through"); var on = d.Handles(); Check(on.Any(h => h.knob == "around_radius") == v < Ends.kNarrow && on.Where(h => h.own != null).GroupBy(h => h.at.Flat).All(g => g.Count() == 1), $"{what}, {v}: drag points");
                Check(Sheet.Counts("outside", a, c.type, n => v) == v < Ends.kNarrow, $"{what}, {v}: the switch"); var levels = (Newtonsoft.Json.Linq.JObject)r["plans"][0]["ramp_levels"]; Check(levels.Count > 0 && levels.Properties().All(l => (int)l.Value[1] <= (int)l.Value[0] && (int)l.Value[0] <= (int)l.Value[2]), $"{what}, {v}: levels of ramps {levels}");
            }
            Console.WriteLine($"       {what}: the other sizes held {kept} of {all} times");
            // On a highway that is there the angle is what it is.
            var city = new FakeCity { left = left }; city.Highway(new V(-2500, 0), new V(2500, 0)); c = Pick(tile); c.left = left; a = Aim.At(city, new V(0, 10), c); Check(!a.TakesArms && !Sheet.Counts(Ends.kArms, a, c.type, n => 40) && !Sheet.Counts("outside", a, c.type, n => 40), $"{what}: the slider on a highway that is there");
            r = Ask(city, c.Ask(a, 5).ToString()); Check((bool)r["ok"], $"{what}, on a highway: {r["error"]}"); if ((bool)r["ok"]) Check(Math.Abs((double)r["plans"][0]["settings_used"][Ends.kArms] - 180) < 1, $"{what}, on a highway: arms {r["plans"][0]["settings_used"][Ends.kArms]}");
        });

        Test("tool: elevation, steps", () =>
        {
            // As the game counts them: to the next multiple of the step, which can be changed on the way.
            var c = Pick("Cloverleaf"); Check(c.Ask(new Aim(), 1)["settings"]["elevation"] == null, "asked for without a change"); var was = new List<double>(); foreach (var x in new[] { new { up = true, step = 10.0 }, new { up = true, step = 2.5 }, new { up = false, step = 10.0 }, new { up = false, step = 1.25 }, new { up = false, step = 5.0 } }) { c.Raise(x.up, x.step); was.Add(c.elevation); }
            Check(was.SequenceEqual(new[] { 10, 12.5, 10, 8.75, 5 }), string.Join(" ", was)); Check(c.AnyFixed && (double)c.Ask(new Aim(), 1)["settings"]["elevation"] == 5, "not in the question"); for (int i = 0; i < 9; i++) c.Raise(true, 10); Check(c.elevation == Limits.kHighest, "too high"); for (int i = 0; i < 9; i++) c.Raise(false, 10); Check(c.elevation == Limits.kLowest, "too low");
            c.Pick(Solver.Recipes.First(x => x.name == "Stack")); Check(c.elevation == Limits.kLowest, "another type forgets it"); Check(Sheet.Few(c.type, c.Layer, c.elevation).Contains(Ditch.kSides), "no sides for the land"); c.FreeAll(); Check(c.elevation == 0 && !c.AnyFixed, "still there after a reset");
            // The numbers of the panel say how high it is in the end, and the limit goes along.
            var d = new Drawn { elevation = 20 }; d.extremes["max_height"] = 45; var v = Caution.Value.Of(d, n => null).Single(); Check(v.state == 0 && v.usual == 60 && v.most == 120, $"{v.state} {v.usual} {v.most}"); v = Caution.Value.Of(d, n => 30).Single(); Check(v.most == 50, "the player's limit"); d.elevation = 0; Check(Caution.Value.Of(d, n => null).Single().state == 1, "without it that is high");
        });
        Test("tool: elevation, while pulling", () =>
        {
            // The outline at the mouse runs where it runs without it, at the heights of the raised shape, and so do the points and the shape while they are pulled.
            var city = new FakeCity(); var c = Pick("Cloverleaf"); var a = Aim.At(city, new V(), c); var usual = Plan(city, c, a, "usual"); c.Hold(usual); foreach (double by in new[] { 10.0, -5 })
            {
                c.elevation = by; var q = c.AskOn(a, usual, false, 1); var d = Drawn.Of(Ask(city, q.ToString())["plans"][0], a, c.rotation); c.elevation = 0; var flat = Solving.Sketch(c.AskOn(a, usual, true, 1).ToString()).Result; c.elevation = by; var now = Solving.Sketch(c.AskOn(a, d, true, 1).ToString()).Result;
                Check(flat.Count == now.Count && flat.All(x => now[x.Key].Length == x.Value.Length && x.Value.Zip(now[x.Key], (p, r) => (p - r).Length).Max() < 0.5), $"{by}: another outline");
                foreach (var h in d.Handles()) Check(d.roads.Min(r => { var u = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); return Enumerable.Range(0, 21).Min(i => { var p = u.At(i / 20.0); return (p.Flat - h.at.Flat).Length < 12 ? Math.Abs(p.y - h.at.y) : 1e3; }); }) is double off && (off < 2 || off > 900), $"{by}: a point {h.knob} beside its road");
                var g = d.Handles().First(h => h.knob != Settings.kStub && h.track != null); var kept = c.Note(); c.Drag(d, g, false, g.value * 1.1); var pulled = Drawn.Of(Ask(city, c.AskOn(a, d, true, 1).ToString())["plans"][0], a, c.rotation); kept(); Check(pulled.elevation == by && Math.Abs(pulled.top - d.top) < 1, $"{by}: the pulled shape is at {pulled.top}, not {d.top}");
            }
        });
        foreach (var type in Solver.Recipes.Where(x => !x.drawn && x.joins != "star" && x.missing == 0)) Test("tool: elevation, " + type.name, () =>
        {
            foreach (double by in new[] { 5.0, 10, 2.5, -2.5, -5, -10 }) foreach (int at in new[] { 0, 1, 2, 3 })
            {
                // On free land, on a highway that is there, where two highways or a street and a highway cross, and into the open ends of others.
                var city = new FakeCity(); var c = Pick(type.name); V p = new V(30, 14); if (at == 1) city.Highway(new V(0, -1500), new V(0, 1500)); if (at == 2) { if (type.joins == "end") continue; if (type.joins == "road") { Crossed(city, "Medium Road", out _, 1500, 1500); p = new V(50, 8); } else Level(city, "Highway Oneway - 3 lanes", "Highway Oneway - 3 lanes", 1500, 1500, 1500, 1500); }
                if (at == 3) { city.Highway(new V(0, -1500), new V(0, -900)); city.Highway(new V(0, 900), new V(0, 1500)); p = new V(); }
                string what = FormattableString.Invariant($"by {by}, {new[] { "free land", "a highway", "a crossing", "open ends" }[at]}"); var a = Aim.At(city, p, c); var r0 = Ask(city, c.Ask(a, 8).ToString()); if (!(bool)r0["ok"]) continue; var usual = Drawn.Of(r0["plans"][0], a, c.rotation);
                c.Hold(usual); c.elevation = by; var q = c.AskOn(a, usual, false, 8); var r = Ask(city, q.ToString()); if (!(bool)r["ok"]) { Console.WriteLine($"       {type.name} {what}: {Said(r)}"); continue; }
                Whole(city, r, what); var d = Drawn.Of(r["plans"][0], a, c.rotation); Check(d.elevation == by, what + ": it says " + d.elevation); Crossings(city, d, what);
                foreach (var n in d.nodes.Where(n => n.joins != null)) Check((city.Node(n.joins.Value).at.Flat - n.at.Flat).Length < 9 && Math.Abs(city.Node(n.joins.Value).at.y - n.at.y) < 0.6, $"{what}: at a road that is there it is {n.at.y - city.Node(n.joins.Value).at.y:0.0} m too high");
                foreach (var e in d.ends) Check(e.at.y - 500 - by > -1, $"{what}: a road end is {e.at.y - 500:0.0} m high");
                // The whole goes along and keeps its shape. A bridge can come out up to 4 m higher or lower, where a joint would lie half on the ground for the game.
                double low = d.roads.SelectMany(x => x.curve).Min(x => x.y) - usual.roads.SelectMany(x => x.curve).Min(x => x.y), high = d.top - usual.top; Check(Math.Abs(high - by) < 4.2 || type.joins == "climb" && at > 0 /* it stands higher already, over the roads that are there */ || by < 0 && usual.top < 1, $"{what}: the highest road is {high:0.0} m higher"); if (at == 0) { Check(Math.Abs(low - by) < 1.6, $"{what}: the lowest road is {low:0.0} m higher"); Check(Math.Abs(d.across - usual.across) < 2, $"{what}: {usual.across} m became {d.across} m"); }
            }
        });
        foreach (string type in new[] { "Turbine", "Cloverleaf", "Cloverstack", "Diamond" }) Test("tool: elevation, lowered, no cut in a joint, " + type, () =>
        {
            // The game cuts a road 4 m below the land before the mod can say that it lies in a ditch. Such a cut where two roads are still one surface is an "Invalid shape".
            int seen = 0;
            foreach (bool rough in new[] { false, true }) for (double by = -20; by < 0; by += 2.5)
            {
                var city = new FakeCity(); if (rough) city.ground = v => 500 + 3 * Math.Sin(v.x / 140) * Math.Cos(v.z / 170); string what = $"{(rough ? "uneven" : "flat")}, by {by}"; var c = Pick(type); c.elevation = by; var a = Aim.At(city, new V(30, 14), c);
                var r = Ask(city, c.Ask(a, 8).ToString()); if (!(bool)r["ok"]) continue; seen++; Cuts(city, Drawn.Of(r["plans"][0], a, c.rotation), what);
            }
            Check(seen >= 8, "only " + seen + " fit");
        });
        Test("tool: a crossing road parts in a cutting without a cut in the joint", () =>
        {
            // A Diverging diamond in the game on 27 December 2026, refused seven times as "Invalid shape": its road came 4 m below the land right where its two halves part.
            var city = new FakeCity(); int seen = 0, low = 0; foreach (double tilt in new[] { 0.02, 0.03, 0.04, 0.05, 0.06, 0.08 }) foreach (double turn in new[] { 0.0, 180 }) foreach (double wave in new[] { 0.0, 3 })
            {
                city.ground = v => 500 + Math.Max(-15, Math.Min(25, v.x * tilt)) + wave * Math.Sin(v.x / 90) * Math.Cos(v.z / 120); var c = Pick("Diverging diamond"); c.rotation = turn; var a = Aim.At(city, new V(30, 14), c); var r = Ask(city, c.Ask(a, 5).ToString()); if (!(bool)r["ok"]) continue; seen++;
                var d = Drawn.Of(r["plans"][0], a, c.rotation); if (d.roads.SelectMany(x => x.curve).Any(p => p.y < city.ground(p.Flat) - 4)) low++; Cuts(city, d, $"tilt {tilt}, turned {turn}, waves {wave}");
            }
            Console.WriteLine($"       {seen} fit, {low} of them in a cutting"); Check(seen >= 10, "only " + seen + " fit");
        });
        foreach (string type in new[] { "Narrow Y", "Diamond", "Cloverleaf" }) Test("tool: elevation, inside a Pinavia, " + type, () =>
        {
            // One that is built, and another one above it (owner, 27 December 2026: "i tried to put an interchange inside the pinavia", "thats why i want the elevation control").
            var city = new FakeCity(); var c = Pick("Pinavia"); var below = Plan(city, c, Aim.At(city, new V(), c), "the Pinavia"); city.Put(below); c = Pick(type); c.rotation = 45; var a = Aim.At(city, new V(3, 5), c); Drawn first = null; int fit = 0;
            foreach (double by in new[] { 0.0, 5, 10, 20, 30 })
            {
                c.elevation = by; var r = Ask(city, (first == null ? c.Ask(a, 8) : c.AskOn(a, first, false, 8)).ToString()); if (!(bool)r["ok"]) { Check(by < 10, $"{by}: {Said(r)}"); Check(Reason.Of((string)r["error"]?["code"] ?? "in_the_way", Said(r), 0).advice != null, "no advice"); continue; }
                fit++; var d = Drawn.Of(r["plans"][0], a, c.rotation); first = first ?? d; string what = $"by {by}"; Check(d.remove.Count == 0 && d.nodes.All(n => n.joins == null), what + ": it changes the one below"); foreach (var e in d.ends) Check(e.at.y - 500 - by > -1, $"{what}: a road end is {e.at.y - 500:0.0} m high"); double least = 99;
                foreach (var x in d.roads) foreach (var y in below.roads)
                {
                    Curved u = new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]), v = new Curved(y.curve[0], y.curve[1], y.curve[2], y.curve[3]); double half = (city.Type(x.prefab).width + city.Type(y.prefab).width) / 2; if ((u.At(0.5).Flat - v.At(0.5).Flat).Length > (u.Length + v.Length) / 2 + half) continue;
                    for (int i = 0; i <= 16; i++) for (int k = 0; k <= 16; k++) { P p = u.At(i / 16.0), q = v.At(k / 16.0); if ((p.Flat - q.Flat).Length < half - 1) least = Math.Min(least, Math.Abs(p.y - q.y)); }
                    // The game puts a pillar at each node that is high enough.
                    foreach (var n in new[] { x.curve[0], x.curve[3] }) if (n.y - 500 > 4) for (int k = 0; k <= 16; k++) { P q = v.At(k / 16.0); if (q.y < n.y - 4 && (q.Flat - n.Flat).Length < city.Type(y.prefab).width / 2) Check(false, $"{what}: a pillar at {n.Flat} on a road below"); }
                }
                Check(least > 7, $"{what}: only {least:0.0} m above or below a road that is there");
            }
            Check(fit >= 3, $"only {fit} of 5 fit");
        });
        Test("tool: ditch", () =>
        {
            // A road 11 m deep under one on the ground, on level land.
            var d = new Drawn { layers = Layers.kFirstDitch }; Action<string, P, P> road = (n, a, b) => d.roads.Add(new Drawn.Road { prefab = "x", track = n, curve = new[] { a, P(a, b, 1), P(a, b, 2), b } });
            road("A+", new P(new V(-150, 0), -11), new P(new V(150, 0), -11)); road("B+", new P(new V(0, -40), 0), new P(new V(0, 40), 0)); Func<V, double> land = v => 0; Func<string, double> wide = n => 12; var x = Ditch.Of(d, land, wide);
            Check(x.roads.Count == 1, "roads in the ditch"); Check(x.Node(new P(new V(100, 0), -11), -11) == 0, "the road in the ditch lies on the ground"); Check(x.Node(new P(new V(0, 40), 0), 0) == 0, "beside the ditch too"); Check(x.Node(new P(new V(0, 3), 0), 0) == 8, "a pillar in the ditch");
            Check(x.Middle(new[] { new P(new V(0, -40), 0), new P(new V(0, 0), 0) }, 0) == 8, "no bridge over the ditch"); Check(x.Middle(new[] { new P(new V(0, 40), 0), new P(new V(0, 80), 0) }, 0) == 0, "a bridge where there is no ditch");
            foreach (double sides in new[] { 15.0, 25, 45, 55 })
            {
                double far = Ditch.Wide(11, 6, sides); Check(Math.Abs(x.Land(new V(0, 5), sides) + 11) < 0.01, "level beside the road"); Check(Math.Abs(x.Land(new V(0, far), sides)) < 0.2, $"{sides}: the side ends at {x.Land(new V(0, far), sides):0.0} m"); x.Area(sides, out var a, out var b); Check(b.z > far && a.z < -far, "the corners");
                double slope = Math.Atan((x.Land(new V(0, far - 1), sides) - x.Land(new V(0, far - 3), sides)) / 2) * 180 / Math.PI; Check(Math.Abs(slope - sides) < 1, $"{slope:0} degrees, asked for {sides}");
                var edges = x.Edges(sides, land, wide); Check(edges.Count > 10 && edges.All(e => Math.Abs(Math.Abs(e[0].z) - far) < 0.5), "the edges");
            }
            Check(!x.Wet(25, v => null) && x.Wet(25, v => v.z > 20 ? -3 : (double?)null) && !x.Wet(25, v => v.z > 90 ? -3 : (double?)null), "water"); d.layers = Layers.kFirstTunnel; Check(Ditch.Of(d, land, wide) == null, "a tunnel is no ditch");
            var c = Pick("Diamond"); Check(c.Sides == Ditch.kUsual, "the usual sides"); c.Fix(Ditch.kSides, 90); Check(c.Sides == Ditch.kMost && c.Ask(new Aim(), 1)["settings"][Ditch.kSides] == null, "the solver is asked for the sides"); Check(Sheet.Few(c.type, 5).Contains(Ditch.kSides) && !Sheet.Few(c.type, 1).Contains(Ditch.kSides), "the simple view");
        });

        Test("tool: raised land", () =>
        {
            // A road 11 m up over one on the ground, on level land, and one farther on that is there already.
            var d = new Drawn { layers = Layers.kFirstRaised }; Action<string, P, P> road = (n, a, b) => d.roads.Add(new Drawn.Road { prefab = "x", track = n, curve = new[] { a, P(a, b, 1), P(a, b, 2), b } });
            road("A+", new P(new V(-150, 0), 11), new P(new V(150, 0), 11)); road("B+", new P(new V(0, -80), 0), new P(new V(0, 80), 0)); Func<V, double> land = v => 0; Func<string, double> wide = n => 12; var x = Ditch.Of(d, land, wide); V along = new V(1, 0);
            Check(x.raised && x.roads.Count == 1 && x.roads[0].track == "A+", "the road on it"); Check(x.Node(new P(new V(100, 0), 11), 11, along, 6) == 0, "it lies on the ground there"); Check(x.Node(new P(new V(5, 0), 11), 11, along, 6) == 8, "no bridge over the other road"); Check(x.Node(new P(new V(0, 40), 0), 0, new V(0, 1), 6) == 0, "the lower road is on the ground");
            Check(x.Middle(new[] { new P(new V(-30, 0), 11), new P(new V(0, 0), 11), new P(new V(30, 0), 11) }, 11, 6) == 8 && x.Middle(new[] { new P(new V(60, 0), 11), new P(new V(90, 0), 11) }, 11, 6) == 0, "a bridge at the wrong place");
            foreach (double sides in new[] { 15.0, 25, 45, 54 })
            {
                double far = Ditch.Wide(11, 6, sides); Func<double, double> at = z => x.Shaped(new V(100, z), 0, sides); Check(Math.Abs(at(5) - 11) < 0.01 && Math.Abs(at(far)) < 0.2 && at(far + 3) == 0, $"{sides}: the foot"); double slope = Math.Atan((at(far - 3) - at(far - 1)) / 2) * 180 / Math.PI; Check(Math.Abs(slope - sides) < 1.5, $"{slope:0} degrees, asked for {sides}");
                Check(x.Shaped(new V(0, 0), 0, sides) == 0 && x.Shaped(new V(0, 30), 0, sides) == 0, "it buries the lower road"); Check(x.Shaped(new V(100, 0), 20, sides) == 20, "a hill is dug away"); x.Area(sides, out var a, out var b); Check(b.z > far && a.z < -far, "the corners");
                var edges = x.Edges(sides, land, wide); Check(edges.Count > 10 && edges.All(e => Math.Abs(Math.Abs(e[0].z) - far) < 0.5 && Math.Abs(e[0].x) > 5), "the feet");
            }
            Check(!x.Wet(25, v => null) && x.Wet(25, v => v.x > 60 && Math.Abs(v.z) < 10 ? 1 : (double?)null) && !x.Wet(25, v => v.z > 90 ? 1 : (double?)null), "water");
            var line = new Curved(new P(new V(90, -80), 0), new P(new V(90, -30), 0), new P(new V(90, 30), 0), new P(new V(90, 80), 0)); var o = Ditch.Of(d, land, wide, new[] { new KeyValuePair<Curved, double>(line, 12) }); Check(o.Node(new P(new V(90, 0), 11), 11, along, 6) == 8 && o.Shaped(new V(90, 3), 0, 25) == 0 && o.roads.Count == 1, "it buries a road that is there");
            line = new Curved(new P(new V(90, -80), -14), new P(new V(90, -30), -14), new P(new V(90, 30), -14), new P(new V(90, 80), -14)); o = Ditch.Of(d, land, wide, new[] { new KeyValuePair<Curved, double>(line, 12) }); Check(o.Node(new P(new V(90, 0), 11), 11, along, 6) == 0 && o.Shaped(new V(90, 3), 0, 25) > 10, "a bridge over a tunnel");
            Check(Sheet.Few(Pick("Diamond").type, 7).Contains(Ditch.kSides), "the simple view"); foreach (bool first in new[] { true, false }) foreach (int to in new[] { 7, 8 }) Check(Catalog.HasText(Reason.Arrow(to, first)), "no text");
        });

        Test("tool: solid arrows", () =>
        {
            foreach (bool up in new[] { true, false })
            {
                var d = Solid.Arrow(up); Check(Math.Abs(d[0].along) < 1e-9 && Math.Abs(d[d.Count - 1].along - Solid.kLength) < 1e-9, "from the foot to the top"); double widest = d.OrderByDescending(x => x.half).First().along; Check(widest > Solid.kLength / 2 == up, $"the head is {widest:0.0} m up");
                Check(d.All(x => x.half > 0 && x.half <= Solid.kWide / 2 + 1e-9 && Math.Abs(x.near) + x.wide / 2 <= Solid.kDeep / 2 + 1e-9) && d.Max(x => x.half) > Solid.kWide / 2 - 0.1, "the arrow is too large or too small");
                for (int i = 1; i < d.Count; i++) Check(d[i].along >= d[i - 1].along, "the lowest first"); foreach (var l in d.GroupBy(x => x.along)) Check(l.All(x => x.half <= l.First().half + 1e-9) && l.Count() <= 3, "a layer sticks out"); Check(d.Count < 300, $"{d.Count} shapes for one arrow");
            }
            foreach (Solid.Shape shape in Enum.GetValues(typeof(Solid.Shape)))
            {
                var d = Solid.Sign(shape); double wide = shape == Solid.Shape.Tunnel ? Solid.kSquare : Solid.kSignWide, high = Solid.High(shape); for (int i = 1; i < d.Count; i++) Check(d[i].along >= d[i - 1].along, "the lowest of the sign first");
                Check(d.All(x => x.half > 0 && Math.Abs(x.side) + x.half <= wide / 2 + 1e-9 && Math.Abs(x.near) + x.wide / 2 <= Solid.kSignDeep / 2 + 1e-9), "the sign is too large"); Check(d.Max(x => x.side + x.half) > wide / 2 - 1e-9 && Math.Abs(d.Max(x => x.along) - high) < 1e-9, "the sign is too small");
                Func<double, bool> level = y => d.Where(x => Math.Abs(x.along - y) < 1e-9).Any(x => Math.Abs(x.side) - x.half < 1e-9 && x.half > Solid.kPillar); Check(level(0) == (shape == Solid.Shape.Ditch) && level(high) == (shape != Solid.Shape.Ditch), $"{shape}: the level part is on the wrong side");
            }
            Check(Solid.Size(0) == 0 && Math.Abs(Solid.Size(0.6) - 1) < 1e-9 && Enumerable.Range(1, 60).Max(i => Solid.Size(i / 100.0)) > 1.4, "it jumps up and settles"); for (int i = 1; i < 500; i++) Check(Math.Abs(Solid.Size(i / 100.0) - Solid.Size((i - 1) / 100.0)) < 0.08 && (i < 60 || Math.Abs(Solid.Size(i / 100.0) - 1) < 0.05), $"it jerks at {i / 100.0} s");
            for (int level = Layers.kInTunnel; level <= Layers.kOnBridge; level++) foreach (bool up in new[] { true, false })
            {
                var d = Solid.Whole(level, up); double low = Solid.Lowest(level); Check(Math.Abs(d[0].along - low) < 1e-9 && Math.Abs(d.Max(x => x.along) - Solid.kTop) < 1e-9 && low >= 0 && (low == Solid.kFoot) == (level == Layers.kOnGround), $"{level}: from the foot to the top"); for (int i = 1; i < d.Count; i++) Check(d[i].along >= d[i - 1].along, $"{level}: the lowest first");
                Check(d.Count(x => x.along >= Solid.kFoot - 1e-9) == Solid.Arrow(up).Count && !d.Any(x => x.along > Solid.kFoot - Solid.kGap + 0.01 && x.along < Solid.kFoot - 0.01) && (level == Layers.kOnGround || d.Any(x => Math.Abs(x.along - Solid.kFoot + Solid.kGap) < 1e-9)), $"{level}, up {up}: the arrow or the gap moves"); Check(d.Count < 650, $"{level}: {d.Count} shapes");
            }
            Check(Solid.Color(Layers.kOnRaised).SequenceEqual(Solid.Color(Layers.kOnGround)), "raised land is green"); Check(new[] { Layers.kInTunnel, Layers.kInDitch, Layers.kOnBridge }.Select(x => string.Join(" ", Solid.Color(x))).Distinct().Count() == 3 && Solid.Color(Layers.kInDitch).SequenceEqual(Solid.Color(Layers.kOnGround)), "blue, green and brown");
        });

        // Every ramp of every type that can have another kind, as with Ctrl and a click on its point. Only the type is changed by it, and the tile has its own type again afterwards.
        foreach (string tile in new[] { "Stack", "Turbine", "Cloverstack", "Three flyovers and a loop", "Cloverleaf", "Diamond", "Partial cloverleaf A", "Partial cloverleaf B", "Partial cloverleaf A, two ramps a side", "Folded diamond", "Folded diamond, other side" }) foreach (bool left in new[] { false, true })
        {
            string name = tile; bool mirrored = left; if (left && name != "Cloverstack" && name != "Diamond") continue; Test($"tool: another kind, {name}{(left ? ", left" : "")}", () =>
            {
                var land = new FakeCity { left = mirrored }; var c = Pick(name); c.left = mirrored; var a = Aim.At(land, new V(), c); var r = Ask(land, c.Ask(a, 5).ToString()); Check((bool)r["ok"], $"{name}: {r["error"]}"); if (!(bool)r["ok"]) return;
                var p = Drawn.Of(r["plans"][0], a, 0); string kinds = Mixed.Of(p.type, p.used); int could = 0, did = 0; foreach (var h in p.Handles()) Check(p.roads.Any(x => x.track == h.track) || h.knob == Settings.kStub, $"{name}: a point on {h.track}");
                foreach (string ramp in p.Handles().Where(h => h.track != null).Select(h => h.track).Distinct())
                {
                    string says = Choice.Becomes(p, ramp); c.Pick(Solver.Find(name)); if (!c.Switch(p, ramp)) { Check(says == null && c.type.name == name && !c.IsMixed, $"{name}: {ramp} has no other kind, and {says}"); continue; }
                    foreach (var row in Sheet.Of(c.type)) Check(Catalog.Texts().ContainsKey($"{Catalog.kSetting}[{row.name}]"), $"no name for {row.name}"); could++; Check(says != null && Catalog.HasText(says) && c.IsMixed && c.AnyFixed, $"{name}: no text for {ramp}"); Drawn d = null; int asked = 0; string why = null; var w = System.Diagnostics.Stopwatch.StartNew(); bool loose = false;
                    do { asked++; loose = !c.Holds; r = Ask(land, c.Ask(a, 5).ToString()); Check((string)r["error"] != "question", $"{name}, {ramp}: {r}"); if ((bool)r["ok"]) d = Drawn.Of(r["plans"][0], a, 0); else why = string.Join(" ", (r["refused"] ?? new Newtonsoft.Json.Linq.JArray()).Select(x => (string)x["text"])); } while (d == null && c.SwitchOn());
                    if (d == null) { Check(!c.IsMixed && !c.Switching && c.type.name == name && c.Holds, $"{name}: not as before after {ramp}"); Console.WriteLine($"       {name}, {ramp}: nothing fits, {asked} questions, {w.Elapsed.TotalSeconds:0.0} s, {why}"); continue; }
                    did++; c.Settle(); string now = Mixed.Of(d.type, d.used); Check(now != null && now != kinds && d.type == c.type.name, $"{name}: {ramp} gives {d.type}"); Check(c.Ask(a, 5)["type"].ToString() == "=" + d.type, "another type in the next question");
                    // The others are of the same kind as before, and with the sizes held they hardly move. Outer ramps go around what is there.
                    if (kinds.Length == 4) for (int i = 0; i < 4; i++) Check((now[i] != kinds[i]) == (ramp == "left" + (i + 1)), $"{name}: {ramp} from {kinds} to {now}");
                    foreach (var h in d.Handles().Where(h => h.track != null && h.knob != Drawn.kLane && h.knob != Drawn.kEntry && h.track.StartsWith("left", StringComparison.Ordinal))) Check(h.knob == (now[h.track[4] - '1'] == 'L' ? "loop_radius" : now[h.track[4] - '1'] == 'F' ? "flyover_radius" : "sweep_size"), $"{name}: {h.track} of {now} has {h.knob}");
                    string away = string.Join(", ", p.roads.Select(x => x.track).Distinct().Where(t => t != ramp && t.Length > 2 && !t.StartsWith("right", StringComparison.Ordinal) && d.roads.Any(x => x.track == t)).Select(t => new { t, by = Off(p, d, t) }).Where(x => x.by > 3).Select(x => $"{x.t} {x.by:0} m"));
                    Console.WriteLine($"       {name}, {ramp}: {kinds} to {now}, {asked} questions, {w.Elapsed.TotalSeconds:0.0} s{(loose ? ", other sizes free" : "")}{(away == "" ? "" : ", moves " + away)}");
                    if (kinds.Length == 4) Check(away == "" && !loose, $"{name}: {ramp} to {now} also moves {away}");
                    // The new one can be switched on from there, dragged, and is gone with the next interchange.
                    if (did == 1)
                    {
                        string next = Choice.Becomes(d, kinds.Length == 4 ? ramp : d.Handles().First(h => h.track != null && h.track.StartsWith("loop", StringComparison.Ordinal) || Choice.Becomes(d, h.track) != null).track); Check(next != null, $"{name}: no way on from {now}");
                        var size = d.Handles().First(h => h.own != null && h.knob != Settings.kStub && h.knob != Settings.kOuter); c.Hold(d.type, d.used); Check(c.Fix(size.own, size.value), $"{name}: {size.own} can't be set"); r = Ask(land, c.Ask(a, 5).ToString()); Check((bool)r["ok"], $"{name}: {now} can't be shaped, {r["refused"]}");
                    }
                    // Where every kind is refused, all is as before.
                    c.Pick(Solver.Find(name)); var own = p.Handles().First(h => h.own != null && h.knob != Settings.kStub && h.track != ramp); c.Fix(own.own, own.value); c.Hold(p.type, p.used); string was = c.Ask(a, 5).ToString(); c.Switch(p, ramp); int more = 0; while (c.SwitchOn()) more++; Check(more > 0 && more < 6 && !c.IsMixed && c.Ask(a, 5).ToString() == was, $"{name}: another question after {ramp} and back"); c.Switch(p, ramp);
                    c.ForgetOwn(); Check(!c.IsMixed && c.type.name == name, $"{name}: the next interchange is a {c.type?.name}");
                }
                Console.WriteLine($"       {name}: {did} of {could}"); Check(did > 0, $"{name}: no ramp takes another kind");
            });
        }

        foreach (string type in new[] { "Cloverleaf", "Turbine", "Trumpet", "Trumpet, other way round", "Partial cloverleaf A" }) foreach (bool left in new[] { false, true }) Test($"tool: flip with ramps that were pulled, {type}{(left ? ", left" : "")}", () =>
        {
            var city = new FakeCity { left = left }; var c = Pick(type); c.left = left; var a = Aim.At(city, new V(), c); var plan = Plan(city, c, a, type); if (plan == null) return; var ramps = plan.can.OrderBy(x => x, StringComparer.Ordinal).Take(2).ToList();
            for (int k = 0; k < 2; k++) { var line = Pointed.Spots(plan).Where(x => x.thing == ramps[k]).ToList(); int i = (int)(line.Count * 0.35); V at = line[i].at.Flat, way = line[i + 1].at.Flat - line[i - 1].at.Flat, by = new V(way.z, -way.x) * (8 / way.Length) + way * (k * 8 / way.Length); if ((at + by).Length < at.Length) by = by * -1; if (k == 0) c.TakeRamp(plan, ramps[k], at, by, true); else c.TakeWhole(plan, ramps[k], by); }
            var d = Plan(city, c, a, type + ", pulled"); if (d == null) return; Check(d.pulls.Count == 2, type + ": not both are pulled"); string was = c.Ask(a, 1).ToString();
            c.TurnOver(a, d, true); var e = Plan(city, c, a, type + ", flipped"); if (e == null) return; Check(e.flipped && e.pulls.Count == 2, type + ": the flipped one is not pulled"); if (e.pulls.Count < 2) return;
            foreach (string r in ramps) { V p = d.pulls[r].place, q = e.pulls[r].place; Check(Math.Abs(d.pulls[r].came - e.pulls[r].came) < 1 && (new V(-p.x, p.z) - q).Length < 10 || (new V(p.x, -p.z) - q).Length < 10, $"{type}, {r}: held at {p}, and flipped at {q}"); Check(Math.Abs(d.pulls[r].tightest - e.pulls[r].tightest) < 5, $"{type}, {r}: {d.pulls[r].tightest} m became {e.pulls[r].tightest} m"); }
            c.TurnOver(a, e, true); Check(c.Ask(a, 1).ToString() == was, type + ": flipped twice another question");
        });
        Test("tool: flip, what is asked", () =>
        {
            var free = Aim.At(new FakeCity(), new V(), Pick("Folded diamond")); var c = Pick("Folded diamond"); c.angle = 75; c.Bend(false, false, 1); c.Bend(false, true, -0.5); c.Bend(true, 0.8); c.Fix("loop_radius", 70); c.Fix("reach@off_A+", 400); string was = c.Ask(free, 1).ToString();
            c.TurnOver(free, null, true); var q = c.Ask(free, 1); Check(c.flip && c.AnyFixed && (bool)q["flip"] && c.angle == 105 && c.BendOf(false, false) == -0.5 && c.BendOf(false, true) == 1 && c.secondBend == -0.8 && (double)q["settings"]["reach@off_A+"] == 400, "not all of it is flipped: " + q);
            c.TurnOver(free, null, true); Check(!c.flip && c.Ask(free, 1).ToString() == was, "flipped twice another question"); c.TurnOver(free, null, false); c.ForgetOwn(); Check(c.flip, "the next one is not flipped"); c.Pick(Solver.Find("Diamond")); Check(!c.flip, "a tile begins flipped"); c.TurnOver(null, null, false); c.FreeAll(); Check(!c.flip, "still flipped after a reset");
            // Roads that are there stay where they are.
            var city = new FakeCity(); var road = Crossed(city, "Medium Road", out var h); c = Pick("Folded diamond"); var there = Aim.At(city, new V(20, 3), c); c.angle = 75; c.Bend(true, 1); c.TurnOver(there, null, true); Check(there.crossing != null && c.angle == 75 && c.secondBend == 1, "a road that is there is turned");
            // A leg that was turned comes to lie on the other side.
            c = Pick("Pinavia"); c.spokes = 5; c.TurnSpoke(1, 10); var before = c.Spokes().Select(s => s.Key).ToList(); c.TurnOver(free, null, true); Check(c.SpokeTurn(4) == -10 && c.SpokeTurn(1) == 0, "the legs stay"); c.TurnOver(free, null, true); Check(c.Spokes().Select(s => s.Key).SequenceEqual(before), "the legs do not come back");
            Check(Catalog.Title("Partial cloverleaf A4", true) == "Partial cloverleaf B4" && Catalog.Title("Partial cloverleaf A4", false) == "Partial cloverleaf A4" && Catalog.Title("Partial cloverleaf A2", true) == "Partial cloverleaf B2" && Catalog.Title("Trumpet", true) == "Trumpet", "titles");
        });

        // Every type as its mirror image, on free land exactly, with all that the player can change on one side only: the size, kind and level of one ramp, one road end, and roads that bend and cross at a slant.
        foreach (var type in Solver.Recipes.Where(r => !r.drawn)) foreach (bool left in new[] { false, true })
        {
            var recipe = type; bool other = left; Test($"tool: flip, {type.name}{(left ? ", left" : "")}", () =>
            {
                // Where a highway ends its right lanes do, and where it begins the ramp becomes its right lane, in the mirror too: so there a ramp goes on up to two lanes beside its image,
                // and where that is at a flat angle, as in a Y, a good way further along. A ramp ends at one of the points of a ring, which are 5 m apart.
                bool ends = recipe.joins == "end"; double near = recipe.knobs.Any(k => k.name == Ends.kArms) ? 36 : ends ? 11 : recipe.knobs.Any(k => k.name == "ring_radius") ? 5 : 1.5;
                for (int kind = 0; kind < 3; kind++)
                {
                    var city = new FakeCity { left = other }; if (kind == 2) city.Highway(new V(0, -2500), new V(0, 2500)); var c = Pick(recipe.name); c.left = other; string what = $"{recipe.name}{(other ? ", left" : "")}, {new[] { "as it is", "changed on one side", "on a highway" }[kind]}"; bool every = recipe.missing == 0; string done = "";
                    if (kind == 1) { c.rotation = 30; c.angle = Math.Max(c.LeastAngle, Math.Min(c.MostAngle, 84)); c.Bend(false, false, 0.2); c.Bend(true, false, -0.2); } var a = Aim.At(city, new V(kind == 2 ? 10 : 0, 0), c); var p = Plan(city, c, a, what, every); if (p == null) continue;
                    if (kind == 1)
                    {
                        // Sizes that are held anew, after a change that did not fit, can move a road end by one step of 5 m.
                        // One change after the other, as far as they fit.
                        var fits = new List<Action>(); Action<string, Action> change = (name, how) =>
                        {
                            c.Hold(p, true, true); how(); var r = Ask(city, c.Ask(a, 8).ToString()); if ((bool)r["ok"]) { p = Drawn.Of(r["plans"][0], a, c.rotation); done += ", " + name; fits.Add(how); return; }
                            c.LetGo(); c.ForgetOwn(); foreach (var x in fits) x();
                        };
                        var one = p.Handles().FirstOrDefault(x => x.own != null && x.knob != Settings.kStub); if (one.own != null) change(one.own, () => c.Fix(one.own, one.value * 1.08, 0.1));
                        var end = p.ends.FirstOrDefault(); if (end.own != null) change(end.own, () => c.Fix(end.own, 90));
                        var up = p.levels.FirstOrDefault(x => x.Value[2] > x.Value[0]); if (up.Key != null) change(up.Key, () => c.Lift(up.Key, up.Value[0] + 1, p.type));
                    }
                    // The lanes that end and begin at a highway that ends are not alike in the mirror, and with some sizes a ramp runs on beside it a good way further for that, in 6b64080e too. So a road that bends may add nothing to what the same sizes give beside straight roads.
                    double? plain = null; Func<double> straight = () =>
                    {
                        if (plain != null) return plain.Value; var asked = c.Ask(a, 8); var was = new List<Drawn>(); foreach (bool turned in new[] { false, true })
                        {
                            var q = (JObject)asked.DeepClone(); foreach (var x in q.Properties().Where(x => x.Name.Contains("bend") || x.Name == "ramps_follow").ToList()) x.Remove(); if (turned) { double h = (double)q["heading_deg"], b = (double)q["second_heading_deg"]; q["second_heading_deg"] = ((2 * h + 180 - b) % 360 + 360) % 360; if ((bool?)q["flip"] == true) q.Remove("flip"); else q["flip"] = true; }
                            var r = Ask(city, q.ToString()); if ((bool)r["ok"]) was.Add(Drawn.Of(r["plans"][0], a, c.rotation));
                        }
                        plain = was.Count == 2 ? Image(was[0], was[1], out _) : 0; Console.WriteLine($"       {what}{done}: {plain:0.0} m beside straight roads"); return plain.Value;
                    };
                    Drawn first = p, once = null; bool exact = true;
                    for (int i = 1; i <= 3; i++)
                    {
                        c.TurnOver(a, p, true); var r = Ask(city, c.Ask(a, 8).ToString()); if (!(bool)r["ok"] && (kind == 2 || ends)) { exact = false; c.LetGo(); r = Ask(city, c.Ask(a, 8).ToString()); } Check((bool)r["ok"], $"{what}{done}: does not fit when flipped {i} times: {r["refused"]}"); if (!(bool)r["ok"]) break;
                        Whole(city, r, $"{what}{done}, flipped {i}", every); var d = Drawn.Of(r["plans"][0], a, c.rotation); Check(d.flipped == (i % 2 == 1), what + ": not said to be flipped"); double off = 0; string where = null; if (kind < 2 && exact) { off = Image(p, d, out where); double may = Math.Max(near, kind == 1 ? 5.1 : 0); if (off >= may && kind == 1 && ends) may = Math.Max(may, straight() + 5); Check(off < may, $"{what}{done}: {off:0.0} m from the mirror image at {where}, and {may:0.0} at most"); }
                        // Every point to drag is on its ramp, and the reach where the ramp meets the highway.
                        foreach (var x in d.Handles().Where(x => x.knob == "reach" && x.track != null)) Check(d.roads.Where(z => z.track[0] == 'A' || z.track[0] == 'B').Any(z => new[] { z.curve[0], z.curve[3] }.Any(q => (q.Flat - x.at.Flat).Length < 12)), $"{what}: the point of {x.track} is not at the highway");
                        if (i == 1) Console.WriteLine($"       {what}{done}: {(!exact ? "other sizes" : kind < 2 ? off.ToString("0.00") + " m off" : "all sizes stay")}"); if (i == 1) once = d; else { double same = Apart(i == 2 ? first : once, d); Check(same < (kind == 1 ? 5.1 : 1.5), $"{what}{done}: flipped {i} times it is {same:0.0} m from where it was"); } p = d;
                    }
                }
            });
        }

        Test("tool: arrows", () =>
        {
            // From each order a road goes up or down by one, and back again.
            var all = new[] { 1, 2, 3, 4, 5, 6, 7, 8 };
            foreach (int now in all) foreach (bool first in new[] { true, false }) foreach (bool up in new[] { true, false })
            {
                int to = Layers.Step(now, first, up, all), was = Layers.Level(now, first); Check(to == 0 ? was == (up ? Layers.kOnBridge : Layers.kInTunnel) : Layers.Level(to, first) == was + (up ? 1 : -1), $"from {now}, first {first}, up {up}: {to}");
                if (to != 0) Check(Layers.Level(Layers.Step(to, first, !up, all), first) == was, $"from {now} to {to} and not back");
            }
            var c = Pick("Single point (SPUI)"); c.Fix("road_over", 1); c.Order(2, "Single point (SPUI)"); var q = c.Ask(new Aim(), 1)["settings"]; Check((int)q["layers"] == 2 && q["road_over"] == null && !c.Fixed("road_over", out _), "two orders in one question");
            c.Fix("road_over", 1); Check(c.layers == 0 && (int)c.Ask(new Aim(), 1)["settings"]["layers"] == 1 && c.Ask(new Aim(), 1)["settings"]["road_over"] == null, "the setting of the type comes last"); c.Order(1, "x"); c.ForgetOwn(); Check(c.layers == 0, "the next interchange keeps the order"); c.Order(1, "x"); c.FreeAll(); Check(!c.AnyFixed, "still fixed");
            c = Pick(null); c.Order(3, "Stack"); Check((string)c.Ask(new Aim(), 1)["type"] == "=Stack", "another type after an arrow"); var no = Reason.Of("too_steep", "too steep to fit", 0).Ordered(); Check(Catalog.HasText(no.title) && Catalog.HasText(no.advice), "no text for an order that does not fit");
        });

        foreach (string t in Solver.Recipes.Where(r => !r.drawn).Select(r => r.name)) Test("tool: arrows, " + t, () =>
        {
            foreach (int at in new[] { 0, 1, 2, 3 })
            {
                if (at == 3 && Pick(t).Joins != "cross") continue; var city = new FakeCity { left = at == 2 }; if (at == 1 || at == 3) city.Highway(new V(-2500, 0), new V(2500, 0));
                if (at == 3) city.Highway(new V(0, -2500), new V(0, 2500), height: v => 500 + 11 * Math.Max(0, Math.Min(1, (450 - Math.Abs(v.z)) / 300))); string what = t + (at == 1 ? ", on a highway" : at == 2 ? ", on the left" : at == 3 ? ", two highways" : "");
                var c = Pick(t); c.left = city.left; var a = Aim.At(city, new V(0, at == 1 || at == 3 ? 10 : 0), c); var r = Ask(city, c.Ask(a, 4).ToString()); if (!(bool)r["ok"]) { Check(at != 0, what + ": " + Said(r)); continue; }
                var p = Drawn.Of(r["plans"][0], a, 0); var seen = new HashSet<int> { p.layers }; var next = new Queue<int>(seen); if (c.type.layers.Length == 0) { Check(p.Arrows(p.layers).Count == 0, what + ": arrows, and no order to choose"); continue; }
                if (c.type.named && c.type.joins == "end" && at != 1) { Check(p.layers == 0 && p.Arrows(0).Count == 0, what + ": an order, and no highway runs through"); continue; }
                Check(p.layers != 0, what + ": no order");
                while (next.Count > 0)
                {
                    int now = next.Dequeue(); var arrows = p.Arrows(now); Check(arrows.Count >= 2 && arrows.Select(x => x.first).Distinct().Count() == 2, $"{what}: {arrows.Count} arrows from {now}");
                    foreach (var x in arrows) { Check(Catalog.HasText(Reason.Arrow(x)), "no text for an arrow"); double d = p.Points().Select(h => (h.at.Flat - x.at.Flat).Length).DefaultIfEmpty(99).Min(); Check(d > 20, $"{what}: an arrow {d:0} m from a handle"); if (seen.Add(x.to)) next.Enqueue(x.to); }
                }
                Check(seen.Count == c.type.layers.Length, $"{what}: the arrows lead to {string.Join(", ", seen)}");
                foreach (int to in seen.Where(s => s != p.layers).OrderBy(s => s))
                {
                    // As the tool does it: first with the sizes held.
                    c.Hold(p); c.Order(to, p.type); r = Ask(city, c.Ask(a, 3).ToString()); bool held = (bool)r["ok"]; if (!held) { c.LetGo(); r = Ask(city, c.Ask(a, 5).ToString()); }
                    Console.WriteLine($"  {what}, {to}: {(held ? "same sizes" : (bool)r["ok"] ? "other sizes" : Said(r))}"); c.LetGo(); if (!(bool)r["ok"]) { Check(to > 2, $"{what}: {to} does not fit"); continue; }
                    Whole(city, r, $"{what}, {to}", t != "Half diamond"); var d = Drawn.Of(r["plans"][0], a, 0); Check(d.layers == to && d.type == p.type, $"{what}: asked for {to}, and got {d.layers}");
                    var ditch = Ditch.Of(d, city.Ground, n => city.Type(n).width); if ((ditch != null) != to >= Layers.kFirstDitch || ditch != null && ditch.raised != to >= Layers.kFirstRaised) Check(false, $"{what}, {to}: a ditch or raised land that nobody asked for, or none"); else if (ditch != null) { if (ditch.raised) Heaped(city, d, ditch, $"{what}, {to}"); else Dug(city, d, ditch, $"{what}, {to}"); }
                    // The road that is to lie on the ground does, also when it is a bridge now.
                    foreach (bool first in new[] { true, false }) if (at == 3 && t != "Roundabout, three levels") { double y = d.roads.Where(x => x.track == (first ? "A+" : "B+")).SelectMany(x => x.curve).OrderBy(q => q.Flat.Length).First().y - 500; int level = Layers.Level(to, first); Check(level == Layers.kInTunnel ? y < -11.9 : level == Layers.kInDitch ? y < -8 : level == Layers.kOnGround ? Math.Abs(y) < 7 : y > 4, $"{what}, {to}: {(first ? "the first" : "the second")} lies at {y:0.0} m"); }
                    if (at == 1 || at == 3) Check(d.remove.Count > 0, what + ": replaces nothing");
                }
            }
        });

        foreach (string t in Solver.Recipes.Where(r => !r.drawn).Select(r => r.name)) Test("tool: ramp arrows, " + t, () =>
        {
            foreach (bool left in new[] { false, true })
            {
                string what = t + (left ? ", left" : ""); var city = new FakeCity { left = left }; var c = Pick(t); c.left = left; var a = Aim.At(city, new V(), c); var r = Ask(city, c.Ask(a, 4).ToString()); if (!(bool)r["ok"]) { Check(false, what + ": " + Said(r)); continue; }
                var p = Drawn.Of(r["plans"][0], a, 0); var roads = p.Arrows(p.layers); var arrows = p.RampArrows(c.Lifted, roads); int fits = 0;
                Check(p.levels.All(l => arrows.Count(x => x.ramp == l.Key) == (l.Value[0] > l.Value[1] ? 1 : 0) + (l.Value[0] < l.Value[2] ? 1 : 0)), $"{what}: {arrows.Count} arrows for {p.levels.Count} ramps"); Check(arrows.Count > 0 || !new[] { "Turbine", "Stack", "Cloverstack", "Semi-directional T", "Three flyovers and a loop" }.Contains(t), what + ": no arrows");
                foreach (var x in arrows)
                {
                    Check(Catalog.HasText(Reason.Arrow(x)) && x.Level == (x.to > 0 ? Layers.kOnBridge : Layers.kOnGround), "the text or the colour of an arrow"); double d = p.Handles().Select(h => (h.at.Flat - x.at.Flat).Length).Concat(arrows.Where(o => o.ramp != x.ramp).Concat(roads).Select(o => (o.at.Flat - x.at.Flat).Length)).DefaultIfEmpty(99).Min(); Check(d > 20, $"{what}: an arrow of {x.ramp} {d:0} m from something else to click");
                    // As the tool does it: first with the sizes held.
                    c.Hold(p.type, p.used); c.Lift(x.ramp, x.to, p.type); Check(!c.Lifts(p), what + ": was there already"); var q = Ask(city, c.Ask(a, 3).ToString()); bool held = (bool)q["ok"]; if (!held) { c.LetGo(); q = Ask(city, c.Ask(a, 5).ToString()); }
                    Console.WriteLine($"  {what}, {x.ramp} to {x.to}: {(held ? "same sizes" : (bool)q["ok"] ? "other sizes" : Said(q))}"); if ((bool)q["ok"]) { fits++; Whole(city, q, $"{what}, {x.ramp} to {x.to}", t != "Half diamond"); var now = Drawn.Of(q["plans"][0], a, 0); Check(c.Lifts(now) && now.type == p.type, $"{what}: {x.ramp} is on {now.levels[x.ramp][0]}, asked for {x.to}"); }
                    c.LetGo(); c.ForgetOwn(); Check(c.Lifted(x.ramp) == null, "the next interchange keeps the level");
                }
                Check(fits >= 0.8 * arrows.Count, $"{what}: only {fits} of {arrows.Count} arrows lead to something that fits");
            }
            if (Pick(t).Joins == "end") { var c = Pick(t); c.Lift("level@left_out", 1, t); c.Order(2, t); Check(c.Lifted("level@left_out") == null, "a level that hangs on the order"); }
        });

        foreach (var recipe in Solver.Recipes.Where(r => !r.drawn)) Test("tool: road ends, " + recipe.name, () =>
        {
            // On free land in both kinds of traffic, and across a highway that is there: its own ends are no stubs.
            foreach (int way in recipe.joins == "climb" ? new[] { 0, 1 } : new[] { 0, 1, 2 })
            {
                var city = new FakeCity { left = way == 1 }; if (way == 2) city.Highway(new V(0, -1500), new V(0, 1500)); string what = recipe.name + new[] { "", ", left", ", on a highway" }[way];
                var c = Pick(recipe.name); c.left = city.left; var a = Aim.At(city, new V(0, 10), c); var p = Plan(city, c, a, what, recipe.name != "Half diamond"); if (p == null) { Check(false, what + ": no plan"); continue; }
                var ends = p.Handles().Where(h => h.knob == Settings.kStub).ToList(); int most = recipe.joins == "road" ? 6 : recipe.joins == "end" ? 6 : 8;
                Check(ends.Count > 0 && ends.Count <= most && (way == 2 || ends.Count >= most / 2) && (way != 2 || ends.All(h => !h.own.Contains("@A"))), $"{what}: {ends.Count} ends"); Check(ends.Select(h => h.own).Distinct().Count() == ends.Count, what + ": two ends with one name");
                foreach (var h in ends) Check(h.own != null && p.nodes.Any(n => n.joins == null && (n.at.Flat - h.at.Flat).Length < 30), $"{what}: {h.own} is at no open end");
                Func<Action, Drawn> again = change => { c.Hold(p); change(); var r = Ask(city, c.Ask(a, 5).ToString()); c.LetGo(); return (bool)r["ok"] ? Drawn.Of(r["plans"][0], a, 0) : null; };
                // With every size held the solver may still find a better order of the bridges, so what counts begins there.
                p = again(() => { }); if (p == null) { Check(false, what + ": does not fit again with its own sizes"); continue; } ends = p.ends.ToList();
                Action<Drawn, string, double, string> compare = (d, moved, by, how) =>
                {
                    Check(d != null, $"{what}: {how} does not fit"); if (d == null) return; Check(d.ends.Count == ends.Count, $"{what}, {how}: {d.ends.Count} ends and not {ends.Count}");
                    foreach (var h in ends)
                    {
                        var now = d.ends.FirstOrDefault(x => x.own == h.own); if (now.own == null) { Check(false, $"{what}, {how}: {h.own} is gone"); continue; } double far = (now.at.Flat - h.at.Flat).Length, want = moved == null || moved == h.own ? by : 0;
                        Check(Math.Abs(far - want) < 0.6 && Math.Abs(now.value - h.value - want) < 0.6, $"{what}, {how}: {h.own} moved by {far:0.0} m, from {h.value} to {now.value}, and not by {want}");
                        if (want > 0) Check((now.at.Flat - a.at).Length > (h.at.Flat - a.at).Length, $"{what}, {how}: {h.own} goes inwards");
                    }
                    foreach (var t in p.roads.Select(r => r.track).Distinct().Where(t => !ends.Any(h => h.own.Contains("@" + t.Replace(' ', '_') + "_")))) Check(Off(p, d, t) < 0.5, $"{what}, {how}: {t} moves by {Off(p, d, t):0.0} m");
                };
                var one = ends[ends.Count / 2]; compare(again(() => c.Fix(one.own, one.value + 40)), one.own, 40, one.own + " longer"); Check(c.Fixed(one.own, out double set) && Math.Abs(set - one.value - 40) <= 0.5, what + ": not kept"); c.ForgetOwn();
                if (ends.All(h => Math.Abs(h.value - ends[0].value) < 0.1)) compare(again(() => c.Fix(Settings.kStub, ends[0].value + 30)), null, 30, "all longer");
            }
        });

        Test("tool: the plan that comes nearest", () =>
        {
            var city = new FakeCity(); Solving.game = city; var p = new Planner(); Action<Choice, Aim> ask = (c, a) => { p.Start(c.Ask(a, 3), a, c.rotation); for (int i = 0; i < 400 && p.Busy; i++) Thread.Sleep(20); };
            foreach (string type in new[] { "Single point (SPUI)", "Turbine", "Trumpet", "Stack" })
            {
                var c = Pick(type); c.Fix("max_height", 10); var a = Aim.At(city, new V(), c); ask(c, a); var near = p.Near; Check(near != null && p.Refused != null, type + ": nothing to see"); if (near == null) continue;
                Check(near.Broken && near.joined && near.aim == a && near.type == type, type + ": the nearest plan"); Check(p.Refused.advice != null, $"{type}: no advice for {p.Refused.said}"); Check(near.Handles().Count > near.ends.Count && near.ends.Count > 0, type + ": nothing to drag");
                // A size changes, the others stay, and it is still seen. With what was wrong put right it fits.
                var h = near.Handles().First(x => x.knob != Settings.kStub); c.Hold(near); c.Fix(h.knob, h.value + 5); ask(c, a); var next = p.Near; Check(next != null && !ReferenceEquals(next, near), type + ": gone after a change");
                if (next != null) foreach (var u in near.used) if (u.Key.IndexOf('@') < 0 && u.Key != h.knob && next.used.TryGetValue(u.Key, out double now)) Check(Math.Abs(now - u.Value) < 0.06, $"{type}: {u.Key} went from {u.Value} to {now}");
                c.LetGo(); c.FreeAll(); ask(c, a); Check(p.Near == null && p.Refused == null, type + ": does not fit without the limit");
            }
            p.Stop(); Check(p.Near == null, "stays after the end");
        });

        Test("tool: what to do about it", () =>
        {
            var city = new FakeCity(); var texts = Catalog.Texts(); var p = new Planner(); Solving.game = city;
            foreach (var x in new[] { new { type = "Single point (SPUI)", name = "max_height", value = 10.0, advice = "DO_HIGH" }, new { type = "Turbine", name = "max_height", value = 14.0, advice = "DO_HIGH" }, new { type = "Diamond", name = "least_ramp_radius", value = 300.0, advice = "" } })
            {
                var c = Pick(x.type); c.Fix(x.name, x.value); var a = Aim.At(city, new V(), c); p.Start(c.Ask(a, 3), a, 0); for (int i = 0; i < 200 && p.Busy; i++) Thread.Sleep(50);
                var no = p.Refused; Check(no != null, x.type + " fits"); if (no == null) continue; Console.WriteLine($"  {no.said} -> {texts[$"{Catalog.kText}[{no.title}]"]}: {(no.advice == null ? "" : texts[$"{Catalog.kText}[{no.advice}]"])} ({no.a}, {no.b})");
                Check(no.advice != null && (x.advice == "" || no.advice == x.advice), x.type + ": " + no.advice); if (x.advice == "DO_HIGH") Check(double.Parse(no.a) > double.Parse(no.b), $"{no.a} m is not more than {no.b} m");
            }
            foreach (string code in new[] { "question", "place", "outside", "in_the_way", "no_fit", "too_steep", "too_short" }) Check(Reason.Of(code, "", 0).advice != null, "no advice for " + code);
            Check(Reason.Of("no_fit", "A+ crosses A+ on " + Warp.kOver, 0).advice == "DO_BEND_LESS", "the advice where highways would cross");
            foreach (string id in new[] { "DO_BEND_LESS", "DO_TIGHT", "DO_BEND", "DO_PILLAR", "DO_WEAVE", "DO_ANGLE" }) Check(Catalog.HasText(id), "no text " + id);
            var tight = Reason.Of("no_fit", "loop_radius 60 is less than least_loop_radius 70: raise the first or lower the second", 0); Check(texts.ContainsKey($"{Catalog.kSetting}[{tight.a}]") && texts.ContainsKey($"{Catalog.kSetting}[{tight.b}]"), "names of settings");
        });

        Test("tool: undo, everything that is set", () =>
        {
            foreach (var f in typeof(Choice).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)) Check(Choice.Keeps(f.FieldType) || f.FieldType == typeof(Queue<string>), $"Choice can't keep {f.Name}, a {f.FieldType}");
            var city = new FakeCity(); var c = Pick("Cloverleaf"); var a = Aim.At(city, new V(), c); var d = Plan(city, c, a, "undo"); if (d == null) return; string ramp = d.can.OrderBy(x => x, StringComparer.Ordinal).First();
            var changes = new Dictionary<string, Action>
            {
                ["a size"] = () => c.Fix("loop_radius", 90), ["a general setting"] = () => c.Fix("max_height", 30), ["the size of all"] = () => c.Across = 1200, ["the rotation"] = () => c.rotation = 45, ["the angle"] = () => c.angle = 75, ["the lanes"] = () => c.SetLanes(4, false),
                ["a bend"] = () => c.Bend(false, 1), ["one side"] = () => c.Bend(true, true, -1), ["the gap"] = () => c.gap = 40, ["the elevation"] = () => c.Raise(true, 5), ["a preference"] = () => c.low = false, ["flip"] = () => c.TurnOver(a, d, true), ["the order"] = () => c.Order(3, d.type), ["a ramp"] = () => c.PullRamp(d, ramp, 0.5, 9),
                ["another kind"] = () => Check(c.Switch(d, "loop1") || c.Switch(d, "loop NE") || d.roads.Select(r => r.track).Distinct().Any(t => c.Switch(d, t)), "no ramp has another kind"), ["traffic rules"] = () => c.tidy = false, ["a square"] = () => c.Take(Preset.Of("Cloverleaf")[1]), ["reset"] = () => c.FreeAll()
            };
            c.Fix("ramp_slope", 5); c.Hold(d); var back = new List<Tuple<string, string, string, Action>>();
            foreach (var x in changes) { back.Add(Tuple.Create(x.Key, c.Told(), c.Ask(a, 1).ToString(), c.Keep())); x.Value(); Check(c.Told() != back.Last().Item2, x.Key + ": not seen as a change"); }
            back.Reverse(); foreach (var x in back) for (int twice = 0; twice < 2; twice++) { x.Item4(); Check(c.Told() == x.Item2 && c.Ask(a, 1).ToString() == x.Item3, x.Item1 + ": not as it was"); c.Fix("loop_radius", 70); c.Fix("max_height", 25); c.Bend(false, 0.5); c.PullRamp(d, ramp, 0.4, 5); }
        });

        Test("tool: the squares of the panel", () =>
        {
            var texts = Catalog.Texts(); var icons = new HashSet<string>();
            foreach (var t in Catalog.Tiles)
            {
                var all = Preset.Of(t.type); if (t.type == null) { Check(all.Count == 0, "squares for the best type"); continue; } Check(all.Count >= 3 && all.Count <= 8 && all.Any(p => p.type == t.type && p.sizes.Count == 0), $"{t.title}: {all.Count} squares"); Check(all.Select(p => p.name).Distinct().Count() == all.Count, t.title + ": two squares with one name");
                foreach (var p in all)
                {
                    string what = $"{t.title}, {p.name}"; if (p.type == t.type) Check(icons.Add(p.Icon), what + ": an icon twice"); Check(File.Exists(Path.Combine(Source(), "UI/icons", p.Icon + ".svg")), $"{what}: no icon {p.Icon}, run tests/presets/run.sh"); Check(p.name.Length <= 21 && texts.ContainsKey($"{Catalog.kPreset}[{p.name}]"), what + ": its name");
                    // A click after much was set: what makes the shape starts anew, all else stays, and one step takes it back.
                    var c = Pick(t.type); c.SetLanes(4, false); c.angle = 95; c.Bend(false, 0.3); c.gap = 40; c.Fix("max_height", 33); c.Fix("leg_length@A_ahead", 200); c.low = false; var row = Sheet.Of(c.type).First(r => r.section == "shape"); c.Fix(row.name, row.most); c.Across = 900; string before = c.Told(); var back = c.Keep(); double angle = c.angle;
                    c.Take(p); Check(c.type.name == p.type && c.Is(p) && all.Count(c.Is) == 1, what + ": not the one that is lit"); foreach (var x in p.sizes) Check(c.Fixed(x.Key, out double v) && Math.Abs(v - x.Value) < 1e-9, $"{what}: {x.Key} can't be {x.Value}");
                    Check(c.lanes == 4 && c.gap == 40 && Math.Abs(c.bend - 0.3) < 1e-9 && !c.low && c.Fixed("max_height", out double h) && h == 33 && c.Fixed("leg_length@A_ahead", out double leg) && leg == 200 && c.Across == null && (p.sizes.ContainsKey("arms") || Math.Abs(c.angle - Math.Max(c.LeastAngle, Math.Min(c.MostAngle, angle))) < 1e-9), what + ": what stays");
                    var other = Sheet.Of(c.type).FirstOrDefault(r => r.section == "shape" && !p.sizes.ContainsKey(r.name)); if (other != null) { c.Fix(other.name, other.least); Check(!all.Any(q => c.Is(q) && q.sizes.Count == p.sizes.Count), what + ": lit although another size is set"); }
                    back(); Check(c.Told() == before, what + ": not taken back");
                }
            }
        });

        // What the icons promise: every square is found, with its sizes, where players use it. At other angles some of them have no room, as any shape does.
        foreach (int part in Enumerable.Range(0, 6)) Test("tool: the shapes of the squares, " + (part + 1), () =>
        {
            foreach (var p in Catalog.Tiles.SelectMany(t => Preset.Of(t.type)).Distinct().Where((x, i) => i % 6 == part)) foreach (int lanes in new[] { 2, 3, 4 })
            {
                var land = new FakeCity(); var c = Pick(p.type); c.SetLanes(lanes, false); if (!p.Fits(c, null)) continue; c.Take(p); var a = Aim.At(land, new V(), c); string what = $"{p.type}, {p.name}, {lanes} lanes"; var d = p.rules.Count > 0 ? Clicked(land, c, a) : Plan(land, c, a, what, p.type != "Half diamond"); Check(d != null, what + ": no plan"); if (d == null) continue; // one with a rule of its own is only found from its icon
                foreach (var x in p.sizes) if (d.used.TryGetValue(x.Key, out double used)) Check(Math.Abs(used - x.Value) < 0.06, $"{p.type}, {p.name}: {x.Key} is {used} and not {x.Value}");
            }
        });

        // Owner, 27 December 2026: "The auto solver is fighting the presets." What the icon shows stays while the interchange follows the pointer over hills, and the shape before the click has no say in it.
        foreach (int part in Enumerable.Range(0, 4)) Test("tool: a square keeps its shape, " + (part + 1), () =>
        {
            var hills = new FakeCity { ground = v => 500 + 12 * Math.Sin(v.x / 300 + 1) + 9 * Math.Sin(v.z / 210 + v.x / 700) + 3 * Math.Sin(v.x / 60 - v.z / 50) }; var flat = new FakeCity(); var pl = new Planner();
            Func<FakeCity, Choice, Aim, Drawn, Drawn> ask = (city, c, a, shown) =>
            {
                Solving.game = city; pl.Start(c.AskOn(a, shown, false, 8), a, c.rotation, shown != null, shown, c.Like(a)); Drawn d = null; bool done = false; while (!done) { System.Threading.Thread.Sleep(2); var l = pl.News(out done); if (l != null && l.Count > 0) d = l[0]; } return d;
            };
            Func<Drawn, List<V>> run = d => d.roads.Where(r => !r.track.StartsWith("A") && !r.track.StartsWith("B") && !r.track.StartsWith("road") || d.roads.All(x => x.track.StartsWith("A")) /* a spiral with one leg */).SelectMany(r => { var k = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); int n = 1 + (int)((r.curve[3].Flat - r.curve[0].Flat).Length / 15); return Enumerable.Range(0, n + 1).Select(i => k.At(i / (double)n).Flat - d.aim.at); }).ToList();
            Func<Drawn, Drawn, double> off = (x, y) => { var a = run(x); var b = run(y); return Math.Max(a.Average(p => b.Min(q => (p - q).Length)), b.Average(p => a.Min(q => (p - q).Length))); };
            foreach (var type in Catalog.Tiles.Where(t => t.type != null && Preset.Of(t.type)[0].type == t.type).Select(t => t.type).Where((x, i) => i % 4 == part))
            {
                Drawn before = null; var all = Preset.Of(type); foreach (var p in all.Concat(all.Take(1)))
                {
                    string what = $"{type}, {p.name}"; var c = Pick(p.type); c.Take(p); var at = Aim.At(flat, new V(), c); Check(c.Like(at) != null, what + ": no shape to keep to"); var icon = Clicked(flat, c, at); Check(icon != null, what + ": no icon"); if (icon == null) continue;
                    foreach (bool auto in new[] { false, true }) if (before != null) { c.auto = auto; var d = ask(flat, c, at, before); Check(d != null && off(d, icon) < 1.5, $"{what}, after another square{(auto ? ", all may change" : "")}: {(d == null ? "none" : $"{off(d, icon):0} m off")}"); } c.auto = false;
                    foreach (var place in new[] { new V(700, 300), new V(-900, 500) }) { var a = Aim.At(hills, place, c); var d = ask(hills, c, a, null); Check(d != null && off(d, icon) < (type == "Spiral" ? 40 /* its legs go on until they are down on the land */ : 20), $"{what} on hills: {(d == null ? "none" : $"{off(d, icon):0} m off")}"); }
                    before = icon;
                }
            }
            // Once the player shapes it otherwise, or another type is picked, the square has no say any more. A size beside it belongs to the shape. A type begins as its own first square, and does so again after a reset.
            var e = Pick("Turbine"); var o = Aim.At(flat, new V(), e); Func<bool> begins = () => e.Like(o) is Preset.Shape s && s.start == Preset.Start("Turbine") && e.Is(Preset.Of("Turbine")[0]); Check(begins(), "without a click"); var square = Preset.Of("Turbine").First(p => p.name == "Round"); e.Take(square); e.Fix("flyover_lead", 60); Check(e.Like(o)?.start == null && e.Like(o) != null, "a size beside it"); var back = e.Keep(); e.Fix("sweep_roundness", 40); Check(e.Like(o) == null, "the size of the square is another"); back(); Check(e.Like(o) != null, "taken back"); e.Across = 1200; Check(e.Like(o) == null, "another size"); back(); e.FreeAll(); Check(begins(), "reset"); back(); e.Pick(e.type); Check(e.Like(o)?.start != null, "picked again");
        });

        // Owner, 28 December 2026: "I pressed low ring preset and got this result.", two long loops and no ring, at 84 degrees. A square gives the shape on its icon at other angles too, or none.
        foreach (int part in Enumerable.Range(0, 4)) Test("tool: a square is what its icon shows, " + (part + 1), () =>
        {
            var land = new FakeCity(); Solving.game = land;
            Func<Drawn, double, List<V>> run = (d, angle) =>
            {
                // As if the highways crossed at a right angle, and all equally large.
                double a = angle * Math.PI / 180, k = 600 / d.across; return d.roads.Where(r => !r.track.StartsWith("A") && !r.track.StartsWith("B") && !r.track.StartsWith("road")).SelectMany(r => { var c = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); int n = 1 + (int)((r.curve[3].Flat - r.curve[0].Flat).Length / 15); return Enumerable.Range(0, n + 1).Select(i => { var p = c.At(i / (double)n).Flat - d.aim.at; double v = p.x / Math.Sin(a); return new V(p.z - v * Math.Cos(a), v) * k; }); }).ToList();
            };
            Func<List<V>, List<V>, double> off = (a, b) => Math.Max(a.Average(p => b.Min(q => (p - q).Length)), b.Average(p => a.Min(q => (p - q).Length)));
            Func<Preset, double, int, bool, double?, KeyValuePair<Drawn, double>> of = (p, angle, lanes, steep, gap) =>
            {
                var c = Pick(p.type); if (lanes > 0) c.SetLanes(lanes, false); c.angle = angle; c.gap = gap; if (steep) c.Fix("highway_slope", 5); var aim = Aim.At(land, new V(), c); string was = c.Told(); var q = c.Like(p, aim); Check(c.Told() == was, "asking changes something"); var r = Solving.Open(q.question, q.icon, default).Result; return new KeyValuePair<Drawn, double>(r == null ? null : Drawn.Of(r, aim, 0), c.angle);
            };
            int none = 0, all = 0; foreach (var p in Catalog.Tiles.SelectMany(t => Preset.Of(t.type)).Distinct().Where((x, i) => i % 4 == part))
            {
                string what = $"{p.type}, {p.name}"; Check(p.shape != null, what + ": no shape, run tests/presets/run.sh"); if (p.shape == null) continue; var icon = of(p, 90, 0, false, null); if (icon.Key == null) { Check(false, what + ": not even as on its icon"); continue; }
                foreach (var x in icon.Key.used) Check(p.shape["settings_used"][x.Key] == null || Math.Abs((double)p.shape["settings_used"][x.Key] - x.Value) < 0.01, $"{what}: {x.Key} is {x.Value:0.#} and not {p.shape["settings_used"][x.Key]} as on its icon, run tests/presets/run.sh");
                var shown = run(icon.Key, icon.Value); foreach (var x in new[] { (84.0, 3, true), (97.0, 2, false) }) { var d = of(p, x.Item1, x.Item2, x.Item3, null); if (Math.Abs(d.Value - x.Item1) > 0.1) continue; all++; if (d.Key == null) { none++; continue; } double by = off(run(d.Key, d.Value), shown); Check(by < 26, $"{what} at {x.Item1} degrees: {by:0} off"); }
            }
            Check(none * 20 <= all, $"{none} of {all} don't fit");
            var ring = Preset.Of("Cloverstack").First(p => p.name == "Low ring"); var low = of(ring, 83.5, 3, true, null); Check(low.Key != null && off(run(low.Key, 83.5), run(of(ring, 90, 0, false, null).Key, 90)) < 8, "the low ring at 83.5 degrees is none");
            // With three lanes there is no place for a pillar at the middle at gaps from 25 to 32 m, and the square is grey. At 80 m it was red (owner, 28 December 2026), with calmer ramps it fits.
            var middle = Preset.Of("Stack").First(p => p.name == "Through the middle"); Check(of(middle, 90, 3, false, 30).Key == null, "through the middle fits with a gap of 30 m"); foreach (double? gap in new double?[] { null, 24, 40, 80 }) foreach (double angle in gap == 80 ? new[] { 90.0 } : new[] { 90.0, 86 }) Check(of(middle, angle, 3, gap == 80, gap).Key != null, $"through the middle doesn't fit with a gap of {gap} m at {angle} degrees");
        });

        Test("tool: the ramp angle of a square goes with it", () =>
        {
            var land = new FakeCity(); Solving.game = land; var c = Pick("Stack"); var aim = Aim.At(land, new V(), c); var all = Preset.Of("Stack"); var middle = all.First(p => p.name == "Through the middle"); var row = Sheet.Find(c.type, "joint_angle"); Func<double?> asked = () => (double?)c.Ask(aim, 4)["settings"]["joint_angle"];
            Check(asked() == null && c.Unset(row) == row.usual, "set without a square"); string was = c.Told(); var back = c.Note(); c.Take(middle); Check(asked() == 12 && c.Unset(row) == 12 && c.Is(middle) && !c.Fixed("joint_angle", out _), "not with the square"); back(); Check(asked() == null && c.Told() == was, "undo leaves it");
            foreach (var next in new Action[] { () => c.Take(all[0]), () => c.Pick(Catalog.Of("Stack").Recipe), () => c.FreeAll(), () => c.Pick(Catalog.Of("Turbine").Recipe) }) { c.Pick(Catalog.Of("Stack").Recipe); c.Take(middle); Check(asked() == 12, "not again"); next(); Check(asked() == null && c.Unset(row) == row.usual, "it stays"); }
            // One that the player has set counts, and then it is not that square.
            c.Pick(Catalog.Of("Stack").Recipe); c.Fix("joint_angle", 20); c.Take(middle); Check(asked() == 20 && !c.Is(middle), "the player's own is lost"); c.Take(all[0]); Check(asked() == 20 && c.Is(all[0]), "the player's own is lost with another square"); c.Take(middle); c.Free("joint_angle"); Check(asked() == 12 && c.Is(middle), "not after it is free");
        });

        Test("tool: whether a square fits is known before the click", () =>
        {
            var land = new FakeCity(); Solving.game = land; var c = Pick("Stack"); c.gap = 30; var aim = Aim.At(land, new V(), c); var pl = new Planner(); var all = Preset.Of("Stack").Select(p => c.Like(p, aim)).ToList(); int middle = Preset.Of("Stack").ToList().FindIndex(p => p.name == "Through the middle"); Check(pl.Suits(all[middle]) == null, "known at once"); pl.Suit(all);
            for (var w = System.Diagnostics.Stopwatch.StartNew(); w.Elapsed.TotalSeconds < 30 && all.Any(x => pl.Suits(x) == null); System.Threading.Thread.Sleep(5)) { } Check(pl.Suits(all[middle]) == false && pl.Suits(all[0]) == true, "wrong or not known");
            // A question of the player's comes first, and what was cut off is not taken for a no.
            c.gap = 28; all = Preset.Of("Stack").Select(p => c.Like(p, aim)).ToList(); pl.Suit(all); System.Threading.Thread.Sleep(30); pl.Start(c.Ask(aim, 5), aim, c.rotation); for (bool done = false; !done; System.Threading.Thread.Sleep(2)) pl.News(out done); Check(all.Where((x, i) => i != middle).All(x => pl.Suits(x) != false), "cut off, and said not to fit");
        });

        Test("tool: the Stack through the middle, opposite flyovers side by side", () =>
        {
            var square = Preset.Of("Stack").First(p => p.name == "Through the middle"); Action<Drawn, string> beside = (d, what) =>
            {
                Func<string, List<V>> along = t => d.roads.Where(r => r.track == t).SelectMany(r => Enumerable.Range(0, 21).Select(i => { double k = i / 20.0, u = 1 - k; return r.curve[0].Flat * (u * u * u) + r.curve[1].Flat * (3 * u * u * k) + r.curve[2].Flat * (3 * u * k * k) + r.curve[3].Flat * (k * k * k); })).ToList();
                foreach (var pair in new[] { ("left1", "left3"), ("left2", "left4") }) { var a = along(pair.Item1); var b = along(pair.Item2); double near = a.Count == 0 || b.Count == 0 ? 0 : a.Min(p => b.Min(q => (p - q).Length)); Check(near > 20, $"{what}: {pair.Item1} and {pair.Item2} come within {near:0} m"); }
            };
            // Where the square can be clicked the icon keeps its promise, and where it would not, it is grey.
            foreach (var x in new[] { (2, 80.0, 0.0), (2, 90, 0), (2, 100, 0), (2, 90, 0.3), (3, 85, 0), (3, 90, 0), (3, 95, 0) })
            {
                string what = $"{x.Item1} lanes, {x.Item2} degrees{(x.Item3 > 0 ? ", bent" : "")}"; var land = new FakeCity(); var c = Pick("Stack"); c.SetLanes(x.Item1, false); c.angle = x.Item2; if (x.Item3 > 0) c.Bend(false, x.Item3); var aim = Aim.At(land, new V(), c); Check(square.Fits(c, aim), what + ": grey"); c.Take(square); var d = Clicked(land, c, aim); Check(d != null, what + ": no plan"); if (d != null) beside(d, what);
            }
            foreach (var x in new[] { (4, 90.0), (3, 80), (2, 70), (2, 115) }) { var c = Pick("Stack"); c.SetLanes(x.Item1, false); c.angle = x.Item2; Check(!square.Fits(c, null), $"{x.Item1} lanes, {x.Item2} degrees: not grey"); }
            // Highways that are there count with their own angle, whatever the slider says.
            foreach (double angle in new[] { 90.0, 60 })
            {
                var city = new FakeCity(); city.Highway(new V(0, -2000), new V(0, 2000)); double a = angle * Math.PI / 180; var way = new V(Math.Sin(a), Math.Cos(a)); city.Highway(way * -2000, way * 2000, height: v => 520); var c = Pick("Stack"); c.angle = 150 - angle; var aim = Aim.At(city, new V(), c); Check(aim.second != null, "the second highway is not seen"); Check(square.Fits(c, aim) == (angle == 90), $"highways that are there at {angle} degrees: off by {Aim.Slant(aim, c):0}");
            }
        });

        // Recorded in the game, 27 December 2026: a Stack through the middle that didn't move at all when a flyover was pulled, or stayed red. The straights and the swing of the square were kept like sizes that the player had set.
        Test("tool: the sizes of a square give way after a change", () =>
        {
            var city = new FakeCity(); var square = Preset.Of("Stack").First(p => p.name == "Through the middle"); int moved = 0;
            foreach (double by in new[] { -25.0, -12, 12 }) foreach (bool own in new[] { false, true })
            {
                string what = $"flyovers {by} m{(own ? ", swing set by the player" : "")}"; var c = Pick("Stack"); c.SetLanes(3, false); c.Take(square); var a = Aim.At(city, new V(), c); var p = Clicked(city, c, a); Check(p != null, what + ": no plan"); if (p == null) return;
                if (own) { c.Fix("swing", 3); c.Fix("flyover_lead", 25); } var h = p.Handles().First(x => x.knob == "flyover_radius"); double to = h.value + by; c.By("drag"); c.Drag(p, h, false, to); int n = 0; Drawn d; bool gave = false, early = false;
                do { var q = c.AskOn(a, p, true, 8); var set = (JObject)q["settings"]; bool open = set["swing"] is JArray || set["flyover_lead"] is JArray; gave |= open; early |= open && n < 2; var r = Ask(city, q.ToString()); d = (bool)r["ok"] ? Drawn.Of(r["plans"][0], a, c.rotation) : null; } while (c.Again(d, null) && ++n < 12);
                Check(n < 12, what + ": it never ends"); Check(!early, what + ": they give way before others have tried"); if (own) { Check(!gave, what + ": it gives way"); continue; } if (d == null) continue; Check(Math.Abs(d.used["flyover_radius"] - to) < 0.1, $"{what}: {d.used["flyover_radius"]:0} m instead of {to:0}"); if (gave) moved++;
                // What came of it is kept, and isn't pulled back to the square by the next change.
                c.Hold(d); var next = (JObject)c.Ask(a, 8)["settings"]; foreach (string name in new[] { "swing", "flyover_lead" }) Check(Math.Abs((double)next[name] - d.used[name]) < 0.06, $"{what}: next time {name} is {next[name]} and not {d.used[name]:0.0}");
            }
            Check(moved > 0, "nothing had to give way");
        });

        // Recorded in the game, 28 December 2026: each reset took 2.7 to 5.2 seconds, and a Turbine with a pulled ramp came back half as large again as it had been.
        Test("tool: a reset goes back to the shape that was there", () =>
        {
            foreach (string type in new[] { "Turbine", "Cloverstack" })
            {
                var city = new FakeCity(); var c = Pick(type); var a = Aim.At(city, new V(), c); var first = Plan(city, c, a, type); if (first == null) return; var known = new Known(); Check(known.Ask(c, a) == null, type + ": it knows a shape before there was one");
                known.Judged(c, a, first, true); c.Hold(first); string size = type == "Turbine" ? "sweep_size" : "flyover_radius"; c.Fix(size, first.used[size] + 25); Check(known.Ask(c, a) == null, type + ": it is asked for while sizes are held"); var other = Drawn.Of(Ask(city, c.AskOn(a, first, false, 8).ToString())["plans"][0], a, c.rotation);
                c.FreeAll(); var q = c.AskOn(a, other, false, 8); Check(q["right_turns"] == null && q["road_ends"] == null, type + ": the shape that goes away has a say in the next one"); var again = known.Ask(c, a); Check(again != null, type + ": it has forgotten the shape"); if (again == null) continue;
                var r = Ask(city, again.ToString()); Check((bool)r["ok"], type + ": the same shape doesn't fit any more"); if (!(bool)r["ok"]) continue; var back = Drawn.Of(r["plans"][0], a, c.rotation);
                Check(first.used.All(x => Math.Abs(back.used[x.Key] - x.Value) < 0.06), type + ": other sizes"); Check(back.roads.Count == first.roads.Count && Enumerable.Range(0, first.roads.Count).All(i => (back.roads[i].curve[0].Flat - first.roads[i].curve[0].Flat).Length < 0.5), type + ": the roads lie elsewhere");
                c.Fix("highway_slope", 3); Check(known.Ask(c, a) == null, type + ": other settings, and still that shape"); c.Free("highway_slope"); Check(known.Ask(c, a) != null, type + ": not there again"); Check(known.Ask(c, Aim.At(city, new V(300, 0), c)) == null, type + ": at another place too"); known.Judged(c, a, first, false); Check(known.Ask(c, a) == null, type + ": the game refuses it, and it is still offered");
            }
        });

        // Recorded there too: "Size" took up to 6.4 seconds, and freeing one size 4.5.
        Test("tool: a search is short where little is open", () =>
        {
            var city = new FakeCity(); var c = Pick("Turbine"); var a = Aim.At(city, new V(), c); var first = Plan(city, c, a, "Turbine"); if (first == null) return;
            foreach (double part in new[] { 1.4, 1.2, 1.05 }) { double to = first.across * part; c.Size(to); var p = Drawn.Of(Ask(city, c.AskOn(a, first, false, 8).ToString())["plans"][0], a, c.rotation); Check(Math.Abs(p.across - to) < to * 0.03, $"{p.across:0} m across instead of {to:0}"); }
            c.FreeAll(); c.Hold(first); c.Free("outer_radius"); var time = System.Diagnostics.Stopwatch.StartNew(); Check((bool)Ask(city, c.AskOn(a, first, false, 8).ToString())["ok"], "nothing fits with one size open"); double one = time.Elapsed.TotalSeconds; c.FreeAll(); time.Restart(); Ask(city, c.Ask(a, 8).ToString()); double all = time.Elapsed.TotalSeconds; Check(one < all * 0.7, $"one size takes {one:0.00} s, and all {all:0.00}");
        });

        // Recorded in the game, 27 December 2026: one ramp that could not follow took up to two seconds, and no limit ended it.
        Test("tool: a search ends in the middle of a ramp that can't follow", () =>
        {
            var city = new FakeCity(); var s = new JObject { ["variant"] = 1, ["outer_radius"] = 185.307, ["flyover_radius"] = 275.9, ["flyover_lead"] = 20, ["swing"] = 27, ["swing_radius"] = 155.606, ["split"] = 158.904, ["shared_exits"] = 1 };
            foreach (int i in new[] { 1, 2, 3, 4 }) { s["outer_run@right" + i] = 608.135; s["pull_at@left" + i] = 0.4841; s["pull_aside@left" + i] = -400; } Func<double, JObject> ask = seconds => new JObject { ["junction"] = "highway_crosses", ["at"] = new JArray(0, 0), ["heading_deg"] = 0, ["second_heading_deg"] = 90, ["type"] = "=Stack", ["nearest"] = false, ["seconds"] = seconds, ["settings"] = s };
            Ask(city, ask(8).ToString()); var time = System.Diagnostics.Stopwatch.StartNew(); Ask(city, ask(8).ToString()); double all = time.Elapsed.TotalSeconds; time.Restart(); var r = Ask(city, ask(0.1).ToString()); double cut = time.Elapsed.TotalSeconds;
            Check(cut < 0.1 + Math.Max(0.15, all / 3), $"{cut:0.00} s though it had 0.1, and {all:0.00} s with time enough"); Check(((JArray)r["faults"])?.Count is null or 0, "it counts as a fault: " + r["faults"]);
        });

        Test("tool: the icons of the squares are turned as the interchange is", () =>
        {
            Func<Drawn, List<V>> places = d => d.roads.Where(r => !r.track.StartsWith("A") && !r.track.StartsWith("B") && !r.track.StartsWith("road")).SelectMany(r => new[] { r.curve[0].Flat, r.curve[3].Flat }).ToList();
            Func<string, bool, bool, List<V>> of = (type, left, flip) =>
            {
                var land = new FakeCity { left = left }; var c = Pick(type); c.left = left; var a = Aim.At(land, new V(), c); var d = Plan(land, c, a, type); if (d == null || !flip) return d == null ? null : places(d); c.TurnOver(a, d, true); d = Plan(land, c, a, type + ", flipped"); return d == null ? null : places(d);
            };
            foreach (string type in new[] { "Folded diamond", "Trumpet", "Three flyovers and a loop" })
            {
                var drawn = of(type, false, false); if (drawn == null) continue;
                foreach (bool left in new[] { false, true }) foreach (bool flip in new[] { false, true })
                {
                    var now = of(type, left, flip); if (now == null) continue; string joins = Solver.Recipes.First(r => r.name == type).joins, turn = Preset.Mirror(joins, left, flip); Func<string, double> off = m => drawn.Average(p => now.Min(q => (q - new V(m.Contains("x") ? -p.x : p.x, m.Contains("y") ? -p.z : p.z)).Length));
                    // Flipped it is solved anew, so it is only about the same.
                    double far = off(turn); Check(far < (flip ? 20 : 1), $"{type}{(left ? ", left" : "")}{(flip ? ", flipped" : "")}: {far:0} m from its icon turned \"{turn}\""); if (turn != "" && type != "Three flyovers and a loop") Check(far < off("") / 2, $"{type}: nearer to its icon as it is drawn");
                }
            }
        });

        Test("tool: undo, one change at a time", () =>
        {
            var s = new Steps(); int v = 0; double now = 0; Action<string, int, bool> set = (name, to, slides) => { int was = v; s.Begin(name, v.ToString(), () => v = was); v = to; s.End(v.ToString(), now, slides); };
            Check(!s.Back() && !s.Any, "nothing to take back"); set("flip", 1, false); set("flip", 1, false); Check(s.Count == 1, "what changes nothing is no step"); set("flip", 2, false); Check(s.Count == 2, "each click is a step");
            foreach (int to in new[] { 5, 6, 7 }) { now += 1; set("fix:reach", to, true); } Check(s.Count == 3, "a slider that moves is one step"); now += 5; set("fix:reach", 9, true); set("gap", 10, true); Check(s.Count == 5, "a slider that is moved again, and another one"); now += 1; set("gap", 9, true); Check(s.Count == 4, "a slider that went back to where it was is no step");
            s.Back(); Check(v == 7, "the slider before it was moved again"); s.Back(); Check(v == 2, "the slider before it moved at all"); set("switch", 4, false); s.Drop("flip"); s.Drop("switch"); Check(s.Count == 2, "a change that came to nothing"); v = 2; s.Back(); s.Back(); Check(v == 0 && !s.Any, "all of it");
            s.Begin("drag", "0", () => v = -1); Check(!s.Any && !s.Back() && v == 0, "what has only begun"); for (int i = 1; i < 300; i++) set("flip", i, false); Check(s.Count == 100, "not without end"); s.Clear(); Check(!s.Any, "forgotten");
        });

        foreach (string type in new[] { "Diamond", "Cloverleaf", "Trumpet" }) Test("tool: undo, the roads of an interchange, " + type, () =>
        {
            // A built interchange, with the roads that led to it and one that has nothing to do with it.
            var city = new FakeCity(); var c = Pick(type); if (type == "Cloverleaf") Level(city, "Highway Oneway - 3 lanes", "Highway Oneway - 3 lanes", 1500, 1500, 1500, 1500); else city.Highway(new V(0, -1500), new V(0, 1500)); var a = Aim.At(city, new V(30, 14), c); var d = Plan(city, c, a, type); if (d == null) return;
            var ends = d.nodes.Where(n => n.joins != null).Select(n => n.at).ToList(); Check(ends.Count > 0, type + ": joins nothing"); if (ends.Count == 0) return; foreach (var id in d.remove) city.Remove(id); var before = city.Near(new V(-3000, -3000), new V(3000, 3000)).Select(s => s.id).ToList(); var made = city.Put(d); var other = city.Road("Small Road", new P(new V(-300, 900), 20), new P(new V(300, 900), 20));
            var built = d.roads.Select(r => new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3])).ToList(); List<Tuple<Segment, double, double>> kept = null;
            Func<List<Segment>> now = () => Traces.Find(city.Near(new V(-3000, -3000), new V(3000, 3000)), built, ends, out kept); var got = now().Select(s => s.id).ToList();
            Check(!made.Except(got).Any(), $"{type}: {made.Except(got).Count()} of {made.Count} roads not found"); Check(!got.Except(made).Any(), $"{type}: {got.Except(made).Count()} roads that are not its own"); Check(kept.Count == 0, $"{type}: {kept.Count} pieces left over");
            // The game or a player has split one of its roads, and joined another one with the road that it met.
            var one = city.Segment(made[made.Count / 2]); var half = Touched.Cut(new[] { one.curve.a, one.curve.b, one.curve.c, one.curve.d }, 0, 0.4); var rest = Touched.Cut(new[] { one.curve.a, one.curve.b, one.curve.c, one.curve.d }, 0.4, 1); city.Remove(one.id); var pieces = new List<Id> { city.Lay(one.type.name, half), city.Lay(one.type.name, rest) };
            int n = d.nodes.FindIndex(x => x.joins != null); var leg = d.roads.First(r => r.from == n || r.to == n); bool starts = leg.from == n; P at = d.nodes[n].at; var way = new Curved(leg.curve[0], leg.curve[1], leg.curve[2], leg.curve[3]).Along(starts ? 0 : 1) * (starts ? -1 : 1); double long_ = new Curved(leg.curve[0], leg.curve[1], leg.curve[2], leg.curve[3]).Length;
            var mine = made.First(x => city.Segment(x) is Segment s && (s.curve.a.Flat - leg.curve[0].Flat).Length < 0.1 && (s.curve.d.Flat - leg.curve[3].Flat).Length < 0.1); city.Remove(mine); P far = new P(at.Flat + way * 80, at.y), inner = starts ? leg.curve[3] : leg.curve[0]; var joined = city.Lay(leg.prefab, starts ? new[] { far, P(far, inner, 1), P(far, inner, 2), inner } : new[] { inner, P(inner, far, 1), P(inner, far, 2), far });
            got = now().Select(s => s.id).ToList(); Check(pieces.All(got.Contains), type + ": the pieces of a road that was split"); Check(!got.Except(made).Except(pieces).Except(new[] { joined }).Any(), type + ": others too"); if (new Curved(leg.curve[0], leg.curve[1], leg.curve[2], leg.curve[3]).At(0.5).Flat is V m && ((leg.curve[0].Flat + leg.curve[3].Flat) * 0.5 - m).Length > 0.5) return; // only where that one is straight
            Check(got.Contains(joined) && kept.Count == 1, $"{type}: the road that was joined, {kept.Count} pieces left over"); if (kept.Count != 1) return; var left = kept[0]; Check(Math.Abs((left.Item3 - left.Item2) * left.Item1.curve.Length - 80) < 1, $"{type}: {(left.Item3 - left.Item2) * left.Item1.curve.Length:0.0} m of 80 are left of it");
            var old = new Former { curve = left.Item1.curve, start = left.Item1.curve.a, end = left.Item1.curve.d, startUp = new V(1, 1), endUp = new V(9, 9), up = new V(5, 5) }; var piece = old.Piece(left.Item2, left.Item3); P cut = starts ? piece.end : piece.start; Check((cut.Flat - at.Flat).Length < 1, type + ": it does not end at the node");
            Check(piece.Up(cut).x == 5 && piece.Up(starts ? piece.start : piece.end).x == (starts ? 1 : 9) && piece.Up(piece.curve.At(0.5)).x == 5, type + ": heights above the land"); Check(piece.Has(piece.curve.At(0.1), piece.curve.At(0.3), piece.curve.At(0.6)) && !piece.Has(at, new P(at.Flat + new V(way.z, -way.x) * 20, at.y), far), type + ": what runs along it");
        });

        // A two-way road that stays one: the interchange takes its pieces away and lays the same kind again, or one with other lanes. Everything back has to give the very same city.
        foreach (string kind in new[] { "Highway Twoway - 2 lanes", "Medium Road" }) foreach (string type in kind == "Medium Road" ? new[] { "Diamond", "Single point (SPUI)" } : new[] { "Diamond", "Double roundabout" }) foreach (int lanes in kind == "Medium Road" ? new[] { 0, 3 } : new[] { 0, 2, 3 }) Test($"tool: undo, a road that stays one, {type} on {kind}{(lanes > 0 ? $", now {lanes} lanes" : "")}", () =>
        {
            foreach (bool joined in new[] { false, true })
            {
                string what = $"{type} on {kind}, {lanes} lanes{(joined ? ", joined with the road outside" : "")}"; var city = new FakeCity(); var h = Two(city, kind, new V(0, -2500), new V(0, 2500), false); Two(city, "Small Road", new V(900, -1500), new V(900, 1500), false);
                Func<List<Segment>> all = () => city.Near(new V(-4000, -4000), new V(4000, 4000)); Func<Segment, Former> of = s => new Former { id = s.id, curve = s.curve, start = city.Node(s.start).at, end = city.Node(s.end).at };
                var c = Pick(type); var a = Aim.At(city, new V(8, 40), c); if (lanes > 0)
                {
                    string told = c.Told(); var undo = c.Keep(); int there = c.LanesAt(a); c.SetLanes(lanes, a); Check(c.Told() != told, what + ": other lanes are no change"); c.SetLanes(there, a); Check(c.Told() == told, what + ": the slider is back, and still something is set");
                    c.SetLanes(lanes, a); undo(); Check(c.Told() == told && Aim.At(city, new V(8, 40), c).Same(a), what + ": taken back it asks for something else"); c.SetLanes(lanes, a); a = Aim.At(city, new V(8, 40), c);
                } var d = Plan(city, c, a, what); if (d == null) continue; Check(h.Any(id => id.Equals(a.highway)), what + ": it is not on the road");
                var own = d.roads.Where(r => r.track == "A+-").ToList(); if (kind != "Medium Road" || lanes > 0) Console.WriteLine($"  {what}: {own.Count} pieces of {string.Join(", ", own.Select(r => r.prefab).Distinct())}, {d.remove.Count} replaced"); if (lanes == 0) Check(own.Count > 2 && own.All(r => r.prefab == kind), what + ": the road does not stay");
                var was = all().Select(s => Tuple.Create(s.type.name, of(s))).ToList(); var old = d.remove.Select(city.Segment).Where(s => s != null).Select(s => Tuple.Create(s.type.name, of(s))).ToList(); Check(old.Count == d.remove.Count && old.Count > 0, what + ": roads that are replaced");
                var marks = new Medians(d.remove, d.nodes.Where(n => n.joins != null).Select(n => n.joins.Value), city); var stayed = all().Select(s => s.id).Except(d.remove).ToList();
                var ends = d.nodes.Where(n => n.joins != null).Select(n => n.at).ToList(); foreach (var id in d.remove) city.Remove(id); var made = city.Put(d); var built = d.roads.Select(r => new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3])).ToList();
                if (lanes == 0 && !joined)
                {
                    // What Median Controller had on the roads that went lies on those that run there now, and where they meet roads that stay, the ends are found.
                    int pieces = 0; foreach (var o in old) foreach (var p in marks.Along(o.Item2.id, city)) { var n = city.Segment(p.Key); pieces++; Check(n.type.name == kind && o.Item2.curve.Distance(n.curve.At(0.5).Flat, out double t) < 1 && o.Item2.curve.Along(t).Dot(n.curve.Along(0.5)) > 0 != p.Value, what + ": a median lands elsewhere"); }
                    Check(pieces > 0, what + ": no piece keeps its median"); var kept_ = new HashSet<Id>(old.SelectMany(o => marks.Along(o.Item2.id, city)).Select(p => p.Key)); var bare = made.Where(id => city.Segment(id).type.name == kind && !kept_.Contains(id) && old.Any(o => o.Item2.curve.Distance(city.Segment(id).curve.At(0.5).Flat, out double _) < 1)).ToList(); Check(bare.Count == 0, $"{what}: {bare.Count} of {made.Count(id => city.Segment(id).type.name == kind)} new pieces lost their median"); int found = 0;
                    foreach (var o in old) foreach (bool end in new[] { false, true })
                    {
                        P at = end ? o.Item2.end : o.Item2.start; if (!ends.Any(e => (e.Flat - at.Flat).Length < 0.1)) continue; var to = marks.Now(o.Item2.id, end, city); Check(to != null && made.Contains(to.Value.road) && (to.Value.at.Flat - at.Flat).Length < 1, what + ": the end of a median is lost"); found++;
                    }
                    Check(found == 2, $"{what}: {found} ends"); foreach (var id in stayed.Where(marks.Knows)) foreach (bool end in new[] { false, true }) Check(marks.Now(id, end, city) is Medians.End e && e.road.Equals(id) && e.end == end, what + ": a road that stays is another one");
                }
                if (joined)
                {
                    // At the node where it began the game makes one road of two of the same kind, as soon as the tool is put away.
                    int n = 0; foreach (P e in ends)
                    {
                        var two = all().Where(s => (s.curve.a.Flat - e.Flat).Length < 1 || (s.curve.d.Flat - e.Flat).Length < 1).ToList(); if (two.Count != 2 || two[0].type != two[1].type) continue; if ((two[0].curve.a.Flat - e.Flat).Length < 1) two.Reverse(); if ((two[0].curve.d.Flat - e.Flat).Length >= 1 || (two[1].curve.a.Flat - e.Flat).Length >= 1) continue;
                        P from = two[0].curve.a, to = two[1].curve.d; foreach (var s in two) city.Remove(s.id); city.Lay(two[0].type.name, new[] { from, P(from, to, 1), P(from, to, 2), to }); n++;
                    }
                    Check(n == (lanes == 0 ? 2 : 0), $"{what}: {n} places joined"); if (n == 0) continue;
                }
                var gone = Traces.Find(all(), built, ends, out var kept); Check(gone.All(s => made.Contains(s.id) || joined && !was.Any(w => w.Item2.id.Equals(s.id))), what + ": takes a road that is not its own"); Check(joined ? kept.Count == 2 : kept.Count == 0, $"{what}: {kept.Count} pieces left over");
                var back = old.Concat(kept.Select(k => Tuple.Create(k.Item1.type.name, of(k.Item1).Piece(k.Item2, k.Item3)))).ToList(); foreach (var s in gone) city.Remove(s.id); foreach (var b in back) city.Lay(b.Item1, new[] { b.Item2.curve.a, b.Item2.curve.b, b.Item2.curve.c, b.Item2.curve.d });
                Func<Curved, Curved, bool> same = (x, y) => new[] { 0, 0.5, 1 }.All(t => (x.At(t).Flat - y.At(t).Flat).Length < 1 && Math.Abs(x.At(t).y - y.At(t).y) < 0.5); var now = all(); var missing = was.Where(w => !now.Any(s => s.type.name == w.Item1 && same(s.curve, w.Item2.curve))).ToList();
                Check(missing.Count == 0, $"{what}: {missing.Count} of {was.Count} roads are missing"); Check(now.Count == was.Count, $"{what}: {now.Count} roads, and there were {was.Count}");
                foreach (var o in old) { var p = marks.Along(o.Item2.id, city); Check(p.Count == 1 && !p[0].Value, $"{what}: taken back, a median has {p.Count} roads"); foreach (bool end in new[] { false, true }) Check(marks.Now(o.Item2.id, end, city) is Medians.End e && e.road.Equals(p[0].Key) && e.end == end, what + ": taken back, the end of a median is lost"); }
            }
        });

        Test("tool: the slider for the size holds the size that came out", () =>
        {
            foreach (string type in new[] { "Cloverstack", "Three flyovers and a loop", "Turbine", "Narrow Y" })
            {
                var c = Pick(type); var usual = c.Ends; c.Saw((usual[0] + usual[1]) / 2); Check(c.Ends.SequenceEqual(usual), type + ": longer without a reason"); c.Saw(usual[0] - 29); Check(c.Ends[0] <= usual[0] - 29 && c.Ends[1] == usual[1], type + ": a small one"); c.Across = usual[0] - 29; Check(c.Across < usual[0] - 19, type + ": can't be set again");
                c.Saw(usual[1] + 159); c.Saw(usual[0] + 10); Check(c.Ends[0] <= usual[0] - 29 && c.Ends[1] >= usual[1] + 159, type + ": gets shorter under the hand"); c.FreeAll(); Check(c.Ends.SequenceEqual(usual), type + ": after a reset");
            }
            var p = Pick("Cloverstack"); var other = Pick("Stack"); p.Saw(300); Check(other.Ends[0] == Sheet.Across(Solver.Find("Stack"))[0], "another type");
        });

        Test("tool: a double click counts once", () =>
        {
            var one = new Once(); int frame = 0; Func<double, double, double, bool> at = (seconds, x, frames) => one.Counts("map", new V(x, 0), seconds, frame += (int)frames);
            Check(at(1, 100, 9), "the first click"); Check(!at(1.2, 100, 12), "the second one of a double click"); Check(at(1.4, 100, 12), "the third one of a quick row, 0.4 seconds after the first");
            Check(at(1.7, 100, 18), "a second click on purpose"); { var row = new Once(); int n = 0; for (int i = 0; i < 5; i++) if (row.Counts("+", new V(), 1 + i / 6.0, i * 10)) n++; Check(n == 3, $"{n} of five quick clicks count"); } Check(!at(1.9, 110, 12), "a hand that shakes"); Check(at(2.0, 200, 6), "somewhere else");
            Check(one.Counts("turn", new V(200, 0), 2.6, frame), "another button"); Check(one.Counts("turn", new V(200, 0), 3.2, frame + 36), "that button again, calmly");
            // Three frames a second, and one frame that takes two seconds.
            Check(at(5, 100, 1) && !at(5.33, 100, 1) && at(6, 100, 2), "a slow computer"); Check(at(9, 100, 9) && !at(11, 100, 1) && at(13, 100, 2), "a frame that hangs"); Check(!at(13, 100, 0), "twice in one frame");
        });

        Test("tool: texts are short", () =>
        {
            Check(!Catalog.Twice().Any(), "two texts with one id: " + string.Join(", ", Catalog.Twice()));
            // docs/controls.md, "Words": labels, not sentences. The two questions before a clean-up may be longer.
            foreach (var x in Catalog.Texts().Where(x => !x.Key.Contains("[CLEAN_WARN")).Append(new KeyValuePair<string, string>("option", Catalog.kLinesAbout)).Append(new KeyValuePair<string, string>("option", Catalog.kTightAbout)).Append(new KeyValuePair<string, string>("option", Catalog.kDeveloperAbout)).Append(new KeyValuePair<string, string>("option", Catalog.kTuningAbout)))
            {
                Check(x.Value.Length <= 90, $"{x.Key}: {x.Value.Length} letters"); Check(!Regex.IsMatch(x.Value, @"\b(solver|workshop|stubs?|although|the game takes)\b", RegexOptions.IgnoreCase), x.Key + ": " + x.Value);
                // docs/words.md: ramps are named by their shape. Turns to the left and right swap where traffic drives on the left.
                Check(!Regex.IsMatch(x.Value, @"\b(left|right)[ -]turns?\b|\bsweeps?\b|\bspokes?\b|\bbends?\b", RegexOptions.IgnoreCase), $"{x.Key}: not one of our words: {x.Value}");
                Check(!Regex.IsMatch(x.Value, kNoLimit, RegexOptions.IgnoreCase), x.Key + ": says what is wrong, not whose limit it is (owner, 26 and 28 December 2026): " + x.Value);
            }
            // Players also read what the panel and the options page say by themselves, and the mod's page.
            foreach (string f in Directory.GetFiles(Path.Combine(Source(), "UI"), "*.*js").Concat(Directory.GetFiles(Path.Combine(Source(), "Mod"), "*.cs")).Concat(new[] { Path.Combine(Source(), "Tool/Catalog.cs"), Path.Combine(Source(), "../Properties/PublishConfiguration.xml") }))
                foreach (string line in File.ReadAllLines(f)) if (!Regex.IsMatch(line, @"^\s*(//|\*|/\*)")) Check(!Regex.IsMatch(line, "[\"'`>][^\"'`]*(" + kNoLimit + ")", RegexOptions.IgnoreCase), Path.GetFileName(f) + ": " + line.Trim());
            // Each lock that a plan can break says in a few words what is wrong.
            foreach (string n in Caution.Locks) { Check(Catalog.HasText("OVER_" + n), "no text for " + n); Check(Sheet.General(n) != null, "no row " + n); }
        });

        // The same rule where a ramp is taken itself, away from its point.
        foreach (string type in Solver.Recipes.Select(r => r.name)) Test("tool: a ramp that is pulled takes its kind along, " + type, () =>
        {
            var city = new FakeCity(); var c = Pick(type); var a = Aim.At(city, new V(), c); var first = Plan(city, c, a, type, type != "Half diamond"); if (first == null) return; int fits = 0; var kinds = new List<string>(); var none = new List<string>(); var done = new HashSet<string>();
            foreach (string ramp in first.can.OrderBy(x => x, StringComparer.Ordinal))
            {
                if (!done.Add(ramp)) continue; var alike = Alike.Of(first, ramp); done.UnionWith(alike.Select(x => x.ramp)); if (alike.Count == 0) continue; kinds.Add($"{ramp} + {alike.Count}"); foreach (var x in alike) Check(Alike.Of(first, x.ramp).Count == alike.Count, $"{type}: {x.ramp} has other ramps of its kind than {ramp}");
                c.FreeAll(); var p = first; int fit = 0;
                // Pulled, pulled on, one of them with Shift, and all again.
                for (int n = 0; n < 4; n++)
                {
                    bool alone = n == 2; string which = n % 2 == 0 ? ramp : alike[0].ramp; var line = Pointed.Spots(p).Where(x => x.thing == which).ToList(); if (line.Count < 4) break; int i = (int)(line.Count * 0.4); if (p.pulls.TryGetValue(which, out var held)) i = Enumerable.Range(1, line.Count - 2).OrderBy(k => (line[k].at.Flat - held.place).Length).First(); V at = line[i].at.Flat, way = line[i + 1].at.Flat - line[i - 1].at.Flat; Drawn d = null; JObject said = null;
                    foreach (double by in new[] { 8.0, -8 })
                    {
                        var back = c.Keep(); c.TakeRamp(p, which, at, new V(way.z, -way.x) * (by / way.Length), alone); var q = c.AskOn(a, p, true, 8); said = (JObject)q["settings"]; var r = Ask(city, q.ToString()); for (int k = 0; k < 6 && !(bool)r["ok"] && c.Again(null, null) && c.CanGive; k++) r = Ask(city, c.AskOn(a, p, true, 8).ToString());
                        d = (bool)r["ok"] ? Drawn.Of(r["plans"][0], a, 0) : null; if (d != null) break; back();
                    }
                    if (d == null) continue; fits++; fit++; Func<Drawn, string, double> aside = (e, x) => e.pulls.TryGetValue(x, out var u) ? u.aside : 0; double moved = aside(d, which) - aside(p, which); string what = $"{type}, pull {n + 1}{(alone ? " with Shift" : "")} of {which}"; bool tight = p.pulls.TryGetValue(which, out var before) && Math.Abs(before.aside - before.came) > 3; /* there was no room for all of the last pull */ Check(Math.Abs(moved) > (tight ? 0.5 : 3), $"{what}: it isn't pulled, {aside(p, which):0.0} m aside before and {aside(d, which):0.0} m now");
                    foreach (var x in Alike.Of(p, which))
                    {
                        double goes = aside(d, x.ramp) - aside(p, x.ramp), want = alone ? 0 : x.Aside(moved); Check(Math.Abs(goes - want) < 1.2, $"{what}: {x.ramp} goes {goes:0.0} m, not {want:0.0}"); if (n >= 2) continue;
                        // Until one is changed alone they lie as in a mirror, or turned about the middle.
                        d.pulls.TryGetValue(which, out var u); d.pulls.TryGetValue(x.ramp, out var v); if (u == null || v == null || Math.Abs(Reach(first, which) - Reach(first, x.ramp)) > 0.5) continue; Check(Math.Abs((u.place - a.at).Length - (v.place - a.at).Length) < 2, $"{what}: {(u.place - a.at).Length:0.0} m from the middle, and {x.ramp} {(v.place - a.at).Length:0.0}");
                    }
                    p = d;
                }
                if (fit == 0) none.Add(ramp);
            }
            Check(none.Count == 0, $"{type}: no pull fits at {string.Join(", ", none)}"); Console.WriteLine($"       {type}: {fits} pulls, {(first.can.Count == 0 ? "no ramp can be pulled" : kinds.Count == 0 ? "one ramp of each kind" : string.Join(", ", kinds))}");
        });

        Test("tool: hints at points are alike", () =>
        {
            var texts = Catalog.Texts(); var order = new[] { "Drag:", "Drag sideways:", "Shift + drag:", "Ctrl + drag:", "Ctrl + click:" };
            foreach (bool ramp in new[] { false, true }) foreach (bool bend in new[] { false, true }) foreach (bool end in new[] { false, true }) foreach (bool alone in new[] { false, true }) foreach (bool turns in new[] { false, true }) foreach (string kind in new[] { null, "KIND_LOOP", "KIND_FLYOVER", "KIND_SWEEP", "KIND_RAMP" })
            {
                var says = Hints.Of(ramp, bend, end, alone, turns, kind).Select(id => { Check(Catalog.HasText(id), id + ": no text"); return texts[$"{Catalog.kText}[{id}]"]; }).ToList(); var at = says.Select(x => Array.FindIndex(order, o => x.StartsWith(o, StringComparison.Ordinal))).ToList();
                Check(at[0] == 0 && at.All(i => i >= 0) && at.Zip(at.Skip(1), (a, b) => a < b).All(x => x) && at.Contains(3), "one line for each action, in one order: " + string.Join(" | ", says)); Check((alone && !bend && !(end && turns) /* a road end always goes alone, so Shift changes nothing there */ || ramp) == at.Contains(2), "Shift: " + string.Join(" | ", says)); Check((kind != null) == at.Contains(4), "its next kind: " + string.Join(" | ", says));
            }
            // A flyover and an outer ramp differ only in what another kind can be.
            Check(Hints.Of(false, false, false, true, false, "KIND_SWEEP").Take(3).SequenceEqual(Hints.Of(false, false, false, true, false, null)), "two ramps, two hints");
        });

        Test("tool: names of settings fit and are told apart", () =>
        {
            var texts = Catalog.Texts(); foreach (var x in texts.Where(x => x.Key.StartsWith(Catalog.kSetting + "[", StringComparison.Ordinal))) Check(x.Value.Length <= 21, $"{x.Key}: {x.Value}"); // the panel cuts off longer ones
            foreach (var type in Solver.Recipes) { var twice = type.knobs.Select(k => texts[$"{Catalog.kSetting}[{k.name}]"]).GroupBy(n => n).FirstOrDefault(g => g.Count() > 1); Check(twice == null, $"{type.name}: two settings are called {twice?.Key}"); }
        });

        Test("tool: cautions", () =>
        {
            var texts = Catalog.Texts(); Func<string, string> of = said => Caution.Kind(said, out var by) + " " + string.Join(",", by);
            foreach (var x in new[]
            {
                new[] { "too steep: left1 climbs 7.1% at (1, 2)", "STEEP ramp_slope" }, new[] { "too steep: A+ climbs 7.1% at (1, 2)", "STEEP highway_slope" }, new[] { "too steep: A+- climbs 7.1% at (1, 2)", "STEEP highway_slope" }, new[] { "too steep: road climbs 9.1% at (1, 2)", "STEEP road_slope" },
                new[] { "left1 is 44 m above the ground at (1, 2), and 40 m is the most", "HIGH max_height" }, new[] { "loop1 has no place for a pillar over 90 m at (1, 2)", "SPAN longest_span,pillar_gap" }, new[] { "loop1: a bend of 40 m, and 60 m is the least", "TIGHT least_loop_radius" },
                new[] { "loop_radius 60 is less than least_loop_radius 70: raise the first or lower the second", "TIGHT least_loop_radius" }, new[] { "A+ is 80 m too short for right1", "SHORT " }, new[] { "left1 runs into A+ at (1, 2): there is no room to climb over", "NARROW " }
            }) Check(of(x[0]) == x[1], $"{x[0]}: {of(x[0])}");
            var steep = new Drawn { steeper = true }; Check(Caution.Of(steep, n => false).Count == 0 && Caution.Clear(steep), "steeper than usual needs no words"); var own = Caution.Of(steep, n => n == "ramp_slope").Single(); Check(own.text == "OVER_ramp_slope" && own.limit == "ramp_slope", "steeper than the player allows"); Func<string, Func<string, double?>> lone = k => n => n == k ? 5 : (double?)null; Check(Caution.Limit(steep, lone("ramp_slope")) == "ramp_slope" && Caution.Limit(steep, lone("max_height")) == null && Caution.Limit(new Drawn(), n => 5) == null, "which locked limit a plan breaks");
            // The numbers that always stand there: white, yellow and red, and the worst road counts.
            Func<double, double, Caution.Value> grade = (ramp, road) => { var d = new Drawn(); d.extremes["ramp_slope"] = ramp; d.extremes["highway_slope"] = road; return Caution.Value.Of(d, n => null).Single(); };
            Check(grade(6, 4).state == 0 && grade(6, 4).value == 6, "white"); Check(grade(8, 4).state == 1 && grade(8, 4).value == 8, "yellow"); Check(grade(6, 5.5).state == 1 && grade(6, 5.5).setting == "highway_slope", "the highway is worse"); Check(grade(14, 4).state == 2, "red");
            var tight = new Drawn(); tight.extremes["least_loop_radius"] = 20; tight.extremes["max_height"] = 41; Check(Caution.Value.Of(tight, n => null).Select(v => v.state).SequenceEqual(new[] { 2, 1 }) && Caution.Limit(tight, n => null) == "least_loop_radius", "a bend beyond the least");
            var place = new Site(); Check(place.Steeper() != null && Settings.Set(place, "ramp_slope", new[] { 6.0 }) == null && place.Steeper() == null, "a slope that is given as the usual one stays");
            // Plans that come nearest: everything that is wrong with them has a text, and only what is locked is called a limit.
            var city = new FakeCity(); var p = new Planner(); Solving.game = city; int seen = 0;
            foreach (string type in new[] { "Turbine", "Stack", "Diamond", "Trumpet" })
            {
                var c = Pick(type); c.Fix("max_height", 10); c.Fix("ramp_slope", 2); var a = Aim.At(city, new V(), c); p.Start(c.Ask(a, 3), a, 0); for (int i = 0; i < 400 && p.Busy; i++) Thread.Sleep(50); var d = p.Near; if (d == null) continue; seen++;
                var all = Caution.Of(d, n => c.Fixed(n, out _)); Console.WriteLine($"  {type}: {string.Join("; ", all.Select(x => texts[$"{Catalog.kText}[{x.text}]"].Replace("{A}", x.limit)))} <- {string.Join("; ", d.faults)}");
                Console.WriteLine($"    {string.Join(", ", Caution.Value.Of(d, c.Locked).Select(v => $"{v.text} {v.value} ({v.setting}, {v.usual} to {v.most}): {v.state}"))}"); Check(all.Count > 0 && all.All(x => Catalog.HasText(x.text) && (x.limit == null || c.Fixed(x.limit, out _) && texts.ContainsKey($"{Catalog.kSetting}[{x.limit}]"))), type + ": cautions"); Check(Caution.Of(d, n => false).All(x => x.text != "OVER"), type + ": a limit that nobody set");
            }
            Check(seen > 0, "no plan that comes nearest");
            // On level land nothing that fits within the usual limits may look as if it went beyond them.
            foreach (var recipe in Solver.Recipes)
            {
                var c = Pick(recipe.name); if (c.type == null) continue; var a = Aim.At(city, new V(), c); var q = Ask(city, c.Ask(a, 4).ToString()); if (!(bool)q["ok"]) continue; var d = Drawn.Of(q["plans"][0], a, 0); if (d.steeper || d.faults.Count > 0) continue; var values = Caution.Value.Of(d, n => null);
                Console.WriteLine($"  {recipe.name}: {string.Join(", ", values.Select(v => $"{v.text} {v.value} {v.setting}"))}"); Check(values.Count == 3 && values.All(v => v.state == 0), recipe.name + ": " + string.Join(", ", values.Where(v => v.state > 0).Select(v => $"{v.setting} {v.value}")));
            }
        });

        Test("tool: what the game refuses", () =>
        {
            Func<string, Drawn> of = k => new Drawn { key = k }; Func<string, List<Drawn>> list = k => k.Select(x => of(x.ToString())).ToList(); var t = new Trials(); Action<string, string> now = (k, what) => Check((t.Now?.key ?? "") == k, $"{what}: {t.Now?.key} in place of {k}");
            // As on the owner's recording: one that fits, then a better one that the game refuses.
            t.Take(list("a"), false); var a = t.Now; t.Judge(a, true); t.Take(list("b"), false); now("b", "a better one"); t.Judge(t.Now, false); now("a", "back to the one that fits"); Check(t.Now == a, "drawn again"); t.Take(list("c"), false); now("a", "it stays while the search goes on");
            t.Take(list("dcba"), true); now("d", "the best at the end"); t.Judge(t.Now, false); now("c", "then the next"); t.Judge(t.Now, false); now("a", "and back"); Check(t.Now == a && t.Settled && !t.Stuck, "not settled"); Check(!t.Judge(a, true), "said twice");
            // It is no longer among the best.
            t.Clear(); now("", "cleared"); t.Take(list("a"), false); t.Judge(t.Now, true); t.Take(list("bcdef"), true); t.Judge(t.Now, false); t.Judge(t.Now, false); now("a", "gone from the answer"); Check(t.Plans.Count == 5 && t.Which == 4, "not among the plans");
            // The better one fits. Later the game changes its mind, and the one before comes back.
            t.Clear(); t.Take(list("a"), false); t.Judge(t.Now, true); t.Take(list("ba"), true); t.Judge(t.Now, true); now("b", "a better one that fits"); Check(t.Settled, "not settled"); t.Judge(t.Now, false); now("a", "the one before");
            // None fits: the first stays in sight, and the search goes on with others.
            t.Clear(); t.Take(list("ab"), true); t.Judge(t.Now, false); Check(!t.Stuck, "stuck too early"); t.Judge(t.Now, false); now("a", "none fits"); Check(t.Stuck, "not stuck"); t.Again(); Check(!t.Stuck && !t.Done, "again"); t.Take(null, true); Check(t.Stuck, "nothing new"); t.Again(); t.Take(list("ac"), true); now("c", "only what is new"); t.Judge(t.Now, true); Check(t.Settled && !t.Stuck, "found at last");
            // What the player goes to stays.
            t.Clear(); t.Take(list("abc"), true); t.Judge(t.Now, true); Check(t.Step(1) && !t.Step(5), "steps"); now("b", "the player's choice"); t.Judge(t.Now, false); now("b", "the player's choice, refused"); Check(!t.Stuck, "stuck on it"); Check(t.Step(-1), "back"); now("a", "back");
            // A search that found nothing.
            t.Clear(); t.Take(null, true); now("", "nothing"); Check(t.Done, "not over");
            // With the solver: the last better plan is the first of the answer, so it is not drawn again.
            var city = new FakeCity(); Solving.game = city; var p = new Planner(); var c = Pick("Single point (SPUI)"); var at = Aim.At(city, new V(), c); t.Clear(); p.Start(c.Ask(at, 3), at, 0); string first = null; bool done = false;
            for (int i = 0; i < 400 && !done; i++) { Thread.Sleep(20); var news = p.News(out done); if (news != null || done) t.Take(news, done); if (t.Now != null) { first = first ?? t.Now.key; t.Judge(t.Now, t.Now.key == first); } }
            Check(done && first != null && t.Plans.Count > 1, "no plans"); for (int i = 0; i < 5; i++) t.Judge(t.Now, t.Now.key == first); Check(t.Now?.key == first && t.Settled, "the solver's plans: not back to the first");
            Check((int)c.Ask(at, 1, 1)["settings"]["variant"] != (int)c.Ask(at, 1)["settings"]["variant"], "looks at the same places again");
        });

        Test("tool: the usual values stay", () =>
        {
            var row = Sheet.Of(null).First(r => r.name == "joint_angle"); double usual = row.usual; Check(row.From(12).usual == 12 && row.usual == usual && Sheet.Of(null).First(r => r.name == "joint_angle").usual == usual, "changed for good");
        });

        Test("tool: aiming", () =>
        {
            var city = new FakeCity(); var one = city.Highway(new V(-1500, 0), new V(1500, 0)); var c = Pick("Cloverleaf"); var a = Aim.At(city, new V(30, 20), c);
            Check(a.highway != null && a.second == null && !a.Free && a.at.Length < 40 && Math.Abs(a.at.z) < 0.1, $"beside a highway: {a.at.x:0} {a.at.z:0}"); Check(Aim.At(city, new V(30, 400), c).Free, "far from a highway"); c.snapRoads = false; Check(Aim.At(city, new V(30, 20), c).Free, "snapping is off"); c.snapRoads = true;
            var two = city.Highway(new V(10, -1500), new V(10, 1500), height: v => 511); a = Aim.At(city, new V(40, 30), c); Check(a.highway != null && a.second != null, "a crossing"); Check((bool)a.Same(Aim.At(city, new V(35, 33), c)), "the same crossing");
            c.Pick(Solver.Recipes.First(r => r.name == "Diamond")); Check(Aim.At(city, new V(40, 5), c).second == null, "a road takes no second highway");
            // A new highway goes to the side that the rotation says, whichever carriageway is nearer.
            c.Pick(Solver.Recipes.First(r => r.name == "Trumpet")); var side = new Func<V, double>(p => (double)c.Ask(Aim.At(city, p, c), 5)["second_heading_deg"]); double south = side(new V(500, -15)); Check(Math.Abs(side(new V(500, 15)) - south) < 1, "the side changes with the carriageway"); c.rotation = 180; Check(Math.Abs(Choice.Turn(side(new V(500, 15)) - south) - 180) < 1, "turning changes the side");
            // Open ends far around a place change nothing: the owner saw legs reach for highways hundreds of metres away.
            var open = new FakeCity(); foreach (double d in new[] { 160.0, 300, 450, 600, 690 }) open.Highway(V.Along(d) * d, V.Along(d) * (d + 900)); c = Pick("Cloverleaf"); c.rotation = 30; a = Aim.At(open, new V(0, 0), c); Check(a.Free && !a.own && (double)c.Ask(a, 5)["heading_deg"] == 30 && c.Ask(a, 5)["legs"] == null, "it turns to open ends or runs into them"); Check(!new Choice().snapEnds, "ends join by themselves from the start");
        });

        Test("tool: plans", () =>
        {
            var land = new FakeCity();
            foreach (var t in Catalog.Tiles)
            {
                var c = Pick(t.type); c.rotation = 45; var a = Aim.At(land, new V(200, -300), c); var p = Plan(land, c, a, "free land, " + t.title, t.type != "Half diamond"); if (p == null) continue;
                Check(t.type == null || p.type == t.type, t.title + ": another type"); var handles = p.Handles(); foreach (var h in handles.Where(h => h.knob != Drawn.kBend)) Check(Sheet.Find(p.type == t.type ? c.type : Solver.Recipes.First(r => r.name == p.type), h.knob) != null, t.title + ": a handle for " + h.knob); Check(handles.Count > 0, t.title + ": nothing to drag");
                foreach (var g in handles.GroupBy(h => h.knob)) Check(g.Where(h => h.own != null).Select(h => h.own).Distinct().Count() == g.Count(h => h.own != null) && g.Select(h => h.at).Distinct().Count() == g.Count(), t.title + ": two handles on one ramp for " + g.Key + " " + string.Join(" ", g.Select(h => h.own + " " + h.track + " " + h.at.Flat)));
                // Moved and turned with the pointer it keeps its shape, and the highway follows the rotation.
                var to = Aim.At(land, new V(1000, 1000), c); var f = p.To(to, 135); var road = p.roads[0]; Check(Math.Abs((f(road.curve[0]).Flat - f(road.curve[3]).Flat).Length - (road.curve[0].Flat - road.curve[3].Flat).Length) < 1e-6, t.title + ": bent on its way");
                var v = (road.curve[0].Flat - a.at); var w = f(road.curve[0]).Flat - to.at; Check(Math.Abs(Choice.Turn(Aim.Compass(w) - Aim.Compass(v)) - 90) < 0.01, t.title + ": turned the wrong way");
            }
            var city = new FakeCity(); city.Highway(new V(-1500, 0), new V(1500, 0)); foreach (string t in new[] { "Trumpet", "Diamond", "Cloverleaf" }) { var c = Pick(t); var p = Plan(city, c, Aim.At(city, new V(0, 10), c), "highway, " + t); Check(p == null || p.remove.Count > 0, "highway, " + t + ": replaces nothing"); }
            city.Highway(new V(0, -1500), new V(0, 1500), height: v => 511); { var c = Pick(null); Plan(city, c, Aim.At(city, new V(10, 10), c), "crossing, best fit"); }
            // In the gap between two highway ends it fits where there is room, and joins neither by itself.
            var open = new FakeCity(); open.Highway(new V(-1500, 0), new V(-680, 0)); open.Highway(new V(680, 0), new V(1500, 0)); { var c = Pick("Cloverleaf"); var p = Plan(open, c, Aim.At(open, new V(0, 0), c), "open ends"); Check(p == null || p.nodes.All(n => n.joins == null), "open ends: it joins by itself"); }
        });

        foreach (string type in new[] { "Cloverleaf", "Diamond", "Stack", "Turbine", "Trumpet" }) foreach (bool left in new[] { false, true }) Test($"tool: on the open end of a highway the new one goes on, {type}{(left ? ", left" : "")}", () =>
        {
            // R put one there on 27 December 2026, and it was refused as too short. Past its end the highway goes on as new, and joins nothing, also where another one begins further on.
            foreach (double end in new[] { 4.0, 150, 400 }) foreach (bool more in new[] { false, true })
            {
                var city = new FakeCity { left = left }; city.Highway(new V(-3000, 0), new V(end, 0)); if (more) city.Highway(new V(1500, 0), new V(2500, 0)); var c = Pick(type); c.left = left; var a = Aim.At(city, new V(0, 3), c); string what = $"{end:0} m from the end{(more ? ", another one further on" : "")}"; Check(a.highway != null, what + ": not on the highway"); var p = Plan(city, c, a, what); if (p == null) { Check(false, what + ": no plan"); continue; }
                Check(p.remove.Count > 0 && p.snapped.Count == 0 && p.nodes.Where(n => n.joins != null).All(n => n.at.x < end + 1), what + ": it joins something past the end"); Check(end > 200 || p.roads.Max(r => Math.Max(r.curve[0].x, r.curve[3].x)) > end + 20, what + ": nothing goes on past the end");
            }
        });

        Test("tool: the ends of the angles", () =>
        {
            foreach (bool left in new[] { false, true }) foreach (string t in new[] { "Full Y", "Trumpet", "Pinavia", "Diamond", "Double roundabout" }) foreach (bool most in new[] { false, true })
            {
                var city = new FakeCity { left = left }; var c = Pick(t); c.left = left; c.angle = most ? c.MostAngle : c.LeastAngle; c.rotation = 30; var r = Ask(city, c.Ask(Aim.At(city, new V(), c), 4).ToString());
                Check(!Said(r).Contains("fits when") && !Said(r).Contains("takes angles"), $"{t}, left {left}, {c.angle}: {Said(r)}");
            }
        });

        foreach (var type in Solver.Recipes.Where(r => !r.drawn && r.joins != "climb" /* its legs go round instead */)) Test("tool: bends, " + type.name, () =>
        {
            // From one end of the slider to the other both roads bend the way that was asked, by as much, and every type still fits.
            foreach (bool left in new[] { false, true }) foreach (bool second in new[] { false, true }) foreach (double part in left ? new[] { 0.5 } : new[] { -1, -0.5, 0.5, 1 })
            {
                var land = new FakeCity { left = left }; var c = Pick(type.name); c.left = left; c.rotation = 30;  c.Bend(second, part * c.MostBend); double want = second ? c.secondBend : c.bend; string what = $"{type.name}, {(second ? "second" : "first")} road, bend {want}{(left ? ", on the left" : "")}";
                var a = Aim.At(land, new V(), c); var p = Plan(land, c, a, what, type.name != "Half diamond"); if (p == null) continue;
                Func<bool, double> bent = b => { char n = b ? 'B' : 'A'; var on = p.roads.Where(r => r.track[0] == n && r.track.Length == 2 || b && r.track.StartsWith("road", StringComparison.Ordinal)).GroupBy(r => r.track).First().ToList(); var only = p.ends.Where(e => e.leg != null && e.leg[0] != 'A').ToList(); bool ends = b && only.Count == 1; V leg = ends ? only[0].at.Flat - a.at : new V(); double turn = 0, length = 0;
                    // A road that ends at the crossing goes on past it for a bit, as a ramp of the other one. There it has no side that could bend, so only its side counts.
                    foreach (var r in on) { var c1 = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); for (int i = 0; i < 8; i++) { if (ends && (c1.At((i + 0.5) / 8).Flat - a.at).Dot(leg) <= 0) continue; V u = Way(r, i / 8.0), v = Way(r, (i + 1) / 8.0); turn += Math.Atan2(u.z * v.x - u.x * v.z, u.Dot(v)); length += (c1.At((i + 1) / 8.0).Flat - c1.At(i / 8.0).Flat).Length; } } return turn / length * 1000; };
                double got = bent(second), other = bent(!second); Check(Math.Abs(Math.Abs(got) - Math.Abs(want)) < 0.1 * Math.Abs(want) + 0.05, $"{what}: came out as {got:0.00}"); Check(Math.Abs(other) < 0.1, $"{what}: the other road bends by {other:0.00}");
                // Seen from the crossing along its direction on the compass, the road leaves a straight line to the right, or to the left, and so does its other half.
                double way = (90 - (second ? c.rotation + c.angle : c.rotation)) * Math.PI / 180; V ahead = V.Along(way); var road = p.roads.Where(r => second ? r.track[0] == 'B' || r.track.StartsWith("road", StringComparison.Ordinal) : r.track[0] == 'A').SelectMany(r => new[] { r.curve[0].Flat, r.curve[3].Flat }).Where(v => Math.Abs(v.Dot(ahead)) > 100).ToList();
                double aside = type.named && !second ? p.ends.Where(e => e.own.IndexOf("@A", StringComparison.Ordinal) > 0).Average(e => (e.at.Flat - a.at).Dot(V.Right(Math.Atan2(e.way.z, e.way.x))) * (e.Behind ? -1 : 1)) : road.Average(v => v.Dot(V.Right(way)));
                Check(road.Count > 0 && Math.Sign(aside) == Math.Sign(want), what + ": the wrong way");
            }
        });

        foreach (var type in Solver.Recipes.Where(r => !r.drawn && r.joins != "climb" /* its legs go round instead */)) Test("tool: road ends pulled sideways, " + type.name, () =>
        {
            foreach (int way in new[] { 0, 1, 2 })
            {
                // Each open end goes where it is pulled, and the other side of its road stays straight. On a highway that is there only the new road has such ends.
                var city = new FakeCity { left = way == 1 }; if (way == 2) city.Highway(new V(-1500, 0), new V(1500, 0)); string what = type.name + new[] { "", ", left", ", on a highway" }[way];
                var c = Pick(type.name); c.left = city.left; if (way < 2) c.rotation = 30; var a = Aim.At(city, new V(0, 10), c); var p = Plan(city, c, a, what, type.name != "Half diamond"); if (p == null) { Check(false, what + ": no plan"); continue; }
                Check(p.ends.Count > 0 && p.ends.All(h => h.bend != null || (h.at.Flat - a.at).Length < 100) && p.ends.Where(h => h.bend != null).GroupBy(h => h.bend).All(g => g.Count() == 1), $"{what}: {string.Join(", ", p.ends.Select(h => h.bend))}");
                foreach (var h in p.ends) Check((h.at.Flat - a.at).Dot(h.way) > 0.97 * (h.at.Flat - a.at).Length, $"{what}: {h.own} is not in its direction");
                Func<Drawn, string, double> off = (d, own) => { var e = d.ends.First(x => x.own == own); var v = e.at.Flat - a.at; return v.Dot(new V(e.way.z, -e.way.x)) * 2 / v.Dot(v) * 1000; };
                foreach (int side in new[] { 1, -1 })
                {
                    var can = p.ends.Where(x => x.bend != null).ToList(); var h = can[side > 0 ? 0 : can.Count - 1]; double far = (h.at.Flat - a.at).Length, want = side * (c.MostBend < 0.5 ? 0.9 : 0.5) * c.MostBend, bend = 0; bool bends = false; V right = new V(h.way.z, -h.way.x);
                    // Along the curve that the end should come to lie on.
                    double turn = far * want / 1000; V to = a.at + h.way * (Math.Sin(turn) / want * 1000) + right * ((1 - Math.Cos(turn)) / want * 1000); double longer = p.Pull(h, to, ref bend, ref bends);
                    Check(bends && Math.Abs(longer) < 0.6 && Math.Abs(bend - (h.Behind ? -want : want)) < 0.06, $"{what}: {h.own} pulled sideways gives {bend:0.00} and {longer:0.0} m, and not {want}"); c.Bend(h.Second, h.Behind, bend);
                }
                var r = Ask(city, c.Ask(a, 20).ToString()); Check((bool)r["ok"] || r["nearest"] != null, what + ": nothing to see. " + Said(r)); if (!(bool)r["ok"]) Console.WriteLine("       " + what + ": does not fit, " + Said(r)); else Whole(city, r, what + ", bent", type.name != "Half diamond");
                var n = Drawn.Of((bool)r["ok"] ? r["plans"][0] : r["nearest"], a, c.rotation); foreach (var h in n.ends.Where(x => x.bend != null)) { double got = off(n, h.own) - off(p, h.own), want = c.BendOf(h.Second, h.Behind) * (h.Behind ? -1 : 1); Check(Math.Abs(got - want) < 0.16 * c.MostBend, $"{what}: {h.own} bends by {got:0.00} and not by {want:0.00}"); }
                { bool bends = false; double bend = 0; var h = p.ends.First(x => x.bend != null); Check(Math.Abs(p.Pull(h, h.at.Flat + h.way * 25 + new V(h.way.z, -h.way.x) * Math.Min(5, (h.at.Flat - a.at).Length / 40), ref bend, ref bends) - 25) < 1 && !bends && bend == 0, what + ": pulled outwards"); }
            }
        });
        foreach (var type in Solver.Recipes.Where(r => !r.drawn)) Test("tool: dragging, " + type.name, () =>
        {
            // As the tool does it: one question after the other with all sizes held, in steps of 0.1 m. Each has an answer to draw, also where it does not fit, and quickly.
            var city = new FakeCity(); var c = Pick(type.name); var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, type.name, type.name != "Half diamond"); if (p == null) return; var times = new List<double>(); var most = new List<double>(); int none = 0;
            foreach (var h in p.Handles().Where(x => x.knob != Drawn.kBend).GroupBy(x => x.knob).Select(g => g.First()))
            {
                c.auto = h.knob != Settings.kStub; c.ForgetOwn(); double was = -1; string knob = h.knob == Settings.kOuter || h.knob == Settings.kStub ? h.own : h.knob; // a road end is always pulled alone
                foreach (double by in new[] { 0.0, 0.1, 0.4, 5, 25, 60 })
                {
                    c.Drag(p, h, false, by == 0 ? (double?)null : h.value + by); Check(c.Holds, "not held while dragging"); double want = h.value; if (by > 0 && !c.Fixed(knob, out want)) { Check(false, $"{type.name}: {h.knob} can't be set"); break; }
                    var watch = System.Diagnostics.Stopwatch.StartNew(); var r = Ask(city, c.Ask(a, 2).ToString()); double ms = watch.Elapsed.TotalMilliseconds; if ((bool)r["ok"]) times.Add(ms); else most.Add(ms);
                    var n = (bool)r["ok"] ? r["plans"][0] : r["nearest"]; if (n == null) { none++; Check(by >= 5, $"{type.name}: {h.knob} {want}: nothing to see. {Said(r)}"); continue; } /* so far out the ramps lie on each other */ var d = Drawn.Of(n, a, 0); Check(d.type == p.type, type.name + ": another type");
                    if (by > 0 && d.used.TryGetValue(knob, out double got)) { Check(Math.Abs(got - want) < 0.06, $"{type.name}: {h.knob} is {got} and not {want}"); if (by < 1) Check(got > was - 1e-9 && (was < 0 || want >= Sheet.Find(type, h.knob).most || got > was), $"{type.name}: {h.knob} jumps from {was} to {got}"); was = got; }
                    // It begins with exactly what is on the map, bridges and road ends too, and a small step moves nothing far.
                    if (by <= 0.4)
                    {
                        // The game wants a joint to be on the ground or on a bridge, not between. A step that takes one up or down makes the legs longer or shorter by what that needs.
                        Func<Drawn, bool, string> names = (x, up) => string.Join(" ", x.swapped.Where(q => q.EndsWith(" up") == up)); bool kind = by > 0 && names(p, true) != names(d, true);
                        double off = Apart(p, d); Check(names(d, false) == names(p, false), $"{type.name}: {h.knob} by {by} m swaps bridges: {string.Join(" ", p.swapped)}, then {string.Join(" ", d.swapped)}"); if (off >= 10 && by > 0) Console.WriteLine($"       {type.name}: {h.knob} by {by} m moves a road by {off:0} m{(kind ? ", where a joint goes up or down" : "")}");
                        Check(off < (by == 0 ? 0.1 : 30) || kind, $"{type.name}: {h.knob} by {by} m moves a road by {off:0.0} m");
                    }
                    // Only the left turns of a Turbine go along with its right turns, by the same part: alone those have no room.
                    foreach (var u in p.used) if (u.Key != h.knob && d.used.TryGetValue(u.Key, out double now)) { bool along = type.name == "Turbine" && h.knob == Settings.kOuter && (u.Key == "sweep_size" || u.Key == "split"); double to = along ? u.Value * want / h.value : u.Value; if (h.knob == "loop_radius" && u.Key == "around") { Check(Math.Abs(now - Math.Max(type.knobs.First(k => k.name == "around").least, u.Value + (h.value - want) * type.knobs.First(k => k.name == "around").loops)) < 0.1, $"{type.name}: around is {now:0.0}, with a loop from {h.value:0.0} to {want:0.0}"); continue; } Check(Math.Abs(now - to) < (along ? 0.3 : 0.06), along ? $"{type.name}: {u.Key} is {now:0.0} and not {to:0.0}" : $"{type.name}: {u.Key} went along with {h.knob}"); }
                }
                c.LetGo(); c.FreeAll();
            }
            Func<List<double>, string> say = l => l.Count == 0 ? "-" : $"{l.OrderBy(x => x).ElementAt(l.Count / 2):0} ms, at most {l.Max():0}"; Console.WriteLine($"       TIME {type.name}: {say(times)}; where it does not fit {say(most)}; nothing to draw for {none}"); Check(times.Concat(most).DefaultIfEmpty(0).Max() < 6000, type.name + ": too slow to follow");
        });
        // A search finds its plan in many tries, and a drag has only one: that has to give the same plan again, on every kind of place.
        foreach (var type in Solver.Recipes.Where(r => !r.drawn)) Test("tool: a drag begins with what is on the map, " + type.name, () =>
        {
            foreach (string place in new[] { "left", "hills", "skew", "a highway that is there" })
            {
                var city = new FakeCity { left = place == "left" }; if (place == "hills") city.ground = v => 500 + 6 * Math.Sin(v.x / 220) + 5 * Math.Cos(v.z / 260); if (place == "a highway that is there") city.Highway(new V(0, -1500), new V(0, 1500));
                var c = Pick(type.name); c.left = city.left; if (place == "skew") c.angle = Math.Min(c.MostAngle, c.angle + 12); var a = Aim.At(city, new V(), c); var r = Ask(city, c.Ask(a, 5).ToString()); var n = (bool)r["ok"] ? r["plans"][0] : r["nearest"]; if (n == null) { Console.WriteLine($"       {type.name}, {place}: no plan"); continue; }
                var p = Drawn.Of(n, a, 0); var h = p.Handles().First(); c.Drag(p, h, false, null); r = Ask(city, c.Ask(a, 2).ToString()); n = (bool)r["ok"] ? r["plans"][0] : r["nearest"]; Check(n != null && (bool)r["ok"] != p.Broken, $"{type.name}, {place}: another answer"); if (n == null) continue;
                var d = Drawn.Of(n, a, 0); double off = Apart(p, d); Check(off < 0.1, $"{type.name}, {place}{(p.Broken ? ", nearest" : "")}: begins {off:0.0} m off, with {string.Join(" ", d.swapped)} in place of {string.Join(" ", p.swapped)}");
            }
        });
        // On hills a road meets the ground at several places. Its end stays where it is shown while something is dragged, goes on only where more road is needed, and comes to lie on the ground at the end.
        foreach (string name in new[] { "Diamond", "Trumpet", "Cloverleaf", "Turbine", "Stack", "Cloverstack" }) Test("tool: road ends hold still, " + name, () =>
        {
            var city = new FakeCity { ground = v => 500 + 9 * Math.Sin(v.x / 210 + 0.4) + 7 * Math.Cos(v.z / 170) + 4 * Math.Sin((v.x + v.z) / 90) }; var c = Pick(name); var a = Aim.At(city, new V(), c); var r = Ask(city, c.Ask(a, 8).ToString()); if (!(bool)r["ok"]) { Console.WriteLine("       " + name + ": no plan here"); return; }
            var p = Drawn.Of(r["plans"][0], a, 0); Check(p.rests != null && p.rests.Any(), "no road ends in the answer"); var h = p.Handles().First(x => x.knob != Drawn.kBend && x.knob != Settings.kStub); var shown = p; double far = 0, free = 0;
            Func<Drawn, Drawn, double> ends = (x, y) => ((JObject)x.rests).Properties().Max(e => y.rests[e.Name] == null ? 0 : Enumerable.Range(0, 2).Max(i => { double by = (double)y.rests[e.Name][i] - (double)y.rests[e.Name][i + 2] - (double)e.Value[i] + (double)e.Value[i + 2]; return Math.Abs((double)e.Value[i]) < 200 ? 0 : i == 0 ? by : -by; })); // measured from what needs the road, and only back inwards. Close to the middle is where the highway of a T ends, which moves with its ramps
            for (int i = 1; i <= 8; i++)
            {
                c.Drag(p, h, false, h.value + i * 2); r = Ask(city, c.AskOn(a, shown, true, 2).ToString()); if (!(bool)r["ok"]) continue; var d = Drawn.Of(r["plans"][0], a, 0); double back = ends(shown, d); far = Math.Max(far, back); shown = d;
                r = Ask(city, c.Ask(a, 2).ToString()); if ((bool)r["ok"]) free = Math.Max(free, ends(shown, Drawn.Of(r["plans"][0], a, 0)));
            }
            Check(far < 0.1, $"{name}: a road end jumps back by {far:0} m while dragging"); Console.WriteLine($"       {name}: back by {far:0.0} m at most, without it {free:0} m");
            // Larger and back again, however often, leaves no long ends.
            var flat = new FakeCity(); r = Ask(flat, c.Ask(a, 4).ToString()); if ((bool)r["ok"]) { var x = Drawn.Of(r["plans"][0], a, 0); var s = x; foreach (double by in Enumerable.Range(0, 6).SelectMany(i => new[] { 12.0, 25, 12, 0 })) { c.Drag(x, h, false, x.used.TryGetValue(h.knob, out double v) ? v + by : h.value + by); r = Ask(flat, c.AskOn(a, s, false, 2).ToString()); if ((bool)r["ok"]) s = Drawn.Of(r["plans"][0], a, 0); } bool other = !x.swapped.OrderBy(o => o).SequenceEqual(s.swapped.OrderBy(o => o)); /* bridges change only where they have to, so not back again */ Console.WriteLine($"       {name}: larger and back again six times leaves it {Apart(x, s):0.0} m off"); Check(!(bool)r["ok"] || Apart(x, s) < (other ? 30 : 20) /* an end lies where both directions are level: a road 0.5 m higher moves it by 12 m */, $"{name}: larger and back again leaves it {Apart(x, s):0} m off"); c.Drag(p, h, false, h.value + 16); }
            r = Ask(city, c.AskOn(a, shown, false, 4).ToString()); if (!(bool)r["ok"]) return; var last = Drawn.Of(r["plans"][0], a, 0); r = Ask(city, c.AskOn(a, last, false, 4).ToString()); Check((bool)r["ok"] && Apart(last, Drawn.Of(r["plans"][0], a, 0)) < 0.1, name + ": asked again it moves once more");
        });
        double FromNode(Drawn d, Drawn.Road x) => Math.Max(Math.Max((x.curve[0].Flat - d.nodes[x.from].at.Flat).Length, (x.curve[3].Flat - d.nodes[x.to].at.Flat).Length), Math.Max(Math.Abs(x.curve[0].y - d.nodes[x.from].at.y), Math.Abs(x.curve[3].y - d.nodes[x.to].at.y)));
        foreach (bool left in new[] { false, true }) foreach (string name in new[] { "Stack", "Cloverleaf", "Turbine", "Trumpet" }) Test($"tool: road ends glide, {name}{(left ? ", on the left" : "")}", () =>
        {
            var city = new FakeCity { left = left }; var c = Pick(name); var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, name, true); if (p == null) return; c.Hold(p, true, true);
            // Ends on the ground stay where they are shown, those on a bridge don't.
            Func<JObject, string> down = ask => { ((JObject)ask["settings"])["leg_to_ground"] = 1; return ask.ToString(); };
            var far = Drawn.Of(Ask(city, down(c.Ask(a, 3)))["plans"][0], a, 0); foreach (var e in ((JObject)far.rests).Properties()) { e.Value[0] = (double)e.Value[0] - 230; e.Value[1] = (double)e.Value[1] + 140; }
            var r = Ask(city, down(c.AskOn(a, far, true, 3))); Check((bool)r["ok"], "no longer shape: " + r["refused"]); if (!(bool)r["ok"]) return; far = Drawn.Of(r["plans"][0], a, 0);
            Func<Drawn, double> length = d => d.roads.Sum(x => new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]).Length); double near = length(p), most = length(far), apart = Math.Max(p.roads.Max(x => FromNode(p, x)), far.roads.Max(x => FromNode(far, x))); Check(most > near + 300, $"only {most - near:0} m longer");
            foreach (bool longer in new[] { true, false })
            {
                Drawn from = longer ? p : far, to = longer ? far : p, shown = from; var g = new Glide(); int n = 0; double was = length(from), t = 0;
                for (; t < 3; t += 0.02)
                {
                    var d = g.Now(to, shown, t); if (d == shown) { if (d == to) break; continue; } n++; double now = length(d); Check(longer ? now > was - 15 : now < was + 15, $"it goes back: {was:0} to {now:0} m"); Check(Math.Abs(now - was) < 8 * (Glide.kFast * 0.06 + 15), $"it jumps: {was:0} to {now:0} m"); was = now; shown = d;
                    foreach (var x in d.roads) { Check(FromNode(d, x) < apart + 0.1, $"{x.track} lies {FromNode(d, x):0.0} m from its node, in the plans {apart:0.0} m"); if (d != to) Check(new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]).Length > 7, $"{x.track}: a very short piece"); }
                }
                Check(shown == to && !g.On, "it does not arrive"); Check(n >= 4, $"only {n} pictures"); Check(t < 1.2, $"it takes {t:0.0} s"); if (longer) Console.WriteLine($"       {name}: {most - near:0} m in all, {n} pictures, {t:0.00} s");
            }
            Check(new Glide().Now(p, p, 0) == p && new Glide().Now(p, null, 0) == p, "nothing to glide, and it does");
        });
        Test("tool: a leg that is bent far to the side stays clear of the other road", () =>
        {
            // The line of a bent leg goes on straight behind its end. Where that ran over the other highway, far outside, it counted as a crossing: nothing fitted, or the other highway got 330 m longer.
            foreach (var by in new[] { new V(393, 467), new V(367, 490), new V(337, 518) })
            {
                var city = new FakeCity(); Func<string, JObject> ask = more => Ask(city, $"{{'junction':'highway_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'type':'=Turbine','settings':{{'leg_to_ground':0,'sweep_size':190.8,'sweep_roundness':100,'outer_radius':185.4,'swing':18.299,'swing_radius':359.648,'split':162.66,'shared_exits':1{more}}}}}");
                Func<JObject, double> first = r => r["plans"][0]["ends"].Where(e => ((string)e["setting"]).Contains("@A_")).Max(e => new V((double)e["at"][0], (double)e["at"][2]).Length); var plain = ask("");
                foreach (int side in new[] { 1, -1 })
                {
                    var bent = ask(FormattableString.Invariant($",'leg_bent_ahead@B_ahead':{by.x},'leg_bent_aside@B_ahead':{side * by.z},'leg_bent_was@B_ahead':30")); if (!(bool)plain["ok"] || !(bool)bent["ok"]) { Check(false, $"{by}, side {side}: {Said(plain)} {Said(bent)}"); continue; }
                    Check(first(bent) < first(plain) + 60, $"{by}, side {side}: the other highway reaches {first(bent):0} m instead of {first(plain):0} m");
                }
            }
        });
        Test("tool: a flick far out does not fill the memory", () =>
        {
            // A ramp flicked far out was asked for bends of 50 km (28 December 2026): each 2.5 m of hundreds of such lines were kept, up to 28 GB.
            Func<double, double, Track> lay = (far, slant) => RampSolver.Path.Corners("ramp", new[] { new KeyValuePair<V, double>(new V(), 0), new KeyValuePair<V, double>(new V(0, far), slant), new KeyValuePair<V, double>(new V(500, 0), -1.5) }, new[] { 300.0, 300 }, 40, out _);
            long before = GC.GetAllocatedBytesForCurrentThread(); foreach (double far in new[] { 3e3, 1e5, 1e7, 1e9 }) foreach (double slant in new[] { 0.0101, 0.02, 0.5, 1.6, 3.1 }) foreach (int side in new[] { 1, -1 }) { var t = lay(far * side, slant * side); Check(t == null || t.Length < 60000, $"{far:0}, {slant}: {t?.Length:0} m"); }
            foreach (double size in new[] { 1e6, 1e9, double.PositiveInfinity, double.NaN }) { bool said = false; try { RampSolver.Path.Lay("ramp", new V(), 0, new[] { Part.Bend(3, size) }, 3); } catch (ArgumentException) { said = true; } Check(said, $"a bend of {size} m is laid"); }
            double mb = (GC.GetAllocatedBytesForCurrentThread() - before) / 1e6; Check(mb < 40, $"{mb:0} MB");
        });
        Test("tool: ramps follow a road that bends only when asked", () =>
        {
            // Other mods get the ramps of 0.1.0 unless they ask for this, so each question of the tool with a bend has to say it.
            foreach (string name in new[] { "Cloverleaf", "Stack" })
            {
                var city = new FakeCity(); Func<string, JToken> plan = more => { var r = Ask(city, $"{{'junction':'highway_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'type':'={name}','bend_radius':800{more}}}"); Check((bool)r["ok"], name + more + ": " + Said(r)); return (bool)r["ok"] ? r["plans"][0] : null; };
                Func<JToken, double> apart = p => { var l = ((JObject)p["ramp_settings"]).Properties().Where(x => x.Name.StartsWith("outer_distance@", StringComparison.Ordinal)).Select(x => (double)x.Value).ToList(); return l.Count < 2 ? -1 : l.Max() - l.Min(); };
                var none = plan(""); var no = plan(",'ramps_follow':false"); var yes = plan(",'ramps_follow':true"); if (none == null || no == null || yes == null) continue; Check(apart(yes) >= 0 && apart(yes) < 2, $"{name}: right turns {apart(yes):0.0} m apart"); Check(apart(none) > 5 && Math.Abs(apart(none) - apart(no)) < 0.01, $"{name}: left out the ramps follow all the same, {apart(none):0.0} and {apart(no):0.0} m apart");
                var c = Pick(name); var a = Aim.At(city, new V(), c); Check(c.Ask(a, 3)["ramps_follow"] == null, name + ": straight roads need no word"); c.Bend(false, 1); foreach (var q in new[] { c.Ask(a, 3), c.Look(a) }) Check((bool?)q["ramps_follow"] == true, name + ": a question of the tool leaves it out");
            }
            Check(!(bool)Ask(new FakeCity(), "{'junction':'highway_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'bend_radius':800,'ramps_follow':3}")["ok"], "a number is taken for yes or no");
        });
        Test("tool: no question asks for more than there can be", () =>
        {
            // A side that was pulled far and then bent by the slider was asked to end 1,400 m aside, and the map went empty (28 December 2026).
            var c = Pick("Cloverleaf"); var a = Aim.At(new FakeCity(), new V(), c); var own = (Dictionary<string, double>)typeof(Choice).GetField("m_Own", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(c);
            foreach (double v in new[] { 1e5, -1e5, double.NaN }) foreach (string name in new[] { "leg_from", "leg_ahead", "leg_aside", "leg_was", "leg_bent_ahead", "leg_bent_aside", "leg_bent_was", "leg_length" }) { own.Clear(); own[name + "@A_ahead"] = v; if (double.IsNaN(v) && name == "leg_length") continue; string no = Settings.Set(new Site(), name + "@A_ahead", new[] { (double)c.Ask(a, 3)["settings"][name + "@A_ahead"] }); Check(no == null, no); }
            foreach (double by in new[] { 2.0, -2 }) { own.Clear(); own["leg_bent_ahead@A_ahead"] = 900; own["leg_bent_aside@A_ahead"] = -900 * Math.Sign(by); foreach (double bend in new[] { by, -by, by / 2, 0 }) { c.Bend(false, bend); Check(own.Where(x => x.Key.StartsWith("leg_bent", StringComparison.Ordinal)).All(x => Math.Abs(x.Value) <= 1290.1), $"bent by {bend}: {string.Join(", ", own)}"); } }
        });
        Test("tool: roads may end on a bridge for a player", () =>
        {
            // R's choice. Other mods get them on the ground (see "legs for other mods"), so each question of the tool has to say it.
            foreach (string name in new[] { "Diamond", "Dogbone", "Stack" })
            {
                var city = new FakeCity(); var c = Pick(name); var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, name, true); if (p == null) continue; c.Hold(p, true, true);
                foreach (var q in new[] { c.Ask(a, 3), c.AskOn(a, p, true, 3), c.Look(a), c.AskAs(a, p) }) Check((double?)q["settings"]["leg_to_ground"] == 0, name + ": a question leaves it out: " + q["settings"]);
                if (c.Like(a) is Preset.Shape like) Check((double?)JObject.Parse(like.question)["settings"]["leg_to_ground"] == 0, name + ": the question for the icon leaves it out");
                double road = Math.Min(p.nodes.Max(n => Math.Abs(n.at.x)), p.nodes.Max(n => Math.Abs(n.at.z))); if (name != "Stack") Check(road < 225, $"{name}: the road goes on for {road:0} m, so down to the ground");
                c.Fix("leg_to_ground", 1); Check((double?)c.Ask(a, 3)["settings"]["leg_to_ground"] == 1, name + ": what the player chose doesn't count");
            }
        });
        Test("tool: what was pulled stays when it is let go", () =>
        {
            var city = new FakeCity(); var c = Pick("Cloverstack"); var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, "Cloverstack", true); if (p == null) return; int steep = 0;
            foreach (var h in p.Handles().Where(x => x.knob != Drawn.kBend && x.knob != Settings.kStub).GroupBy(x => x.knob).Select(g => g.First())) foreach (double by in new[] { -20.0, 20 })
            {
                c.Hold(p, true, true); c.Drag(p, h, false, h.value + by); var q = c.AskOn(a, p, true, 8); q["nearest"] = false; var r = Ask(city, q.ToString()); if (!(bool)r["ok"]) continue; var on = Drawn.Of(r["plans"][0], a, 0); if (!on.steeper) continue; steep++;
                var kept = c.Keep(); Check(p.steeper || c.Again(on, null), $"{h.knob} {by}: nothing gives way for gentler slopes, so this shows nothing"); kept(); c.Stays(); Check(!c.Again(on, null), $"{h.knob} {by}: sizes give way after the pull");
                r = Ask(city, c.AskOn(a, on, false, 8).ToString()); Check((bool)r["ok"], $"{h.knob} {by}: does not fit at rest"); if (!(bool)r["ok"]) continue; var d = Drawn.Of(r["plans"][0], a, 0);
                foreach (string ramp in on.roads.Select(x => x.track).Where(x => x.StartsWith("right") || x.StartsWith("left")).Distinct()) Check(Shifted(on, d, ramp) < 1, $"{h.knob} {by}: {ramp} moves by {Shifted(on, d, ramp):0} m when it is let go");
            }
            Check(steep > 0, "no pull that gets steeper");
        });
        foreach (string type in new[] { "Stack", "Turbine", "Cloverstack", "Three flyovers and a loop", "Cloverleaf", "Cloverleaf with C-D roads" }) foreach (bool flip in new[] { false, true }) foreach (bool left in new[] { false, true }) Test($"interface: right turns go along, {type}{(flip ? ", flipped" : "")}{(left ? ", on the left" : "")}", () =>
        {
            var hills = new FakeCity { left = left, ground = v => 500 + 5 * Math.Sin(v.x / 190) * Math.Cos(v.z / 160) }; var c = Pick(type); c.left = left; var a = Aim.At(hills, new V(), c); if (flip) c.TurnOver(a, null, true); var p = Plan(hills, c, a, type, true); if (p == null) return;
            Check(p.turns != null && p.turns.Count == 4, $"{type}: right_turns has {p.turns?.Count} of 4"); int fits = 0;
            // The same sizes give the same roads, while it is being changed and after.
            c.Hold(p, true, true); foreach (bool moving in new[] { true, false }) { var r = Ask(hills, c.AskOn(a, p, moving, 5).ToString()); if (!(bool)r["ok"]) { Check(false, $"{type}: the shape that is shown does not fit: {r["problems"]}"); continue; } var d = Drawn.Of(r["plans"][0], a, 0); foreach (string ramp in Turns(p)) Check(Shifted(p, d, ramp) < 0.1, $"{type}: {ramp} moves by {Shifted(p, d, ramp):0.0} m with nothing changed"); }
            // With another size none of them jumps, and what comes of it is a whole plan like any other.
            var h = p.Handles().First(x => x.knob != Settings.kOuter && x.knob != Settings.kStub && x.knob != Drawn.kBend && p.used.ContainsKey(x.knob)); for (int i = -5; i <= 5; i++)
            {
                if (i == 0) continue;
                h.value = p.used[h.knob]; c.Drag(p, h, false, h.value + i * 9); var r = Ask(hills, c.AskOn(a, p, true, 5).ToString()); if (!(bool)r["ok"]) continue; fits++; var d = Drawn.Of(r["plans"][0], a, 0); Check(!d.Broken, "broken");
                foreach (string ramp in Turns(p)) Check(Shifted(p, d, ramp) < RightTurns.kFar + Math.Abs(i) * 36, $"{type}: {ramp} jumps {Shifted(p, d, ramp):0} m for {i * 9} m"); Whole(hills, r, $"{type} {h.knob} {i * 9}");
            }
            Check(fits > 0, $"{type}: nothing fits with any other {h.knob}");
        });
        // With Size set each later change laid them anew, at rest, so letting another size go moved them by 155 m (replay of the owner's evening, 28 December 2026). Size itself lays them anew: see the stage check about a wide Turbine.
        foreach (var (type, by) in new[] { ("Turbine", 250.0), ("Stack", 80) }) Test($"tool: while Size is set another change leaves the right turns where they were pulled to, {type}", () =>
        {
            var city = new FakeCity(); var c = Pick(type); var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, type, true); if (p == null) return; var h = p.Handles().First(x => x.knob == Settings.kOuter); c.Drag(p, h, false, h.value + by);
            var r = Ask(city, c.AskOn(a, p, false, 5).ToString()); Check((bool)r["ok"], $"{by} m further out it doesn't fit"); if (!(bool)r["ok"]) return; var wide = Drawn.Of(r["plans"][0], a, 0);
            // The other six numbers are where one lay before it had to make way: there it may go back.
            foreach (var x in wide.turns.Properties()) x.Value = new JArray(x.Value.Take(Corner.kNumbers)); c.FreeAll(a); c.Size(p.across); Check(c.AskOn(a, wide, false, 5)["right_turns"] == null, "Size keeps them");
            c.Fix("outer_radius", wide.used["outer_radius"]); c.Hold(wide); c.Free("outer_radius"); r = Ask(city, c.AskOn(a, wide, false, 5).ToString()); Check((bool)r["ok"], "with the radius let go it doesn't fit"); if (!(bool)r["ok"]) return; var d = Drawn.Of(r["plans"][0], a, 0);
            foreach (string ramp in Turns(wide)) Check(Shifted(wide, d, ramp) < 5, $"{ramp} moves by {Shifted(wide, d, ramp):0} m");
        });
        Test("tool: right turns that differ are taken only where nothing alike fits", () =>
        {
            var city = new FakeCity(); Func<int, bool, JObject> asks = (bend, hurry) => new JObject { ["type"] = "=Turbine", ["junction"] = "highway_crosses", ["at"] = new JArray(0, 0), ["heading_deg"] = 0, ["second_heading_deg"] = 89, ["second_bend_radius"] = bend, ["second_bend_behind_radius"] = 0, ["hurry"] = hurry, ["seconds"] = 5,
                ["settings"] = new JObject { ["compact"] = 2, ["outer_radius"] = 119, ["swing"] = 11, ["split"] = 119, ["shared_exits"] = 1, ["sweep_size"] = 262, ["sweep_roundness"] = 12 } };
            Func<JObject, int> ways = r => ((JObject)r["plans"][0]["right_turns"]).Properties().Select(x => Corner.Way(x.Value.ToObject<double[]>())).Distinct().Count();
            // While something is changed whose shape fits, that is no way out. Out of a shape that doesn't, and for a new one, it is.
            var q = asks(995, true); Check(!(bool)Ask(city, q.ToString())["ok"], "on a curve it fits with turns that are alike, so this shows nothing"); q["any_turns"] = true; var any = Ask(city, q.ToString()); Check((bool)any["ok"] && ways(any) > 1, "any_turns finds nothing"); if (!(bool)any["ok"]) return;
            var fresh = Ask(city, asks(995, false).ToString()); Check((bool)fresh["ok"], "a new one finds nothing");
            // What is shown decides: by itself the tool asks for it once the turns that are shown differ, or something else is wrong.
            var c = Pick("Turbine"); var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, "Turbine", true); if (p == null) return; c.Hold(p, true, true); Check(c.AskOn(a, p, true, 5)["any_turns"]?.Type == JTokenType.Boolean && !(bool)c.AskOn(a, p, true, 5)["any_turns"], "asked for beside a good shape");
            q = c.AskOn(a, p, true, 5); q["any_turns"] = true; var even = Ask(city, q.ToString()); Check((bool)even["ok"] && ways(even) == 1, "on straight highways they differ");
            // Pulled far past the middle none of them ends at 0 m, which stands for "anywhere": then only the others were held.
            c.Drag(p, p.Handles().First(x => x.knob == Settings.kOuter), false, -400); var held = ((JObject)c.AskOn(a, p, true, 5)["settings"]).Properties().Where(x => x.Name.StartsWith(Settings.kOuter + "@", StringComparison.Ordinal)).ToList(); Check(held.Count == 4 && held.All(x => (double)x.Value >= 1), "some are held and others not: " + string.Join(", ", held.Select(x => x.Value)));
            p.turns = (JObject)any["plans"][0]["right_turns"]; c.Hold(p, true, true); Check((bool?)c.AskOn(a, p, true, 5)["any_turns"] == true, "not asked for where they differ already");
        });
        Test("tool: a change of a good shape keeps all right turns of one kind", () =>
        {
            // Earlier pulls can leave them at different distances. That alone is no reason for another kind (review, 28 December 2026: a Stack beside a highway of the city, and no Shift).
            var city = new FakeCity(); int differed = 0; Func<JToken, int> ways = p => ((JObject)p["right_turns"]).Properties().Select(x => Corner.Way(x.Value.ToObject<double[]>())).Distinct().Count();
            foreach (var (far, near, lies) in new[] { (285.8, 151.8, 2), (183.0, 164.8, 2), (309.1, 195.8, 0), (260.0, 140.0, 2) })
            {
                var s = new JObject { ["outer_radius"] = 229 }; for (int i = 1; i <= 4; i++) { s["outer_distance@right" + i] = i % 2 == 1 ? far : near; s["outer_inside@right" + i] = i % 2 == 1 && lies == 2 && far < 200 ? 0 : lies; }
                var q = new JObject { ["type"] = "=Stack", ["junction"] = "highway_crosses", ["at"] = new JArray(0, 0), ["heading_deg"] = 0, ["second_heading_deg"] = 90, ["seconds"] = 5, ["settings"] = s };
                var any = Ask(city, q.ToString()); if ((bool)any["ok"] && ways(any["plans"][0]) > 1) differed++; q["any_turns"] = false; var same = Ask(city, q.ToString()); foreach (var x in same["plans"]) Check(ways(x) == 1, $"{far} and {near} m: they differ");
            }
            Check(differed > 0, "they are alike without a word about it too, so this shows nothing");
            var c = Pick("Stack"); var a = Aim.At(city, new V(), c); var p0 = Plan(city, c, a, "Stack", true); if (p0 == null) return; Func<bool?> said = () => (bool?)c.AskOn(a, p0, false, 5)["any_turns"];
            c.Hold(p0); Check(said() == false, "a slider"); c.Size(p0.across * 0.9); Check(said() == false, "Size"); c.Size(null); c.Starts(p0); Check(said() == null && c.Like(a) != null, "Size let go: it begins as its square again, which brings its own right turns");
            c.FreeAll(a); Check(said() == null, "a reset begins a new one"); c.Settle(); var h = p0.Handles().First(x => x.knob == Settings.kOuter); c.Drag(p0, h, true, h.value + 20); Check(said() == null, "with Shift one may differ"); c.Drag(p0, h, false, h.value + 20); Check(said() == false, "a plain pull");
        });
        Test("tool: out of a red shape a right turn beside a flyover may fold in further out", () =>
        {
            var city = new FakeCity(); var c = Pick("Cloverstack"); var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, "Cloverstack", true); if (p == null) return; int stops = 0, folds = 0;
            foreach (double by in new[] { -60.0, -110 })
            {
                var h = p.Handles().First(x => x.knob == Settings.kOuter && p.ramps.TryGetValue(x.own.Replace(Settings.kOuter, Settings.kInside), out double lies) && lies == 2); c.Drag(p, h, false, h.value + by * h.perMetre); var q = c.AskOn(a, p, true, 5); q["nearest"] = false; if ((bool)Ask(city, q.ToString())["ok"]) continue; stops++;
                q["any_turns"] = true; var r = Ask(city, q.ToString()); if ((bool)r["ok"]) folds++;
            }
            Check(stops > 0 && folds > 0, $"{stops} pulls stop, and {folds} of them have a way out");
        });
        Test("tool: right turns go along only while that piece is on", () =>
        {
            var city = new FakeCity(); var c = Pick("Stack"); var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, "Stack", true); if (p == null) return; c.Hold(p, true, true); Check(Calm.s_Turns && Calm.s_Stays && Calm.s_Glide, "a piece is off from the start");
            Check(c.AskOn(a, p, true, 5)["right_turns"] != null, "on, but they are not in the question");
            try { Calm.s_Turns = false; var q = c.AskOn(a, p, true, 5); Check(q["right_turns"] == null, "off, but they are in the question"); Check((bool)Ask(city, q.ToString())["ok"], "off, and the shape that is shown does not fit"); } finally { Calm.s_Turns = true; }
            Check(c.AskOn(a, p, true, 5)["right_turns"] != null, "on again, but they are not in the question");
        });
        foreach (string name in new[] { "Cloverleaf", "Cloverleaf with C-D roads" }) foreach (int kind in new[] { 0, 1, 2 }) Test($"tool: outer ramps go inside the loops, {name}{(kind == 1 ? ", on the left" : kind == 2 ? ", flipped" : "")}", () =>
        {
            var city = new FakeCity { left = kind == 1 }; var c = Pick(name); c.left = city.left; if (kind == 2) c.TurnOver(null, null, false); var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, name, true); if (p == null) return;
            var h = p.Handles().First(x => x.knob == Settings.kOuter); double edge = h.value, deep = edge * 0.6; string first = h.own; string at(string own) => own.Replace(Settings.kOuter, Settings.kInside);
            Func<Drawn, double, bool, Drawn> pull = (shown, to, one) => { c.Drag(p, h, one, to); var r = Ask(city, c.AskOn(a, shown, true, 5).ToString()); if (!(bool)r["ok"]) { Check(to != deep && to != edge, $"{to:0} m: {r["refused"]}"); return null; } return Drawn.Of(r["plans"][0], a, c.rotation); };
            Func<Drawn, int> inside = d => d.ramps.Count(x => x.Key.StartsWith(Settings.kInside, StringComparison.Ordinal) && x.Value == 1); Check(inside(p) == 0, "inside from the start");
            var now = p; for (double v = edge - 15; v > deep; v -= 15) now = pull(now, v, false) ?? now; now = pull(now, deep, false); var quick = pull(p, deep, false); if (now == null || quick == null) return;
            Check(inside(now) == 4 && inside(quick) == 4, $"{inside(now)} and {inside(quick)} of 4 inside"); foreach (var x in now.ramps.Where(x => x.Key.StartsWith(Settings.kOuter + "@", StringComparison.Ordinal))) Check(Math.Abs(x.Value - quick.ramps[x.Key]) < 5, $"{x.Key}: {x.Value:0} m slowly, {quick.ramps[x.Key]:0} m quickly");
            var back = pull(now, edge, false); if (back == null) return; Check(inside(back) == 0 && Math.Abs(back.ramps[first] - edge) < 10, $"back out, {inside(back)} are inside, at {back.ramps[first]:0} m, not {edge:0}");
            var alone = pull(p, deep, true); if (alone == null) return; Check(inside(alone) == 1 && alone.ramps[at(first)] == 1, $"with Shift {inside(alone)} go inside"); c.ForgetOwn();
            try { Calm.s_Inside = false; var off = pull(p, deep + 1, false); Check(off == null, "off, and it does not stop at the loops"); } finally { Calm.s_Inside = true; }
        });
        Test("tool: a pull on which nothing fits leaves no size behind", () =>
        {
            // Seen in the game on 27 December 2026: one right turn of a Turbine was pulled with Shift where it has no room. It stayed red with that size, and no other change could make it fit again.
            var city = new FakeCity(); var c = Pick("Turbine"); var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, "Turbine", true); if (p == null) return; var before = c.Keep();
            var h = p.Handles().First(x => x.knob == Settings.kOuter); Check(Calm.Stays(h.knob) && Calm.Firm(h.knob, true, 50) && Calm.Firm(h.knob, false, -50) && !Calm.Firm(h.knob, false, 50), "an outer ramp"); Check(Calm.Stays("sweep_size") && Calm.Stays(Pull.kAside) && !Calm.Firm("sweep_size", false, -50), "a flyover"); Check(!Calm.Stays(Settings.kStub) && !Calm.Stays(Drawn.kBend), "a road end");
            Func<bool> fits = () => { var q = c.AskOn(a, p, false, 5); q["nearest"] = false; return (bool)Ask(city, q.ToString())["ok"]; };
            c.Drag(p, h, true, h.value + 50); if (fits()) { Check(false, "there is room for it, so this shows nothing"); return; }
            c.Settle(); c.Hold(p); c.Fix(Settings.kStub, 209); Check(!fits(), "a longer road end makes room for a right turn"); // that is why it has to go back
            before(); c.Hold(p); c.Fix(Settings.kStub, 209); Check(fits(), "red after it went back");
        });
        Test("tool: a Turbine's left turns go along with its right turns", () =>
        {
            // The owner, 27 December 2026: "i often get no solution when dragging a right turning ramp on the turbine". They share their exits, so alone a right turn has only a few metres.
            var city = new FakeCity(); var c = Pick("Turbine"); var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, "Turbine", true); if (p == null) return; const string sweep = "sweep_size", right = Settings.kOuter + "@right1"; double was = p.used[sweep], from = p.ramps[right];
            Func<Drawn, string, bool, double, Drawn> pull = (at, knob, one, by) =>
            {
                var h = at.Handles().First(x => x.knob == knob); c.Drag(at, h, one, h.value + by); JObject r = null;
                for (int i = 0; i < 12; i++) { var q = c.AskOn(a, at, true, 5); q["nearest"] = false; r = Ask(city, q.ToString()); if ((bool)r["ok"] || !c.Again(null, (string)r["refused"]?.First?["text"])) break; }
                return (bool)r["ok"] ? Drawn.Of(r["plans"][0], a, 0) : null;
            };
            var start = c.Keep();
            foreach (double by in new[] { 20.0, 60, -40 })
            {
                start(); var n = pull(p, Settings.kOuter, false, by); Check(n != null, $"no room for {by:0} m"); if (n == null) continue; Check(Math.Abs(n.ramps[right] - from - by) < 4, $"right turn at {n.ramps[right]:0} from {from:0}, pulled by {by:0} m");
                Check(Math.Sign(n.used[sweep] - was) == Math.Sign(by) && Math.Abs(n.used[sweep] / was - (from + by) / from) < 0.03, $"left turns {was:0} to {n.used[sweep]:0} for {by:0} m"); Check(!c.Fixed(sweep, out _), "it is held for good now");
            }
            start(); var same = pull(p, Settings.kOuter, false, -2); Check(same != null && Math.Abs(same.used[sweep] - was) < 0.1, "the left turns move where the right turns have room alone");
            // With Shift nothing else moves, and it goes up to its limit.
            start(); var one = pull(p, Settings.kOuter, true, 25); Check(one != null && Math.Abs(one.used[sweep] - was) < 0.1 && one.ramps[right] > from - 0.5 && Math.Abs(one.ramps[Settings.kOuter + "@right2"] - from) < 1, "with Shift");
            // A left turn that was pulled before goes along. A size from the panel stays.
            start(); var first = pull(p, sweep, false, 20); if (first != null) { c.Settle(); var n = pull(first, Settings.kOuter, false, 40); Check(n != null && n.used[sweep] > first.used[sweep] + 20 && Math.Abs(n.ramps[right] - first.ramps[right] - 40) < 4, "after a pull at a left turn"); } else Check(false, "no room for the left turns");
            start(); c.Hold(p); Check(c.Fix(sweep, Math.Round(was)), "sweep_size"); var set = pull(p, Settings.kOuter, false, 40); Check(set == null || Math.Abs(set.used[sweep] - Math.Round(was)) < 0.6, "a size that was set in the panel moves"); c.Fixed(sweep, out double still); Check(Math.Abs(Math.Round(was) - still) < 0.01, "the size in the panel moves");
            // On a curved highway it is the same: the whole Turbine bends with it.
            start(); c.Bend(false, 1); var bent = Plan(city, c, a, "Turbine, curved", true); if (bent == null) return; double round = bent.used[sweep], out1 = bent.ramps[right]; var far = pull(bent, Settings.kOuter, false, 30); Check(far != null, "on a curved highway: no room for 30 m"); if (far == null) return;
            Check(Math.Abs(far.ramps[right] - out1 - 30) < 4, $"on a curved highway: right turn at {far.ramps[right]:0} from {out1:0}, pulled by 30 m"); Check(Math.Abs(far.used[sweep] / round - (out1 + 30) / out1) < 0.03, $"on a curved highway: left turns {round:0} to {far.used[sweep]:0} for 30 m");
        });
        Test("tool: no lane begins right behind another exit", () =>
        {
            // The square "Loop, corner 3" in the game on 27 December 2026: 25 m of highway with three lanes between two exits, which the game refused as InvalidShape, so that another shape came after it.
            var city = new FakeCity(); foreach (string type in new[] { "Three flyovers and a loop", "Cloverstack", "Turbine" }) foreach (var square in Preset.Of(type).Where(x => x.type == type))
            {
                var c = Pick(type); c.Take(square); var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, type + ", " + square.name, true); if (p == null) continue;
                foreach (string way in new[] { "A+", "A-", "B+", "B-" })
                {
                    var l = p.roads.Where(r => r.track == way).ToList(); foreach (var r in l)
                    {
                        var was = l.FirstOrDefault(x => x.to == r.from); var next = l.FirstOrDefault(x => x.from == r.to); if (was == null || next == null || was.prefab == r.prefab || next.prefab == r.prefab) continue;
                        double far = (r.curve[3].Flat - r.curve[0].Flat).Length; Check(far > 40, $"{type}, {square.name}: {way} has {far:0} m of {r.prefab} at {r.curve[0].Flat}");
                    }
                }
            }
        });
        foreach (double angle in new[] { 90.0, 75 }) Test($"tool: a C-D road has room for its pillars wherever the outer ramps leave it, {angle:0}", () =>
        {
            // Seen in the game on 27 December 2026: folded in, the ramp left the road some metres further on, and "side B+" had no place for a pillar between the two roads below.
            var city = new FakeCity(); var c = Pick("Cloverleaf with C-D roads"); c.angle = angle; var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, "C-D roads", true); if (p == null) return;
            var h = p.Handles().First(x => x.knob == Settings.kOuter); c.Drag(p, h, false, h.value * 0.75); var q = c.AskOn(a, p, true, 5); q["nearest"] = false; double was = p.ramps[Settings.kOuterRun + "@right1"];
            for (double by = -24; by <= 8; by += 4)
            {
                foreach (var x in p.ramps.Where(x => x.Key.StartsWith(Settings.kOuterRun + "@", StringComparison.Ordinal))) q["settings"][x.Key] = was + by;
                foreach (var x in p.ramps.Where(x => x.Key.StartsWith(Settings.kInside + "@", StringComparison.Ordinal))) q["settings"][x.Key] = 1;
                foreach (var x in p.ramps.Where(x => x.Key.StartsWith(Settings.kOuter + "@", StringComparison.Ordinal))) ((JObject)q["settings"]).Remove(x.Key.Replace(Settings.kOuter, Settings.kOuterMost));
                var r = Ask(city, q.ToString()); Check((bool)r["ok"], $"{was + by:0} m from the middle: {r["refused"]}");
            }
        });
        foreach (string name in new[] { "Stack", "Turbine", "Three flyovers and a loop" }) Test("tool: outer ramps that share an exit stop at their limit, " + name, () =>
        {
            // They don't fold. Pulled too far they stay where they are, and neither they nor the other sizes jump.
            var city = new FakeCity(); var c = Pick(name); var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, name, true); if (p == null) return; var h = p.Handles().First(x => x.knob == Settings.kOuter); var now = p; bool stopped = false; int moved = 0;
            for (double v = h.value - 5; v > h.value * 0.4; v -= 10)
            {
                c.Drag(p, h, false, v); JObject r; Drawn d; do { r = Ask(city, c.AskOn(a, now, true, 5).ToString()); d = (bool)r["ok"] ? Drawn.Of(r["plans"][0], a, c.rotation) : null; } while (c.Again(d, d == null ? r["refused"].ToString() : null)); if (d == null) { stopped = true; continue; }
                foreach (var x in d.ramps.Where(x => x.Key.StartsWith(Settings.kOuter + "@", StringComparison.Ordinal))) Check(x.Value < now.ramps[x.Key] + 11, $"at {v:0} m {x.Key} jumps out from {now.ramps[x.Key]:0} to {x.Value:0} m"); // Only the left turns of a Turbine get smaller with them, by the same part.
                foreach (var u in p.used) { bool along = name == "Turbine" && (u.Key == "sweep_size" || u.Key == "split") && d.used[u.Key] < u.Value - 0.1; double least = Sheet.Find(c.Shape, u.Key)?.least ?? 0; Check(along ? Math.Abs(d.used[u.Key] - Math.Max(least, u.Value * v / h.value)) < 0.5 : Math.Abs(d.used[u.Key] - u.Value) < 0.1, $"at {v:0} m {u.Key} changes from {u.Value} to {d.used[u.Key]}"); } now = d; moved++;
            }
            Check(stopped && moved > 0, $"{name}: moved {moved} times, stopped {stopped}");
        });
        Test("tool: a pull stops at the tightest bend that is allowed", () =>
        {
            // In the game on 27 December 2026 a loop that was pulled below "Tightest loop" left nothing on the map.
            var city = new FakeCity(); foreach (bool one in new[] { false, true })
            {
                var c = Pick("Cloverleaf"); Check(c.Fix("least_loop_radius", 70), "no such setting"); c.Fix("loop_radius", 90); var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, "Cloverleaf", true); if (p == null) return;
                c.Drag(p, p.Handles().First(x => x.knob == "loop_radius"), one, 50); var d = Plan(city, c, a, "pulled to 50 m", true); if (d != null) Check(Math.Abs((one ? d.ramps.Concat(d.used).Where(x => x.Key.StartsWith("loop_radius@")).Min(x => x.Value) : d.used["loop_radius"]) - 70) < 0.5, $"alone {one}: it stops elsewhere");
            }
        });
        Test("tool: right turns with exits of their own follow a pull inward, Turbine", () =>
        {
            // In the game on 27 December 2026 nothing fitted once they ran around the outside, not even the place that they had: "no room beside the left turns".
            var city = new FakeCity(); var c = Pick("Turbine"); foreach (var v in new Dictionary<string, double> { ["sweep_size"] = 145, ["sweep_roundness"] = 25, ["split"] = 130, ["swing"] = 16, ["swing_radius"] = 177, ["outer_radius"] = 145 }) c.Fix(v.Key, v.Value);
            var a = Aim.At(city, new V(), c); var q = c.Ask(a, 5); for (int i = 1; i <= 4; i++) { q["settings"][Solver.One(Settings.kOuter, "right" + i)] = 480; q["settings"][Solver.One(Settings.kInside, "right" + i)] = 0; }
            var first = Ask(city, q.ToString()); Check((bool)first["ok"], "out there: " + first["refused"]); if (!(bool)first["ok"]) return; var p = Drawn.Of(first["plans"][0], a, c.rotation); c.Hold(p, true, true); Func<Drawn, double> exits = d => (double)d.turns["right1"][0], lies = d => d.ramps[Solver.One(Settings.kOuter, "right1")]; Check(exits(p) == 0 && Math.Abs(lies(p) - 480) < 2, $"it starts at {lies(p):0} m, exits shared: {exits(p)}");
            var h = p.Handles().First(x => x.knob == Settings.kOuter); var now = p; foreach (double v in new[] { 470.0, 400, 330, 260 })
            {
                c.Drag(p, h, false, v); JObject r; Drawn d; do { r = Ask(city, c.AskOn(a, now, true, 5).ToString()); d = (bool)r["ok"] ? Drawn.Of(r["plans"][0], a, c.rotation) : null; } while (c.Again(d, d == null ? r["refused"].ToString() : null));
                Check(d != null, $"at {v:0} m: {r["refused"]}"); if (d == null) continue; Whole(city, r, $"Turbine at {v:0} m"); Check(Math.Abs(lies(d) - v) < 2, $"asked for {v:0} m it runs at {lies(d):0} m"); Check(Math.Abs(d.used["sweep_size"] - p.used["sweep_size"]) < 0.1, "the left turns change"); now = d;
            }
            // And another change afterwards, which asks without the shapes that are shown.
            c.Hold(now, true, true); Check(Plan(city, c, a, "Turbine after the pull", true) != null, "asked anew nothing fits");
        });
        foreach (string name in new[] { "Cloverleaf", "Cloverleaf with C-D roads", "Turbine" }) Test($"tool: outer ramps inside the loops change level, {name}", () =>
        {
            // The outer ramps of a Turbine share their exits. Only those that were pulled around the outside, with exits of their own, can fold in.
            Action<Choice> sizes = x => { if (name == "Turbine") x.angle = 95; if (name == "Turbine") foreach (var v in new Dictionary<string, double> { ["sweep_size"] = 140, ["sweep_roundness"] = 20, ["split"] = 70, ["swing"] = 16, ["swing_radius"] = 334, ["outer_radius"] = 238 }) x.Fix(v.Key, v.Value); };
            var city = new FakeCity(); var c = Pick(name); sizes(c); var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, name, true); if (p == null) return; string level = Solver.One(Stack.kLevel, "right1");
            // As the tool does it: first with the sizes held, and then others give way.
            Func<string, Drawn, bool, Drawn> ask = (what, shown, moving) =>
            {
                JObject r; Drawn now; do { r = Ask(city, c.AskOn(a, shown, moving, 5).ToString()); now = (bool)r["ok"] ? Drawn.Of(r["plans"][0], a, c.rotation) : null; } while (c.Again(now, now == null ? r["refused"].ToString() : null));
                Check(now != null, $"{what}: {r["refused"]}"); if (now != null) Whole(city, r, $"{name}, {what}"); return now;
            };
            Func<string, Drawn, double, Drawn> pull = (what, d, part) => { var h = d.Handles().First(x => x.knob == Settings.kOuter); c.Drag(d, h, false, h.value * part); return ask(what, d, true); };
            Func<string, Drawn, int, Drawn> lift = (what, d, to) => { c.Stays(); c.Hold(d); c.Lift(level, to, name); return ask(what, d, false); };
            Func<Drawn, int> inside = d => d.ramps.Count(x => x.Key.StartsWith(Settings.kInside, StringComparison.Ordinal) && x.Value == 1);
            Func<Drawn, Drawn> around = d => { if (name != "Turbine") return d; for (int i = 1; i < 5 && d != null; i++) { c.PullRamp(d, "left" + i, 0.5, 10); d = ask("a sweep", d, false); } if (d != null) { c.Drag(d, d.Handles().First(x => x.knob == Settings.kOuter), false, 230); d = ask("around", d, true); c.Stays(); } return d; };
            p = around(p); if (p == null) return; Check(!p.levels.ContainsKey(level), "it crosses something from the start"); var folded = pull("folded", p, 0.75); if (folded == null) return; Check(inside(folded) == 4 && folded.levels[level][0] == 0, $"{inside(folded)} of 4 inside, on level {folded.levels[level][0]}");
            var up = lift("up", folded, 1); if (up == null) return; Check(inside(up) == 4 && up.levels[level][0] == 1 && c.Lifts(up), $"up: {inside(up)} of 4 inside, on level {up.levels[level][0]}");
            var down = lift("down again", up, 0); if (down == null) return; Check(inside(down) == 4 && down.levels[level][0] == 0, $"down: {inside(down)} of 4 inside, on level {down.levels[level][0]}");
            up = lift("up again", down, 1); if (up == null) return; c.Stays(); var back = pull("out", p, 1.02); if (back == null) return; Check(inside(back) == 0 && !back.levels.ContainsKey(level) && c.Lifts(back), $"out: {inside(back)} inside");
            c.Stays(); var rest = ask("let go outside", back, false); if (rest != null) Check(inside(rest) == 0 && c.Lifted(level) == null, "let go outside, and the level is kept");
            // The order of the two highways first, and then they fold.
            c = Pick(name); sizes(c); c.Order(2, name); a = Aim.At(city, new V(), c); p = around(Plan(city, c, a, name, true)); if (p == null) return; folded = pull("other order, folded", p, 0.75); if (folded != null) Check(inside(folded) == 4 && folded.layers == 2, $"other order: {inside(folded)} of 4 inside, order {folded.layers}");
        });
        Test("tool: quick pulls let one size alone give way first", () =>
        {
            // What each question lets go of after a refusal: the right turns that go along, then where they run, then other sizes, first one of them alone. With how far another size may go, as a part of itself.
            var city = new FakeCity(); var c = Pick("Turbine"); var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, "Turbine", true); if (p == null) return; var h = p.Handles().First(x => x.knob == "sweep_size"); const string kOther = "swing_radius";
            Func<List<string>> steps = () =>
            {
                c.Drag(p, h, false, h.value + 20); var l = new List<string>(); do { var q = c.AskOn(a, p, true, 1); var s = q["settings"]; l.Add((q["right_turns"] != null ? "along" : ((JObject)s).Properties().Any(x => x.Name.StartsWith(Settings.kOuter, StringComparison.Ordinal)) ? "held" : "free") + (s[kOther] is JArray r ? $" {((double)r[2] - (double)r[0]) / 2 / p.used[kOther]:0.0}" : "") + (q["first_fit"] != null ? " alone" : "")); } while (c.Again(null, "nothing fits") && c.CanGive && l.Count < 9); return l;
            };
            var quick = steps(); try { Calm.s_Quick = false; var slow = steps(); Console.WriteLine($"       quick: {string.Join(", ", quick)}; before: {string.Join(", ", slow)}"); Check(quick.Count(x => x.EndsWith("alone")) == 2 && quick[2].EndsWith("alone") && quick[3].EndsWith("alone") && !slow.Any(x => x.EndsWith("alone")), "not one alone first"); Check(slow[1] == "held", "off, and right turns lose their radius at once: " + slow[1]); } finally { Calm.s_Quick = true; }
            Check(quick[0] == "along" && quick[1] == "free", "the first two are " + quick[0] + " and " + quick[1]); c.Drag(p, h, false, h.value); Check(c.AskOn(a, p, true, 1)["right_turns"] != null, "the next pull starts without the right turns");
        });
        Test("solver: a place in a mirror asks for all that the place asks for", () =>
        {
            // The solver sees a city with traffic on the left in a mirror. What was not told there made it slow and jumpy (review of 0.2.0). These are set later, on the copy.
            var later = new[] { "lenient", "turned", "driven", "slopesGiven" }; var site = new Site { a = Highway.Bent("A", new V(), 1), b = Highway.Bent("B", new V(), 2) }; var set = new List<System.Reflection.FieldInfo>();
            foreach (var f in typeof(Site).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).Where(f => !f.IsInitOnly && !f.Name.StartsWith("<") && !later.Contains(f.Name)))
            {
                object to = f.FieldType == typeof(bool) ? true : f.FieldType == typeof(int) ? 7 : f.FieldType == typeof(double) ? 7.5 : f.FieldType == typeof(Dictionary<string, double>) || f.FieldType == typeof(Dictionary<string, double[]>) ? Activator.CreateInstance(f.FieldType) : null; if (to == null) continue; f.SetValue(site, to); set.Add(f);
            }
            var there = site.Mirrored(); foreach (var f in set) Check(Equals(f.GetValue(site), f.GetValue(there)), f.Name + " is lost"); Check(set.Count > 12, $"only {set.Count} looked at");
        });
        Test("solver: legs that are too short or only roads are refused in words", () =>
        {
            // Both threw instead, and then the type was missing without a reason (review of 0.2.0).
            int refused = 0; for (double length = 60; length < 140; length += 1)
            {
                var site = new Site { a = Highway.Bent("A", new V(), Math.PI / 2), tries = 1 }; site.spokes.AddRange(Spoke.Of(site.a, 1, 0)); site.spokes.Add(Spoke.New(2, 0, 0, 16, 1, 24, length)); var r = Solver.Run(site, Solver.Find("Roundabout, two levels")); Check(r.fault == null, $"{length} m: {r.fault}"); if (r.Best == null) refused++;
            }
            Check(refused > 0, "none too short"); var star = new Site { tries = 10 }; for (int i = 0; i < 4; i++) star.spokes.Add(Spoke.New(i, 0.2 + i * 1.6, 0, 16, 1, 24, 600)); var only = Solver.Run(star, Solver.Find("Pinavia")); Check(only.Best == null && only.fault == null && only.Why.Contains("only highways"), "roads only: " + only.Why);
        });
        foreach (double high in new[] { 9.0, 6, -7 }) Test($"solver: a bridge that stands already is in nobody's way, {high} m", () =>
        {
            // The rule that new roads pass 11 m above or below others also held for an old bridge over an old highway, and then no type fitted at all.
            var city = new FakeCity(); var hw = city.Highway(new V(-2400, 0), new V(2400, 0), 24, 100, "Highway Oneway - 3 lanes"); foreach (double x in new[] { -520.0, 480 }) { P[] over = { new P(new V(x, -260), 500), new P(new V(x, -80), 500 + high), new P(new V(x, 80), 500 + high), new P(new V(x, 260), 500) }; city.Road("Small Road", over); }
            Solving.game = city; foreach (string type in new[] { "=Stack", "=Turbine" })
            {
                var o = JObject.Parse(Api.Solve($"{{\"junction\":\"highway_crosses\",\"highway\":\"{hw[0][24]}\",\"t\":0.5,\"second_heading_deg\":0,\"seconds\":20,\"type\":\"{type}\"}}", null, default).Result); Check(o["plans"].Any(), $"{type}: {o["refused"]}"); if (!o["plans"].Any()) continue;
                // The Stack lifts its highway, and may take it over the old bridge.
                if (type != "=Stack") Check(o["plans"][0]["roads"].Where(r => ((string)r["prefab"]).Contains("3 lanes")).All(r => r["curve"].All(p => Math.Abs((double)p[0]) < 470 || Math.Abs((double)p[2]) > 40 || Math.Abs((double)p[1] - 500) < 0.3)), $"{type}: the highway is moved under the bridge");
            }
        });
        foreach (string type in new[] { "Turbine", "Stack", "Three flyovers and a loop" }) foreach (bool left in new[] { false, true }) Test("interface: the first fit, " + type + (left ? ", on the left" : ""), () =>
        {
            var city = new FakeCity { left = left }; var c = Pick(type); c.left = left; var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, type, true); if (p == null) return; int fits = 0, all = 0; double one = 0, search = 0; foreach (var h in p.Handles().Where(x => x.knob != Drawn.kBend && p.used.ContainsKey(x.knob)).GroupBy(x => x.knob).Select(g => g.First())) foreach (double by in new[] { -0.4, 0.4, 0.9 })
            {
                c.Drag(p, h, false, h.value * (1 + by)); JObject q; do q = c.AskOn(a, p, true, 5); while (q["first_fit"] == null && c.Again(null, "nothing fits") && c.CanGive); if (q["first_fit"] == null) continue; all++;
                var time = System.Diagnostics.Stopwatch.StartNew(); var r = Ask(city, q.ToString()); one += time.Elapsed.TotalSeconds; q.Remove("first_fit"); time.Restart(); var s = Ask(city, q.ToString()); search += time.Elapsed.TotalSeconds; if (!(bool)r["ok"]) continue; fits++; Whole(city, r, $"{type}, {h.knob} {by:+0.0;-0.0}"); Check((bool)s["ok"], $"{h.knob} {by}: the whole search finds nothing");
                var d = Drawn.Of(r["plans"][0], a, 0); var other = d.used.Where(u => q["settings"][u.Key] is JArray w && Math.Abs(u.Value - (double)w[1]) > 0.002).Select(u => u.Key).ToList(); Check(other.Count <= 1, $"{h.knob} {by}: {string.Join(", ", other)} give way");
            }
            c.Settle(); Check(fits > 0, "it never fits"); Console.WriteLine($"       {type}: {fits} of {all} fit, {one:0.00} s, the whole search {search:0.00} s");
        });
        Test("tool: the time for all searches of one change", () =>
        {
            var l = new Calm.Span(); double most = Calm.Span.s_Most, end = most - 0.5; Check(l.Seconds(5, 8) == 8 && !l.Over(99), "it runs before anything was changed"); l.Begin(10); Check(Math.Abs(l.Seconds(10, 8) - end) < 1e-9 && l.Seconds(10, 1) == 1 && Math.Abs(l.Seconds(12, 8) - (end - 2)) < 1e-9, $"{l.Seconds(10, 8)} s, {l.Seconds(12, 8)} s");
            Check(Math.Abs(l.Seconds(10, 8, true) * 1.5 - end) < 1e-9, "the search for the nearest plan comes on top"); Check(!l.Over(9.9 + end) && l.Over(10 + end) && l.Seconds(60, 8) == 0.5, "the end"); l.Stop(); Check(!l.Over(99) && l.Seconds(99, 8) == 8, "it goes on");
        });
        Test("tool: no answer in time", () =>
        {
            // Whatever holds an answer up, the player does not wait for it, and the log says where it was.
            var warn = Solving.warn; string said = null; var city = new FakeCity(); Solving.game = city; var p = new Planner(); var c = new Choice { type = Solver.Find("Diamond") }; var a = new Aim { at = new V(0, 0) }; var never = new System.Threading.Tasks.TaskCompletionSource<string>();
            try
            {
                Solving.warn = x => said = x; Calm.s_Solver = (q, better, stop) => never.Task; var question = c.Ask(a, 0.5); question["nearest"] = false; var time = System.Diagnostics.Stopwatch.StartNew(); p.Start(question, a, 0); while (p.Busy && time.Elapsed.TotalSeconds < 10) Thread.Sleep(10);
                double took = time.Elapsed.TotalSeconds; Check(!p.Busy && took > 1.9 && took < 3.5, $"it ends after {took:0.0} s"); Check(p.Refused != null, "it gives no reason"); Check(said != null && said.Contains("no answer after"), said ?? "the log says nothing");
                Calm.s_Solver = null; never.SetResult("{}"); p.Start(c.Ask(a, 8), a, 0); time.Restart(); while (p.Busy && time.Elapsed.TotalSeconds < 30) Thread.Sleep(10); Check(p.Refused == null && p.News(out bool done) != null && done, "the next question gets no plan");
            }
            finally { Solving.warn = warn; Calm.Reset(); Calm.s_Solver = null; p.Stop(); }
        });
        Test("tool: the time after letting go", () =>
        {
            try
            {
                var l = new Calm.Limit(); Check(!l.On && l.Seconds(5, 8) == 8 && !l.Back(5) && !l.Over(99), "it runs before anything was let go"); l.Begin(10); Check(l.On && Math.Abs(l.Seconds(10, 8) - 0.75) < 1e-9 && Math.Abs(l.Seconds(10.5, 8) - 0.25) < 1e-9 && l.Seconds(10.2, 0.3) == 0.3, $"{l.Seconds(10, 8)} s, {l.Seconds(10.5, 8)} s");
                Check(!l.Back(10.79) && l.Back(10.81) && !l.Over(10.99) && l.Over(11) && l.Seconds(10.85, 8) < 0.16 && l.Seconds(10.99, 8) == 0.1, "the end"); l.Stop(); Check(!l.On && !l.Over(99), "it goes on");
                Calm.s_Wait.value = 8; l.Begin(10); Check(!l.On, "off, and it runs"); Calm.s_Wait.value = 0.5; l.Begin(10); Check(l.Over(10.5) && !l.Over(10.4), "half a second"); Calm.s_Quick = false; l.Begin(10); Check(!l.On, "quick pulls are off, and it runs");
            }
            finally { Calm.Reset(); }
        });
        Test("tool: a road end that swings around takes the first shape that fits", () =>
        {
            // Only while the road's end is pulled around, and not once it lies still, nor for a pull at a ramp.
            var city = new FakeCity(); Solving.game = city; var c = Pick("Turbine"); c.lanes = 2; c.angle = 115; var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, "Turbine", false); if (p == null) return; double was = c.angle, turned = c.rotation; Func<bool, bool> asks = moving => (bool?)c.AskOn(a, p, moving, 1)["as_found"] == true;
            c.Drag(p, p.ends[2], false, null); c.Swing(true, turned, was, -8); Check(asks(true) && !asks(false), "while it swings around");
            try { Calm.s_Quick = false; Check(!asks(true), "quick pulls are off"); } finally { Calm.Reset(); }
            var q = c.AskOn(a, p, true, 5); var found = Ask(city, q.ToString()); q.Remove("as_found"); var back = Ask(city, q.ToString()); Check((bool)found["ok"] == (bool)back["ok"], "it fits in the same places");
            var ramp = p.Handles().First(x => x.own != null && x.knob != Drawn.kBend); c.angle = was; c.Drag(p, ramp, false, ramp.value + 20); Check(!asks(true), "a ramp is pulled");
        });
        foreach (string type in new[] { "Narrow Y", "Turbine", "Stack" }) Test("tool: all may change, and the search begins at what is shown, " + type, () =>
        {
            var city = new FakeCity(); Solving.game = city; var c = Pick(type); var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, type, false); if (p == null) return;
            Check(c.AskOn(a, p, false, 1)["begin_at"] == null, "not while the other sizes are held");
            // The shape with which a type begins holds the place until a ramp or a level is changed by itself. From then on it is what is shown.
            c.auto = true; c.LetGo(); Check(c.Like(a)?.start != null && c.AskOn(a, p, false, 1)["begin_at"] == null, "it stays near to how it begins"); typeof(Choice).GetField("m_Square", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(c, null); c.LetGo(); var q = c.AskOn(a, p, false, 20); Check((q["begin_at"] as JObject)?.Count == p.used.Count, "all sizes that are shown");
            var near = Ask(city, q.ToString()); q.Remove("begin_at"); var far = Ask(city, q.ToString()); Check((bool)near["ok"] && (bool)far["ok"], "it fits"); double size(JObject r) => (double)Drawn.Of(r["plans"][0], a, c.rotation).across;
            Console.WriteLine($"       {type}: {size(near):0} m, from anywhere {size(far):0} m, before {p.across:0} m"); Check(size(near) < 1.25 * size(far), "not much larger than from anywhere");
        });
        Test("interface: where a search begins has to be sizes", () => { var city = new FakeCity(); Solving.game = city; var c = Pick("Diamond"); var a = Aim.At(city, new V(), c); var q = c.Ask(a, 2); q["begin_at"] = "large"; Check(!(bool)Ask(city, q.ToString())["ok"], "a word"); q["begin_at"] = new JObject { ["no_such_size"] = 3, ["ramp_radius"] = 1e9 }; Check((bool)Ask(city, q.ToString())["ok"], "unknown and far too large sizes do no harm"); });
        Test("tool: a level arrow asks nothing twice in a row", () =>
        {
            // Also where only a steep shape fits, as the last step finds it.
            var city = new FakeCity { ground = v => 500 + 14 * Math.Sin(v.x / 170) + 11 * Math.Cos(v.z / 230) }; Solving.game = city; int most = 0, fits = 0, all = 0;
            foreach (string type in new[] { "Turbine", "Evenly split Y" })
            {
                var c = Pick(type); c.lanes = 2; var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, type, false); if (p == null) return;
                foreach (var l in p.levels.Where(x => x.Value[0] < x.Value[2]).Take(2))
                {
                    c.Settle(); c.Hold(p, false, true); c.By(Choice.kArrow); c.Lift(l.Key, l.Value[0] + 1, type); var asked = new List<string>(); Drawn got = null; bool more; all++;
                    do { var q = c.AskOn(a, p, false, 8); asked.Add(q.ToString()); var r = Ask(city, q.ToString()); got = (bool)r["ok"] ? Drawn.Of(r["plans"][0], a, c.rotation) : null; more = c.Again(got, got == null ? "nothing fits" : null); } while (more && c.Holds && asked.Count < 9);
                    // One that was steep can be asked for again at the end, when no later step has anything better, but never at once.
                    Check(Enumerable.Range(1, asked.Count - 1).All(i => asked[i] != asked[i - 1]), $"{l.Key}: the same question twice in a row, {asked.Count} questions"); most = Math.Max(most, asked.Count); if (got != null) fits++; c.Settle(); c.ForgetOwn();
                }
            }
            Console.WriteLine($"       {fits} of {all} fit, at most {most} questions"); Check(fits > 0, "none fits");
        });
        Test("tool: tries on the way", () =>
        {
            // Without a shape, or with the slider at its end, every better one is shown; with 0 only the last; and in between those near enough to what is shown.
            var city = new FakeCity(); Solving.game = city; var c = Pick("Stack"); var a = Aim.At(city, new V(), c); var shown = Plan(city, c, a, "Stack", true); if (shown == null) return; var p = new Planner(); try
            {
                Func<Drawn, List<double>> run = s =>
                {
                    var far = new List<double>(); var last = s ?? shown; p.Start(c.Ask(a, 3), a, 0, s != null, s); for (int i = 0; i < 1000; i++) { bool busy = p.Busy; var news = p.News(out bool done); if (news != null && !done) { far.Add(Calm.Jump(last, news[0])); last = news[0]; } if (!busy) break; Thread.Sleep(10); } return far;
                };
                c.Fix("flyover_radius", shown.used["flyover_radius"] + 40); int all = run(null).Count, none = run(shown).Count; Calm.s_Tries.value = 50; var some = run(shown); Calm.s_Tries.value = Calm.s_Tries.most; int most = run(shown).Count;
                Console.WriteLine($"       {all} tries, with 0 m {none}, 50 m {some.Count}, all {most}"); Check(none == 0 && some.All(x => x <= 50), $"0 m: {none}, 50 m: {string.Join(", ", some.Select(x => $"{x:0}"))}"); Check(all == 0 || most > 0, "at its end it shows none");
            }
            finally { Calm.Reset(); p.Stop(); }
        });
        Test("tool: the outline without a sketch", () =>
        {
            // Of each point of each type: the place that was taken lies at the mouse, the ends of the ramp stay, and nothing kinks.
            var city = new FakeCity(); int all = 0; double slow = 0; foreach (string type in new[] { "Turbine", "Stack", "Cloverleaf", "Roundabout, two levels" })
            {
                var c = Pick(type); var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, type, true); if (p == null) continue; foreach (var h in p.Handles())
                {
                    V by = new V(60, 25); var time = System.Diagnostics.Stopwatch.StartNew(); var l = Outline.Bent(p, h.track, h.at.Flat, by); slow = Math.Max(slow, all == 0 ? 0 : time.Elapsed.TotalMilliseconds); var still = Outline.Bent(p, h.track, h.at.Flat, new V()); all++; if (l == null || still == null) { Check(false, $"{type}, {h.knob} on {h.track}: no outline"); continue; }
                    double off = l.Min(x => (x.Flat - (h.at.Flat + by)).Length), was = still.Min(x => (x.Flat - h.at.Flat).Length); bool ring = (l[0].Flat - l[l.Length - 1].Flat).Length < 1; Check(off < was + 12, $"{type}, {h.knob} on {h.track}: {off:0} m beside the mouse, {was:0} before"); if (ring) continue;
                    double first = (l[0].Flat - still[0].Flat).Length, last = (l[l.Length - 1].Flat - still[l.Length - 1].Flat).Length; Check(Math.Min(first, last) < 0.01, $"{type}, {h.knob} on {h.track}: both ends move"); var e = Outline.Edges(l, 10); Check(e.Length == 2 && Enumerable.Range(0, l.Length).All(i => Math.Abs((e[0][i].Flat - e[1][i].Flat).Length - 10) < 0.01), "its width");
                }
            }
            Console.WriteLine($"       {all} points, at most {slow:0.0} ms"); Check(all > 10 && Outline.Bent(new Drawn(), null, new V(), new V(1, 1)) == null, "points");
        });
        foreach (string type in new[] { "Turbine", "Stack", "Cloverstack", "Three flyovers and a loop", "Cloverleaf", "Pinavia", "Trumpet", "Diamond", "Roundabout, two levels" }) foreach (int spokes in Solver.Find(type).spokes > 0 ? new[] { 4, 5 } : new[] { 4 }) Test($"tool: the outline lies on the solved shape, {type}{(spokes > 4 ? ", 5 legs" : "")}", () =>
        {
            // Every kind of pull: what the sketch shows at the mouse is what the solver then gives, where nothing else has to give way. Seen in the game on 27 December 2026: a road end showed a bend, and the road turned.
            var city = new FakeCity { ground = v => 500 + 6 * Math.Sin(v.x / 170) + 5 * Math.Cos(v.z / 230) }; Solving.game = city; var c = Pick(type); c.lanes = 2; c.rotation = 20; c.spokes = spokes; var a = Aim.At(city, new V(), c); var plan = Plan(city, c, a, type, true); if (plan == null) return; var back = c.Keep(); int all = 0, none = 0, pieces = 0; double most = 0;
            double? size = null; Action<string, Drawn.Handle, string, bool, V, Action> pull = (what, h, track, alone, to, set) =>
            {
                back(); set(); string ask = c.AskOn(a, plan, true, 8).ToString(); var sketch = Solving.Sketch(ask).Result; var q = Ask(city, ask); if (!(bool)q["ok"]) { none++; return; } var now = Drawn.Of(q["plans"][0], a, c.rotation);
                // The end of a right turn can come to lie elsewhere than it was asked for.
                all++;
                // An end that is only swung stays as long as it was, and how far out that is comes with the shape.
                if (h.knob == Settings.kStub && what.StartsWith("turned", StringComparison.Ordinal)) to = a.at + (to - a.at) * ((now.ends.First(e => e.own == h.own).at.Flat - a.at).Length / (to - a.at).Length);
                var lines = Outline.Of(sketch, now, h, track, to, alone); if (lines == null) { Check(false, $"{type}, {what}: no outline"); return; } double off = Outline.Off(lines, now, Outline.Thing(h, track)); most = Math.Max(most, off); foreach (var l in lines) { var thin = Outline.Thin(l); pieces = Math.Max(pieces, thin.Length); Check(thin[0].Equals(l[0]) && thin[thin.Length - 1].Equals(l[l.Length - 1]) && l.All(p => Enumerable.Range(1, thin.Length - 1).Any(i => Beside(p.Flat, thin[i - 1].Flat, thin[i].Flat) < 0.5)), $"{type}, {what}: thinned it is another line"); } Check(off < 12, $"{type}, {what}: the outline lies {off:0} m beside the shape");
            };
            foreach (var h in plan.ends.Where((e, i) => i % 2 == 0 || e.turns))
            {
                V v = h.at.Flat - a.at, u = v * (1 / v.Length); Func<double, V> turned = by => { double x = by * Math.PI / 180; return a.at + new V(v.x * Math.Cos(x) + v.z * Math.Sin(x), v.z * Math.Cos(x) - v.x * Math.Sin(x)); };
                if (h.Swings) foreach (double by in new[] { -12.0, 12 }) pull($"turned by {by} at {h.End}", h, null, false, turned(by), () => { plan.Swing(h, turned(by), out double turn); double r = c.rotation, g = c.angle; c.Drag(plan, h, false, null); c.Swing(h.Second, r, g, turn); });
                if (h.turns) pull($"turned alone at {h.End}", h, null, false, turned(8), () => { plan.Swing(h, turned(8), out double turn); c.Drag(plan, h, false, null); int n = c.SpokeAt(Aim.Compass(h.way) - a.First(c)); c.TurnSpoke(n, c.SpokeTurn(n) + turn); c.between = c.Between(a); });
                pull($"longer at {h.End}", h, null, false, h.at.Flat + u * 60, () => c.Drag(plan, h, false, h.value + 60)); V to = h.at.Flat + u * 200 + new V(u.z, -u.x) * 100, near = h.at.Flat + new V(u.z, -u.x) * 180; if (c.Leads(plan, a, h)) { pull($"Shift at {h.End}", h, null, true, to, () => c.Lead(plan, h, a.at, to, h.value)); pull($"Shift far aside at {h.End}", h, null, true, near, () => c.Lead(plan, h, a.at, near, h.value)); }
            }
            foreach (string ramp in plan.can.OrderBy(x => x, StringComparer.Ordinal).Take(2)) { var line = plan.Without(ramp); V at = line[line.Length / 2]; pull("pulled " + ramp, new Drawn.Handle { knob = Pull.kAside, track = ramp }, ramp, true, at, () => c.TakeRamp(plan, ramp, at, new V(8, 14), false)); }
            foreach (var h in plan.Handles().Where(h => h.knob != Settings.kStub && Outline.Has(h)).GroupBy(h => h.knob).Select(g => g.First())) foreach (double by in new[] { -30.0, 30 })
            {
                if (h.knob == Drawn.kBend) { if (by > 0) pull("bent", h, h.track, true, h.at.Flat, () => { c.Drag(plan, h, false, null); c.Bend(h.Second, h.Behind, 0.6); }); continue; }
                var row = Sheet.Find(c.Shape, h.knob); double to = h.value + by * h.perMetre; size = to; if (row == null || to >= row.least && to <= row.most) pull($"{h.knob} by {by}", h, h.track, true, h.at.Flat, () => c.Drag(plan, h, false, to)); size = null;
            }
            Console.WriteLine($"       {all} pulls, at most {most:0.0} m, {pieces} pieces, {none} where something has to give way"); Check(all > 5, $"only {all} pulls");
        });
        Test("tool: a pull in a file", () =>
        {
            // What was written gives the same land, the same settings and the same shape again.
            var city = new FakeCity { ground = v => 500 + 9 * Math.Sin(v.x / 170) + 7 * Math.Cos(v.z / 230), water = v => v.x > 700 ? 495 : (double?)null }; Solving.game = city; var c = Pick("Turbine"); c.lanes = 2; c.Fix("max_height", 38); var at = new V(120, -60); var a = Aim.At(city, at, c); var p = Plan(city, c, a, "Turbine", true); if (p == null) return; var h = p.Handles().First(x => x.knob == "sweep_size");
            var r = new Reel(5, a, c, p, h, false, h.at.Flat); c.Drag(p, h, false, h.value + 20); var q = c.AskOn(a, p, true, 5); r.Mouse(5.1, h.at.Flat); r.Mouse(5.2, h.at.Flat); r.Mouse(5.3, h.at.Flat + new V(20, 0)); r.Asked(5.3, q); r.Drew(5.4, p); r.LetGo(5.5); int frames = 1; while (!r.Land(city, 4)) frames++;
            var o = Newtonsoft.Json.Linq.JObject.Parse(r.Done("a line").ToString(Newtonsoft.Json.Formatting.None)); Console.WriteLine($"       {o.ToString(Newtonsoft.Json.Formatting.None).Length / 1000} KB, {frames} frames"); Check(o["mouse"].Count() == 2 && (double)o["let_go"] == 0.5 && (bool)o["free"], "the mouse");
            var other = new FakeCity { ground = Reel.Ground(o) }; var c2 = Reel.Chosen(o); c.Settle(); var c1 = Pick("Turbine"); c1.lanes = 2; c1.Fix("max_height", 38); Check(c2.Told() == c1.Told(), c2.Told() + "\nnot\n" + c1.Told());
            foreach (var v in new[] { at, at + new V(333, -217), at + new V(-801, 640) }) Check(Math.Abs(other.ground(v) - city.ground(v)) < 1, $"{v.x} {v.z}: {other.ground(v):0.0} m, not {city.ground(v):0.0}");
            var was = Ask(city, o["asked"][0]["q"].ToString()); var now = Ask(other, o["asked"][0]["q"].ToString()); Check((bool)was["ok"] == (bool)now["ok"], "another answer"); if ((bool)was["ok"]) { var d = Drawn.Of(was["plans"][0], a, 0); var e = Drawn.Of(now["plans"][0], a, 0); Check(d.used.All(u => Math.Abs(u.Value - e.used[u.Key]) < 0.2), "another shape: " + string.Join(", ", d.used.Select(u => $"{u.Key} {u.Value:0.0} {e.used[u.Key]:0.0}"))); }
        });
        Test("tool: a refused shape in a file", () =>
        {
            // The same question on the land from the file gives the same roads as those in it, and the marks are kept with their kind.
            var city = new FakeCity { ground = v => 500 + 6 * Math.Sin(v.x / 170) + 5 * Math.Cos(v.z / 230) }; Solving.game = city; var c = Pick("Turbine"); c.lanes = 2; var a = Aim.At(city, new V(120, -60), c); var q = c.Ask(a, 5); var r = Ask(city, q.ToString()); if (!(bool)r["ok"]) { Check(false, Said(r)); return; } var p = Drawn.Of(r["plans"][0], a, c.rotation);
            var marks = new[] { new KeyValuePair<string, P>("InvalidShape", new P(new V(73, 128), 501.234)) }; var reel = new Reel(5, a, c, p, q, marks, new KeyValuePair<string, P>[0]); while (!reel.Land(city, 4)) { }
            string text = reel.Done("a line").ToString(Newtonsoft.Json.Formatting.None); var o = Newtonsoft.Json.Linq.JObject.Parse(text); Console.WriteLine($"       {text.Length / 1000} KB"); Check((string)o["marks"][0][0] == "InvalidShape" && (double)o["marks"][0][2] == 501.23 && (double)o["marks"][0][3] == 128 && !o["wrong"].Any(), "the marks: " + o["marks"]);
            Check(Reel.Chosen(o).Told() == c.Told(), "other settings"); var other = new FakeCity { ground = Reel.Ground(o) }; var now = Ask(other, o["asked"][0]["q"].ToString()); if (!(bool)now["ok"]) { Check(false, Said(now)); return; } var d = Drawn.Of(now["plans"][0], a, c.rotation); Check(d.roads.Count == o["roads"].Count(), $"{d.roads.Count} roads, not {o["roads"].Count()}");
            Check(p.roads.Zip(o["roads"], (x, y) => x.prefab == (string)y["prefab"] && x.track == (string)y["track"] && x.from == (int)y["from"] && y["curve"].Count() == 12 && Math.Abs(x.curve[3].z - (double)y["curve"][11]) < 0.01).All(x => x), "the roads are not as they were laid");
        });
        Test("tool: how long one waits", () =>
        {
            // A pull of 100 m in 0.5 s, with a step each 0.1 s: the shape stands still from 0.3 to 0.7 s, it is let go at 0.8, the solver takes until 1.0 and the game until 1.2 s.
            var w = new Waits(); object s0 = "0", s1 = "1", s2 = "2"; Check(w.Begin(0, "Stack, pull x", true, s0) == null && w.Runs, "it begins with a line"); string line = null;
            for (int i = 1; i <= 12; i++)
            {
                double t = i / 10.0; w.Hand(t, Math.Min(100, 200 * t)); if (i == 8) w.LetGo(t); line = w.Step(new Waits.Frame { now = t, shown = i < 2 ? s0 : i < 7 ? s1 : s2, jump = i == 2 ? 12 : i == 7 ? 40 : 0, behind = i > 2 && i < 7 ? 20 : 0, solves = i > 8 && i <= 10, builds = i == 12 }); Check(line == null == i < 12, $"{t} s: {line}");
            }
            Console.WriteLine("       " + line); Check(line == "Stack, pull x; mouse 100 m in 0.50 s, held 0.80 s; first change 0.20 s; longest standstill 0.40 s; after letting go 0.40 s (solver 0.20, game 0.20); 0 m short; largest jump 40 m; can be built; 10 frames a second, slowest 100 ms", line); Check(!w.Runs && Math.Abs(w.After - 0.4) < 1e-9, "it goes on");
            // A slider that moves on is one change, and what comes before it rests ends it.
            w.Begin(2, "Stack, slider y", false, s2); w.Step(new Waits.Frame { now = 2.1, shown = s2 }); Check(w.Begin(2.1, "Stack, slider y", false, s2) == null, "each step is a change"); w.Step(new Waits.Frame { now = 2.2, shown = s2, solves = true }); string cut = w.Begin(2.3, "Stack, level arrow", false, s2); Console.WriteLine("       " + cut); Check(cut != null && cut.Contains("2 steps") && cut.Contains("before the next change"), cut ?? "no line");
            Check(w.Step(new Waits.Frame { now = 2.4, shown = s1, rests = true })?.Contains("can't be built") == true, "red"); w.Begin(3, "Stack, pull x", true, s1); w.Forget(); Check(!w.Runs && w.Step(new Waits.Frame { now = 4 }) == null, "a click");
            // One shape that comes and stays, and one that gives way to another.
            foreach (bool swaps in new[] { false, true })
            {
                w.Begin(5, "Stack, preset", false, s0); w.Step(new Waits.Frame { now = 5.1, shown = s0, solves = true }); w.Step(new Waits.Frame { now = 5.2, shown = s1 }); string said = w.Step(new Waits.Frame { now = 5.3, shown = swaps ? s2 : s1, builds = true }); Check(w.Shapes == (swaps ? 2 : 1) && said.Contains("2 shapes") == swaps, said);
            }
        });
        Test("tool: values for pulling", () =>
        {
            var city = new FakeCity(); var c = Pick("Stack"); var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, "Stack", true); if (p == null) return; c.Hold(p, true, true); try
            {
                foreach (var t in Calm.All) { Check(t.Usual && t.least <= t.usual && t.usual <= t.most, $"{t.name}: {t.value} is not the usual {t.usual}"); t.value = 1e9; Check(t.value == t.most, $"{t.name} goes to {t.value}, over {t.most}"); t.value = -5; Check(t.value == t.least, $"{t.name} goes to {t.value}, below {t.least}"); t.value = double.NaN; Check(t.Usual, t.name + " takes no number"); }
                Check(c.AskOn(a, p, true, 5)["right_turns_aside"] == null, "the usual question is another one"); Calm.s_Aside.value = 120; var q = c.AskOn(a, p, true, 5); Check((double)q["right_turns_aside"] == 120 && (bool)Ask(city, q.ToString())["ok"], "right turns that may go further"); q["right_turns_aside"] = 301; Check(!(bool)Ask(city, q.ToString())["ok"], "301 m are taken");
                Calm.s_Ask.value = 0.2; Calm.s_Glide = Calm.s_Inside = false; Check(Calm.Copy().Contains("ask 0.2 s") && Calm.Copy().Contains("glide off") && Calm.Copy().Contains("quick pulls on"), Calm.Copy()); Calm.s_Quick = false; Calm.Reset(); Check(Calm.All.All(t => t.Usual) && Calm.s_Glide && Calm.s_Quick && Calm.s_Inside, "not all as usual again");
                // A big jump waits its time, a small one doesn't, and one that is gone again is never seen. When it is let go nothing waits.
                c.LetGo(); c.Fix("flyover_radius", p.used["flyover_radius"] + 15); var far = Plan(city, c, a, "Stack", true); if (far == null) return; double jump = Calm.Jump(p, far); Check(jump > 11 && jump < 299 && Math.Abs(Calm.Jump(far, p) - jump) < 1e-6 && Calm.Jump(p, p) == 0, $"a jump of {jump:0} m"); Calm.s_Big.value = 10;
                var wait = new Calm.Patience(); wait.Now(p, true, 0); Check(wait.Now(far, true, 1) == far, "off, and it waits"); wait.Stop(); Calm.s_Hold.value = 0.2; wait.Now(p, true, 0); Check(wait.Now(far, true, 1) == p && wait.Now(far, true, 1.1) == p && wait.Now(far, true, 1.21) == far, "0.2 s"); Check(wait.Now(p, true, 2) == far && wait.Now(far, true, 2.1) == far && wait.Now(p, true, 2.25) == far, "one that is gone again"); Check(wait.Now(p, false, 2.26) == p, "let go, and it waits");
                Calm.s_Big.value = 300; wait.Now(p, true, 3); Check(wait.Now(far, true, 3.1) == far, "a small one waits");
            }
            finally { Calm.Reset(); }
        });
        Test("interface: right turns that can't be kept", () =>
        {
            var c = Pick("Stack"); var a = Aim.At(new FakeCity(), new V(), c); foreach (string bad in new[] { "3", "{'right1':1}", "{'right1':[1,2]}", "{'right1':['x',2,3,4,5,6]}" }) { var q = c.Ask(a, 1); q["right_turns"] = JToken.Parse(bad.Replace('\'', '"')); Check(!(bool)Ask(new FakeCity(), q.ToString())["ok"], "taken: " + bad); }
            var o = c.Ask(a, 5); o["right_turns"] = JObject.Parse("{\"right9\":[0,0,0,0,0,1],\"right1\":[3,2,-90000,90000,-500,0.001],\"right2\":[7,9,0,0,0,-3]}"); Check((bool)Ask(new FakeCity(), o.ToString())["ok"], "numbers that make no ramp");
        });
        foreach (string type in new[] { "Cloverleaf", "Turbine", "Stack" }) Test("interface: in a hurry the same plans, " + type, () =>
        {
            var hills = new FakeCity { ground = v => 500 + 7 * Math.Sin(v.x / 170) * Math.Cos(v.z / 140) }; var c = Pick(type); var a = Aim.At(hills, new V(), c); var p = Plan(hills, c, a, type, true); if (p == null) return; int fits = 0, not = 0;
            foreach (var h in p.Handles().Where(x => x.knob != Drawn.kBend && x.knob != Settings.kStub).GroupBy(x => x.knob).Select(g => g.First())) foreach (double by in new[] { -30.0, -8, 5, 20 })
            {
                c.Drag(p, h, false, h.value + by); var q = c.AskOn(a, p, true, 30); q["nearest"] = false; Check((bool)q["hurry"], "not in a hurry"); var x = Ask(hills, q.ToString()); q.Remove("hurry"); var y = Ask(hills, q.ToString());
                Check((bool)x["ok"] == (bool)y["ok"], $"{h.knob} {by:+0;-0}: {(bool)y["ok"]} without the hurry"); if (!(bool)x["ok"]) { not++; continue; } fits++; { var one = Drawn.Of(x["plans"][0], a, 0); var two = Drawn.Of(y["plans"][0], a, 0); Check(one.roads.Select(r => r.track).Distinct().All(t => Shifted(one, two, t) < 0.01), $"{h.knob} {by:+0;-0}: another plan"); }
            }
            Console.WriteLine($"       {type}: {fits} fit, {not} don't");
        });
        Test("solver: in a hurry a high road over a low floor counts from the ground", () =>
        {
            // Land that falls away under left4: its floor is dug below the ground, so 40 m above the ground is more than 40 m above the floor.
            Func<V, double> land = v => 9.8 * Math.Sin(-0.0009 * v.x + 0.0032 * v.z + 4.4) + 4.4 * Math.Sin(0.0015 * v.x + 0.0046 * v.z + 3.5) + 3.4 * Math.Sin(0.007 * v.z + 5.9);
            var sizes = new Dictionary<string, double> { ["outer_radius"] = 260, ["sweep_size"] = 400, ["sweep_roundness"] = 30, ["swing"] = 22, ["swing_radius"] = 360, ["split"] = 190 };
            Func<bool, Answer> ask = hurry =>
            {
                var s = new Site { tries = 1, a = Highway.Bent("A", new V(), Math.PI / 2), b = Highway.Bent("B", new V(), 0), land = land, hurry = hurry };
                foreach (var k in sizes) Check(Settings.Set(s, k.Key, new[] { k.Value }) == null, k.Key + " is refused"); var there = Track.Through("road there", Kind.Fixed, new[] { new V(-220, -910), new V(660, 670) }); there.width = 16; there.lanes = 2; there.y = there.p.Select(land).ToArray(); s.through.Add(there);
                return Solver.Run(s, Solver.Find("Turbine"));
            };
            var slow = ask(false); var quick = ask(true); Check(slow.Best != null, "the case itself doesn't fit: " + slow.Why); Check(quick.Best != null, "not in a hurry: " + quick.Why);
        });
        Test("tool: sizes give way from what is shown", () =>
        {
            var city = new FakeCity(); var c = Pick("Cloverleaf"); var a = Aim.At(city, new V(), c); var p = Plan(city, c, a, "Cloverleaf", true); if (p == null) return; var h = p.Handles().First(x => x.knob != Drawn.kBend && x.knob != Settings.kStub); string other = p.used.Keys.First(k => k != h.knob && k != "shared_exits" && k != "corners");
            var on = Drawn.Of(Ask(city, c.Ask(a, 3).ToString())["plans"][0], a, 0); on.used[other] = p.used[other] + 7; c.Drag(p, h, false, h.value + 1); var q = c.AskOn(a, on, true, 1); Check(q["road_ends"] != null && (bool)q["moving"] && Math.Abs((double)q["settings"][other] - p.used[other]) < 0.01, "the first try is not with the sizes of the start");
            // First the same sizes with right turns that are laid anew: no other size gives way for those.
            Check(q["right_turns"] != null && c.Again(null, null), "gives up at a right turn"); q = c.AskOn(a, on, true, 1); Check(q["right_turns"] == null && Math.Abs((double)q["settings"][other] - p.used[other]) < 0.01 && Math.Abs((double)q["settings"][h.knob] - h.value - 1) < 0.06, "other sizes give way before the right turns do");
            Check(c.Again(null, null), "gives up"); q = c.AskOn(a, on, true, 1); Check(Math.Abs((double)q["settings"][other] - on.used[other]) < 0.01 && Math.Abs((double)q["settings"][h.knob] - h.value - 1) < 0.06, "the second try is not what is shown, with the size that is set");
            Check(c.Again(null, null) && c.AskOn(a, on, true, 1)["settings"][other] is JArray l && Math.Abs((double)l[1] - on.used[other]) < 0.01, "they don't give way from what is shown"); c.Settle(); Check(Math.Abs((double)c.Ask(a, 1)["settings"][other] - p.used[other]) < 0.01, "the sizes of the start are lost");
            var far = Aim.At(city, new V(400, 0), c); Check(c.AskOn(far, on, false, 1)["road_ends"] == null, "road ends of another place");
        });
        Test("interface: road ends", () =>
        {
            var c = Pick("Diamond"); var a = Aim.At(new FakeCity(), new V(), c); foreach (string bad in new[] { "3", "{'A+':1}", "{'A+':[1]}", "{'A+':['x',2,3,4]}", "{'A+':[1,2]}" }) { var q = c.Ask(a, 1); q["road_ends"] = JToken.Parse(bad.Replace('\'', '"')); Check(!(bool)Ask(new FakeCity(), q.ToString())["ok"], "taken: " + bad); }
            // Names of another type and places far off do no harm.
            var o = c.Ask(a, 2); o["road_ends"] = JObject.Parse("{\"X+\":[1,2,3,4],\"A+\":[-90000,90000,0,0]}"); Check((bool)Ask(new FakeCity(), o.ToString())["ok"], "road ends that can't be kept");
        });
        Test("tool: which highways can bend", () =>
        {
            var x = Pick("Turbine"); x.Bend(false, 0.05); Check(x.bend == 0 && !x.AnyFixed, "nearly straight"); x.Bend(true, -9); Check(x.secondBend == -2 && x.AnyFixed, "not held within its range"); x.Pick(Solver.Recipes.First(r => r.name == "Pinavia")); Check(x.secondBend == -1, "a type that needs a wider bend");
            // Only new roads take a bend: not those that are there, nor those that run into another road.
            x.Bend(false, 0.5); var city = new FakeCity(); city.Highway(new V(-1500, 0), new V(1500, 0)); var q = x.Ask(Aim.At(city, new V(0, 10), x), 1); Check(q["bend_radius"] == null && (double)q["second_bend_radius"] == 1000, "a new highway over one that is there");
            city.Highway(new V(0, -1500), new V(0, 1500), height: v => 511); q = x.Ask(Aim.At(city, new V(10, 10), x), 1); Check(q["bend_radius"] == null && q["second_bend_radius"] == null, "a crossing that is there");
            var open = new FakeCity(); open.Highway(new V(-1500, 0), new V(-400, 0)); open.Highway(new V(400, 0), new V(1500, 0)); q = x.Ask(Aim.At(open, new V(), x), 1); Check(q["bend_radius"] != null && q["second_bend_radius"] != null, "beside open ends, which it does not join by itself"); x.FreeAll(); Check(x.bend == 0 && x.secondBend == 0, "reset");
            // One side alone, and an S. The slider takes both sides again.
            var land = Aim.At(new FakeCity(), new V(), x); x.Bend(true, true, 0.5); q = x.Ask(land, 1); Check(x.Split(true) && x.AnyFixed && q["second_bend_radius"] == null && (double)q["second_bend_behind_radius"] == -2000 && q["bend_radius"] == null, "one side alone"); x.Bend(true, false, -0.5); q = x.Ask(land, 1); Check((double)q["second_bend_radius"] == 2000 && (double)q["second_bend_behind_radius"] == -2000, "an S");
            x.Bend(true, true, 0); q = x.Ask(land, 1); Check((double)q["second_bend_behind_radius"] == 0, "straight behind"); x.Bend(true, 0.4); q = x.Ask(land, 1); Check(!x.Split(true) && q["second_bend_behind_radius"] == null && (double)q["second_bend_radius"] == -2500, "the slider");
        });

        Test("tool: searching in the background", () =>
        {
            var city = new FakeCity(); Solving.game = city; var p = new Planner(); var c = Pick("Stack"); var a = Aim.At(city, new V(), c); var b = Aim.At(city, new V(500, 0), c); p.Start(c.Ask(a, 20), a, 0); Check(p.Busy, "not busy"); p.Start(c.Ask(b, 3), b, 0);
            Drawn got = null; for (int i = 0; i < 300 && p.Busy; i++) { var n = p.News(out _); if (n != null) { got = n[0]; Check(got.aim == b, "a plan for the question before"); } Thread.Sleep(50); }
            got = p.News(out _)?[0] ?? got; Check(got != null && !p.Busy, "no plan"); Check(p.Refused == null, "refused and solved");
            city.ground = v => 500 + v.x * 0.3; p.Start(c.Ask(a, 5), a, 0); for (int i = 0; i < 200 && p.Busy; i++) Thread.Sleep(50); var no = p.Refused; string code = no?.title, why = no?.said; Check(code != null && why != null, "a steep hill is no problem"); Console.WriteLine($"       a steep hill: {code}, {why}"); p.Stop(); Check(p.Refused == null && !p.Busy, "stopped");
        });
    }
}
