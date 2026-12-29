using System;
using System.Collections.Generic;
using System.Linq;
using Instachange;
using RampSolver;
using static ApiTest;

/// <summary>Tests the rules of interchanges that are in the city already (src/Tool/Existing.cs), against those that the same roads get from their plan.</summary>
internal static class ExistingTest
{
    /// <summary>For each junction, by the places of its roads, what the rules say.</summary>
    private static Dictionary<string, string> Said(Drawn d, Rules r, Func<Rules.Meeting, bool> which)
    {
        var said = new Dictionary<string, string>();
        foreach (var m in r.meetings.Where(m => m.arms.Count > 2 && which(m)))
        {
            var at = d.nodes[m.node].at; Func<Rules.Arm, string> name = a => { var c = d.roads[a.road].curve; var p = a.starts ? c[2] : c[1]; return $"({Whole(p.x - at.x)},{Whole(p.z - at.z)})"; }; var arms = Enumerable.Range(0, m.arms.Count).OrderBy(i => name(m.arms[i])).ToList(); string s = m.calm ? "calm " : "";
            foreach (int i in arms.Where(i => m.arms[i].comes)) { var a = m.arms[i]; s += $"\n      {name(a)} {a.track}: to {string.Join(" ", arms.Where(j => m.may[i, j]).Select(j => name(m.arms[j])))}{(m.gives[i] > Rules.Way.First ? " gives" : "")}{(m.Junction ? " ban " + (a.starts ? r.banFrom[a.road] : r.banTo[a.road]) : "")}"; }
            said[$"{Whole(at.x)},{Whole(at.z)}"] = s;
        }
        return said;
    }

    /// <summary>The rounds of lights, and how many junctions share each.</summary>
    private static string Rounds(Rules r) => string.Join("; ", r.flow.groups.Select(g => $"{g.members.Count}: {string.Join(" ", g.stages.Select(s => s.linked ? "linked" : "free"))}").OrderBy(x => x));

    private static int Whole(double v) => (int)Math.Round(v);
    private static string Bare(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"\) [^:(]+: to", ") to");

