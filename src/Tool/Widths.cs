using System;
using System.Collections.Generic;
using System.Linq;

namespace Instachange
{
    /// <summary>
    /// One step of the slider that says what a highway is, from the smallest to the largest: first those with both directions on one road, then a road for each direction. Which there are is read from the game's own
    /// road types, as far as they are unlocked.
    /// </summary>
    internal sealed class Width
    {
        /// <summary>The two-way road, or null for a one-way road for each direction.</summary>
        public string one;
        /// <summary>The lanes of its two directions. They are the same, or the second one has more.</summary>
        public int less, more;
        public bool Uneven => less != more;
        public string Text => $"{less}+{more}";
        /// <summary>The pictures that there are, by their file names.</summary>
        private static readonly HashSet<string> s_Drawn = new HashSet<string> { "highway-1-1", "highway-1-2", "highway-2-2", "highway-1-3", "highway-2-3", "highway-2-2-apart", "highway-3-3-apart", "highway-4-4-apart", "highway-5-5-apart" };
        public string Icon { get { string n = $"highway-{less}-{more}{(one == null ? "-apart" : "")}"; return s_Drawn.Contains(n) ? n : null; } }

        /// <summary>All that the city has now. Of several roads with the same lanes the game's own comes first, then the cheapest.</summary>
        public static IReadOnlyList<Width> All(ICity city)
        {
            var r = city.Roads.Where(Suits).GroupBy(t => Tuple.Create(Math.Min(t.Lanes(false), t.Lanes(true)), t.Most)).OrderBy(g => g.Key.Item1 + g.Key.Item2).ThenBy(g => g.Key.Item2)
                .Select(g => new Width { one = g.OrderBy(t => t.name.StartsWith("Highway Twoway", StringComparison.Ordinal) ? 0 : 1).ThenBy(t => t.Rank).ThenBy(t => t.cost).First().name, less = g.Key.Item1, more = g.Key.Item2 }).ToList();
            for (int n = Choice.kLeastLanes; n <= Choice.kMostLanes; n++) if (city.Roads.Any(t => t.highway && t.oneway && t.lanes == n && !t.Bridge)) r.Add(new Width { less = n, more = n });
            return r;
        }
        /// <summary>A highway with both directions on one road, whose lanes are known.</summary>
        private static bool Suits(RoadType t) => t.highway && !t.Bridge && !t.oneway && t.lanes >= 2 && (t.Uneven || t.lanes % 2 == 0);

        /// <summary>The step of a road type, or the one that is nearest to it: another road with the same lanes counts too.</summary>
        public static int Of(IReadOnlyList<Width> all, RoadType t)
        {
            if (t == null || all.Count == 0) return 0; bool one = !t.oneway; int more = one ? t.Most : t.lanes, less = one ? Math.Min(t.Lanes(false), t.Lanes(true)) : more;
            return Enumerable.Range(0, all.Count).OrderBy(i => (all[i].one != null) == one ? 0 : 1).ThenBy(i => Math.Abs(all[i].less - less) + Math.Abs(all[i].more - more)).First();
        }

        /// <summary>The step with a road for each direction that is nearest to so many lanes, or null when there is none.</summary>
        public static Width Apart(IReadOnlyList<Width> all, int lanes) => all.Where(w => w.one == null).OrderBy(w => Math.Abs(w.more - lanes)).FirstOrDefault();
    }
}
