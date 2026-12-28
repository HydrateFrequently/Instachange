using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Instachange
{
    /// <summary>What a test is asked to do: the file selftest.json beside the mod's DLL. See docs/testing.md. Knows nothing of the game.</summary>
    internal sealed class Order
    {
        public const string kFile = "selftest.json";
        public string name = "test";
        /// <summary>The groups to run, in this order.</summary>
        public List<string> run = new List<string>();
        /// <summary>Only cases with one of these words in their names. Empty for all.</summary>
        public List<string> only = new List<string>();
        /// <summary>Where the results go. When that folder can't be written, a folder of the mod's own is taken.</summary>
        public string results;
        /// <summary>Waits until the player loads a city, in place of a new one. That city is only cleaned up, after the clean-up has saved it under a new name.</summary>
        public bool mine;
        /// <summary>Closes the game at the end.</summary>
        public bool quit = true;

        /// <summary>Started with the button on the mod's page in the options. It asks first, and says at the end what came of it.</summary>
        [JsonIgnore] public bool button;

        /// <summary>All groups for a new city, the most important first and the ditches last, because the land stays dug.</summary>
        private static readonly string[] s_All = { "first", "types", "roads there", "spokes", "does not fit", "clean-up", "saved", "shaping", "other kinds", "options", "flip", "ramps", "lanes", "hill", "angles", "joined ends", "undo", "tight", "road ends", "editing", "waits", "symmetry", "outer ramps", "presets", "elevation", "one undo", "cross", "panel", "without the traffic mods", "ditches" };

        /// <summary>
        /// What the test before publishing runs: first what came since the version that players have, then one of each kind of the rest (owner, 27 December 2026: "Focusing on additions and not basic solving"). With each group words
        /// for the names of its cases, or none for all of them. Change this when the next version has other additions. More than half of the time goes to changing one interchange ("road ends", "editing"); what tests/ checks outside
        /// the game with every build, such as pillars, clearances and each type on flat land, is only a small sample here (owner, 27 December 2026: "still testing the very early issues", "not editing the interchanges").
        /// </summary>
        private static readonly KeyValuePair<string, string[]>[] s_Publish =
        {
            Part("first"), Part("road ends"), Part("editing"), Part("waits", "Turbine", "Cloverleaf", "Stack", "Narrow Y"), Part("symmetry", "Turbine", "Cloverleaf", "Pinavia", "Trumpet", "Narrow Y"), Part("outer ramps"), Part("presets", "Turbine", "Stack", "Dogbone", "Diverging", "Narrow Y"), Part("elevation"), Part("ramps", "Turbine"), Part("joined ends", "its road", "two-way", "Shift", "close ends"), Part("one undo", "Cloverleaf", "Turbine"), Part("undo", "medium", "median", "while shaping"), Part("cross"), Part("panel"),
            Part("without the traffic mods"), Part("types", "Turbine", "Trumpet", "Single point", "Half diamond"), Part("roads there", "avenue", "two-way", "side by side", "Dogbone", "Diverging", "900 m, road"), Part("spokes", "5 "), Part("other kinds", "Cloverleaf"), Part("options", "lowered", "raised inside", "roundabout", "without loop", "through two"), Part("lanes", "Avenue"),
            Part("flip", "Trumpet", "Narrow Y"), Part("does not fit", "Cloverleaf"), Part("tight", "Turbine"), Part("clean-up"), Part("saved"), Part("ditches")
        };
        private static KeyValuePair<string, string[]> Part(string group, params string[] words) => new KeyValuePair<string, string[]>(group, words);
        [JsonIgnore] private bool parts;

        /// <summary>The groups that also have to work without the mods Traffic and Traffic Manager.</summary>
        private static readonly string[] s_Main = { "first", "without the traffic mods", "undo", "clean-up" };
        [JsonIgnore] public bool without;
        /// <summary>Trials of what is not in the mod yet. Only a release candidate's test runs them, and only when new.json names them. Before the ditches.</summary>
        private static readonly string[] s_Trials = { "paint" };

        /// <summary>Only what is new since the build that was installed before, and one diamond to see that building works at all. Null for all.</summary>
        public News news;

        /// <summary>Before a build is published: s_Publish while the traffic mods are there, and only the main groups when the player has switched both off.</summary>
        public static Order Publish(string results, bool without = false) => new Order
        {
            name = without ? "before publishing without the traffic mods" : "before publishing", button = true, quit = false, results = results, without = without, run = without ? s_Main.ToList() : s_Publish.Select(p => p.Key).ToList(), parts = !without, only = without ? new List<string> { "first", "without the traffic mods", "undo Single point", "clean-up" } : new List<string>()
        };

        /// <summary>For a release candidate.</summary>
        public static Order Release(News news, string results) => new Order { name = "release candidate", button = true, quit = false, results = results, run = s_Trials.Concat(s_All).OrderBy(g => g == "first" ? 0 : g == "ditches" ? 2 : 1).ToList(), news = news };

        public static Order Read(string json) => JsonConvert.DeserializeObject<Order>(json) ?? throw new InvalidDataException("empty");
        public bool Wants(string what) => only.Count == 0 || only.Any(w => what.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
        public bool Wants(string group, string name) => Wants(group + " " + name) && (!parts || s_Publish.Any(p => p.Key == group && (p.Value.Length == 0 || p.Value.Any(w => name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)))) && (news == null || news.Has(group, name) || group == "first" && name == kSmoke);
        /// <summary>The case that every test begins with.</summary>
        public const string kSmoke = "place, build and look";
    }

    /// <summary>What came of each case. Every one is written at once, so that a game that crashes loses only the last.</summary>
    internal sealed class Results
    {
        /// <summary>look: a person has to judge it, or it says something about the solver and is no fault of the tool.</summary>
        public const string kPass = "pass", kFail = "FAIL", kLook = "look";

        private readonly string m_File, m_Text;
        private readonly List<JObject> m_All = new List<JObject>();
        public readonly string folder;
        public string group = "", name = "";
        /// <summary>Goes into each line: how far the test is, for whoever reads the file while it runs.</summary>
        public readonly Dictionary<string, string> setup = new Dictionary<string, string>();

        public Results(string folder)
        {
            this.folder = folder; Directory.CreateDirectory(folder); m_File = Path.Combine(folder, "results.jsonl"); m_Text = Path.Combine(folder, "summary.txt"); File.WriteAllText(m_File, "");
        }

        /// <summary>One thing that was looked at. detail: in words, or null.</summary>
        public void Add(string check, string result, string detail = null, JObject data = null)
        {
            var o = new JObject { ["group"] = group, ["case"] = name, ["check"] = check, ["result"] = result }; if (detail != null) o["detail"] = detail; if (data != null) o["data"] = data;
            m_All.Add(o); File.AppendAllText(m_File, o.ToString(Formatting.None) + "\n");
        }

        public bool Is(string check, bool ok, string detail = null, JObject data = null) { Add(check, ok ? kPass : kFail, detail, data); return ok; }

        public int Count(string result) => m_All.Count(o => (string)o["result"] == result);

        public string Line => $"{Count(kPass)} passed, {Count(kFail)} failed, {Count(kLook)} to look at";

        /// <summary>What went wrong first, then what a person should look at, then how much of each group passed.</summary>
        public void Write(string ended)
        {
            var b = new StringBuilder(); b.Append("Instachange test: ").Append(Line).Append(". ").Append(ended).Append("\n\n"); foreach (var s in setup) b.Append(s.Key).Append(": ").Append(s.Value).Append('\n');
            foreach (string r in new[] { kFail, kLook })
            {
                var some = m_All.Where(o => (string)o["result"] == r).ToList(); if (some.Count == 0) continue; b.Append('\n').Append(r == kFail ? "FAILED" : "TO LOOK AT").Append('\n');
                foreach (var o in some) b.Append("  ").Append(o["group"]).Append(" / ").Append(o["case"]).Append(": ").Append(o["check"]).Append(o["detail"] == null ? "" : ": " + o["detail"]).Append('\n');
            }
            b.Append("\nPASSED\n"); foreach (var g in m_All.GroupBy(o => (string)o["group"])) b.Append("  ").Append(g.Key).Append(": ").Append(g.Count(o => (string)o["result"] == kPass)).Append(" of ").Append(g.Count()).Append('\n');
            File.WriteAllText(m_Text, b.ToString());
        }

        // ---- comparing ----

        /// <summary>
        /// The sizes that are no longer as they were, as "name 100 > 120". except: the one that was changed, with or without the name of a ramp behind it.
        /// A Turbine's left turns go along with its right turns (Choice.Grow). The ramp beside a loop stays when the loop changes, so the space between them changes (Choice.Keeps).
        /// </summary>
        public static List<string> Changed(IDictionary<string, double> before, IDictionary<string, double> after, string except)
        {
            int one = except?.IndexOf('@') ?? -1; string whole = one > 0 ? except.Substring(0, one) : except; bool lefts = whole == "outer_distance" && before.ContainsKey("sweep_size"); var r = new List<string>();
            foreach (var x in before)
            {
                if (whole == "loop_radius" && x.Key == "around") continue;
                if (lefts && (x.Key == "split" || x.Key.StartsWith("sweep_size", StringComparison.Ordinal))) continue;
                if (x.Key == except || x.Key == whole || one < 0 && whole != null && x.Key.StartsWith(whole + "@", StringComparison.Ordinal)) continue;
                if (!after.TryGetValue(x.Key, out double now) || Math.Abs(now - x.Value) > Math.Max(0.6, Math.Abs(x.Value) * 0.01)) r.Add(string.Format(CultureInfo.InvariantCulture, "{0} {1:0.#} > {2}", x.Key, x.Value, after.ContainsKey(x.Key) ? now.ToString("0.#", CultureInfo.InvariantCulture) : "gone"));
            }
            return r;
        }

        /// <summary>A name for a file.</summary>
        public static string File_(string s) { var b = new StringBuilder(); foreach (char c in s) b.Append(c < 128 && char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : '-'); string r = System.Text.RegularExpressions.Regex.Replace(b.ToString(), "-+", "-").Trim('-'); return r.Length > 70 ? r.Substring(0, 70).Trim('-') : r; }
    }
}
