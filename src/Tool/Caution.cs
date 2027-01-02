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

        internal static readonly string[] s_Slopes = { "ramp_slope", "highway_slope", "road_slope" };

        /// <summary>The settings that a plan can break. The panel says so with the text OVER_ and the name.</summary>
        internal static readonly string[] Locks = { "ramp_slope", "highway_slope", "road_slope", "least_ramp_radius", "least_loop_radius", "max_height", "longest_span", "pillar_gap", "weave_distance" };

        /// <summary>locked: whether the player has set this setting. Each one comes once, broken limits first.</summary>
        public static List<Caution> Of(Drawn plan, Func<string, bool> locked)
        {
            var r = new List<Caution>();
            Action<string, string[]> add = (text, settings) =>
            {
                string limit = settings.FirstOrDefault(locked); var c = limit == null ? new Caution { text = text } : new Caution { text = "OVER_" + limit, limit = limit }; if (!r.Any(x => x.text == c.text && x.limit == c.limit)) r.Add(c);
            };
            foreach (string s in plan.faults) { string text = Kind(s, out var settings); if (!Shown(text) || settings.Any(locked)) add(text, settings); }
            if (plan.steeper && s_Slopes.Any(locked)) add("STEEP", s_Slopes);
            if (plan.weaves) add("WEAVES", new string[0]);
            return r.OrderBy(c => c.limit == null).ToList();
        }

        /// <summary>These have a number of their own in the panel, always and in a colour, so nothing else speaks of them.</summary>
        private static bool Shown(string text) => text == "STEEP" || text == "TIGHT" || text == "HIGH";

        /// <summary>The first setting whose limit the plan breaks, or null: one that the player has locked, or the end of its slider. Such a plan is shown, and can't be built.</summary>
        public static string Limit(Drawn plan, Func<string, double?> locked) => Of(plan, n => locked(n) != null).FirstOrDefault(c => c.limit != null)?.limit ?? Value.Of(plan, locked).FirstOrDefault(v => v.state == 2)?.setting;

        /// <summary>A number that the panel always shows: steepest grade, tightest bend and height.</summary>
        internal sealed class Value
        {
            /// <summary>Id of its text, and the setting that limits it.</summary>
            public string text, setting;
            /// <summary>usual: up to there nothing is said. most: the player's own limit, or else the end of the slider.</summary>
            public double value, usual, most;
            /// <summary>0: as usual. 1: beyond that, and allowed. 2: beyond the most, so it can't be built.</summary>
            public int state;

            private static readonly KeyValuePair<string, string[]>[] s_All = { new KeyValuePair<string, string[]>("GRADE", s_Slopes), new KeyValuePair<string, string[]>("BEND", new[] { "least_ramp_radius", "least_loop_radius" }), new KeyValuePair<string, string[]>("HEIGHT", new[] { "max_height" }) };

            /// <summary>One for each text: where several roads count, the one that is worst.</summary>
            public static List<Value> Of(Drawn plan, Func<string, double?> locked)
            {
                var broken = new HashSet<string>(Caution.Of(plan, n => locked(n) != null).Select(c => c.limit).Where(n => n != null)); var r = new List<Value>();
                foreach (var kind in s_All)
                {
                    bool least = kind.Key == "BEND"; double sign = least ? -1 : 1;
                    // The solver rounds slopes off, which makes stretches up to 0.7 % steeper than what it was asked for: that is as usual too. Turns at a junction are tighter than ramps.
                    double spare = kind.Key == "GRADE" ? 1 : 0, turn = RampSolver.Solver.Recipes.FirstOrDefault(x => x.name == plan.type)?.knobs.Where(k => k.street).Select(k => k.usual).DefaultIfEmpty(1e9).Min() ?? 1e9;
                    var all = kind.Value.Where(plan.extremes.ContainsKey).Select(n =>
                    {
                        var row = Sheet.General(n); double on = n == "max_height" ? plan.elevation : 0, end = (least ? row.least : row.most) + on, v = plan.extremes[n]; /* the limit counts from where the whole was raised to */ var x = new Value { text = kind.Key, setting = n, value = v, usual = least ? Math.Min(row.usual, turn) : row.usual + spare + on, most = locked(n) + on ?? end };
                        // Where the road was so steep before it is no fault of the interchange, which could not be built at all on such a highway. What the interchange made steep still is.
                        double own = locked(n) == null && plan.extremes.TryGetValue(n + "_added", out double added) ? added : v;
                        x.state = broken.Contains(n) || (own - end) * sign > spare + 0.5 ? 2 : (v - x.usual) * sign > 0.05 ? 1 : 0; return x;
                    }).OrderByDescending(x => x.state).ThenByDescending(x => x.value * sign).ToList();
                    if (all.Count > 0) r.Add(all[0]);
                }
                return r;
            }
        }

        /// <summary>Whether no road comes too near to another one. Otherwise the plan is only possible, because the game takes it.</summary>
        public static bool Clear(Drawn plan) => plan.faults.All(s => Kind(s, out _) != "NARROW");

        /// <summary>The text for a sentence of the solver, and the settings that would allow it.</summary>
        internal static string Kind(string said, out string[] settings)
        {
            Match m; settings = new string[0]; string s = said ?? "";
            if (s.Contains("m above the ground") && s.Contains("is the most")) { settings = new[] { "max_height" }; return "HIGH"; }
            if (s.Contains("m deep at") && s.Contains("is the most")) return "DEEP";
            if ((m = Regex.Match(s, @"^too steep: (\S+)(?: \S+)* climbs")).Success) { settings = new[] { Regex.IsMatch(m.Groups[1].Value, "^[A-H]$") || Pointed.Highway(m.Groups[1].Value) ? "highway_slope" : m.Groups[1].Value == "road" ? "road_slope" : "ramp_slope" }; return "STEEP"; }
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
