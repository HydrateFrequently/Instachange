using System;
using System.Collections.Generic;
using System.Linq;
using Instachange;
using Newtonsoft.Json.Linq;
using RampSolver;
using static ApiTest;

/// <summary>
/// The cross at the pointer against the roads that are built after it: as many arms as the plan has legs, in the same directions, and orange only where a normal road crosses. Every type of the solver
/// is asked, so a new one is in here by itself.
/// </summary>
internal static class CrossTest
{
    /// <summary>An arm may lie so many degrees beside its leg: the two directions of a road do not end at quite the same distance, and one that bends can end sooner than the cross counts with.</summary>
    private const double kOff = 7;

    private static double Degrees(V v) => Aim.Compass(v);
    private static double Between(double a, double b) { double d = Choice.Turn(a - b); return Math.Min(d, 360 - d); }
    private static string Say(IEnumerable<KeyValuePair<double, bool>> legs) => string.Join(", ", legs.OrderBy(l => l.Key).Select(l => $"{l.Key:0}{(l.Value ? " road" : "")}"));

    /// <summary>A leg as it is built: its direction where it is as far out as the cross says, and at its end.</summary>
    private sealed class Built { public double way, end; public bool road; public override string ToString() => $"{way:0}{(Between(way, end) > 1 ? $" to {end:0}" : "")}{(road ? " road" : "")}"; }

    private sealed class Outer { public V at, end, way; public bool road; }

