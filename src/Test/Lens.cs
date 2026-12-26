using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// Where the camera of a test has to stand so that a whole interchange is in the part of the screen that no panel covers. Without game types: the tests check it.
    /// The game's camera looks at its pivot from as far away as its zoom says, turned by yaw and tilted by pitch (90 is from straight above).
    /// </summary>
    internal sealed class Lens
    {
        internal const double kNearest = 250, kFarthest = 8000;
        /// <summary>In degrees, from top to bottom of the picture, and how much wider than high it is.</summary>
        public double yaw = 20, pitch = 55, view = 40, aspect = 16 / 9.0;
        /// <summary>The free part of the screen: -1 is the left and the lower edge, 1 the right and the upper one.</summary>
        public double left = -0.92, right = 0.92, low = -0.36, high = 0.84;

        public P pivot;
        public double zoom;

        /// <summary>Goes as near as it can with all of these in sight. The heights are those of the map.</summary>
        public Lens Fit(IReadOnlyList<P> all, double ground)
        {
            V at = new V((all.Min(p => p.x) + all.Max(p => p.x)) / 2, (all.Min(p => p.z) + all.Max(p => p.z)) / 2); double t = Math.Tan(view * Math.PI / 360), yawed = yaw * Math.PI / 180; V ahead = new V(Math.Sin(yawed), Math.Cos(yawed)), side = new V(ahead.z, -ahead.x);
            for (zoom = kNearest; ; zoom = Math.Min(kFarthest, zoom * 1.05))
            {
                bool fits = false;
                for (int i = 0; i < 6 && !fits; i++)
                {
                    pivot = new P(at, ground); double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9; bool behind = false;
                    foreach (var p in all) { if (!On(p, out double x, out double y)) { behind = true; break; } x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
                    if (behind) break; fits = x0 >= left && x1 <= right && y0 >= low && y1 <= high; if (fits) return this;
                    if (x1 - x0 > right - left || y1 - y0 > high - low) break;
                    at = at + side * (((x0 + x1) - (left + right)) / 2 * zoom * t * aspect) + ahead * (((y0 + y1) - (low + high)) / 2 * zoom * t / Math.Sin(pitch * Math.PI / 180));
                }
                if (zoom >= kFarthest) return this;
            }
        }

        /// <summary>Where a place is on the screen. False when it lies behind the camera.</summary>
        internal bool On(P p, out double x, out double y)
        {
            double yawed = yaw * Math.PI / 180, tilt = pitch * Math.PI / 180, t = Math.Tan(view * Math.PI / 360); V ahead = new V(Math.Sin(yawed), Math.Cos(yawed)), side = new V(ahead.z, -ahead.x), d = p.Flat - pivot.Flat;
            double far = d.x * ahead.x + d.z * ahead.z, up = p.y - pivot.y, depth = zoom + far * Math.Cos(tilt) - up * Math.Sin(tilt); x = y = 0; if (depth < 1) return false;
            x = (d.x * side.x + d.z * side.z) / (depth * t * aspect); y = (far * Math.Sin(tilt) + up * Math.Cos(tilt)) / (depth * t); return true;
        }
    }
}
