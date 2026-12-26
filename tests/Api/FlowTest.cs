using System;
using System.Collections.Generic;
using System.Linq;
using Instachange;
using RampSolver;
using static ApiTest;

/// <summary>Tests how the junctions of one interchange work together (src/Tool/Flow.cs): one round of lights, its times, and the lanes.</summary>
internal static class FlowTest
{
    /// <summary>What has to hold for the lights and lanes of every plan.</summary>
    public static void Sound(Drawn d, Rules r, string what)
    {
        var lit = r.meetings.Where(m => m.phases != null).ToList(); Check(r.flow.groups.SelectMany(g => g.members).OrderBy(m => m.node).SequenceEqual(lit.OrderBy(m => m.node)), what + ": a junction without a round of lights, or with two");
        foreach (var g in r.flow.groups)
        {
            int n = g.stages.Count; Check(n > 1 && n <= 16, $"{what}: {n} stages"); Check(!g.stages[n - 1].linked || n > 1, what + ": linked to nothing");
            for (int k = 0; k < g.members.Count; k++) Check(Enumerable.Range(0, g.members[k].phases.Count).All(p => g.stages.Any(s => s.phase[k] == p)), $"{what}, node {g.members[k].node}: a phase that never comes");
            foreach (var s in g.stages) { Check(s.least >= 3 && s.most > s.least && s.most <= 40, $"{what}: green for {s.least} to {s.most} s"); Check(s.stretch > 0 && s.stretch <= 100 && s.cars > 0 && s.cars <= 1 && s.walks > 0 && s.walks <= 1, $"{what}: stretch {s.stretch}, cars {s.cars}, walks {s.walks}"); }
            // Whoever is let in between two junctions is let out by this stage or the next.
            foreach (var b in r.flow.m_Between.Where(b => g.members.Count > 1 && g.members.Contains(b.from) && g.members.Contains(b.to))) for (int i = 0; i < n; i++)
            {
                int f = g.members.IndexOf(b.from), t = g.members.IndexOf(b.to); if (!Enumerable.Range(0, b.from.arms.Count).Any(a => Flow.Green(b.from, b.from.phases[g.stages[i].phase[f]], a, b.out_))) continue;
                Func<int, bool> clears = q => Enumerable.Range(0, b.to.arms.Count).All(a => !b.to.may[b.into, a] || Flow.Green(b.to, b.to.phases[g.stages[q].phase[t]], b.into, a)); Check(clears(i) || g.stages[i].linked && clears((i + 1) % n) || n == 3 && i == 2 && g.stages[0].linked && clears(1), $"{what}: cars stay between the junctions after stage {i + 1}");
            }
        }
    }

    // ---- a small model of traffic ----

    /// <summary>Lights as Traffic Manager 1.0.3 runs them (TrafficLightGroupSystem), second by second.</summary>
    private sealed class Lights
    {
        public Flow.Group g; public int now, wait = 3, time, low; public int[] turns, last = new int[4]; public bool Go => wait == 0;
        public Lights(Flow.Group g) { this.g = g; turns = new int[g.stages.Count]; }
        public void Tick(int passed, Func<int, int> waiting)
        {
            last = new[] { passed, last[0], last[1], last[2] }; int n = g.stages.Count; if (wait > 0) { if (--wait == 0) { time = low = 0; for (int i = 0; i < n; i++) turns[i] = i == now ? 0 : turns[i] + 1; } return; }
            var s = g.stages[now]; time++; int aim = (int)Math.Min(255, last.Sum() / 4.0 * s.stretch); bool end = false; if (time < s.least) low = 0; else if (time >= s.most) end = true; else if (time <= aim) low = 0; else if (low < 3) low++; else end = true; if (!end) return;
            if (s.linked) now = (now + 1) % n; else { double best = -1; int at = 0; for (int i = 0; i < n; i++) { int w = waiting(i); double v = w * g.stages[i].cars * turns[i] / n + (w > 0 ? 1e6 : 0); if (v > best) { best = v; at = i; } } while (g.stages[(at + n - 1) % n].linked) at = (at + n - 1) % n; now = at; }
            wait = 3;
        }
    }

    private sealed class Queue { public double ready; public Queue<int> cars = new Queue<int>(); }