    public static void Run()
    {
        Test("existing: a spiral", () =>
        {
            // What goes up and what goes down never meet, so they are found one by one, and together that is all of it.
            foreach (bool left in new[] { false, true })
            {
                var d = RulesTest.Plan(new FakeCity { left = left }, Solver.Find("Spiral"), 90, c => { }); var city = new FakeCity { left = left }; city.Put(d); var all = Existing.All(new Streets(city, true));
                Check(all.Count == 2 && all.Sum(e => e.junctions.Count) == 4 && all.All(e => e.ramps.Count > 0), $"{(left ? "left" : "right")}: {string.Join(" and ", all.Select(e => e.junctions.Count))} junctions");
            }
        });
        foreach (var t in Solver.Recipes.Where(r => !r.drawn && r.joins != "climb")) foreach (bool left in new[] { false, true }) Test("existing: " + t.name + (left ? ", on the left" : ""), () =>
        {
            foreach (double angle in new[] { 90.0, 65 }) foreach (var through in t.joins == "road" ? new[] { Through.Highway, Through.Single, Through.Avenue } : new[] { Through.Highway })
            {
                string what = $"{t.name}, {through}, {angle}"; var d = RulesTest.Plan(new FakeCity { left = left }, t, angle, c => c.through = through); if (d == null) continue; d.lights.Clear(); d.dark.Clear(); var city = new FakeCity { left = left }; var ids = city.Put(d);
                var rules = Rules.Of(d, city.Type, left); var plan = Said(d, rules, m => true); var streets = new Streets(city); int found = -1;
                // From every ramp it finds the same, and all of it.
                for (int i = 0; i < ids.Count; i += 7)
                {
                    int k = i; while (k < ids.Count && !new Rules.Arm { track = d.roads[k].track }.Ramp) k++; if (k == ids.Count) break; var e = Existing.At(streets, ids[k]); Check(e != null, $"{what}: nothing at {d.roads[k].track}"); if (e == null) continue;
                    if (found < 0) Check(Rounds(rules) == Rounds(e.rules), $"{what}: lights of the plan {Rounds(rules)}, of the city {Rounds(e.rules)}");
                    if (found < 0) foreach (var x in plan) { string y = null; bool has = Said(e.plan, e.rules, m => true).TryGetValue(x.Key, out y); /* which of two like ramps that become one runs on is a guess in the city, so nobody gives way there */ bool guess = t.name == "Diverging diamond" && through == Through.Avenue; Check(has && (Bare(x.Value) == Bare(y) || guess && Bare(x.Value).Replace(" gives", "") == Bare(y)), $"{what}: at {x.Key} the plan says {x.Value}\n   and the city {y ?? "nothing"}"); }
                    Check(found < 0 || found == e.junctions.Count, $"{what}: {e.junctions.Count} junctions from {d.roads[k].track} and not {found}"); found = e.junctions.Count;
                }
                var all = Existing.All(new Streets(city, true)); Check(all.Count == 1 && all[0].junctions.Count == found, $"{what}: {all.Count} in the whole city");
            }
        });

        Test("existing: what is no interchange", () => { foreach (bool left in new[] { false, true })
        {
            // Streets with one direction around a block, a crossing of two avenues, and a long highway with a bend: nothing to clean.
            var city = new FakeCity { left = left }; var c = new[] { new V(0, 0), new V(100, 0), new V(100, 100), new V(0, 100) }.Select(v => city.AddNode(new P(v, 500))).ToArray(); foreach (var way in new[] { new[] { 0, 1, 2, 3, 0 }, new[] { 0, 3, 2, 1, 0 } }.Take(left ? 2 : 1)) city.Road("Medium Road Oneway", way.Select(i => c[i]).ToArray());
            var out1 = city.AddNode(new P(new V(-300, 0), 500)); var road = city.Road("Medium Road", new[] { out1, c[0] }); city.Road("Medium Road", new[] { c[1], city.AddNode(new P(new V(400, 0), 500)) }); city.Highway(new V(-3000, 900), new V(3000, 900)); city.Highway(new V(0, 700), new V(0, 1100), height: v => 511);
            Check(Existing.At(new Streets(city), road[0]) == null, "a block of streets"); Check(Existing.All(new Streets(city, true)).Count == 0, "the whole city");
        } });

        Test("existing: streets beside it", () =>
        {
            // A diamond whose road goes on into a town, where streets with one direction cross it. They keep all their turns.
            var d = RulesTest.Plan(new FakeCity(), Solver.Recipes.First(r => r.name == "Diamond")); if (d == null) return; var city = new FakeCity(); var ids = city.Put(d); var end = d.nodes.Select((n, i) => i).Where(i => d.roads.Count(r => r.from == i || r.to == i) == 1).Where(i => d.roads.Any(r => (r.from == i || r.to == i) && r.track.StartsWith("road"))).First();
            int k = d.roads.FindIndex(r => r.from == end || r.to == end); var node = d.roads[k].from == end ? city.Segment(ids[k]).start : city.Segment(ids[k]).end; var at = d.nodes[end].at; var o = d.nodes[d.roads[k].from == end ? d.roads[k].to : d.roads[k].from].at; var way = at.Flat - o.Flat; way = way * (1 / way.Length); var side = new V(-way.z, way.x);
            Func<V, Id> put = v => city.AddNode(new P(at.Flat + v, at.y)); city.Road(d.roads[k].prefab, new[] { node, put(way * 150) }); city.Road("Medium Road Oneway", new[] { put(side * 150), node, put(side * -150) });
            var e = Existing.At(new Streets(city), ids[d.roads.FindIndex(r => r.track.StartsWith("off"))]); Check(e != null && e.junctions.Count == 6 && !e.junctions.Contains(node), "a street counts as a ramp"); Check(e != null && e.plan.roads.Any(r => r.track.StartsWith("street")), "the street is not known as one");
        });

        Test("existing: the only way from a highway to another", () =>
        {
            // An off-ramp and an on-ramp face each other across a road that ends there: whoever changes the highway has to go straight on, and still may.
            var city = new FakeCity(); var a = city.Highway(new V(-2000, 0), new V(2000, 0))[0]; var b = city.Highway(new V(-2000, 600), new V(2000, 600))[0]; var middle = city.AddNode(new P(new V(0, 300), 500));
            var ramp = city.Road("Highway Oneway - 1 lane", new[] { city.Segment(a[15]).end, city.AddNode(new P(new V(-150, 150), 500)), middle, city.AddNode(new P(new V(150, 450), 500)), city.Segment(b[24]).start }); city.Road("Small Road", new[] { middle, city.AddNode(new P(new V(300, 200), 500)) });
            var e = Existing.At(new Streets(city), ramp[0]); Check(e != null && e.junctions.Count == 3, "not found"); if (e == null) return; var m = e.rules.meetings.First(x => x.arms.Any(y => y.Two)); int off = m.arms.FindIndex(x => !x.Two && x.comes), on = m.arms.FindIndex(x => !x.Two && x.goes); Check(m.may[off, on], "the way between the highways is gone");
        });

        Test("existing: a large city", () =>
        {
            var d = RulesTest.Plan(new FakeCity(), Solver.Recipes.First(r => r.name == "Cloverleaf")); var p = RulesTest.Plan(new FakeCity(), Solver.Recipes.First(r => r.name == "Diamond")); if (d == null || p == null) return; var city = new FakeCity(); int n = 0;
            for (int x = 0; x < 6; x++) for (int z = 0; z < 6; z++, n++) city.Put(n % 2 == 0 ? d : p, new V(x * 2000, z * 2000)); var clock = System.Diagnostics.Stopwatch.StartNew(); var all = Existing.All(new Streets(city, true)); Check(all.Count == n, $"{all.Count} interchanges and not {n}"); Console.WriteLine($"       {all.Count} interchanges in {clock.ElapsedMilliseconds} ms");
            clock.Restart(); var one = new Streets(city); Existing.At(one, city.Near(new V(-1000, -1000), new V(1000, 1000)).First(s => s.type.lanes == 1).id); Console.WriteLine($"       one in {clock.ElapsedMilliseconds} ms");
        });
    }
}
