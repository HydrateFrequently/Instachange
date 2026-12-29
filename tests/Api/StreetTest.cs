using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Instachange;
using Newtonsoft.Json.Linq;
using RampSolver;
using static ApiTest;

/// <summary>Tests what streets and ends of ramps get at junctions, on junctions made up here.</summary>
internal static class StreetTest
{
    private const double kWide = 3.5, kLong = 80;
    private static readonly string[] s_Names = { "USA", "England", "Germany", "Japan", "China" };
    private static V Turned(V v, int quarters) { for (int i = 0; i < quarters; i++) v = new V(-v.z, v.x); return v; }
    private static P[] Line(V a, V b) { int n = Math.Max(1, (int)((b - a).Length / 5)); return Enumerable.Range(0, n + 1).Select(i => new P(a + (b - a) * (i / (double)n), 0)).ToArray(); }
    private static P[] Curve(V a, V goA, V b, V goB)
    {
        double k = goA.Dot(goB) > 0.99 && Math.Abs((b - a).Cross(goA)) < 0.1 ? 0.33 : 0.39; double l = (b - a).Length * k; V p = a + goA * l, q = b - goB * l;
        return Enumerable.Range(0, 25).Select(i => { double t = i / 24.0, u = 1 - t; return new P(a * (u * u * u) + p * (3 * u * u * t) + q * (3 * u * t * t) + b * (t * t * t), 0); }).ToArray();
    }
    private static LanePiece Way(LanePiece a, LanePiece b, int road) { int n = a.at.Length; V go(P p, P q) { V v = q.Flat - p.Flat; return v * (1 / v.Length); } return new LanePiece { width = kWide, node = true, highway = false, road = road, at = Curve(a.at[n - 1].Flat, go(a.at[n - 2], a.at[n - 1]), b.at[0].Flat, go(b.at[0], b.at[1])) }; }

    /// <summary>The same for traffic on the left: seen in a mirror.</summary>
    private static List<LanePiece> Mirror(List<LanePiece> all) => all.Select(l => new LanePiece { width = l.width, road = l.road, node = l.node, highway = l.highway, to = l.to, stops = l.stops, yields = l.yields, at = l.at.Select(p => new P(new V(-p.x, p.z), p.y)).ToArray() }).ToList();

    /// <summary>Two streets that cross. Lanes in, from the middle outwards; the first `lefts` of them turn left, side by side. Roads are 1 to 4 (from the south, east, north, west), the junction is 9.</summary>
    private static List<LanePiece> Crossing(int inwards, int outwards, int lefts, double half, bool minorYields)
    {
        var ins = new LanePiece[4][]; var outs = new LanePiece[4][];
        for (int arm = 0; arm < 4; arm++)
        {
            int q = arm; Func<int, bool, LanePiece> lane = (i, toIt) => { double x = (i + 0.5) * kWide; V near = Turned(new V(toIt ? x : -x, -half), q), far = Turned(new V(toIt ? x : -x, -half - kLong), q); bool minor = q % 2 == 0; return new LanePiece { width = kWide, highway = false, road = q + 1, at = toIt ? Line(far, near) : Line(near, far), stops = toIt && !minorYields, yields = toIt && minorYields && minor }; };
            ins[arm] = Enumerable.Range(0, inwards).Select(i => lane(i, true)).ToArray(); outs[arm] = Enumerable.Range(0, outwards).Select(i => lane(i, false)).ToArray();
        }
        var all = ins.Concat(outs).SelectMany(a => a).ToList();
        for (int arm = 0; arm < 4; arm++)
        {
            for (int i = 0; i < lefts; i++) all.Add(Way(ins[arm][i], outs[(arm + 3) % 4][i], 9));
            for (int i = 0; i < outwards; i++) all.Add(Way(ins[arm][inwards - outwards + i], outs[(arm + 2) % 4][i], 9)); all.Add(Way(ins[arm][inwards - 1], outs[(arm + 1) % 4][outwards - 1], 9));
        }
        Lanes.Link(all); return all;
    }

