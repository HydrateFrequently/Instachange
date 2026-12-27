using System;
using System.Collections.Generic;
using System.Linq;
using Instachange;
using RampSolver;

/// <summary>What the long sessions have found, each as a short story of its own that fails without its fix.</summary>
internal static class Checks
{
    public static int Run()
    {
        int wrong = 0; foreach (var c in new (string name, Func<string> run)[] { ("an interchange that the search only came near to comes back too", Near), ("the end of a road over a two-way highway can be pulled aside", Aside) })
        {
            string said; try { said = c.run(); } catch (Exception e) { said = e.ToString(); } Console.WriteLine((said == null ? "ok    " : "WRONG ") + c.name + (said == null ? "" : ": " + said)); if (said != null) wrong++;
        }
        return wrong;
    }

    /// <summary>On uneven land the search may find nothing that fits, and the game takes what came nearest. After another change Undo has to bring that back, and the map may not stay empty.</summary>
    private static string Near()
    {
        int met = 0; for (int seed = 21; seed < 25 && met < 2; seed++)
        {
            var p = new Player(Play.Land(12, seed)); p.tool.Set("reset", 1); p.Pick("Evenly split Y"); if (!p.Place(new V(0, 0))) continue;
            p.tool.Set("fix:least_ramp_radius", 300); p.Rest(); if (!p.Good || p.Get<Trials>("m_Trials").Plans.Count > 0) continue; met++; string was = p.tool.Plan.key;
            p.tool.Set("flip", 1); p.Rest(); p.tool.Set("undo", 1); p.Rest(); if (!p.Good) return $"land {seed}: nothing came back"; if (p.tool.Plan.key != was) return $"land {seed}: another shape came back";
        }
        return met == 0 ? "never came to it" : null;
    }

    /// <summary>One end that is pulled aside bends its road, and the line in the middle of a two-way highway can have one place more there than its two sides.</summary>
    private static string Aside()
    {
        int pulled = 0; foreach (var (angle, end, by) in new[] { (87.0, "B_behind", new V(-34, -181)), (66.8, "B_behind", new V(-211, -79)), (121.6, "B_ahead", new V(128, -175)), (87.0, "B_ahead", new V(34, 181)) })
        {
            var city = Play.Land(4, 92); V one = V.Along(angle * Math.PI / 180); city.Road("Highway Twoway - 4 lanes", Enumerable.Range(0, 25).Select(k => { V v = one * (-1200 + 100 * k); return new P(v, city.Ground(v)); }).ToArray()); var p = new Player(city); p.Pick("Cloverleaf"); if (!p.Place(new V(0, 0))) return "it can't be placed: " + p.Why;
            p.See(p.tool.Target.at); p.Run(12); var h = p.Points().FirstOrDefault(x => x.own == "leg_length@" + end); if (h.own == null || !p.Pull(h, by, 0.2, true)) continue; pulled++; p.Rest(); var said = p.Trouble(); if (said.Count > 0) return $"{end} by {by.x} {by.z}: {said[0]}";
        }
        return pulled < 3 ? $"only {pulled} pulls" : null;
    }
}
