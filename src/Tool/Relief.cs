using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Instachange
{
    /// <summary>
    /// A piece of the land as the preview shows it, out of the way of the roads and with a ditch or raised land in it: a height for each place of the game's map, and which parts differ from the land as it is.
    /// Knows nothing of the game, and changes nothing in it.
    /// </summary>
    internal sealed class Relief
    {
        /// <summary>Its first place in the map, and how many there are each way.</summary>
        public readonly int x, z, wide, deep;
        /// <summary>The heights as the game has them, 0 to 65535, row by row.</summary>
        public readonly ushort[] heights;
        /// <summary>The parts that differ, as { first x, first z, how wide, how deep }, counted in places from the first one. They don't overlap.</summary>
        public readonly List<int[]> parts = new List<int[]>();

        /// <summary>The land shows so far under the roads, in metres, so that it doesn't show through them. The game does that itself once they are built.</summary>
        public const double kUnder = 0.4;
        private const int kPart = 4;

        /// <summary>A short straight piece of a road as the preview draws it: where its middle begins and ends, how high, and half its width there.</summary>
        public struct Strip
        {
            public RampSolver.V from, to; public double fromY, toY, fromHalf, toHalf;
            /// <summary>It lies between upright walls, so the land beside it stays.</summary>
            public bool walls;
        }

        /// <summary>The land makes way for a road a little beyond its border, because there is a height only every few metres. From there it rises as beside a road that is built.</summary>
        private const double kBeside = 3, kRise = 1.4, kWall = 10;

        /// <summary>
        /// ditch: or null. first: where the middle of the place 0, 0 of the map lies. step: from place to place. high, low: a height is so many metres at 65535, and at 0. now: the land as it is, for this piece.
        /// roads: what the preview draws, without tunnels. Land that would cover them is shown under them, as the game moves it once they are built.
        /// </summary>
        public Relief(Ditch ditch, double sides, int x, int z, int wide, int deep, ushort[] now, RampSolver.V first, RampSolver.V step, double high, double low, IEnumerable<Strip> roads = null)
        {
            this.x = x; this.z = z; this.wide = wide; this.deep = deep; heights = now; int across = (wide + kPart - 1) / kPart, down = (deep + kPart - 1) / kPart; var on = new bool[across * down]; double per = (high - low) / 65535;
            // Between two places the height runs evenly, so the ones beside it count too.
            Action<int, int, double> set = (i, j, then) =>
            {
                heights[i + j * wide] = (ushort)Math.Round(Math.Max(0, Math.Min(65535, (then - low) / per)));
                for (int q = Math.Max(0, j - 1) / kPart, qe = Math.Min(deep - 1, j + 1) / kPart; q <= qe; q++) for (int p = Math.Max(0, i - 1) / kPart, pe = Math.Min(wide - 1, i + 1) / kPart; p <= pe; p++) on[p + q * across] = true;
            };
            if (ditch != null) Parallel.For(0, deep, j =>
            {
                for (int i = 0; i < wide; i++)
                {
                    double was = now[i + j * wide] * per + low, then = ditch.Shaped(new RampSolver.V(first.x + (x + i) * step.x, first.z + (z + j) * step.z), was, sides); if (then == was) continue;
                    then -= kUnder; if (ditch.raised && then <= was) continue; set(i, j, then);
                }
            });
            if (roads != null) foreach (var r in roads)
            {
                RampSolver.V way = r.to - r.from; double length = way.Length; if (length < 1e-3) continue; way = way * (1 / length); double rise = r.walls ? kWall : kRise, bottom = Math.Min(r.fromY, r.toY) - kUnder, half = Math.Max(r.fromHalf, r.toHalf), top = 0;
                // Only as far as the land stands above it. That is looked up first near the road, then as far as its sides go.
                double far = half + kBeside + step.x;
                for (int pass = 0; pass < 2; pass++)
                {
                    int i0 = Math.Max(0, (int)Math.Ceiling((Math.Min(r.from.x, r.to.x) - far - first.x) / step.x) - x), i1 = Math.Min(wide - 1, (int)Math.Floor((Math.Max(r.from.x, r.to.x) + far - first.x) / step.x) - x);
                    int j0 = Math.Max(0, (int)Math.Ceiling((Math.Min(r.from.z, r.to.z) - far - first.z) / step.z) - z), j1 = Math.Min(deep - 1, (int)Math.Floor((Math.Max(r.from.z, r.to.z) + far - first.z) / step.z) - z);
                    for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++)
                    {
                        double land = heights[i + j * wide] * per + low; if (pass == 0) { top = Math.Max(top, land - bottom); continue; } if (land <= bottom) continue;
                        double dx = first.x + (x + i) * step.x - r.from.x, dz = first.z + (z + j) * step.z - r.from.z, along = dx * way.x + dz * way.z, t = Math.Max(0, Math.Min(1, along / length)), beyond = Math.Max(0, Math.Max(-along, along - length) - kBeside), aside = Math.Max(0, Math.Abs(dx * way.z - dz * way.x) - r.fromHalf - (r.toHalf - r.fromHalf) * t - kBeside);
                        double then = r.fromY + (r.toY - r.fromY) * t - kUnder + rise * (beyond + aside); if (then < land - per) set(i, j, then);
                    }
                    if (top <= 0) break; far = half + kBeside + top / rise + step.x;
                }
            }
            // Few large parts instead of many small ones.
            for (int q = 0; q < down; q++) for (int p = 0; p < across; p++)
            {
                if (!on[p + q * across]) continue; int e = p; while (e < across && on[e + q * across]) e++; int f = q + 1; while (f < down && All(on, across, p, e, f)) f++;
                for (int b = q; b < f; b++) for (int a = p; a < e; a++) on[a + b * across] = false;
                parts.Add(new[] { p * kPart, q * kPart, Math.Min(wide, e * kPart) - p * kPart, Math.Min(deep, f * kPart) - q * kPart });
            }
        }

        private static bool All(bool[] on, int across, int from, int to, int row) { for (int i = from; i < to; i++) if (!on[i + row * across]) return false; return true; }
    }
}
