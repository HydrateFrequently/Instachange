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
            foreach (string x in points.Where(p => p.Key != ramp && p.Value == mine && plan.can.Contains(p.Key) && Together(plan, ramp, p.Key)).Select(p => p.Key).OrderBy(x => x, StringComparer.Ordinal)) { var there = Places(plan, x); if (there != null) r.Add(Best(x, line, there)); }
            return r;
        }

        /// <summary>
        /// Whether a plain pull at one takes the other one along. Two ramps of one size do, with one exception: where two highways cross with left turns of different kinds, the right turns come out short and long. A pull at a short one
        /// leaves the long ones where they are, and the other way round (owner, 30 December 2026, about the Cloverstack: "it's an exception to the symmetry to make it more predictable when editing"; 31 December: also in Three flyovers
        /// and a loop, Three loops and a flyover and what Ctrl and a click make). A size, "outer_distance@right2", is as good as the name of its ramp. used: the sizes of the plan, which say in which corners the loops are.
        /// </summary>
        public static bool Together(string type, IDictionary<string, double> used, string one, string two)
        {
            int a = Right(one), b = Right(two); if (a == 0 || b == 0 || a == b) return true; string lefts = Mixed.Lefts(type, used); return lefts == null || Kind(lefts, a) == Kind(lefts, b);
        }
        public static bool Together(Drawn plan, string one, string two) => Together(plan.type, plan.used, one, two);

        /// <summary>
        /// Of which of two kinds a right turn is. By the left turns and not by its length, so that it stays what it is however far it is pulled. The ramp around a loop is the long one. A single loop, or a single ramp of another kind among
        /// flyovers and sweeps, makes the two longer that would share an end with it, and those are opposite each other. Measured in all mixes at 60 to 105 degrees: "rightskinds" in tests/Stage/Rights.cs.
        /// </summary>
        private static bool Kind(string lefts, int right)
        {
            char x = lefts.IndexOf('L') >= 0 ? 'L' : 'F'; int many = lefts.Count(l => l == x); if (many == 0 || many == 4) return false;
            return many == 1 || many == 3 && x != 'L' ? right % 2 == 0 : lefts[4 - right] == x; // the first left turn lies in the corner of the fourth right turn, the second one in that of the third
        }
        /// <summary>The number of a right turn, or 0 for everything else.</summary>
        private static int Right(string name)
        {
            const string kRight = "right"; int at = name.IndexOf('@') + 1; return string.CompareOrdinal(name, at, kRight, 0, kRight.Length) == 0 && int.TryParse(name.Substring(at + kRight.Length), out int n) && n >= 1 && n <= 4 ? n : 0;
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
