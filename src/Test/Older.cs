#if OLDER
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Instachange
{
    /// <summary>
    /// Asks an older solver instead of today's, so that both can be compared in the game (owner, 27 December 2026: "so i can A/B test in game"). tests/older.py puts them beside the mod. Only in builds with GameTest.
    /// They read today's city. What they don't know in a question is left out, and Missing says what that was. A type that they don't know is refused, today's solver never steps in.
    /// </summary>
    internal static class Older
    {
        /// <summary>What the last question had that the older solver doesn't know: names of settings, or the type.</summary>
        public static IReadOnlyList<string> Missing => s_Missing;
        private static volatile string[] s_Missing = new string[0];

        /// <summary>The buttons in the window, in the order of Calm.Like.</summary>
        public static readonly string[] Names = { "Newest", "26 Dec evening", "0.1.0" };
        /// <summary>The line below them.</summary>
        public static string Said
        {
            get
            {
                var names = s_Missing.Select(Name).Distinct().ToArray(); string left = names.Length == 0 ? "" : "Not in it, left out: " + string.Join(", ", names.Take(3)) + (names.Length > 3 ? $" and {names.Length - 3} more" : "");
                return Calm.s_Like == Calm.Like.Now ? "The solver we work on." : left != "" ? left : Calm.s_Like == Calm.Like.First ? "Searches only once you let go. What is set below doesn't count." : "Shows every try while you pull. What is set below hardly counts.";
            }
        }
        private static string Name(string id) => Catalog.Texts().TryGetValue($"{Catalog.kSetting}[{id}]", out string text) ? text : id == "flip" ? "Flip" : id.StartsWith("leg_", StringComparison.Ordinal) ? "one road end alone" : id;

        public static void Use(Calm.Like like)
        {
            s_Missing = new string[0]; Calm.s_Like = like; Calm.s_Solver = like == Calm.Like.Now ? null : (Func<string, Action<string>, CancellationToken, Task<string>>)Solve;
        }

        private static Task<string> Solve(string question, Action<string> better, CancellationToken stop) => Task.Run(() =>
        {
            bool first = Calm.s_Like == Calm.Like.First; Evening.Solving.game = First.Solving.game = Solving.game; Evening.Solving.warn = First.Solving.warn = Solving.warn;
            string asked = Ask(question, first, out string no); if (no != null) return Task.FromResult(no); return first ? Answer(asked, better, stop) : Evening.Solving.Answer(asked, better, stop);
        });

        private static async Task<string> Answer(string asked, Action<string> better, CancellationToken stop) => Now(await First.Solving.Answer(asked, better == null ? (Action<string>)null : x => better(Now(x)), stop).ConfigureAwait(false));

        /// <summary>
        /// In 0.1.0 a wide flyover had the radius of its curve where it has its distance from the middle now. The number goes over as it is, so that its point can be pulled: with 0.1.0 "Flyover distance" is that radius.
        /// </summary>
        private const string kWas = "sweep_radius", kNow = "sweep_size";
        private static string Rename(string name, string from, string to) => name == from || name.StartsWith(from + "@", StringComparison.Ordinal) ? to + name.Substring(from.Length) : name;

        /// <summary>An answer of 0.1.0 as today's tool reads it.</summary>
        internal static string Now(string answer)
        {
            var o = JObject.Parse(answer); foreach (var p in (o["plans"] ?? new JArray()).OfType<JObject>())
            {
                p["across_m"] = Math.Max((double)p["size_m"][0], (double)p["size_m"][1]);
                foreach (string where in new[] { "settings_used", "ramp_settings" }) if (p[where] is JObject s) p[where] = new JObject(s.Properties().Select(x => new JProperty(Rename(x.Name, kWas, kNow), x.Value)));
            }
            return o.ToString(Formatting.None);
        }

        /// <summary>Entries of the question that came later.</summary>
        private static readonly string[] s_Later = { "road_ends", "ends_stay", "ramps_follow", "moving", "hurry", "right_turns", "right_turns_aside", "as_found", "begin_at", "any_turns" }, s_LaterThanFirst = { "nearest", "star", "spokes", "swapped", "flip", "existing_road" };

        /// <summary>The question as the older solver can read it. no: the answer, when it knows nothing of the type.</summary>
        internal static string Ask(string question, bool first, out string no)
        {
            no = null; var q = JObject.Parse(question); var missing = new List<string>(); foreach (string x in s_Later) q.Remove(x);
            string type = ((string)q["type"])?.TrimStart('=');
            if (first)
            {
                if (type != null && (type == "Diverging diamond" || !RampSolver.First.Solver.Recipes.Any(r => r.name == type)) || q["star"] != null || q["spokes"] != null) { s_Missing = new[] { type ?? "spokes" }; no = No("This type came after 0.1.0"); return null; }
                if ((bool?)q["flip"] == true) missing.Add("flip"); foreach (string x in s_LaterThanFirst) q.Remove(x);
            }
            var recipes = type == null ? null : first ? null : RampSolver.Evening.Solver.Recipes.Where(r => r.name == type).ToList();
            if (q["settings"] is JObject s) foreach (var x in s.Properties().ToList())
            {
                string name = x.Name.Split('@')[0]; bool known;
                if (first)
                {
                    string was = Rename(x.Name, kNow, kWas); if (was != x.Name) { x.Remove(); s[was] = Math.Max(110, Math.Min(260, (double)(x.Value is JArray v ? v[1] : x.Value))); continue; }
                    var r = RampSolver.First.Solver.Recipes.Where(t => type == null || t.name == type).ToList(); known = RampSolver.First.Settings.Generals().Any(g => g.name == x.Name) || r.Any(t => RampSolver.First.Settings.Has(t, x.Name));
                }
                else known = recipes == null || RampSolver.Evening.Settings.Generals().Any(g => g.name == x.Name) || x.Name.StartsWith(RampSolver.Evening.Settings.kStub + "@", StringComparison.Ordinal) || recipes.Any(t => RampSolver.Evening.Settings.Has(t, x.Name));
                if (!known) { x.Remove(); if (name != RampSolver.Settings.kToGround && name != RampSolver.Settings.kInside && name != RampSolver.Settings.kOuterMost && name != RampSolver.Settings.kSwings) missing.Add(name); } // there right turns stay outside and roads end on the ground, and that needs no word
            }
            s_Missing = missing.Distinct().ToArray(); return q.ToString(Formatting.None);
        }

        private static string No(string why) => new JObject { ["ok"] = false, ["plans"] = new JArray(), ["problems"] = new JArray(new JObject { ["code"] = "no_fit", ["text"] = why }), ["refused"] = new JArray() }.ToString(Formatting.None);
    }
}
#endif