    /// <summary>An hour of cars at a pair of junctions. Returns how many got through, the mean wait in seconds, and the most that stood between the two.</summary>
    private static (int through, double wait, int between) Hour(Rules r, List<Lights> lights, double road, double ramp)
    {
        const int kTime = 3600, kDrive = 14; var random = new Random(1); int through = 0, worst = 0, count = 0; double lost = 0; var queues = new Dictionary<(Rules.Meeting m, int from, bool turn), Queue>(); var way = new List<(Rules.Meeting m, int from, int to)>(); var since = new List<int>(); var drive = new List<(int at, int car)>(); var born = new List<int>();
        Func<Rules.Meeting, int, bool, int> pick = (m, i, back) => { var to = Enumerable.Range(0, m.arms.Count).Where(j => m.may[i, j]).ToList(); var ways = to.Where(j => !m.arms[j].Two).ToList(); if (back && to.Any(j => m.arms[j].Two)) return to.First(j => m.arms[j].Two); return ways.Count > 0 && ways.Count < to.Count && random.NextDouble() > 0.3 ? to.First(j => m.arms[j].Two) : to[random.Next(to.Count)]; };
        Action<int, int> join = (car, t) => { var (m, i, j) = way[car]; bool turn = Flow.Turns(m, i).Contains(j) && m.arms[i].lanes > 1; if (!queues.TryGetValue((m, i, turn), out var q)) queues[(m, i, turn)] = q = new Queue(); q.cars.Enqueue(car); since[car] = t; };
        var between = r.flow.m_Between; var members = lights.SelectMany(l => l.g.members).ToList();
        for (int t = 0; t < kTime; t++)
        {
            foreach (var m in members) for (int i = 0; i < m.arms.Count; i++) if (m.arms[i].comes && !between.Any(b => b.to == m && b.into == i) && random.NextDouble() < (m.arms[i].Two ? road : ramp)) { way.Add((m, i, pick(m, i, false))); since.Add(t); born.Add(t); join(way.Count - 1, t); }
            foreach (var x in drive.Where(x => x.at == t).ToList()) join(x.car, t); drive.RemoveAll(x => x.at <= t);
            foreach (var l in lights)
            {
                int passed = 0; if (l.Go) for (int k = 0; k < l.g.members.Count; k++)
                {
                    var m = l.g.members[k]; var p = m.phases[l.g.stages[l.now].phase[k]];
                    foreach (var q in queues.Where(q => q.Key.m == m)) { if (q.Value.cars.Count == 0) continue; int lanes = Flow.Lanes(m, q.Key.from, way[q.Value.cars.Peek()].to); q.Value.ready = l.time < 2 ? 0 : Math.Min(lanes, q.Value.ready + 0.5 * lanes);
                        while (q.Value.ready >= 1 && q.Value.cars.Count > 0)
                        {
                            int car = q.Value.cars.Peek(); var (_, i, j) = way[car]; if (!Flow.Green(m, p, i, j)) break; var b = between.FirstOrDefault(x => x.from == m && x.out_ == j);
                            if (b != null && queues.Where(x => x.Key.m == b.to && x.Key.from == b.into).Sum(x => x.Value.cars.Count) >= (b.length - 20) / 8 * b.to.arms[b.into].lanes) break; // full
                            q.Value.cars.Dequeue(); q.Value.ready--; passed++; lost += t - since[car]; if (b == null) { through++; continue; } way[car] = (b.to, b.into, pick(b.to, b.into, !m.arms[i].Two)); drive.Add((t + (int)(b.length / kDrive), car));
                        } }
                }
                l.Tick(passed, s => { int w = 0; for (int k = 0; k < l.g.members.Count; k++) { var m = l.g.members[k]; var p = m.phases[l.g.stages[s].phase[k]]; foreach (var q in queues.Where(q => q.Key.m == m && q.Value.cars.Count > 0)) { int to = way[q.Value.cars.Peek()].to; if (Flow.Green(m, p, q.Key.from, to)) w += Math.Min(q.Value.cars.Count, Flow.Lanes(m, q.Key.from, to)); } } return w; });
            }
            worst = Math.Max(worst, between.Sum(b => queues.Where(x => x.Key.m == b.to && x.Key.from == b.into).Sum(x => x.Value.cars.Count))); count = way.Count;
        }
        lost += queues.Values.SelectMany(q => q.cars).Sum(c => kTime - since[c]); return (through, lost / Math.Max(1, count), worst);
    }

    /// <summary>The phases as they were: each junction for itself, with the times that Traffic Manager gives a new phase.</summary>
    private static Lights Usual(Rules.Meeting m) { var g = Flow.Alone(m); foreach (var s in g.stages) { s.least = 3; s.most = 255; s.stretch = s.cars = s.walks = 1; } return new Lights(g); }

    private static string Say((int through, double wait, int between) x) => FormattableString.Invariant($"{x.through} through, {x.wait:0} s, {x.between} between");

    private static (int through, double wait, int between)[] Compare(string name, double road, double ramp, int lanes = 2, bool left = false)
    {
        var city = new FakeCity { left = left }; var r = Rules.Of(RulesTest.Plan(city, Solver.Recipes.First(x => x.name == name), 90, c => c.roadLanes = lanes), city.Type, left); var all = r.flow.groups.SelectMany(g => g.members).ToList();
        return new[] { Hour(r, all.Select(Usual).ToList(), road, ramp), Hour(r, all.Select(m => new Lights(Flow.Alone(m))).ToList(), road, ramp), Hour(r, r.flow.groups.Select(g => new Lights(g)).ToList(), road, ramp) };
    }

