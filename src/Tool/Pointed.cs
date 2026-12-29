using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// Which points are on the map. At rest only the ends of the roads have some. Every ramp, loop, ring or road near the pointer shows its points, and the point that a click takes lights up.
    /// So the map stays clean. The arrows don't depend on the pointer: they always show, each at its place (Steady).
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
        /// Which road is right under the pointer, or null. see: where a place is on a screen 1080 high, and how many pixels a metre has there, or 0 behind the eye. far: how far the pointer is from the edge of each road.
        /// </summary>
        public static Spot? Under(List<Spot> spots, Func<P, KeyValuePair<V, double>> see, V pointer, Dictionary<string, double> far)
        {
            double best = 1e9; Spot at = default(Spot); far.Clear();
            foreach (var x in spots)
            {
                var s = see(x.at); if (s.Value <= 0) continue; double d = (s.Key - pointer).Length - (x.thing.Length == 1 ? kHighway : kHalf) * s.Value; if (!far.TryGetValue(x.thing, out double was) || d < was) far[x.thing] = d;
                // Of two roads one above the other: the upper one.
                if (d < best - 0.01 || d < 0 && best < 0 && x.at.y > at.at.y + 3) { best = d; at = x; }
            }
            return best < kAt ? at : (Spot?)null;
        }

        /// <summary>A point on the screen, and how large it is there.</summary>
        public struct Mark
        {
            public Drawn.Handle point; public V at; public double half, high;
            /// <summary>Whether the pointer is right on it. Points are drawn over the arrows, so there the click is for the point.</summary>
            public bool Under(V p) => Part(p) <= 1;
            /// <summary>How far the pointer is from its edge, or 0 on it.</summary>
            public double Edge(V p) { double n = Math.Sqrt(Part(p)); return n <= 1 ? 0 : (p - at).Length * (1 - 1 / n); }
            private double Part(V p) { double x = (p.x - at.x) / Math.Max(1, half), z = (p.z - at.z) / Math.Max(1, high); return x * x + z * z; }
        }

        /// <summary>Halfway between two things a click takes neither. edges: how far the pointer is from the edge of each, or 0 on it.</summary>
        public static bool Between(IEnumerable<double> edges)
        {
            double first = 1e9, second = 1e9; foreach (double d in edges) if (d < first) { second = first; first = d; } else if (d < second) second = d;
            return first > 0 && second < kTakes && second - first < kNeither;
        }
        private const double kNeither = 2.5;

        /// <summary>
        /// The point that a click takes: the nearest one, whichever road it is on. on: the road under the pointer, if that can be pulled itself, or null. It comes before a point of another road that the pointer isn't on.
        /// </summary>
        public static Drawn.Handle? Take(IEnumerable<Mark> marks, V pointer, string on)
        {
            double best = kTakes; Mark? r = null; foreach (var m in marks) { double d = (m.at - pointer).Length; if (d < best) { best = d; r = m; } }
            return r == null || on != null && Thing(r.Value.point.track) != on && best > r.Value.half + kRim ? (Drawn.Handle?)null : r.Value.point;
        }
        /// <summary>From so many pixels a point can be taken, and so far around it still counts as on it.</summary>
        private const double kTakes = 22, kRim = 4;
        /// <summary>Half of how wide a point is, in metres.</summary>
        public const double kPoint = 7;

        /// <summary>Whether a point shows for this road, or null: at rest.</summary>
        public static bool Shows(Drawn.Handle h, string lit) => h.knob == Settings.kStub || lit != null && (Thing(h.track) == lit || h.knob == Drawn.kJunction && (lit == "road" || (lit.StartsWith("off", StringComparison.Ordinal) || lit.StartsWith("on", StringComparison.Ordinal)) && lit.EndsWith(h.track.Substring(h.track.Length - 3), StringComparison.Ordinal)));
        /// <summary>Whether an arrow is for this road or ramp.</summary>
        public static bool Of(Drawn.Arrow a, string thing) => thing != null && (a.ramp != null ? Solver.One(Stack.kLevel, thing) == a.ramp : a.first ? thing == "A" : thing == "B" || thing == "road");
    }
}
