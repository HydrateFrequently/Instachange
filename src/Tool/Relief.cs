using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Instachange
{
    /// <summary>
    /// A piece of the land as it will be with a ditch or raised land, for the preview: a height for each place of the game's map, and which parts differ from the land as it is.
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

        /// <summary>first: where the middle of the place 0, 0 of the map lies. step: from place to place. high, low: a height is so many metres at 65535, and at 0. now: the land as it is, for this piece.</summary>
        public Relief(Ditch ditch, double sides, int x, int z, int wide, int deep, ushort[] now, RampSolver.V first, RampSolver.V step, double high, double low)
        {
            this.x = x; this.z = z; this.wide = wide; this.deep = deep; heights = now; int across = (wide + kPart - 1) / kPart, down = (deep + kPart - 1) / kPart; var on = new bool[across * down]; double per = (high - low) / 65535;
            Parallel.For(0, deep, j =>
            {
                for (int i = 0; i < wide; i++)
                {
                    double was = now[i + j * wide] * per + low, then = ditch.Shaped(new RampSolver.V(first.x + (x + i) * step.x, first.z + (z + j) * step.z), was, sides); if (then == was) continue;
                    then -= kUnder; if (ditch.raised && then <= was) continue; heights[i + j * wide] = (ushort)Math.Round(Math.Max(0, Math.Min(65535, (then - low) / per)));
                    // Between two places the height runs evenly, so the ones beside it count too.
                    for (int q = Math.Max(0, j - 1) / kPart, qe = Math.Min(deep - 1, j + 1) / kPart; q <= qe; q++) for (int p = Math.Max(0, i - 1) / kPart, pe = Math.Min(wide - 1, i + 1) / kPart; p <= pe; p++) on[p + q * across] = true;
                }
            });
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