    /// <summary>The legs of a plan, read from nothing but its roads: where its outer ends lie, and where the roads that lead there are as far out as the cross says.</summary>
    private static List<Built> Legs(Drawn d)
    {
        var used = d.roads.SelectMany(r => new[] { r.from, r.to }).GroupBy(n => n).ToDictionary(g => g.Key, g => g.Count()); var found = new List<Outer>(); Func<Drawn.Road, Curved> of = r => new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]);
        foreach (var r in d.roads) foreach (bool first in new[] { true, false })
        {
            int n = first ? r.from : r.to; if (used[n] > 1 && d.nodes[n].joins == null) continue; V end = (first ? r.curve[0] : r.curve[3]).Flat - d.aim.at, way = of(r).Along(first ? 0 : 1) * (first ? -1 : 1), best = end; double far = 1e9;
            foreach (var x in d.roads.Where(x => x.track == r.track)) for (int i = 0; i <= 20; i++) { V v = of(x).At(i / 20.0).Flat - d.aim.at; double off = Math.Abs(v.Length - Leg.kFar); if (v.Length <= end.Length + 1 && off < far && Between(Degrees(v), Degrees(end)) < 60) { far = off; best = v; } }
            found.Add(new Outer { at = best, end = end, way = way, road = r.track.StartsWith("road", StringComparison.Ordinal) });
        }
        // Both directions of a road end side by side, or one of them earlier, but in the same direction.
        Func<Outer, Outer, bool> beside = (v, w) => v.end.Dot(w.end) > 0 && Between(Degrees(v.way), Degrees(w.way)) < 12 && Math.Abs(v.end.Cross(w.end)) / Math.Max(v.end.Length, w.end.Length) < 80;
        var legs = new List<List<Outer>>(); foreach (var f in found.OrderByDescending(f => f.end.Length)) { var l = legs.FirstOrDefault(x => beside(x[0], f)); if (l == null) legs.Add(l = new List<Outer>()); l.Add(f); }
        // The one that is further out says the direction better: each lies half the gap beside the line of its road.
        return legs.Select(l => new Built { way = Degrees(l.Aggregate(new V(), (s, x) => s + x.at)), end = Degrees(l.Aggregate(new V(), (s, x) => s + x.end)), road = l[0].road }).ToList();
    }

    /// <summary>Whether the cross at a place shows the legs of the plan for it. False when there is no plan to compare with.</summary>
    private static bool Same(FakeCity city, Choice c, Aim a, string what)
    {
        string told = c.Told(); var cross = new Cross().At(city, c, a, 0).Select(l => new KeyValuePair<double, bool>(Degrees(l.way), l.road)).ToList(); Check(c.Told() == told, what + ": looking changed the choice");
        var r = Ask(city, c.Ask(a, 3).ToString()); if (!(bool)r["ok"]) return false; var legs = Legs(Drawn.Of(r["plans"][0], a, c.rotation));
        bool same = cross.Count == legs.Count && legs.All(l => cross.Count(x => x.Value == l.road && Math.Min(Between(x.Key, l.way), Between(x.Key, l.end)) < kOff) == 1); Check(same, $"{what}: the cross shows {Say(cross)}, and the plan has {string.Join(", ", legs.OrderBy(l => l.way))}"); return true;
    }

    private static Choice Pick(Recipe type, bool left) { var c = new Choice { left = left }; c.Pick(type); return c; }

    internal static void Run()
    {
        foreach (var type in Solver.Recipes.Where(r => !r.drawn).Concat(new Recipe[] { null })) foreach (bool left in new[] { false, true }) Test($"cross: {type?.name ?? "Best fit"}{(left ? ", left" : "")}", () =>
        {
            int none = 0, all = 0; string name = type?.name ?? "Best fit"; Action<FakeCity, Choice, Aim, string> look = (city, c, a, what) => { all++; if (!Same(city, c, a, $"{name}{(left ? ", left" : "")}, {what}")) { none++; Console.WriteLine($"       {name}, {what}: no plan"); } };
            var land = new FakeCity { left = left };
            // On free land: turned, with other angles between the roads, and as a mirror image.
            foreach (bool flip in new[] { false, true }) foreach (double turned in new[] { 0.0, 200 }) foreach (double angle in new[] { 90.0, 75, 110 })
            {
                var c = Pick(type, left); c.rotation = turned; if (angle < c.LeastAngle || angle > c.MostAngle) continue; c.angle = angle; if (flip) c.TurnOver(null, null, false);
                look(land, c, Aim.At(land, new V(30, -20), c), $"turned {turned}, angle {angle}{(flip ? ", flipped" : "")}");
            }
            // The highway bends, each side in its own way.
            { var c = Pick(type, left); c.rotation = 40; c.Bend(false, false, 0.6); c.Bend(false, true, -0.4); look(land, c, Aim.At(land, new V(), c), "bent"); }
            // An avenue and a two-way highway that run through.
            if (type?.joins == "road") foreach (var through in new[] { Through.Avenue, Through.Single }) { var c = Pick(type, left); c.through = through; c.rotation = 40; look(land, c, Aim.At(land, new V(), c), through.ToString()); }
            // Any number of legs, two of them pulled aside.
            if (type != null && type.spokes > 0) foreach (int n in new[] { 3, 5, 6 }) foreach (bool flip in new[] { false, true })
            {
                var c = Pick(type, left); if (n < c.LeastSpokes) continue; c.rotation = 25; c.spokes = n; c.TurnSpoke(n - 1, 12); if (flip) c.TurnOver(Aim.At(land, new V(), c), null, false); look(land, c, Aim.At(land, new V(), c), $"{n} legs{(flip ? ", flipped" : "")}");
            }
            // Every shape of a Y.
            if (type != null && type.knobs.Any(k => k.name == Ends.kArms)) foreach (double arms in new[] { 25.0, 40, 70, 89, 100, 120, 134, 136, 160, 180 }) foreach (bool flip in new[] { false, true })
            {
                var c = Pick(type, left); c.rotation = 300; c.Fix(Ends.kArms, arms); if (flip) c.TurnOver(null, null, false); look(land, c, Aim.At(land, new V(), c), $"arms {arms}{(flip ? ", flipped" : "")}");
            }
            // On a highway that is there and lies aslant. The spiral takes no road that is there.
            bool alone = type?.joins == "climb"; if (!alone) foreach (bool flip in new[] { false, true }) foreach (double turned in new[] { 0.0, 180 })
            {
                var city = new FakeCity { left = left }; city.Highway(new V(-2400, -900), new V(2400, 900)); var c = Pick(type, left); c.rotation = turned; if (flip) c.TurnOver(null, null, false); var a = Aim.At(city, new V(0, 5), c); Check(a.highway != null, "no highway under the pointer"); look(city, c, a, $"on a highway, turned {turned}{(flip ? ", flipped" : "")}");
            }
            if (type?.joins != "end" && !alone)
            {
                // Two highways that cross, and a road that crosses one.
                bool road = type?.joins == "road"; var city = new FakeCity { left = left }; if (road) ToolTest.Crossed(city, "Medium Road", out _, 1200, 1200, null, 0.2); else { city.Highway(new V(0, -2400), new V(0, 2400)); city.Highway(new V(-2400, -400), new V(2400, 400)); }
                var c = Pick(type, left); var a = Aim.At(city, new V(0, 0), c); Check(road ? a.crossing != null : a.second != null, "no crossing under the pointer"); look(city, c, a, road ? "in place of a crossing with a road" : "where two highways cross");
            }
            // Where road ends have joined open ends close by.
            {
                var c = Pick(type, left); c.rotation = 40; var a = Aim.At(land, new V(), c); var r = Ask(land, c.Ask(a, 3).ToString()); if ((bool)r["ok"])
                {
                    var plan = Drawn.Of(r["plans"][0], a, c.rotation); var city = ToolTest.Around(plan, left, plan.ends.Any(h => !h.First) && Solver.Find(plan.type).joins == "road", null, 20, 0); var b = Snap.Close(city, c, plan, a); if (b != a) look(city, c, b, "joined to open ends");
                }
            }
            // Where many roads meet already.
            if (type == null || type.spokes > 0)
            {
                bool road = type?.joins == "road", three = type != null && type.name.EndsWith("three levels", StringComparison.Ordinal); var city = new FakeCity { left = left }; Func<double, string, StarTest.Leg> leg = (h, t) => new StarTest.Leg { heading = h, type = t }; string way = "Highway Oneway - 3 lanes";
                StarTest.Draw(city, new V(), three ? new[] { leg(0, way), leg(180, way), leg(90, way), leg(270, way), leg(225, way) } : road ? new[] { leg(10, way), leg(190, way), leg(80, "Medium Road"), leg(140, "Medium Road"), leg(290, "Medium Road") } : new[] { leg(0, way), leg(120, way), leg(240, way) });
                var c = Pick(type, left); var a = Aim.At(city, new V(5, 5), c); Check(a.star != null, "no star under the pointer"); look(city, c, a, "where many roads meet");
            }
            Check(none * 4 <= all + 1 /* since the road ends are short, a high one can't come down to an open end close by */, $"{name}: only {all - none} of {all} places have a plan to compare with"); Console.WriteLine($"       {name}{(left ? ", left" : "")}: {all - none} of {all} places compared");
        });
        Test("cross: every tile has a type that is compared", () => Check(Catalog.Tiles.All(t => t.Recipe == null || !t.Recipe.drawn), "a tile that is only drawn"));
    }
}
