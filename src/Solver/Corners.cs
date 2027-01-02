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

        /// <summary>
        /// The same for bridges as the game builds them. It cuts a piece that is longer than bridge in equal parts, and one that comes down to kRaised above the land near that place; then a joint has only the part beside it. On one two-way road, where
        /// a ramp joins at one end and another leaves at the other, the second joint takes some of it too. Measured on the 177 spirals that the game's own code judged on 1 January 2027: it refused those where such a part was all joint.
        /// over: how high a place is above the land.
        /// </summary>
        internal static double Worst(IReadOnlyList<Bit> bits, double bridge, Func<P, double> over)
        {
            var at = new Dictionary<int, List<Bit>>(); foreach (var b in bits) foreach (int n in new[] { b.from, b.to }) { if (!at.TryGetValue(n, out var l)) at[n] = l = new List<Bit>(); l.Add(b); }
            double r = 0; foreach (var b in bits)
            {
                bool starts = at[b.from].Count > 2, ends = at[b.to].Count > 2; if (!starts && !ends) continue; double run = b.Run(); if (run < 1) continue; double one = Back(b, false, at[b.from]), two = Back(b, true, at[b.to]);
                if (b.twoWay && starts && ends) { double least = kPasses * (b.width + 1); r = Math.Max(r, (Math.Max(one, least) + Math.Max(two, least)) / run * kBoth); }
                int parts = PostList.Cuts(run + 0.8, bridge); /* one of 80.0 m was cut too */ r = Math.Max(r, parts == 1 ? (one + two) / run : Math.Max(one, two) * parts / run);
                double h0 = over(b.a), h1 = over(b.d); if ((h0 - kRaised) * (h1 - kRaised) >= 0) continue; double lo = 0, hi = 1; for (int i = 0; i < 12; i++) { double t = (lo + hi) / 2; if ((over(new P(b.At(t), b.Height(t))) - kRaised) * (h0 - kRaised) > 0) lo = t; else hi = t; }
                double first = lo * run, last = run - first; if (first > kStep && last > kStep) r = Math.Max(r, Math.Max(one / Math.Max(kShort, first - kStep), two / Math.Max(kShort, last - kStep)));
            }
            return r;
        }
        /// <summary>A road is on a bank below this height and on a bridge above it. Where a piece passes it, the game cuts it, at a step of kStep metres, and leaves no part under kShort.</summary>
        private const double kRaised = 4, kStep = 4, kShort = 12;
        /// <summary>What a joint takes from a road that goes on past it, in widths of the road, and how much of a piece between two joints counts.</summary>
        private const double kPasses = 0.7, kBoth = 0.88;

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
