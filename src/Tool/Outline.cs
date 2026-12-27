using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// The ramp that is pulled as a line that goes along with the mouse at once, without the solver (owner, 27 December 2026: "Yes, add the outline"). It is bent from the shape that the ramp had: its ends stay, and the place that was taken goes where the mouse is.
    /// So it only shows what is asked for. The solved shape comes after it and can lie elsewhere.
    /// </summary>
    internal static class Outline
    {
        /// <summary>Pieces of the line, and how long it takes to fade once the solved shape is there, in seconds.</summary>
        private const int kPieces = 32; public const double kFade = 0.25;
        /// <summary>A place taken so near an end, as a part of the length, is that end, and goes along whole.</summary>
        private const double kEnd = 0.03;

        /// <summary>The bent line, or null where there is nothing to bend. track: the ramp, or null for the road next to the place. at: the place that was taken. by: how far it goes.</summary>
        public static P[] Of(Drawn plan, string track, V at, V by)
        {
            var roads = plan.roads.Where(r => track != null && r.track == track).ToList(); if (roads.Count == 0) { string near = plan.roads.OrderBy(r => Enumerable.Range(0, 5).Min(i => (Along(r, i / 4.0).Flat - at).Length)).FirstOrDefault()?.track; roads = plan.roads.Where(r => r.track == near).ToList(); } if (roads.Count == 0) return null;
            var all = new List<P>(); foreach (var r in roads) for (int i = all.Count == 0 ? 0 : 1; i <= 8; i++) all.Add(Along(r, i / 8.0));
            var far = new double[all.Count]; for (int i = 1; i < far.Length; i++) far[i] = far[i - 1] + (all[i].Flat - all[i - 1].Flat).Length; double whole = far[far.Length - 1]; if (whole < 1) return null;
            var line = new P[kPieces + 1]; for (int i = 0, j = 0; i <= kPieces; i++) { double s = whole * i / kPieces; while (j < far.Length - 2 && far[j + 1] < s) j++; double l = far[j + 1] - far[j], t = l < 1e-9 ? 0 : Math.Max(0, Math.Min(1, (s - far[j]) / l)); line[i] = new P(all[j].Flat + (all[j + 1].Flat - all[j].Flat) * t, all[j].y + (all[j + 1].y - all[j].y) * t); }
            // A ring gets larger or smaller all around.
            if ((line[0].Flat - line[kPieces].Flat).Length < 1) { var middle = line.Skip(1).Aggregate(new V(), (a, p) => a + p.Flat) * (1.0 / kPieces); double was = (at - middle).Length, now = (at + by - middle).Length; return was < 1 ? null : line.Select(p => new P(middle + (p.Flat - middle) * (now / was), p.y)).ToArray(); }
            double held = Enumerable.Range(0, kPieces + 1).OrderBy(i => (line[i].Flat - at).Length).First() / (double)kPieces; if (held < kEnd) held = 0; if (held > 1 - kEnd) held = 1;
            return line.Select((p, i) => { double s = i / (double)kPieces, part = s <= held ? held <= 0 ? 1 : s / held : (1 - s) / (1 - held); return new P(p.Flat + by * (part * part * (3 - 2 * part)), p.y); }).ToArray();
        }

        private static P Along(Drawn.Road r, double t) { var c = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); return c.At(t); }

        /// <summary>The two edges of such a line for a road that is so wide.</summary>
        public static P[][] Edges(P[] line, double wide) => new[] { 1, -1 }.Select(side => line.Select((p, i) => { V way = line[Math.Min(i + 1, line.Length - 1)].Flat - line[Math.Max(i - 1, 0)].Flat; double l = way.Length; return new P(p.Flat + (l < 1e-6 ? new V() : new V(-way.z / l, way.x / l) * (side * wide / 2)), p.y); }).ToArray()).ToArray();
    }
}
