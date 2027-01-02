using System;
using System.Collections.Generic;
using System.Linq;

namespace Instachange
{
    /// <summary>
    /// A level arrow with its sign as a model of few triangles that looks like the bars of Solid piled up. Seen by the player, who always looks from above and in front, those are a plate cut out of a board: its front, with a rim and a fill that gets darker downwards,
    /// and what of its edge faces up, bright in front and dark behind. What faces away is left out. The triangles are in the order in which they have to be drawn, so that it needs no depth.
    /// </summary>
    internal static class SolidModel
    {
        /// <summary>A corner, in the measures of Solid: to the right, along the axis from the foot, and towards the player's eye; and how bright it is.</summary>
        public struct Corner { public double side, along, near, shade; }
        public sealed class Model { public readonly List<Corner> corners = new List<Corner>(); public readonly List<int> triangles = new List<int>(); }

        /// <summary>A piece between two heights: from where to where it goes at the lower and at the upper one.</summary>
        private struct Piece { public double low, high, lowLeft, lowRight, highLeft, highRight; }

        /// <summary>So far the outline may be from the true one. An arrow is 19 high, and that is 60 to 200 pixels on the screen.</summary>
        private const double kFine = 0.06;

        public static Model Of(int level, bool up)
        {
            var m = new Model(); double foot = Solid.Lowest(level), front = Solid.kDeep / 2; var shape = Solid.Of(level); var rims = new List<Piece>(); var fills = new List<Piece>();
            if (shape is Solid.Shape s) { rims.AddRange(Sign(s, 0, foot)); fills.AddRange(Sign(s, Solid.kSignRim, foot)); } int signs = rims.Count, signFills = fills.Count; rims.AddRange(Arrow(up, 0)); fills.AddRange(Arrow(up, Solid.kRim));
            // The far part of the edge first, then the near one, then what faces the player.
            foreach (bool near in new[] { false, true }) foreach (var part in new[] { rims.Take(signs).ToList(), rims.Skip(signs).ToList() }) Edge(m, part, near ? front - Solid.kFace : -front, near ? front : front - Solid.kFace, near ? Solid.kRimShade : Solid.kBack);
            foreach (var p in rims) Face(m, p, front, a => Solid.kRimShade); double high = shape == null ? 1 : Solid.High(shape.Value);
            for (int i = 0; i < fills.Count; i++) { bool sign = i < signFills; Face(m, fills[i], front, a => Solid.kFillFoot + (Solid.kFillTop - Solid.kFillFoot) * (sign ? (a - foot) / high : (a - Solid.kFoot) / Solid.kLength)); } return m;
        }

