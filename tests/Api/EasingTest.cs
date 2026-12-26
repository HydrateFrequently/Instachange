using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Instachange;
using Newtonsoft.Json.Linq;
using RampSolver;
using static ApiTest;

/// <summary>Tests the softer curves of ramps: on a joint made up here, and on every type. The plans have no ways through their junctions, so these are made here as the game makes them.</summary>
internal static class EasingTest
{
    private static V Unit(V v) => v * (1 / Math.Max(1e-9, v.Length));
    private static V Right(V v) => new V(v.z, -v.x);
    private static double Turn(V a, V b) => Math.Acos(Math.Max(-1, Math.Min(1, Unit(a).Dot(Unit(b)))));
    private static P[] Places(Curved c, double from = 0, double until = 1) { int n = Math.Max(4, (int)Math.Ceiling(c.Length * (until - from) / 2)); return Enumerable.Range(0, n + 1).Select(i => c.At(from + (until - from) * i / n)).ToArray(); }
    private static double Long(P[] at) => at.Zip(at.Skip(1), (a, b) => (b.Flat - a.Flat).Length).Sum();

    // ---- junctions ----

    /// <summary>A lane between two others as the game lays it: with the direction of each at its end, nearly a piece of a circle.</summary>
    private static LanePiece Between(LanePiece a, LanePiece b, int node)
    {
        P p = a.at.Last(), q = b.at[0]; V u = Unit(p.Flat - a.at[a.at.Length - 2].Flat), v = Unit(b.at[1].Flat - q.Flat); double turn = Turn(u, v), h = (q.Flat - p.Flat).Length * (turn < 0.001 ? 1 / 3.0 : 2 / 3.0 * Math.Tan(turn / 4) / Math.Sin(turn / 2));
        return new LanePiece { at = Places(new Curved(p, new P(p.Flat + u * h, p.y), new P(q.Flat - v * h, q.y), q)), width = a.width, node = true, road = node };
    }

    /// <summary>
    /// The lanes of a plan as the game has them. Where more than two roads meet, it cuts each back by at least 2 m and half the width of the widest highway (read from its code), and further
    /// until it is clear of the others. The two borders of a road are cut apart from each other; a lane near the middle ends about halfway.
    /// </summary>
    private static List<LanePiece> Lay(Drawn plan, Func<string, RoadType> type)
    {
        var r = new List<LanePiece>(); var ends = new List<(int node, bool begins, LanePiece lane, P at, V way)>(); var curves = plan.roads.Select(q => new Curved(q.curve[0], q.curve[1], q.curve[2], q.curve[3])).ToList(); Func<int, double> wide = i => type(plan.roads[i].prefab)?.width ?? 8;
        Func<int, bool, double> cut = (i, begins) =>
        {
            int node = begins ? plan.roads[i].from : plan.roads[i].to; var others = Enumerable.Range(0, curves.Count).Where(j => j != i && (plan.roads[j].from == node || plan.roads[j].to == node)).ToList(); if (others.Count < 2) return 0;
            double least = 2 + others.Append(i).Max(wide) / 2, clear = least, length = curves[i].Length; V way = begins ? curves[i].Along(0) : curves[i].Along(1) * -1;
            foreach (int j in others) { V o = plan.roads[j].from == node ? curves[j].Along(0) : curves[j].Along(1) * -1; if (o.Dot(way) < 0.5) continue; for (double s = least; s < length / 2; s += 0.5) { if (curves[j].Distance(curves[i].At(begins ? s / length : 1 - s / length).Flat, out _) >= (wide(i) + wide(j)) / 2 + 0.5) break; clear = Math.Max(clear, s); } }
            return Math.Min(0.45, (least + clear) / 2 / length);
        };
        for (int i = 0; i < plan.roads.Count; i++)
        {
            var q = plan.roads[i]; var k = type(q.prefab); var one = new Drawn(); one.roads.Add(q); double a = cut(i, true), b = cut(i, false);
            foreach (var l in Painter.Lanes(one, type, false))
            {
                bool back = (l.at[0].Flat - curves[i].a.Flat).Length > (l.at[0].Flat - curves[i].d.Flat).Length; int n = l.at.Length - 1; P first = l.at[0], last = l.at[n]; V go = l.at[1].Flat - first.Flat, stop = last.Flat - l.at[n - 1].Flat; double from = back ? b : a, until = 1 - (back ? a : b);
                var c = Easing.Fit(l.at, out _); l.at = Places(c, from, until); l.road = i; l.highway = k.highway; r.Add(l); ends.Add((back ? q.to : q.from, true, l, first, go)); ends.Add((back ? q.from : q.to, false, l, last, stop));
            }
        }
        foreach (var g in ends.GroupBy(e => e.node)) foreach (var a in g.Where(e => !e.begins)) foreach (var b in g.Where(e => e.begins)) if (a.lane.road != b.lane.road && a.lane.highway && b.lane.highway && (a.at.Flat - b.at.Flat).Length < 1 && Turn(a.way, b.way) < 0.6 && (a.lane.at.Last().Flat - b.lane.at[0].Flat).Length > 1) r.Add(Between(a.lane, b.lane, 100000 + g.Key));
        return r;
    }

