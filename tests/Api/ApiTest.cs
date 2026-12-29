using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Instachange;
using Newtonsoft.Json.Linq;
using RampSolver;

/// <summary>Asks Instachange.Api as another mod does, and checks the answers against docs/interface.md. The city is made up, so nothing here shows
/// what the game says to the roads.</summary>
internal static class ApiTest
{
    private static int s_Checks, s_Failed;
    private static string s_Name;

    internal static void Check(bool ok, string what) { s_Checks++; if (ok) return; s_Failed++; Console.WriteLine($"FAILED {s_Name}: {what}"); }

    internal static JObject Ask(FakeCity city, string question, Action<string> better = null, CancellationToken stop = default)
    {
        Solving.game = city; var r = JObject.Parse(Api.Solve(question.Replace('\'', '"'), better, stop).Result);
        foreach (string n in new[] { "ok", "stopped", "plans", "refused", "faults" }) Check(r[n] != null, "no \"" + n + "\"");
        Check((bool)r["ok"] == ((JArray)r["plans"]).Count > 0, "ok says something else than plans"); Check(((JArray)r["plans"]).Count <= 5, "more than five plans"); Check(((JArray)r["faults"]).Count == 0, "faults: " + r["faults"]);
        return r;
    }

    private static string Problems(JObject r) => string.Join("\n", (r["problems"] ?? new JArray()).Select(p => p["code"] + ": " + p["text"]));
    internal static string Said(JObject r) => Problems(r) + string.Join("; ", r["refused"].Select(x => x["type"] + " (" + x["code"] + "): " + x["text"]));

    private static Curved Curve(JToken road) { var c = road["curve"].Select(q => new P(new V((double)q[0], (double)q[2]), (double)q[1])).ToArray(); return new Curved(c[0], c[1], c[2], c[3]); }

    private static V Flat(JToken p) => new V((double)p[0], (double)p[2]);

    /// <summary>What has to be true of every plan: whole roads in the city that lead from every way in to every way out.</summary>
    internal static void Whole(FakeCity city, JObject r, string what, bool every = true)
    {
        Check((bool)r["ok"], $"{what}: no plan. {Said(r)}");
        foreach (JObject plan in r["plans"])
        {
            string name = what + ", " + plan["type"]; every &= (string)plan["type"] != "Spiral" /* no roads from leg to leg */; var nodes = (JArray)plan["nodes"]; var roads = (JArray)plan["roads"]; int n = nodes.Count;
            foreach (string w in new[] { "type", "about", "size_m", "highest_road_m", "tightest_ramp_m", "steeper", "weaves", "settings_used", "nodes", "roads", "remove", "lights" }) Check(plan[w] != null, $"{name}: no \"{w}\"");
            var outs = new List<int>[n]; var ins = new int[n]; var two = new bool[n]; for (int i = 0; i < n; i++) outs[i] = new List<int>();
            foreach (var x in roads)
            {
                int a = (int)x["from"], b = (int)x["to"]; var c = (JArray)x["curve"]; var type = city.Type((string)x["prefab"]);
                Check(c.Count == 4 && a != b, name + ": a road without two ends"); Check((Flat(c[0]) - Flat(nodes[a]["at"])).Length < 18 && (Flat(c[3]) - Flat(nodes[b]["at"])).Length < 18, $"{name}: {x["name"]} ends far from its node");
                outs[a].Add(b); ins[b]++; if (!type.oneway) { outs[b].Add(a); ins[a]++; }
            }
            Check(Enumerable.Range(0, n).All(i => outs[i].Count + ins[i] > 0), name + ": a node without roads");
            // Only the ends of the plan have one road, or two where they run into a two-way highway.
            var ends = Enumerable.Range(0, n).Where(i => roads.Count(x => (int)x["from"] == i || (int)x["to"] == i) == 1 || nodes[i]["joins"] != null).ToList(); var first = ends.Where(i => outs[i].Count > 0).ToList(); var last = ends.Where(i => ins[i] > 0).ToList();
            foreach (int i in first)
            {
                var seen = new HashSet<int> { i }; var next = new Queue<int>(seen); while (next.Count > 0) foreach (int k in outs[next.Dequeue()]) if (seen.Add(k)) next.Enqueue(k);
                // Turning round is not asked for.
                if (every) Check(last.Count(seen.Contains) >= last.Count - 1, $"{name}: from {nodes[i]["at"].ToString(0)} not to every way out");
            }
            foreach (var j in nodes.Where(x => x["joins"] != null))
            {
                Id.Read((string)j["joins"], out var id); var at = city.Node(id).at; var p = j["at"];
                Check((float)p[0] == (float)at.x && (float)p[1] == (float)at.y && (float)p[2] == (float)at.z, name + ": a joined node is not where the city has it");
                int k = nodes.IndexOf(j); var there = roads.Where(x => (int)x["from"] == k || (int)x["to"] == k).ToList();
                Func<JToken, JToken> end = x => x["curve"][(int)x["from"] == k ? 0 : 3];
                if (there.Count == 1)
                {
                    // With another number of lanes only the inner ones run on, so the ends lie half a lane apart for each.
                    var mine = city.Type((string)there[0]["prefab"]); int more = city.Node(id).ends.Select(city.Segment).Where(s => s != null && s.type.oneway && mine.oneway && mine.highway).Select(s => Math.Abs(s.type.lanes - mine.lanes)).DefaultIfEmpty(0).Max(); var e = end(there[0]);
                    Check(JToken.DeepEquals(e, p) || more > 0 && more <= 2 && Math.Abs((Flat(e) - Flat(p)).Length - 2 * more) < 0.1 && Math.Abs((double)e[1] - (double)p[1]) < 0.01, name + ": a road does not end at the node it joins"); continue;
                }
                Both(city, id, there, end, name);
            }
            var gone = plan["remove"].Select(x => { Id.Read((string)x, out var id); return id; }).ToList(); Check(gone.All(e => city.Segment(e) != null) && gone.Distinct().Count() == gone.Count, name + ": removes what is not there");
        }
    }

    /// <summary>Two carriageways at the node of a two-way highway: each comes in on its own lanes, in the direction of its traffic, at a small angle.</summary>
    private static void Both(FakeCity city, Id node, List<JToken> there, Func<JToken, JToken> end, string name)
    {
        Check(there.Count == 2 && there.Count(x => end(x) == x["curve"][0]) == 1, name + ": not one road in and one out at a two-way highway"); if (there.Count != 2) return;
        var open = city.Node(node).ends.Select(city.Segment).Where(s => s.Both).ToList(); Check(open.Count > 0, name + ": two roads at a node of something else"); double best = 1e9; string why = "";
        // One of its roads stays, and which one is not said here: the one that fits.
        foreach (var s in open)
        {
            bool starts = s.start.Equals(node); var away = s.curve.Along(starts ? 0 : 1) * (starts ? 1 : -1); double worst = 0; string said = "";
            foreach (var x in there)
            {
                bool comes = end(x) == x["curve"][0]; /* out of the two-way highway */ var c = Curve(x); var drive = away * (comes ? -1 : 1); double lanes = city.Type((string)x["prefab"]).lanes; var on = s.curve.Along(starts ? 0 : 1); bool with = drive.Dot(on) > 0;
                int into = with ? s.ahead : s.back; var to = city.Node(node).at.Flat + V.Right(Math.Atan2(on.z, on.x)) * (with ? s.aheadAt : s.backAt);
                double off = (Flat(end(x)) - to).Length, angle = Math.Acos(Math.Min(1, c.Along(comes ? 0 : 1).Dot(drive))) * 180 / Math.PI; if (lanes != into) off += 99; said += $" {off:0.00} m off, {angle:0.0} degrees;"; worst = Math.Max(worst, off + (angle < 3 || angle > 9 ? 50 : 0));
            }
            if (worst < best) { best = worst; why = said; }
        }
        Check(best < 0.05, name + ": into a two-way highway:" + why);
    }

    /// <summary>A two-way highway from one place to another, with a node every 100 m. turned: every second road is drawn the other way.</summary>
    internal static List<Id> Two(FakeCity city, string kind, V from, V to, bool turned)
    {
        int n = (int)Math.Round((to - from).Length / 100); var at = Enumerable.Range(0, n + 1).Select(i => { var v = from + (to - from) * (i / (double)n); return city.AddNode(new P(v, city.ground(v))); }).ToArray();
        return Enumerable.Range(0, n).Select(i => city.Road(kind, turned && i % 2 == 1 ? new[] { at[i + 1], at[i] } : new[] { at[i], at[i + 1] })[0]).ToList();
    }

    /// <summary>Whether a highway of a plan is one two-way road all along. Then it is of this kind everywhere, and nothing of it has a road for each direction.</summary>
    private static bool One(JToken p, string kind, string what, char highway = 'A')
    {
        var own = p["roads"].Where(x => ((string)x["name"])[0] == highway && "+-".Contains(((string)x["name"])[1])).ToList(); if (!own.Any(x => ((string)x["name"]).StartsWith(highway + "+-"))) return false;
        Check(own.All(x => (string)x["prefab"] == kind && ((string)x["name"]).StartsWith(highway + "+-")), $"{what}: not only {kind}: {string.Join(", ", own.Select(x => (string)x["prefab"]).Distinct())}"); return true;
    }

    /// <summary>That a two-way highway keeps its lanes where it has a road for each direction: at its ends each has as many as the highway has that way.</summary>
    private static void Kept(FakeCity city, JToken p, int least, int most, string what)
    {
        foreach (var x in p["roads"].Where(x => new[] { "A+", "A-" }.Contains(((string)x["name"]).Split('\t')[0].Split(' ')[0]) && (p["nodes"][(int)x["to"]]["joins"] != null || p["nodes"][(int)x["from"]]["joins"] != null))) { int n = city.Type((string)x["prefab"]).lanes; Check(n >= least && n <= most, $"{what}: {x["name"]} has {n} lanes"); }
    }

