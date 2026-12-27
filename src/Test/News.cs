using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace Instachange
{
    /// <summary>
    /// What a build has that the one installed before had not, from src/Test/new.json, which lies beside the DLL. The test for a release candidate runs only that. See docs/testing.md. Knows nothing of the game.
    /// </summary>
    internal sealed class News
    {
        public const string kFile = "selftest-new.json";

        internal sealed class One
        {
            /// <summary>In words, for the question and the summary.</summary>
            public string what;
            /// <summary>Types that are new or changed: their cases on empty land, on roads, on a hill and at other angles, and three of shaping.</summary>
            public List<string> types = new List<string>();
            /// <summary>Cases of these groups, all of them or those with one of the words of "only" in their names.</summary>
            public List<string> run = new List<string>(), only = new List<string>();

            /// <summary>Single cases by their whole names, as the results give them: "flip / Trumpet". For what failed in an earlier test.</summary>
            public List<string> cases = new List<string>();

            private static readonly string[] s_Shaped = { "points", "arrows", "built when shaped" };
            public bool Has(string group, string name)
            {
                if (cases.Contains(group + " / " + name)) return true;
                if (run.Contains(group) && (only.Count == 0 || only.Any(w => name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0))) return true;
                // A tile's title can be shorter than the name of its type, and the cases have the one or the other.
                foreach (string t in types.Concat(Catalog.Tiles.Where(x => types.Contains(x.type) || types.Contains(x.title)).SelectMany(x => new[] { x.type, x.title })).Where(x => x != null).Distinct())
                {
                    bool whole = name == t, begins = name.StartsWith(t + " ", StringComparison.OrdinalIgnoreCase); if (group == "shaping") { if (s_Shaped.Any(s => name == t + ", " + s)) return true; continue; }
                    if (group == "types" || group == "hill" || group == "other kinds" || group == "ramps") { if (whole) return true; } else if ((group == "roads there" || group == "angles") && begins) return true;
                }
                return false;
            }
        }

        /// <summary>The build that was installed before.</summary>
        public string since;
        [JsonProperty("new")] public List<One> all = new List<One>();

        public bool Has(string group, string name) => all.Any(n => n.Has(group, name));
        /// <summary>New types are shaped too, besides those that always are.</summary>
        public IEnumerable<string> Types => all.SelectMany(n => n.types).Distinct();
        public string Words => string.Join(", ", all.Select(n => n.what));

        public static News Read(string json)
        {
            var n = JsonConvert.DeserializeObject<News>(json) ?? throw new InvalidDataException("empty"); foreach (var o in n.all) if (string.IsNullOrWhiteSpace(o.what) || o.types.Count + o.run.Count + o.cases.Count == 0) throw new InvalidDataException("an entry needs \"what\", and \"types\", \"run\" or \"cases\""); return n;
        }
    }
}
