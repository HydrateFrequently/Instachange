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
        int wrong = 0; foreach (var c in new (string name, Func<string> run)[] { ("an interchange that the search only came near to comes back too", Near), ("the end of a road over a two-way highway can be pulled aside", Aside), ("a pull never leaves the map empty", Empty), ("a pull with Shift that has no room stays without trace", NoRoom), ("a square keeps its shape while the interchange follows the mouse", Follows) })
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

    /// <summary>With little time after letting go the search may not even find a red shape. Then what was grabbed comes back, also for the end of a road and for an interchange that was red already.</summary>
    private static string Empty()
    {
        double usual = Calm.s_Wait.value; try
        {
            Calm.s_Wait.value = Calm.s_Wait.least; int all = 0; foreach (string type in new[] { "Cloverleaf with C-D roads", "Turbine" })
            {
                var p = new Player(Play.Land(12, 12)); p.Pick(type); if (!p.Place(new V(0, 0))) continue; foreach (int layer in new[] { 0, 1 }) foreach (string knob in new[] { "leg_length", "outer_distance", "entry_lane" }) foreach (var by in new[] { new V(-23, 83), new V(-79, -51), new V(140, 60) })
                {
                    p.See(p.tool.Target.at); p.Run(12); if (layer == 1 && !p.Choice.Told().Contains("clearance")) { p.tool.Set("fix:clearance", 24); p.Rest(); } string before = p.Choice.Told(); var h = p.Points().FirstOrDefault(x => x.knob == knob); if (h.knob == null || !p.Pull(h, by, 0.3)) continue; all++; p.Rest(); if (p.tool.Plan == null) return $"{type}: {knob} by {by.x} {by.z}: {p.tool.Refused?.said}"; if (p.Choice.Told() != before) { p.tool.Set("undo", 1); p.Rest(); }
                }
            }
            return all < 12 ? $"only {all} pulls" : null;
        }
        finally { Calm.s_Wait.value = usual; }
    }

    /// <summary>In the play of 27 December 2026 a Turbine stayed red through 22 changes, because one right turn had been pulled with Shift to where it has no room.</summary>
    private static string NoRoom()
    {
        var p = new Player(Play.Land(0, 1)); p.Pick("Turbine"); if (!p.Place(new V(0, 0))) return "it can't be placed: " + p.Why; int tight = 0;
        foreach (double far in new[] { -150.0, -90, 200, 320 })
        {
            p.See(p.tool.Target.at); p.Run(12); var h = p.Points().FirstOrDefault(x => x.own == "outer_distance@right1"); if (h.own == null) return "no point to pull"; V way = h.at.Flat; string before = p.Choice.Told(); if (!p.Pull(h, way * (far / way.Length), 0.4, true)) continue; p.Rest(); if (!p.Good) return $"by {far}: red: {p.tool.Refused?.said}"; if (p.Choice.Told() == before) tight++;
            p.tool.Set("flip", 1); p.Rest(); if (!p.Good) return $"by {far}: red at the next change: {p.tool.Refused?.said}"; p.tool.Set("flip", 1); p.Rest(); if (p.Choice.Told() != before) { p.tool.Set("undo", 1); p.Run(4); p.tool.Set("undo", 1); p.Run(4); p.tool.Set("undo", 1); p.Rest(); }
        }
        return null;
    }

    /// <summary>Not frozen yet, a square's sizes stay as the icon shows them on every piece of land that it is moved to.</summary>
    private static string Follows()
    {
        foreach (var type in new[] { "Stack", "Turbine", "Trumpet", "Pinavia" })
        {
            var p = new Player(Play.Land(10, 7)); p.Pick(type); V at = new V(0, 0); p.See(at); p.Over(at); p.Rest(); var all = Preset.Of(type); for (int i = 1; i < all.Count; i++)
            {
                if (!all[i].Fits(p.Choice, p.tool.Target)) continue; p.tool.Set("preset", i); p.Rest(); foreach (var to in new[] { new V(90, 40), new V(-120, 150), new V(200, -180) })
                {
                    for (int k = 1; k <= 8; k++) { p.Over(at + (to - at) * (k / 8.0)); p.Frame(); } at = to; p.Rest(); var plan = p.tool.Plan; if (plan == null || plan.Broken) continue; if (!p.Choice.Is(all[i])) return $"{type}, {all[i].name}: no longer that square"; foreach (var x in all[i].sizes) if (plan.used.TryGetValue(x.Key, out double v) && Math.Abs(v - x.Value) > 0.11) return $"{type}, {all[i].name} at {to.x} {to.z}: {x.Key} is {v:0.#}, not {x.Value:0.#}";
                }
            }
        }
        return null;
    }
}
