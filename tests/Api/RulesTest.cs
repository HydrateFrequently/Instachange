using System;
using System.Collections.Generic;
using System.Linq;
using Instachange;
using RampSolver;
using static ApiTest;

/// <summary>Tests the traffic rules that go with a plan (src/Tool/Rules.cs): for every type, on both sides of traffic.</summary>
internal static class RulesTest
{
    internal static Drawn Plan(FakeCity city, Recipe type, double angle = 90, Action<Choice> with = null)
    {
        var c = new Choice { left = city.left }; c.Pick(type); c.angle = Math.Max(c.LeastAngle, Math.Min(c.MostAngle, angle)); with?.Invoke(c); var aim = Aim.At(city, new V(0, 0), c); var r = Ask(city, c.Ask(aim, 12).ToString());
        Check((bool)r["ok"], $"{type.name}: no plan. {Said(r)}"); return (bool)r["ok"] ? Drawn.Of(r["plans"][0], aim, c.rotation) : null;
    }

    public static void Print() { foreach (var t in Solver.Recipes.Where(r => !r.drawn)) { var city = new FakeCity(); var d = Plan(city, t); if (d == null) continue; Console.WriteLine("\n== " + t.name); foreach (string l in Movements.Of(d, Rules.Of(d, city.Type, false))) Console.WriteLine(l); } }

