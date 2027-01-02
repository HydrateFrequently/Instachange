using System;
using System.Collections.Generic;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// The arrow that takes a road up or down, and the sign under it, as a pile of level layers, the lowest first. The game's overlay draws only flat shapes, one
    /// over the other, so a pile of them looks solid. The arrow is a thick plate that faces the player, in the manner of the arrow over a building of the original
    /// game that is levelling up: broad, with round corners, a bright rim, and a fill that gets darker downwards. Of each layer the edge towards the player shows, and what the next one leaves free.
    /// </summary>
    public static class Solid
    {
        /// <summary>One bar with square ends. Metres to the right (side), along the axis from the foot, and towards the player's eye (near); half its length to the
        /// right; its width in metres; and how bright it is, where 1 is the arrow's own colour.</summary>
        public struct Layer { public double side, along, near, half, wide, shade; }

        public const double kLength = 19, kWide = 15.6, kDeep = 2.9;
        internal const double kHead = 9.6, kShaft = 8.2, kRound = 1.5, kStep = 0.2;
        internal const double kRim = 0.95;
        /// <summary>How bright the rim is, the fill at the top and at the foot, and the sides of the plate behind it. The first three stand to each other as in the game's arrow.</summary>
        internal const double kRimShade = 1.3, kFillTop = 0.92, kFillFoot = 0.75, kBack = 0.6;
        /// <summary>So much of each layer, on the side of the player, belongs to the face of the plate.</summary>
        internal const double kFace = 1.2;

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
        internal static double Half(double tip, double less)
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
        /// 0.6 seconds. Then it stands still.
        /// </summary>
        public static double Size(double seconds)
        {
            const double kAppear = 0.6, kPeak = 0.62, kOver = 1.44; double t = seconds / kAppear; Func<double, double> soft = x => x * x * (3 - 2 * x);
            if (t <= 0) return 0; if (t < kPeak) return kOver * soft(t / kPeak); if (t < 1) return kOver + (1 - kOver) * soft((t - kPeak) / (1 - kPeak));
            return 1;
        }

        /// <summary>Metres from the middle of a place to each of its two arrows, as the player sees it: up on the left, down on the right. So wide are both together.</summary>
        public const double kApart = 9.5, kPair = 2 * kApart + kWide;
        /// <summary>
        /// How large they are, on one smooth curve that the owner chose from a graph: on the screen they shrink with the distance, fast at first and then less and less. This many times the measures above
        /// at kNear metres from the eye, and with x = ln(distance / kNear) they grow there by kGrows and kMore per x and x * x. At kGrows = 0 and kMore = 0 they would shrink as fast as the roads.
        /// </summary>
        private const double kNear = 165, kSize = 0.418, kGrows = 0.196, kMore = 0.0531;
        /// <summary>Those of a single ramp are smaller, because there can be many.</summary>
        private const double kRamp = 0.7;

        /// <summary>How many times the measures above an arrow is. away: from the eye. room: to the next place with arrows, which it never grows into. Both in metres.</summary>
        public static double Scale(double away, bool ramp, double room)
        {
            double x = Math.Log(Math.Max(1, away) / kNear), size = kSize * Math.Exp(kGrows * x + kMore * x * x) * (ramp ? kRamp : 1); return Math.Min(size, Math.Max(kSize * kRamp, room / kPair));
        }

        public const double kSignWide = 13, kSignHigh = 7, kSignThick = 2.1, kSignDeep = 2.9;
        /// <summary>The rim of a sign: narrower than that of the arrow, so that its bar has room for the fill.</summary>
        internal const double kSignRim = 0.5;

        /// <summary>What the sign under an arrow shows: a bridge like a deck on three pillars, a ditch like \__/, raised land like the same upside down, or a tunnel like a square that is open at the bottom, as its mouth looks from the road.</summary>
        public enum Shape { Bridge, Ditch, Raised, Tunnel }
        /// <summary>How wide and how high the square of a tunnel is, how thick the pillars of a bridge are, and how far the sign is from the arrow.</summary>
        public const double kSquare = 8, kPillar = 1.8, kGap = 3.2;
        public static double High(Shape shape) => shape == Shape.Tunnel ? kSquare : kSignHigh;

        /// <summary>The sign for where a road lies after the click (see Layers.Level), or null on the ground.</summary>
        public static Shape? Of(int level) => level == Layers.kOnBridge ? Shape.Bridge : level == Layers.kOnRaised ? Shape.Raised : level == Layers.kInDitch ? Shape.Ditch : level == Layers.kInTunnel ? Shape.Tunnel : (Shape?)null;

        /// <summary>The foot of every arrow, and its top. There is room below for the highest sign, and it is kept where there is none, so that nothing moves when the level changes.</summary>
        public const double kFoot = kSquare + kGap, kTop = kFoot + kLength;

        /// <summary>Where the lowest part of an arrow with its sign is.</summary>
        public static double Lowest(int level) { var shape = Of(level); return shape == null ? kFoot : kSquare - High(shape.Value); }

        /// <summary>An arrow with its sign, which is always under it, whether it points up or down.</summary>
        public static List<Layer> Whole(int level, bool up)
        {
            var r = new List<Layer>(); var of = Of(level); if (of != null) foreach (var x in Sign(of.Value)) { var l = x; l.along += Lowest(level); r.Add(l); }
            foreach (var x in Arrow(up)) { var l = x; l.along += kFoot; r.Add(l); }
            return r;
        }

        /// <summary>The sign alone: a bent bar with a square profile and sharp corners, with the rim and the fill of the arrow.</summary>
        public static List<Layer> Sign(Shape shape)
        {
            var r = new List<Layer>(); double high = High(shape); int n = (int)Math.Round(high / kStep);
            for (int i = 0; i <= n; i++)
            {
                // From the level part, which is at the bottom of a ditch and at the top of the others.
                double at = high * i / n, from = shape == Shape.Ditch ? at : high - at, front = (kSignDeep - kFace) / 2;
                Bar(r, shape, at, from, 0, 0, kSignDeep, kBack); Bar(r, shape, at, from, 0, front, kFace, kRimShade); Bar(r, shape, at, from, kSignRim, front, kFace, kFillFoot + (kFillTop - kFillFoot) * at / high);
            }
            return r;
        }

        /// <summary>One layer of a sign without so much all around its border: one bar in the level part, and one in each leg beyond it.</summary>
        private static void Bar(List<Layer> to, Shape shape, double at, double from, double less, double near, double wide, double shade)
        {
            double high = High(shape); if (from < less - 1e-9 || from > high - less + 1e-9) return;
            foreach (var x in Spans(shape, from, less, from > kSignThick - less)) to.Add(new Layer { side = (x.left + x.right) / 2, along = at, near = near, half = (x.right - x.left) / 2, wide = wide, shade = shade });
        }

        /// <summary>From where to where a sign goes at a height, counted from its level part: that part, or the legs beyond it.</summary>
        internal static IEnumerable<(double left, double right)> Spans(Shape shape, double from, double less, bool legs)
        {
            bool leans = shape == Shape.Ditch || shape == Shape.Raised; double high = High(shape), foot = leans ? kSignWide / 4 : shape == Shape.Tunnel ? kSquare / 2 : kSignWide / 2, lean = leans ? (kSignWide / 2 - foot) / kSignHigh : 0, slant = Math.Sqrt(1 + lean * lean); 
            double outer = foot + lean * from - less * slant, inner = foot + lean * from - (kSignThick - less) * slant;
            if (!legs) { yield return (-outer, outer); yield break; }
            // The outer pillars of a bridge stand a little inwards from the ends of its deck.
            if (shape == Shape.Bridge) foreach (int s in new[] { -1, 0, 1 }) yield return (s * (foot - kPillar) - (kPillar / 2 - less), s * (foot - kPillar) + (kPillar / 2 - less)); else { yield return (-outer, -inner); yield return (inner, outer); }
        }

        /// <summary>
        /// The colour of an arrow and its sign, by where the road lies after the click (see Layers.Level). All are from the stylesheet of the game's own UI (index.css, 1.7):
        /// a bridge has the blue of titles (accentColorNormal), and a tunnel the brown of the bars for negative values, a little darker. Where the road lies on the land, also when that is dug away or raised for it, it is the highlightGreen.
        /// </summary>
        public static float[] Color(int level) { int c = level == Layers.kOnBridge ? 0x4bc3f1 : level == Layers.kInTunnel ? 0x805737 : 0x41d880; return new[] { (c >> 16) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f }; }
    }
}