    /// <summary>That a plan replaces one stretch of a two-way highway without a hole, and joins the nodes at both ends of it.</summary>
    private static void Taken(FakeCity city, List<Id> h, JToken p, string id, int most, string what)
    {
        var gone = p["remove"].Select(e => h.FindIndex(x => x.ToString() == (string)e)).OrderBy(i => i).ToList(); Check(gone.Count > 1 && gone[0] >= 0 && gone.Last() - gone[0] == gone.Count - 1 && p["remove"].Any(e => (string)e == id), what + ": what it replaces: " + string.Join(", ", gone)); if (gone.Count == 0 || gone[0] < 0) return;
        Func<int, string> node = i => { var s = city.Segment(h[i]); var o = i + 1 < h.Count ? city.Segment(h[i + 1]) : null; bool on = o == null || s.end.Equals(o.start) || s.end.Equals(o.end); return (on ? s.start : s.end).ToString(); }; // where the road i begins along the highway
        Check(Joins(p).Count == 2 && Joins(p).Contains(node(gone[0])) && (gone.Last() + 1 >= h.Count || Joins(p).Contains(node(gone.Last() + 1))), what + ": joins other nodes than those where it ends"); Steps(p, most, what);
    }

    /// <summary>The two directions that run into one road: one surface at its node, as high as each other there, clear of each other behind the piece that begins there, and without a sharp bend.</summary>
    private static void Apart(FakeCity city, JToken p, string what)
    {
        var nodes = p["nodes"].ToList(); var roads = p["roads"].ToList();
        for (int k = 0; k < nodes.Count; k++)
        {
            if (nodes[k]["joins"] == null) continue; var two = roads.Where(x => (int)x["from"] == k || (int)x["to"] == k).ToList(); if (two.Count != 2) continue;
            var c = two.Select(Curve).ToArray(); var starts = two.Select(x => (int)x["from"] == k).ToArray(); double wide = two.Sum(x => city.Type((string)x["prefab"]).width) / 2, met = 0, bend = 1e9, step = 0;
            for (int i = 0; i <= 40; i++) { double t = starts[0] ? i / 40.0 : 1 - i / 40.0; var at = c[0].At(t); double off = c[1].Distance(at.Flat, out double u); if (off < wide) { met = Math.Max(met, (at.Flat - c[0].At(starts[0] ? 0 : 1).Flat).Length); step = Math.Max(step, Math.Abs(c[1].At(u).y - at.y)); } }
            foreach (var x in c) for (int i = 1; i < 20; i++) { V a = x.At((i - 1) / 20.0).Flat, b = x.At(i / 20.0).Flat, d = x.At((i + 1) / 20.0).Flat, v = b - a, w = d - b; double turn = Math.Abs(Math.Atan2(v.x * w.z - v.z * w.x, v.Dot(w))); bend = Math.Min(bend, v.Length / Math.Max(1e-9, turn)); }
            double shortest = c.Min(x => x.Length); s_Least = Math.Min(s_Least, bend); s_Step = Math.Max(s_Step, step);
            Check(met < shortest - 5, $"{what}: the two directions are one surface for {met:0} m, and the first piece is {shortest:0} m long"); Check(step < 0.6, $"{what}: {step:0.00} m between the heights of the two directions"); Check(bend > 350, $"{what}: a bend of {bend:0} m where the two directions meet");
        }
    }
    private static double s_Least = 1e9, s_Step;

    /// <summary>On the way into a two-way highway one lane ends after the other, and where it does the inner border runs straight on: nobody has to move over from both sides.</summary>
    private static void Steps(JToken p, int most, string what)
    {
        // A highway that is one two-way road all along has no such place.
        Func<JToken, int> lanes = x => int.Parse(System.Text.RegularExpressions.Regex.Match((string)x["prefab"], @"(\d+) lane").Groups[1].Value); var roads = p["roads"].Where(x => ((string)x["prefab"]).StartsWith("Highway Oneway")).ToList();
        foreach (var first in roads.Where(x => p["nodes"][(int)x["to"]]["joins"] != null || p["nodes"][(int)x["from"]]["joins"] != null))
        {
            var x = first; bool outward = p["nodes"][(int)x["to"]]["joins"] != null; int guard = 0;
            while (guard++ < 9 && lanes(x) != most)
            {
                string track = ((string)x["name"]).Split('\t')[0]; var y = roads.FirstOrDefault(o => ((string)o["name"]).Split('\t')[0] == track && (outward ? (int)o["to"] == (int)x["from"] : (int)o["from"] == (int)x["to"])); if (y == null) break;
                Curved a = Curve(x), b = Curve(y); V pa = outward ? a.a.Flat : a.d.Flat, pb = outward ? b.d.Flat : b.a.Flat; int more = lanes(y) - lanes(x); double off = (pb - pa).Length; Check(Math.Abs(more) <= 1 && Math.Abs(off - 2 * Math.Abs(more)) < 0.05, $"{what}: {x["name"]} with {lanes(x)} lanes after {lanes(y)}, {off:0.00} m beside it"); x = y;
            }
        }
    }

    /// <summary>A new highway closes into a piece of a two-way road at both ends: one road in and one out on its lanes, as high as each other, and with no jump into that piece.</summary>
    private static void Closed(FakeCity city, JToken p, string kind, string what)
    {
        var roads = p["roads"].ToList(); var type = city.Type(kind); var stubs = roads.Where(x => ((string)x["name"]).StartsWith("stub")).ToList(); Check(stubs.Count == 2 && stubs.All(x => (string)x["prefab"] == kind), $"{what}: {stubs.Count} pieces of the two-way road");
        foreach (var x in stubs)
        {
            int k = (int)x["from"]; var c = Curve(x); var u = c.Along(0); var there = roads.Where(o => o != x && ((int)o["from"] == k || (int)o["to"] == k)).ToList(); Check(there.Count == 2 && there.Count(o => (int)o["to"] == k) == 1, what + ": not one road in and one out"); if (there.Count != 2) continue;
            foreach (var o in there)
            {
                bool outward = (int)o["to"] == k; var b = Curve(o); var end = outward ? b.d : b.a; var to = c.a.Flat + V.Right(Math.Atan2(u.z, u.x)) * (type.Aside * (outward != city.left ? 1 : -1)); double angle = Math.Acos(Math.Min(1, b.Along(outward ? 1 : 0).Dot(u * (outward ? 1 : -1)))) * 180 / Math.PI;
                Check((end.Flat - to).Length < 0.05 && Math.Abs(end.y - c.a.y) < 0.01, $"{what}: {o["name"]} ends {(end.Flat - to).Length:0.00} m beside its lanes"); Check(angle < 9, $"{what}: {o["name"]} comes in at {angle:0.0} degrees"); Check(city.Type((string)o["prefab"]).lanes == type.lanes / 2, $"{what}: {o["prefab"]} into {kind}");
            }
            // As high as each other for as long as they are one surface.
            Curved p0 = Curve(there[0]), p1 = Curve(there[1]); double wide = there.Sum(o => city.Type((string)o["prefab"]).width) / 2, step = 0; for (int i = 0; i <= 40; i++) { var at = p0.At(i / 40.0); if (p1.Distance(at.Flat, out double t) < wide) step = Math.Max(step, Math.Abs(p1.At(t).y - at.y)); } Check(step < 0.6, $"{what}: {step:0.00} m between the heights of the two directions");
            double steep = 0; string where = ""; foreach (var y in roads.Where(o => ((string)o["name"])[0] == 'A').Concat(new[] { x })) for (int i = 0; i < 20; i++) { P a = Curve(y).At(i / 20.0), b = Curve(y).At((i + 1) / 20.0); double g = Math.Abs(b.y - a.y) / (b.Flat - a.Flat).Length; if (g > steep) { steep = g; where = $"{y["name"]} at {i}/20"; } } Check(steep < ((bool)p["steeper"] ? 0.075 : 0.065), $"{what}: {steep * 100:0.0} % steep, {where}");
        }
    }

    private static List<string> Joins(JToken plan) => plan["nodes"].Where(n => n["joins"] != null).Select(n => (string)n["joins"]).ToList();

    private static readonly List<KeyValuePair<string, Action>> s_Tests = new List<KeyValuePair<string, Action>>();
    internal static void Test(string name, Action a) => s_Tests.Add(new KeyValuePair<string, Action>(name, a));

