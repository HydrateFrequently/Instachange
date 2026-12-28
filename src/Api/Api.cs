using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// What other mods may call, found while the game runs. docs/interface.md is the agreement: names may be added, but nothing in here may change its
    /// meaning or go away without a higher Version, and a higher Version stops every mod that does not know it.
    /// </summary>
    public static class Api
    {
        public static int Version => 1;

        /// <summary>The types and what can be set, as JSON. type: a word in a type's name, or null for all.</summary>
        public static string Describe(string type)
        {
            var types = Solver.Recipes.Where(r => !r.drawn && (string.IsNullOrEmpty(type) || r.name.IndexOf(type, StringComparison.OrdinalIgnoreCase) >= 0));
            return new JObject
            {
                ["types"] = new JArray(types.Select(r => new JObject
                {
                    ["name"] = r.name, ["junction"] = Question.Word(r.joins), ["about"] = r.about, ["least"] = r.least, ["most"] = r.most, ["weaves"] = r.weaves, ["layers"] = new JArray(r.layers), ["spokes"] = r.spokes > 0 ? r.spokes : 0,
                    ["settings"] = new JArray(r.knobs.Select(k => new JObject { ["name"] = k.name, ["about"] = k.about, ["least"] = k.least, ["tightest"] = k.Tightest, ["from"] = k.from, ["usual"] = k.usual, ["most"] = k.to, ["whole"] = k.whole }))
                })),
                ["settings"] = new JArray(Settings.Generals().Select(g => new JObject { ["name"] = g.name, ["about"] = g.about, ["least"] = g.least, ["usual"] = g.name == Settings.kToGround ? Place.kToGround : g.usual, ["most"] = g.most }))
            }.ToString(Formatting.None);
        }

        /// <summary>
        /// Works out interchanges for a place in the city. Any thread may call it, but the main thread may not block on it. The task never fails:
        /// what is wrong stands in the answer. better: told of better plans on the way, on another thread. stop: ends the search with what there is.
        /// </summary>
        public static Task<string> Solve(string question, Action<string> better, CancellationToken stop) => Task.Run(() => Solving.Answer(question, better, stop)); // away from the caller's thread, which may be the game's
    }
}