    /// <summary>A highway of four lanes whose outer one leaves at this many degrees, or with all traffic the other way, joins.</summary>
    private static List<LanePiece> Exit(double degrees, bool joins, double x0 = 0, int road = 0)
    {
        double turn = degrees * Math.PI / 180; Func<double, double, LanePiece> lane = null; var r = new List<LanePiece>(); Func<P, P, int, LanePiece> make = (a, b, of) => new LanePiece { at = Places(new Curved(a, new P(a.Flat + (b.Flat - a.Flat) * (1 / 3.0), 0), new P(a.Flat + (b.Flat - a.Flat) * (2 / 3.0), 0), b)), width = 4, road = of };
        for (int i = 0; i < 4; i++) { double x = x0 + i * 4; r.Add(make(new P(new V(x, -100), 0), new P(new V(x, -12), 0), road)); V far = new V(Math.Sin(turn), Math.Cos(turn)), foot = new V(x, 0); r.Add(i < 3 ? make(new P(new V(x, 14), 0), new P(new V(x, 120), 0), road + 1) : make(new P(foot + far * 16, 0), new P(foot + far * 75, 0), road + 2)); }
        if (joins) foreach (var l in r) l.at = l.at.Reverse().ToArray(); for (int i = 0; i < 4; i++) r.Add(joins ? Between(r[2 * i + 1], r[2 * i], road + 3) : Between(r[2 * i], r[2 * i + 1], road + 3)); return r;
    }

    // ---- measures ----

    private static List<LanePiece> Apply(List<LanePiece> lanes, Dictionary<LanePiece, double[]> aside) => lanes.Select(l => new LanePiece { at = aside.TryGetValue(l, out var d) ? Easing.Moved(l.at, d) : l.at, width = l.width, road = l.road, node = l.node, highway = l.highway, to = l.to }).ToList();
    private static double Bend(LanePiece l) { var c = Easing.Fit(l.at, out _); return Enumerable.Range(0, 65).Max(i => Math.Abs(Easing.Bend(c, i / 64.0))); }

    /// <summary>
    /// Metres of a lane where another one that goes the same way lies right beside it on this side: no gap wider than 0.45 m, which is where Painter ends the dashes. near: the least distance
    /// between the middles of the two there.
    /// </summary>
    private static double Beside(LanePiece l, List<LanePiece> others, int side, out double near)
    {
        const double step = 0.25; double r = 0; near = 1e9;
        for (int i = 0; i + 1 < l.at.Length; i++)
        {
            V d = l.at[i + 1].Flat - l.at[i].Flat, u = Unit(d), right = Right(u); int n = Math.Max(1, (int)Math.Round(d.Length / step));
            for (int k = 0; k < n; k++)
            {
                V p = l.at[i].Flat + d * ((k + 0.5) / n); bool any = false;
                foreach (var o in others) for (int j = 0; j + 1 < o.at.Length; j++) { V a = o.at[j].Flat - p, b = o.at[j + 1].Flat - p; double sa = a.Dot(u), sb = b.Dot(u); if (sa > 0 || sb <= 0 || Math.Abs(o.at[j].y - l.at[i].y) > 2.5) continue; double x = (a + (b - a) * (-sa / (sb - sa))).Dot(right) * side, gap = x - (l.width + o.width) / 2; if (gap < -0.2) continue; near = Math.Min(near, x); any |= gap <= 0.45; }
                if (any) r += d.Length / n;
            }
        }
        return r;
    }

