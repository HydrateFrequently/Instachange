using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// Which points are on the map. At rest only the ends of the roads have some. What the pointer is at lights up, a ramp, a loop, a ring or a road, and shows its own points.
    /// So a small interchange isn't covered by them. The arrows don't depend on the pointer: they always show, each at its place (Steady).
    /// </summary>
    internal static class Pointed
    {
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

        /// <summary>So near a road, in pixels of a screen 1080 high, the pointer is at it.</summary>
        private const double kAt = 14;
        /// <summary>From close up it is at a road as long as it is this many metres from its middle. The arrow of a highway stands between its two directions.</summary>
        private const double kHalf = 6, kHighway = 18;

        /// <summary>
        /// Which road the pointer is at, or null. see: where a place is on a screen 1080 high, and how many pixels a metre has there, or 0 behind the eye. own: how far the pointer is from the road lit.
        /// </summary>
        public static Spot? Under(List<Spot> spots, Func<P, KeyValuePair<V, double>> see, V pointer, string lit, out double own)
        {
            double best = 1e9; own = 1e9; Spot at = default(Spot);
            foreach (var x in spots)
            {
                var s = see(x.at); if (s.Value <= 0) continue; double d = (s.Key - pointer).Length; if (x.thing == lit) own = Math.Min(own, d);
                // Of two roads one above the other: the upper one.
                d -= (x.thing.Length == 1 ? kHighway : kHalf) * s.Value; if (d < best - 0.01 || d < 0 && best < 0 && x.at.y > at.at.y + 3) { best = d; at = x; }
            }
            return best < kAt ? at : (Spot?)null;
        }

        /// <summary>lit: what the pointer is at, or null.</summary>
        public static bool Shows(Drawn.Handle h, string lit) => h.knob == Settings.kStub || lit != null && (Thing(h.track) == lit || h.knob == Drawn.kJunction && (lit == "road" || (lit.StartsWith("off", StringComparison.Ordinal) || lit.StartsWith("on", StringComparison.Ordinal)) && lit.EndsWith(h.track.Substring(h.track.Length - 3), StringComparison.Ordinal)));
        /// <summary>Whether an arrow is for this road or ramp.</summary>
        public static bool Of(Drawn.Arrow a, string thing) => thing != null && (a.ramp != null ? Solver.One(Stack.kLevel, thing) == a.ramp : a.first ? thing == "A" : thing == "B" || thing == "road");
    }
}
