using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading;
using Instachange;
using RampSolver;
using static ApiTest;
using Path = System.IO.Path;

/// <summary>Tests what the player's tool decides without the game (src/Tool): texts, settings, aiming, and that its questions give whole plans.</summary>
internal static class ToolTest
{
    private static string Source([CallerFilePath] string file = null) => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file), "../../src"));

    private static Choice Pick(string type) { var c = new Choice(); c.Pick(type == null ? null : Solver.Recipes.First(r => r.name == type)); return c; }

    private static Drawn Plan(FakeCity city, Choice c, Aim aim, string what, bool every = true)
    {
        var r = Ask(city, c.Ask(aim, 20).ToString()); Whole(city, r, what, every); return (bool)r["ok"] ? Drawn.Of(r["plans"][0], aim, c.rotation) : null;
    }

    /// <summary>How far a road of the first plan is from where it runs in the second, seen from above.</summary>
    private static double Off(Drawn a, Drawn b, string track)
    {
        Func<Drawn, int, List<V>> points = (d, n) => d.roads.Where(r => r.track == track).SelectMany(r => Enumerable.Range(0, n + 1).Select(i => new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]).At(i / (double)n).Flat)).ToList();
        var line = points(b, 40); return points(a, 4).Max(p => { double best = 1e9; for (int i = 1; i < line.Count; i++) { V u = line[i] - line[i - 1], v = p - line[i - 1]; double l = u.Dot(u), t = l > 0 ? Math.Max(0, Math.Min(1, v.Dot(u) / l)) : 0; best = Math.Min(best, (v - u * t).Length); } return best; });
    }

    private static V Way(Drawn.Road r, double t) => new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]).Along(t);

    /// <summary>From a point to the nearest place of a track.</summary>
    private static double Near(P p, IEnumerable<Drawn.Road> roads, string track) => roads.Where(r => r.track == track).Min(r => { var c = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); int n = Math.Max(2, (int)c.Length); return Enumerable.Range(0, n + 1).Min(i => (c.At(i / (double)n).Flat - p.Flat).Length); });

    private static double Long(P[] c) => new Curved(c[0], c[1], c[2], c[3]).Length;

    public static void Run()
    {
        foreach (bool left in new[] { false, true }) Test("tool: two-way highways" + (left ? ", traffic on the left" : ""), () =>
        {
            var city = new FakeCity { left = left }; var h = Two(city, "Highway Twoway - 2 lanes", new V(0, -1300), new V(0, 1300), false); var one = city.Highway(new V(1700, -1300), new V(1700, 1300)); Two(city, "Highway Twoway - 4 lanes", new V(400, 300), new V(3000, 300), false);
            foreach (string type in new[] { "Diamond", "Trumpet", "Cloverleaf" })
            {
                var c = Pick(type); c.lanes = 3; var a = Aim.At(city, new V(15, -300), c); Check(h.Any(id => id.Equals(a.highway)) && a.TakesLanes(c), type + ": the two-way highway under the pointer"); var d = Plan(city, c, a, type + " on a two-way highway");
                if (d != null) Check(d.roads.Any(r => r.track == "A+" && r.prefab == "Highway Oneway - 3 lanes") && d.nodes.Count(n => n.joins != null) == 2, type + ": lanes and joined nodes");
            }
            var x = Pick("Cloverleaf"); x.lanes = 3; var at = Aim.At(city, new V(1700, 310), x); Check(at.highway != null && at.second != null, "a crossing with a two-way highway"); var both = Plan(city, x, at, "a crossing with a two-way highway"); if (both != null) Check(both.nodes.Count(n => n.joins != null) == 6, "a crossing with a two-way highway: joined nodes");
            // Open ends around free land.
            city = new FakeCity { left = left }; var north = Two(city, "Highway Twoway - 2 lanes", new V(0, 650), new V(0, 1500), false); city.Highway(new V(0, -1500), new V(0, -640));
            var f = Pick("Diamond"); var free = Aim.At(city, new V(0, 0), f); Check(free.legs.Count == 2, "open ends: " + free.legs.Count); var e = Plan(city, f, free, "between a two-way highway and a pair"); if (e != null) Check(e.nodes.Count(n => n.joins != null) == 3 && e.nodes.Any(n => n.joins.Equals(city.Segment(north[0]).start)), "between a two-way highway and a pair: joined nodes");
        });

        Test("tool: tiles and texts", () =>
        {
            var texts = Catalog.Texts(); Check(Catalog.Tiles.Select(t => t.Prefab).Distinct().Count() == Catalog.Tiles.Count, "two tiles with one name");
            foreach (var r in Solver.Recipes.Where(r => !r.drawn)) Check(Catalog.Tiles.Any(t => t.type == r.name), "no tile for " + r.name);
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

        Test("tool: settings", () =>
        {
            var c = Pick("Turbine"); Check(c.Fix("sweep_radius", 1e6) && c.Fixed("sweep_radius", out double v) && v == 260, "not held within its range"); Check(!c.Fix("ring_size", 300), "took a size of another type");
            c.Fix("max_height", 28.4); Check(c.Fixed("max_height", out v) && v == 28, "not rounded"); c.Pick(Solver.Recipes.First(r => r.name == "Stack")); Check(!c.Fixed("sweep_radius", out _) && c.Fixed("max_height", out _), "what stays with another type");
            c.Pick(Solver.Recipes.First(r => r.name == "Turbine")); Check(c.Fixed("sweep_radius", out _), "a type forgets its sizes"); var q = c.Ask(new Aim(), 5); Check((double)q["settings"]["sweep_radius"] == 260 && (double)q["settings"]["max_height"] == 28, "not in the question"); c.FreeAll(); Check(!c.AnyFixed, "still fixed");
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
            foreach (string t in new[] { "Single point (SPUI)", "Diamond" })
            {
                // New ones: an avenue over an avenue, and an avenue over a highway with one lane each way.
                var city = new FakeCity { left = left }; var c = Pick(t); c.left = left; var usual = Aim.At(city, new V(), c);
                foreach (int lanes in new[] { 2, 3, 4 })
                {
                    c.through = Through.Avenue; c.SetLanes(lanes, true); var a = Aim.At(city, new V(), c); Check(a.prefab == Choice.kRoads[lanes - 1] && a.TakesLanes(c) && c.OnAvenue(a) && !a.Same(usual), $"{t}: aims at {a.prefab}"); var p = Plan(city, c, a, $"{t}, avenue with {lanes} lanes");
                    if (p != null) Check(p.roads.Count(r => r.track.StartsWith("stub") && r.prefab == Choice.kRoads[lanes - 1]) == 2 && p.roads.Any(r => r.prefab == $"Highway Oneway - {lanes} lanes") && p.roads.Any(r => r.track == "road" && r.prefab == "Medium Road") && p.dark.Count == 2 && !p.dark.Intersect(p.lights).Any(), $"{t}: an avenue with {lanes} lanes");
                }
                c.through = Through.Single; var s = Aim.At(city, new V(), c); Check(s.prefab == "Highway Twoway - 2 lanes" && !s.TakesLanes(c), t + ": aims at " + s.prefab); var one = Plan(city, c, s, t + ", a highway with one lane each way"); if (one != null) Check(one.roads.Count(r => r.prefab == "Highway Twoway - 2 lanes") == 2 && one.dark.Count == 2, t + ": a highway with one lane each way");
                foreach (string r in new[] { "Medium Road", "Large Road", "XL Road Divided", "Highway Twoway - 2 lanes" }) city.locked.Add(r); foreach (var k in new[] { Through.Single, Through.Avenue }) { c.through = k; Check(Aim.At(city, new V(), c).prefab == "Highway Oneway - 3 lanes", $"{t}: {k} while it is locked"); }
                // One that is there, under the pointer and only there; a street is none, and a highway nearby goes first.
                city = new FakeCity { left = left }; var h = Two(city, "Medium Road", new V(0, -1300), new V(0, 1300), false); Two(city, "Small Road", new V(400, -1300), new V(400, 1300), false); c.through = Through.Highway;
                var on = Aim.At(city, new V(8, 40), c); Check(h.Any(id => id.Equals(on.highway)) && !on.TakesLanes(c), t + ": the avenue under the pointer"); var there = Plan(city, c, on, t + " on an avenue"); if (there != null) Check(there.nodes.Count(n => n.joins != null) == 2 && there.dark.Count == 2 && there.remove.Count > 2, t + " on an avenue: joined nodes");
                Check(Aim.At(city, new V(30, 0), c).highway == null && Aim.At(city, new V(400, 0), c).highway == null, t + ": an avenue that is not there"); var fast = city.Highway(new V(-45, -1300), new V(-45, 1300)); Check(fast.Any(w => w.Any(id => id.Equals(Aim.At(city, new V(-5, 0), c).highway))), t + ": a highway beside it");
                // Open ends of an avenue count for an avenue only.
                city = new FakeCity { left = left }; var n1 = Two(city, "Medium Road", new V(0, 550), new V(0, 1500), false); Check(Aim.At(city, new V(), c).legs.Count == 0, t + ": a highway runs into an avenue"); c.through = Through.Avenue; c.SetLanes(2, true); var end = Aim.At(city, new V(), c); Check(end.legs.Count == 1, t + ": the open end of an avenue"); var e = Plan(city, c, end, t + " at the end of an avenue"); if (e != null) Check(e.nodes.Count(n => n.joins != null) == 1 && e.roads.Count(r => r.track.StartsWith("stub")) == 1 && e.dark.Count == 2, t + " at the end of an avenue");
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
                    var from = p.used.TryGetValue(row.name, out double now) ? row.From(now) : row; var l = Solving.Beside(c.AskAs(a, p.type, p.used).ToString(), from, default).Result.Select(x => Drawn.Of(x, a, 0).roads).ToList(); asked++;
                    Check(l.Count > 0, $"{recipe.name}: the plan does not come back for {row.name}"); if (l.Count == 0) continue; if (asked == 1) { double far = p.roads.Select(r => r.track).Where(t => t.Length > 2).Distinct().Max(t => l[0].Any(r => r.track == t) ? p.roads.Where(r => r.track == t).Max(r => { var o = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); return new[] { 0, 0.25, 0.5, 0.75, 1 }.Max(x => Near(o.At(x), l[0], t)); }) : 999); Check(far < 3, $"{recipe.name}: another plan came back, {far:0.0} m away"); }
                    var by = Touched.By(p.roads, l[0], l.Skip(1).ToList()); bool about = by.Count == 0 || Touched.Only(row.name); if (about) by = Touched.About(row.name, p.roads, a.ground); double part1 = by.Sum(Long) / all; Check(part1 <= 0.91 || about, $"{recipe.name}: {row.name} lights up {part1:P0}");
                    if (row.section == "shape" && !row.toggle && l.Count > 1 && row.name != "around" && row.name != "split") Check(by.Count > 0, $"{recipe.name}: {row.name} lights up nothing"); line += $" {row.name}{(about ? "*" : "")} {part1 * 100:0}";
                }
                Console.WriteLine($"       {recipe.name}, {watch.ElapsedMilliseconds / asked} ms each:{line}");
            }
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

        Test("tool: the others stay", () =>
        {
            foreach (string t in new[] { "Diamond", "Trumpet", "Folded diamond" }) foreach (bool there in new[] { false, true })
            {
                var city = new FakeCity(); if (there) city.Highway(new V(-1500, 0), new V(1500, 0)); var c = Pick(t); var a = Aim.At(city, new V(0, 10), c); var p = Plan(city, c, a, t); if (p == null) continue;
                var rows = Sheet.Of(c.type).Where(r => !r.toggle).ToList(); foreach (var r in rows) if (p.used.TryGetValue(r.name, out double now)) r.usual = now;
                var ends = new System.Collections.Concurrent.ConcurrentDictionary<string, double[]>(); Solving.game = city; Solving.Marks(c.AskAs(a, p.type, p.used).ToString(), rows, (n, from, to) => ends[n] = new[] { from, to }, default).Wait();
                Check(ends.Count == rows.Count, $"{t}, on a highway {there}: {ends.Count} of {rows.Count} settings have marks");
                foreach (var r in rows.Where(r => ends.ContainsKey(r.name)))
                {
                    var e = ends[r.name]; Check(e[0] <= r.usual && r.usual <= e[1] && e[0] >= r.least - 1e-6 && e[1] <= r.most + 1e-6, $"{t}: {r.name} {r.usual} is not within {e[0]} to {e[1]}"); if (r.section != "shape") continue;
                    // At each mark it fits with all others as they were, and one step further it does not.
                    foreach (int side in new[] { 0, 1 })
                    {
                        if (Math.Abs(e[side] - r.usual) < 1e-6) continue; c.Hold(p.type, p.used); c.Fix(r.name, e[side]); var next = Ask(city, c.Ask(a, 5).ToString()); Check((bool)next["ok"], $"{t}: {r.name} {e[side]} does not fit, and has the mark");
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
                var names = p.roads.Select(r => r.track).Distinct().ToList();
                foreach (var h in p.Handles().Where(h => h.own != null))
                {
                    all++; string ramp = h.own.Substring(h.own.IndexOf('@') + 1).Replace('_', ' '); Check(names.Contains(ramp), $"{recipe.name}: {h.own} is for no ramp"); Drawn d = null; double to = 0;
                    foreach (double by in new[] { 1.1, 0.9, 1.04, 0.96 })
                    {
                        c.Hold(p.type, p.used, p.ramps); to = Math.Round(h.value * by); c.Fix(h.own, to); if (!c.Fixed(h.own, out to) || Math.Abs(to - h.value) < 1) { c.FreeAll(); continue; }
                        var r = Ask(land, c.Ask(a, 5).ToString()); c.FreeAll(); if (!(bool)r["ok"]) continue; d = Drawn.Of(r["plans"][0], a, 0);
                        // An outer ramp goes as far that way as it finds room; every other size is what was asked for.
                        double got = d.ramps.TryGetValue(h.own, out double now) ? now : d.used[h.own]; bool outer = h.knob == Settings.kOuter; Check(outer ? Math.Abs(got - to) <= Math.Abs(h.value - to) + 1 : Math.Abs(got - Math.Max(to, h.knob == "reach" ? got : 0)) < 0.06, $"{recipe.name}: {h.own} is {got} and not {to}, was {h.value}"); foreach (var x in p.used) Check(Math.Abs(d.used[x.Key] - x.Value) < 1e-6, $"{recipe.name}: {x.Key} went with {h.own}");
                        break;
                    }
                    if (d == null) { Console.WriteLine($"       {recipe.name}: {h.own} has no room for another size"); continue; }
                    done++; var moved = names.Where(n => n.Length > 2).ToDictionary(n => n, n => Off(p, d, n)); double own = moved[ramp]; Check(own > 0.5, $"{recipe.name}: {h.own} does not change its ramp, {h.value} {to} {own:0.0}"); foreach (var n in names) if (n == ramp || !moved.TryGetValue(n, out double far) || far < 0.5) moved.Remove(n);
                    // Outer ramps make way for what grows inside them, and the parts of one exit belong together. Nothing else moves; where two ramps split, a few metres count as one place.
                    foreach (var m in moved.Where(m => m.Value > 3 && !m.Key.StartsWith("right", StringComparison.Ordinal) && !(recipe.name.StartsWith("Single", StringComparison.Ordinal) && m.Key.Split(' ').Last() == ramp.Split(' ').Last()))) Check(false, $"{recipe.name}: {h.own} also moves {m.Key} by {m.Value:0.0} m");
                    Check(moved.Count(m => m.Value > 3) <= (h.knob == Settings.kOuter ? 0 : ramp.StartsWith("left", StringComparison.Ordinal) ? recipe.name == "Cloverleaf" ? 1 : 3 : 2), $"{recipe.name}: {h.own} also moves {string.Join(", ", moved.Select(m => $"{m.Key} {m.Value:0.0} m"))}");
                }
                Console.WriteLine($"       {recipe.name}: {done} of {all}");
            }
            { var c = Pick("Cloverleaf"); var held = new Dictionary<string, double> { ["loop_radius"] = 80, ["outer_radius"] = 160 }; var ramps = new Dictionary<string, double> { ["outer_distance@right1"] = 230, ["reach@off_A+"] = 300 };
              c.auto = true; c.Hold("Cloverleaf", held, ramps); c.Fix("loop_radius@left2", 88); var q = c.Ask(new Aim(), 5)["settings"]; Check((double)q["loop_radius@left2"] == 88 && (double)q["loop_radius"] == 80 && (double)q["outer_distance@right1"] == 230 && q["reach@off_A+"] == null, "one loop alone in the question");
              c.Hold("Cloverleaf", held); c.Fix("loop_radius", 70); q = c.Ask(new Aim(), 5)["settings"]; Check((double)q["loop_radius@left2"] == 88 && (double)q["loop_radius"] == 70 && q["outer_distance@right1"] == null, "a loop of its own while all change");
              Check(!c.Fix("ring_radius@left2", 88), "took a size of another type"); c.Free("loop_radius"); Check(!c.Fixed("loop_radius@left2", out _) && !c.AnyFixed, "still its own after all were let go"); c.Fix("loop_radius@left2", 88); c.ForgetOwn(); Check(!c.AnyFixed, "the next one has it too"); }
        });

        Test("tool: arrows", () =>
        {
            // From each order a road goes up or down by one, and back again.
            var all = new[] { 1, 2, 3, 4 };
            foreach (int now in all) foreach (bool first in new[] { true, false }) foreach (bool up in new[] { true, false })
            {
                int to = Layers.Step(now, first, up, all), was = Layers.Level(now, first); Check(to == 0 ? was == (up ? 3 : 1) : Layers.Level(to, first) == was + (up ? 1 : -1), $"from {now}, first {first}, up {up}: {to}");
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
                Check(p.layers != 0, what + ": no order");
                while (next.Count > 0)
                {
                    int now = next.Dequeue(); var arrows = p.Arrows(now); Check(arrows.Count >= 2 && arrows.Select(x => x.first).Distinct().Count() == 2, $"{what}: {arrows.Count} arrows from {now}");
                    foreach (var x in arrows) { Check(Catalog.HasText(Reason.Arrow(x.to, x.first)), "no text for an arrow"); double d = p.Handles().Select(h => (h.at.Flat - x.at.Flat).Length).DefaultIfEmpty(99).Min(); Check(d > 20, $"{what}: an arrow {d:0} m from a handle"); if (seen.Add(x.to)) next.Enqueue(x.to); }
                }
                Check(seen.Count == c.type.layers.Length, $"{what}: the arrows lead to {string.Join(", ", seen)}");
                foreach (int to in seen.Where(s => s != p.layers).OrderBy(s => s))
                {
                    // As the tool does it: first with the sizes held.
                    c.Hold(p.type, p.used); c.Order(to, p.type); r = Ask(city, c.Ask(a, 3).ToString()); bool held = (bool)r["ok"]; if (!held) { c.LetGo(); r = Ask(city, c.Ask(a, 5).ToString()); }
                    Console.WriteLine($"  {what}, {to}: {(held ? "same sizes" : (bool)r["ok"] ? "other sizes" : Said(r))}"); c.LetGo(); if (!(bool)r["ok"]) { Check(to > 2, $"{what}: {to} does not fit"); continue; }
                    Whole(city, r, $"{what}, {to}", t != "Half diamond"); var d = Drawn.Of(r["plans"][0], a, 0); Check(d.layers == to && d.type == p.type, $"{what}: asked for {to}, and got {d.layers}");
                    // The road that is to lie on the ground does, also when it is a bridge now.
                    foreach (bool first in new[] { true, false }) if (at == 3 && t != "Roundabout, three levels") { double y = d.roads.Where(x => x.track == (first ? "A+" : "B+")).SelectMany(x => x.curve).OrderBy(q => q.Flat.Length).First().y - 500; int level = Layers.Level(to, first); Check(level == 1 ? y < -11.9 : level == 2 ? Math.Abs(y) < 7 : y > 4, $"{what}, {to}: {(first ? "the first" : "the second")} lies at {y:0.0} m"); }
                    if (at == 1 || at == 3) Check(d.remove.Count > 0, what + ": replaces nothing");
                }
            }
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
            foreach (string id in new[] { "DO_TIGHT", "DO_BEND", "DO_PILLAR", "DO_WEAVE", "DO_ANGLE" }) Check(Catalog.HasText(id), "no text " + id);
            var tight = Reason.Of("no_fit", "loop_radius 60 is less than least_loop_radius 70: raise the first or lower the second", 0); Check(texts.ContainsKey($"{Catalog.kSetting}[{tight.a}]") && texts.ContainsKey($"{Catalog.kSetting}[{tight.b}]"), "names of settings");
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
            Check(a.highway != null && a.second == null && !a.Free && a.at.Length < 40 && Math.Abs(a.at.z) < 0.1, $"beside a highway: {a.at.x:0} {a.at.z:0}"); Check(Aim.At(city, new V(30, 400), c).Free, "far from a highway"); c.snapRoads = false; Check(Aim.At(city, new V(30, 20), c, true).Free, "snapping is off"); c.snapRoads = true;
            var two = city.Highway(new V(10, -1500), new V(10, 1500), height: v => 511); a = Aim.At(city, new V(40, 30), c); Check(a.highway != null && a.second != null, "a crossing"); Check((bool)a.Same(Aim.At(city, new V(35, 33), c)), "the same crossing");
            c.Pick(Solver.Recipes.First(r => r.name == "Diamond")); Check(Aim.At(city, new V(40, 5), c).second == null, "a road takes no second highway");
            // A new highway goes to the side that the rotation says, whichever carriageway is nearer.
            c.Pick(Solver.Recipes.First(r => r.name == "Trumpet")); var side = new Func<V, double>(p => (double)c.Ask(Aim.At(city, p, c), 5)["second_heading_deg"]); double south = side(new V(500, -15)); Check(Math.Abs(side(new V(500, 15)) - south) < 1, "the side changes with the carriageway"); c.rotation = 180; Check(Math.Abs(Choice.Turn(side(new V(500, 15)) - south) - 180) < 1, "turning changes the side");
            // Open ends around a place.
            var open = new FakeCity(); open.Highway(new V(-1500, 0), new V(-400, 0)); open.Highway(new V(400, 0), new V(1500, 0)); open.Highway(new V(0, 420), new V(0, 1500)); c = Pick("Cloverleaf"); a = Aim.At(open, new V(0, 0), c); Check(a.legs.Count == 3 && a.heading != null && a.secondHeading != null, $"open ends: {a.legs.Count}"); Check(Aim.At(open, new V(0, 0), c, true).legs.Count == 0, "quick looks for ends");
        });

        Test("tool: plans", () =>
        {
            var land = new FakeCity();
            foreach (var t in Catalog.Tiles)
            {
                var c = Pick(t.type); c.rotation = 45; var a = Aim.At(land, new V(200, -300), c); var p = Plan(land, c, a, "free land, " + t.title, t.type != "Half diamond"); if (p == null) continue;
                Check(t.type == null || p.type == t.type, t.title + ": another type"); var handles = p.Handles(); foreach (var h in handles) Check(Sheet.Find(p.type == t.type ? c.type : Solver.Recipes.First(r => r.name == p.type), h.knob) != null, t.title + ": a handle for " + h.knob); Check(handles.Count > 0, t.title + ": nothing to drag");
                foreach (var g in handles.GroupBy(h => h.knob)) Check(g.Where(h => h.own != null).Select(h => h.own).Distinct().Count() == g.Count(h => h.own != null) && g.Select(h => h.at).Distinct().Count() == g.Count(), t.title + ": two handles on one ramp for " + g.Key);
                // Moved and turned with the pointer it keeps its shape, and the highway follows the rotation.
                var to = Aim.At(land, new V(1000, 1000), c); var f = p.To(to, 135); var road = p.roads[0]; Check(Math.Abs((f(road.curve[0]).Flat - f(road.curve[3]).Flat).Length - (road.curve[0].Flat - road.curve[3].Flat).Length) < 1e-6, t.title + ": bent on its way");
                var v = (road.curve[0].Flat - a.at); var w = f(road.curve[0]).Flat - to.at; Check(Math.Abs(Choice.Turn(Aim.Compass(w) - Aim.Compass(v)) - 90) < 0.01, t.title + ": turned the wrong way");
            }
            var city = new FakeCity(); city.Highway(new V(-1500, 0), new V(1500, 0)); foreach (string t in new[] { "Trumpet", "Diamond", "Cloverleaf" }) { var c = Pick(t); var p = Plan(city, c, Aim.At(city, new V(0, 10), c), "highway, " + t); Check(p == null || p.remove.Count > 0, "highway, " + t + ": replaces nothing"); }
            city.Highway(new V(0, -1500), new V(0, 1500), height: v => 511); { var c = Pick(null); Plan(city, c, Aim.At(city, new V(10, 10), c), "crossing, best fit"); }
            var open = new FakeCity(); open.Highway(new V(-1500, 0), new V(-600, 0)); open.Highway(new V(600, 0), new V(1500, 0)); { var c = Pick("Cloverleaf"); var p = Plan(open, c, Aim.At(open, new V(0, 0), c), "open ends"); Check(p == null || p.nodes.Count(n => n.joins != null) >= 4, "open ends: not joined"); }
        });

        Test("tool: the ends of the angles", () =>
        {
            foreach (bool left in new[] { false, true }) foreach (string t in new[] { "Full Y", "Trumpet", "Pinavia", "Diamond", "Double roundabout" }) foreach (bool most in new[] { false, true })
            {
                var city = new FakeCity { left = left }; var c = Pick(t); c.left = left; c.angle = most ? c.MostAngle : c.LeastAngle; c.rotation = 30; var r = Ask(city, c.Ask(Aim.At(city, new V(), c), 4).ToString());
                Check(!Said(r).Contains("fits when") && !Said(r).Contains("takes angles"), $"{t}, left {left}, {c.angle}: {Said(r)}");
            }
        });

        foreach (var type in Solver.Recipes.Where(r => !r.drawn)) Test("tool: bends, " + type.name, () =>
        {
            // From one end of the slider to the other both roads bend the way that was asked, by as much, and every type still fits.
            foreach (bool left in new[] { false, true }) foreach (bool second in new[] { false, true }) foreach (double part in left ? new[] { 0.5 } : new[] { -1, -0.5, 0.5, 1 })
            {
                var land = new FakeCity { left = left }; var c = Pick(type.name); c.left = left; c.rotation = 30;  c.Bend(second, part * c.MostBend); double want = second ? c.secondBend : c.bend; string what = $"{type.name}, {(second ? "second" : "first")} road, bend {want}{(left ? ", on the left" : "")}";
                var a = Aim.At(land, new V(), c); var p = Plan(land, c, a, what, type.name != "Half diamond"); if (p == null) continue;
                Func<bool, double> bent = b => { char n = b ? 'B' : 'A'; var on = p.roads.Where(r => r.track[0] == n && r.track.Length == 2 || b && r.track.StartsWith("road", StringComparison.Ordinal)).GroupBy(r => r.track).First().ToList(); double turn = 0; foreach (var r in on) for (int i = 0; i < 8; i++) { V u = Way(r, i / 8.0), v = Way(r, (i + 1) / 8.0); turn += Math.Atan2(u.z * v.x - u.x * v.z, u.Dot(v)); } double length = on.Sum(r => new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]).Length); return turn / length * 1000; };
                double got = bent(second), other = bent(!second); Check(Math.Abs(Math.Abs(got) - Math.Abs(want)) < 0.15 * Math.Abs(want) + 0.05, $"{what}: came out as {got:0.00}"); Check(Math.Abs(other) < 0.1, $"{what}: the other road bends by {other:0.00}");
                // Seen from the crossing along its direction on the compass, the road leaves a straight line to the right, or to the left, and so does its other half.
                double way = (90 - (second ? c.rotation + c.angle : c.rotation)) * Math.PI / 180; V ahead = V.Along(way); var road = p.roads.Where(r => second ? r.track[0] == 'B' || r.track.StartsWith("road", StringComparison.Ordinal) : r.track[0] == 'A').SelectMany(r => new[] { r.curve[0].Flat, r.curve[3].Flat }).Where(v => Math.Abs(v.Dot(ahead)) > 100).ToList();
                Check(road.Count > 0 && Math.Sign(road.Average(v => v.Dot(V.Right(way)))) == Math.Sign(want), what + ": the wrong way");
            }
        });

        Test("tool: which highways can bend", () =>
        {
            var x = Pick("Turbine"); x.Bend(false, 0.05); Check(x.bend == 0 && !x.AnyFixed, "nearly straight"); x.Bend(true, -9); Check(x.secondBend == -2 && x.AnyFixed, "not held within its range"); x.Pick(Solver.Recipes.First(r => r.name == "Pinavia")); Check(x.secondBend == -1, "a type that needs a wider bend");
            // Only new roads take a bend: not those that are there, nor those that run into an open end.
            x.Bend(false, 0.5); var city = new FakeCity(); city.Highway(new V(-1500, 0), new V(1500, 0)); var q = x.Ask(Aim.At(city, new V(0, 10), x), 1); Check(q["bend_radius"] == null && (double)q["second_bend_radius"] == 1000, "a new highway over one that is there");
            city.Highway(new V(0, -1500), new V(0, 1500), height: v => 511); q = x.Ask(Aim.At(city, new V(10, 10), x), 1); Check(q["bend_radius"] == null && q["second_bend_radius"] == null, "a crossing that is there");
            var open = new FakeCity(); open.Highway(new V(-1500, 0), new V(-400, 0)); open.Highway(new V(400, 0), new V(1500, 0)); q = x.Ask(Aim.At(open, new V(), x), 1); Check(q["bend_radius"] == null && q["second_bend_radius"] != null, "open ends"); x.FreeAll(); Check(x.bend == 0 && x.secondBend == 0, "reset");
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
