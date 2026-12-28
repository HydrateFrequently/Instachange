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
            if (roads != null) foreach (var r in roads) Under(r, on, across, first, step, per, low);
            // Few large parts instead of many small ones.
            for (int q = 0; q < down; q++) for (int p = 0; p < across; p++)
            {
                if (!on[p + q * across]) continue; int e = p; while (e < across && on[e + q * across]) e++; int f = q + 1; while (f < down && All(on, across, p, e, f)) f++;
                for (int b = q; b < f; b++) for (int a = p; a < e; a++) on[a + b * across] = false;
                parts.Add(new[] { p * kPart, q * kPart, Math.Min(wide, e * kPart) - p * kPart, Math.Min(deep, f * kPart) - q * kPart });
            }
        }

        /// <summary>Puts the land under one piece of a road. This runs thousands of times in one frame of the game, so it counts in the numbers of the map and makes nothing new.</summary>
        private void Under(Strip r, bool[] on, int across, RampSolver.V first, RampSolver.V step, double per, double low)
        {
            double wx = r.to.x - r.from.x, wz = r.to.z - r.from.z, length = Math.Sqrt(wx * wx + wz * wz); if (length < 1e-3) return; wx /= length; wz /= length; double rise = (r.walls ? kWall : kRise) / per, y = (r.fromY - kUnder - low) / per, climb = (r.toY - r.fromY) / per, wider = r.toHalf - r.fromHalf, beside = Math.Max(r.fromHalf, r.toHalf) + kBeside;
            double sx = step.x, sz = step.z, ox = first.x + x * sx - r.from.x, oz = first.z + z * sz - r.from.z, bottom = Math.Max(0, y + Math.Min(0, climb)), near = beside + Math.Max(sx, sz), far = near;
            // First close to it. Only where the land there stands so high above it that its sides reach farther, all of them.
            for (int pass = 0; pass < 2; pass++)
            {
                int i0 = Math.Max(0, (int)Math.Ceiling((Math.Min(0, wx * length) - far - ox) / sx)), i1 = Math.Min(wide - 1, (int)Math.Floor((Math.Max(0, wx * length) + far - ox) / sx)), j0 = Math.Max(0, (int)Math.Ceiling((Math.Min(0, wz * length) - far - oz) / sz)), j1 = Math.Min(deep - 1, (int)Math.Floor((Math.Max(0, wz * length) + far - oz) / sz)), least = (int)bottom, top = 0;
                for (int j = j0; j <= j1; j++)
                {
                    double dz = oz + j * sz; for (int i = i0, k = i0 + j * wide; i <= i1; i++, k++)
                    {
                        int land = heights[k]; if (land <= least) continue; if (land > top) top = land; double dx = ox + i * sx, along = dx * wx + dz * wz, aside = dx * wz - dz * wx, t = along / length, away = 0; if (aside < 0) aside = -aside;
                        if (t < 0) { t = 0; if (-along > kBeside) away = -along - kBeside; } else if (t > 1) { t = 1; if (along - length > kBeside) away = along - length - kBeside; }
                        aside -= r.fromHalf + wider * t + kBeside; if (aside > 0) away += aside; double then = y + climb * t + rise * away; if (then >= land - 1) continue; heights[k] = then <= 0 ? (ushort)0 : (ushort)(then + 0.5);
                        int q0 = (j > 0 ? j - 1 : 0) / kPart, q1 = (j + 1 < deep ? j + 1 : j) / kPart, p0 = (i > 0 ? i - 1 : 0) / kPart, p1 = (i + 1 < wide ? i + 1 : i) / kPart; on[p0 + q0 * across] = true; if (p1 != p0) on[p1 + q0 * across] = true; if (q1 != q0) { on[p0 + q1 * across] = true; on[p1 + q1 * across] = true; }
                    }
                }
                far = beside + (top - bottom) / rise + Math.Max(sx, sz); if (top == 0 || far <= near + Math.Max(sx, sz)) break;
            }
        }

        private static bool All(bool[] on, int across, int from, int to, int row) { for (int i = from; i < to; i++) if (!on[i + row * across]) return false; return true; }
    }
}
