using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// How roads are painted in one part of the world, as numbers: metres, and degrees for the arms of a V. Where they come from is in docs/painting.md.
    /// </summary>
    internal sealed class Region
    {
        public string name;
        /// <summary>The line between two lanes: how long a dash is, the gap after it, and how wide it is.</summary>
        public double dash, gap, wide;
        /// <summary>The same beside a lane that joins or leaves.</summary>
        public double besideDash, besideGap, besideWide;
        /// <summary>The line at the edge of the road, and whether the one on the side of the traffic that comes the other way is yellow.</summary>
        public double edge; public bool yellow;
        /// <summary>Stripes between lanes that part or meet: how wide one is, metres from one to the next along the road, and the angle of its arms to the road.</summary>
        public double stripe, every, arms;

        public static readonly Region[] All =
        {
            new Region { name = "USA", dash = 3.05, gap = 9.14, wide = 0.15, besideDash = 0.91, besideGap = 2.74, besideWide = 0.3, edge = 0.15, yellow = true, stripe = 0.3, every = 3, arms = 45 },
            new Region { name = "England", dash = 2, gap = 7, wide = 0.15, besideDash = 1, besideGap = 1, besideWide = 0.2, edge = 0.2, stripe = 0.6, every = 3, arms = 45 },
            new Region { name = "Germany", dash = 6, gap = 12, wide = 0.15, besideDash = 6, besideGap = 6, besideWide = 0.3, edge = 0.3, stripe = 0.5, every = 4, arms = 26.6 },
            new Region { name = "Japan", dash = 8, gap = 12, wide = 0.15, besideDash = 3, besideGap = 3, besideWide = 0.45, edge = 0.2, stripe = 0.45, every = 2.07, arms = 45 },
            new Region { name = "China", dash = 6, gap = 9, wide = 0.15, besideDash = 3, besideGap = 3, besideWide = 0.45, edge = 0.2, yellow = true, stripe = 0.45, every = 2.05, arms = 45 }
        };
    }

    /// <summary>
    /// Works out the paint of roads from nothing but their lanes. For each side of each lane it looks at what lies beside it: nothing, so the road ends there and the line is solid; another lane,
    /// so the line is dashed; a lane that joins or leaves, so the dashes are short and wide; a narrow gap to a lane that parts or meets, so it is filled with stripes; or the inside of another
    /// lane, so there is no line. Knows nothing of the game.
    /// </summary>
    internal static class Painter
    {
        /// <summary>Places along a lane, one about every metre. A gap wider than kPaved is no longer asphalt. Roads that lie more than kLevel apart in height have nothing to do with each other.</summary>
        private const double kStep = 1, kPaved = 4.5, kLevel = 2.5, kTouch = 0.45;
        /// <summary>So far from where a lane joins or leaves, the line beside it says so. Longer than the lanes beside a highway are.</summary>
        private const double kBeside = 300;
        /// <summary>What is shorter than this is taken as what lies before it: lanes never meet to the centimetre.</summary>
        private const int kShort = 3;

        private sealed class Spot { public P p; public V along; public Chain on; public int i; }
        private sealed class Chain { public Spot[] spots; public double[] far; public double half; public Side[][] sides; public List<StreetPaint.Near> near; }
        /// <summary>What lies beside a lane. Where several do, the last of these counts.</summary>
        private enum What { Edge, Gap, Against, Lane, Inside, Crossing }
        private struct Side { public What what; public Chain other; public double gap; }

        /// <summary>left: traffic drives on the left. Then the yellow edge is the right one, because it is the one beside the traffic that comes the other way.</summary>
        public static List<Stroke> Paint(IEnumerable<LanePiece> lanes, Region region, bool left)
        {
            var pieces = lanes.Where(l => l.at.Length > 1).ToList(); var chains = Chains(pieces, StreetPaint.Nears(lanes as IList<LanePiece> ?? lanes.ToList(), region)); var near = new Dictionary<long, List<Spot>>();
            foreach (var s in chains.SelectMany(c => c.spots)) { long k = Key(s.p.Flat, 0, 0); if (!near.TryGetValue(k, out var l)) near[k] = l = new List<Spot>(); l.Add(s); }
            foreach (var c in chains) c.sides = new[] { -1, 1 }.Select(side => Smooth(c.spots.Select(s => Beside(s, side, near)).ToArray())).ToArray();
            var r = new List<Stroke>(); foreach (var c in chains) for (int side = 0; side < 2; side++) Lines(c, side, region, left, r); return r;
        }

        // ---- lanes as whole ways ----

        private const double kCell = 8;
        private static long Key(V p, int dx, int dz) => ((long)Math.Floor(p.x / kCell) + dx) * 1000003L + (long)Math.Floor(p.z / kCell) + dz;
        private static V Unit(V v) { double l = v.Length; return l < 1e-9 ? new V(0, 0) : v * (1 / l); }
        private static V Right(V along) => new V(along.z, -along.x);

        /// <summary>Joins the pieces that run on into each other, so that dashes run on too. Where a lane splits, it goes on straight.</summary>
        private static List<Chain> Chains(List<LanePiece> all, Dictionary<LanePiece, StreetPaint.Near> nears)
        {
            var links = new List<KeyValuePair<double, int[]>>(); var starts = new Dictionary<long, List<int>>(); for (int i = 0; i < all.Count; i++) { long k = Key(all[i].at[0].Flat, 0, 0); if (!starts.TryGetValue(k, out var l)) starts[k] = l = new List<int>(); l.Add(i); }
            for (int i = 0; i < all.Count; i++)
            {
                var a = all[i].at; P end = a[a.Length - 1]; V go = Unit(end.Flat - a[a.Length - 2].Flat);
                for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) if (starts.TryGetValue(Key(end.Flat, dx, dz), out var l)) foreach (int j in l)
                {
                    var b = all[j].at; double off = (b[0].Flat - end.Flat).Length, turn = go.Dot(Unit(b[1].Flat - b[0].Flat)); if (i == j || off > 0.8 || Math.Abs(b[0].y - end.y) > 1 || turn < 0.95) continue;
                    links.Add(new KeyValuePair<double, int[]>(off + (1 - turn) * 20, new[] { i, j }));
                }
            }
            var next = Enumerable.Repeat(-1, all.Count).ToArray(); var before = Enumerable.Repeat(-1, all.Count).ToArray(); foreach (var l in links.OrderBy(l => l.Key).ThenBy(l => l.Value[0]).ThenBy(l => l.Value[1])) if (next[l.Value[0]] < 0 && before[l.Value[1]] < 0) { next[l.Value[0]] = l.Value[1]; before[l.Value[1]] = l.Value[0]; }
            var r = new List<Chain>(); var done = new bool[all.Count];
            // Those with a beginning first, and then the ones that go round.
            foreach (int first in Enumerable.Range(0, all.Count).OrderBy(i => before[i] < 0 ? 0 : 1).ToList())
            {
                if (done[first]) continue; var at = new List<P>(); var near = new List<StreetPaint.Near>(); for (int i = first; i >= 0 && !done[i]; i = next[i]) { done[i] = true; if (nears.TryGetValue(all[i], out var s)) near.Add(s.After(at.Zip(at.Skip(1), (a, b) => (b.Flat - a.Flat).Length).Sum())); at.AddRange(at.Count == 0 ? all[i].at : all[i].at.Skip(1)); } var c = Even(at, all[first].width / 2); if (c != null) { c.near = near; r.Add(c); }
            }
            return r;
        }

        private static Chain Even(List<P> at, double half)
        {
            var far = new double[at.Count]; for (int i = 1; i < at.Count; i++) far[i] = far[i - 1] + (at[i].Flat - at[i - 1].Flat).Length; double length = far[at.Count - 1]; if (length < 2) return null;
            int n = Math.Max(2, (int)Math.Round(length / kStep)), k = 0; var c = new Chain { spots = new Spot[n + 1], far = new double[n + 1], half = half };
            for (int i = 0; i <= n; i++) { double s = length * i / n; while (k < at.Count - 2 && far[k + 1] < s) k++; double d = far[k + 1] - far[k]; c.spots[i] = new Spot { p = Between(at[k], at[k + 1], d < 1e-9 ? 0 : (s - far[k]) / d), on = c, i = i }; c.far[i] = s; }
            for (int i = 0; i <= n; i++) c.spots[i].along = Unit(c.spots[Math.Min(n, i + 1)].p.Flat - c.spots[Math.Max(0, i - 1)].p.Flat); return c;
        }

        private static P Between(P a, P b, double t) => new P(a.Flat + (b.Flat - a.Flat) * t, a.y + (b.y - a.y) * t);

        // ---- what lies beside a lane ----

        private static Side Beside(Spot s, int side, Dictionary<long, List<Spot>> near)
        {
            V outward = Right(s.along) * side, border = s.p.Flat + outward * s.on.half; var best = new Side { what = What.Edge, gap = 1e9 };
            // Of each other lane, the place that lies straight beside this one.
            var beside = new Dictionary<Chain, KeyValuePair<double, Spot>>();
            for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) if (near.TryGetValue(Key(border, dx, dz), out var l)) foreach (var o in l)
            {
                if (o.on == s.on && Math.Abs(o.i - s.i) * kStep < 60 || Math.Abs(o.p.y - s.p.y) > kLevel) continue; double off = (o.p.Flat - border).Length; if (!beside.TryGetValue(o.on, out var was) || off < was.Key) beside[o.on] = new KeyValuePair<double, Spot>(off, o);
            }
            foreach (var o in beside.Values.Select(b => b.Value))
            {
                V to = border - o.p.Flat; double across = Math.Abs(to.Dot(Right(o.along))), way = s.along.Dot(o.along); bool last = o.i == 0 || o.i == o.on.spots.Length - 1; if (last && Math.Abs(to.Dot(o.along)) > kStep) continue; // it has ended before here
                double gap = across - o.on.half; bool out_ = (o.p.Flat - border).Dot(outward) > 0;
                What what = gap < -kTouch ? (way > 0.8 ? What.Inside : What.Crossing) : gap < kTouch && out_ && Math.Abs(way) > 0.95 ? (way > 0 ? What.Lane : What.Against) : gap >= kTouch && gap < kPaved && out_ && way > 0.8 ? What.Gap : What.Edge;
                if (what > best.what || what == best.what && what != What.Edge && gap < best.gap) best = new Side { what = what, other = o.on, gap = Math.Max(0, gap) };
            }
            return best;
        }

        private static bool Same(Side a, Side b) => a.what == b.what && a.other == b.other;

        /// <summary>Runs of the same, from where to where.</summary>
        private static List<int[]> Runs(Side[] s) { var r = new List<int[]>(); for (int i = 0, j; i < s.Length; i = j) { j = i; while (j < s.Length && Same(s[i], s[j])) j++; r.Add(new[] { i, j - 1 }); } return r; }

        private static Side[] Smooth(Side[] s)
        {
            foreach (var r in Runs(s)) if (r[1] - r[0] + 1 < kShort && r[0] > 0) for (int i = r[0]; i <= r[1]; i++) s[i] = s[r[0] - 1]; return s;
        }

        // ---- the paint ----

        private static void Lines(Chain c, int side, Region region, bool left, List<Stroke> to)
        {
            var sides = c.sides[side]; int sign = side == 0 ? -1 : 1; bool right = side == 1; int n = sides.Length; var runs = Runs(sides);
            foreach (var r in runs)
            {
                var s = sides[r[0]]; int first = Math.Max(0, r[0] - 1), last = Math.Min(n - 1, r[1] + 1); // up to the middle between two places
                double from = r[0] == 0 ? 0 : (c.far[r[0]] + c.far[first]) / 2, until = r[1] == n - 1 ? c.far[n - 1] : (c.far[r[1]] + c.far[last]) / 2;
                if (s.what == What.Edge || s.what == What.Gap)
                {
                    bool yellow = region.yellow && right == left && s.what == What.Edge; Line(c, sign * (c.half - region.edge / 2), from, until, region.edge, yellow, Rule.Edge, to); if (s.what == What.Gap && right) Stripes(c, sides, r, region, to);
                }
                else if (s.what == What.Lane && right)
                {
                    // Near the place where one of the two joins or leaves the other, the dashes are short and wide.
                    var parts = Parts(sides, runs, s.other).Select(i => c.far[i]).ToList(); Func<double, bool> beside = x => parts.Any(q => Math.Abs(q - x) < kBeside);
                    var cuts = new[] { from, until }.Concat(parts.SelectMany(q => new[] { q - kBeside, q + kBeside }).Concat(c.near.SelectMany(q => new[] { q.from, q.end })).Where(q => q > from + 0.01 && q < until - 0.01)).OrderBy(q => q).ToList();
                    for (int i = 0; i + 1 < cuts.Count; i++)
                    {
                        // Just before a junction the line is another one.
                        double x = (cuts[i] + cuts[i + 1]) / 2; var near = c.near.FirstOrDefault(q => q.from < x && x < q.end); if (near == null) Dashes(c, cuts[i], cuts[i + 1], beside(x), region, to); else foreach (var m in near.Marks(cuts[i], cuts[i + 1])) Line(c, c.half, m[0], m[1], region.wide, false, Rule.Lane, to);
                    }
                }
                else if (s.what == What.Against && !right) Line(c, -c.half + region.wide, from, until, region.wide, region.yellow, Rule.Middle, to); // each direction paints its own of the two
            }
        }

        private static void Dashes(Chain c, double from, double until, bool beside, Region region, List<Stroke> to)
        {
            double on = beside ? region.besideDash : region.dash, all = on + (beside ? region.besideGap : region.gap); for (double k = Math.Floor(from / all); k * all < until; k++) { double a = Math.Max(from, k * all), b = Math.Min(until, k * all + on); if (b - a > 0.3) Line(c, c.half, a, b, beside ? region.besideWide : region.wide, false, beside ? Rule.Beside : Rule.Lane, to); }
        }

        /// <summary>Where that lane to the right of this one goes away from it or comes to it, or begins or ends there while this one goes on. What another lane does in between does not count.</summary>
        private static IEnumerable<int> Parts(Side[] sides, List<int[]> runs, Chain other)
        {
            const int kAlone = 12;
            for (int i = 0; i < runs.Count; i++)
            {
                var r = runs[i]; var s = sides[r[0]]; bool apart = s.other == other && (s.what == What.Gap || s.what == What.Inside), alone = s.what == What.Edge && r[1] - r[0] >= kAlone;
                if (apart || alone && i < runs.Count - 1 && sides[r[1] + 1].other == other) yield return r[1]; if (apart || alone && i > 0 && sides[r[0] - 1].other == other) yield return r[0];
            }
        }

        private static P At(Chain c, double s, double aside)
        {
            int n = c.far.Length - 1; double x = Math.Max(0, Math.Min(n, s / c.far[n] * n)); int i = Math.Min(n - 1, (int)x); double t = x - i; var p = Between(c.spots[i].p, c.spots[i + 1].p, t); return new P(p.Flat + Right(Unit(c.spots[i].along * (1 - t) + c.spots[i + 1].along * t)) * aside, p.y);
        }

        private static void Line(Chain c, double aside, double from, double until, double wide, bool yellow, Rule rule, List<Stroke> to)
        {
            if (until - from < 0.3) return; int n = Math.Max(1, (int)Math.Ceiling((until - from) / 2)); to.Add(new Stroke { at = Enumerable.Range(0, n + 1).Select(i => At(c, from + (until - from) * i / n, aside)).ToArray(), wide = wide, yellow = yellow, rule = rule });
        }

        /// <summary>Fills the gap to the right of a lane. Each stripe is a V whose tip points to where the traffic comes from.</summary>
        private static void Stripes(Chain c, Side[] sides, int[] run, Region region, List<Stroke> to)
        {
            double from = c.far[run[0]], until = c.far[run[1]], back = 1 / Math.Tan(region.arms * Math.PI / 180); const double least = 0.3;
            Func<double, double> gap = s => { double x = Math.Max(run[0], Math.Min(run[1], s / c.far[c.far.Length - 1] * (c.far.Length - 1))); int i = Math.Min(run[1], (int)x), j = Math.Min(run[1], i + 1); return sides[i].gap + (sides[j].gap - sides[i].gap) * (x - i); };
            // The tips lie at even distances from where the gap is narrow, so they stay when its wide end changes.
            bool opens = gap(until) >= gap(from); double reach = kPaved / 2 * back;
            for (double k = -Math.Ceiling(reach / region.every); ; k++)
            {
                double tip = opens ? from + k * region.every : until - k * region.every - reach; if (opens ? tip > until : tip < from - reach) break; if (!opens && tip > until) continue;
                foreach (int arm in new[] { -1, 1 })
                {
                    // From the middle outwards to the lane. One that has no room on both sides is left out.
                    double b = 0; bool whole = tip >= from && tip <= until; while (whole && b <= gap(tip + b * back) / 2) { b += 0.05; whole = tip + b * back <= until; } if (!whole || b < least) continue; Func<double, P> place = u => { double s = tip + u * back; return At(c, s, c.half + gap(s) / 2 + arm * u); };
                    to.Add(new Stroke { at = new[] { place(0), place(b) }, wide = region.stripe, rule = Rule.Stripe });
                }
            }
        }

        // ---- lanes of a plan ----

        /// <summary>The lanes of an interchange that is not built yet. Those of a road that stands are read in the game.</summary>
        public static List<LanePiece> Lanes(Drawn plan, Func<string, RoadType> type, bool left)
        {
            var r = new List<LanePiece>();
            foreach (var road in plan.roads)
            {
                var k = type(road.prefab); if (k == null || !k.road) continue; double wide = k.highway ? 4 : 3; var c = new Curved(road.curve[0], road.curve[1], road.curve[2], road.curve[3]); int n = Math.Max(2, (int)Math.Ceiling(c.Length / 2));
                Action<double, bool> add = (aside, back) => { var at = Enumerable.Range(0, n + 1).Select(i => { double t = i / (double)n; var p = c.At(t); return new P(p.Flat + Right(c.Along(t)) * aside, p.y); }); r.Add(new LanePiece { at = (back ? at.Reverse() : at).ToArray(), width = wide }); };
                if (k.oneway) for (int i = 0; i < k.lanes; i++) add((i - (k.lanes - 1) / 2.0) * wide, false);
                else for (int i = 0; i < k.lanes / 2; i++) foreach (int way in new[] { 1, -1 }) add(way * (left ? -1 : 1) * (k.Aside + (i - (k.lanes / 2 - 1) / 2.0) * wide), way < 0);
            }
            return r;
        }
    }
}
