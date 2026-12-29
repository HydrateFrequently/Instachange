using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>
    /// Whether the pieces of a plan are long enough for the joints at their two ends. The game cuts a road back from a node until its border is clear of the
    /// other roads there. Where the two ends together take nearly the whole piece, its surface folds, and the game says "Invalid shape".
    /// </summary>
    internal static class Corners
    {
        /// <summary>From this part of a piece on it gets too tight. The game took single points with 0.98 to 1.01, so this leaves room for land and bends.</summary>
        private const double kTight = 0.86;

        /// <summary>How much too tight all pieces are together: 0 is good, and a piece with nothing left counts about 1.</summary>
        internal static double Tight(IReadOnlyList<Bit> bits)
        {
            var at = new Dictionary<int, List<Bit>>(); foreach (var b in bits) foreach (int n in new[] { b.from, b.to }) { if (!at.TryGetValue(n, out var l)) at[n] = l = new List<Bit>(); l.Add(b); }
            double r = 0; foreach (var b in bits) if (b.length < 90 && at[b.from].Count > 2 | at[b.to].Count > 2) r += Math.Max(0, (Taken(b, at) - kTight) / (1 - kTight));
            return r;
        }

        /// <summary>The part of a piece that its two joints take.</summary>
        internal static double Taken(Bit b, Dictionary<int, List<Bit>> at)
        {
            double run = b.Run(); return run < 1 ? 0 : (Back(b, false, at[b.from]) + Back(b, true, at[b.to])) / run;
        }

        /// <summary>Metres from a node to where a piece is clear of all others that part from it to the side.</summary>
        internal static double Back(Bit b, bool end, List<Bit> others, Func<int, int> same = null)
        {
            same = same ?? (n => n); double most = 0, run = b.Run(); int node = same(end ? b.to : b.from); V away = Way(b, end);
            foreach (var o in others)
            {
                if (o == b) continue; bool far = same(o.to) == node && same(o.from) != node; if (Way(o, far).Dot(away) < -0.8) continue; // runs straight on
                double need = (b.width + o.width) / 2, step = 1.5; var line = Enumerable.Range(0, 41).Select(i => o.At(i / 40.0)).ToArray();
                for (double s = 0; s <= run; s += step)
                {
                    var q = b.At(end ? 1 - s / run : s / run); double d = 1e9; for (int i = 0; i < 40; i++) d = Math.Min(d, Off(q, line[i], line[i + 1]));
                    if (d >= need) break; most = Math.Max(most, s + step);
                }
            }
            return most;
        }

        private static V Way(Bit b, bool end) { V v = end ? b.At(0.9) - b.At(1) : b.At(0.1) - b.At(0); return v * (1 / Math.Max(1e-6, v.Length)); }

        private static double Off(V q, V a, V b) { V d = b - a; double t = Math.Max(0, Math.Min(1, (q - a).Dot(d) / Math.Max(1e-9, d.Dot(d)))); return (q - a - d * t).Length; }
    }
}
