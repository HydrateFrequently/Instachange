using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// The striped wedge between a highway and a ramp that leaves or joins it: paint where nobody may drive, from where the lanes part until the roads
    /// do. Knows nothing of the game: src/Mod/StripesSystem.cs paints it.
    /// </summary>
    internal static class Stripes
    {
        /// <summary>Metres: between the paint and the lanes, where the white line at their edge lies; the narrowest and the widest wedge that gets paint; and the shortest one.</summary>
        public const double kLine = 0.3, kLeast = 1, kMost = 9, kShort = 4;
        /// <summary>From here on two roads do not run side by side any more, as a cosine.</summary>
        public static readonly double kBeside = Math.Cos(40 * Math.PI / 180);
        private const double kStep = 2;

        private static V Right(V way) => new V(way.z, -way.x);

        /// <summary>The line beside a curve, to its right, or to its left when aside is below 0.</summary>
        public static List<P> Beside(Curved c, double aside)
        {
            int n = Math.Max(4, Math.Min(40, (int)Math.Ceiling(c.Length / kStep))); return Enumerable.Range(0, n + 1).Select(i => { double t = i / (double)n; var p = c.At(t); return new P(p.Flat + Right(c.Along(t)) * aside, p.y); }).ToList();
        }

        /// <summary>
        /// The outline of the wedge between two edges of lanes, or null when there is no room for one. Both lines run away from the point where the
        /// lanes part, also where they come together, and left is the one on the left as seen that way.
        /// </summary>
        public static List<P> Between(IList<P> left, IList<P> right)
        {
            if (left.Count < 2 || right.Count < 2) return null;
            var way = One(One(End(left)) + One(End(right))); var aside = Right(way); var from = left[0].Flat; Func<P, double> along = p => (p.Flat - from).Dot(way);
            if (!Forward(left, along) || !Forward(right, along)) return null;
            double start = Math.Max(along(left[0]), along(right[0])), end = Math.Min(along(left[left.Count - 1]), along(right[right.Count - 1])); if (end - start < kShort) return null;
            Func<double, double> gap = s => (On(right, along, s).Flat - On(left, along, s).Flat).Dot(aside);
            // From the open end back to the point: the lanes may touch or cross before it.
            int n = (int)Math.Ceiling((end - start) / 0.25); Func<int, double> at = i => start + (end - start) * i / n; int b = n; while (b > 0 && gap(at(b)) > kMost) b--; int a = b; while (a > 0 && gap(at(a - 1)) >= kLeast) a--;
            if (gap(at(b)) < kLeast || at(b) - at(a) < kShort) return null;
            int steps = Math.Max(1, (int)Math.Round((at(b) - at(a)) / kStep)); var places = Enumerable.Range(0, steps + 1).Select(i => at(a) + (at(b) - at(a)) * i / steps).ToList();
            Func<IList<P>, double, double, P> beside = (line, s, by) => { var p = On(line, along, s); return new P(p.Flat + aside * by, p.y); };
            return places.Select(s => beside(left, s, kLine)).Concat(Enumerable.Reverse(places).Select(s => beside(right, s, -kLine))).ToList();
        }

        /// <summary>
        /// The pack's stripes lie at 45 degrees to the map and can't be turned, but there is each pattern in both directions. Whether the mirrored one
        /// crosses this road better: that one is always at 45 degrees or more to the road.
        /// </summary>
        public static bool Mirrored(V way) => Math.Abs(way.Cross(new V(1, 1))) < Math.Abs(way.Cross(new V(1, -1)));

        /// <summary>The direction of a wedge, from its point to its open end.</summary>
        public static V Way(IList<P> outline) { int n = outline.Count / 2; return One((outline[n - 1].Flat + outline[n].Flat) - (outline[0].Flat + outline[outline.Count - 1].Flat)); }

        private static V One(V v) { double l = v.Length; return l < 1e-6 ? new V(0, 1) : v * (1 / l); }
        private static V End(IList<P> line) => line[line.Count - 1].Flat - line[line.Count - 2].Flat;
        private static bool Forward(IList<P> line, Func<P, double> along) { for (int i = 1; i < line.Count; i++) if (along(line[i]) <= along(line[i - 1])) return false; return true; }

        private static P On(IList<P> line, Func<P, double> along, double s)
        {
            int i = 1; while (i < line.Count - 1 && along(line[i]) < s) i++; P a = line[i - 1], b = line[i]; double t = Math.Max(0, Math.Min(1, (s - along(a)) / (along(b) - along(a)))); return new P(a.Flat * (1 - t) + b.Flat * t, a.y * (1 - t) + b.y * t);
        }

        // ---- the pack ----

        /// <summary>"[G87] Road Markings: Stripes and Chevrons", number 98624 on Paradox Mods. It has no code: the Extra Assets Importer makes these from it. Names as that one gives them.</summary>
        private const string kPack = "G87 Road Markings SC Misc G87 Stripes 2to1 60cm";
        public static string Name(bool mirrored) => kPack + (mirrored ? " Inv" : "") + " Surface";
    }
}
