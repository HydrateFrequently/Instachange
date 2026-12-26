using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Instachange;
using Newtonsoft.Json.Linq;
using RampSolver;
using static ApiTest;

/// <summary>Tests the arrows and words: on lanes made up here, and on every type in every region.</summary>
internal static class SignTest
{
    private const int kLeft = 1, kAhead = 2, kRight = 4;

    /// <summary>A lane along z. mirror: the same with left and right swapped, for traffic on the left.</summary>
    private static LanePiece Lane(double from, double to, Func<double, double> x, bool mirror = false, int road = 0)
    {
        int n = Math.Max(2, (int)Math.Ceiling(Math.Abs(to - from) / 4)); return new LanePiece { width = 4, road = road, at = Enumerable.Range(0, n + 1).Select(i => { double z = from + (to - from) * i / n; return new P(new V(mirror ? -x(z) : x(z), z), 0); }).ToArray() };
    }
    /// <summary>A highway of two lanes, and one beside it that begins at z = from and leaves at 600.</summary>
    private static List<LanePiece> Exit(double from, bool mirror, int lanes = 1)
    {
        var r = new List<LanePiece>(); foreach (var c in new[] { new[] { 0.0, 300 }, new[] { 300.0, 600 }, new[] { 600.0, 900 } }) for (int i = 0; i < 2; i++) { int k = i; r.Add(Lane(c[0], c[1], z => 4 * k, mirror, 1 + (int)c[0] / 300)); }
        for (int i = 0; i < lanes; i++) { int k = i; r.Add(Lane(from, 600, z => 8 + 4 * k, mirror, 2)); r.Add(Lane(600, 800, z => 8 + 4 * k + (z - 600) * 0.12, mirror, 9)); } return r;
    }
    private static List<Stroke> Of(IList<LanePiece> lanes, string region, bool left = false) { foreach (var l in lanes) l.to = null; Lanes.Link(lanes); return Signs.Paint(lanes, Region.All.First(r => r.name == region), left); }
    private static Region Named(string n) => Region.All.First(r => r.name == n);

    /// <summary>Strokes that belong together, found by their places.</summary>
    private static List<List<Stroke>> Groups(IEnumerable<Stroke> all)
    {
        var r = new List<List<Stroke>>(); foreach (var s in all) { var hit = r.Where(g => g.Any(o => o.at.Any(p => s.at.Any(q => (p.Flat - q.Flat).Length < 2.2 && Math.Abs(p.y - q.y) < 2)))).ToList(); var n = new List<Stroke> { s }; foreach (var h in hit) { n.AddRange(h); r.Remove(h); } r.Add(n); } return r;
    }

    /// <summary>The four corners of each straight part of a stroke.</summary>
    private static IEnumerable<V[]> Boxes(V[] at, double wide)
    {
        for (int i = 0; i + 1 < at.Length; i++) { V d = at[i + 1] - at[i]; double l = d.Length; if (l < 1e-9) continue; V s = new V(d.z, -d.x) * (wide / 2 / l); yield return new[] { at[i] + s, at[i] - s, at[i + 1] - s, at[i + 1] + s }; }
    }

    /// <summary>Every corner of every sign lies in a lane, away from its lines, and no two signs lie over each other.</summary>
    private static void Neat(IList<LanePiece> lanes, List<Stroke> all, string name)
    {
        var places = lanes.SelectMany(l => l.at.Zip(l.at.Skip(1), (a, b) => new { a, b, l.width })).ToList();
        foreach (var s in all) { Check(s.at.Length > 1 && s.wide > 0.05 && s.at.All(p => !double.IsNaN(p.x + p.y + p.z)), name + ": no line"); foreach (var c in Boxes(s.at.Select(p => p.Flat).ToArray(), s.wide).SelectMany(b => b)) { double off = 1e9; foreach (var q in places) { if (Math.Abs(q.a.y - s.at[0].y) > 3) continue; V d = q.b.Flat - q.a.Flat; double t = Math.Max(0, Math.Min(1, (c - q.a.Flat).Dot(d) / Math.Max(1e-9, d.Dot(d)))); off = Math.Min(off, (c - q.a.Flat - d * t).Length - q.width / 2); } Check(off < -0.2, $"{name}: a {s.rule} reaches a line at {c}: {off:0.00}"); } }
        var ends = all.Select(s => new { s, m = s.at[0], o = s.at.Last() }).ToList(); Check(ends.GroupBy(e => $"{e.m.x:0.00} {e.m.y:0} {e.m.z:0.00} {e.o.x:0.00} {e.o.z:0.00} {e.s.wide:0.000}").All(g => g.Count() == 1), name + ": the same twice");
    }

