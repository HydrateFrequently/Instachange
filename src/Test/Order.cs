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
        /// <summary>The order for the next start of the game, and what that start gets as options, or null.</summary>
        public JObject next;
        public string options;

        /// <summary>Started with the button on the mod's page in the options. It asks first, and says at the end what came of it.</summary>
        [JsonIgnore] public bool button;

        /// <summary>All groups for a new city, the most important first and the ditches last, because the land stays dug.</summary>
        private static readonly string[] s_All = { "first", "types", "roads there", "spokes", "does not fit", "clean-up", "saved", "shaping", "other kinds", "flip", "lanes", "hill", "angles", "ditches" };

        /// <summary>Trials of what is not in the mod yet. Only a release candidate's test runs them, and only when new.json names them. Before the ditches.</summary>
        private static readonly string[] s_Trials = { "paint" };

        /// <summary>Only what is new since the build that was installed before, and one diamond to see that building works at all. Null for all.</summary>
        public News news;

        /// <summary>Before a build is published: everything, and then at the next start of the game the main groups again without the traffic mods.</summary>
        public static Order Publish(string results) => new Order
        {
            name = "before publishing", button = true, quit = false, results = results, run = s_All.ToList(), options = "--disablePdxSdk",
            next = JObject.FromObject(new { name = "before publishing without the traffic mods", run = new[] { "first", "types", "roads there", "clean-up" }, results, quit = false, says = true })
        };

        /// <summary>For a release candidate.</summary>
        public static Order Release(News news, string results) => new Order { name = "release candidate", button = true, quit = false, results = results, run = s_Trials.Concat(s_All).OrderBy(g => g == "first" ? 0 : g == "ditches" ? 2 : 1).ToList(), news = news };

        /// <summary>An order from the file that ends like one of the button: in the main menu, with a message.</summary>
        public bool says;

        public static Order Read(string json) => JsonConvert.DeserializeObject<Order>(json) ?? throw new InvalidDataException("empty");
        public bool Wants(string what) => only.Count == 0 || only.Any(w => what.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
        public bool Wants(string group, string name) => Wants(group + " " + name) && (news == null || news.Has(group, name) || group == "first" && name == kSmoke);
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
        /// </summary>
        public static List<string> Changed(IDictionary<string, double> before, IDictionary<string, double> after, string except)
        {
            int one = except?.IndexOf('@') ?? -1; string whole = one > 0 ? except.Substring(0, one) : except; var r = new List<string>();
            foreach (var x in before)
            {
                if (x.Key == except || x.Key == whole || one < 0 && whole != null && x.Key.StartsWith(whole + "@", StringComparison.Ordinal)) continue;
                if (!after.TryGetValue(x.Key, out double now) || Math.Abs(now - x.Value) > Math.Max(0.6, Math.Abs(x.Value) * 0.01)) r.Add(string.Format(CultureInfo.InvariantCulture, "{0} {1:0.#} > {2}", x.Key, x.Value, after.ContainsKey(x.Key) ? now.ToString("0.#", CultureInfo.InvariantCulture) : "gone"));
            }
            return r;
        }

        /// <summary>A name for a file.</summary>
        public static string File_(string s) { var b = new StringBuilder(); foreach (char c in s) b.Append(c < 128 && char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : '-'); string r = System.Text.RegularExpressions.Regex.Replace(b.ToString(), "-+", "-").Trim('-'); return r.Length > 70 ? r.Substring(0, 70).Trim('-') : r; }
    }
}
