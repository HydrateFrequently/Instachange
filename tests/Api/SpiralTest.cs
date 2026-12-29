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
        Test("climbs: legs that nobody placed make way", () =>
        {
            var city = new FakeCity(); foreach (var x in new[] { "'leg_phase_2':275", "'leg_phase_1':180,'spiral_legs':6", "'start_phase':330", "'start_phase':330,'leg_phase_1':700,'spiral_legs':5" })
            {
                var r = Ask(city, Asked(x)); Check((bool)r["ok"], $"{x}: {Said(r)}"); if (!(bool)r["ok"]) continue; var used = (JObject)r["plans"][0]["settings_used"]; int n = (int)used["spiral_legs"]; var at = Enumerable.Range(1, n).Select(i => (double)used["leg_phase_" + i]).ToList();
                foreach (var g in (JObject)JObject.Parse("{" + x + "}")) Check((double)used[g.Key] == (double)g.Value, $"{x}: {g.Key} is {used[g.Key]}"); for (int i = 0; i < n; i++) { Check(at[i] >= (double)used["start_phase"] + 45 - 0.01, $"{x}: leg {i + 1} at {at[i]}"); for (int j = 0; j < i; j++) Check(Apart(at[i], at[j]) > 19.9, $"{x}: legs {j + 1} and {i + 1} at {at[j]} and {at[i]}"); }
            }
        });
        // As many legs as there is space for, and every highway: one road for both directions, or one for each. No pillar on a road.
        foreach (string road in new[] { "Highway Oneway - 2 lanes", "Highway Oneway - 3 lanes", "Highway Oneway - 4 lanes", "Highway Oneway - 5 lanes", "Highway Twoway - 2 lanes", "Highway Twoway - 4 lanes" }) foreach (int legs in new[] { 1, 3, 8, 12 }) Test($"climbs: {legs} legs, {road}", () =>
        {
            var city = new FakeCity(); if (city.Roads.All(x => x.name != road)) { Console.WriteLine("       no " + road); return; } var r = Ask(city, Asked($"'spiral_legs':{legs}").Replace("'heading_deg'", $"'prefab':'{road}','heading_deg'")); Check((bool)r["ok"], Said(r)); if (!(bool)r["ok"]) return; var plan = r["plans"][0]; Whole(city, r, road, false);
            var ends = plan["ends"].Select(e => (string)e["setting"]).Distinct().Count(); Check(ends == legs + 1, $"{ends} ends"); Check(plan["roads"].Any(x => (string)x["prefab"] == road), "another highway");
        });
        Test("climbs: a pulled leg goes round, past a full turn", () =>
        {
            foreach (bool left in new[] { false, true }) foreach (bool flip in new[] { false, true })
            {
                string what = (left ? "left" : "right") + (flip ? ", flipped" : ""); var city = new FakeCity { left = left }; var c = new Choice { left = left }; c.Pick(Solver.Find("Spiral")); if (flip) c.TurnOver(null, null, false); var a = Aim.At(city, new V(), c); Func<Drawn> plan = () => { var r = Ask(city, c.Ask(a, 8).ToString()); Check((bool)r["ok"], $"{what}: {Said(r)}"); return (bool)r["ok"] ? Drawn.Of(r["plans"][0], a, c.rotation) : null; };
                var p = plan(); if (p == null) return; Func<Drawn, string, double> way = (d, own) => { var e = d.ends.First(x => x.own.EndsWith(own, StringComparison.Ordinal)); return Aim.Compass(e.goes); }; var h = p.ends.First(e => e.own.EndsWith("A_leg_1", StringComparison.Ordinal)); int sign = left != flip ? -1 : 1;
                // By 40 degrees clockwise on the map, and the others stay. Then on, more than once round.
                c.GoRound(p, h, 40 * sign); var q = plan(); if (q == null) return; Check(Math.Abs(q.used["leg_phase_1"] - 310) < 0.01, $"{what}: at {q.used["leg_phase_1"]}"); Check(Apart(way(q, "A_leg_1"), way(p, "A_leg_1") + 40 * sign) < 12, $"{what}: it goes {way(q, "A_leg_1"):0} and went {way(p, "A_leg_1"):0}"); foreach (string o in new[] { "A_bridge", "A_leg_2", "A_leg_3" }) Check(Apart(way(q, o), way(p, o)) < 1, $"{what}: {o} went along");
                c.GoRound(p, h, 400 * sign); q = plan(); if (q == null) return; Check(Math.Abs(q.used["leg_phase_1"] - 670) < 0.01, $"{what}: a turn further it is at {q.used["leg_phase_1"]}");
                // The bridge back past its place: all legs count a turn more then, and stay.
                c.GoRound(p, h, 0); var b = p.ends.First(e => e.phase == "start_phase"); c.GoRound(p, b, -30 * sign); q = plan(); if (q == null) return; Check(Math.Abs(q.used["start_phase"] - 330) < 0.01 && Math.Abs(q.used["leg_phase_1"] - 630) < 0.01, $"{what}: the bridge at {q.used["start_phase"]}, the leg at {q.used["leg_phase_1"]}"); foreach (string o in new[] { "A_leg_1", "A_leg_2", "A_leg_3" }) Check(Apart(way(q, o), way(p, o)) < 1, $"{what}: {o} went along with the bridge");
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