    /// <summary>What has to hold at every junction of every type.</summary>
    internal static void Sound(FakeCity city, Drawn d, string what)
    {
        var r = Rules.Of(d, city.Type, city.left); int n = d.nodes.Count, away = city.left ? -1 : 1; var reached = r.Reached(); Check(reached.Count > 0, what + ": leads nowhere");
        // Every way that is there without any rule, except turning round, also into the other direction's ramp, and changing from ramp to ramp, is still there.
        var free = Rules.Of(d, city.Type, city.left); foreach (var m in free.meetings) for (int i = 0; i < m.arms.Count; i++) for (int j = 0; j < m.arms.Count; j++) m.may[i, j] = m.arms[i].comes && m.arms[j].goes && i != j && !(m.arms[i].Ramp && m.arms[j].Ramp && m.arms.Any(a => a.Two)) && !(m.arms[i].Main && m.arms[j].Main && m.arms[i].track != m.arms[j].track) && !Rules.Against(m.arms[i], m.arms[j]);
        Check(free.Reached().SetEquals(reached), $"{what}: lost {string.Join(", ", free.Reached().Except(reached))}");
        foreach (var m in r.meetings)
        {
            string at = $"{what}, node {m.node}"; int k = m.arms.Count; bool lit = d.lights.Contains(m.node);
            for (int i = 0; i < k; i++)
            {
                var a = m.arms[i]; if (k > 1 && a.comes && m.arms.Any(b => b != a && b.goes)) Check(Enumerable.Range(0, k).Any(j => m.may[i, j]), $"{at}: {a.track} leads nowhere");
                if (k > 1 && a.goes && m.arms.Any(b => b != a && b.comes)) Check(Enumerable.Range(0, k).Any(j => m.may[j, i]), $"{at}: nobody gets to {a.track}"); Check(!m.may[i, i], at + ": turns round");
                for (int j = 0; j < k; j++) if (m.may[i, j] && m.Junction && a.road >= 0 && m.arms[j].road >= 0)
                {
                    var b = m.arms[j]; double turn = Rules.Angle(a, b) * away; var kind = Rules.Kind(Rules.Angle(a, b)); var ban = (a.starts ? r.banFrom[a.road] : r.banTo[a.road]) | (Rules.Turn)((a.starts == city.left ? d.roads[a.road].right : d.roads[a.road].left) & 7); /* those of the plan too, both are built */ Check((kind & ban) == 0, $"{at}: forbids {a.track} to {b.track}");
                    // As the game sees it, from where one ends to where the other begins: at a single point a ramp lies 10 m beside the road, and that is a turn although both go the same way.
                    var h = a.way * -1; Func<Rules.Arm, V> end = x => { var c = d.roads[x.road].curve; return (x.starts ? c[0] : c[3]).Flat; }; double aside = h.Cross(end(b) - end(a)); if (Math.Abs(turn) < 21 && Math.Abs(aside) > 8) Check((ban & (a.Two ? aside > 0 ? Rules.Turn.Left : Rules.Turn.Right : Rules.Turn.Left | Rules.Turn.Right /* a ramp ends beside the road's end: then it can be a turn round to either side */)) == 0, $"{at}: forbids {a.track} to {b.track}, {Math.Abs(aside):0} m to the side");
                    // A ramp for right turns is for right turns, and one for left turns for the others.
                    if (a.track.Contains(" right ") || b.track.Contains(" right ")) Check(a.Two && b.Two || turn < 0, $"{at}: {a.track} to {b.track} turns by {turn:0}");
                    if (a.track.Contains(" left ") || b.track.Contains(" left ")) Check(a.Two && b.Two || turn > -21, $"{at}: {a.track} to {b.track} turns by {turn:0}"); Check(!(a.Ramp && b.Ramp && m.arms.Any(x => x.Two)), $"{at}: from ramp to ramp");
                }
            }
            Check(!lit || m.gives.All(g => g == Rules.Way.None), at + ": a sign at traffic lights"); Check(m.gives.All(g => g == Rules.Way.None) || m.gives.Contains(Rules.Way.First) && m.gives.Any(g => g > Rules.Way.First), at + ": signs without sense");
            // Without traffic lights nothing may cross: a ring needs none anywhere, a junction with a ramp that turns across the road keeps those of the game.
            bool ring = m.arms.Any(a => a.Ring), road = m.arms.Any(a => a.road >= 0 && !city.Type(d.roads[a.road].prefab).highway); if (k > 2 && ring && road) Check(m.calm, at + ": lights at a ring"); if (m.calm) Check(!lit && !m.lamps && m.phases == null && (ring || !Enumerable.Range(0, k).Any(i => Enumerable.Range(0, k).Any(j => m.may[i, j] && m.arms[i].Two != m.arms[j].Two && Rules.Angle(m.arms[i], m.arms[j]) * away > 27))), at + ": needs its lights");
            if (m.phases == null) continue; Check(m.phases.Count > 1 && m.phases.Count <= 16, at + ": phases"); for (int i = 0; i < k; i++) { Check(!m.arms[i].comes || m.phases.Any(p => p.go[i] == (Rules.Turn)7) || m.arms[i].Two && m.phases.Any(p => p.go[i] != 0), $"{at}: {m.arms[i].track} never gets green"); Check(m.phases.Any(p => p.walk[i]), $"{at}: nobody ever crosses {m.arms[i].track}"); }
            foreach (var p in m.phases) for (int i = 0; i < k; i++) for (int j = 0; j < k; j++) if (i != j && m.arms[i].Two && m.arms[j].Two && p.go[i] != 0 && p.go[j] != 0) Check(p.go[i] != (Rules.Turn)7 && p.go[j] != (Rules.Turn)7, at + ": both directions have green while one turns across the other");
        }
        for (int i = 0; i < d.roads.Count; i++) Check(r.speeds[i] == 0 || r.speeds[i] >= 30 && r.speeds[i] % 10 == 0, what + ": speed " + r.speeds[i]);
        FlowTest.Sound(d, r, what);
    }

