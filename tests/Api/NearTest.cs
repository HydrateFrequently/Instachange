using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Instachange;
using Newtonsoft.Json.Linq;
using RampSolver;
using static ApiTest;

/// <summary>Places where nothing fits: the plan that comes nearest is given with "nearest", whole enough to be drawn, and with what it breaks.</summary>
internal static class NearTest
{
    private static JObject Near(FakeCity city, string question, string what, out Drawn plan, bool must = true)
    {
        var watch = Stopwatch.StartNew(); JObject first = null; double at = 0; var r = Ask(city, question, s => { var o = JObject.Parse(s); if (first == null && o["nearest"] != null) { first = o; at = watch.Elapsed.TotalSeconds; } }); plan = null;
        if (must) Check(!(bool)r["ok"], what + ": it fits"); var n = r["nearest"] as JObject; if (must) Check(n != null, $"{what}: nothing to see. {Said(r)}"); if (Environment.GetEnvironmentVariable("SAY") != null) Console.WriteLine($"  {what}: first after {at:0.0} s, all {watch.Elapsed.TotalSeconds:0.0} s, {n?["type"]}, joined {n?["joined"]}\n    " + string.Join("\n    ", (n?["breaks"] ?? new JArray()).Select(b => b["code"] + ": " + b["text"])) + "\n    strictly: " + Said(r).Split('\n')[0]);
        if (n == null) return r;
        Check(((JArray)n["breaks"]).Count > 0, what + ": no word of what is wrong"); plan = Drawn.Of(n, new Aim(), 0); Check(plan.breaks.Count > 0, what + ": it does not know that it breaks rules");
        foreach (var x in plan.roads)
        {
            Check(x.curve.All(p => !double.IsNaN(p.x + p.y + p.z) && Math.Abs(p.x) + Math.Abs(p.z) < 1e4 && Math.Abs(p.y - city.ground(p.Flat)) < 200), $"{what}: {x.track} is nowhere");
            Check((x.curve[0].Flat - plan.nodes[x.from].at.Flat).Length < 20 && (x.curve[3].Flat - plan.nodes[x.to].at.Flat).Length < 20, $"{what}: {x.track} ends far from its node");
        }
        Check(plan.remove.All(city.Alive) && plan.remove.Distinct().Count() == plan.remove.Count, what + ": removes what is not there"); return r;
    }

    private static string New(string junction, string type, double angle = 90, string more = "", double seconds = 8) => $"{{'junction':'{junction}','at':[0,0],'heading_deg':0,'second_heading_deg':{angle},'nearest':true,'seconds':{seconds}{(type == null ? "" : $",'type':'={type}'")}{more}}}";

    public static void Run()
    {
        foreach (var r in Solver.Recipes.Where(r => !r.drawn && r.joins != "climb" /* takes no road that is there and no angle */))
        {
            string junction = Question.Word(r.joins);
            Test("nearest: " + r.name, () =>
            {
                // Roads may hardly rise, and then the angle is one that it does not take, also in a city that drives on the left.
                Near(new FakeCity(), New(junction, r.name, 90, ",'settings':{'max_height':10,'ramp_slope':2,'highway_slope':1,'road_slope':1}"), r.name + ", low", out _);
                foreach (bool left in new[] { false, true }) Near(new FakeCity { left = left }, New(junction, r.name, 30), r.name + ", 30 degrees" + (left ? ", left" : ""), out _, false);
            });
            Test("nearest: " + r.name + ", a short highway", () =>
            {
                foreach (double half in new[] { 100.0, 300 })
                {
                    var city = new FakeCity(); var h = city.Highway(new V(0, -half), new V(0, half)); foreach (var way in h) foreach (var e in new[] { way.First(), way.Last() }) { var s = city.Segment(e); var n = city.Node(e.Equals(way.First()) ? s.start : s.end); var side = new V(200, 0); city.Road("Small Road", new[] { n.id, city.AddNode(new P(n.at.Flat + side, 500)) }); }
                    Near(city, $"{{'junction':'{junction}','highway':'{h[0][h[0].Count / 2]}','t':0,'second_heading_deg':90,'type':'={r.name}','nearest':true,'seconds':8}}", $"{r.name}, {2 * half:0} m of highway", out _, half < 200);
                }
            });
            if (r.joins != "road") Test("nearest: " + r.name + ", open ends that are too close", () =>
            {
                var city = new FakeCity(); var h = city.Highway(new V(0, 160), new V(0, 900)); Near(city, $"{{'junction':'{junction}','at':[0,0],'second_heading_deg':90,'legs':[{{'highway':'{h[0][2]}'}}],'type':'={r.name}','nearest':true,'seconds':8}}", r.name, out _);
            });
        }
        Test("nearest: the best of all", () => { foreach (string junction in new[] { "highway_crosses", "highway_ends", "road_crosses" }) Near(new FakeCity(), New(junction, null, 90, ",'settings':{'max_height':10,'ramp_slope':2,'highway_slope':1,'road_slope':1}"), junction, out _); });
        Test("nearest: something in the way", () =>
        {
            var city = new FakeCity(); city.Road("Train Track", Enumerable.Range(0, 21).Select(i => new P(new V(40, -500 + i * 50), 508)).ToArray()); Near(city, New("highway_crosses", "Cloverleaf", 90, ",'settings':{'max_cutting':0,'max_height':14}"), "a railway on a bank", out _);
        });
        Test("nearest: only when asked for", () =>
        {
            var r = Ask(new FakeCity(), New("road_crosses", "Diamond", 90, ",'settings':{'max_height':10,'ramp_slope':2,'highway_slope':1,'road_slope':1}").Replace("'nearest':true", "'nearest':false")); Check(r["nearest"] == null && !(bool)r["ok"], "it came all the same");
        });
    }
}