    public static void Run()
    {
        Test("signs: a lane that leaves", () =>
        {
            foreach (bool left in new[] { false, true }) foreach (var g in Region.All)
            {
                var lanes = Exit(300, left); var s = Of(lanes, g.name, left); string name = g.name + (left ? ", left" : ""); Neat(lanes, s, name); int sign = left ? -1 : 1; var arrows = s.Where(x => x.rule == Rule.Arrow).ToList();
                Check(arrows.Count >= 8, $"{name}: {arrows.Count}"); var there = arrows.Where(x => x.at[0].x * sign > 6).ToList(); Check(there.Count > 0 && there.All(x => x.at[0].z > 300 && x.at[0].z < 600), name + ": not in the lane"); if (g.name != "China") Check(there.Count == arrows.Count, name + ": arrows in a lane that stays");
                foreach (var a in Groups(there)) { double tail = a.OrderBy(x => x.at.Min(p => p.z)).First().at[0].x; Check(a.SelectMany(x => x.at).Average(p => p.x * sign) > tail * sign + 0.1, name + ": it points to the wrong side"); Check(a.Count <= 8, $"{name}: {a.Count} strokes"); }
                var words = s.Where(x => x.rule == Rule.Word).ToList(); Check(words.Any() == (g.name == "USA"), name + ": words"); Check(s.All(x => x.road > 0 && x.road < 9), name + ": the road is missing");
            }
        });
        Test("signs: EXIT ONLY reads from bottom to top", () =>
        {
            var s = Of(Exit(400, false), "USA"); var words = Groups(s.Where(x => x.rule == Rule.Word)).OrderBy(g => g.Min(x => x.at.Min(p => p.z))).ToList(); var by = s.Where(x => x.rule == Rule.Word).GroupBy(x => (int)(x.at[0].z / 6)).OrderBy(g => g.Key).ToList();
            double tip = s.Where(x => x.rule == Rule.Arrow).Max(x => x.at.Max(p => p.z)); Check(tip > 570 && tip < 590, $"the arrow ends at {tip:0}"); Check(s.Where(x => x.rule == Rule.Word).Max(x => x.at.Max(p => p.z)) < tip - 5, "a word after the last arrow");
            // E, X, I, T are 4 + 2 + 1 + 2 lines; O, N, L, Y are 4 + 3 + 2 + 3.
            Check(by.First().Count() == 9 && by.Skip(1).First().Count() == 12, "the words are in the wrong order: " + string.Join(" ", by.Select(g => g.Count())));
            var e = by.First().OrderBy(x => x.at.Average(p => p.x)).First(); Check(e.at[0].x < 8, "written backwards"); Check(Math.Abs(by.First().Min(x => x.at.Min(p => p.x)) + by.First().Max(x => x.at.Max(p => p.x)) - 16) < 0.3, "not in the middle");
        });
        Test("signs: a highway lane that leaves", () =>
        {
            foreach (var g in Region.All) { var lanes = Exit(0, false); var s = Of(lanes, g.name); Neat(lanes, s, g.name); var a = s.Where(x => x.rule == Rule.Arrow).ToList(); Check(a.Count >= 8 && a.All(x => x.at[0].x > 6), g.name + ": arrows"); Check(a.Max(x => x.at[0].z) - a.Min(x => x.at[0].z) > 100, g.name + ": only at the end"); }
            Check(Of(Exit(450, false), "England").Count == 0, "England has no arrows in a short lane that leaves"); Check(Of(Exit(560, false), "USA").All(x => x.rule == Rule.Arrow), "words where there is no room"); Check(Of(Exit(592, false), "USA").Count == 0, "an arrow where there is no room");
        });
        Test("signs: two lanes that leave", () => { var lanes = Exit(300, false, 2); var s = Of(lanes, "Germany"); Neat(lanes, s, "two"); Check(s.Any(x => x.at[0].x > 10) && s.Any(x => x.at[0].x > 6 && x.at[0].x < 10) && s.Any(x => Math.Abs(x.at[0].x - 4) < 1), "a lane has none"); Check(s.All(x => x.at[0].x > 2), "the lane further in has some"); });
        Test("signs: one lane with two ways", () =>
        {
            var lanes = new List<LanePiece> { Lane(0, 300, z => 0), Lane(0, 300, z => 4), Lane(300, 600, z => 0), Lane(300, 600, z => 4), Lane(300, 500, z => 4 + (z - 300) * (z - 300) * 0.001) }; var s = Of(lanes, "USA"); Neat(lanes, s, "both");
            Check(s.Count > 0 && s.All(x => x.rule == Rule.Arrow && x.at[0].x > 2 && x.at[0].z < 300), "arrows in the right lane, no words: " + string.Join(" ", s.Select(x => $"{x.rule} {x.at[0].Flat}").Take(9))); var a = Groups(s)[0]; Check(a.Any(x => Math.Abs(x.at.Last().x - x.at[0].x) < 0.01 && x.at.Last().z - x.at[0].z > 5) && a.Any(x => x.at.Last().x > x.at[0].x + 0.4), "not an arrow with two heads");
        });
        Test("signs: a lane that ends", () =>
        {
            foreach (bool left in new[] { false, true }) foreach (var g in Region.All)
            {
                var lanes = new List<LanePiece> { Lane(0, 400, z => 0, left), Lane(0, 400, z => 4, left), Lane(400, 800, z => 0, left), Lane(400, 800, z => 4, left), Lane(100, 400, z => 8, left) }; var s = Of(lanes, g.name, left); string name = g.name + (left ? ", left" : ""); Neat(lanes, s, name); int sign = left ? -1 : 1;
                Check(s.Count >= 8 && s.All(x => x.rule == Rule.Arrow && x.at[0].x * sign > 6 && x.at[0].z < 400), name + ": arrows"); foreach (var a in Groups(s)) { var top = a.OrderByDescending(x => x.at.Max(p => p.z)).First(); Check(top.at.OrderByDescending(p => p.z).First().x * sign < 8, name + ": to the wrong side"); }
            }
            var over = new List<LanePiece> { Lane(0, 400, z => 0), Lane(0, 400, z => 4), Lane(0, 400, z => 8), Lane(400, 800, z => 0), Lane(400, 440, z => 4), Lane(400, 440, z => 8 - (z - 400) * 0.1), Lane(440, 800, z => 4) }; Check(Of(over, "Germany").Count > 0, "a lane that goes over into the next");
        });
        Test("signs: before a junction", () =>
        {
            foreach (var g in Region.All)
            {
                var lanes = Street(); var s = Signs.Paint(lanes, g, false); Neat(lanes, s, g.name); Func<double, List<Stroke>> at = x => s.Where(k => Math.Abs(k.at[0].x - x) < 1.5).ToList(); Check(at(0).Count > 0 && at(6).Count > 0, g.name + ": a lane that turns has no arrow"); Check(at(3).Count > 0 == (g.name != "USA"), g.name + ": the lane that goes on");
                foreach (double x in new[] { 0.0, 6 }) { var a = at(x).Where(k => k.rule == Rule.Arrow).ToList(); double lean = a.SelectMany(k => k.at).Average(p => p.x) - a.OrderBy(k => k.at.Min(p => p.z)).First().at[0].x; Check(lean * (x - 3) > 0, g.name + ": the wrong way"); Check(at(x).Any(k => k.rule == Rule.Word) == (g.name == "USA"), g.name + ": ONLY"); }
                Check(s.All(k => k.road == 7 && k.at.All(p => p.z < 98)), g.name + ": road or place");
            }
            var bend = Street(); foreach (var l in bend.Where(l => !l.node)) l.to = l.to.Take(1).ToArray(); var round = new List<LanePiece> { bend[2], bend[5] }; round[0].to = new[] { 1 }; Check(Signs.Paint(round, Named("Germany"), false).Count == 0, "arrows where all go the same way");
        });
        Test("signs: on a bend", () =>
        {
            // Everything of the first test bent to a circle of 300 m.
            var lanes = Exit(300, false); foreach (var l in lanes) l.at = l.at.Select(p => new P(new V(300 - (300 - p.x) * Math.Cos(p.z / 300), (300 - p.x) * Math.Sin(p.z / 300)), 0)).ToArray(); foreach (var g in Region.All) { var s = Of(lanes, g.name); Neat(lanes, s, g.name); Check(s.Count >= 8, $"{g.name}: {s.Count}"); }
        });
        Test("signs: speeds in China", () => { var lanes = Exit(300, false); foreach (var l in lanes) l.speed = 100; var s = Of(lanes, "China"); Neat(lanes, s, "speed"); var w = s.Where(x => x.rule == Rule.Word).ToList(); Check(w.Count == 20 && w.All(x => x.yellow && x.at[0].z > 600), $"{w.Count} lines"); });
        Test("signs: heads are filled", () =>
        {
            foreach (double l in new[] { 2.44, 3, 4, 5, 6, 7.5, 9 }) foreach (int turn in new[] { kAhead, kRight, kLeft, kAhead | kRight, kLeft | kRight })
            {
                var s = Signs.Shapes.Arrow(l, 0.35, turn); Check(s.Count <= (turn == (kLeft | kRight) ? 11 : 8), $"{s.Count} strokes"); var boxes = s.SelectMany(x => Boxes(x.at, x.wide)).ToList(); Func<V, bool> inside = p => boxes.Any(b => { double sign = 0; for (int i = 0; i < 4; i++) { double c = (b[(i + 1) % 4] - b[i]).Cross(p - b[i]); if (Math.Abs(c) < 1e-9) continue; if (sign * c < 0) return false; sign = c; } return true; });
                // A hole is a place without paint that is closed in on all sides. Ten by ten centimetres of them in a whole arrow nobody sees.
                const double d = 0.04; int nx = 80, nz = (int)(l / d) + 20; var paint = new bool[nx, nz]; for (int i = 0; i < nx; i++) for (int k = 0; k < nz; k++) paint[i, k] = inside(new V((i - 40) * d, (k - 10) * d)); var seen = new bool[nx, nz]; var todo = new Stack<int[]>(); todo.Push(new[] { 0, 0 }); seen[0, 0] = true;
                while (todo.Count > 0) { var c = todo.Pop(); foreach (var o in new[] { new[] { 1, 0 }, new[] { -1, 0 }, new[] { 0, 1 }, new[] { 0, -1 } }) { int i = c[0] + o[0], k = c[1] + o[1]; if (i < 0 || k < 0 || i >= nx || k >= nz || seen[i, k] || paint[i, k]) continue; seen[i, k] = true; todo.Push(new[] { i, k }); } }
                int holes = 0; for (int i = 0; i < nx; i++) for (int k = 0; k < nz; k++) if (!paint[i, k] && !seen[i, k]) holes++; Check(holes * d * d < 0.01, $"{l} m, {turn}: {holes} places without paint"); Check(Enumerable.Range(0, nx).All(i => !paint[i, 4] && !paint[i, nz - 6]), $"{l} m, {turn}: longer than it should be");
            }
            for (char c = 'A'; c <= 'Z'; c++) Check(Signs.Shapes.Word(c.ToString(), 2.44).Count <= 5, c + ": too many lines"); for (int n = 0; n < 10; n++) Check(Signs.Shapes.Word(n.ToString(), 6).Count <= 5, n + ": too many lines");
        });
        foreach (string type in Catalog.Tiles.Where(t => t.type != null).Select(t => t.type)) Test("signs: " + type, () =>
        {
            var city = new FakeCity(); var plan = PaintTest.Plan(city, type); Check(plan != null, "no plan"); if (plan == null) return; string to = Environment.GetEnvironmentVariable("SIGNS"); var all = new JObject();
            foreach (bool left in new[] { false, true })
            {
                var lanes = Painter.Lanes(plan, n => city.Roads.FirstOrDefault(r => r.name == n), false); if (left) foreach (var l in lanes) l.at = l.at.Select(p => new P(new V(-p.x, p.z), p.y)).ToArray(); Lanes.Link(lanes);
                foreach (var g in Region.All)
                {
                    var clock = System.Diagnostics.Stopwatch.StartNew(); var s = Signs.Paint(lanes, g, left); double ms = clock.Elapsed.TotalMilliseconds; Check(ms < 2000, $"{g.name}: {ms:0} ms"); Neat(lanes, s, g.name + (left ? ", left" : "")); if (g.name == "USA" || g.name == "China") Check(s.Count > 0, g.name + ": no signs");
                    if (!left) { Console.WriteLine($"  {type}, {g.name}: {Groups(s.Where(x => x.rule == Rule.Arrow)).Count} arrows, {s.Count(x => x.rule == Rule.Word)} lines of words, {s.Count} strokes, {ms:0} ms"); all[g.name] = new JArray(s.Select(Json)); }
                }
                if (to != null && !left) File.WriteAllText(System.IO.Path.Combine(to, new string(type.Where(char.IsLetterOrDigit).ToArray()) + ".json"), new JObject { ["lanes"] = new JArray(lanes.Select(l => new JObject { ["w"] = l.width, ["at"] = new JArray(l.at.Select(p => new JArray(p.x, p.y, p.z))) })), ["paint"] = all }.ToString(Newtonsoft.Json.Formatting.None));
            }
        });
        Test("signs: pictures", () =>
        {
            string to = Environment.GetEnvironmentVariable("SIGNS"); if (to == null) return; var all = new JObject();
            foreach (var g in Region.All) { bool left = g.name == "England" || g.name == "Japan"; Func<List<LanePiece>, JObject> show = l => { if (l[0].to == null) Lanes.Link(l); return new JObject { ["lanes"] = new JArray(l.Select(x => new JObject { ["w"] = x.width, ["n"] = x.node, ["at"] = new JArray(x.at.Select(p => new JArray(p.x, p.y, p.z))) })), ["paint"] = new JArray(Painter.Paint(l.Where(x => !x.node), g, left).Concat(Signs.Paint(l, g, left)).Select(Json)) }; };
                var exit = Exit(300, left); foreach (var l in exit) l.speed = 110; all[g.name] = new JObject { ["exit"] = show(exit), ["both"] = show(new List<LanePiece> { Lane(0, 300, z => 0, left), Lane(0, 300, z => 4, left), Lane(300, 600, z => 0, left), Lane(300, 600, z => 4, left), Lane(300, 500, z => 4 + (z - 300) * (z - 300) * 0.001, left) }), ["end"] = show(new List<LanePiece> { Lane(0, 400, z => 0, left), Lane(0, 400, z => 4, left), Lane(400, 800, z => 0, left), Lane(400, 800, z => 4, left), Lane(100, 400, z => 8, left) }), ["street"] = show(Street()) }; }
            File.WriteAllText(System.IO.Path.Combine(to, "made.json"), all.ToString(Newtonsoft.Json.Formatting.None));
        });
    }

