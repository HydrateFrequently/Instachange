using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>On which side of the pointer the price and the other texts go, so that they don't cover a point to drag. Pixels of a screen 1080 high, from its lower left corner.</summary>
    internal sealed class Aside
    {
        public struct Corner { public bool left, above; }
        /// <summary>The game's own place comes first: below the pointer, to the right.</summary>
        private static readonly Corner[] s_All = { new Corner(), new Corner { left = true }, new Corner { above = true }, new Corner { left = true, above = true } };
        /// <summary>From the pointer to the texts: below it, above it, and to its side where they are above. And how wide a point is around its middle.</summary>
        public const double kBelow = 16, kAbove = 12, kSide = 6;
        private const double kPoint = 12, kMore = 6;

        private Corner m_Last;

        /// <summary>wide and high: of the texts. points: what they must not cover. width: of the screen. They stay on their side as long as they can.</summary>
        public Corner Of(V pointer, double wide, double high, IList<V> points, double width)
        {
            Func<Corner, double, int> covered = (c, more) =>
            {
                double x0 = c.left ? pointer.x - wide : pointer.x, y1 = c.above ? pointer.z + kAbove + high : pointer.z - kBelow, y0 = y1 - high; if (x0 < 0 || x0 + wide > width || y0 < 0 || y1 > 1080) return 1000;
                return points.Count(p => p.x > x0 - more && p.x < x0 + wide + more && p.z > y0 - more && p.z < y1 + more);
            };
            if (covered(s_All[0], kPoint + kMore) == 0) return m_Last = s_All[0]; int best = covered(m_Last, kPoint); if (best == 0) return m_Last;
            foreach (var c in s_All) { int n = covered(c, kPoint); if (n < best) { best = n; m_Last = c; } }
            return m_Last;
        }
    }
}
