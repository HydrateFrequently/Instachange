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
        private V[] m_At = new V[1024];
        private double[] m_Heading = new double[1024], m_Along = new double[1024];
        private int m_Count;
        /// <summary>For each side: the distance along the line at its middle, and from there to the end of its even part and to the corner, on the way to the next side.</summary>
        public readonly double[] mid, even, half;
        /// <summary>The changes of its bends: where each begins and ends, and the bend (1 / radius) before and after.</summary>
        private readonly List<double[]> m_Changes = new List<double[]>();
        public double Length => m_Length;
        private readonly double m_Length;

        /// <summary>towards: the directions from the middle to the sides, each further to the left than the one before, within one turn.</summary>
        public Loop(V middle, double[] towards, double distance, double roundness, double corner)
        {
            m_Middle = middle; int n = towards.Length; mid = new double[n]; even = new double[n]; half = new double[n]; double s = 0;
            for (int i = 0; i < n; i++)
            {
                double next = i + 1 < n ? towards[i + 1] : towards[0] + 2 * kPi, turn = next - towards[i]; var c = Corner.Of(turn / 2, distance, roundness, Math.Min(corner, distance));
                mid[i] = s; even[i] = c.even; half[i] = c.Half;
                // To the corner, and from there the same in a mirror.
                int steps = (int)Math.Ceiling(c.Half / kStep); var one = new V[steps + 1]; var head = new double[steps + 1]; c.Places(steps, distance, one, head);
                double cos = Math.Cos(towards[i]), sin = Math.Sin(towards[i]), whole = c.Half;
                for (int k = 0; k < steps; k++) { V q = one[k]; Add(q.x * cos - q.z * sin, q.x * sin + q.z * cos, head[k] + towards[i] + kPi / 2, s + whole * k / steps); }
                V axis = V.Along(turn / 2);
                for (int k = steps; k > 0; k--)
                {
                    V q = one[k]; double twice = 2 * (q.x * axis.x + q.z * axis.z), x = axis.x * twice - q.x, z = axis.z * twice - q.z;
                    Add(x * cos - z * sin, x * sin + z * cos, towards[i] + turn - head[k] + kPi / 2, s + whole * (2 - (double)k / steps));
                }
                m_Changes.Add(new[] { s + c.even, s + c.even + c.change, c.side, c.tight }); m_Changes.Add(new[] { s + 2 * c.Half - c.even - c.change, s + 2 * c.Half - c.even, c.tight, c.side });
                s += 2 * c.Half;
            }
            V zero = m_At[0] - middle; Add(zero.x, zero.z, m_Heading[0] + 2 * kPi, s); m_Length = s;
        }

        private void Add(double x, double z, double heading, double along)
        {
            int n = m_Count++; if (n == m_At.Length) { Array.Resize(ref m_At, 2 * n); Array.Resize(ref m_Heading, 2 * n); Array.Resize(ref m_Along, 2 * n); }
            m_At[n].x = m_Middle.x + x; m_At[n].z = m_Middle.z + z; m_Heading[n] = heading; m_Along[n] = along;
        }

        /// <summary>The place so many metres outside of the line, at a distance along it. Distances go on over the end and before the beginning.</summary>
        public V At(double s, double outside, out double heading)
        {
            double rounds = Math.Floor(s / m_Length); s -= rounds * m_Length;
            // The places lie almost evenly, so the search begins where it would be if they did.
            var along = m_Along; int last = m_Count - 2, k = (int)(s / m_Length * last); if (k < 0) k = 0; else if (k > last) k = last; while (k > 0 && along[k] > s) k--; while (k < last && along[k + 1] <= s) k++;
            double f = (s - along[k]) / (along[k + 1] - along[k]), h = m_Heading[k] + (m_Heading[k + 1] - m_Heading[k]) * f; heading = h + rounds * 2 * kPi;
            V a = m_At[k], b = m_At[k + 1]; double g = 1 - f, x = a.x * g + b.x * f, z = a.z * g + b.z * f; if (outside == 0 && x != 0 && z != 0) return new V(x, z);
            return new V(x + Math.Sin(h) * outside, z + -Math.Cos(h) * outside);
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

            /// <summary>What it was made from.</summary>
            private readonly double m_Turn, m_Distance, m_Roundness, m_Radius;
            [ThreadStatic] private static Corner[] s_Known;
            [ThreadStatic] private static int s_Next;

            /// <summary>The corners of a ring are often alike, and the next try often has the same ring, so the last ones are kept.</summary>
            public static Corner Of(double turn, double distance, double roundness, double radius)
            {
                var known = s_Known ?? (s_Known = new Corner[32]);
                foreach (var c in known) if (c != null && c.m_Turn == turn && c.m_Distance == distance && c.m_Roundness == roundness && c.m_Radius == radius) return c;
                return known[s_Next++ & 31] = new Corner(turn, distance, roundness, radius);
            }

            private Corner(double turn, double distance, double roundness, double radius)
            {
                m_Turn = turn; m_Distance = distance; m_Roundness = roundness; m_Radius = radius;
                // A circle is no special case but the limit of the others: just before it the parts keep their lengths.
                double q = Math.Min(roundness, 0.999); side = q / distance; tight = q / distance + (1 - q) / radius;
                double low = 0, high = Math.Min(side > 0 ? turn / side : 1e9, distance * Math.Tan(turn));
                V to = V.Along(turn); double ease = Path.Ease(2 * turn) / tight;
                for (int pass = 0; pass < 40; pass++)
                {
                    even = (low + high) / 2; double left = turn - even * side; change = Math.Min(ease, 2 * left / (side + tight)); rest = Math.Max(0, (left - change * (side + tight) / 2) / tight);
                    // Too long an even part passes the line through the corner, too short a one doesn't get there.
                    if (Places(48, distance, null, null).Cross(to) > 0) low = even; else high = even;
                }
            }

            private double Head(double s) => s <= even ? s * side : s <= even + change ? s * side + (s - even) * (s - even) / (2 * change) * (tight - side) : even * side + change * (side + tight) / 2 + (s - even - change) * tight;

            /// <summary>Places and headings, for a side in the direction of x: the headings count from the one of the side. Gives the last place; without lists only that.</summary>
            public V Places(int n, double distance, V[] places, double[] heads)
            {
                // Written out, because the search above asks for thousands of places. Each step begins where the one before it ends.
                double h = Half / n, part = h / 6, x = distance, z = 0, u = kPi / 2 + Head(0 * h), c0 = Math.Cos(u), s0 = Math.Sin(u); if (places != null) places[0] = new V(x, z);
                for (int i = 1; i <= n; i++)
                {
                    double v = kPi / 2 + Head((i - 0.5) * h), head = Head(i * h), w = kPi / 2 + head, c1 = Math.Cos(w), s1 = Math.Sin(w);
                    x += (c0 + Math.Cos(v) * 4 + c1) * part; z += (s0 + Math.Sin(v) * 4 + s1) * part; c0 = c1; s0 = s1; if (places != null) { places[i] = new V(x, z); heads[i] = head; }
                }
                return new V(x, z);
            }
        }
    }
}