    private static JObject Json(Stroke x) => new JObject { ["w"] = x.wide, ["y"] = x.yellow, ["r"] = x.rule.ToString(), ["at"] = new JArray(x.at.Select(p => new JArray(p.x, p.y, p.z))) };

    /// <summary>Three lanes of a street: left, straight on, right.</summary>
    private static List<LanePiece> Street()
    {
        Func<int, LanePiece> lane = k => new LanePiece { width = 3, highway = false, road = 7, speed = 50, at = new[] { new P(new V(3 * k, 0), 0), new P(new V(3 * k, 100), 0) }, to = new[] { 3 + k } };
        Func<int, double, LanePiece> way = (k, turn) => new LanePiece { width = 3, highway = false, node = true, road = 8, to = new int[0], at = Enumerable.Range(0, 9).Select(i => { double a = turn * i / 8; return new P(turn == 0 ? new V(3 * k, 100 + 2 * i) : new V(3 * k + 12 / turn * Math.Abs(turn) * (1 - Math.Cos(a)), 100 + 12 * Math.Sin(Math.Abs(a))), 0); }).ToArray() };
        return new List<LanePiece> { lane(0), lane(1), lane(2), way(0, -Math.PI / 2), way(1, 0), way(2, Math.PI / 2) };
    }
}
