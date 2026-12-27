using System;
using System.Collections.Generic;
using System.Linq;
using Instachange;
using RampSolver;

/// <summary>The chains of changes that the test in the game makes (src/Test/Edits.cs), with the real tool outside the game. Arguments: how the type's name begins or "all", the first number, how many chains, changes in each, how rough the land is in metres.</summary>
internal static class Chains
{
    /// <summary>Player.Rest looks on for about so many seconds after nothing changes any more.</summary>
    private const double kCalm = 0.15;

    public static int Run(string[] args)
    {
        string only = args.Length > 1 ? args[1] : "all"; int seed = args.Length > 2 ? int.Parse(args[2]) : 1, chains = args.Length > 3 ? int.Parse(args[3]) : 1, count = args.Length > 4 ? int.Parse(args[4]) : 14; double rough = args.Length > 5 ? double.Parse(args[5], System.Globalization.CultureInfo.InvariantCulture) : 0; int wrong = 0, did = 0, red = 0;
        foreach (var type in Solver.Recipes.Where(r => !r.drawn && Catalog.Of(r.name) != null && (only == "all" || r.name.StartsWith(only, StringComparison.Ordinal)))) for (int n = 0; n < chains; n++)
        {
            var p = new Player(Play.Land(rough, seed + n)); var tool = p.tool; tool.Set("reset", 1); p.Pick(type.name); if (!p.Place(new V(0, 0))) { Console.WriteLine($"      {type.name}, {seed + n}: not placed"); continue; }
            var edits = new Edits(seed + n); Func<bool, Edits.State> state = rests => new Edits.State { plan = tool.Plan, told = p.Choice.Told(), refused = tool.Refused?.said ?? tool.Refused?.title, good = p.Good, placed = tool.Placed, rests = rests, steps = p.Get<Steps>("m_Steps").Count }; var first = state(true); var now = first; int here = 0;
            for (int i = 0; i < count; i++)
            {
                p.See(tool.Target.at); p.Run(12); var e = edits.Next(now, p.Points(), p.Arrows(), p.Choice, tool.Target); if (e == null) continue; bool done = true; if (e.Pulls) done = p.Pull(e.handle, e.by, e.seconds, e.alone); else if (e.kind == "arrow") done = p.Arrow(e.arrow); else tool.Set(e.name, e.value); if (!done) continue;
                double from = UnityEngine.Time.realtimeSinceStartup; bool rested = p.Rest(); double took = Math.Max(0, UnityEngine.Time.realtimeSinceStartup - from - kCalm); var next = state(rested); string bad = edits.After(e, now, next, p.Choice, took); did++; here++; foreach (string t in p.Trouble()) bad = (bad == null ? "" : bad + "; ") + t; if (bad != null) { wrong++; Console.WriteLine($"WRONG {type.name}, {seed + n}, change {i + 1}: {bad}\n      {edits.Did}"); } now = next; if (!rested || !tool.Placed) break;
            }
            string slow = edits.Slower(); if (slow != null) { wrong++; Console.WriteLine($"WRONG {type.name}, {seed + n}: {slow}"); }
            for (int i = 0; i < 100 && tool.Placed && tool.Undoes == "step"; i++) { tool.Set("undo", 1); p.Run(2); } var back = Edits.Back(first, state(p.Rest())); if (back.Count > 0) { wrong++; Console.WriteLine($"WRONG {type.name}, {seed + n}, all taken back: {string.Join("; ", back)}\n      {edits.Did}"); } red += edits.Red; Console.WriteLine($"      {type.name}, {seed + n}: {here} changes, {edits.Red} did not fit, {edits.Pulls}");
        }
        Console.WriteLine($"{did} changes, {red} did not fit, {wrong} wrong"); return wrong == 0 ? 0 : 1;
    }
}