    /// <summary>What "tests/api.sh flow" shows: the model with the usual phases of Traffic Manager, with times that fit the lanes, and with linked junctions.</summary>
    public static void Print()
    {
        foreach (var (name, lanes) in new[] { ("Diamond", 1), ("Diamond", 2), ("Diamond", 3), ("Partial cloverleaf B", 2), ("Partial cloverleaf A, two ramps a side", 2), ("Folded diamond", 2), ("Single point (SPUI)", 2) }) foreach (var (road, ramp) in new[] { (0.1, 0.05), (0.2, 0.1), (0.3, 0.15) })
        { var x = Compare(name, road, ramp, lanes); Console.WriteLine($"{name}, {lanes} lanes, {road * 3600:0} cars an hour from each side and {ramp * 3600:0} on each ramp: usual {Say(x[0])}; own times {Say(x[1])}; as built {Say(x[2])}"); }
    }

    public static void Run()
    {
        Test("flow: which junctions are linked", () =>
        {
            foreach (bool left in new[] { false, true }) foreach (var (name, groups, members, stages) in new[] { ("Diamond", 1, 2, 3), ("Partial cloverleaf B", 2, 1, 3), ("Folded diamond", 2, 1, 3), ("Single point (SPUI)", 1, 1, 3) })
            {
                var city = new FakeCity { left = left }; var r = Rules.Of(RulesTest.Plan(city, Solver.Recipes.First(x => x.name == name)), city.Type, left); string what = name + (left ? ", on the left" : "");
                Check(r.flow.groups.Count == groups && r.flow.groups.All(g => g.members.Count == members && g.stages.Count == stages), what + ": other rounds of lights"); if (name == "Diamond") Check(string.Join(" ", r.flow.groups[0].stages.Select(s => string.Join("", s.phase) + (s.linked ? ">" : ""))) == "00> 11 22", what + ": other order");
            }
        });

        Test("flow: a diamond in the model", () =>
        {
            foreach (bool left in new[] { false, true }) { var x = Compare("Diamond", 0.3, 0.15, 2, left); string all = string.Join("; ", x.Select(Say)); Check(x[2].through > x[0].through * 1.5 && x[2].wait < x[0].wait / 3, "not better than the usual phases: " + all); Check(x[2].through > x[1].through && x[2].wait < x[1].wait && x[2].between < x[1].between, "linking does not help: " + all); }
        });

        Test("flow: lanes", () => { foreach (bool left in new[] { false, true })
        {
            var city = new FakeCity { left = left }; var r = Rules.Of(RulesTest.Plan(city, Solver.Recipes.First(x => x.name == "Diamond")), city.Type, left); string side = left ? "on the left: " : "";
            foreach (var m in r.meetings.Where(m => m.phases != null))
            {
                int n = m.arms.Count, off = m.arms.FindIndex(a => !a.Two && a.comes), on = m.arms.FindIndex(a => !a.Two && a.goes), inner = Enumerable.Range(0, n).First(i => r.flow.Apart(m, i)), outer = Enumerable.Range(0, n).First(i => m.arms[i].Two && i != inner);
                Check(r.flow.Kept(m, inner) == 1 && r.flow.Kept(m, outer) == 0, side + "lanes kept for the turn"); int[] comes = m.arms.Select(a => a.comes ? a.lanes : 0).ToArray(), goes = m.arms.Select(a => a.goes ? a.lanes : 0).ToArray(); int middle = left ? 1 : 0, edge = 1 - middle;
                Func<int, int, int, int, Rules.Link> l = (a, b, c, e) => new Rules.Link(a, b, c, e); var tidy = new List<Rules.Link> { l(outer, 0, inner, 0), l(outer, 1, inner, 1), l(outer, edge, on, 0), l(inner, 0, outer, 0), l(inner, 1, outer, 1), l(inner, middle, on, 0), l(off, 0, inner, middle), l(off, 0, outer, edge) };
                Func<IList<Rules.Link>, List<Rules.Link>> sort = x => Flow.Sort(x, m.arms, comes, goes, Enumerable.Range(0, n).Select(i => r.flow.Apart(m, i)).ToArray(), Enumerable.Range(0, n).Select(i => r.flow.Kept(m, i)).ToArray(), left);
                var got = sort(tidy); var want = tidy.Where(x => !x.Equals(l(inner, middle, outer, middle)) && !x.Equals(l(off, 0, inner, middle))).Concat(new[] { l(off, 0, inner, edge) }).ToList();
                Check(got != null && got.Count == want.Count && want.All(got.Contains), side + "lanes: " + (got == null ? "nothing changed" : string.Join(" ", got))); if (got != null) Check(sort(got) == null, side + "changed again what is sorted");
            }
        } });
    }
}
