using System;
using System.Collections.Generic;
using System.Linq;
using Instachange;
using Newtonsoft.Json.Linq;
using RampSolver;
using static ApiTest;

/// <summary>Roads that lie high in several places don't come down in between: up once, down once (owner, 28 December 2026, about a stack whose highways "seesaw").</summary>
internal static class ArchTest
{
    /// <summary>How far a road goes down between two higher places, by its name. The land is level.</summary>
    private static Dictionary<string, double> Dips(JToken plan)
    {
        var r = new Dictionary<string, double>();
        foreach (var g in plan["roads"].GroupBy(o => ((string)o["name"]).Split('\t', ' ')[0]))
        {
            var y = g.SelectMany(o => new[] { (double)o["curve"][0][1], (double)o["curve"][3][1] }).ToList(); double dip = 0;
            for (int i = 0; i < y.Count; i++) dip = Math.Max(dip, Math.Min(y.Take(i + 1).Max(), y.Skip(i).Max()) - y[i]); r[g.Key] = dip;
        }
        return r;
    }

    public static void Run()
    {
        foreach (bool left in new[] { false, true }) Test($"arch: high roads go up once and down once{(left ? ", on the left" : "")}", () =>
        {
            foreach (var x in new[] { new { type = "Stack", gap = 24 }, new { type = "Stack", gap = 35 }, new { type = "Cloverstack", gap = 80 } })
            {
                string what = $"{x.type}, gap {x.gap} m"; var city = new FakeCity { left = left };
                // As the tool asks. Where ends have to come down to the ground, a highway may not stay up longer for it, and larger dips are left.
                var r = Ask(city, $"{{'junction':'highway_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'prefab':'Highway Oneway - 3 lanes','second_prefab':'Highway Oneway - 3 lanes','type':'={x.type}','carriageway_gap':{x.gap},'settings':{{'leg_to_ground':0}},'seconds':8}}");
                Check((bool)r["ok"], $"{what}: no plan. {Said(r)}"); if (!(bool)r["ok"]) continue; var plan = r["plans"][0]; double high = (double)plan["highest_road_m"]; Check(high <= 40.5, $"{what}: {high:0} m high");
                foreach (var d in Dips(plan)) Check(d.Value < 1.5, $"{what}: {d.Key} goes down by {d.Value:0.0} m and up again");
            }
        });

        // Five lanes are as wide as the usual gap: the two directions only touch, and one was lifted over the other (owner, 28 December 2026).
        foreach (bool left in new[] { false, true }) Test($"arch: both directions of a wide highway lie side by side{(left ? ", on the left" : "")}", () =>
        {
            foreach (var x in new[] { new[] { "highway_ends", "Trumpet" }, new[] { "highway_crosses", "Cloverleaf" }, new[] { "highway_crosses", "Pinavia" }, new[] { "highway_crosses", "Stack" } }) foreach (string gap in new[] { "", ",'carriageway_gap':20" })
            {
                string what = $"{x[1]}{gap}"; var city = new FakeCity { left = left };
                var r = Ask(city, $"{{'junction':'{x[0]}','at':[0,0],'heading_deg':0,'second_heading_deg':110,'prefab':'Highway Oneway - 5 lanes','second_prefab':'Highway Oneway - 5 lanes','type':'={x[1]}'{gap},'settings':{{'leg_to_ground':0}},'seconds':8}}".Replace(x[0] == "highway_ends" ? ",'second_prefab':'Highway Oneway - 5 lanes'" : "?", ""));
                Check((bool)r["ok"], $"{what}: no plan. {Said(r)}"); if (!(bool)r["ok"]) continue;
                foreach (string s in r["plans"][0]["swapped"].Select(o => (string)o)) { var two = s.Split(' ')[0].Split('/'); Check(two.Any(n => n.Length != 2 || n[1] != '+' && n[1] != '-') || two[0][0] != two[1][0] && x[0] != "highway_ends", $"{what}: {s}, one direction lies over the other"); }
            }
        });

        // Two directions that are there lie right beside each other in many cities, and a two-way road that gets five lanes has them so too. They touch, they do not cross.
        foreach (bool left in new[] { false, true }) Test($"arch: both directions of a highway that is there stay side by side{(left ? ", on the left" : "")}", () =>
        {
            foreach (var x in new[] { new[] { "highway_ends", "Trumpet" }, new[] { "highway_crosses", "Cloverleaf" } }) foreach (double gap in new[] { 0.0, 16, 17, 24 })
            {
                string what = $"{x[1]}, {(gap > 0 ? $"{gap} m apart" : "one road")}"; var city = new FakeCity { left = left };
                var id = (gap > 0 ? city.Highway(new V(0, -2000), new V(0, 2000), gap)[0] : city.Road("Highway Twoway - 4 lanes", Enumerable.Range(-20, 41).Select(i => new P(new V(0, 100 * i), 500)).ToArray()))[20];
                foreach (int lanes in new[] { 3, 5 })
                {
                    var r = Ask(city, $"{{'junction':'{x[0]}','highway':'{id}','second_heading_deg':90,'prefab':'Highway Oneway - {lanes} lanes','second_prefab':'Highway Oneway - 3 lanes','type':'={x[1]}','settings':{{'leg_to_ground':0}},'seconds':8}}".Replace(x[0] == "highway_ends" ? ",'second_prefab':'Highway Oneway - 3 lanes'" : "?", ""));
                    Check((bool)r["ok"], $"{what}, {lanes} lanes: no plan. {Said(r)}"); if (!(bool)r["ok"]) continue;
                    var y = r["plans"][0]["roads"].Where(o => ((string)o["name"]).StartsWith("A")).SelectMany(o => new[] { (double)o["curve"][0][1], (double)o["curve"][3][1] }).ToList(); if (y.Count > 0) Check(y.Max() - 500 < 12.5, $"{what}, {lanes} lanes: {y.Max() - 500:0.0} m high, one direction lies over the other");
                    if (gap > 0) continue; var x0 = r["plans"][0]["roads"].Where(o => ((string)o["name"]).StartsWith("A") && Math.Abs((double)o["curve"][0][2]) < 250).Select(o => (double)o["curve"][0][0]).ToList(); // the game refuses roads that touch
                    if (x0.Count > 0) Check(x0.Max() - x0.Min() > 4 * lanes + 4.1, $"{what}, {lanes} lanes: the middles lie {x0.Max() - x0.Min():0.0} m apart, the two directions touch");
                }
            }
        });
    }
}
