using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// One piece of a lane as places along its middle, in the direction of its traffic: a lane of a road between two junctions, or a way through a junction.
    /// </summary>
    internal sealed class LanePiece
    {
        public P[] at; public double width;
        /// <summary>The road or junction that the lane belongs to. Its paint belongs to the same one, and is made anew with it.</summary>
        public int road;
        /// <summary>A way through a junction, and not a lane of a road.</summary>
        public bool node;
        /// <summary>Of a highway or a ramp, and not of a street.</summary>
        public bool highway = true;
        /// <summary>Places in the list of lanes, of the pieces that traffic goes on to from here. Null when nobody has said so: then Lanes.Link finds them.</summary>
        public int[] to;
        /// <summary>Traffic has to stop at the end of this piece (lights or a stop sign), or to give way there.</summary>
        public bool stops, yields;
        /// <summary>Km/h, or 0.</summary>
        public double speed;
    }

    internal enum Rule { Edge, Lane, Beside, Middle, Stripe, Arrow, Word, Stop, Yield, Guide }

    /// <summary>One piece of paint: a line through these places. All paint is made of these, arrows and letters too, so that there is only one thing to draw in the game.</summary>
    internal sealed class Stroke { public P[] at; public double wide; public bool yellow; public Rule rule; public int road; }

    internal static class Lanes
    {
        /// <summary>Says for each piece where it goes on, from the places alone, where it isn't said yet.</summary>
        public static void Link(IList<LanePiece> all)
        {
            const double kCell = 4; Func<V, int, int, long> key = (p, dx, dz) => ((long)Math.Floor(p.x / kCell) + dx) * 1000003L + (long)Math.Floor(p.z / kCell) + dz; if (all.All(l => l.to != null)) return;
            var starts = new Dictionary<long, List<int>>(); for (int i = 0; i < all.Count; i++) { long k = key(all[i].at[0].Flat, 0, 0); if (!starts.TryGetValue(k, out var l)) starts[k] = l = new List<int>(); l.Add(i); }
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].to != null) continue; var a = all[i].at; P end = a[a.Length - 1]; V go = Way(a[a.Length - 2], end); var to = new List<int>();
                for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) if (starts.TryGetValue(key(end.Flat, dx, dz), out var l))
                    foreach (int j in l) { var b = all[j].at; if (i != j && (b[0].Flat - end.Flat).Length < 0.8 && Math.Abs(b[0].y - end.y) < 1 && go.Dot(Way(b[0], b[1])) > 0.95) to.Add(j); }
                all[i].to = to.OrderBy(j => j).ToArray();
            }
        }

        private static V Way(P a, P b) { V v = b.Flat - a.Flat; double l = v.Length; return l < 1e-9 ? new V(0, 0) : v * (1 / l); }
    }

    /// <summary>Everything that is painted, put together from its parts. The game side calls only this.</summary>
    internal static class PaintWork
    {
        /// <summary>The paint of these lanes. left: traffic drives on the left. arrows: also our own arrows and words; only where the game's are hidden, or two lie over each other.</summary>
        public static List<Stroke> Of(IList<LanePiece> lanes, Region region, bool left, bool arrows)
        {
            Lanes.Link(lanes); var r = Painter.Paint(lanes, region, left); r.AddRange(StreetPaint.Paint(lanes, region, left)); if (arrows) r.AddRange(Signs.Paint(lanes, region, left)); return r;
        }
    }
}
