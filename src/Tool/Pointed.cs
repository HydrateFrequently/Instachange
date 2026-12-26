using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// Which points and arrows are on the map. At rest only the ends of the roads have points. What the pointer is at lights up, a ramp, a loop, a ring or a road, and shows its own points and
    /// its arrows. So a small interchange isn't covered by them.
    /// </summary>
    internal static class Pointed
    {
        /// <summary>True puts all arrows back on the map at all times. The points stay as they are.</summary>
        public static bool arrowsAlways = false;

        /// <summary>A place on one of the roads, and what it belongs to.</summary>
        public struct Spot { public string thing; public P at; }

        /// <summary>Whether a track is one of the highways: a direction of it, "A+", or all of it where it is one two-way road, "A+-".</summary>
        public static bool Highway(string track) => (track.Length == 2 || track.Length == 3 && track[2] == '-') && (track[1] == '+' || track[1] == '-');

        /// <summary>Both directions of a highway are one thing, and all pieces of the road that crosses it. Any other road is one by itself.</summary>
        public static string Thing(string track) => track == null ? null : Highway(track) && (track[0] == 'A' || track[0] == 'B') ? track.Substring(0, 1) : track.StartsWith("road", StringComparison.Ordinal) ? "road" : track;

        private const double kEvery = 8;
        public static List<Spot> Spots(Drawn plan)
        {
            var r = new List<Spot>(); foreach (var x in plan.roads) { var c = new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]); int n = Math.Max(1, (int)Math.Ceiling(c.Length / kEvery)); string thing = Thing(x.track); for (int i = 0; i <= n; i++) r.Add(new Spot { thing = thing, at = c.At(i / (double)n) }); }
            return r;
        }

        /// <summary>lit: what the pointer is at, or null.</summary>
        public static bool Shows(Drawn.Handle h, string lit) => h.knob == Settings.kStub || lit != null && (Thing(h.track) == lit || h.knob == Drawn.kJunction && (lit == "road" || (lit.StartsWith("off", StringComparison.Ordinal) || lit.StartsWith("on", StringComparison.Ordinal)) && lit.EndsWith(h.track.Substring(h.track.Length - 3), StringComparison.Ordinal)));
        public static bool Shows(Drawn.Arrow a, string lit) => arrowsAlways || lit != null && (a.ramp != null ? Solver.One(Stack.kLevel, lit) == a.ramp : a.first ? lit == "A" : lit == "B" || lit == "road");
    }
}
