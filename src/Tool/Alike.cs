using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// Which ramps of a plan are of one kind, and how a pull at one of them looks at another: turned about the middle of the interchange, or as in a mirror. An exit and an entry
    /// are mirror images with the traffic running the other way, so the place that is held counts from the other end there.
    /// </summary>
    internal sealed class Alike
    {
        public string ramp;
        /// <summary>The place that is held counts from the other end.</summary>
        public bool back;
        /// <summary>To the right at one is to the left at the other.</summary>
        public bool other;

        public double At(double at) => back ? 1 - at : at;
        public double Aside(double aside) => other ? -aside : aside;

        /// <summary>The ramps that go along when this one is pulled, without itself. Of one kind are those whose points are for the same sizes.</summary>
        public static List<Alike> Of(Drawn plan, string ramp)
        {
            var points = plan.Handles().Where(h => h.track != null && h.own != null && h.knob != Pull.kAside).GroupBy(h => h.track).ToDictionary(g => g.Key, g => string.Join(" ", g.Select(h => h.knob).Distinct().OrderBy(x => x, StringComparer.Ordinal)));
            var r = new List<Alike>(); if (!points.TryGetValue(ramp, out string mine)) return r; var line = Places(plan, ramp); if (line == null) return r;
            foreach (string x in points.Where(p => p.Key != ramp && p.Value == mine && plan.can.Contains(p.Key)).Select(p => p.Key).OrderBy(x => x, StringComparer.Ordinal)) { var there = Places(plan, x); if (there != null) r.Add(Best(x, line, there)); }
            return r;
        }

        private const int kPlaces = 8;
        /// <summary>Places along a ramp as it runs without a pull, seen from the middle of the interchange.</summary>
        private static V[] Places(Drawn plan, string ramp)
        {
            var line = plan.Without(ramp); if (line.Length < 2) return null; var far = new double[line.Length]; for (int i = 1; i < far.Length; i++) far[i] = far[i - 1] + (line[i] - line[i - 1]).Length; double all = far[far.Length - 1]; if (all < 1) return null; int k = 1;
            return Enumerable.Range(0, kPlaces + 1).Select(n => { double s = all * n / kPlaces; while (k < line.Length - 1 && far[k] < s) k++; double f = (s - far[k - 1]) / Math.Max(1e-9, far[k] - far[k - 1]); return line[k - 1] + (line[k] - line[k - 1]) * f - plan.aim.at; }).ToArray();
        }

        /// <summary>The way of laying one over the other that fits best. Turned about the middle comes first, because a ramp that is a mirror image of itself fits both ways.</summary>
        private static Alike Best(string ramp, V[] mine, V[] there)
        {
            Alike r = null; double least = double.MaxValue;
            foreach (bool mirror in new[] { false, true }) foreach (bool back in new[] { false, true })
            {
                var a = mirror ? mine.Select(p => new V(-p.x, p.z)).ToArray() : mine; var b = back ? there.Reverse().ToArray() : there;
                double cross = 0, dot = 0; for (int i = 0; i < a.Length; i++) { cross += a[i].x * b[i].z - a[i].z * b[i].x; dot += a[i].Dot(b[i]); } double turn = Math.Atan2(cross, dot), c = Math.Cos(turn), s = Math.Sin(turn), off = 0;
                for (int i = 0; i < a.Length; i++) off += (new V(a[i].x * c - a[i].z * s, a[i].x * s + a[i].z * c) - b[i]).Length; off /= a.Length;
                // A mirror image swaps the sides, and so does driving the other way.
                if (off < least - 0.5) { least = off; r = new Alike { ramp = ramp, back = back, other = mirror != back }; }
            }
            return r;
        }
    }
}
