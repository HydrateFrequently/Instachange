using System;
using System.Collections.Generic;
using System.Linq;
using Instachange;
using Newtonsoft.Json.Linq;
using RampSolver;
using static ApiTest;

/// <summary>Highways of a city on land that falls faster than "Steepest highway" allows: they may stay as steep as they are, and don't run on high above it (owner, 27 December 2026).</summary>
internal static class SteepTest
{
    /// <summary>Land that falls by so many percent along x from 200 to 900 m to the east, and goes over to level land within 100 m on both sides.</summary>
    private static Func<V, double> Hill(double percent)
    {
        Func<double, double> bend = d => d <= 0 ? 0 : d >= 100 ? d - 50 : d * d / 200; return v => 600 - percent / 100 * (bend(v.x - 150) - bend(v.x - 850));
    }

    private static JObject Of(bool left, bool both, double percent, string junction, string type, out FakeCity city)
    {
        city = new FakeCity { left = left, ground = Hill(percent) }; var c = city; int side = left ? 1 : -1; var xs = Enumerable.Range(-16, 33).Select(i => i * 100.0).ToList(); Id at;
        Func<IEnumerable<double>, double, P[]> on = (l, z) => l.Select(x => new P(new V(x, z), c.ground(new V(x, z)))).ToArray();
        if (both) at = city.Road("Highway Twoway - 4 lanes", on(xs, 0))[16]; else { at = city.Road("Highway Oneway - 3 lanes", on(xs, side * 12))[16]; city.Road("Highway Oneway - 3 lanes", on(Enumerable.Reverse(xs), -side * 12)); }
        return Ask(city, $"{{'junction':'{junction}','highway':'{at}','t':0,'second_heading_deg':0,'type':'={type}','seconds':8}}");
    }

