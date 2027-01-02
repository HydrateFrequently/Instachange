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
            /// <summary>It lies on the ground, so the game also fills the land up to it.</summary>
            public bool lifts;
            /// <summary>It lies in a tunnel. There the land is only filled up over it.</summary>
            public bool buried;
            /// <summary>How far from the curve the land may come up at most, and has to come up at least: at the left border, in the middle, and at the right border. middle: so much of the width, from 0 to 1, is as high as the middle.</summary>
            public double lowLeft, low, lowRight, topLeft, top, topRight, middle;
            /// <summary>Beside this border or past this end the same road goes on, so nothing runs out there.</summary>
            public bool innerLeft, innerRight, begins, ends;
        }

        /// <summary>The land makes way for a road a little beyond its border, because there is a height only every few metres.</summary>
        private const double kBeside = 3, kSides = Bare.kSides, kWall = 10;
        /// <summary>Where the roads are cut out of the land: between two heights it may come up so far over the border of a road, and so much more per metre beside it, so far. The cut takes that away.</summary>
        private const double kOver = 0.3, kSlant = 0.2, kGap = 4.5;
        /// <summary>The roads of the preview are cut out of the land as built ones are, so it can lie as it will.</summary>
        private readonly bool m_Cut;

        /// <summary>
        /// ditch, banks, bare (the land without the roads that are replaced): or null. first: where the middle of the place 0, 0 of the map lies. step: from place to place. high, low: a height is so many metres at 65535, and at 0. now: the land as it is, for this piece.
        /// roads: what the preview draws. Land that would cover them is shown under them, as the game moves it once they are built. cut: they are cut out of it too.
        /// </summary>
        public Relief(Ditch ditch, double sides, int x, int z, int wide, int deep, ushort[] now, RampSolver.V first, RampSolver.V step, double high, double low, ICollection<Strip> roads = null, Banks banks = null, Bare bare = null, bool cut = false)
        {
            m_Cut = cut; this.x = x; this.z = z; this.wide = wide; this.deep = deep; heights = now; int across = (wide + kPart - 1) / kPart, down = (deep + kPart - 1) / kPart; var on = new bool[across * down]; double per = (high - low) / 65535;
            // Between two places the height runs evenly, so the ones beside it count too.
            Action<int, int> mark = (i, j) =>
            {
                for (int q = Math.Max(0, j - 1) / kPart, qe = Math.Min(deep - 1, j + 1) / kPart; q <= qe; q++) for (int p = Math.Max(0, i - 1) / kPart, pe = Math.Min(wide - 1, i + 1) / kPart; p <= pe; p++) on[p + q * across] = true;
            };
            Action<int, int, double> set = (i, j, then) => { heights[i + j * wide] = (ushort)Math.Round(Math.Max(0, Math.Min(65535, (then - low) / per))); mark(i, j); };
            if (bare != null && bare.Any) for (int j = Math.Max(z, bare.z), je = Math.Min(z + deep, bare.z + bare.deep); j < je; j++) for (int i = Math.Max(x, bare.x), ie = Math.Min(x + wide, bare.x + bare.wide); i < ie; i++)
            {
                int k = i - bare.x + (j - bare.z) * bare.wide; if (!bare.changed[k]) continue; heights[i - x + (j - z) * wide] = bare.heights[k]; mark(i - x, j - z);
            }
            banks?.Shape(heights, wide, deep, new RampSolver.V(first.x + x * step.x, first.z + z * step.z), step, high, low, (i, j, h) => mark(i, j));
            if (ditch != null) Parallel.For(0, deep, j =>
            {
                for (int i = 0; i < wide; i++)
                {
                    double was = now[i + j * wide] * per + low, then = ditch.Shaped(new RampSolver.V(first.x + (x + i) * step.x, first.z + (z + j) * step.z), was, sides); if (then == was) continue;
                    if (!cut) then -= kUnder; if (ditch.raised && then <= was) continue; set(i, j, then);
                }
            });
            if (roads != null && roads.Count > 0) Under(roads, on, across, first, step, per, low);
            // Few large parts instead of many small ones.
            for (int q = 0; q < down; q++) for (int p = 0; p < across; p++)
            {
                if (!on[p + q * across]) continue; int e = p; while (e < across && on[e + q * across]) e++; int f = q + 1; while (f < down && All(on, across, p, e, f)) f++;
                for (int b = q; b < f; b++) for (int a = p; a < e; a++) on[a + b * across] = false;
                parts.Add(new[] { p * kPart, q * kPart, Math.Min(wide, e * kPart) - p * kPart, Math.Min(deep, f * kPart) - q * kPart });
            }
        }

        /// <summary>
        /// What the game does to the land for the roads of the preview once they are built (TerrainSystem.CullRoadsJob): under each of them it comes down to the road, under one on the ground also up to it, and beside it that runs out over 8 m. Each from the land as it was,
        /// so that a road made of many pieces does it once. At each place only the nearest road counts, and of those that lie on it the one that takes the land down: where a bank meets a bridge the game test of 31 December 2026 showed the land up to 1.8 m higher than it was built, as every road could lift it.
        /// Last comes room for the roads themselves, as the heights lie some metres apart, and more of it where the roads are not cut out of the land. This runs thousands of times in one frame of the game, so it counts in the numbers of the map and makes nothing new.
        /// </summary>
        private void Under(IEnumerable<Strip> roads, bool[] on, int across, RampSolver.V first, RampSolver.V step, double per, double low)
        {
            int all = heights.Length; if (s_Near == null || s_Near.Length < all) { s_Near = new float[all]; s_Down = new float[all]; s_Up = new float[all]; } float[] near = s_Near, down = s_Down, up = s_Up; for (int k = 0; k < all; k++) near[k] = float.MaxValue;
            foreach (var r in roads) if (m_Cut || !r.walls && !r.buried) Pass(r, false, on, across, first, step, per, low);
            for (int j = 0, k = 0; j < deep; j++) for (int i = 0; i < wide; i++, k++) { if (near[k] > kSides) continue; double was = heights[k], then = Math.Min(down[k], Math.Max(up[k], was)); then += (was - then) * near[k] / kSides; if (Math.Abs(then - was) > 1) Put(i, j, k, then, on, across); }
            foreach (var r in roads) if (!r.buried && !(m_Cut && r.walls)) Pass(r, true, on, across, first, step, per, low);
        }
        /// <summary>For each place: how far beside the nearest road it lies, how high the land may be there at most, and has to be at least.</summary>
        [ThreadStatic] private static float[] s_Near, s_Down, s_Up;
        /// <summary>Roads that are as near as each other, in metres.</summary>
        private const float kSame = 0.05f;

        private void Put(int i, int j, int k, double then, bool[] on, int across)
        {
            heights[k] = then <= 0 ? (ushort)0 : then >= 65535 ? (ushort)65535 : (ushort)(then + 0.5);
            int q0 = (j > 0 ? j - 1 : 0) / kPart, q1 = (j + 1 < deep ? j + 1 : j) / kPart, p0 = (i > 0 ? i - 1 : 0) / kPart, p1 = (i + 1 < wide ? i + 1 : i) / kPart; on[p0 + q0 * across] = true; if (p1 != p0) on[p1 + q0 * across] = true; if (q1 != q0) { on[p0 + q1 * across] = true; on[p1 + q1 * across] = true; }
        }

        /// <summary>Notes where this road is the nearest, or, with room, takes the land out of its way.</summary>
        private void Pass(Strip r, bool room, bool[] on, int across, RampSolver.V first, RampSolver.V step, double per, double low)
        {
            double wx = r.to.x - r.from.x, wz = r.to.z - r.from.z, length = Math.Sqrt(wx * wx + wz * wz); if (length < 1e-3) return; wx /= length; wz /= length; float[] nearest = s_Near, downs = s_Down, ups = s_Up; double y = (r.fromY - (m_Cut ? 0 : kUnder) - low) / per, climb = (r.toY - r.fromY) / per, wider = r.toHalf - r.fromHalf, sx = step.x, sz = step.z, ox = first.x + x * sx - r.from.x, oz = first.z + z * sz - r.from.z;
            // Two heights beside each other lie so far apart at most. One farther beside the road than that can't reach over its border.
            double apart = Math.Sqrt(sx * sx + sz * sz), surface = Math.Max(-2, Math.Min(0, Math.Min(r.low, Math.Min(r.lowLeft, r.lowRight)))) / per, reach = room ? m_Cut ? Math.Min(kGap, apart * 0.99) : kBeside + 2 : kSides, wall = kWall / per, far = Math.Max(r.fromHalf, r.toHalf) + reach; int i0 = Math.Max(0, (int)Math.Ceiling((Math.Min(0, wx * length) - far - ox) / sx)), i1 = Math.Min(wide - 1, (int)Math.Floor((Math.Max(0, wx * length) + far - ox) / sx)), j0 = Math.Max(0, (int)Math.Ceiling((Math.Min(0, wz * length) - far - oz) / sz)), j1 = Math.Min(deep - 1, (int)Math.Floor((Math.Max(0, wz * length) + far - oz) / sz));
            for (int j = j0; j <= j1; j++)
            {
                double dz = oz + j * sz; for (int i = i0, k = i0 + j * wide; i <= i1; i++, k++)
                {
                    double dx = ox + i * sx, along = dx * wx + dz * wz, aside = dx * wz - dz * wx, t = along / length, away = 0; bool onLeft = aside < 0; if (onLeft) aside = -aside; if (t < 0) { t = 0; away = -along; if (r.begins && away > 0.01) continue; } else if (t > 1) { t = 1; away = along - length; if (r.ends && away > 0.01) continue; }
                    double half = r.fromHalf + wider * t, over = aside - half; if (over > 0) { if ((onLeft ? r.innerLeft : r.innerRight) && over > 0.01) continue; away = room ? Math.Max(away, over) : Math.Sqrt(away * away + over * over); } if (away > reach) continue; double road = y + climb * t;
                    if (room)
                    {
                        // Where a wall stands the land has to stay: the game draws the top of the wall as high as the land there, so with the land out of the way the preview had no wall (R, 31 December 2026: "something you'd want to know before building it").
                        if (m_Cut && (over > 0 ? onLeft ? r.lowLeft : r.lowRight : r.low) > 1) continue; double then = road + surface + (m_Cut ? Math.Max(kOver + kSlant * away, kOver * apart / (apart - away)) / per : wall * Math.Max(0, away - kBeside)); if (then < heights[k] - 1) Put(i, j, k, then, on, across); continue;
                    }
                    if (away > nearest[k] + kSame) continue; double q = half > 1e-6 ? aside / half : 1, part = q <= r.middle ? 0 : q >= 1 ? 1 : (q - r.middle) / (1 - r.middle);
                    float down = r.buried ? float.MaxValue : (float)(road + (r.low + ((onLeft ? r.lowLeft : r.lowRight) - r.low) * part) / per), up = r.lifts ? (float)(road + (r.top + ((onLeft ? r.topLeft : r.topRight) - r.top) * part) / per) : -float.MaxValue;
                    if (away < nearest[k] - kSame) { nearest[k] = (float)away; downs[k] = down; ups[k] = up; } else { nearest[k] = Math.Min(nearest[k], (float)away); downs[k] = Math.Min(downs[k], down); ups[k] = Math.Max(ups[k], up); }
                }
            }
        }

        /// <summary>Its height at a place, counted in places of the whole map from the middle of the first one, or null outside of it.</summary>
        public double? At(double i, double j)
        {
            i -= x; j -= z; if (!(i >= 0 && j >= 0 && i < wide - 1 && j < deep - 1)) return null; int a = (int)i, b = (int)j, k = a + b * wide; i -= a; j -= b; return (heights[k] * (1 - i) + heights[k + 1] * i) * (1 - j) + (heights[k + wide] * (1 - i) + heights[k + wide + 1] * i) * j;
        }

        private static bool All(bool[] on, int across, int from, int to, int row) { for (int i = from; i < to; i++) if (!on[i + row * across]) return false; return true; }
    }
}
