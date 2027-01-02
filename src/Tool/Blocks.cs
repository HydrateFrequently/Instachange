using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>The places near an interchange where the land must stay as it is, as plain shapes: see Banks. Knows nothing of the game.</summary>
    internal sealed class Blocks
    {
        /// <summary>A rectangle: its middle, its direction, and half its size across and along that.</summary>
        private struct Box { public V at, way; public double across, along; }
        private readonly Dictionary<long, List<Box>> m_Cells = new Dictionary<long, List<Box>>();
        /// <summary>So deep a cable or pipe lies below everything that is done to the land above it.</summary>
        private const double kShallow = 4;
        private const double kCell = 40;

        private static int Floor(double v) => (int)Math.Floor(v / kCell);
        private static long Cell(int x, int z) => ((long)x << 32) ^ (uint)z;

        private void Add(Box b)
        {
            double r = Math.Sqrt(b.across * b.across + b.along * b.along) + 6; for (int x = Floor(b.at.x - r), e = Floor(b.at.x + r); x <= e; x++) for (int z = Floor(b.at.z - r), f = Floor(b.at.z + r); z <= f; z++) { long c = Cell(x, z); if (!m_Cells.TryGetValue(c, out var l)) m_Cells[c] = l = new List<Box>(); l.Add(b); }
        }

        private static bool In(Box b, V v, double more = 0) { V d = v - b.at; return Math.Abs(d.x * b.way.x + d.z * b.way.z) <= b.along + more && Math.Abs(d.x * b.way.z - d.z * b.way.x) <= b.across + more; }

        /// <summary>way: where its front looks, with length 1. roads: those of the plan with half their widths. A house that one of them runs through doesn't stay.</summary>
        public void House(V at, V way, double across, double along, List<KeyValuePair<Curved, double>> roads)
        {
            var b = new Box { at = at, way = way, across = across, along = along }; double r = Math.Sqrt(across * across + along * along);
            foreach (var x in roads)
            {
                var c = x.Key; double far = r + x.Value; if (Math.Min(Math.Min(c.a.x, c.b.x), Math.Min(c.c.x, c.d.x)) > at.x + far || Math.Max(Math.Max(c.a.x, c.b.x), Math.Max(c.c.x, c.d.x)) < at.x - far || Math.Min(Math.Min(c.a.z, c.b.z), Math.Min(c.c.z, c.d.z)) > at.z + far || Math.Max(Math.Max(c.a.z, c.b.z), Math.Max(c.c.z, c.d.z)) < at.z - far) continue;
                int n = Math.Max(1, (int)Math.Ceiling(c.Length / 4)); for (int i = 0; i <= n; i++) if (In(b, c.At(i / (double)n).Flat, x.Value)) return;
            }
            Add(b);
        }

        public void Foot(V at, double half) => Add(new Box { at = at, way = new V(0, 1), across = half, along = half });

        /// <summary>A path, cable or pipe, where it lies less than 4 m below the land.</summary>
        public void Line(Curved c, double half, Func<V, double> ground)
        {
            int n = Math.Max(1, (int)Math.Ceiling(c.Length / 8)); for (int i = 0; i < n; i++) { double t = (i + 0.5) / n; var p = c.At(t); if (ground(p.Flat) - p.y < kShallow) Add(new Box { at = p.Flat, way = c.Along(t), across = half, along = c.Length / n / 2 + 0.5 }); }
        }

        /// <summary>With a little room, because sides are looked at only every few metres.</summary>
        public bool At(V v) => m_Cells.TryGetValue(Cell(Floor(v.x), Floor(v.z)), out var l) && l.Any(b => In(b, v, 4));
    }
}