    /// <summary>Like a SPUI: a street of two lanes a way from west to east, and ramps from the south and the north whose left turns pass each other in one wide junction. Roads: 1 and 2 street, 3 and 4 ramps that arrive, 5 and 6 ramps that leave.</summary>
    private static List<LanePiece> Single(int lefts)
    {
        var all = new List<LanePiece>(); var ways = new List<LanePiece[]>();
        for (int q = 0; q < 4; q += 2)
        {
            int half = q / 2; Func<V, V, int, bool, bool, LanePiece> lane = (a, b, road, highway, stops) => { var l = new LanePiece { width = kWide, highway = highway, road = road, stops = stops, at = Line(Turned(a, q), Turned(b, q)) }; all.Add(l); return l; };
            // From the west: turning lanes in the middle, and two lanes that go on.
            var on = Enumerable.Range(0, 2).Select(i => lane(new V(-130, -(lefts + i + 0.5) * kWide), new V(-50, -(lefts + i + 0.5) * kWide), 1 + half, false, true)).ToArray(); var turning = Enumerable.Range(0, lefts).Select(i => lane(new V(-130, -(i + 0.5) * kWide), new V(-50, -(i + 0.5) * kWide), 1 + half, false, true)).ToArray();
            var away = Enumerable.Range(0, 2).Select(i => lane(new V(50, -(lefts + i + 0.5) * kWide), new V(130, -(lefts + i + 0.5) * kWide), 2 - half, false, false)).ToArray();
            V slope = new V(-0.3, 0.954), side = new V(slope.z, -slope.x), foot = new V(22, -38); var ramp = Enumerable.Range(0, lefts).Select(i => lane(foot + side * (i * kWide) - slope * 80, foot + side * (i * kWide), 3 + half, true, true)).ToArray();
            V up = new V(0.3, 0.954), across = new V(up.z, -up.x), head = new V(22, 38); var leaving = Enumerable.Range(0, lefts).Select(i => lane(head + across * (i * kWide), head + across * (i * kWide) + up * 80, 5 + half, true, false)).ToArray();
            for (int i = 0; i < 2; i++) ways.Add(new[] { on[i], away[i] }); for (int i = 0; i < lefts; i++) ways.Add(new[] { turning[i], leaving[i] }); for (int i = 0; i < lefts; i++) ways.Add(new[] { ramp[i], null, away[i] });
        }
        // A ramp's left turn ends in the lanes of the other half.
        var ramps = ways.Where(w => w.Length == 3).ToList(); for (int i = 0; i < lefts; i++) { ways.Add(new[] { ramps[i][0], ramps[lefts + i][2] }); ways.Add(new[] { ramps[lefts + i][0], ramps[i][2] }); }
        foreach (var w in ways.Where(w => w.Length == 2)) all.Add(Way(w[0], w[1], 9)); Lanes.Link(all); return all;
    }

    private static List<Stroke> Of(IEnumerable<Stroke> all, Rule rule) => all.Where(s => s.rule == rule).ToList();
    private static double Long(Stroke s) => s.at.Zip(s.at.Skip(1), (a, b) => (b.Flat - a.Flat).Length).Sum();
    /// <summary>Where a stroke lies as traffic from the south sees it: x to the right, z ahead.</summary>
    private static List<Stroke> South(IEnumerable<Stroke> all) => all.Where(s => s.road == 1).ToList();

