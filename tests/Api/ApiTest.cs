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
            string name = what + ", " + plan["type"]; var nodes = (JArray)plan["nodes"]; var roads = (JArray)plan["roads"]; int n = nodes.Count;
            foreach (string w in new[] { "type", "about", "size_m", "highest_road_m", "tightest_ramp_m", "steeper", "weaves", "settings_used", "nodes", "roads", "remove", "lights" }) Check(plan[w] != null, $"{name}: no \"{w}\"");
            var outs = new List<int>[n]; var ins = new int[n]; var two = new bool[n]; for (int i = 0; i < n; i++) outs[i] = new List<int>();
            foreach (var x in roads)
            {
                int a = (int)x["from"], b = (int)x["to"]; var c = (JArray)x["curve"]; var type = city.Type((string)x["prefab"]);
                Check(c.Count == 4 && a != b, name + ": a road without two ends"); Check((Flat(c[0]) - Flat(nodes[a]["at"])).Length < 14 && (Flat(c[3]) - Flat(nodes[b]["at"])).Length < 14, $"{name}: {x["name"]} ends far from its node");
                outs[a].Add(b); ins[b]++; if (!type.oneway) { outs[b].Add(a); ins[a]++; }
            }
            Check(Enumerable.Range(0, n).All(i => outs[i].Count + ins[i] > 0), name + ": a node without roads");
            // Only the ends of the plan have one road.
            var ends = Enumerable.Range(0, n).Where(i => roads.Count(x => (int)x["from"] == i || (int)x["to"] == i) == 1).ToList(); var first = ends.Where(i => outs[i].Count > 0).ToList(); var last = ends.Where(i => ins[i] > 0).ToList();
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
                int k = nodes.IndexOf(j); var road = roads.Single(x => (int)x["from"] == k || (int)x["to"] == k); var end = road["curve"][(int)road["from"] == k ? 0 : 3]; Check(JToken.DeepEquals(end, p), name + ": a road does not end at the node it joins");
            }
            var gone = plan["remove"].Select(x => { Id.Read((string)x, out var id); return id; }).ToList(); Check(gone.All(e => city.Segment(e) != null) && gone.Distinct().Count() == gone.Count, name + ": removes what is not there");
        }
    }

    private static List<string> Joins(JToken plan) => plan["nodes"].Where(n => n["joins"] != null).Select(n => (string)n["joins"]).ToList();

    private static readonly List<KeyValuePair<string, Action>> s_Tests = new List<KeyValuePair<string, Action>>();
    internal static void Test(string name, Action a) => s_Tests.Add(new KeyValuePair<string, Action>(name, a));

    private static int Main(string[] words)
    {
        ToolTest.Run();
        Test("describe", () =>
        {
            var all = JObject.Parse(Api.Describe(null)); Check(Api.Version == 1, "version"); Check(((JArray)all["types"]).Count == Solver.Recipes.Count(r => !r.drawn), "types"); Check(all["types"].All(t => (string)t["name"] != "Diverging diamond"), "a type that is only drawn");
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
                site.limits.clear = Math.Max(11, site.limits.clear); site.limits.ringWidth = x.Item1 == "road" ? 16 : 12; if (x.Item1 == "road") { var b = Highway.Bent("B", new V(), east).middle; b.name = "road"; b.kind = Kind.Road; site.road = b; site.roadWidth = 24; } else { site.b = Highway.Bent("B", new V(), east + (x.Item1 == "end" ? Math.PI : 0)); site.ends = x.Item1 == "end"; }
                var best = Solver.Choose(site, x.Item1, x.Item3)[0].Value.Best; best.Trim(60); var cut = new Pieces(best, 5); var plan = r["plans"][0]; Check(((JArray)plan["roads"]).Count == cut.bits.Count, x.Item3 + ": number of roads");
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
                Check((bool)r["stopped"], "stop is not told"); Whole(city, r, "stopped"); Check(watch.Elapsed.TotalSeconds < 2, $"{watch.Elapsed.TotalSeconds:0.0} s from stop to the answer"); Console.WriteLine($"       {watch.Elapsed.TotalSeconds:0.00} s from stop to the answer");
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
            var c = new FakeCity(); var h = c.Highway(new V(0, -100), new V(0, 100)); r = Ask(c, $"{{'junction':'road_crosses','highway':'{h[0][1]}','second_heading_deg':90,'type':'Diamond'}}"); Check((string)r["refused"][0]["code"] == "too_short", "a short highway: " + Said(r));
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

        foreach (var t in s_Tests.Where(t => words.Length == 0 || words.Any(w => t.Key.Contains(w))))
        {
            s_Name = t.Key; int was = s_Failed; var watch = Stopwatch.StartNew(); var warned = new List<string>(); Solving.warn = m => { lock (warned) warned.Add(m); };
            try { t.Value(); } catch (Exception e) { Check(false, e.ToString()); }
            foreach (string w in warned.Where(w => !w.Contains("a caller with a fault")).Distinct().Take(3)) Check(false, "warned: " + w);
            Console.WriteLine($"{(s_Failed == was ? "ok" : "FAILED"),-7}{t.Key}, {watch.Elapsed.TotalSeconds:0.0} s");
        }
        Console.WriteLine($"{s_Checks} checks, {s_Failed} failed"); return s_Failed == 0 ? 0 : 1;
    }
}
