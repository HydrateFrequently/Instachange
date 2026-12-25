using System;
using System.Diagnostics;
using System.Linq;
using RampSolver;

/// <summary>
/// The shortest way from a question to roads, as a player tool would use the solver. Run it with tests/example.sh. It also says how long each step
/// takes on this computer. Nothing here is checked: that is what tests/SolverTest.cs is for.
/// </summary>
internal static class Example
{
    private static Site Place(double angle)
    {
        double north = Math.PI / 2, turn = angle * Math.PI / 180;
        return new Site
        {
            a = Highway.Bent("A", new V(0, 0), north),                    // through the crossing, straight, 3 lanes, 24 m between the directions
            b = Highway.Bent("B", new V(0, 0), north - turn),             // the second one, turned clockwise from the first
            land = v => 500 + 3 * Math.Sin(v.x / 300),                    // heights of the ground: the real terrain in the game
            tries = 120
        };
    }

    private static void Main()
    {
        // 1. The best of all types that fit here. seen gets each better plan while it looks, on a thread of the solver; stop ends it early.
        var site = Place(90); string wrong = Settings.Set(site, "loop_radius", new[] { 55.0, 70 }); if (wrong != null) throw new Exception(wrong);
        var watch = Stopwatch.StartNew(); double first = 0;
        var found = Solver.Choose(site, "cross", null, p => { if (first == 0) first = watch.Elapsed.TotalSeconds; }, () => watch.Elapsed.TotalSeconds > 40);
        Console.WriteLine($"all types: first plan after {first:0.00} s, done after {watch.Elapsed.TotalSeconds:0.0} s, {Environment.ProcessorCount} processors");
        foreach (var f in found) Console.WriteLine($"  {f.Key.name}: " + (f.Value.Best == null ? "no, " + f.Value.Why : $"{f.Value.Best.Size.x:0} x {f.Value.Best.Size.z:0} m, {f.Value.Best.Top:0} m high, score {f.Value.Best.score:0.0}"));

        // 2. The plan becomes roads. Trim first: the highways are worked out far longer than the interchange needs. Both steps change the plan.
        var plan = found[0].Value.Best; watch.Restart(); plan.Trim(60); var cut = new Pieces(plan);
        Console.WriteLine($"{found[0].Key.name} as roads in {watch.Elapsed.TotalMilliseconds:0} ms: {cut.bits.Count} roads, {cut.nodes.Count} nodes, {PostList.Of(cut).Count(p => p.room < 0)} pillars on a road");
        foreach (var b in cut.bits.Take(3)) Console.WriteLine($"  {b.track}, {b.lanes} lanes, node {b.from} to {b.to}, {b.length:0} m, from {b.a.Flat} at {b.a.y:0.0} m to {b.d.Flat} at {b.d.y:0.0} m");

        // 3. As when somebody drags it: one type, turned a little at a time, with the values of the last plan and only a few tries.
        var type = found[0].Key; var last = plan; int fits = 0, steps = 0; double longest = 0; watch.Restart();
        for (double angle = 90; angle >= 70; angle -= 2)
        {
            var next = Place(angle); next.tries = 1; foreach (var u in last.used) next.given[u.Key] = new[] { u.Value };
            double was = watch.Elapsed.TotalMilliseconds; var a = Solver.Run(next, type); if (a.Best != null) { fits++; last = a.Best; }
            longest = Math.Max(longest, watch.Elapsed.TotalMilliseconds - was); steps++;
        }
        Console.WriteLine($"turned in {steps} steps with the same values: {fits} fit, {watch.Elapsed.TotalMilliseconds / steps:0} ms a step, {longest:0} ms at most");
    }
}
