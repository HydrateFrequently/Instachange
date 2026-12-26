using System;
using System.Collections.Generic;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// The arrow that takes a road up or down, and the sign beside it, as a pile of level layers, the lowest first. The game's overlay draws only flat shapes, one
    /// over the other, so a pile of them looks solid. The arrow is a thick plate that faces the player, in the manner of the arrow over a building of the original
    /// game that is levelling up: broad, with round corners, a bright rim, and a fill that gets darker downwards. Of each layer the edge towards the player shows, and what the next one leaves free.
    /// </summary>
    public static class Solid
    {
        /// <summary>One bar with square ends. Metres to the right (side), along the axis from the foot, and towards the player's eye (near); half its length to the
        /// right; its width in metres; and how bright it is, where 1 is the arrow's own colour.</summary>
        public struct Layer { public double side, along, near, half, wide, shade; }

        public const double kLength = 19, kWide = 15.6, kDeep = 2.9;
        private const double kHead = 9.6, kShaft = 8.2, kRound = 1.5, kRim = 0.95, kStep = 0.2;
        /// <summary>How bright the rim is, the fill at the top and at the foot, and the sides of the plate behind it. The first three stand to each other as in the game's arrow.</summary>
        private const double kRimShade = 1.3, kFillTop = 0.92, kFillFoot = 0.75, kBack = 0.6;
        /// <summary>So much of each layer, on the side of the player, belongs to the face of the plate.</summary>
        private const double kFace = 1.2;

        /// <summary>up: the tip is at the top. Else it is at the foot.</summary>
        public static List<Layer> Arrow(bool up)
        {
            var r = new List<Layer>(); int n = (int)Math.Round(kLength / kStep);
            for (int i = 0; i <= n; i++)
            {
                double at = kLength * i / n, tip = up ? kLength - at : at, rim = Half(tip, 0), fill = Half(tip, kRim); if (rim < 0.1) rim = 0.1;
                r.Add(new Layer { along = at, half = rim, wide = kDeep, shade = kBack }); r.Add(new Layer { along = at, near = (kDeep - kFace) / 2, half = rim, wide = kFace, shade = kRimShade });
                if (fill > 0) r.Add(new Layer { along = at, near = (kDeep - kFace) / 2, half = fill, wide = kFace, shade = kFillFoot + (kFillTop - kFillFoot) * at / kLength });
            }
            return r;
        }

        /// <summary>Half of how wide the arrow is so far from its tip, without so much all around its border. Its corners are round: it is what a disc covers whose middle goes over a smaller arrow.</summary>
        private static double Half(double tip, double less)
        {
            double most = 0, disc = kRound - less, corner = kWide / 2 - kRound, foot = kHead - kRound;
            for (int i = -20; i <= 20; i++)
            {
                double y = tip + disc * i / 20, more = Math.Sqrt(Math.Max(0, 1 - i * i / 400.0)) * disc, own = y >= kRound && y <= foot ? corner * (y - kRound) / (foot - kRound) : -1; if (y > foot - 1 && y <= kLength - kRound) own = Math.Max(own, kShaft / 2 - kRound);
                if (own >= 0) most = Math.Max(most, own + more);
            }
            return most;
        }

        /// <summary>
        /// How large an arrow is so many seconds after it came up. As the icons over buildings do in the game it jumps up to 1.44 times its size and settles, within
        /// 0.6 seconds, and from then on it swells and shrinks a little.
        /// </summary>
        public static double Size(double seconds)
        {
            const double kAppear = 0.6, kPeak = 0.62, kOver = 1.44, kPulse = 0.04, kPeriod = 1.6; double t = seconds / kAppear; Func<double, double> soft = x => x * x * (3 - 2 * x);
            if (t <= 0) return 0; if (t < kPeak) return kOver * soft(t / kPeak); if (t < 1) return kOver + (1 - kOver) * soft((t - kPeak) / (1 - kPeak));
            return 1 + kPulse * Math.Sin(2 * Math.PI * (seconds - kAppear) / kPeriod);
        }

        public const double kSignWide = 13, kSignHigh = 7, kSignThick = 2.1, kSignDeep = 2.9;
        /// <summary>How bright its faces are: towards the player, up, and the slopes that look to the left and to the right. The light comes from the left.</summary>
        private const double kFront = 0.86, kUp = 1.18, kToLeft = 1.08, kToRight = 0.95;
        /// <summary>So much of each layer, on the side of the player, belongs to the face towards the player.</summary>
        private const double kEdge = 0.8;

        /// <summary>What the sign beside an arrow shows: a ditch like \__/, raised land like the same upside down, or a tunnel like a square that is open at the bottom, as its mouth looks from the road.</summary>
        public enum Shape { Ditch, Raised, Tunnel }
        /// <summary>How wide and how high the square of a tunnel is.</summary>
        public const double kSquare = 9;
        public static double High(Shape shape) => shape == Shape.Tunnel ? kSquare : kSignHigh;

        /// <summary>The sign beside an arrow: a bent bar with a square profile and sharp corners.</summary>
        public static List<Layer> Sign(Shape shape)
        {
            var r = new List<Layer>(); bool ditch = shape == Shape.Ditch; double high = High(shape), foot = kSignWide / 4, lean = (kSignWide / 2 - foot) / kSignHigh, leg = kSignThick * Math.Sqrt(1 + lean * lean); int n = (int)Math.Round(0.8 * high / kStep);
            for (int i = 0; i <= n; i++)
            {
                double at = high * i / n;
                if (shape == Shape.Tunnel)
                {
                    if (at >= high - kSignThick) Slab(r, 0, at, kSquare / 2, kUp); else foreach (int s in new[] { -1, 1 }) Slab(r, s * (kSquare - kSignThick) / 2, at, kSignThick / 2, s > 0 ? kToLeft : kToRight);
                    continue;
                }
                // From the level part, which is at the bottom of a ditch and at the top of raised land. Two halves there, and two legs beyond it.
                double from = ditch ? at : high - at, outer = foot + lean * from, inner = from <= kSignThick ? 0 : Math.Max(0, outer - leg), side = (outer + inner) / 2, half = (outer - inner) / 2;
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
        /// a bridge has the blue of titles (accentColorNormal), and a tunnel the brown of the bars for negative values, a little darker. Where the road lies on the land, also when that is dug away for it, it is the highlightGreen.
        /// </summary>
        public static float[] Color(int level) { int c = level == Layers.kOnBridge ? 0x4bc3f1 : level == Layers.kInTunnel ? 0x805737 : 0x41d880; return new[] { (c >> 16) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f }; }
    }
}
