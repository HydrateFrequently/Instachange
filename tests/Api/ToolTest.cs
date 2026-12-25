using System;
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

    public static void Run()
    {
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
                foreach (var g in handles.GroupBy(h => h.knob)) Check(g.Count() <= 2, t.title + ": too many handles for " + g.Key);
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

        Test("tool: searching in the background", () =>
        {
            var city = new FakeCity(); Solving.game = city; var p = new Planner(); var c = Pick("Stack"); var a = Aim.At(city, new V(), c); var b = Aim.At(city, new V(500, 0), c); p.Start(c.Ask(a, 20), a, 0); Check(p.Busy, "not busy"); p.Start(c.Ask(b, 3), b, 0);
            Drawn got = null; for (int i = 0; i < 300 && p.Busy; i++) { var n = p.News(); if (n != null) { got = n[0]; Check(got.aim == b, "a plan for the question before"); } Thread.Sleep(50); }
            got = p.News()?[0] ?? got; Check(got != null && !p.Busy, "no plan"); Check(p.Refused(out _, out _) == null, "refused and solved");
            city.ground = v => 500 + v.x * 0.3; p.Start(c.Ask(a, 5), a, 0); for (int i = 0; i < 200 && p.Busy; i++) Thread.Sleep(50); string code = p.Refused(out _, out string why); Check(code != null && why != null, "a steep hill is no problem"); Console.WriteLine($"       a steep hill: {code}, {why}"); p.Stop(); Check(p.Refused(out _, out _) == null && !p.Busy, "stopped");
        });
    }
}