    public static void Run()
    {
        foreach (var t in Solver.Recipes.Where(r => !r.drawn)) Test("rules: " + t.name, () =>
        {
            foreach (bool left in new[] { false, true })
            {
                string side = t.name + (left ? ", on the left" : ""); var city = new FakeCity { left = left }; foreach (double angle in new[] { 90.0, 60, 115 }) { var d = Plan(city, t, angle); if (d != null) Sound(city, d, $"{side}, {angle} degrees"); }
                if (t.joins != "road") continue; foreach (var kind in new[] { Through.Single, Through.Avenue }) { var d = Plan(city, t, 90, c => c.through = kind); if (d != null) Sound(city, d, $"{side}, {kind}"); }
            }
        });

        // Settings that give a type other roads or other lanes.
        foreach (var t in Solver.Recipes.Where(r => !r.drawn)) Test("rules: options, " + t.name, () =>
        {
            foreach (bool left in new[] { false, true })
            {
                var city = new FakeCity { left = left }; Action<string, double> with = (name, v) => { if (Sheet.Find(t, name) == null) return; var d = Plan(city, t, 90, c => c.Fix(name, v)); if (d != null) Sound(city, d, $"{t.name}{(left ? ", on the left" : "")}, {name} {v:0}"); };
                with("ramp_lanes", 2); with("lane_drop", 1); if (t.knobs.Any(k => k.name == "roundabouts")) foreach (int v in new[] { 1, 2, 3 }) with("roundabouts", v); if (t.knobs.Any(k => k.name == "open_corner")) foreach (int v in new[] { 1, 2, 3, 4 }) with("open_corner", v);
            }
        });

        // Seen in the log of 0.2.0 on 29 December 2026: "lanes at 0 junctions, right of way at 0" for a Trumpet with 64 roads.
        Test("rules: a Trumpet needs none on highways of two one-way roads", () =>
        {
            var type = Solver.Recipes.First(r => r.name == "Trumpet"); Func<FakeCity, Rules> on = c => { var d = Plan(c, type); return d == null ? null : Rules.Of(d, c.Type, c.left); };
            var free = new FakeCity(); var a = on(free); var there = new FakeCity(); there.Highway(new V(-1500, 0), new V(1500, 0)); var b = on(there); var one = new FakeCity(); one.Road("Highway Twoway - 2 lanes", Enumerable.Range(-15, 31).Select(i => new P(new V(i * 100, 0), 500)).ToArray()); var c2 = on(one);
            Func<Rules, string> count = r => $"{r.meetings.Count(m => m.Junction)} with a two-way road, {r.meetings.Count(m => m.gives.Any(g => g != Rules.Way.None))} where somebody gives way"; Console.WriteLine($"  free land: {count(a)}\n  a highway there: {count(b)}\n  a two-way highway there: {count(c2)}");
            Check(!a.meetings.Any(m => m.Needs), "rules on free land: " + count(a)); Check(!b.meetings.Any(m => m.Needs), "rules on a highway: " + count(b)); Check(c2.meetings.Any(m => m.Junction) && c2.meetings.Any(m => m.gives.Contains(Rules.Way.Yield)), "none on a two-way highway: " + count(c2));
        });

        // The last merge can lie a few metres before the end of the highway. Both ends of that rest are one node, and the rules can't be made for a road from a node to itself.
        Test("rules: a highway that ends right behind its last merge", () =>
        {
            var city = new FakeCity(); int plans = 0;
            for (int by = -4; by <= 4; by++)
            {
                string q = "{'junction':'highway_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'type':'=Turbine','nearest':false,'settings':{'outer_radius':255.729,'sweep_size':200.5,'sweep_size@left4':226.7,'outer_run@right4':1434.0776,'pull_at@left4':0.4942,'pull_aside@left4':127.7,'outer_distance@right2':" + (604.63795 + by) + ",'outer_distance@right4':" + (602.83795 + by) + "}}";
                var r = Ask(city, q.Replace('\'', '"')); if (!(bool)r["ok"]) continue; Whole(city, r, $"{by} m", false); var c = new Choice(); c.Pick(Solver.Recipes.First(t => t.name == "Turbine")); var aim = Aim.At(city, new V(0, 0), c);
                foreach (var p in r["plans"]) { plans++; try { Check(Rules.Of(Drawn.Of(p, aim, c.rotation), city.Type, false).Reached().Count > 0, $"{by} m: leads nowhere"); } catch (Exception e) { Check(false, $"{by} m: {e.GetType().Name}"); } }
            }
            Check(plans > 0, "no plan to look at");
        });

        Test("rules: a junction cleaned up by hand", () =>
        {
            // Where the right turns of a single point meet the road. The road has two lanes each way; seen from the road in the south, the way out is on the right.
            var city = new FakeCity(); var d = Plan(city, Solver.Recipes.First(r => r.name.StartsWith("Single point"))); if (d == null) return; var r = Rules.Of(d, city.Type, false);
            var m = r.meetings.Where(x => x.Junction && x.arms.Any(a => a.track.StartsWith("off right")) && x.arms.Count(a => a.Two) == 2).First(); int off = m.arms.FindIndex(a => a.track.StartsWith("off right")), on = m.arms.FindIndex(a => a.track.StartsWith("on right"));
            int outer = Enumerable.Range(0, 4).First(i => m.arms[i].Two && m.may[i, on]), inner = Enumerable.Range(0, 4).First(i => m.arms[i].Two && i != outer); Check(m.may[off, outer] && !m.may[off, inner] && !m.may[off, on] && !m.may[inner, on], "who may go where");
            var comes = new int[4]; var goes = new int[4]; comes[off] = goes[on] = 1; comes[inner] = goes[inner] = comes[outer] = goes[outer] = 2;
            Func<int, int, int, int, bool, Rules.Link> l = (a, b, c, e, rare) => new Rules.Link(a, b, c, e, rare);
            var game = new List<Rules.Link> { l(outer, 0, inner, 0, false), l(outer, 1, inner, 1, false), l(inner, 0, outer, 0, false), l(inner, 1, outer, 1, false), // straight on
                l(outer, 1, on, 0, false), l(inner, 0, on, 0, false), l(off, 0, outer, 1, false), l(off, 0, outer, 0, true), l(off, 0, inner, 0, false), l(off, 0, on, 0, false), // the ramps
                l(outer, 0, outer, 0, true), l(inner, 0, inner, 0, true), l(outer, 0, outer, 1, true) }; // turning round
            var tidy = Rules.Tidy(game, m.arms, (i, j) => m.may[i, j], comes, goes); var want = new List<Rules.Link> { game[0], game[1], game[2], game[3], game[4], game[6] };
            Check(tidy != null && tidy.Count == want.Count && want.All(tidy.Contains), "lanes: " + (tidy == null ? "nothing changed" : string.Join(" ", tidy))); Check(Rules.Tidy(tidy, m.arms, (i, j) => m.may[i, j], comes, goes) == null, "changed again what is tidy");
            // A lane that the game keeps for a turn that is not meant goes straight on.
            var kept = Rules.Tidy(new List<Rules.Link> { l(inner, 0, on, 0, false), l(inner, 1, outer, 1, false) }, m.arms, (i, j) => m.may[i, j], comes, goes); Check(kept != null && kept.Contains(l(inner, 0, outer, 0, false)), "a lane that led only to a turn that is not meant");
            // The game calls a sharp turn, as from the road back onto a loop, turning round, and that is a rare way for it. It stays when no other lane leads there, also beside the traffic from the other direction.
            var loop = Rules.Tidy(new List<Rules.Link> { l(outer, 0, inner, 0, false), l(outer, 1, on, 0, false), l(inner, 0, outer, 0, false), l(inner, 0, on, 0, true) }, m.arms, (i, j) => i != j && i != on, comes, goes);
            Check(loop != null && loop.Contains(l(inner, 0, on, 0, false)) && loop.Contains(l(outer, 1, on, 0, false)), "the only lane of a sharp turn that is meant: " + (loop == null ? "nothing changed" : string.Join(" ", loop)));
            // Two lanes that may both turn into either of two keep beside each other.
            comes[off] = 2; var pair = Rules.Tidy((from a in new[] { 0, 1 } from b in new[] { 0, 1 } select l(off, a, outer, b, false)).ToList(), m.arms, (i, j) => m.may[i, j], comes, goes); Check(pair != null && pair.Count == 2 && pair.Contains(l(off, 0, outer, 0, false)) && pair.Contains(l(off, 1, outer, 1, false)), "two lanes that turn side by side");
        });

        Test("rules: off a ring from the outer lane", () => { foreach (bool left in new[] { false, true })
        {
            var city = new FakeCity { left = left }; var d = Plan(city, Solver.Recipes.First(r => r.name == "Double roundabout")); if (d == null) return; var m = Rules.Of(d, city.Type, left).meetings.First(x => x.Junction && x.arms.Any(a => a.Ring && a.lanes == 2)); int n = m.arms.Count;
            int[] comes = m.arms.Select(a => a.comes ? a.lanes : 0).ToArray(), goes = m.arms.Select(a => a.goes ? a.lanes : 0).ToArray(); var game = (from i in Enumerable.Range(0, n) from j in Enumerable.Range(0, n) from a in Enumerable.Range(0, comes[i]) from b in Enumerable.Range(0, goes[j]) select new Rules.Link(i, a, j, b)).ToList();
            var tidy = Rules.Tidy(game, m.arms, (i, j) => m.may[i, j], comes, goes); var off = tidy.Where(l => m.arms[l.from].Ring && m.arms[l.to].Two).ToList(); int outer = left ? 0 : 1; Check(off.Count == 1 && off[0].lane == outer && off[0].into == (left ? 0 : goes[off[0].to] - 1), "off the ring: " + string.Join(" ", off));
            Check(Enumerable.Range(0, n).All(i => Enumerable.Range(0, comes[i]).All(k => tidy.Any(l => l.from == i && l.lane == k))), "a lane that leads nowhere"); Check(tidy.Count(l => m.arms[l.from].Two) == 2, "onto the ring");
        } });

        Test("rules: crosswalks of a diverging diamond", () =>
        {
            foreach (var t in Solver.Recipes.Where(r => !r.drawn)) foreach (bool left in new[] { false, true })
            {
                bool swaps = t.name == "Diverging diamond"; if (left && !swaps) continue;
                foreach (double angle in swaps ? new[] { 90.0, 60, 115 } : new[] { 90.0 }) foreach (int lanes in swaps ? new[] { 1, 2, 3 } : new[] { 2 })
                {
                    string what = $"{t.name}{(left ? ", on the left" : "")}, {angle} degrees, {lanes} lanes"; var city = new FakeCity { left = left }; var d = Plan(city, t, angle, c => { if (swaps) c.roadLanes = lanes; }); if (d == null) continue;
                    var bare = Crosswalks.Without(d, city.Type); Check(bare != null == swaps, what + ": crosswalks go"); if (bare == null) continue; int crossed = 0, parted = 0, off = 0, on = 0;
                    var r = Rules.Of(d, city.Type, left);
                    foreach (var m in r.meetings)
                    {
                        Func<Rules.Arm, bool> gone = a => (bare[a.road] & (a.starts ? Crosswalks.Ends.Start : Crosswalks.Ends.End)) != 0; var arms = m.arms.Where(a => a.road >= 0).ToList(); if (arms.Count < 3) { Check(!arms.Any(gone), $"{what}, node {m.node}: nothing to take away"); continue; }
                        if (!arms.Any(a => a.Street)) { Check(!arms.Any(gone), $"{what}, node {m.node}: a highway"); continue; } Check(arms.Where(a => !a.Ramp).All(gone), $"{what}, node {m.node}: one across the road stays");
                        var ramp = arms.FirstOrDefault(a => a.Ramp); if (m.Crosses) crossed++; else if (ramp == null) parted++; else if (ramp.comes) { off++; Check(!gone(ramp), $"{what}, node {m.node}: the one over the ramp goes"); } else { on++; Check(gone(ramp), $"{what}, node {m.node}: one alone brings traffic lights"); }
                    }
                    Check(crossed == 2 && parted == 2 && off == 4 && on == 4, $"{what}: {crossed} crossings, {parted} where it parts, {off} ramps that come and {on} that leave");
                }
            }
        });

        Test("rules: bends", () => { Check(Rules.Fast(60) == 40 && Rules.Fast(130) == 60 && Rules.Fast(10) == 30, "speeds"); Check(Rules.Slower(60, 80) && !Rules.Slower(80, 80) && !Rules.Slower(0, 80), "signs"); });
    }
}
