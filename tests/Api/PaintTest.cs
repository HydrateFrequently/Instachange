using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Instachange;
using Newtonsoft.Json.Linq;
using RampSolver;
using static ApiTest;

/// <summary>Tests the paint that is worked out from lanes: rules on lanes made up here, and every type in every region.</summary>
internal static class PaintTest
{
    private const double kWide = 4;
    private static LanePiece Lane(double from, double to, Func<double, double> x, double y = 0) { int n = (int)Math.Ceiling(Math.Abs(to - from) / 5); return new LanePiece { width = kWide, at = Enumerable.Range(0, n + 1).Select(i => { double z = from + (to - from) * i / n; return new P(new V(x(z), z), y); }).ToArray() }; }
    private static double Long(Stroke s) => s.at.Zip(s.at.Skip(1), (a, b) => (b.Flat - a.Flat).Length).Sum();
    /// <summary>From where to where dashes on a road to the north lie. Halves that meet where a piece ends are one.</summary>
    private static List<double[]> Joined(List<Stroke> l) { var r = new List<double[]>(); foreach (var s in l.OrderBy(s => s.at[0].z)) if (r.Count > 0 && s.at[0].z - r.Last()[1] < 0.01) r.Last()[1] = s.at.Last().z; else r.Add(new[] { s.at[0].z, s.at.Last().z }); return r; }
    private static List<Stroke> Of(List<Stroke> all, Rule rule) => all.Where(s => s.rule == rule).ToList();

    internal static Drawn Plan(FakeCity city, string type)
    {
        var c = new Choice(); c.Pick(Solver.Recipes.First(r => r.name == type)); Solving.game = city; var aim = Aim.At(city, new V(0, 0), c); var r = JObject.Parse(Api.Solve(c.Ask(aim, 20).ToString(), null, default).Result);
        return ((JArray)r["plans"]).Count == 0 ? null : Drawn.Of(r["plans"][0], aim, 0);
    }

    // ---- what must hold for every road ----