    private static int Main(string[] words)
    {
        if (words.Length > 0 && words[0] == "movements") { RulesTest.Print(); return 0; }
        if (words.Length > 0 && words[0] == "flow") { FlowTest.Print(); return 0; }
        ToolTest.Run(); StarTest.Run(); SpiralTest.Run(); CrossTest.Run(); RulesTest.Run(); ExistingTest.Run(); FlowTest.Run(); NearTest.Run(); GameTestTest.Run(); PaintTest.Run(); SignTest.Run(); StreetTest.Run(); EasingTest.Run(); PaintChoiceTest.Run(); RepaintTest.Run(); LinePictureTest.Run(); FuzzTest.Run(); CommaTest.Run(); FoldTest.Run(); SteepTest.Run(); ArchTest.Run();
        Test("describe", () =>
        {
            var all = JObject.Parse(Api.Describe(null)); Check(Api.Version == 1, "version"); Check(((JArray)all["types"]).Count == Solver.Recipes.Count(r => !r.drawn), "types"); Check(all["types"].Any(t => (string)t["name"] == "Diverging diamond"), "no diverging diamond");
            var turn = all["types"].SelectMany(t => t["settings"]).First(s => (string)s["name"] == "turn_radius"); Check((double)turn["least"] < (double)turn["from"], "turn_radius: least and from");
            foreach (var s in all["settings"]) { Check((double)s["least"] <= (double)s["usual"] && (double)s["usual"] <= (double)s["most"], s["name"] + ": usual"); foreach (string w in new[] { "least", "usual", "most" }) { string no = Settings.Set(new Site(), (string)s["name"], new[] { (double)s[w] }); Check(no == null, s["name"] + " " + w + ": " + no); } }
            Check(((JArray)JObject.Parse(Api.Describe("trumpet"))["types"]).Count == 2, "by a word"); Check(((JArray)JObject.Parse(Api.Describe("nothing"))["types"]).Count == 0, "an unknown word");
        });

        Test("free land is what the solver gives", () =>
        {
            foreach (var x in new[] { ("road", "road_crosses", "Diamond", 90), ("road", "road_crosses", "SPUI", 80), ("end", "highway_ends", "Trumpet", 90), ("cross", "highway_crosses", "Cloverleaf", 90) })
            {
                var city = new FakeCity(); var r = Ask(city, $"{{'junction':'{x.Item2}','at':[1000,-500],'heading_deg':0,'second_heading_deg':{x.Item4},'type':'{x.Item3}'}}"); Whole(city, r, x.Item3); if (!(bool)r["ok"]) continue;
                double north = Math.PI / 2, east = north - x.Item4 * Math.PI / 180; var site = new Site { tries = 120, a = Highway.Bent("A", new V(), north), land = v => 500 }; site.limits.clear = Math.Ceiling(5 + 1 + 1.5);
                site.limits.clear = Math.Max(11, site.limits.clear); site.limits.legToGround = 1; site.limits.ringWidth = x.Item1 == "road" ? 16 : 12; if (x.Item1 == "road") { var b = Highway.Bent("B", new V(), east).middle; b.name = "road"; b.kind = Kind.Road; site.road = b; site.roadWidth = 24; } else { site.b = Highway.Bent("B", new V(), east + (x.Item1 == "end" ? Math.PI : 0)); site.ends = x.Item1 == "end"; }
                var best = Solver.Choose(site, x.Item1, x.Item3)[0].Value.Best; best.Trim(); var cut = new Pieces(best, 5); var plan = r["plans"][0]; Check(((JArray)plan["roads"]).Count == cut.bits.Count, x.Item3 + ": number of roads");
                Check(cut.bits.Zip(plan["roads"], (b, y) => (new V((float)(b.a.x + 1000), (float)(b.a.z - 500)) - Flat(y["curve"][0])).Length < 0.01 && Math.Abs((float)b.a.y - (float)y["curve"][0][1]) < 0.01).All(ok => ok), x.Item3 + ": places");
            }
        });

        Test("better plans", () =>
        {
            var city = new FakeCity(); var got = new List<JObject>(); var r = Ask(city, "{'junction':'highway_crosses','at':[0,0],'heading_deg':10,'second_heading_deg':100,'settings':{'tries':200}}", s => { lock (got) got.Add(JObject.Parse(s)); });
            Whole(city, r, "last"); Check(got.Count > 0, "none on the way"); foreach (var g in got) { Whole(city, g, "on the way"); Check(((JArray)g["plans"]).Count == 1, "one plan each"); }
            var types = r["plans"].Select(p => (string)p["type"]).ToList(); Check(types.Distinct().Count() > 1, "only one type: " + string.Join(", ", types));
            var way = got.Select(g => (string)g["plans"][0]["type"]); foreach (string w in way) Check(Solver.Recipes.Any(x => x.name == w), "unknown type " + w);
            r = Ask(city, "{'junction':'highway_ends','at':[0,0],'heading_deg':0,'second_heading_deg':90,'type':'other way round','settings':{'tries':600}}", s => { var g = JObject.Parse(s); Check((string)g["plans"][0]["type"] == "Trumpet, other way round", "a turned type has the wrong name"); }); Whole(city, r, "turned");
            r = Ask(city, "{'junction':'highway_ends','at':[0,0],'heading_deg':0,'second_heading_deg':90,'type':'Full Y'}", s => throw new Exception("a caller with a fault")); Whole(city, r, "a caller with a fault");
        });

        Test("stop and the time limit", () =>
        {
            var city = new FakeCity(); const string kLong = "{'junction':'highway_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'settings':{'tries':2000}"; var r = Ask(city, kLong + ",'seconds':3}", null); Check((bool)r["stopped"], "the time limit is not told"); Whole(city, r, "time limit");
            // Subcontractor waits 3 seconds after stop.
            foreach (int after in new[] { 0, 1500, 6000 })
            {
                var stop = new CancellationTokenSource(); var watch = new Stopwatch(); bool first = true; stop.Token.Register(watch.Start); r = Ask(city, kLong + "}", s => { if (first) stop.CancelAfter(after); first = false; }, stop.Token);
                // A fast computer is through before the last one of these: then there was nothing to stop.
                Check((bool)r["stopped"] || after > 0 && watch.Elapsed.TotalSeconds < 0.1, "stop is not told"); Whole(city, r, "stopped"); Check(watch.Elapsed.TotalSeconds < 2, $"{watch.Elapsed.TotalSeconds:0.0} s from stop to the answer"); Console.WriteLine($"       {watch.Elapsed.TotalSeconds:0.00} s from stop to the answer");
            }
            r = Ask(city, kLong + "}", null, new CancellationToken(true)); Check((bool)r["stopped"] && !(bool)r["ok"] && r["problems"] == null, "stopped before it began: " + r);
            r = Ask(city, "{'junction':'road_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'type':'Diamond'}"); Check(!(bool)r["stopped"], "stopped without a reason");
            // A second one waits, and the wait is not its own time.
            Solving.game = city; var one = Api.Solve((kLong + ",'seconds':5}").Replace('\'', '"'), null, default); Thread.Sleep(500); var other = new CancellationTokenSource(); var two = Api.Solve((kLong + "}").Replace('\'', '"'), null, other.Token);
            var three = Api.Solve("{'junction':'road_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'type':'Diamond','seconds':4}".Replace('\'', '"'), null, default); Thread.Sleep(500); other.Cancel(); r = JObject.Parse(two.Result); Check(!one.IsCompleted && !three.IsCompleted, "two at a time"); Check((bool)r["stopped"] && !(bool)r["ok"], "stopped while it waits");
            r = JObject.Parse(three.Result); Check(one.IsCompleted && (bool)r["ok"] && !(bool)r["stopped"], "after the wait: " + Said(r));
        });

        Test("everything that is wrong at once", () =>
        {
            var city = new FakeCity(); city.locked.Add("Medium Road Oneway"); var small = city.Road("Small Road", new P(new V(0, 0), 500), new P(new V(100, 0), 500));
            var r = Ask(city, $"{{'junction':'road_crosses','highway':'{small[0]}','second_heading_deg':'east','type':'Diamond','colour':'red','settings':{{'ring_size':30,'loop_radius':50,'ramp_slope':99,'nonsense':1}},'crossing_road':'Highway Oneway - 2 lanes','ring_road':'Medium Road Oneway','legs':[{{'gap':30}}],'inside':[[0,0]],'planned':[{{'curve':[[0,0]],'width':8}}],'seconds':-1,'keep_roads':'no'}}");
            string all = Problems(r); foreach (string w in new[] { "colour", "Small Road", "second_heading_deg", "ring_size", "loop_radius", "ramp_slope", "nonsense", "crossing_road", "ring_road", "legs", "inside", "planned", "seconds", "keep_roads" }) Check(all.Contains(w), $"not named: {w}\n{all}");
            Check(all.Contains("locked: ") && all.Contains("place: "), "codes\n" + all);
            foreach (string bad in new[] { "", "nonsense", "[]", "{}", "{'junction':'x'}", "{'junction':5}", "null", "{} {}", "{'junction':'highway_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'type':'Pancake'}", "{'junction':'highway_crosses','at':[0,0],'heading_deg':NaN,'second_heading_deg':90}", "{'junction':'highway_crosses','at':[0,0],'second_heading_deg':90}", "{'junction':'highway_ends','at':[0,0],'heading_deg':0}", "{'junction':'highway_crosses','highway':'9:9','second_heading_deg':90}", "{'junction':'highway_crosses','highway':'nine','second_heading_deg':90}", "{'junction':'highway_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'bend_radius':100}", "{'junction':'highway_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'prefab':'Medium Road'}", "{'junction':'highway_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'settings':[1]}", "{'junction':'highway_crosses','at':[99999999999999999999999999999,0],'heading_deg':0,'second_heading_deg':90}" })
            { r = Ask(city, bad); string said = Problems(r); Check(!(bool)r["ok"] && said.Length > 0 && !said.Contains("fault:"), $"{bad}: {r}"); }
            // Legs that say nothing about a direction are no reason not to ask for it.
            foreach (string legs in new[] { "[]", "null", "[{'heading_deg':0,'gap':30}]" })
            {
                r = Ask(city, "{'junction':'highway_crosses','at':[0,0],'legs':" + legs + "}"); string said = Problems(r); Check(((JArray)r["problems"]).Count == 2 && said.Contains("heading_deg") && said.Contains("second_heading_deg") && !said.Contains("fault:"), $"legs {legs} without directions: {said}");
                r = Ask(city, "{'junction':'highway_crosses','at':[0,0],'heading_deg':0,'legs':" + legs + "}"); said = Problems(r); Check(((JArray)r["problems"]).Count == 1 && said.Contains("second_heading_deg"), $"legs {legs} without the second direction: {said}");
            }
            r = Ask(city, "{'junction':'road_crosses','at':[3000,0],'heading_deg':0,'second_heading_deg':90,'type':'Diamond','legs':[]}"); Whole(city, r, "an empty list of legs");
            Solving.game = city; r = JObject.Parse(Api.Solve(null, null, default).Result); Check(Problems(r).StartsWith("question"), "null");
            city.loaded = false; r = Ask(city, "{'junction':'road_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90}"); Check(Problems(r).StartsWith("no_city"), "no city: " + r); Solving.game = null; r = JObject.Parse(Api.Solve("{\"junction\":\"road_crosses\",\"at\":[0,0],\"heading_deg\":0,\"second_heading_deg\":90}", null, default).Result); Check(Problems(r).StartsWith("no_city"), "no game: " + r);
        });

        Test("codes", () =>
        {
            var city = new FakeCity(); var r = Ask(city, "{'junction':'highway_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'inside':[[-90,-90],[90,-90],[90,90],[-90,90]],'type':'Cloverstack'}"); Check((string)r["refused"][0]["code"] == "outside", "outside: " + Said(r));
            r = Ask(city, "{'junction':'highway_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':20,'type':'Cloverstack'}"); Check((string)r["refused"][0]["code"] == "no_fit", "an angle: " + Said(r));
            var c = new FakeCity(); var h = c.Highway(new V(0, -100), new V(0, 100)); r = Ask(c, $"{{'junction':'road_crosses','highway':'{h[0][1]}','second_heading_deg':90,'type':'Diamond'}}"); Check((bool)r["ok"], "a new highway goes on past the open ends of a short one: " + Said(r));
            c = new FakeCity(); var both = Two(c, "Highway Twoway - 2 lanes", new V(0, -100), new V(0, 100), false); r = Ask(c, $"{{'junction':'road_crosses','highway':'{both[0]}','second_heading_deg':90,'type':'Diamond'}}"); Check(!(bool)r["ok"] && (string)r["refused"][0]["code"] == "too_short", "a short two-way highway: " + Said(r));
            foreach (var x in new[] { ("A- is 26 m too short for right1: the interchange needs more room before the highway 5:1", "too_short"), ("left1: 12 m too little room between its ends", "too_short"), ("too steep: left1 climbs 9.1% at 1.0,2.0", "too_steep"), ("too steep to fit: left1 has to pass over existing 5:1 at 0.0,0.0, and there is no room to climb", "too_steep"), ("left1 does not fit under existing 5:1 at 1.0,2.0: 3.2 m too high", "in_the_way"), ("B+ would reach the highway 7:1 1.2 m too high", "too_steep"), ("left1: no room beside the other ramps", "no_fit"), ("Trumpet: a fault of the mod on this place", "fault") }) Check(Solving.Code(x.Item1) == x.Item2, x.Item1 + ": " + Solving.Code(x.Item1));
        });

        foreach (bool left in new[] { false, true })
        {
            string side = left ? ", traffic on the left" : "";
            Test("ramps at an existing highway on sloping land" + side, () =>
            {
                // The game cuts a road where it is about 4 m above the land. Right behind the joint with a highway that is there it refuses that.
                foreach (double slope in new[] { 0.035, -0.035 }) foreach (string type in new[] { "Single point (SPUI)", "Diamond" }) foreach (int at in new[] { 11, 12, 13 })
                {
                    var city = new FakeCity { left = left, ground = v => 500 + slope * v.x + 1.5 * Math.Sin(v.x / 90 + v.z / 140) }; var h = city.Highway(new V(-1200, 0), new V(1200, 0));
                    var r = Ask(city, $"{{'junction':'road_crosses','highway':'{h[0][at]}','second_heading_deg':0,'type':'{type}'}}"); Check((bool)r["ok"], $"{type}, {slope}: no plan. {Said(r)}"); if (!(bool)r["ok"]) continue;
                    var roads = r["plans"][0]["roads"]; int joints = 0;
                    foreach (bool end in new[] { false, true })
                        foreach (var x in roads.Where(x => ((string)x["name"]).StartsWith(end ? "on" : "off")))
                        {
                            int k = (int)x[end ? "to" : "from"]; if (roads.Count(y => ((string)y["name"])[0] == 'A' && ((int)y["from"] == k || (int)y["to"] == k)) < 2) continue; joints++;
                            var c = Curve(x); double length = c.Length; int n = 40; Func<double, double> high = t => { var q = c.At(end ? 1 - t : t); return q.y - city.ground(q.Flat); }; bool low = high(0) < 4; int cut = Enumerable.Range(1, n).FirstOrDefault(i => high(i / (double)n) < 4 != low);
                            Check(cut == 0 || cut * length / n > 48, $"{type}, {slope}, {at}: {x["name"]} is cut {cut * length / n:0} m behind its joint");
                        }
                    Check(joints == 4, $"{type}: {joints} joints with the highway");
                }
            });

            Test("single point, pieces long enough for their joints" + side, () =>
            {
                // The game cuts a road back at a joint until it is clear of the others. A ramp whose two joints take nearly all of it gets folded, which it refuses. In the test run of 25 December it took single points with 0.98 to 1.01.
                foreach (string road in new[] { "Medium Road", "Large Road", "XL Road Divided" }) foreach (bool there in new[] { false, true }) foreach (int angle in new[] { 70, 75, 80, 85, 90, 95, 100, 105, 110 })
                {
                    var city = new FakeCity { left = left }; string id = there ? city.Highway(new V(-1200, 0), new V(1200, 0))[0][12].ToString() : null;
                    var r = Ask(city, $"{{'junction':'road_crosses',{(there ? $"'highway':'{id}'" : "'at':[0,0],'heading_deg':90")},'second_heading_deg':{(90 + angle) % 360},'type':'Single point (SPUI)','crossing_road':'{road}'}}"); string what = $"{road}, there {there}, {angle}"; Check((bool)r["ok"], what + ": " + Said(r)); if (!(bool)r["ok"]) continue;
                    var bits = r["plans"][0]["roads"].Select(x => { var c = Curve(x); return (name: (string)x["name"], bit: new Bit { from = (int)x["from"], to = (int)x["to"], width = city.Type((string)x["prefab"]).width, length = c.Length, a = c.a, b = c.b, c = c.c, d = c.d }); }).ToList();
                    var at = new Dictionary<int, List<Bit>>(); foreach (var b in bits) foreach (int n in new[] { b.bit.from, b.bit.to }) { if (!at.ContainsKey(n)) at[n] = new List<Bit>(); at[n].Add(b.bit); }
                    foreach (var b in bits.Where(b => b.name.StartsWith("o"))) { double taken = Corners.Taken(b.bit, at); Check(taken < 0.96, $"{what}: the joints take {taken * 100:0} % of the {b.bit.length:0} m of {b.name}"); }
                }
            });

            Test("existing highways" + side, () =>
            {
                var city = new FakeCity { left = left }; var h = city.Highway(new V(2000, -1200), new V(2000, 1300), 30); string id = h[0][12].ToString();
                foreach (var x in new[] { ("road_crosses", "Diamond"), ("road_crosses", "Partial cloverleaf A"), ("highway_ends", "Trumpet"), ("highway_crosses", "Turbine") })
                {
                    var r = Ask(city, $"{{'junction':'{x.Item1}','highway':'{id}','t':0.5,'second_heading_deg':90,'type':'{x.Item2}'}}"); Whole(city, r, x.Item2);
                    foreach (var p in r["plans"])
                    {
                        Check(Joins(p).Count == 4, $"{x.Item2}: {Joins(p).Count} joined nodes"); var gone = p["remove"].Select(e => (string)e).ToList(); Check(gone.Contains(id) && gone.Count > 4, x.Item2 + ": what it replaces");
                        foreach (var way in h) { var at = way.Select((e, i) => gone.Contains(e.ToString()) ? i : -1).Where(i => i >= 0).ToList(); Check(at.Count > 0 && at.Last() - at[0] == at.Count - 1, x.Item2 + ": a hole in what it replaces"); if (at.Count == 0) continue; string a = city.Segment(way[at[0]]).start.ToString(), b = city.Segment(way[at.Last()]).end.ToString(); Check(Joins(p).Contains(a) && Joins(p).Contains(b), x.Item2 + ": joins other nodes than those where it ends"); }
                    }
                }
                var v = city.Highway(new V(1000, 100), new V(3000, 100)); var both = Ask(city, $"{{'junction':'highway_crosses','highway':'{id}','second_highway':'{v[1][3]}','type':'Cloverleaf'}}"); Whole(city, both, "two that are there"); foreach (var p in both["plans"]) Check(Joins(p).Count == 8, "two that are there: " + Joins(p).Count);
                both = Ask(city, $"{{'junction':'highway_crosses','at':[2020,60],'heading_deg':0,'second_highway':'{v[1][3]}','type':'Cloverleaf','keep_roads':false}}"); Whole(city, both, "a new one over one that is there"); foreach (var p in both["plans"]) Check(Joins(p).Count == 4, "a new one over one that is there: " + Joins(p).Count);
                both = Ask(city, $"{{'junction':'highway_crosses','at':[2020,900],'heading_deg':0,'second_highway':'{v[1][3]}'}}"); Check(Problems(both).StartsWith("place"), "far from the second one: " + both);
            });

            // Roads that follow each other in the city can overlap there: the end of one lies behind the beginning of the next. The new highway still runs forward all along.
            Test("existing highways whose roads overlap" + side, () =>
            {
                foreach (string type in new[] { "Highway Oneway - 2 lanes", "Highway Oneway - 3 lanes" }) foreach (double over in new[] { 6.0, 15, 30 })
                {
                    var city = new FakeCity { left = left }; var h = city.Highway(new V(-1600, 0), new V(1600, 0), 24, 100, type); foreach (int i in new[] { 9, 21 }) { var s = city.Segment(h[0][i]); var c = s.curve; Func<P, double, P> by = (p, m) => new P(p.Flat + new V(m, Math.Sign(m)), p.y); s.curve = new Curved(by(c.a, -over), by(c.b, -over / 3), by(c.c, over / 3), by(c.d, over)); }
                    foreach (string name in new[] { "Cloverleaf", "Turbine" })
                    {
                        string what = $"{name}, {type}, {over:0} m over each other, left {left}"; var r = Ask(city, $"{{'junction':'highway_crosses','highway':'{h[0][16]}','second_heading_deg':0,'type':'{name}'}}"); Whole(city, r, what);
                        foreach (var p in r["plans"]) foreach (var x in p["roads"].Where(x => ((string)x["name"])[0] == 'A')) { var c = Curve(x); V way = V.Along(((string)x["name"])[1] == '+' ? 0 : Math.PI); Check(Enumerable.Range(0, 21).All(i => c.Along(i / 20.0).Dot(way) > 0.9), $"{what}: {x["name"]} turns back at {c.At(0.5).x:0}"); }
                    }
                }
            });

            Test("legs for other mods" + side, () =>
        {
            // Other mods build on from the open ends. A question that says nothing about them gets them on the ground, as in 0.1.0, and an end that is not on the ground only when it asks for that.
            Check((double)JObject.Parse(Api.Describe(null))["settings"].First(g => (string)g["name"] == "leg_to_ground")["usual"] == 1, "what other mods are told");
            foreach (var x in new[] { ("road_crosses", "Diamond"), ("road_crosses", "Dogbone"), ("road_crosses", "Single point (SPUI)"), ("highway_crosses", "Stack"), ("highway_ends", "Semi-directional T") })
            {
                var city = new FakeCity { left = left }; Func<string, double> above = settings =>
                {
                    var r = Ask(city, $"{{'junction':'{x.Item1}','at':[0,0],'heading_deg':90,'second_heading_deg':0,'type':'={x.Item2}'{settings}}}"); Whole(city, r, x.Item2 + settings); if (!(bool)r["ok"]) { Check(false, x.Item2 + settings + ": " + Said(r)); return 0; }
                    var ends = r["plans"][0]["ends"]; Check(ends.Any(), x.Item2 + settings + ": no open ends"); return ends.Max(e => Math.Abs((double)e["at"][1] - 500));
                };
                double none = above(""), empty = above(",'settings':{'leg_length':30}"), high = above(",'settings':{'leg_to_ground':0}");
                Check(none < 0.5 && empty < 0.5, $"{x.Item2}, left {left}: an end lies {Math.Max(none, empty):0.0} m above the ground"); if (x.Item1 == "road_crosses") Check(high > 3, $"{x.Item2}, left {left}: asked for, an end on the bridge lies only {high:0.0} m up");
            }
        });

            Test("ends at the ramps" + side, () =>
        {
            // Owner, 29 December 2026: the interchange always ends where the ramps connect to the highway. On hills too, and also when a plan with longer ends was shown before.
            foreach (double rough in new[] { 0.0, 12 }) foreach (var x in new[] { ("highway_crosses", "Stack"), ("highway_crosses", "Turbine"), ("highway_crosses", "Cloverstack"), ("highway_crosses", "Cloverleaf"), ("highway_ends", "Trumpet"), ("highway_ends", "Semi-directional T"), ("road_crosses", "Single point (SPUI)"), ("road_crosses", "Diamond") })
            {
                var city = new FakeCity { left = left, ground = v => 500 + rough * Math.Sin(v.x / 260 + 0.4) + rough * Math.Cos(v.z / 240) }; string what = $"{x.Item2}, left {left}, hills {rough:0} m"; JObject q = JObject.Parse($"{{'junction':'{x.Item1}','at':[0,0],'heading_deg':90,'second_heading_deg':0,'type':'={x.Item2}','settings':{{'leg_to_ground':0}}}}");
                Func<JToken, double> past = p => ((JObject)p["road_ends"]).Properties().Max(e => { var v = e.Value.Select(n => (double)n).ToArray(); return Math.Max(v[2] - v[0], v[1] - v[3]); }); var r = Ask(city, q.ToString()); if (!(bool)r["ok"]) { Check(rough > 0, what + ": " + Said(r)); continue; }
                Whole(city, r, what); Check(past(r["plans"][0]) < 5, $"{what}: goes on for {past(r["plans"][0]):0} m after what needs it"); Check(r["plans"][0]["ends"].All(e => (double)e["length_m"] == 30), what + ": a stub longer than usual");
                var shown = (JObject)r["plans"][0]["road_ends"].DeepClone(); foreach (var e in shown.Properties()) { e.Value[0] = (double)e.Value[0] - 300; e.Value[1] = (double)e.Value[1] + 300; } q["road_ends"] = shown; r = Ask(city, q.ToString()); Check((bool)r["ok"] && past(r["plans"][0]) < 5, what + ": it stays as long as the plan that was shown");
                // Shorter ends are no reason to stand higher: a Cloverstack once came out 5 m higher with them. The numbers are the highest roads with the level ends that 0.2.0 had, measured at 624d73224 before those went, in metres above 500 on level land and on hills.
                var known = new Dictionary<string, double[]> { ["Stack"] = new[] { 38.0, 46.6 }, ["Turbine"] = new[] { 25.6, 44.6 }, ["Cloverstack"] = new[] { 32.3, 48.9 }, ["Cloverleaf"] = new[] { 11.4, 28.2 }, ["Trumpet"] = new[] { 11.4, 28.0 }, ["Semi-directional T"] = new[] { 22.5, 38.8 }, ["Single point (SPUI)"] = new[] { 11.0, 28.0 }, ["Diamond"] = new[] { 11.5, 26.4 } };
                q.Remove("road_ends"); double high = Ask(city, q.ToString())["plans"][0]["roads"].SelectMany(w => w["curve"]).Max(c => (double)c[1]) - 500, most = known[x.Item2][rough > 0 ? 1 : 0]; Check(high < most + 0.6, $"{what}: its highest road is {high:0.0} m up, and {most:0.0} m with level ends");
            }
        });

            Test("short legs" + side, () =>
        {
            // Where new highways may end on a bridge, one that is there is still joined at its own nodes, at its height, and with traffic on the left too.
            foreach (bool there in new[] { false, true }) foreach (var x in new[] { ("highway_crosses", "Turbine"), ("highway_crosses", "Cloverstack"), ("highway_ends", "Semi-directional T") })
            {
                var city = new FakeCity { left = left }; string id = there ? city.Highway(new V(-2500, 0), new V(2500, 0))[0][25].ToString() : null; var size = new double[2];
                foreach (int down in new[] { 1, 0 })
                {
                    var r = Ask(city, $"{{'junction':'{x.Item1}',{(there ? $"'highway':'{id}'" : "'at':[0,0],'heading_deg':90")},'second_heading_deg':0,'type':'={x.Item2}','settings':{{'leg_to_ground':{down}}}}}"); string what = $"{x.Item2}, left {left}, there {there}, to the ground {down}";
                    Whole(city, r, what); if (!(bool)r["ok"]) { Check(false, what + ": " + Said(r)); continue; }
                    size[down] = r["plans"][0]["nodes"].Max(n => Math.Abs((double)n["at"][2]));
                }
                Check(size[0] < size[1] - 100, $"{x.Item2}, left {left}, there {there}: the new highway reaches {size[0]:0} m, and {size[1]:0} m on the ground");
            }
        });

        Test("angles" + side, () =>
            {
                // The refusal names directions: what lies in them has to be taken, and what lies beside them not. The Full Y is the type whose range is not even.
                foreach (int heading in new[] { 0, 215 }) foreach (var x in new[] { ("highway_ends", "Full Y"), ("road_crosses", "SPUI") }) for (int off = 5; off < 360; off += 10)
                {
                    int second = (heading + off) % 360; var r = Ask(new FakeCity { left = left }, $"{{'junction':'{x.Item1}','at':[0,0],'heading_deg':{heading},'second_heading_deg':{second},'type':'{x.Item2}','settings':{{'tries':1}}}}"); string why = string.Join("", r["refused"].Select(f => f["text"])); bool no = why.Contains("compass");
                    Check(!why.Contains("takes angles"), "the solver's own angle: " + why); double at = off % 180, least = x.Item2 == "SPUI" ? 70 : left ? 70 : 75, most = x.Item2 == "SPUI" ? 110 : left ? 105 : 110; Check(no == (at < least || at > most), $"{x.Item2}, {heading} and {second}: {(no ? why : "taken")}");
                    if (no) { var n = System.Text.RegularExpressions.Regex.Matches(why, @"\d+").Select(m => int.Parse(m.Value)).ToArray(); Check(n.Length == 5 && n[0] == (heading + least) % 360 && n[1] == (heading + most) % 360 && n[2] == (heading + least + 180) % 360 && n[3] == (heading + most + 180) % 360 && n[4] == second, "directions: " + why); }
                }
            });

            Test("legs" + side, () =>
            {
                var city = new FakeCity { left = left }; var north = city.Highway(new V(0, 1000), new V(0, 2200), 40); var east = city.Highway(new V(950, 60), new V(2000, 60), 24, 100, "Highway Oneway - 2 lanes"); var south = city.Highway(new V(30, -2600), new V(30, -1600), 24);
                var r = Ask(city, $"{{'junction':'highway_crosses','at':[0,0],'type':'Cloverleaf','legs':[{{'highway':'{north[1][3]}'}},{{'highway':'{east[0][5]}'}},{{'highway':'{south[0][0]}'}},{{'heading_deg':270,'gap':50}}]}}"); Whole(city, r, "legs");
                foreach (var p in r["plans"]) { var j = Joins(p); foreach (var e in new[] { city.Segment(north[0][0]).start, city.Segment(north[1].Last()).end, city.Segment(east[0][0]).start, city.Segment(east[1].Last()).end }) Check(j.Contains(e.ToString()), "an end is not joined"); Check(j.Count == 4 && !p["remove"].Any(), "joins too much"); Check(p["roads"].Any(x => (string)x["prefab"] == "Highway Oneway - 2 lanes") && p["roads"].Any(x => (string)x["prefab"] == "Highway Oneway - 3 lanes"), "road types of the legs"); }
                r = Ask(city, $"{{'junction':'highway_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'legs':[{{'highway':'{north[1][3]}'}},{{'highway':'77:7'}},{{'highway':'x'}},{{'heading_deg':180,'gap':5}},{{'heading_deg':90,'gap':12,'x':1}}]}}"); string all = Problems(r); foreach (string w in new[] { "77:7", "legs[2]", "legs[4]" }) Check(all.Contains(w), $"{w} is not named\n{all}");
                r = Ask(city, "{'junction':'highway_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'legs':[{'heading_deg':180,'gap':5},{'heading_deg':90,'gap':12}]}"); Check(((JArray)r["problems"]).Count == 2, "both gaps: " + Problems(r));
                r = Ask(city, $"{{'junction':'highway_crosses','at':[0,0],'legs':[{{'highway':'{north[1][3]}'}}]}}"); Check(Problems(r).Contains("second_heading_deg"), "the direction that no leg gives: " + r);
            });

            Test("roads that pass through" + side, () =>
            {
                var city = new FakeCity { left = left }; city.Road("Train Track", new P(new V(-900, 350), 500), new P(new V(0, 350), 500), new P(new V(900, 350), 500));
                foreach (bool planned in new[] { false, true })
                {
                    string plan = planned ? ",'keep_roads':false,'planned':[{'curve':[[-900,500,350],[-300,500,350],[300,500,350],[900,500,350]],'width':8}]" : ""; var r = Ask(city, $"{{'junction':'highway_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'type':'Turbine'{plan}}}"); Whole(city, r, planned ? "planned" : "a railway"); int over = 0;
                    foreach (var p in r["plans"]) foreach (var x in p["roads"]) { var c = x["curve"].Select(y => new P(Flat(y), (double)y[1])).ToArray(); var b = new Curved(c[0], c[1], c[2], c[3]); for (int i = 0; i <= 50; i++) { var at = b.At(i / 50.0); if (Math.Abs(at.z - 350) < 6) { over++; Check(Math.Abs(at.y - 500) > 10.5, $"{(planned ? "planned" : "a railway")}: {x["name"]} passes at {at.y - 500:0.0} m"); } } }
                    Check(over > 0, "nothing passes over it, so this shows nothing");
                }
            });

            Test("two interchanges on one new highway" + side, () =>
            {
                // As build_network asks: the first one is planned, and the second one must not mind it where its own highway is cut away.
                var city = new FakeCity { left = left }; var first = Ask(city, "{'junction':'road_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'type':'Diamond'}"); Whole(city, first, "the first"); if (!(bool)first["ok"]) return;
                var there = first["plans"][0]["roads"].Select(x => (curve: Curve(x), width: city.Type((string)x["prefab"]).width)).ToList(); string planned = new JArray(first["plans"][0]["roads"].Select(x => new JObject { ["curve"] = x["curve"], ["width"] = city.Type((string)x["prefab"]).width })).ToString();
                foreach (var x in new[] { (900, "road_crosses", 0, "Diamond"), (1100, "road_crosses", 0, null), (1100, "highway_ends", 90, "Trumpet"), (1500, "highway_ends", 90, null) })
                {
                    string what = $"{x.Item4 ?? "any"} {x.Item1} m on"; var r = Ask(city, $"{{'junction':'{x.Item2}','at':[0,{x.Item1}],'heading_deg':{x.Item3},'second_heading_deg':{x.Item3 + 90},{(x.Item4 == null ? "" : $"'type':'{x.Item4}',")}'planned':{planned}}}"); Whole(city, r, what);
                    foreach (var p in r["plans"]) foreach (var y in p["roads"])
                    {
                        var c = Curve(y); double width = city.Type((string)y["prefab"]).width, least = 1e9;
                        for (int i = 0; i <= 20; i++) { var at = c.At(i / 20.0); foreach (var o in there) for (int k = 0; k <= 20; k++) { var q = o.curve.At(k / 20.0); if ((q.Flat - at.Flat).Length < (width + o.width) / 2 - 1) least = Math.Min(least, Math.Abs(q.y - at.y)); } }
                        Check(least > 10, $"{what}: {p["type"]}, {y["name"]} is {least:0.0} m from a road of the first");
                    }
                }
                // Side by side they do share the highway, and that is told.
                var near = Ask(city, $"{{'junction':'road_crosses','at':[0,400],'heading_deg':0,'second_heading_deg':90,'type':'Diamond','planned':{planned}}}"); Check(!(bool)near["ok"], "400 m on there is no room");
            });
        }

        foreach (bool left in new[] { false, true }) foreach (string kind in new[] { "Highway Twoway - 2 lanes", "Highway Twoway - 3 lanes", "Highway Twoway - 4 lanes" })
        {
            string side = $", {kind.Substring(17)}{(left ? ", traffic on the left" : "")}";
            Test("lanes of two-way highways" + side, () =>
            {
                var city = new FakeCity { left = left }; var s = city.Segment(Two(city, kind, new V(0, 0), new V(0, 100), false)[0]); int n = s.type.lanes, most = n - n / 2; double keep = left ? -1 : 1;
                Check(s.Both && s.back == n / 2 && s.ahead == most && s.aheadAt * keep > 0 && s.backAt * keep < 0, "lanes in both directions"); Check(Math.Abs(Math.Abs(s.aheadAt) - (n == 3 ? 2 : n)) < 0.01 && Math.Abs(Math.Abs(s.backAt) - (n == 3 ? 4 : n)) < 0.01, $"places {s.aheadAt} and {s.backAt}");
            });
            foreach (var recipe in RampSolver.Solver.Recipes.Where(x => !x.drawn && x.joins == "road")) Test("legs into normal roads, " + recipe.name + side, () =>
            {
                foreach (var x in new[] { (650, 0, "Medium Road", 0), (650, 120, "Small Road", 0), (700, -90, "Large Road", 9) })
                {
                    // One ends straight ahead, aside or on a hill, and on the other side of the highway one that is drawn the other way.
                    var city = new FakeCity { left = left, ground = v => 500 + x.Item4 * Math.Sin(v.x / 220) }; Func<double, double, P> at = (a, b) => new P(new V(a, b), city.Ground(new V(a, b))); string what = $"{recipe.name}, {x}";
                    var east = city.Road(x.Item3, at(x.Item1, x.Item2), at(x.Item1 + 100, x.Item2), at(x.Item1 + 200, x.Item2 + 20)); var west = city.Road(x.Item3, at(-900, 0), at(-800, 0), at(-700, 0));
                    var r = Ask(city, $"{{'junction':'road_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'type':'={recipe.name}','diagnostics':true,'legs':[{{'road':'{east[0]}'}},{{'road':'{west[1]}'}}]}}"); Whole(city, r, what, recipe.name != "Half diamond");
                    string text = (string)r["case"]; Check(text == null || Case.Write(Case.Read(text, out string type), type, 40, 1400) == text && text.Contains("roadend "), what + ": the case loses something");
                    foreach (var p in r["plans"])
                    {
                        Check(Joins(p).Count == 2 && Joins(p).Contains(city.Segment(east[0]).start.ToString()) && Joins(p).Contains(city.Segment(west[1]).end.ToString()) && !p["remove"].Any(), what + ": joins " + string.Join(", ", Joins(p)));
                        Check(((JArray)p["joined_ends"]).Count == 2 && ((JArray)p["ends"]).Count == 2 && p["joined_ends"].All(e => ((string)e["setting"]).StartsWith("leg_length@", StringComparison.Ordinal) && !((string)e["setting"]).Contains("@A")), what + ": ends " + p["ends"] + p["joined_ends"]);
                        // It comes in straight, without a bend at the node.
                        foreach (var id in new[] { east[0], west[1] }) { var s = city.Segment(id); bool start = id.Equals(east[0]); string node = (start ? s.start : s.end).ToString(); int n = ((JArray)p["nodes"]).ToList().FindIndex(q => (string)q["joins"] == node); var on = p["roads"].Single(q => (int)q["from"] == n || (int)q["to"] == n); var c = Curve(on); V mine = (int)on["from"] == n ? c.Along(0) : c.Along(1) * -1, theirs = s.curve.Along(start ? 0 : 1) * (start ? 1 : -1); Check(mine.Dot(theirs) < -0.99, $"{what}: a kink of {Math.Acos(Math.Max(-1, -mine.Dot(theirs))) * 180 / Math.PI:0} degrees"); }
                    }
                }
                // On a highway that is there, and what is refused.
                var there = new FakeCity { left = left }; var h = there.Highway(new V(0, -1500), new V(0, 1500)); var road = there.Road("Medium Road", new P(new V(600, 0), 500), new P(new V(700, 0), 500)); string ask = $"'junction':'road_crosses','highway':'{h[0][15]}','second_heading_deg':90,'type':'={recipe.name}'";
                var on2 = Ask(there, $"{{{ask},'legs':[{{'road':'{road[0]}'}}]}}"); Whole(there, on2, recipe.name + " on a highway", recipe.name != "Half diamond"); foreach (var p in on2["plans"]) Check(Joins(p).Contains(there.Segment(road[0]).start.ToString()), "the road is not joined");
                Check(Problems(Ask(there, $"{{{ask},'legs':[{{'road':'{h[0][3]}'}}]}}")).Contains("no normal two-way road"), "a highway as a road"); Check(Problems(Ask(there, $"{{'junction':'highway_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'legs':[{{'road':'{road[0]}'}}]}}")).Contains("only for road_crosses"), "a road between highways");
            });
            foreach (var x in new[] { (2, 3), (3, 2), (4, 3), (3, 5) }) Test($"legs with other lanes, {x.Item1} into {x.Item2}{side}", () =>
            {
                // The inner lanes run straight on: the middle of the new road lies half a lane further out for each lane that it has more.
                var city = new FakeCity { left = left }; var n = city.Highway(new V(0, 1000), new V(0, 1900), 24, 100, $"Highway Oneway - {x.Item2} lanes"); var r = Ask(city, $"{{'junction':'highway_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'type':'=Cloverleaf','prefab':'Highway Oneway - {x.Item1} lanes','legs':[{{'highway':'{n[0][0]}'}}]}}"); Whole(city, r, "other lanes");
                foreach (var p in r["plans"]) { Check(Joins(p).Count == 2, "not joined"); var nodes = (JArray)p["nodes"]; foreach (var q in p["roads"]) foreach (string end in new[] { "from", "to" }) if (nodes[(int)q[end]]["joins"] != null) { var c = Curve(q); V at = c.At(end == "from" ? 0 : 1).Flat, node = Flat(nodes[(int)q[end]]["at"]); double off = (Math.Abs(at.x) - Math.Abs(node.x)); Check(Math.Abs(off - (x.Item1 - x.Item2) * 2) < 0.1, $"{off:0.0} m beside the node"); } }
            });
            Test("legs into two-way highways" + side, () =>
            {
                foreach (int lanes in new[] { 2, 3, 4 }) foreach (var x in new[] { ("highway_crosses", "Cloverleaf"), ("highway_ends", "Trumpet"), ("road_crosses", "Diamond"), ("highway_crosses", "Turbine") })
                {
                    // One drawn towards the interchange and one away from it, one of them slanted.
                    var city = new FakeCity { left = left }; var h = Two(city, kind, new V(0, 1050), new V(40, 1900), false); var e = Two(city, kind, new V(1900, 30), new V(950, 0), false); var s = Two(city, kind, new V(0, -1900), new V(0, -1000), false); string what = $"{x.Item2}, {lanes} lanes";
                    var r = Ask(city, $"{{'junction':'{x.Item1}','at':[0,0],'heading_deg':0,'second_heading_deg':90,'type':'={x.Item2}','prefab':'Highway Oneway - {lanes} lanes','legs':[{{'highway':'{h[2]}'}},{{'highway':'{s[0]}'}}{(x.Item1 == "road_crosses" ? "" : $",{{'highway':'{e[1]}'}}")}]}}"); Whole(city, r, what);
                    foreach (var p in r["plans"]) { Check(Joins(p).Count == (x.Item1 == "road_crosses" ? 2 : 3) && Joins(p).Contains(city.Segment(h[0]).start.ToString()) && !p["remove"].Any(), what + ": joins " + string.Join(", ", Joins(p))); if (x.Item1 != "highway_crosses") Steps(p, lanes, what); }
                }
            });
            Test("two-way highways on hills" + side, () =>
            {
                foreach (int k in new[] { 0, 1, 2 }) foreach (var x in new[] { ("road_crosses", "Diamond"), ("highway_ends", "Trumpet"), ("highway_crosses", "Turbine") })
                {
                    var city = new FakeCity { left = left, ground = v => 500 + 12 * Math.Sin(v.z / 260 + k) + 6 * Math.Sin(v.x / 200 + k) }; string what = $"{x.Item2}, hill {k}";
                    var h = Two(city, kind, new V(0, -1300), new V(0, 1300), false); var r = Ask(city, $"{{'junction':'{x.Item1}','highway':'{h[13]}','second_heading_deg':90,'type':'={x.Item2}','diagnostics':true}}"); Whole(city, r, what); foreach (var p in r["plans"]) { Taken(city, h, p, h[13].ToString(), 2, what); Apart(city, p, what); }
                    var c = new FakeCity { left = left, ground = city.ground }; var n = Two(c, kind, new V(0, 1100), new V(0, 1900), false); r = Ask(c, $"{{'junction':'{x.Item1}','at':[0,0],'heading_deg':0,'second_heading_deg':90,'type':'={x.Item2}','legs':[{{'highway':'{n[0]}'}}],'diagnostics':true}}"); Whole(c, r, what + ", a leg"); foreach (var p in r["plans"]) { Check(Joins(p).Count == 1, what + ": a leg"); Apart(c, p, what + ", a leg"); }
string text = (string)r["case"]; Check(text == null || Case.Write(Case.Read(text, out string type), type, 40, 1400) == text && text.Contains(" one "), what + ": the case loses something");
                }
            });
            Test("two-way highways that run through" + side, () =>
            {
                bool even = !kind.Contains("3 lanes"); // drawn the other way, a road has its lanes the other way too, and then the highway is not the same
                foreach (bool turned in even ? new[] { false, true } : new[] { false }) foreach (var x in new[] { ("road_crosses", "Diamond"), ("road_crosses", "SPUI"), ("highway_ends", "Trumpet"), ("highway_crosses", "Turbine"), ("highway_crosses", "Cloverleaf") })
                {
                    var city = new FakeCity { left = left }; var h = Two(city, kind, new V(2000, -1300), new V(2060, 1300), turned); string id = h[13].ToString(), what = x.Item2 + (turned ? ", its roads drawn both ways" : "");
                    var r = Ask(city, $"{{'junction':'{x.Item1}','highway':'{id}','second_heading_deg':90,'type':'{x.Item2}'}}"); Whole(city, r, what); foreach (var p in r["plans"]) { Taken(city, h, p, id, 2, what); bool kept = One(p, kind, what); int n = city.Type(kind).lanes; if (!kept) Kept(city, p, n / 2, (n + 1) / 2, what); if (x.Item2 != "Turbine") Check(kept, what + ": two roads in place of one"); }
                    // Another two-way road only where it is asked for.
                    string other = kind == "Highway Twoway - 4 lanes" ? "Highway Twoway - 2 lanes" : "Highway Twoway - 4 lanes"; r = Ask(city, $"{{'junction':'{x.Item1}','highway':'{id}','second_heading_deg':90,'type':'{x.Item2}','prefab':'{other}'}}"); Whole(city, r, $"{what}, now {other}"); foreach (var p in r["plans"]) { Taken(city, h, p, id, 2, $"{what}, now {other}"); if (x.Item2 != "Turbine") Check(One(p, other, $"{what}, now {other}"), $"{what}: not {other}"); }
                    r = Ask(city, $"{{'junction':'{x.Item1}','highway':'{id}','second_heading_deg':90,'type':'{x.Item2}','prefab':'Highway Oneway - 3 lanes'}}"); Whole(city, r, what + ", 3 lanes"); foreach (var p in r["plans"]) { Taken(city, h, p, id, 3, what + ", 3 lanes"); Check(p["roads"].Any(y => (string)y["prefab"] == "Highway Oneway - 3 lanes"), what + ": the lanes that were asked for"); }
                }
                // Two of them, one of them with a pair of one-way roads, and one that is too short.
                var c = new FakeCity { left = left }; var a = Two(c, kind, new V(0, -1300), new V(0, 1300), false); var b = Two(c, kind, new V(-1300, 200), new V(1300, 200), even); var q = Ask(c, $"{{'junction':'highway_crosses','highway':'{a[13]}','second_highway':'{b[10]}','type':'Cloverleaf'}}"); Whole(c, q, "two of them"); foreach (var p in q["plans"]) Check(Joins(p).Count == 4, "two of them: " + Joins(p).Count);
                c = new FakeCity { left = left }; a = Two(c, kind, new V(0, -1300), new V(0, 1300), false); var one = c.Highway(new V(-1300, 200), new V(1300, 200)); q = Ask(c, $"{{'junction':'highway_crosses','highway':'{one[0][10]}','second_highway':'{a[13]}','type':'Cloverleaf'}}"); Whole(c, q, "with a pair"); foreach (var p in q["plans"]) Check(Joins(p).Count == 6, "with a pair: " + Joins(p).Count);
                c = new FakeCity { left = left }; a = Two(c, kind, new V(0, -200), new V(0, 200), false); q = Ask(c, $"{{'junction':'road_crosses','highway':'{a[1]}','second_heading_deg':90,'type':'Diamond'}}"); Check(!(bool)q["ok"] && (string)q["refused"][0]["code"] == "too_short", "a short one: " + Said(q));
            });
        }

        foreach (bool left in new[] { false, true }) foreach (string kind in new[] { "Medium Road", "Large Road", "XL Road Divided", "Highway Twoway - 2 lanes", "Highway Twoway - 4 lanes" })
        {
            string side = $", {kind}{(left ? ", traffic on the left" : "")}"; bool avenue = !kind.StartsWith("Highway"); int each = new FakeCity().Type(kind).lanes / 2, wide = Math.Max(2, each);
            Test("a new two-way road runs through" + side, () =>
            {
                foreach (string type in new[] { "SPUI", "Diamond", "Double roundabout" }) foreach (string cross in new[] { "Medium Road", "Large Road" }) foreach (int hill in new[] { 0, 1, 2 })
                {
                    string what = $"{type} under {cross}, hill {hill}"; var city = new FakeCity { left = left, ground = v => hill == 0 ? 500 : 500 + 10 * Math.Sin(v.z / 260 + hill) + 6 * Math.Sin(v.x / 200 + hill) };
                    var r = Ask(city, $"{{'junction':'road_crosses','at':[300,-200],'heading_deg':20,'second_heading_deg':105,'type':'{type}','prefab':'{kind}','crossing_road':'{cross}','diagnostics':true}}"); Whole(city, r, what); foreach (var p in r["plans"]) if (!One(p, kind, what)) { Closed(city, p, kind, what); Steps(p, wide, what); }
                    string text = (string)r["case"]; Check(text == null || Case.Write(Case.Read(text, out string t), t, 40, 1400) == text, what + ": the case loses something");
                }
                // One leg runs into a road that is there, the other one closes by itself.
                var c = new FakeCity { left = left }; var n = Two(c, kind, new V(0, 900), new V(0, 1700), false); var q = Ask(c, $"{{'junction':'road_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'type':'SPUI','prefab':'{kind}','legs':[{{'highway':'{n[0]}'}}]}}"); Whole(c, q, "a leg"); foreach (var p in q["plans"]) { Check(Joins(p).Count == 1, "a leg: joined nodes"); Check(One(p, kind, "a leg") || p["roads"].Count(x => ((string)x["name"]).StartsWith("stub")) == 1, "a leg: the other end"); }
                // Something that stands where it closes is noticed.
                c = new FakeCity { left = left }; c.Road("Train Track", new P(new V(-900, 480), 500), new P(new V(0, 480), 500), new P(new V(900, 480), 500)); q = Ask(c, $"{{'junction':'road_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'type':'SPUI','prefab':'{kind}'}}");
                foreach (var p in q["plans"]) foreach (var x in p["roads"]) { var b = Curve(x); for (int i = 0; i <= 50; i++) { var at = b.At(i / 50.0); if (Math.Abs(at.z - 480) < 6) Check(Math.Abs(at.y - 500) > 10.5, $"{x["name"]} passes a railway at {at.y - 500:0.0} m"); } }
            });
            if (avenue) Test("an avenue that is there runs through" + side, () =>
            {
                foreach (bool turned in new[] { false, true }) foreach (string type in new[] { "SPUI", "Diamond" }) foreach (int hill in new[] { 0, 1 })
                {
                    string what = $"{type}, hill {hill}" + (turned ? ", its roads drawn both ways" : ""); var city = new FakeCity { left = left, ground = v => hill == 0 ? 500 : 500 + 12 * Math.Sin(v.z / 260 + 1) }; var h = Two(city, kind, new V(2000, -1300), new V(2060, 1300), turned); string id = h[13].ToString();
                    var r = Ask(city, $"{{'junction':'road_crosses','highway':'{id}','second_heading_deg':90,'type':'{type}','crossing_road':'Medium Road'}}"); Whole(city, r, what); foreach (var p in r["plans"]) { Taken(city, h, p, id, wide, what); if (!One(p, kind, what)) Apart(city, p, what); }
                }
                var c = new FakeCity { left = left }; var a = Two(c, kind, new V(0, -1300), new V(0, 1300), false); foreach (string x in new[] { "highway_crosses", "highway_ends" }) Check(Problems(Ask(c, $"{{'junction':'{x}','highway':'{a[13]}','second_heading_deg':90}}")).Contains("not a highway"), "an avenue for " + x);
            });
        }

        foreach (bool left in new[] { false, true }) foreach (int n in new[] { 2, 4 }) Test($"new two-way highways, {n} lanes{(left ? ", traffic on the left" : "")}", () =>
        {
            // The second one is like the first, or as it is asked for.
            foreach (var x in new[] { ("highway_crosses", "Cloverleaf"), ("highway_ends", "Trumpet") }) foreach (string second in new[] { null, "Highway Oneway - 2 lanes", $"Highway Twoway - {6 - n} lanes" })
            {
                var city = new FakeCity { left = left }; string kind = $"Highway Twoway - {n} lanes", what = $"{x.Item2}, {second}"; var r = Ask(city, $"{{'junction':'{x.Item1}','at':[0,0],'heading_deg':0,'second_heading_deg':90,'type':'={x.Item2}','prefab':'{kind}'{(second == null ? "" : $",'second_prefab':'{second}'")}}}"); Whole(city, r, what);
                foreach (var p in r["plans"]) { var all = p["roads"].Select(y => (string)y["prefab"]).ToList(); Check(all.Contains(kind) && (second == null || all.Contains(second)), what + ": " + string.Join(", ", all.Distinct())); }
            }
        });

        Test("two-way roads that do not suit", () =>
        {
            var city = new FakeCity(); var small = Two(city, "Small Road", new V(0, -1300), new V(0, 1300), false);
            Check(Problems(Ask(city, $"{{'junction':'road_crosses','highway':'{small[13]}','second_heading_deg':90,'type':'SPUI'}}")).Contains("at least two lanes"), "a street"); foreach (string bad in new[] { "Small Road", "Highway Twoway - 3 lanes" }) Check(Problems(Ask(city, $"{{'junction':'road_crosses','at':[3000,0],'heading_deg':0,'second_heading_deg':90,'type':'SPUI','prefab':'{bad}'}}")).Contains("prefab"), "a new " + bad);
            foreach (string bad in new[] { "Medium Road", "Highway Twoway - 3 lanes" }) Check(Problems(Ask(city, $"{{'junction':'highway_crosses','at':[3000,0],'heading_deg':0,'second_heading_deg':90,'prefab':'{bad}'}}")).Contains("prefab"), $"a {bad} between highways");
        });

        Test("mirror", () =>
        {
            // On flat land a place with traffic on the left is the mirror image, with turn bans on the other side of the road.
            var ways = new[] { false, true }.Select(left => Ask(new FakeCity { left = left }, $"{{'junction':'road_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':{(left ? 280 : 80)},'type':'SPUI'}}")).ToArray(); Check(ways.All(w => (bool)w["ok"]), "no plan"); if (!ways.All(w => (bool)w["ok"])) return;
            JArray r = (JArray)ways[0]["plans"][0]["roads"], l = (JArray)ways[1]["plans"][0]["roads"]; Check(r.Count == l.Count, "number of roads"); Check(ways[0]["plans"][0]["lights"].Any(), "no lights"); int bans = 0;
            for (int i = 0; i < Math.Min(r.Count, l.Count); i++)
            {
                Check(Math.Abs((double)r[i]["curve"][0][0] + (double)l[i]["curve"][0][0]) < 0.01 && Math.Abs((double)r[i]["curve"][0][2] - (double)l[i]["curve"][0][2]) < 0.01, "places"); int a = (int)r[i]["flags"]["right"], b = (int)l[i]["flags"]["left"]; if (a != 0) bans++;
                Check(b == (a & 4 | (a & 1) << 1 | (a & 2) >> 1), $"bans: {a} and {b}");
            }
            Check(bans > 0, "no turn bans");
        });

        Test("the city changes meanwhile", () =>
        {
            var city = new FakeCity(); var h = city.Highway(new V(0, -1200), new V(0, 1200)); string q = $"{{'junction':'road_crosses','highway':'{h[0][12]}','second_heading_deg':90,'type':'Diamond','settings':{{'tries':2000}},'seconds':3}}";
            var r = Ask(city, q, s => { lock (city) if (city.Segment(h[0][12]) != null) city.Remove(h[0][12]); }); Check(!(bool)r["ok"] && (string)r["refused"][0]["code"] == "place", "a road is gone: " + Said(r));
            r = Ask(city, "{'junction':'road_crosses','at':[3000,0],'heading_deg':0,'second_heading_deg':90,'type':'Diamond','settings':{'tries':2000},'seconds':3}", s => city.number = 2); Check(Problems(r).StartsWith("no_city"), "another city: " + r);
        });

        Test("diagnostics", () =>
        {
            foreach (bool left in new[] { false, true })
            {
                var city = new FakeCity { left = left, ground = v => 500 + 4 * Math.Sin(v.x / 300) }; var r = Ask(city, "{'junction':'highway_crosses','at':[700,-900],'heading_deg':0,'second_heading_deg':80,'type':'Cloverstack','diagnostics':true}"); Whole(city, r, "diagnostics"); if (!(bool)r["ok"]) continue; var p = r["plans"][0];
                Check(p["joints"].Any() && p["posts"].Any(), "no joints or posts"); foreach (string w in new[] { "ramp", "road", "leaves", "at", "angle_deg", "angle_after_30_m_deg", "ramp_slope_pct", "road_slope_pct", "slopes_apart_pct", "heights_apart_m", "ramp_piece_m" }) Check(p["joints"].All(j => j[w] != null), "a joint without " + w); foreach (string w in new[] { "road", "at", "between_nodes", "room_m" }) Check(p["posts"].All(j => j[w] != null), "a post without " + w); foreach (string w in new[] { "joints", "posts" }) foreach (var j in p[w]) { var at = Flat(j["at"]); Check(p["roads"].Any(x => { var c = x["curve"].Select(y => new P(Flat(y), 0)).ToArray(); return new Curved(c[0], c[1], c[2], c[3]).Distance(at, out _) < 14; }), $"{w}: one at {at} is on no road{(left ? ", on the left" : "")}"); }
                var again = Solver.Choose(Case.Read((string)r["case"], out string type), "cross", type)[0].Value.Best; Check(again != null && (int)p["size_m"][0] == (int)Math.Round(again.Size.x) && (int)p["size_m"][1] == (int)Math.Round(again.Size.z), "the case gives another plan");
            }
            var plain = Ask(new FakeCity(), "{'junction':'road_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'type':'Diamond'}"); Check(plain["case"] == null && plain["plans"][0]["joints"] == null, "diagnostics that nobody asked for");
        });

        Test("settings given back", () =>
        {
            var city = new FakeCity(); var r = Ask(city, "{'junction':'highway_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'type':'Turbine'}"); var p = r["plans"][0]; r = Ask(city, new JObject { ["junction"] = "highway_crosses", ["at"] = new JArray(0, 0), ["heading_deg"] = 0, ["second_heading_deg"] = 90, ["type"] = p["type"], ["settings"] = p["settings_used"] }.ToString()); Whole(city, r, "given back");
            if ((bool)r["ok"]) for (int i = 0; i < 2; i++) Check(Math.Abs((int)p["size_m"][i] - (int)r["plans"][0]["size_m"][i]) <= 2, $"{p["size_m"]} became {r["plans"][0]["size_m"]}");
        });

        // "3/40" is every fortieth test from the fourth on, for several processes side by side.
        var share = words.Select(w => System.Text.RegularExpressions.Regex.Match(w, @"^(\d+)/(\d+)$")).FirstOrDefault(m => m.Success); words = words.Where(w => share == null || w != share.Value).ToArray(); int number = 0;
        // "short" leaves out what never found anything (Short.cs), "quiet" is what needs the computer for itself, "list" only says the names.
        bool less = words.Contains("short"), quiet = words.Contains("quiet"), list = words.Contains("list"); words = words.Where(w => w != "short" && w != "quiet" && w != "list").ToArray(); if (less) s_Tests.RemoveAll(t => !Short.Runs(t.Key)); if (quiet) s_Tests.RemoveAll(t => !Short.kQuiet.Contains(t.Key)); if (list) { foreach (var t in s_Tests) Console.WriteLine(t.Key); return 0; }
        foreach (var t in s_Tests.Where(t => words.Length == 0 || words.Any(w => t.Key.Contains(w))).Where(t => share == null || number++ % int.Parse(share.Groups[2].Value) == int.Parse(share.Groups[1].Value)).ToList())
        {
            s_Name = t.Key; int was = s_Failed; var watch = Stopwatch.StartNew(); var warned = new List<string>(); Solving.warn = m => { lock (warned) warned.Add(m); };
            try { t.Value(); } catch (Exception e) { Check(false, e.ToString()); }
            foreach (string w in warned.Where(w => !w.Contains("a caller with a fault")).Distinct().Take(3)) Check(false, "warned: " + w);
            Console.WriteLine($"{(s_Failed == was ? "ok" : "FAILED"),-7}{t.Key}, {watch.Elapsed.TotalSeconds:0.0} s");
        }
        if (s_Least < 1e8) Console.WriteLine($"where two directions meet: bends of {s_Least:0} m and more, heights up to {s_Step:0.00} m apart"); Console.WriteLine($"{s_Checks} checks, {s_Failed} failed"); return s_Failed == 0 ? 0 : 1;
    }
}