    /// <summary>All rules that hold whatever the lanes are.</summary>
    private static void Rules(string name, List<LanePiece> lanes, Dictionary<LanePiece, double[]> aside, double atEnds)
    {
        var after = Apply(lanes, aside); Func<P[], double[]> box = at => new[] { at.Min(p => p.x), at.Max(p => p.x), at.Min(p => p.z), at.Max(p => p.z) }; var boxes = lanes.Select(l => box(l.at)).ToList();
        for (int i = 0; i < lanes.Count; i++)
        {
            LanePiece was = lanes[i], now = after[i]; var next = Enumerable.Range(0, lanes.Count).Where(j => j != i && boxes[j][0] < boxes[i][1] + 7 && boxes[j][1] > boxes[i][0] - 7 && boxes[j][2] < boxes[i][3] + 7 && boxes[j][3] > boxes[i][2] - 7).ToList(); if (!aside.ContainsKey(was) && !next.Any(j => aside.ContainsKey(lanes[j]))) continue;
            foreach (int side in new[] { -1, 1 })
            {
                double before = Beside(was, next.Select(j => lanes[j]).ToList(), side, out double n0), then = Beside(now, next.Select(j => after[j]).ToList(), side, out double n1); Check(then > before - 0.3, $"{name}: a lane lies beside another for {then:0.0} m, not {before:0.0}"); Check(n1 > Math.Min(n0, was.width) - 0.03, $"{name}: a lane comes to {n1:0.00} m from another, not {n0:0.00}");
            }
            if (!aside.TryGetValue(was, out var d)) continue; Check(d.Length == was.at.Length && d.All(v => Math.Abs(v) <= Easing.kMost + 0.01), $"{name}: a lane moves {d.Max(Math.Abs):0.00} m"); Check(Math.Abs(d[0]) <= atEnds + 0.01 && Math.Abs(d.Last()) <= atEnds + 0.01, $"{name}: an end moves {d[0]:0.00} and {d.Last():0.00} m");
            var c = Easing.Bent(was.at, d, out double off); Check(off < 0.05, $"{name}: {off:0.000} m beside the one curve"); if (!was.node) Check(Easing.Curviness(c) <= Math.Max(Easing.kPassing, Easing.Curviness(Easing.Fit(was.at, out _)) * 1.01), name + ": no changing lanes any more where it was allowed");
            foreach (int j in was.to) { P e = c.d, s = after[j].at[0]; Check((e.Flat - s.Flat).Length < (was.at.Last().Flat - lanes[j].at[0].Flat).Length + 0.01, $"{name}: a gap of {(e.Flat - s.Flat).Length:0.00} m"); double kink = Turn(c.Along(1), (aside.TryGetValue(lanes[j], out var e2) ? Easing.Bent(lanes[j].at, e2, out _) : Easing.Fit(lanes[j].at, out _)).Along(0)), had = Turn(Easing.Fit(was.at, out _).Along(1), Easing.Fit(lanes[j].at, out _).Along(0)); Check(kink < had + 0.006, $"{name}: a kink of {kink * 180 / Math.PI:0.00} degrees, not {had * 180 / Math.PI:0.00}, at {s.Flat}, node {was.node} ends {d[0]:0.00} {d.Last():0.00} n {was.at.Length} next {after[j].at.Length} long {Long(was.at):0} {Long(lanes[j].at):0}"); }
        }
    }

