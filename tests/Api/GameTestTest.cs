using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Instachange;
using RampSolver;
using static ApiTest;
using Path = System.IO.Path;

/// <summary>Tests the parts of the test in the game (src/Test) that need no game: that the roads it lays are what the tool finds, its order and its results.</summary>
internal static class GameTestTest
{
    private static Aim Found(FakeCity city, params Lay[] lays) { foreach (var l in lays) city.Put(l.roads); return Aim.At(city, new V(0, 0), Best()); }
    private static Choice Best() { var c = new Choice(); c.Pick(null); return c; }

    public static void Run()
    {
        foreach (double radius in new[] { 0, 1500.0, 900 }) Test($"game test: a highway it lays, bend {radius}", () =>
        {
            var city = new FakeCity { ground = v => 500 + v.x * 0.01 }; var lay = new Lay(city.ground, false).Way(Lay.kHighway, new V(0, 0), 0, -1400, 1400, 24, radius); var aim = Found(city, lay);
            Check(aim.highway != null && !aim.Free, "the tool does not see it"); double worst = 0;
            foreach (var r in lay.roads.roads) { var c = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); foreach (double t in new[] { 0, 0.25, 0.5, 0.75, 1 }) { var p = c.At(t).Flat; double off = radius == 0 ? Math.Abs(Math.Abs(p.x) - 12) : Math.Abs(Math.Abs((p - new V(radius, 0)).Length - radius) - 12); worst = Math.Max(worst, off); } }
            Check(worst < 0.1, $"{worst:0.00} m beside its line"); // on the right side of the road each way
            foreach (var r in lay.roads.roads) { V go = r.curve[3].Flat - r.curve[0].Flat, mid = (r.curve[0].Flat + r.curve[3].Flat) * 0.5; if (radius == 0) Check(go.z > 0 == mid.x > 0, "it drives on the left"); }
        });
        Test("game test: two highways on two levels", () =>
        {
            var city = new FakeCity(); var aim = Found(city, new Lay(city.ground, false).Way(Lay.kHighway, new V(0, 0), 0, -1400, 1400), new Lay(city.ground, false).Way(Lay.kHighway, new V(0, 0), 90, -1400, 1400, 24, 0, Lay.kOver));
            Check(aim.highway != null && aim.second != null, "the tool does not see both"); var top = city.Near(new V(-20, -20), new V(20, 20)).Max(s => s.curve.At(0.5).y); Check(Math.Abs(top - 511) < 0.5, $"the upper one is at {top:0.0}");
        });
        foreach (int n in new[] { 3, 5 }) Test($"game test: {n} highways that meet", () =>
        {
            var city = new FakeCity(); var lay = new Lay(city.ground, false); for (int i = 0; i < n; i++) lay.Way(Lay.kTwoway, new V(0, 0), 360.0 * i / n, 0, 1400, 0); Check(lay.roads.nodes.Count(x => x.at.Flat.Length < 1) == 1, "they do not share a node");
            var aim = Found(city, lay); Check(aim.star == n, $"the tool sees {aim.star?.ToString() ?? "no"} spokes");
        });
        Test("game test: open ends", () =>
        {
            var city = new FakeCity(); var lay = new Lay(city.ground, false); foreach (double c in new[] { 0.0, 90, 180, 270 }) lay.Way(Lay.kHighway, new V(0, 0), c, 640, 1400); var aim = Found(city, lay);
            Check(aim.Free, "open ends far away count");
        });
        Test("game test: a two-way highway and an avenue", () =>
        {
            foreach (string road in new[] { "Medium Road", "Large Road" }) foreach (string type in new[] { "Diamond", "Single point (SPUI)", "Dogbone" })
            {
                // A road that goes on as an old one: the game folds a last piece as short as 24 m.
                var city = new FakeCity(); city.Put(new Lay(city.ground, false).Way(Lay.kHighway, new V(0, 0), 0, -1440, 1440).roads); city.Put(new Lay(city.ground, false).Way(road, new V(0, 0), 90, -1440, 1440, 0).roads);
                var c = new Choice(); c.Pick(Solver.Recipes.First(x => x.name == type)); var aim = Aim.At(city, new V(0, 0), c); var a = Ask(city, c.Ask(aim, 20).ToString()); Check((bool)a["ok"], $"{type} where a {road} crosses: no plan"); if (!(bool)a["ok"]) continue;
                var d = Drawn.Of(a["plans"][0], aim, c.rotation); var ends = d.roads.Where(r => r.prefab == road && (d.nodes[r.from].joins != null || d.nodes[r.to].joins != null)).ToList(); Check(ends.Count > 0, $"{type}: the {road} does not go on");
                foreach (var r in ends) Check((r.curve[0].Flat - r.curve[3].Flat).Length >= 55, $"{type}: the {road} ends with a piece of {(r.curve[0].Flat - r.curve[3].Flat).Length:0} m");
            }
            foreach (string road in new[] { Lay.kTwoway, "Large Road" }) { var city = new FakeCity(); city.Put(new Lay(city.ground, false).Way(road, new V(0, 0), 0, -1400, 1400, 0).roads); var c = new Choice(); c.Pick(Solver.Recipes.First(x => x.name == "Single point (SPUI)")); var aim = Aim.At(city, new V(0, 0), c); Check(!aim.Free, road + " is not seen"); }
        });
        // The test in the game looks for the same after each drag.
        foreach (string type in new[] { "Single point (SPUI)", "Turbine", "Dogbone", "Trumpet", "Cloverleaf", "Cloverleaf with C-D roads" }) Test("game test: a dragged point leaves the rest alone, " + type, () =>
        {
            var city = new FakeCity(); var c = new Choice(); c.Pick(Solver.Recipes.First(r => r.name == type)); var aim = Aim.At(city, new V(0, 0), c); Func<Drawn> ask = () => { var a = Ask(city, c.Ask(aim, 20).ToString()); return (bool)a["ok"] ? Drawn.Of(a["plans"][0], aim, c.rotation) : null; };
            var plan = ask(); if (plan == null) { Check(false, "no plan"); return; } int fits = 0;
            foreach (var h in plan.Handles().Where(h => h.knob != Settings.kStub && h.knob != Drawn.kBend).GroupBy(h => h.knob).Select(g => g.First()))
            {
                c.FreeAll(); double to = h.value + 4; c.Drag(plan, h, false, to); string name = h.knob == Settings.kOuter && h.own != null ? h.own : h.knob; Check(c.Fixed(name, out double got) && Math.Abs(got - to) < 1.1, $"{name} is not set"); var now = ask(); if (now == null) continue; fits++;
                var changed = Results.Changed(plan.used, now.used, h.knob); Check(changed.Count == 0, $"{h.knob} changes {string.Join(", ", changed)}");
            }
            Console.WriteLine($"  {type}: {fits} fit");
        });
        Test("game test: what changed", () =>
        {
            Func<double, double, double, Dictionary<string, double>> of = (a, b, c) => new Dictionary<string, double> { { "loop_radius", a }, { "gap", b }, { "loop_radius@1", c } };
            Check(Results.Changed(of(60, 24, 60), of(60.3, 24, 60), null).Count == 0, "a rounding counts"); Check(Results.Changed(of(60, 24, 60), of(80, 24, 80), "loop_radius").Count == 0, "the changed one counts");
            Check(Results.Changed(of(60, 24, 60), of(60, 24, 80), "loop_radius@1").Count == 0, "one ramp alone counts"); var r = Results.Changed(of(60, 24, 60), of(80, 30, 80), "loop_radius"); Check(r.Count == 1 && r[0] == "gap 24 > 30", string.Join(", ", r));
        });
        foreach (double pitch in new[] { 35.0, 55, 75 }) Test($"game test: the camera goes back for a bigger one, {pitch} degrees", () =>
        {
            double last = 0; foreach (double across in new[] { 300.0, 600, 1200, 1800 })
            {
                var all = new List<P>(); for (int i = 0; i < 24; i++) all.Add(new P(new V(3600 + across / 2 * Math.Sin(i * Math.PI / 12), -3300 + across / 2 * Math.Cos(i * Math.PI / 12)), 500 + i % 3 * 12));
                var lens = new Lens { pitch = pitch, left = across > 1000 ? -0.44 : -0.92 }.Fit(all, 500); foreach (var p in all) { Check(lens.On(p, out double x, out double y), "it lies behind the camera"); Check(x >= lens.left && x <= lens.right && y >= lens.low && y <= lens.high, $"{across} m: a place at {x:0.00}, {y:0.00} of the screen"); }
                Check(lens.zoom > last && lens.zoom < Lens.kFarthest, $"{across} m from {lens.zoom:0} m away, after {last:0}"); last = lens.zoom;
            }
        });
        Test("game test: how far it is and how long it takes", () =>
        {
            var p = new Progress(new[] { "first", "types", "types", "types", "shaping", "shaping" }); Check(p.All == 6 && p.Done == 0 && p.Part(0) == 0, "the start"); double all = p.Left(0); Check(p.Now == "Loading the city" && p.Title.Contains("part 1 of 3"), p.Title);
            p.Begin("a"); p.End(40); Check(p.Title == "Automatic test, part 2 of 3: All types" && p.Count == "1 of 6 done" && p.Now == "a", p.Title); double slow = p.Left(0); p = new Progress(new[] { "first", "types", "types", "types", "shaping", "shaping" }); p.End(10); Check(p.Left(0) < slow && p.Left(0) < all, "a slower computer needs no longer");
            double last = p.Part(0); for (int i = 0; i < 5; i++) { Check(p.Part(5) >= last, "it goes back"); p.End(8); last = p.Part(0); } Check(p.Left(0) == 0 && last == 1 && p.Done == 6, "the end"); p.End(1); Check(p.Done == 6, "it goes on after the end");
        });
        Test("game test: only what is new", () =>
        {
            var n = News.Read("{\"since\":\"abc\",\"new\":[{\"what\":\"Arrows\",\"run\":[\"shaping\"],\"only\":[\"arrows\"]},{\"what\":\"The single point\",\"types\":[\"Single point (SPUI)\"]},{\"what\":\"Ditches\",\"run\":[\"ditches\"]}]}"); var o = Order.Release(n, null);
            foreach (var x in new[] { "first|" + Order.kSmoke, "shaping|Trumpet, arrows", "types|Single point", "hill|Single point", "angles|Single point at 60 degrees", "roads there|Single point (SPUI) on a highway", "shaping|Single point (SPUI), points", "ditches|Diamond, road in a ditch" }) Check(o.Wants(x.Split('|')[0], x.Split('|')[1]), x + " is left out");
            foreach (var x in new[] { "first|panels", "shaping|Trumpet, points", "shaping|Single point (SPUI), sliders", "types|Diamond", "angles|Diamond at 60 degrees", "lanes|Diamond, highway 2, road 1", "saved|save and load" }) Check(!o.Wants(x.Split('|')[0], x.Split('|')[1]), x + " is not new");
            var one = Order.Release(News.Read("{\"new\":[{\"what\":\"a\",\"cases\":[\"flip / Trumpet\"]}]}"), null); Check(one.Wants("flip", "Trumpet") && !one.Wants("types", "Trumpet") && !one.Wants("flip", "Trumpet, built") && one.Wants("first", Order.kSmoke), "single cases");
            Check(n.Words == "Arrows, The single point, Ditches" && Order.Publish(null).Wants("types", "Trumpet"), n.Words); foreach (string bad in new[] { "{\"new\":[{\"what\":\"a\"}]}", "{\"new\":[{\"run\":[\"types\"]}]}" }) { bool said = false; try { News.Read(bad); } catch (InvalidDataException) { said = true; } Check(said, "it takes " + bad); }
        });
        Test("game test: the list of what is new in this build", () =>
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory); while (folder != null && !File.Exists(Path.Combine(folder.FullName, "src", "Test", "new.json"))) folder = folder.Parent; Check(folder != null, "src/Test/new.json is not there"); if (folder == null) return;
            var n = News.Read(File.ReadAllText(Path.Combine(folder.FullName, "src", "Test", "new.json"))); Check(!string.IsNullOrEmpty(n.since), "it does not say since which build"); var groups = Order.Release(n, null).run; Check(groups[0] == "first" && groups.Last() == "ditches" && !Order.Publish(null).run.Contains("paint"), "trials are in the wrong test");
            foreach (var x in n.all) { foreach (string g in x.run) Check(groups.Contains(g), $"{x.what}: there is no group {g}"); foreach (string c in x.cases) Check(c.IndexOf(" / ", StringComparison.Ordinal) is int i && i > 0 && groups.Contains(c.Substring(0, i)), $"{x.what}: there is no group for {c}"); foreach (string t in x.types) Check(Catalog.Tiles.Any(y => y.type == t || y.title == t), $"{x.what}: there is no type {t}"); }
        });
        // The test in the game holds the cross at the pointer against the ends of the plan in the same way: TestSystem.Crossed.
        Test("game test: the cross and the ends of a plan", () =>
        {
            foreach (var tile in Catalog.Tiles.Where(t => t.type != null)) foreach (bool there in new[] { false, true })
            {
                if (there && !new[] { "Diamond", "Trumpet", "Turbine", "Narrow Y", "Evenly split Y" }.Contains(tile.type)) continue; var city = new FakeCity(); if (there) city.Put(new Lay(city.ground, false).Way(Lay.kHighway, new V(0, 0), 0, -1440, 1440).roads);
                var c = new Choice(); c.Pick(tile.Recipe); if (!there) c.rotation = 40; var aim = Aim.At(city, new V(0, 0), c); var a = Ask(city, c.Ask(aim, 20).ToString()); if (!(bool)a["ok"]) { Check(false, tile.title + ": no plan"); continue; } var plan = Drawn.Of(a["plans"][0], aim, c.rotation);
                Func<double, double, double> apart = (p, q) => { double d = Choice.Turn(p - q); return Math.Min(d, 360 - d); }; var arms = new Cross().At(city, c, aim, 0).Select(l => Aim.Compass(l.way)).ToList(); var legs = plan.ends.Concat(plan.snapped).Select(e => Aim.Compass(e.at.Flat - aim.at)).ToList();
                string told = $"{tile.title}{(there ? " on a highway" : "")}: arms {string.Join(", ", arms.Select(x => $"{x:0}"))}, legs {string.Join(", ", legs.Select(x => $"{x:0}"))}"; Check(arms.Count > 0 && legs.All(l => arms.Any(x => apart(x, l) < 12)) && (there || arms.All(x => legs.Any(l => apart(x, l) < 12))), told);
            }
        });
        // What the test in the game expects when the whole interchange is raised or lowered: TestSystem.Lifted_.
        foreach (string type in new[] { "Diamond", "Turbine", "Trumpet" }) Test("game test: raised and lowered by a step, " + type, () =>
        {
            foreach (double step in new[] { 10, 5, 2.5 }) foreach (bool up in new[] { true, false })
            {
                var city = new FakeCity(); var c = new Choice(); c.Pick(Solver.Recipes.First(r => r.name == type)); var aim = Aim.At(city, new V(0, 0), c); Func<Drawn> ask = () => { var a = Ask(city, c.Ask(aim, 20).ToString()); return (bool)a["ok"] ? Drawn.Of(a["plans"][0], aim, c.rotation) : null; };
                var was = ask(); if (was == null) { Check(false, "no plan"); return; } c.Hold(was); c.Raise(up, step); var now = ask(); string what = $"{(up ? "raised" : "lowered")} by {step}"; if (now == null) { Check(false, what + ": no plan"); continue; } double by = c.elevation; Check(now.elevation == by && Math.Abs(by) == step, $"{what}: {now.elevation} and {by}");
                Func<Drawn, Dictionary<string, P>> starts = d => d.roads.GroupBy(r => r.track).ToDictionary(g => g.Key, g => g.First().curve[0]); var from = starts(was); var to = starts(now); var both = from.Keys.Where(to.ContainsKey).ToList(); double high = both.Max(k => Math.Abs(to[k].y - from[k].y - by)), aside = both.Where(k => !Pointed.Highway(k) && k != "road").Max(k => (to[k].Flat - from[k].Flat).Length); Check(both.Count == from.Count && high < 5.5 && aside < 3, $"{what}: {both.Count} of {from.Count} roads, {high:0.0} m too high or low, {aside:0.0} m aside");
                var points = now.Handles().ToList(); double off = was.Handles().Where(h => h.track != null).Max(p => points.Where(h => h.knob == p.knob && h.own == p.own && h.track == p.track).Select(h => Math.Abs(h.at.y - p.at.y - by)).DefaultIfEmpty(1e6).Min()); Check(off < 5.5, $"{what}: a point is {off:0.0} m off");
            }
        });
        // The right turns pulled inward as in TestSystem.Inward, without what a hand adds to it.
        foreach (string type in new[] { "Cloverleaf", "Cloverleaf with C-D roads", "Turbine", "Stack" }) Test("game test: right turns pulled in, " + type, () =>
        {
            var city = new FakeCity(); var c = new Choice(); c.Pick(Solver.Recipes.First(r => r.name == type)); var aim = Aim.At(city, new V(0, 0), c); Func<Drawn, Drawn> ask = d => { var a = Ask(city, (d == null ? c.Ask(aim, 20) : c.AskOn(aim, d, false, 1)).ToString()); return (bool)a["ok"] ? Drawn.Of(a["plans"][0], aim, c.rotation) : null; };
            var plan = ask(null); if (plan == null) { Check(false, "no plan"); return; } double across = plan.across; string own = plan.Handles().First(h => h.knob == Settings.kOuter).own, went = ""; double last = 1e9;
            for (int i = 0; i < 3; i++) { var h = plan.Handles().First(x => x.own == own && x.knob == Settings.kOuter); if (i == 0) last = h.value; c.Drag(plan, h, false, h.value - 60); var now = ask(plan); if (now == null) { went += ", no plan"; continue; } plan = now; double v = plan.Handles().First(x => x.own == own && x.knob == Settings.kOuter).value; Check(v <= last + 3, $"it jumps from {last:0} to {v:0} m"); last = v; went += $", {v:0} m"; }
            Check(plan.across <= across * 1.05, $"it grows from {across:0} to {plan.across:0} m"); Console.WriteLine($"  {type}: {across:0} to {plan.across:0} m across{went}");
        });
        Test("game test: before publishing, additions first", () =>
        {
            var o = Order.Publish(null); foreach (var x in new[] { "road ends|Turbine, flicked to the extremes and back", "road ends|Diamond, curved on a highway, built and taken back", "waits|Turbine", "editing|Cloverleaf, edited on uneven land", "editing|Turbine, a long session", "editing|Turbine, edited", "symmetry|Turbine", "presets|Turbine", "elevation|Diamond", "options|Diamond, raised inside a Pinavia", "one undo|Turbine", "without the traffic mods|Diverging diamond", "roads there|Diamond on a two-way highway", "types|Trumpet" }) Check(o.Wants(x.Split('|')[0], x.Split('|')[1]), x + " is left out");
            foreach (var x in new[] { "types|Diamond", "shaping|Turbine, arrows", "lanes|Diamond, highway 2, road 1", "shaping|Cloverleaf, size and bends", "hill|Diamond", "angles|Diamond at 60 degrees", "roads there|Turbine on a highway", "outer ramps|Cloverleaf with C-D roads", "waits|Turbine, red", "road ends|Stack, flicked to the extremes and back" }) Check(!o.Wants(x.Split('|')[0], x.Split('|')[1]), x + " is basic solving"); Check(o.run.IndexOf("road ends") == 1 && o.run.IndexOf("editing") == 2 && o.run.IndexOf("symmetry") < o.run.IndexOf("types"), "the additions do not come first");
            Check(o.Few && Order.Publish(null, true).Few && !Order.Read("{}").Few, "few");
            var short_ = Order.Publish(null, true); Check(short_.Wants("without the traffic mods", "Diamond") && short_.Wants("first", Order.kSmoke) && !short_.Wants("undo", "Diamond on a highway"), "the part without the traffic mods");
        });
        Test("game test: a chain of changes is the same each time", () =>
        {
            var city = new FakeCity(); var c = new Choice(); c.Pick(Solver.Recipes.First(r => r.name == "Turbine")); var aim = Aim.At(city, new V(0, 0), c); var a = Ask(city, c.Ask(aim, 20).ToString()); var plan = Drawn.Of(a["plans"][0], aim, c.rotation); var now = new Edits.State { plan = plan, told = c.Told(), good = true, placed = true, rests = true, steps = 1 };
            Func<int, List<string>> chain = seed => { var e = new Edits(seed); return Enumerable.Range(0, 40).Select(i => e.Next(now, plan.Handles(), new List<Drawn.Arrow>(), c, aim)?.text ?? "none").ToList(); }; var one = chain(1); Check(one.SequenceEqual(chain(1)) && !one.SequenceEqual(chain(2)), "it is not the same"); foreach (string kind in new[] { "pull ", "Shift + pull", "square ", "Undo" }) Check(one.Concat(chain(2)).Any(x => x.StartsWith(kind)), kind + " never comes");
            // What has to hold after a change.
            var pull = Enumerable.Range(1, 50).Select(i => new Edits(i).Next(now, plan.Handles().Where(h => h.knob == Settings.kOuter).ToList(), new List<Drawn.Arrow>(), c, aim)).First(e => e != null && e.kind == "pull"); Func<bool, string, int, bool, Edits.State> state = (good, told, steps, rests) => new Edits.State { plan = plan, told = told, good = good, placed = true, rests = rests, steps = steps };
            Check(new Edits(1).After(pull, now, state(true, "x", 2, true), c, 0.5) == null, "a good one"); Check(new Edits(1).After(pull, now, state(false, "x", 2, true), c, 0.5)?.Contains("turned one red") == true, "red"); Check(new Edits(1).After(pull, now, state(true, "x", 2, true), c, 1.5)?.Contains("1.5 s") == true, "slow"); Check(new Edits(1).After(pull, now, state(true, "x", 1, true), c, 0.5)?.Contains("Undo does not know") == true, "not known"); Check(new Edits(1).After(pull, now, state(true, "x", 2, false), c, 0.5)?.Contains("come to rest") == true, "rest");
            var undo = new Edits.Edit { kind = "undo", name = "undo", text = "Undo" }; var chained = new Edits(1); chained.After(pull, now, state(true, "x", 2, true), c, 0.5); Check(chained.After(undo, state(true, "x", 2, true), state(true, "y", 1, true), c, 0.1)?.Contains("other settings") == true, "another state after Undo");
        });
        Test("game test: order and results", () =>
        {
            var o = Order.Read("{\"name\":\"a\",\"run\":[\"types\"],\"only\":[\"stack\"],\"quit\":false}"); Check(o.Wants("types Cloverstack") && !o.Wants("types Diamond") && !o.quit && !o.mine, "the order is read wrongly");
            string folder = Path.Combine(Path.GetTempPath(), "instachange-" + Guid.NewGuid().ToString("N")); try
            {
                var r = new Results(folder) { group = "types", name = "Stack" }; r.Is("fits", true); r.Is("stands", false, "3 of 4"); r.Add("shape", Results.kLook); r.Write("Done."); string all = File.ReadAllText(Path.Combine(folder, "summary.txt"));
                Check(all.Contains("1 passed, 1 failed, 1 to look at. Done.") && all.Contains("types / Stack: stands: 3 of 4"), all); Check(File.ReadAllLines(Path.Combine(folder, "results.jsonl")).Length == 3, "a line is missing");
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
            var whole = Order.Publish("C:\\x"); Check(!whole.quit && whole.button && whole.news == null && whole.run[0] == "first" && whole.run.Last() == "ditches" && whole.run.Distinct().Count() == whole.run.Count, "the order before publishing");
            var second = Order.Publish("C:\\x", true); Check(second.without && !whole.without && second.button && !second.quit && second.results == "C:\\x" && second.run.Count < whole.run.Count && second.run.All(whole.run.Contains), "its part without the traffic mods");
            Check(Results.File_("Types / Single point (SPUI)") == "types-single-point-spui", Results.File_("Types / Single point (SPUI)"));
        });
    }
}