    public static void Run()
    {
        foreach (bool left in new[] { false, true }) foreach (bool both in new[] { false, true }) Test($"steep: a highway that is there keeps its slope{(both ? ", both ways on one road" : "")}{(left ? ", on the left" : "")}", () =>
        {
            foreach (var x in new[] { new[] { "highway_crosses", "Cloverleaf" }, new[] { "road_crosses", "Diamond" }, new[] { "highway_ends", "Trumpet" } }) foreach (double percent in new[] { 3.0, 7, 10 })
            {
                string what = $"{x[1]}, land at {percent} %"; var r = Of(left, both, percent, x[0], x[1], out var city); Check((bool)r["ok"], $"{what}: no plan. {Said(r)}"); if (!(bool)r["ok"]) continue; double high = 0, steep = 0;
                foreach (var road in r["plans"][0]["roads"].Where(o => ((string)o["prefab"]).StartsWith("Highway")))
                {
                    var c = road["curve"]; if (c.Any(p => Math.Abs((double)p[2]) > 13)) continue; P a = P3(c[0]), d = P3(c[3]); // the highway that was there
                    foreach (var p in new[] { a, d }) if (p.x > 350) high = Math.Max(high, p.y - city.ground(p.Flat)); steep = Math.Max(steep, Math.Abs(d.y - a.y) / (d.Flat - a.Flat).Length);
                }
                // As high as a bridge needs, not as the hill is.
                Check(high < 13, $"{what}: {high:0.0} m above the land where it falls"); Check(steep * 100 < Math.Max(4, percent) + 1.5, $"{what}: climbs {steep * 100:0.0} %");
            }
        });

        // Where a hill stands in the way of a ramp, the ramp goes over it. It lay in a trench of up to 10 m between walls there, so as not to climb (owner's pictures of a Narrow Y and a Road cloverleaf, 28 December 2026).
        foreach (bool left in new[] { false, true }) Test($"steep: a ramp goes over a hill, not through it{(left ? ", on the left" : "")}", () =>
        {
            foreach (var x in new[] { new[] { "highway_ends", "Narrow Y" }, new[] { "road_crosses", "Road cloverleaf" }, new[] { "road_crosses", "Diamond" }, new[] { "highway_ends", "Trumpet" } }) foreach (double turn in new[] { 0.0, 2 })
            {
                string what = $"{x[1]}, {turn}"; var city = new FakeCity { left = left, ground = v => 500 + 7 * Math.Sin(v.x / 75 + turn) + 7 * Math.Cos(v.z / 85 + turn) };
                var r = Ask(city, $"{{'junction':'{x[0]}','at':[0,0],'heading_deg':0,'second_heading_deg':90,'prefab':'Highway Oneway - 3 lanes','type':'={x[1]}','seconds':8}}"); Check((bool)r["ok"], $"{what}: no plan. {Said(r)}"); if (!(bool)r["ok"]) continue;
                double deep = 0; string worst = null;
                foreach (var o in r["plans"][0]["roads"].Where(o => !((string)o["name"]).StartsWith("A") && !((string)o["name"]).StartsWith("B") && !((string)o["name"]).StartsWith("road"))) { var c = new Curved(P3(o["curve"][0]), P3(o["curve"][1]), P3(o["curve"][2]), P3(o["curve"][3])); for (int i = 0; i <= 8; i++) { var p = c.At(i / 8.0); double d = city.ground(p.Flat) - p.y; if (d > deep) { deep = d; worst = $"{((string)o["name"]).Split('\t')[0]} at {p.Flat}"; } } }
                Console.WriteLine($"       {what}: {deep:0.0} m, {worst}"); Check(deep < 5.5 /* 3.5 m along its line, and pieces of up to 140 m cut off what lies between their ends */, $"{what}: {worst} lies {deep:0.0} m deep in the hill");
            }
        });

        // With one highway in a tunnel or a ditch, a ramp that joins the other one, which stays on the ground, has no reason to go down there (owner's recording of a cloverleaf, 27 December 2026).
        foreach (bool left in new[] { false, true }) Test($"steep: a ramp stays up beside the highway that is not lowered{(left ? ", on the left" : "")}", () =>
        {
            foreach (int layers in new[] { 3, 4, 5, 6 })
            {
                var city = new FakeCity { left = left }; var h = city.Highway(new V(-2000, 0), new V(2000, 0), 24, 40); double level = city.ground(new V()); var r = Ask(city, $"{{'junction':'highway_crosses','highway':'{h[0][20]}','t':0,'second_heading_deg':0,'type':'=Cloverleaf','seconds':8,'settings':{{'layers':{layers}}}}}");
                Check((bool)r["ok"], $"layers {layers}: no plan. {Said(r)}"); if (!(bool)r["ok"]) continue; double low = r["plans"][0]["roads"].Where(o => ((string)o["name"]).StartsWith("right")).SelectMany(o => new[] { P3(o["curve"][0]), P3(o["curve"][3]) }).Min(p => p.y) - level;
                Check(low > -1.5, $"layers {layers}: a right turn runs {-low:0.0} m deep");
            }
        });

        // The next interchange begins 240 to 640 m away, or the land falls all along: where the new highway ends it lies as high as the one that goes on, without a step on the way (review of 0.2.0).
        foreach (bool left in new[] { false, true }) Test($"steep: no step where a new highway meets the one that is there{(left ? ", on the left" : "")}", () =>
        {
            foreach (double percent in new[] { 0.0, 3, 6 }) foreach (double far in percent == 0 ? new[] { 240.0, 320, 400, 480, 560, 640 } : new[] { 400.0, 560, 1500 })
            {
                var city = new FakeCity { left = left, ground = v => 600 - percent / 100 * v.x }; int side = left ? 1 : -1; var c = city; Func<double, double, P> at = (x, z) => new P(new V(x, z), c.ground(new V(x, z))); var h = city.Highway(new V(-1520, 0), new V(1520, 0), 24, 40, height: v => c.ground(v));
                foreach (var id in h.SelectMany(x => x).ToList())
                {
                    var s = city.Segment(id); double z = s.curve.a.z; int u = s.curve.d.x > s.curve.a.x ? 1 : -1, out_ = Math.Sign(z); // the ramps of the neighbours, on the outside
                    if (Math.Abs(s.curve.d.x - u * -far) < 1) city.Road("Highway Oneway - 1 lane", new[] { s.end, city.AddNode(at(s.curve.d.x + u * 120, z + out_ * 60)) }); if (Math.Abs(s.curve.a.x - u * far) < 1) city.Road("Highway Oneway - 1 lane", new[] { city.AddNode(at(s.curve.a.x - u * 120, z + out_ * 60)), s.start });
                }
                var r = Ask(city, $"{{'junction':'highway_crosses','highway':'{h[0].First(id => Math.Abs(c.Segment(id).curve.a.x) < 1)}','t':0,'second_heading_deg':0,'seconds':8}}"); if (!(bool)r["ok"]) { Check(far < 500 || percent > 4, $"land at {percent} %, neighbours at {far:0} m: no plan. {Said(r)}"); continue; } // on such a hill a bridge may never come down
                foreach (var p in r["plans"]) foreach (var road in p["roads"].Where(o => ((string)o["name"])[0] == 'A'))
                {
                    P a = P3(road["curve"][0]), d = P3(road["curve"][3]); double climbs = Math.Abs(d.y - a.y) / Math.Max(1, (d.Flat - a.Flat).Length) * 100; Check(climbs < Math.Max((bool)p["steeper"] ? 6 : 4, percent) + 1.5, $"land at {percent} %, neighbours at {far:0} m, {p["type"]}: {road["name"]} climbs {climbs:0.0} % from {a.Flat} to {d.Flat}");
                }
            }
        });
    }

    private static P P3(JToken p) => new P(new V((double)p[0], (double)p[2]), (double)p[1]);
}