    public static void Run()
    {
        foreach (double ends in new[] { 0, 1.0 }) foreach (bool joins in new[] { false, true }) Test($"easing: one ramp {(joins ? "joins" : "leaves")}, ends move by {ends} m", () =>
        {
            var lanes = Exit(15, joins); var aside = Easing.Of(lanes, ends); Rules("ramp", lanes, aside, ends); var after = Apply(lanes, aside); int way = 11, ramp = 7, own = 6; Check(aside.Count == (ends == 0 ? 2 : 3) && aside.ContainsKey(lanes[way]) && aside.ContainsKey(lanes[ramp]), $"{aside.Count} lanes move"); if (!aside.ContainsKey(lanes[way])) return;
            Func<int, Curved> old = i => Easing.Fit(lanes[i].at, out _), now = i => aside.TryGetValue(lanes[i], out var d) ? Easing.Bent(lanes[i].at, d, out _) : old(i); double was = Bend(lanes[way]), then = Bend(after[way]); Check(then < was * (ends == 0 ? 0.88 : 0.68), $"a radius of {1 / then:0} m, not of {1 / was:0}");
            // No wiggle: before and behind it bends the other way by no more than a radius of 400 m.
            foreach (int i in new[] { own, way, ramp }) Check(Enumerable.Range(0, 65).All(k => Easing.Bend(now(i), k / 64.0) * (joins ? -1 : 1) > -0.0025), $"lane {i} bends to and fro");
            Func<Func<int, Curved>, double> leap = c => { int a = joins ? ramp : own, b = joins ? own : ramp; return Math.Max(Math.Abs(Easing.Bend(c(a), 1) - Easing.Bend(c(way), 0)), Math.Abs(Easing.Bend(c(way), 1) - Easing.Bend(c(b), 0))); }; Check(leap(now) < leap(old) * 1.02, $"the bend leaps by {leap(now):0.0000}, not {leap(old):0.0000}");
            Console.WriteLine($"  radius {1 / was:0} -> {1 / then:0} m, leap {leap(old):0.0000} -> {leap(now):0.0000}; " + string.Join(", ", new[] { own, way, ramp }.Where(i => aside.ContainsKey(lanes[i])).Select(i => $"{aside[lanes[i]].Min():0.00}..{aside[lanes[i]].Max():0.00}")));
        });
        Test("easing: what lies far away changes nothing", () =>
        {
            foreach (double ends in new[] { 0, 1.0 })
            {
                var one = Exit(15, false); var two = Exit(12, true, 400, 10); var a = Easing.Of(one, ends); var again = Exit(15, false); var both = Easing.Of(two.Concat(again.AsEnumerable().Reverse()).ToList(), ends);
                for (int i = 0; i < one.Count; i++) { bool moves = a.TryGetValue(one[i], out var d); Check(moves == both.TryGetValue(again[i], out var e), "another lane moves"); if (moves) Check(d.Zip(e, (x, y) => Math.Abs(x - y)).Max() < 1e-9, "a lane moves by something else"); }
                Check(both.Count > a.Count, "the other ramp stays");
            }
        });
        Test("easing: lanes that stay", () =>
        {
            foreach (double ends in new[] { 0, 1.0 }) { Check(Easing.Of(Exit(2, false), ends).Count == 0, "a joint that hardly turns"); var street = Exit(15, false); foreach (var l in street) l.highway = false; Check(Easing.Of(street, ends).Count == 0, "a street"); Check(Easing.Of(Exit(15, false).Where(l => !l.node).ToList(), ends).Count == 0, "no ways through the junction"); }
        });
        Test("easing: one curve for each lane", () =>
        {
            // A bend of 100 m radius that moves by up to 1 m at one end.
            var c = new Curved(new P(new V(0, 0), 0), new P(new V(0, 26), 1), new P(new V(10, 50), 3), new P(new V(28, 70), 4)); var at = Places(c); int n = at.Length - 1; var d = Enumerable.Range(0, n + 1).Select(i => { double x = i / (double)n; return x * x * (3 - 2 * x); }).ToArray();
            var b = Easing.Bent(at, d, out double off); Check(off < 0.05, $"{off:0.000} m"); Check((b.d.Flat - c.d.Flat).Length is double by && Math.Abs(by - 1) < 0.001 && (b.a.Flat - c.a.Flat).Length < 1e-9 && Math.Abs(b.d.y - 4) < 1e-9 && Math.Abs(b.At(0.5).y - c.At(0.5).y) < 0.05, "its ends or its height are wrong"); Check(Turn(b.Along(1), c.Along(1)) < 0.003, $"it ends {Turn(b.Along(1), c.Along(1)):0.0000} aside");
            var same = Easing.Fit(at, out off); Check(off < 0.01 && (same.At(0.5).Flat - c.At(0.5).Flat).Length < 0.5, $"a curve is not found again: {off:0.000} m");
        });
        string to = Environment.GetEnvironmentVariable("EASING");
        foreach (string type in Catalog.Tiles.Where(t => t.type != null).Select(t => t.type)) Test("easing: " + type, () =>
        {
            var city = new FakeCity(); var plan = PaintTest.Plan(city, type); Check(plan != null, "no plan"); if (plan == null) return; var lanes = Lay(plan, n => city.Roads.FirstOrDefault(r => r.name == n)); var all = new JObject();
            foreach (double ends in new[] { 0, 1.0 })
            {
                var clock = System.Diagnostics.Stopwatch.StartNew(); var aside = Easing.Of(lanes, ends); double ms = clock.Elapsed.TotalMilliseconds; Rules($"{type}, ends {ends}", lanes, aside, ends); var after = Apply(lanes, aside); var ways = Enumerable.Range(0, lanes.Count).Where(i => lanes[i].node && aside.ContainsKey(lanes[i])).ToList(); int bent = lanes.Count(l => l.node && Turn(l.at[1].Flat - l.at[0].Flat, l.at.Last().Flat - l.at[l.at.Length - 2].Flat) > 0.05);
                Console.WriteLine($"  {type}, ends {ends}: {ways.Count} of {bent} ways, moved {(aside.Count == 0 ? 0 : aside.Values.Max(d => d.Max(Math.Abs))):0.00} m, radius " + (ways.Count == 0 ? "" : $"{ways.Average(i => 1 / Bend(lanes[i])):0} -> {ways.Average(i => 1 / Bend(after[i])):0}") + $", {ms:0} ms");
                all[ends.ToString("0")] = new JArray(after.Select(l => new JArray(l.at.Select(p => new JArray(Math.Round(p.x, 3), Math.Round(p.z, 3))))));
            }
            if (to != null) { all["was"] = new JArray(lanes.Select(l => new JArray(l.at.Select(p => new JArray(Math.Round(p.x, 3), Math.Round(p.z, 3)))))); File.WriteAllText(System.IO.Path.Combine(to, new string(type.Where(char.IsLetterOrDigit).ToArray()) + ".json"), all.ToString(Newtonsoft.Json.Formatting.None)); }
        });
    }
}
