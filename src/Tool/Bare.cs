using System;
using System.Collections.Generic;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// The land around a plan without the roads that it replaces. The heights that the game counts with have every road pressed into them, and what an old road did to the land goes with it when the plan is built.
    /// So near those the land's own heights count, and near everything that stays those of the game. Knows nothing of the game. See docs/game.md, "The land in the preview".
    /// </summary>
    internal sealed class Bare
    {
        /// <summary>Its first place in the map, and how many there are each way.</summary>
        public readonly int x, z, wide, deep;
        public readonly ushort[] heights;
        /// <summary>Places that are higher or lower than in the game's heights now, by their place in heights.</summary>
        public readonly bool[] changed;
        /// <summary>The corners of what is changed. from.x lies above to.x when nothing is.</summary>
        public V from = new V(1e9, 1e9), to = new V(-1e9, -1e9);
        public bool Any => from.x <= to.x;
        private readonly V m_First, m_Step;
        private readonly double m_Per, m_Low;
        /// <summary>So far beside a road the game moves the land (NetUtils.GetTerrainSmoothingWidth).</summary>
        public const double kSides = 8;

        /// <summary>
        /// now: the heights that the game counts with, own: the land's own ones, both for this piece, row by row. first: where the place 0, 0 of the map lies. gone, stay: roads with half their widths. closed: where houses and the like stay.
        /// </summary>
        public Bare(int x, int z, int wide, int deep, ushort[] now, ushort[] own, V first, V step, double high, double low, IEnumerable<KeyValuePair<Curved, double>> gone, IEnumerable<KeyValuePair<Curved, double>> stay, Func<V, bool> closed)
        {
            this.x = x; this.z = z; this.wide = wide; this.deep = deep; heights = now; changed = new bool[wide * deep]; m_First = new V(first.x + x * step.x, first.z + z * step.z); m_Step = step; m_Per = (high - low) / 65535; m_Low = low; double more = Math.Max(step.x, step.z);
            var near = new bool[wide * deep]; bool any = false; foreach (var r in gone) any |= Mark(near, r.Key, r.Value + kSides + more, true); if (!any) return; foreach (var r in stay) Mark(near, r.Key, r.Value + kSides, false);
            for (int j = 0, k = 0; j < deep; j++) for (int i = 0; i < wide; i++, k++)
            {
                if (!near[k] || own[k] == now[k]) continue; var v = new V(m_First.x + i * step.x, m_First.z + j * step.z); if (closed != null && closed(v)) continue; heights[k] = own[k]; changed[k] = true;
                if (v.x < from.x) from.x = v.x; if (v.z < from.z) from.z = v.z; if (v.x > to.x) to.x = v.x; if (v.z > to.z) to.z = v.z;
            }
        }

        private bool Mark(bool[] on, Curved c, double far, bool set)
        {
            bool any = false; int n = Math.Max(1, (int)Math.Ceiling(c.Length / 12)); P a = c.At(0);
            for (int q = 1; q <= n; q++)
            {
                P b = c.At(q / (double)n); double wx = b.x - a.x, wz = b.z - a.z, l = wx * wx + wz * wz;
                int i0 = Math.Max(0, (int)Math.Ceiling((Math.Min(a.x, b.x) - far - m_First.x) / m_Step.x)), i1 = Math.Min(wide - 1, (int)Math.Floor((Math.Max(a.x, b.x) + far - m_First.x) / m_Step.x)), j0 = Math.Max(0, (int)Math.Ceiling((Math.Min(a.z, b.z) - far - m_First.z) / m_Step.z)), j1 = Math.Min(deep - 1, (int)Math.Floor((Math.Max(a.z, b.z) + far - m_First.z) / m_Step.z));
                for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++)
                {
                    double dx = m_First.x + i * m_Step.x - a.x, dz = m_First.z + j * m_Step.z - a.z, t = l < 1e-9 ? 0 : Math.Max(0, Math.Min(1, (dx * wx + dz * wz) / l)); dx -= wx * t; dz -= wz * t; if (dx * dx + dz * dz > far * far) continue; on[i + j * wide] = set; any = true;
                }
                a = b;
            }
            return any;
        }

        /// <summary>How high the land lies once the old roads are gone. beyond: the heights elsewhere. They are asked for each time and never kept here: the game writes its own ones anew in place and frees them with the city, so work beside the game has to bring a copy (City.Still).</summary>
        public Func<V, double> Over(Func<V, double> beyond) => v => Ground(v, beyond);

        private double Ground(V v, Func<V, double> beyond)
        {
            double fx = (v.x - m_First.x) / m_Step.x, fz = (v.z - m_First.z) / m_Step.z; if (!Any || !(fx >= 0 && fz >= 0 && fx < wide - 1 && fz < deep - 1)) return beyond(v); int i = (int)fx, j = (int)fz, k = i + j * wide; if (!(changed[k] || changed[k + 1] || changed[k + wide] || changed[k + wide + 1])) return beyond(v); fx -= i; fz -= j;
            return ((heights[k] * (1 - fx) + heights[k + 1] * fx) * (1 - fz) + (heights[k + wide] * (1 - fx) + heights[k + wide + 1] * fx) * fz) * m_Per + m_Low;
        }
    }
}
