using System;

namespace RampSolver
{
    /// <summary>
    /// Whether two finished pieces lie in each other where the game would mark them as "Overlapping items" (Game.Net.ValidationHelpers, read on 1 January 2027): their heights meet, they have no node in common, and there
    /// is less between their middles than half of each. A bridge is 1 m wider than the same road on the ground: 17 m for three lanes, measured on the roads of the owner's recordings.
    /// </summary>
    internal static class Touch
    {
        /// <summary>By how much two bridges together are wider than the plan says at their sides, and what is left free beyond that.</summary>
        private const double kBridges = 1, kSpare = 0.2;
        /// <summary>What a road takes up above and below its surface, together.</summary>
        private const double kDeep = 7;
        private const int kCuts = 12;

        /// <summary>The first two pieces that touch, or null.</summary>
        internal static Tuple<Bit, Bit> First(Pieces cut)
        {
            int n = cut.bits.Count; var lines = new P[n][]; var box = new double[n * 6];
            for (int i = 0; i < n; i++)
            {
                var b = cut.bits[i]; int k = i * 6; double half = b.width / 2 + kBridges / 2;
                box[k] = Math.Min(Math.Min(b.a.x, b.b.x), Math.Min(b.c.x, b.d.x)) - half; box[k + 1] = Math.Max(Math.Max(b.a.x, b.b.x), Math.Max(b.c.x, b.d.x)) + half;
                box[k + 2] = Math.Min(Math.Min(b.a.z, b.b.z), Math.Min(b.c.z, b.d.z)) - half; box[k + 3] = Math.Max(Math.Max(b.a.z, b.b.z), Math.Max(b.c.z, b.d.z)) + half;
                box[k + 4] = Math.Min(Math.Min(b.a.y, b.b.y), Math.Min(b.c.y, b.d.y)); box[k + 5] = Math.Max(Math.Max(b.a.y, b.b.y), Math.Max(b.c.y, b.d.y)) + kDeep;
            }
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                {
                    Bit a = cut.bits[i], b = cut.bits[j]; if (a.from == b.from || a.from == b.to || a.to == b.from || a.to == b.to) continue; int p = i * 6, q = j * 6;
                    if (box[p] > box[q + 1] || box[q] > box[p + 1] || box[p + 2] > box[q + 3] || box[q + 2] > box[p + 3] || box[p + 4] > box[q + 5] || box[q + 4] > box[p + 5]) continue;
                    double near = (a.width + b.width) / 2 + kBridges + kSpare; if (Near(lines[i] ?? (lines[i] = Line(a)), lines[j] ?? (lines[j] = Line(b)), near) || Near(lines[j], lines[i], near)) { if (Together(cut, a, b)) continue; return Tuple.Create(a, b); }
                }
            return null;
        }

        /// <summary>Whether they end at one node after all: the two ramps of a leg, at a road that is there and has both directions. In the plan each has an end of its own, a few metres apart.</summary>
        private static bool Together(Pieces cut, Bit a, Bit b)
        {
            if (cut.plan.joined.Count == 0 || a.track == b.track || !cut.plan.goes.TryGetValue(a.track, out int leg) || !cut.plan.goes.TryGetValue(b.track, out int other) || leg != other || !cut.plan.joined.ContainsKey(Spiral.kLeg + leg)) return false;
            foreach (int m in new[] { a.from, a.to }) foreach (int n in new[] { b.from, b.to })
            {
                P p = m == a.from ? a.a : a.d, q = n == b.from ? b.a : b.d; if ((p.Flat - q.Flat).Length > kOne) continue; int ends = 0; foreach (var x in cut.bits) ends += (x.from == m || x.to == m ? 1 : 0) + (x.from == n || x.to == n ? 1 : 0); if (ends == 2) return true;
            }
            return false;
        }
        private const double kOne = 10;

        /// <summary>Whether a point of the one lies nearer than that to the other, at about the same height.</summary>
        private static bool Near(P[] a, P[] b, double near)
        {
            foreach (var p in a)
                for (int i = 1; i < b.Length; i++)
                {
                    double x = b[i - 1].x, z = b[i - 1].z, dx = b[i].x - x, dz = b[i].z - z, on = dx * dx + dz * dz, t = on < 1e-9 ? 0 : ((p.x - x) * dx + (p.z - z) * dz) / on; if (t < 0 || t > 1) continue; // beyond its ends a piece is cut off straight
                    double ex = p.x - x - dx * t, ez = p.z - z - dz * t; if (ex * ex + ez * ez < near * near && Math.Abs(p.y - b[i - 1].y - (b[i].y - b[i - 1].y) * t) < kDeep) return true;
                }
            return false;
        }

        private static P[] Line(Bit b)
        {
            var r = new P[kCuts + 1]; for (int i = 0; i <= kCuts; i++) { double t = i / (double)kCuts; r[i] = new P(b.At(t), b.Height(t)); }
            return r;
        }
    }
}