    /// <summary>Straight bits by where they are, to find what is near a place.</summary>
    private sealed class Map<T>
    {
        private readonly Dictionary<long, List<KeyValuePair<T, int>>> m_At = new Dictionary<long, List<KeyValuePair<T, int>>>(); private readonly Func<T, P[]> m_Of; private const double kCell = 6;
        public Map(IEnumerable<T> all, Func<T, P[]> of) { m_Of = of; foreach (var x in all) { var a = of(x); for (int i = 0; i + 1 < a.Length; i++) { long k = Key((a[i].x + a[i + 1].x) / 2, (a[i].z + a[i + 1].z) / 2); if (!m_At.TryGetValue(k, out var l)) m_At[k] = l = new List<KeyValuePair<T, int>>(); l.Add(new KeyValuePair<T, int>(x, i)); } } }
        private static long Key(double x, double z, int dx = 0, int dz = 0) => ((long)Math.Floor(x / kCell) + dx) * 1000003L + (long)Math.Floor(z / kCell) + dz;
        /// <summary>What passes a place on the same level: how far away, where along the bit (outside of 0 to 1 it is past its end), and in which direction it goes.</summary>
        public IEnumerable<(T what, double off, V way, bool end)> Near(P p)
        {
            for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) if (m_At.TryGetValue(Key(p.x, p.z, dx, dz), out var l)) foreach (var o in l)
            {
                var a = m_Of(o.Key); int i = o.Value; V u = a[i + 1].Flat - a[i].Flat; double t = (p.Flat - a[i].Flat).Dot(u) / Math.Max(1e-9, u.Dot(u)), c = Math.Max(0, Math.Min(1, t)); if (Math.Abs(a[i].y + (a[i + 1].y - a[i].y) * c - p.y) > 2) continue;
                yield return (o.Key, (a[i].Flat + u * c - p.Flat).Length, u * (1 / Math.Max(1e-9, u.Length)), t < 0 && i == 0 || t > 1 && i == a.Length - 2);
            }
        }
    }
    private static V Aside(V u) => new V(u.z, -u.x);

    /// <summary>What is wrong with the paint, from the lanes alone: a border of the road without a line, a solid line inside a lane, a line that is there twice, a dashed line with a hole.</summary>
    private static List<string> Faults(IList<LanePiece> lanes, List<Stroke> all, Region g)
    {
        var r = new List<string>(); var crossing = Painter.Crossings(lanes); var road = new Map<LanePiece>(lanes, l => l.at); var paint = new Map<Stroke>(all.Where(s => s.rule != Rule.Stripe), s => s.at); Func<P, string> at = p => $"{p.x:0},{p.z:0}";
        foreach (var l in lanes.Where(l => !l.node || !crossing.Contains(l.road))) for (int i = 0; i + 1 < l.at.Length; i++)
        {
            P a = l.at[i], b = l.at[i + 1]; V u = b.Flat - a.Flat; if (u.Length < 0.2) continue; u = u * (1 / u.Length);
            for (int side = -1; side <= 1; side += 2)
            {
                V o = Aside(u) * side; Func<double, P> place = far => new P((a.Flat + b.Flat) * 0.5 + o * (l.width / 2 + far), (a.y + b.y) / 2);
                // Nothing near by outside: the road ends here.
                if (!road.Near(place(0.6)).Any(x => x.what != l && x.off < x.what.width / 2 + 0.7)) { var by = paint.Near(place(-g.edge / 2)).Where(x => x.what.rule == Rule.Edge).ToList(); if (!by.Any(x => x.off < 0.15 || x.end && x.off < 0.6)) r.Add("no line at the edge, " + at(place(0))); }
                // A lane the same way beside it: a dash is not far, before or after.
                else if (!road.Near(place(0)).Any(x => x.what != l && x.off < x.what.width / 2 - 0.05) && road.Near(place(0.6)).Any(x => x.what != l && !x.end && x.off < x.what.width / 2 && x.way.Dot(u) > 0.98) && Enumerable.Range(-10, 21).All(k => !paint.Near(new P(place(0).Flat + u * (k * 0.1 * (g.dash + g.gap)), place(0).y)).Any(x => x.off < 0.6 + k * k * 0.0002 * (g.dash + g.gap) * (g.dash + g.gap) && x.what.rule != Rule.Edge))) r.Add("no dashes, " + at(place(0)));
            }
        }
        foreach (var s in all) for (int i = 0; i + 1 < s.at.Length; i++)
        {
            P p = new P((s.at[i].Flat + s.at[i + 1].Flat) * 0.5, (s.at[i].y + s.at[i + 1].y) / 2); V u = s.at[i + 1].Flat - s.at[i].Flat; u = u * (1 / Math.Max(1e-9, u.Length));
            if (s.rule != Rule.Beside && !(s.rule == Rule.Lane && road.Near(p).Any(x => Math.Abs(x.off - x.what.width / 2) < 0.3 && x.way.Dot(u) > 0.99)) && road.Near(p).Any(x => !x.end && !(x.what.node && crossing.Contains(x.what.road)) && x.off < x.what.width / 2 - 0.5)) r.Add($"{s.rule} in a lane, {at(p)}");
            if (s.rule != Rule.Stripe && paint.Near(p).Any(x => x.what != s && !x.end && x.off < 0.1 && Math.Abs(x.way.Dot(u)) > 0.95)) r.Add($"{s.rule} twice, {at(p)}");
        }
        return r;
    }

    /// <summary>The same lanes without those that keep says no to.</summary>
    private static List<LanePiece> Only(IList<LanePiece> lanes, Func<LanePiece, bool> keep)
    {
        var place = new Dictionary<int, int>(); var r = new List<LanePiece>(); for (int i = 0; i < lanes.Count; i++) if (keep(lanes[i])) { place[i] = r.Count; var l = lanes[i]; r.Add(new LanePiece { at = l.at, width = l.width, road = l.road, node = l.node, highway = l.highway, to = l.to, stops = l.stops, yields = l.yields, speed = l.speed }); }
        foreach (var l in r) l.to = l.to.Where(place.ContainsKey).Select(i => place[i]).ToArray(); return r;
    }
    private static string Text(IEnumerable<Stroke> l) => string.Join("\n", l.Select(s => $"{s.rule} {s.yellow} {s.wide} " + string.Join(" ", s.at.Select(p => $"{Math.Round(p.x + 1e-7, 2):0.00},{Math.Round(p.y + 1e-7, 2):0.00},{Math.Round(p.z + 1e-7, 2):0.00}"))).OrderBy(x => x, StringComparer.Ordinal));

    public static void Run()
    {
        Test("paint: two lanes side by side", () =>
        {
            foreach (var g in Region.All)
            {
                var all = Painter.Paint(new[] { Lane(0, 200, z => 0), Lane(200, 400, z => 0), Lane(0, 400, z => kWide) }, g, false); var dashes = Joined(Of(all, Rule.Lane)); int want = (int)Math.Round(400 / (g.dash + g.gap));
                Check(Math.Abs(dashes.Count - want) <= 1, $"{g.name}: {dashes.Count} dashes, not {want}"); Check(dashes.Skip(1).Take(dashes.Count - 2).All(d => Math.Abs(d[1] - d[0] - g.dash) < 0.1 * g.dash), g.name + ": a dash has the wrong length"); Check(Of(all, Rule.Lane).All(d => d.at.All(p => Math.Abs(p.x - 2) < 0.01)), g.name + ": they lie beside the line");
                Check(dashes.Zip(dashes.Skip(1), (a, b) => b[0] - a[1]).All(x => Math.Abs(x - g.gap) < 0.1 * g.gap), g.name + ": a gap is wrong where one piece of road ends");
                var edges = Of(all, Rule.Edge); Check(edges.Count == 3 && edges.Where(e => e.at[0].x < 0).Sum(Long) is double w && Math.Abs(w - 400) < 0.1 && Math.Abs(edges.Sum(Long) - 800) < 0.1, $"{g.name}: {edges.Count} edges"); Check(edges.Where(e => e.at[0].x < 0).All(e => e.yellow == g.yellow) && !edges.Single(e => e.at[0].x > 0).yellow, g.name + ": the wrong edge is yellow"); Check(all.Count == Of(all, Rule.Lane).Count + 3, g.name + ": there is more");
            }
        });
        Test("paint: dashes over short pieces", () =>
        {
            // Roads of pieces between 8 and 60 m, with short junctions in between, as a player draws them. The dashes run on as if it were one road.
            var random = new Random(3); double off = 0; int all = 0, odd = 0; for (int road = 0; road < 40; road++)
            {
                var cuts = new List<double> { 0 }; double most = road < 20 ? 60 : 25; while (cuts.Last() < 1500) cuts.Add(cuts.Last() + (cuts.Count % 2 == 0 ? 6 + random.NextDouble() * 6 : 8 + random.NextDouble() * most)); var lanes = new List<LanePiece>();
                for (int x = 0; x < 2; x++) for (int i = 0; i + 1 < cuts.Count; i++) { var l = Lane(cuts[i], cuts[i + 1], z => x * kWide); l.road = road * 1000 + i; l.node = i % 2 == 1; lanes.Add(l); }
                foreach (var g in Region.All)
                {
                    var d = Joined(Of(Painter.Paint(lanes, g, false), Rule.Lane)); var gaps = d.Zip(d.Skip(1), (a, b) => b[0] - a[1]).ToList(); var longs = d.Skip(1).Take(d.Count - 2).Select(x => x[1] - x[0]).ToList();
                    all += gaps.Count; odd += longs.Count(x => Math.Abs(x / g.dash - 1) > 0.2) + gaps.Count(x => Math.Abs(x / g.gap - 1) > 0.2); off += gaps.Sum(x => Math.Abs(x / g.gap - 1));
                }
            }
            Console.WriteLine($"  {all} dashes, stretched by {100 * off / all:0.0} % on average, {odd} odd ones"); Check(off / all < 0.03, "stretched too much"); Check(odd < all / 1000, "dashes that do not run on");
        });
        Test("paint: a lane that leaves", () =>
        {
            // Beside the highway for 200 m, and then away from it at a slope of 1 to 10.
            Func<double, double> ramp = z => kWide + Math.Max(0, z - 300) * 0.1; var lanes = new[] { Lane(0, 600, z => -kWide), Lane(0, 600, z => 0), Lane(100, 600, ramp) };
            foreach (var g in Region.All) foreach (bool back in new[] { false, true })
            {
                // back: the same with all traffic the other way, so the lane joins.
                var all = Painter.Paint(back ? lanes.Select(l => new LanePiece { width = l.width, at = l.at.Reverse().ToArray() }) : lanes, g, false); string name = g.name + (back ? ", joining" : ", leaving"); int way = back ? -1 : 1;
                if (back) { Check(Of(all, Rule.Stripe).Count == 0 || Of(all, Rule.Stripe).All(s => s.at[0].z > 300), name + ": stripes in a lane"); }
                var beside = Of(all, Rule.Beside); if (!back) { Check(beside.Count > 0 && beside.Min(b => b.at.Min(p => p.z)) < 100 + g.besideGap + 2 && beside.Max(b => b.at.Max(p => p.z)) is double z1 && z1 > 300 - g.besideGap - g.besideDash && z1 < 308, name + ": no short dashes along the whole lane"); Check(Of(all, Rule.Lane).All(l => Math.Abs(l.at[0].x + 2) < 0.1), name + ": long dashes beside the lane that leaves"); }
                var v = Of(all, Rule.Stripe); Check(v.Count >= 8, $"{name}: {v.Count} stripes");
                // Each stripe lies in the gap, and its tip, near the middle, is where the traffic comes from.
                foreach (var s in v) { foreach (var p in s.at) Check(p.x > 1.9 && p.x < ramp(p.z) - 1.9, $"{name}: a stripe reaches into a lane at {p.x:0.0},{p.z:0.0}"); Check((s.at.Last().z - s.at[0].z) * way > 0, name + ": a V points the wrong way"); }
                Check(v.Max(s => s.at.Max(p => ramp(p.z) - 4)) < 4.8, name + ": stripes where there is no road any more");
            }
        });
        Test("paint: a two-way road that ends", () =>
        {
            // Two lanes one way and one the other, up to where the road ends. All that the game has there is turning round, which is not read.
            foreach (var g in Region.All)
            {
                var all = PaintWork.Of(new[] { Lane(0, 150, z => 0), Lane(0, 150, z => kWide), Lane(150, 0, z => -kWide) }, g, false, true); var e = Of(all, Rule.Edge); Check(e.Count == 2 && e.All(s => !s.yellow && Math.Abs(Long(s) - 150) < 1), g.name + ": not one white line at each side"); Check(Of(all, Rule.Lane).Count > 5 && Of(all, Rule.Middle).Count > 0, g.name + ": no lines between the lanes"); Check(Of(all, Rule.Arrow).Count == 0, g.name + ": arrows for a lane that ends, where the whole road does");
            }
        });
        Test("paint: roads on two levels", () =>
        {
            var g = Region.All[0]; var one = Painter.Paint(new[] { Lane(0, 100, z => 0) }, g, false).Count; var two = Painter.Paint(new[] { Lane(0, 100, z => 0), Lane(0, 100, z => 1, 6) }, g, false).Count; Check(two == 2 * one, "a road over another changes its paint"); Check(Painter.Paint(new[] { Lane(0, 100, z => 0), Lane(0, 100, z => 0.5) }, g, false).Count == 2, "a line runs through a lane");
        });
        Test("paint: traffic on the left", () => { var e = Of(Painter.Paint(new[] { Lane(0, 100, z => 0) }, Region.All[0], true), Rule.Edge); Check(e.Count == 2 && e.Single(x => x.yellow).at[0].x > 0, "the yellow edge is on the wrong side"); });
        Test("paint: two roads of two lanes that part", () =>
        {
            Func<double, double> away = z => Math.Max(0, z - 200) * 0.15; var all = Painter.Paint(new[] { Lane(0, 500, z => 0), Lane(0, 500, z => kWide), Lane(0, 500, z => 2 * kWide + away(z)), Lane(0, 500, z => 3 * kWide + away(z)) }, Region.All[0], false);
            Check(Of(all, Rule.Beside).All(s => Math.Abs(s.at[0].x - 1.5 * kWide) < 0.6), "short dashes between lanes that stay together"); Check(Of(all, Rule.Beside).Count > 40 && Of(all, Rule.Lane).Count > 70, $"{Of(all, Rule.Beside).Count} and {Of(all, Rule.Lane).Count}");
        });
        Test("paint: a road that crosses", () =>
        {
            var g = Region.All[0]; var across = new LanePiece { width = kWide, at = new[] { new P(new V(-50, 100), 0), new P(new V(60, 104), 0) } }; var all = Painter.Paint(new[] { Lane(0, 200, z => 0), Lane(0, 200, z => kWide), across }, g, false);
            Check(Of(all, Rule.Beside).Count == 0 && Of(all, Rule.Lane).Count > 10, "lanes that are crossed are painted as lanes that leave"); Check(Of(all, Rule.Lane).All(s => s.at.All(p => Math.Abs(p.z - 102) > 1.4)), "a line runs over the road that crosses");
        });
        Test("paint: a street crossing", () =>
        {
            // Four arms of two lanes, with ways straight on and to the right in the middle. Then the same road without the crossing: its lines run through.
            var middle = new List<LanePiece>(); foreach (int turn in new[] { 0, 1, 2, 3 }) { double c = Math.Round(Math.Cos(turn * Math.PI / 2)), s = Math.Round(Math.Sin(turn * Math.PI / 2)); Func<LanePiece, int, bool, LanePiece> to = (l, road, node) => new LanePiece { width = 3, road = road, node = node, highway = false, at = l.at.Select(p => new P(new V(p.x * c + p.z * s, p.z * c - p.x * s), 0)).ToArray() }; middle.Add(to(Lane(-80, -10, z => 1.5), turn, false)); middle.Add(to(Lane(10, 80, z => 1.5), turn, false)); middle.Add(to(Lane(-10, 10, z => 1.5), 9, true)); }
            var g = Region.All[0]; var all = Painter.Paint(middle, g, false); Check(Painter.Crossings(middle).SetEquals(new[] { 9 }), "not a crossing"); Check(all.All(s => s.at.All(p => Math.Max(Math.Abs(p.x), Math.Abs(p.z)) > 9.9)), "paint inside a crossing"); Check(Of(all, Rule.Edge).Count == 8 && Of(all, Rule.Middle).Count == 8, "lines of the arms");
            var one = new[] { 0, 1, 2, 6, 7, 8 }.Select(i => { middle[i].to = null; return middle[i]; }).ToList(); all = Painter.Paint(one, g, false); Check(all.Count(s => s.road == 9 && s.rule == Rule.Middle) == 2 && all.Count(s => s.road == 9 && s.rule == Rule.Edge) == 2, "the lines stop where only a piece of road ends");
        });
        Test("paint: each road alone, and in any order", () =>
        {
            var random = new Random(5); foreach (string type in new[] { "Cloverleaf with C-D roads", "Narrow Y", "Pinavia", "Dogbone", "Turbine", "Partial cloverleaf A" }) foreach (bool left in new[] { false, true })
            {
                var city = new FakeCity { left = left }; var plan = Plan(city, type); if (plan == null) { Check(false, "no plan for " + type); continue; } var lanes = Painter.Lanes(plan, n => city.Roads.FirstOrDefault(r => r.name == n), left); var g = Region.All[random.Next(5)]; var all = Painter.Paint(lanes, g, left).GroupBy(s => s.road).ToDictionary(x => x.Key, x => Text(x)); var roads = lanes.Select(l => l.road).Distinct().ToList();
                for (int i = 0; i < 25; i++)
                {
                    int road = roads[random.Next(roads.Count)]; var mine = lanes.Where(l => l.road == road).SelectMany(l => l.at).ToList(); var some = Only(lanes, l => l.at.Any(p => mine.Any(q => (p.Flat - q.Flat).Length < 355))); string now = Text(Painter.Paint(some, g, left).Where(s => s.road == road)); all.TryGetValue(road, out string was);
                    Check(now == (was ?? ""), $"{type}, {g.name}, road {road} with {some.Count} of {lanes.Count} lanes looks different"); if (now != (was ?? "")) { var a = now.Split('\n'); var b = (was ?? "").Split('\n'); Console.WriteLine(string.Join("\n", a.Except(b).Take(3)) + "\n--\n" + string.Join("\n", b.Except(a).Take(3))); }
                }
                // Shuffled.
                var order = Enumerable.Range(0, lanes.Count).OrderBy(x => random.Next()).ToArray(); var where = new int[lanes.Count]; for (int i = 0; i < order.Length; i++) where[order[i]] = i; var mixed = order.Select(i => { var l = lanes[i]; return new LanePiece { at = l.at, width = l.width, road = l.road, node = l.node, highway = l.highway, to = l.to.Select(j => where[j]).ToArray() }; }).ToList();
                Check(Text(Painter.Paint(mixed, g, left)) == Text(Painter.Paint(lanes, g, left)), type + ": the order of the lanes matters");
            }
        });
        Test("paint: a whole city", () =>
        {
            // Interchanges side by side until there are 20,000 pieces of lanes, and then one of them alone.
            var city = new FakeCity(); var plan = Plan(city, "Cloverleaf with C-D roads"); var one = Painter.Lanes(plan, n => city.Roads.FirstOrDefault(r => r.name == n), false); var all = new List<LanePiece>(); int most = one.Max(l => l.road) + 1;
            for (int i = 0; all.Count < 20000; i++) { int first = all.Count; V by = new V(i % 6 * 2500, i / 6 * 2500); all.AddRange(one.Select(l => new LanePiece { at = l.at.Select(p => new P(p.Flat + by, p.y)).ToArray(), width = l.width, road = l.road + i * most, node = l.node, to = l.to.Select(j => j + first).ToArray() })); }
            Func<List<LanePiece>, double> time = l => Enumerable.Range(0, 5).Select(i => { var clock = System.Diagnostics.Stopwatch.StartNew(); Painter.Paint(l, Region.All[0], false); return clock.Elapsed.TotalMilliseconds; }).Min(); double small = time(one), large = time(all);
            Console.WriteLine($"  {one.Count} lanes: {small:0.0} ms; {all.Count} lanes: {large:0} ms"); Check(small < 100, "too slow for one interchange"); Check(large < 5000, "too slow for a city"); Check(large < small * all.Count / one.Count * 4, "slower the more there is");
        });
        foreach (string type in Catalog.Tiles.Where(t => t.type != null).Select(t => t.type)) Test("paint: " + type, () =>
        {
            var city = new FakeCity(); var plan = Plan(city, type); Check(plan != null, "no plan"); if (plan == null) return; var lanes = Painter.Lanes(plan, n => city.Roads.FirstOrDefault(r => r.name == n), false); string to = Environment.GetEnvironmentVariable("PAINT"); var all = new JObject();
            foreach (var g in Region.All)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew(); var s = Painter.Paint(lanes, g, false); double ms = clock.Elapsed.TotalMilliseconds; Check(ms < 3000, $"{g.name}: {ms:0} ms"); Check(s.All(x => x.at.Length > 1 && x.at.All(p => !double.IsNaN(p.x + p.y + p.z))), g.name + ": no number");
                Check(Of(s, Rule.Edge).Count > 3 && Of(s, Rule.Edge).Sum(Long) > plan.across, g.name + ": hardly an edge is painted"); if (g == Region.All[0]) Console.WriteLine($"  {type}: {lanes.Count} lanes, " + string.Join(", ", s.GroupBy(x => x.rule).OrderBy(x => x.Key).Select(x => $"{x.Count()} {x.Key}")) + $", {ms:0} ms");
                var faults = Faults(lanes, s, g); Check(faults.Count == 0, $"{g.name}: {faults.Count} faults: " + string.Join("; ", faults.GroupBy(f => f.Split(',')[0]).Select(f => $"{f.Count()} {string.Join(" / ", f.Take(4))}")));
                all[g.name] = new JArray((to == null ? s : PaintWork.Of(lanes, g, false, true)).Select(x => new JObject { ["w"] = x.wide, ["y"] = x.yellow, ["r"] = x.rule.ToString(), ["at"] = new JArray(x.at.Select(p => new JArray(Math.Round(p.x, 2), Math.Round(p.y, 1), Math.Round(p.z, 2)))) }));
            }
            // The same with traffic on the left, one region each.
            city = new FakeCity { left = true }; plan = Plan(city, type); if (plan != null) { var there = Painter.Lanes(plan, n => city.Roads.FirstOrDefault(r => r.name == n), true); foreach (int i in new[] { 1, 3 }) { var bad = Faults(there, Painter.Paint(there, Region.All[i], true), Region.All[i]); Check(bad.Count == 0, $"on the left, {Region.All[i].name}: {bad.Count} faults: " + string.Join(" / ", bad.Take(4))); } }
            // For pictures: the folder in PAINT gets the lanes and the paint.
            if (to != null) File.WriteAllText(System.IO.Path.Combine(to, new string(type.Where(char.IsLetterOrDigit).ToArray()) + ".json"), new JObject { ["lanes"] = new JArray(lanes.Select(l => new JObject { ["w"] = l.width, ["node"] = l.node, ["at"] = new JArray(l.at.Select(p => new JArray(Math.Round(p.x, 2), Math.Round(p.y, 1), Math.Round(p.z, 2)))) })), ["paint"] = all }.ToString(Newtonsoft.Json.Formatting.None));
        });
    }
}
