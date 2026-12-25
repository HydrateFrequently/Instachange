using System;
using System.Collections.Generic;

namespace RampSolver
{
    /// <summary>
    /// The closed line in the middle of a wide ring, driven to the left. All its sides lie equally far from the middle. At roundness 0 they are straight with a tight
    /// bend at each corner, at 1 the line is a circle, and between them the sides bow out while the corners open.
    /// </summary>
    internal sealed class Loop
    {
        private const double kPi = Math.PI, kStep = 1;

        private readonly V m_Middle;
        private readonly List<V> m_At = new List<V>();
        private readonly List<double> m_Heading = new List<double>(), m_Along = new List<double>();
        /// <summary>For each side: the distance along the line at its middle, and from there to the end of its even part and to the corner, on the way to the next side.</summary>
        public readonly double[] mid, even, half;
        /// <summary>The changes of its bends: where each begins and ends, and the bend (1 / radius) before and after.</summary>
        private readonly List<double[]> m_Changes = new List<double[]>();
        public double Length => m_Along[m_Along.Count - 1];

        /// <summary>towards: the directions from the middle to the sides, each further to the left than the one before, within one turn.</summary>
        public Loop(V middle, double[] towards, double distance, double roundness, double corner)
        {
            m_Middle = middle; int n = towards.Length; mid = new double[n]; even = new double[n]; half = new double[n]; double s = 0;
            for (int i = 0; i < n; i++)
            {
                double next = i + 1 < n ? towards[i + 1] : towards[0] + 2 * kPi, turn = next - towards[i]; var c = new Corner(turn / 2, distance, roundness, Math.Min(corner, distance));
                mid[i] = s; even[i] = c.even; half[i] = c.Half;
                // To the corner, and from there the same in a mirror.
                int steps = (int)Math.Ceiling(c.Half / kStep); var one = c.Places(steps, distance);
                for (int k = 0; k < steps; k++) Add(one[k].Key.Turn(towards[i]), one[k].Value + towards[i] + kPi / 2, s + c.Half * k / steps);
                V axis = V.Along(turn / 2);
                for (int k = steps; k > 0; k--) { V q = one[k].Key, m = axis * (2 * q.Dot(axis)) - q; Add(m.Turn(towards[i]), towards[i] + turn - one[k].Value + kPi / 2, s + c.Half * (2 - (double)k / steps)); }
                m_Changes.Add(new[] { s + c.even, s + c.even + c.change, c.side, c.tight }); m_Changes.Add(new[] { s + 2 * c.Half - c.even - c.change, s + 2 * c.Half - c.even, c.tight, c.side });
                s += 2 * c.Half;
            }
            Add(m_At[0] - middle, m_Heading[0] + 2 * kPi, s);
        }

        private void Add(V at, double heading, double along) { m_At.Add(m_Middle + at); m_Heading.Add(heading); m_Along.Add(along); }

        /// <summary>The place so many metres outside of the line, at a distance along it. Distances go on over the end and before the beginning.</summary>
        public V At(double s, double outside, out double heading)
        {
            double rounds = Math.Floor(s / Length); s -= rounds * Length; int k = m_Along.BinarySearch(s); if (k < 0) k = ~k - 1; k = Math.Max(0, Math.Min(m_Along.Count - 2, k));
            double f = (s - m_Along[k]) / (m_Along[k + 1] - m_Along[k]); double h = m_Heading[k] + (m_Heading[k + 1] - m_Heading[k]) * f; heading = h + rounds * 2 * kPi;
            return m_At[k] * (1 - f) + m_At[k + 1] * f + V.Right(h) * outside;
        }

        /// <summary>A track along the line, so many metres outside of it at each distance. At both ends it has to run beside the line.</summary>
        public Track Lay(string name, double from, double to, Func<double, double> outside)
        {
            var l = new List<V>(); int n = Math.Max(2, (int)Math.Ceiling((to - from) / 2)); for (int i = 0; i <= n; i++) { double s = from + (to - from) * i / n; l.Add(At(s, outside(s), out _)); }
            var t = Track.Through(name, Kind.Ramp, l); At(from, 0, out double a); At(to, 0, out double b); Finish(t, a, b); t.rough = Rough(from, to); return t;
        }

        /// <summary>Gives the ends of a track their exact headings, and counts how far it turns.</summary>
        public static void Finish(Track t, double from, double to)
        {
            double full = 2 * kPi * Math.Round((from - t.heading[0]) / (2 * kPi)); for (int i = 0; i < t.Count; i++) t.heading[i] += full;
            int last = t.Count - 1; t.heading[0] = from; t.heading[last] += Track.Wrap(to - t.heading[last]); t.turned = 0; for (int i = 1; i <= last; i++) t.turned += Math.Abs(t.heading[i] - t.heading[i - 1]);
        }

        /// <summary>How much the bends change per metre between two distances, squared and added up, as Path counts it.</summary>
        public double Rough(double from, double to)
        {
            double r = 0;
            foreach (var c in m_Changes) for (int round = -1; round <= 1; round++) { double a = Math.Max(from, c[0] + round * Length), b = Math.Min(to, c[1] + round * Length); if (b > a) r += (b - a) * Math.Pow((c[3] - c[2]) / (c[1] - c[0]), 2); }
            return r;
        }

        /// <summary>From the middle of a side to the corner: even, then a bend that tightens evenly, then the corner's own.</summary>
        private sealed class Corner
        {
            /// <summary>The bends of the side and of the corner, 1 / radius, and the length of each part.</summary>
            public readonly double side, tight, even, change, rest;
            public double Half => even + change + rest;

            public Corner(double turn, double distance, double roundness, double radius)
            {
                // A circle is no special case but the limit of the others: just before it the parts keep their lengths.
                double q = Math.Min(roundness, 0.999); side = q / distance; tight = q / distance + (1 - q) / radius;
                double low = 0, high = Math.Min(side > 0 ? turn / side : 1e9, distance * Math.Tan(turn));
                for (int pass = 0; pass < 40; pass++)
                {
                    even = (low + high) / 2; double left = turn - even * side; change = Math.Min(Path.Ease(2 * turn) / tight, 2 * left / (side + tight)); rest = Math.Max(0, (left - change * (side + tight) / 2) / tight);
                    // Too long an even part passes the line through the corner, too short a one doesn't get there.
                    if (Places(48, distance)[48].Key.Cross(V.Along(turn)) > 0) low = even; else high = even;
                }
            }

            private double Head(double s) => s <= even ? s * side : s <= even + change ? s * side + (s - even) * (s - even) / (2 * change) * (tight - side) : even * side + change * (side + tight) / 2 + (s - even - change) * tight;

            /// <summary>Places and headings, for a side in the direction of x: the headings count from the one of the side.</summary>
            public KeyValuePair<V, double>[] Places(int n, double distance)
            {
                var r = new KeyValuePair<V, double>[n + 1]; double h = Half / n; var at = new V(distance, 0); r[0] = new KeyValuePair<V, double>(at, 0);
                for (int i = 1; i <= n; i++) { at += (V.Along(kPi / 2 + Head((i - 1) * h)) + V.Along(kPi / 2 + Head((i - 0.5) * h)) * 4 + V.Along(kPi / 2 + Head(i * h))) * (h / 6); r[i] = new KeyValuePair<V, double>(at, Head(i * h)); }
                return r;
            }
        }
    }
}
