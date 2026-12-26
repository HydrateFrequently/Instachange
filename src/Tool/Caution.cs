using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Instachange
{
    /// <summary>
    /// What the player should know about an interchange that the game takes. Where nothing fits within the usual limits, Instachange goes beyond them: that
    /// is a caution. A limit that the player has locked is another matter, and is named.
    /// </summary>
    internal sealed class Caution
    {
        /// <summary>Id of a text (see Catalog).</summary>
        public string text;
        /// <summary>The setting that the player has locked and that this breaks, or null.</summary>
        public string limit;

        private static readonly string[] s_Slopes = { "ramp_slope", "highway_slope", "road_slope" };

        /// <summary>locked: whether the player has set this setting. Each one comes once, broken limits first.</summary>
        public static List<Caution> Of(Drawn plan, Func<string, bool> locked)
        {
            var r = new List<Caution>();
            Action<string, string[]> add = (text, settings) =>
            {
                string limit = settings.FirstOrDefault(locked); var c = limit == null ? new Caution { text = text } : new Caution { text = "OVER", limit = limit }; if (!r.Any(x => x.text == c.text && x.limit == c.limit)) r.Add(c);
            };
            foreach (string s in plan.faults) { string text = Kind(s, out var settings); add(text, settings); }
            // With steeper slopes than usual all three may be steeper. Which one is, the plan doesn't say.
            if (plan.steeper && !plan.faults.Any(s => Kind(s, out _) == "STEEP")) add("STEEP", s_Slopes);
            if (plan.weaves) add("WEAVES", new string[0]);
            return r.OrderBy(c => c.limit == null).ToList();
        }

        /// <summary>The first setting that the player has locked and that the plan breaks, or null. Such a plan is shown, and can't be built.</summary>
        public static string Limit(Drawn plan, Func<string, bool> locked) => plan.faults.Count == 0 && !plan.steeper ? null : Of(plan, locked).FirstOrDefault(c => c.limit != null)?.limit;

        /// <summary>Whether no road comes too near to another one. Otherwise the plan is only possible, because the game takes it.</summary>
        public static bool Clear(Drawn plan) => plan.faults.All(s => Kind(s, out _) != "NARROW");

        /// <summary>The text for a sentence of the solver, and the settings that would allow it.</summary>
        internal static string Kind(string said, out string[] settings)
        {
            Match m; settings = new string[0]; string s = said ?? "";
            if (s.Contains("m above the ground") && s.Contains("is the most")) { settings = new[] { "max_height" }; return "HIGH"; }
            if (s.Contains("m deep at") && s.Contains("is the most")) return "DEEP";
            if ((m = Regex.Match(s, @"^too steep: (\S+)(?: \S+)* climbs")).Success) { settings = new[] { Regex.IsMatch(m.Groups[1].Value, @"^[A-H][+-]?$") ? "highway_slope" : m.Groups[1].Value == "road" ? "road_slope" : "ramp_slope" }; return "STEEP"; }
            if (s.Contains("no place for a pillar")) { settings = new[] { "longest_span", "pillar_gap" }; return "SPAN"; }
            if (s.Contains("traffic weaves") || s.Contains("too close together on the highway")) { settings = new[] { "weave_distance" }; return "WEAVES"; }
            if ((m = Regex.Match(s, @"is less than (\w+) [\d.]+: raise")).Success) { settings = new[] { m.Groups[1].Value }; return "TIGHT"; }
            if (s.Contains("a bend of")) { settings = new[] { s.StartsWith("loop", StringComparison.Ordinal) ? "least_loop_radius" : "least_ramp_radius" }; return "TIGHT"; }
            if (s.Contains("takes angles from")) return "SHARP";
            if (RampSolver.Solver.Miss(s) > 0 || s.Contains("too short:")) return "SHORT";
            return "NARROW";
        }
    }
}