    public static void Run()
    {
        Test("paint: stop lines", () =>
        {
            foreach (var g in Region.All) foreach (bool left in new[] { false, true })
            {
                string name = g.name + (left ? ", left" : ""); var lanes = Crossing(3, 2, 2, 16, false); if (left) lanes = Mirror(lanes); var all = StreetPaint.Paint(lanes, g, left); var stop = Of(all, Rule.Stop);
                Check(stop.Count == 4 && Of(all, Rule.Yield).Count == 0, $"{name}: {stop.Count} stop lines"); Check(stop.Select(s => s.road).OrderBy(r => r).SequenceEqual(new[] { 1, 2, 3, 4 }), name + ": wrong roads");
                var s1 = South(stop).Single(); double a = s1.at.Min(p => p.x), b = s1.at.Max(p => p.x), z = s1.at[0].z; Check(Math.Abs(s1.at[1].z - z) < 0.01, name + ": not square"); Check(left ? a < -10 && b < -0.05 && b > -0.5 : b > 10 && a > 0.05 && a < 0.5, $"{name}: from {a:0.0} to {b:0.0}");
                Check(z + s1.wide / 2 < -16.9 && z > -18.5, $"{name}: at {z:0.0}, a zebra crossing begins at -16");
            }
        });
        Test("paint: stop lines on odd roads", () =>
        {
            // One lane ends further on than the other, as where roads cross at a slant; and the road is a bend.
            var g = Region.All[0]; var l = new List<LanePiece> { new LanePiece { road = 1, width = 4, stops = true, highway = false, at = Line(new V(0, 0), new V(0, 60)) }, new LanePiece { road = 1, width = 4, stops = true, highway = false, at = Line(new V(4, 0), new V(4, 57)) } }; var s = StreetPaint.Paint(l, g, false).Single();
            Check(s.at.All(p => p.z < 56 && p.z > 54), "it does not lie before both lanes end"); Check(Math.Abs(Long(s) - 8) < 0.6, "it doesn't reach over both lanes");
            l[1].stops = false; s = StreetPaint.Paint(l, g, false).Single(); Check(s.at.All(p => p.x < 2.01), "a lane that runs on is closed"); l[0].stops = false; Check(StreetPaint.Paint(l, g, false).Count == 0, "paint where nobody stops");
            var bend = Enumerable.Range(0, 2).Select(i => new LanePiece { road = 1, width = 4, stops = true, highway = false, at = Enumerable.Range(0, 20).Select(k => { double t = k * 0.05, r = 40 + 4 * i; return new P(new V(-r * Math.Cos(t), r * Math.Sin(t)), 0); }).ToArray() }).ToList(); s = StreetPaint.Paint(bend, g, false).Single(); Check(s.at.Min(p => p.Flat.Length) > 38 && s.at.Max(p => p.Flat.Length) < 46.2 && Long(s) > 7.4, "it leaves the bend");
        });
        Test("paint: give way lines", () =>
        {
            foreach (var g in Region.All) foreach (bool left in new[] { false, true })
            {
                var lanes = Crossing(2, 2, 1, 14, true); if (left) lanes = Mirror(lanes); var all = StreetPaint.Paint(lanes, g, left); var y = Of(all, Rule.Yield); string name = g.name + (left ? ", left" : ""); Check(Of(all, Rule.Stop).Count == 0, name + ": a stop line"); Check(y.Count > 0 && y.All(s => s.road == 1 || s.road == 3), name + ": the main road gives way");
                Check(South(y).All(s => s.at.All(p => p.z < -13.99 && Math.Abs(p.x) < 7 && (left ? p.x < 0 : p.x > 0))), name + ": it lies outside of its lanes"); Check(y.All(s => Long(s) >= 0.3), name + ": a piece too short to draw");
                if (g.name == "England") Check(South(y).Where(s => s.wide == 0.2).Select(s => Math.Round(s.at[0].z, 2)).Distinct().Count() == 2, "England: not two rows"); if (g.name == "Germany") Check(South(y).All(s => Math.Abs(Long(s) - 0.5) < 0.01 && s.wide == 0.5), "Germany: no blocks");
            }
            var ramp = new LanePiece { road = 1, width = 4, yields = true, at = Line(new V(0, 0), new V(0, 50)), to = new[] { 1 } }; var joins = new LanePiece { road = 9, node = true, width = 4, at = Line(new V(0, 50), new V(2, 80)), to = new[] { 2 } }; var highway = new LanePiece { road = 2, width = 4, at = Line(new V(2, 80), new V(4, 140)) }; var three = new[] { ramp, joins, highway };
            Check(StreetPaint.Paint(three, Region.All[2], false).Count == 0, "a line across a ramp that joins a highway"); highway.highway = false; Check(StreetPaint.Paint(three, Region.All[2], false).Count > 0, "no line where a ramp meets a street");
        });
        Test("paint: lane lines before a junction", () =>
        {
            foreach (var g in Region.All)
            {
                var lanes = Crossing(3, 2, 2, 16, false); var to = Of(Painter.Paint(lanes, g, false), Rule.Lane).Where(s => s.at.All(p => p.z < -16.05 && Math.Abs(p.x - kWide) < 0.1)).OrderBy(s => -s.at.Max(p => p.z)).ToList(); double stop = South(Of(StreetPaint.Paint(lanes, g, false), Rule.Stop)).Single().at[0].z;
                Check(to.Count > 1 && Math.Abs(to[0].at.Max(p => p.z) - stop) < 0.6 && to[0].at.Max(p => p.z) < stop, $"{g.name}: the line doesn't end at the stop line"); if (g.name == "England") Check(to.Take(4).All(s => Math.Abs(Long(s) - 4) < 0.01), "England: no warning line"); else Check(Math.Abs(Long(to[0]) - (g.name == "China" ? 40 : 30)) < 0.5, $"{g.name}: solid for {Long(to[0]):0.0} m");
                Check(Of(Painter.Paint(lanes, g, false), Rule.Lane).Where(s => s.at.All(p => p.z < -16.05 && Math.Abs(p.x + kWide) < 0.1)).All(s => Long(s) < 10), g.name + ": solid on the way out");
            }
            // The road is made of two pieces, and the change lies in the first.
            foreach (var g in Region.All)
            {
                var two = new List<LanePiece>(); foreach (double x in new[] { 0, 4.0 }) { two.Add(new LanePiece { road = 1, width = 4, highway = false, at = Line(new V(x, 0), new V(x, 90)) }); two.Add(new LanePiece { road = 2, width = 4, highway = false, stops = true, at = Line(new V(x, 90), new V(x, 101)) }); } Lanes.Link(two); var s = Of(Painter.Paint(two, g, false), Rule.Lane).OrderBy(l => -l.at[0].z).ToList();
                // Paint ends where a piece ends, so what touches is one line.
                var whole = new List<double[]>(); foreach (var l in s) { double a = l.at[0].z, b = l.at.Last().z; if (whole.Count > 0 && whole.Last()[0] - b < 0.05) whole.Last()[0] = a; else whole.Add(new[] { a, b }); }
                if (g.name == "England") Check(whole.Take(5).All(l => Math.Abs(l[1] - l[0] - 4) < 0.35), "England: dashes break where pieces meet"); else Check(whole[0][1] - whole[0][0] - (g.name == "China" ? 40 : 30) is double more && more > -0.1 && more < g.street.dash, /* the dash before it may touch it */ g.name + $": {whole[0][1] - whole[0][0]:0.0} m over two pieces");
            }
        });
        Test("paint: lines through a junction", () =>
        {
            foreach (var g in Region.All) foreach (bool left in new[] { false, true })
            {
                Func<List<LanePiece>, List<Stroke>> guides = l => Of(StreetPaint.Paint(left ? Mirror(l) : l, g, left), Rule.Guide); string name = g.name + (left ? ", left" : ""); Check(guides(Crossing(2, 2, 1, 14, false)).Count == 0, name + ": lines where only one lane turns");
                var two = guides(Crossing(3, 2, 2, 16, false)); Check(two.Count >= 8 && two.All(s => s.road == 9), $"{name}: {two.Count} dashes for two lanes that turn"); Check(two.All(s => s.at.All(p => Math.Abs(p.x) < 13 && Math.Abs(p.z) < 13)), name + ": they lie on a zebra crossing");
                var one = guides(Single(1)); var both = guides(Single(2)); Check(one.Count > 20 && both.Count > one.Count * 1.5, $"{name}: SPUI, {one.Count} and {both.Count}");
            }
        });
        Test("paint: lanes that change sides", () =>
        {
            // The two directions of a street cross at 40 degrees, as in a diverging diamond.
            var l = new List<LanePiece>(); foreach (int way in new[] { 1, -1 }) for (int i = 0; i < 2; i++) { V go = new V(0.94 * way, 0.342), side = new V(go.z, -go.x) * ((i - 0.5) * kWide); l.Add(new LanePiece { node = true, road = 9, highway = false, width = kWide, at = Line(go * -25 + side, go * 25 + side) }); }
            foreach (var g in Region.All) Check(StreetPaint.Paint(l, g, false).Count(s => s.rule == Rule.Guide) > 8, g.name + ": no lines");
            for (int i = 2; i < 4; i++) l[i].at = l[i].at.Reverse().ToArray(); Check(StreetPaint.Paint(l, Region.All[0], false).Count == 0, "lines where two roads just cross");
        });
        Test("paint: pictures of streets", () =>
        {
            Check(s_Names.SequenceEqual(Region.All.Select(r => r.name)), "a region without numbers for streets"); string to = Environment.GetEnvironmentVariable("PAINT"); if (to == null) return; var o = new JObject();
            foreach (var g in Region.All) foreach (var c in new Dictionary<string, List<LanePiece>> { ["crossing"] = Crossing(3, 2, 2, 16, false), ["yield"] = Crossing(2, 2, 1, 14, true), ["spui"] = Single(2) })
            {
                bool left = g.name == "England" || g.name == "Japan"; var lanes = left ? Mirror(c.Value) : c.Value; var roads = Mirror(lanes.Where(l => !l.node).ToList()); foreach (var l in roads) l.to = null; roads = Mirror(roads); var s = Painter.Paint(roads, g, left).Concat(StreetPaint.Paint(lanes, g, left)); Func<P[], JArray> places = at => new JArray(at.Select(p => new JArray(Math.Round(p.x, 3), Math.Round(p.z, 3))));
                o[g.name + " " + c.Key] = new JObject { ["lanes"] = new JArray(lanes.Select(l => new JObject { ["w"] = l.width, ["at"] = places(l.at) })), ["paint"] = new JArray(s.Select(x => new JObject { ["w"] = x.wide, ["y"] = x.yellow, ["at"] = places(x.at) })) };
            }
            File.WriteAllText(System.IO.Path.Combine(to, "streets.json"), o.ToString(Newtonsoft.Json.Formatting.None));
        });
    }
}