        private static void Quad(Model m, params Corner[] c) { int n = m.corners.Count; m.corners.AddRange(c); m.triangles.AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3 }); }

        private static void Face(Model m, Piece p, double near, Func<double, double> shade)
        {
            double a = shade(p.low), b = shade(p.high); Corner c(double side, double along, double how) => new Corner { side = side, along = along, near = near, shade = how }; var all = new[] { c(p.lowLeft, p.low, a), c(p.lowRight, p.low, a), c(p.highRight, p.high, b), c(p.highLeft, p.high, b) };
            // Where it comes to a point one triangle is enough.
            if (p.highRight - p.highLeft < 1e-6) { int n = m.corners.Count; m.corners.AddRange(all.Take(3)); m.triangles.AddRange(new[] { n, n + 1, n + 2 }); } else if (p.lowRight - p.lowLeft < 1e-6) { int n = m.corners.Count; m.corners.AddRange(all.Skip(1)); m.triangles.AddRange(new[] { n, n + 1, n + 2 }); } else Quad(m, all);
        }

        /// <summary>What of the edge faces up: slopes that go inwards, and what is open above.</summary>
        private static void Edge(Model m, List<Piece> all, double back, double front, double shade)
        {
            void wall(double x, double a, double y, double b) { if (Math.Abs(x - y) > 1e-6) Quad(m, new Corner { side = x, along = a, near = front, shade = shade }, new Corner { side = y, along = b, near = front, shade = shade }, new Corner { side = y, along = b, near = back, shade = shade }, new Corner { side = x, along = a, near = back, shade = shade }); }
            foreach (var p in all) { if (p.highRight < p.lowRight - 1e-6) wall(p.lowRight, p.low, p.highRight, p.high); if (p.highLeft > p.lowLeft + 1e-6) wall(p.lowLeft, p.low, p.highLeft, p.high); }
            foreach (double at in all.Select(p => Math.Round(p.high, 6)).Distinct())
            {
                var open = all.Where(p => Math.Abs(p.high - at) < 1e-5).Select(p => (p.highLeft, p.highRight)).ToList(); foreach (var q in all.Where(p => Math.Abs(p.low - at) < 1e-5)) open = open.SelectMany(o => new[] { (o.highLeft, Math.Min(o.highRight, q.lowLeft)), (Math.Max(o.highLeft, q.lowRight), o.highRight) }).Where(o => o.Item2 - o.Item1 > 0.02).ToList();
                foreach (var o in open) wall(o.Item1, at, o.Item2, at);
            }
        }

        /// <summary>The outline of the arrow without so much all around its border: two lines and three round corners on each side, see Solid.Half. The corners have as few pieces as it takes.</summary>
        private static IEnumerable<Piece> Arrow(bool up, double less)
        {
            double round = Solid.kRound, disc = round - less, corner = Solid.kWide / 2 - round, foot = Solid.kHead - round, lean = Math.Atan2(foot - round, corner); var line = new List<(double tip, double half)>();
            // An angle of 0 is out to the side, and one below that towards the tip.
            void arc(double tip, double half, double from, double to) { int n = (int)Math.Ceiling((to - from) / (2 * Math.Acos(1 - kFine / round)) - 0.05); for (int i = 0; i <= n; i++) { double a = from + (to - from) * i / n; line.Add((tip + disc * Math.Sin(a), Math.Max(0, half + disc * Math.Cos(a)))); } }
            double edge = -(Math.PI / 2 - lean); arc(round, 0, -Math.PI / 2, edge); arc(foot, corner, edge, Math.PI / 2); line.Add((foot + disc, Solid.kShaft / 2 - less)); arc(Solid.kLength - round, Solid.kShaft / 2 - round, 0, Math.PI / 2);
            for (int i = 1; i < line.Count; i++)
            {
                var a = line[i - 1]; var b = line[i]; if (b.tip - a.tip < 1e-6) continue; if (up) yield return new Piece { low = Solid.kFoot + Solid.kLength - b.tip, high = Solid.kFoot + Solid.kLength - a.tip, lowLeft = -b.half, lowRight = b.half, highLeft = -a.half, highRight = a.half };
                else yield return new Piece { low = Solid.kFoot + a.tip, high = Solid.kFoot + b.tip, lowLeft = -a.half, lowRight = a.half, highLeft = -b.half, highRight = b.half };
            }
        }

        private static IEnumerable<Piece> Sign(Solid.Shape shape, double less, double foot)
        {
            double high = Solid.High(shape), thick = Solid.kSignThick; bool turned = shape != Solid.Shape.Ditch; List<(double left, double right)> at(double from, bool legs) => Solid.Spans(shape, from, less, legs).ToList();
            foreach (bool legs in new[] { false, true })
            {
                double from = legs ? thick - less : less, to = legs ? high - less : thick - less; var a = at(from, legs); var b = at(to, legs);
                for (int i = 0; i < a.Count; i++) yield return turned ? new Piece { low = foot + high - to, high = foot + high - from, lowLeft = b[i].left, lowRight = b[i].right, highLeft = a[i].left, highRight = a[i].right } : new Piece { low = foot + from, high = foot + to, lowLeft = a[i].left, lowRight = a[i].right, highLeft = b[i].left, highRight = b[i].right };
            }
        }
    }
}
