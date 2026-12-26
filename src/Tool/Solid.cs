using System;
using System.Collections.Generic;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// The solid arrow that takes a road up or down, and the sign beside it, as a pile of level layers, the lowest first. The game's overlay draws only flat
    /// shapes, one over the other, so a pile of them looks solid. Each layer is a disc with darker and brighter ones on it that touch its border on the side away from
    /// the light and towards it: of each only the border shows below the next layer, and so the arrow is shaded all around. The sign has flat faces: of each layer the edge towards the player shows, and what the next one leaves free.
    /// </summary>
    public static class Solid
    {
        /// <summary>One flat shape. Metres to the right (side), along the axis from the foot, towards the light and towards the player's eye (near); half the length of
        /// a bar with square ends to the right, 0 for a disc; its width in metres; and how bright it is, where 1 is the arrow's own colour.</summary>
        public struct Layer { public double side, along, light, near, half, wide, shade; }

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

        public const double kSignWide = 13, kSignHigh = 7, kSignThick = 2.6, kSignDeep = 3.6;
        /// <summary>How bright its faces are: towards the player, up, and the slopes that look to the left and to the right. The light comes from the left.</summary>
        private const double kFront = 0.86, kUp = 1.18, kToLeft = 1.08, kToRight = 0.95;
        /// <summary>So much of each layer, on the side of the player, belongs to the face towards the player.</summary>
        private const double kEdge = 0.8;

        /// <summary>The sign beside an arrow that leads below the ground, a bent bar with a square profile and sharp corners: a ditch is open at the top like \__/, and
        /// a tunnel is the same upside down.</summary>
        public static List<Layer> Sign(bool ditch)
        {
            var r = new List<Layer>(); double foot = kSignWide / 4, lean = (kSignWide / 2 - foot) / kSignHigh, leg = kSignThick * Math.Sqrt(1 + lean * lean); int n = (int)Math.Round(2.5 * kSignHigh / kStep);
            for (int i = 0; i <= n; i++)
            {
                // From the level part, which is at the bottom of a ditch and at the top of a tunnel. Two halves there, and two legs beyond it.
                double at = kSignHigh * i / n, from = ditch ? at : kSignHigh - at, outer = foot + lean * from, inner = from <= kSignThick ? 0 : Math.Max(0, outer - leg), side = (outer + inner) / 2, half = (outer - inner) / 2;
                bool top = i == n || ditch && from <= kSignThick; foreach (int s in new[] { -1, 1 }) Slab(r, s * side, at, half, top ? kUp : ditch == s > 0 ? kToLeft : kToRight);
            }
            return r;
        }

        private static void Slab(List<Layer> to, double side, double at, double half, double shade)
        {
            to.Add(new Layer { side = side, along = at, half = half, wide = kSignDeep, shade = shade }); to.Add(new Layer { side = side, along = at, near = (kSignDeep - kEdge) / 2, half = half, wide = kEdge, shade = kFront });
        }

        /// <summary>
        /// The colour of an arrow and its sign, by where the road lies after the click (see Layers.Level). All are from the stylesheet of the game's own UI (index.css, 1.7):
        /// a bridge has the blue of titles (accentColorNormal), the ground the highlightGreen, a ditch the lighter brown of a bar that is low, and a tunnel the brown of the bars for negative values.
        /// </summary>
        public static float[] Color(int level) { int c = level == Layers.kOnBridge ? 0x4bc3f1 : level == Layers.kOnGround ? 0x41d880 : level == Layers.kInDitch ? 0xd0924b : 0x986841; return new[] { (c >> 16) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f }; }
    }
}
