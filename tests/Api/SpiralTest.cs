using System;
using System.Collections.Generic;
using System.Linq;
using Instachange;
using Newtonsoft.Json.Linq;
using RampSolver;
using static ApiTest;

/// <summary>The highway that winds down from a high bridge, and its legs with their phases.</summary>
internal static class SpiralTest
{
    private static string Asked(string settings, double heading = 0, bool flip = false) => $"{{'junction':'highway_climbs','at':[100,50],'heading_deg':{heading},'seconds':20,'flip':{(flip ? "true" : "false")},'settings':{{{settings}}}}}";
    private static JToken End(JToken plan, string name) => plan["ends"].FirstOrDefault(e => (string)e["setting"] == "leg_length@" + name);
    private static double Apart(double a, double b) { double d = Math.Abs(a - b) % 360; return Math.Min(d, 360 - d); }

    public static void Run()
    {
        foreach (bool left in new[] { false, true }) foreach (bool flip in new[] { false, true }) Test($"climbs: legs at their phases{(left ? ", traffic on the left" : "")}{(flip ? ", flipped" : "")}", () =>
        {
            // Looking down the spiral turns to the right, and to the left in a mirror. So that is the way in which phases count.
            int way = left != flip ? -1 : 1; var city = new FakeCity { left = left };
            foreach (var phases in new[] { new double[] { 270, 360, 450 }, new double[] { 90, 270, 360 }, new double[] { 405 }, new double[] { 180, 300 } })
            {
                string what = string.Join("/", phases); var r = Ask(city, Asked($"'spiral_legs':{phases.Length}," + string.Join(",", phases.Select((p, i) => $"'leg_phase_{i + 1}':{p}")), 30, flip));
                Whole(city, r, what, false); if (!(bool)r["ok"]) continue; var plan = r["plans"][0]; Check((string)plan["type"] == "Spiral", what + ": type"); Check(((JArray)plan["ends"]).Count == phases.Length + 1, what + ": ends");
                for (int i = 0; i < phases.Length; i++)
                {
                    var e = End(plan, "A_leg_" + (i + 1)); if (e == null) { Check(false, $"{what}: no end of leg {i + 1}"); continue; }
                    double off = Apart((double)e["heading_deg"], 30 + way * phases[i]); Check(off < 25, FormattableString.Invariant($"{what}: leg {i + 1} ends {off:0} degrees off its phase")); Check((string)e["phase"] == "leg_phase_" + (i + 1), what + ": its phase");
                    Check(Math.Abs((double)e["at"][1] - city.Ground(new V((double)e["at"][0], (double)e["at"][2]))) < 1, $"{what}: leg {i + 1} ends above the ground");
                }
                var bridge = End(plan, "A_bridge"); Check((double)bridge["at"][1] - city.Ground(new V()) > 25, what + ": the bridge is low"); Check((string)bridge["phase"] == "start_phase", what + ": the phase of the bridge");
            }
        });
        Test("climbs: the bridge goes round and the legs stay", () =>
        {
            var city = new FakeCity(); Func<double, JToken> at = s => { var r = Ask(city, Asked($"'start_phase':{s}")); Check((bool)r["ok"], $"{s}: {Said(r)}"); return (bool)r["ok"] ? r["plans"][0] : null; }; var a = at(0); var b = at(40); if (a == null || b == null) return;
            foreach (int i in new[] { 1, 2, 3 }) { double off = Apart((double)End(a, "A_leg_" + i)["heading_deg"], (double)End(b, "A_leg_" + i)["heading_deg"]); Check(off < 12, $"leg {i} went along by {off:0} degrees"); }
            double turned = Apart((double)End(a, "A_bridge")["heading_deg"], (double)End(b, "A_bridge")["heading_deg"]); Check(Math.Abs(turned - 40) < 20, $"the bridge turned by {turned:0}");
        });
        Test("climbs: a leg goes one turn further round", () =>
        {
            var city = new FakeCity(); Func<int, double> roads = p => { var r = Ask(city, Asked($"'spiral_legs':1,'climb_height':45,'leg_phase_1':{p}")); Check((bool)r["ok"], $"{p}: {Said(r)}"); return (bool)r["ok"] ? r["plans"][0]["roads"].Sum(x => (Flat(x["curve"][3]) - Flat(x["curve"][0])).Length) : 0; };
            double one = roads(405), two = roads(765); Check(two > one + 500, $"{one:0} and {two:0} m of road");
        });
        Test("climbs: longer ends", () =>
        {
            var city = new FakeCity(); Func<string, JToken> plan = s => { var r = Ask(city, Asked(s, 30)); Check((bool)r["ok"], $"{s}: {Said(r)}"); return (bool)r["ok"] ? r["plans"][0] : null; }; var a = plan(""); if (a == null) return;
            foreach (string end in new[] { "A_bridge", "A_leg_1", "A_leg_2", "A_leg_3" }) foreach (double more in new[] { 30.0, 100, 250 })
            {
                double was = (double)End(a, end)["length_m"]; var b = plan($"'leg_length@{end}':{was + more}"); if (b == null) continue; double moved = (Flat(End(b, end)["at"]) - Flat(End(a, end)["at"])).Length; Check(Math.Abs(moved - more) < 1, $"{end}: {more:0} m longer moves it by {moved:0.0} m, from {was:0.0} to {End(b, end)["length_m"]}");
                foreach (string other in new[] { "A_bridge", "A_leg_1", "A_leg_2", "A_leg_3" }) if (other != end) { double off = (Flat(End(b, other)["at"]) - Flat(End(a, other)["at"])).Length; Check(off < 1, $"{end} {more:0} m longer moves {other} by {off:0.0} m"); }
            }
        });
        Test("climbs: what doesn't fit is said", () =>
        {
            var city = new FakeCity(); foreach (var x in new[] { new[] { "'leg_phase_1':270,'leg_phase_2':280", "too close together" }, new[] { "'climb_height':20", "a turn climbs only" }, new[] { "'spiral_legs':1,'leg_phase_1':90,'climb_height':60", "too steep" } }) { var r = Ask(city, Asked(x[0])); Check(!(bool)r["ok"] && Said(r).Contains(x[1]), $"{x[0]}: {Said(r)}"); }
            var no = Ask(city, "{'junction':'highway_climbs','at':[0,0],'heading_deg':0,'second_heading_deg':90,'highway':'1:1'}"); Check(Said(no).Contains("second_heading_deg is not for") && Said(no).Contains("highway is not for"), Said(no));
        });
    }
    private static V Flat(JToken p) => new V((double)p[0], (double)p[2]);
}
