using System;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// The crosswalks that a diverging diamond goes without. The game paints one over every road with sidewalks wherever three roads meet, so there they lie across
    /// both halves of the road at every ramp and four more at each place where the halves cross. Nobody needs them: who walks along the road stays on its outer
    /// sidewalk from one end to the other, and only the ramps are in the way. So those over ramps stay, and the others go.
    /// Knows nothing of the game: src/Mod/Definitions.cs sets it.
    /// </summary>
    internal static class Crosswalks
    {
        /// <summary>Where a road of the plan has none: at its start, at its end.</summary>
        [Flags] public enum Ends { None = 0, Start = 1, End = 2 }

        /// <summary>For each road of the plan the ends without a crosswalk, or null when the game's own are right everywhere.</summary>
        public static Ends[] Without(Drawn plan, Func<string, RoadType> type)
        {
            var roads = plan.roads; var oneway = roads.Select(r => type(r.prefab)?.oneway ?? true).ToArray();
            var street = roads.Select((r, i) => oneway[i] && new Rules.Arm { road = i, track = r.track }.Street).ToArray(); if (!street.Any(s => s)) return null;
            var at = plan.nodes.Select((_, n) => Enumerable.Range(0, roads.Count).Where(i => roads[i].from == n || roads[i].to == n).ToList()).ToList();
            if (!at.Any(a => a.Count == 4 && a.All(i => street[i]))) return null; // its two directions cross nowhere, so it is no diverging diamond
            var r = new Ends[roads.Count];
            for (int n = 0; n < at.Count; n++)
            {
                if (at[n].Count < 3 || plan.nodes[n].joins != null || !at[n].Any(i => street[i])) continue; // a junction that was there keeps what it has
                // Where only one road comes in and there is one crosswalk left, over a ramp that leads away, the game puts traffic lights there for it and forgets that it should not
                // (CompositionSelectSystem.GetNodeFlags: RemoveTrafficLights goes when one road at the node has no reason for lights). Cars would stop at every way onto the highway.
                bool alone = at[n].Count(i => !oneway[i] || roads[i].to == n) < 2;
                foreach (int i in at[n]) if (alone || street[i] || !oneway[i]) r[i] |= roads[i].from == n ? Ends.Start : Ends.End;
            }
            return r;
        }
    }
}
