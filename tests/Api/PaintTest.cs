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
    private static List<Stroke> Of(List<Stroke> all, Rule rule) => all.Where(s => s.rule == rule).ToList();

    internal static Drawn Plan(FakeCity city, string type)
    {
        var c = new Choice(); c.Pick(Solver.Recipes.First(r => r.name == type)); Solving.game = city; var aim = Aim.At(city, new V(0, 0), c); var r = JObject.Parse(Api.Solve(c.Ask(aim, 20).ToString(), null, default).Result);
        return ((JArray)r["plans"]).Count == 0 ? null : Drawn.Of(r["plans"][0], aim, 0);
    }

    public static void Run()
    {
        Test("paint: two lanes side by side", () =>
        {
            foreach (var g in Region.All)
            {
                var all = Painter.Paint(new[] { Lane(0, 200, z => 0), Lane(200, 400, z => 0), Lane(0, 400, z => kWide) }, g, false); var dashes = Of(all, Rule.Lane); int want = (int)Math.Ceiling(400 / (g.dash + g.gap));
                Check(Math.Abs(dashes.Count - want) <= 1, $"{g.name}: {dashes.Count} dashes, not {want}"); Check(dashes.Take(dashes.Count - 1).All(d => Math.Abs(Long(d) - g.dash) < 0.02), g.name + ": a dash has the wrong length"); Check(dashes.All(d => d.at.All(p => Math.Abs(p.x - 2) < 0.01)), g.name + ": they lie beside the line");
                var gaps = dashes.OrderBy(d => d.at[0].z).ToList(); Check(gaps.Zip(gaps.Skip(1), (a, b) => b.at[0].z - a.at.Last().z).All(x => Math.Abs(x - g.gap) < 0.02), g.name + ": a gap is wrong where one piece of road ends");
                var edges = Of(all, Rule.Edge); Check(edges.Count == 2 && edges.All(e => Math.Abs(Long(e) - 400) < 0.1), $"{g.name}: {edges.Count} edges"); Check(edges.Single(e => e.at[0].x < 0).yellow == g.yellow && !edges.Single(e => e.at[0].x > 0).yellow, g.name + ": the wrong edge is yellow"); Check(all.Count == dashes.Count + 2, g.name + ": there is more");
            }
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
        foreach (string type in Catalog.Tiles.Where(t => t.type != null).Select(t => t.type)) Test("paint: " + type, () =>
        {
            var city = new FakeCity(); var plan = Plan(city, type); Check(plan != null, "no plan"); if (plan == null) return; var lanes = Painter.Lanes(plan, n => city.Roads.FirstOrDefault(r => r.name == n), false); string to = Environment.GetEnvironmentVariable("PAINT"); var all = new JObject();
            foreach (var g in Region.All)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew(); var s = Painter.Paint(lanes, g, false); double ms = clock.Elapsed.TotalMilliseconds; Check(ms < 3000, $"{g.name}: {ms:0} ms"); Check(s.All(x => x.at.Length > 1 && x.at.All(p => !double.IsNaN(p.x + p.y + p.z))), g.name + ": no number");
                Check(Of(s, Rule.Edge).Count > 3 && Of(s, Rule.Edge).Sum(Long) > plan.across, g.name + ": hardly an edge is painted"); if (g == Region.All[0]) Console.WriteLine($"  {type}: {lanes.Count} lanes, " + string.Join(", ", s.GroupBy(x => x.rule).OrderBy(x => x.Key).Select(x => $"{x.Count()} {x.Key}")) + $", {ms:0} ms");
                all[g.name] = new JArray(s.Select(x => new JObject { ["w"] = x.wide, ["y"] = x.yellow, ["r"] = x.rule.ToString(), ["at"] = new JArray(x.at.Select(p => new JArray(Math.Round(p.x, 2), Math.Round(p.y, 1), Math.Round(p.z, 2)))) }));
            }
            // For pictures: the folder in PAINT gets the lanes and the paint.
            if (to != null) File.WriteAllText(System.IO.Path.Combine(to, new string(type.Where(char.IsLetterOrDigit).ToArray()) + ".json"), new JObject { ["lanes"] = new JArray(lanes.Select(l => new JObject { ["w"] = l.width, ["at"] = new JArray(l.at.Select(p => new JArray(Math.Round(p.x, 2), Math.Round(p.y, 1), Math.Round(p.z, 2)))) })), ["paint"] = all }.ToString(Newtonsoft.Json.Formatting.None));
        });
    }
}
