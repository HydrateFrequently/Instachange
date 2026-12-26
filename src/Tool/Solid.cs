using System;
using System.Collections.Generic;
using System.Linq;

namespace Instachange
{
    /// <summary>
    /// The solid arrow that takes a road up or down, and the sign beside it, as a pile of level layers, the lowest first. The game's overlay draws only flat
    /// shapes, one over the other, so a pile of them looks solid. Each layer is a disc with darker and brighter ones on it that touch its border on the side away from
    /// the light and towards it: of each only the border shows below the next layer, and so the arrow is shaded all around.
    /// </summary>
    public static class Solid
    {
        /// <summary>One flat shape. Metres to the right (side), along the axis from the foot, and towards the light; half the length of a bar to the right, 0 for
        /// a disc; its width in metres; and how bright it is, where 1 is the arrow's own colour.</summary>
        public struct Layer { public double side, along, light, half, wide, shade; }

        public const double kLength = 19, kHead = 9, kHeadWide = 13, kShaftWide = 5.5;
        private const int kLayers = 60;
        private const double kStep = kLength / kLayers, kDark = 0.58, kMiddle = 0.85, kBright = 1.04, kTop = 1.1;
        /// <summary>The brighter ones end so far around from the light, and the darker ones from the other side, in degrees.</summary>
        private static readonly double[] s_Turns = { 100, 70, 40 };

        /// <summary>up: the tip is at the top. Else it is at the foot.</summary>
        public static List<Layer> Arrow(bool up)
        {
            var r = new List<Layer>();
            for (int i = 0; i <= kLayers; i++)
            {
                double at = i * kStep, tip = up ? kLength - at : at, wide = tip < kHead ? Math.Max(0.5, kHeadWide * tip / kHead) : kShaftWide;
                Round(r, 0, at, wide, i == kLayers || !up && tip < kHead && tip >= kHead - kStep);
            }
            return r;
        }

        private static void Round(List<Layer> to, double side, double at, double wide, bool top)
        {
            to.Add(new Layer { side = side, along = at, wide = wide, shade = kMiddle }); if (top) { to.Add(new Layer { side = side, along = at, wide = Math.Max(0.3, wide - 0.4), shade = kTop }); return; }
            foreach (int way in new[] { -1, 1 }) for (int k = 0; k < s_Turns.Length; k++)
            {
                double less = 2 * kStep / (1 - Math.Cos(s_Turns[k] * Math.PI / 180)); if (less >= wide) break;
                to.Add(new Layer { side = side, along = at, light = way * less / 2, wide = wide - less, shade = kMiddle + ((way < 0 ? kDark : kBright) - kMiddle) * (k + 1) / s_Turns.Length });
            }
        }

        public const double kSignWide = 13, kSignHigh = 7, kSignThick = 3.2;

        /// <summary>The sign beside an arrow that leads below the ground, a bent tube: a ditch is open at the top like \__/, and a tunnel is the same upside down.</summary>
        public static List<Layer> Sign(bool ditch)
        {
            var legs = new List<Layer>(); var flat = new List<Layer>(); double half = kSignThick / 2, bar = kSignWide / 4; int n = (int)Math.Round(kSignHigh / kStep), m = (int)Math.Ceiling(half / kStep);
            for (int i = 0; i <= n; i++) foreach (int s in new[] { -1, 1 })
            {
                double high = i / (double)n, wide = ditch ? high : 1 - high; Round(legs, s * (bar + (kSignWide / 2 - bar) * wide), high * kSignHigh, kSignThick, ditch && i == n);
            }
            // The level part is a lying tube: narrow at its lowest and highest, and brighter towards the top.
            for (int i = -m; i <= m; i++) { double h = i / (double)m; flat.Add(new Layer { along = (ditch ? 0 : kSignHigh) + h * half * 0.8, half = bar, wide = Math.Max(0.4, kSignThick * Math.Sqrt(Math.Max(0, 1 - h * h))), shade = kDark + (kTop - kDark) * (h + 1) / 2 }); }
            return (ditch ? flat.Concat(legs) : legs.Concat(flat)).ToList();
        }

        /// <summary>
        /// The colour of an arrow and its sign, by where the road lies after the click (see Layers.Level). All are from the stylesheet of the game's own UI (index.css, 1.7):
        /// a bridge has the blue of titles (accentColorNormal), the ground the highlightGreen, and a tunnel the brown of the bars for negative values.
        /// </summary>
        public static float[] Color(int level) { int c = level == 3 ? 0x4bc3f1 : level == 2 ? 0x41d880 : 0x986841; return new[] { (c >> 16) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f }; }
    }
}
