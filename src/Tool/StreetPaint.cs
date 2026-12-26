using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// What a street has where it crosses or joins others: stop lines, give way lines, lines that lead through a junction. Ends of ramps have the same. Needs to know of each lane whether it
    /// stops or gives way at its end, and the ways through the junction. Numbers are in metres; where they come from, and which are guesses, is in docs/painting.md.
    /// </summary>
    internal static class StreetPaint
    {
        /// <summary>How one country paints its junctions.</summary>
        private sealed class Look
        {
            /// <summary>The stop line: how wide, and how far before the end of the road. The game's zebra crossing begins behind that end.</summary>
            public double stop, before;
            /// <summary>The line between two lanes just before a stop line: so long, and solid if there is no gap. giving: also before a give way line.</summary>
            public double near, nearDash, nearGap; public bool giving;
            /// <summary>The give way line: each mark so long across the road, the space to the next, and how wide it is along the road. Then the rows, and the space between two.</summary>
            public double mark, space, wide, between; public int rows;
            public double Deep => rows * wide + (rows - 1) * between;
            /// <summary>The marks are filled triangles whose tips point at the traffic.</summary>
            public bool teeth;
            /// <summary>A large triangle in the lane before the give way line: its size, how far from the line, and how wide its base and its sides are painted.</summary>
            public double sign, signLong, signBefore, signBase, signSide;
            /// <summary>Lines through a junction.</summary>
            public double guideDash, guideGap, guideWide;
        }

        private static readonly Dictionary<string, Look> s_Looks = new Dictionary<string, Look>
        {
            ["USA"] = new Look { stop = 0.6, before = 1.2, near = 30, mark = 0.6, space = 0.3, wide = 0.9, rows = 1, teeth = true, guideDash = 0.6, guideGap = 1.2, guideWide = 0.15 },
            ["England"] = new Look { stop = 0.3, before = 1, near = 30, nearDash = 4, nearGap = 2, giving = true, mark = 0.6, space = 0.3, wide = 0.2, rows = 2, between = 0.3, sign = 1.25, signLong = 3.75, signBefore = 2.1, signBase = 0.3, signSide = 0.15, guideDash = 1, guideGap = 1, guideWide = 0.1 },
            ["Germany"] = new Look { stop = 0.5, before = 1, near = 30, mark = 0.5, space = 0.25, wide = 0.5, rows = 1, guideDash = 1, guideGap = 1, guideWide = 0.12 },
            ["Japan"] = new Look { stop = 0.45, before = 1, near = 30, mark = 2, space = 2, wide = 0.15, rows = 1, sign = 1.5, signLong = 3, signBefore = 2, signBase = 0.3, signSide = 0.15, guideDash = 2, guideGap = 2, guideWide = 0.15 },
            ["China"] = new Look { stop = 0.4, before = 1, near = 40, mark = 0.6, space = 0.2, wide = 0.2, rows = 2, between = 0.2, sign = 1.2, signLong = 3, signBefore = 2, signBase = 0.4, signSide = 0.15, guideDash = 2, guideGap = 2, guideWide = 0.15 }
        };

        public static List<Stroke> Paint(IList<LanePiece> lanes, Region region, bool left)
        {
            var look = s_Looks[region.name]; var r = new List<Stroke>();
            foreach (var f in Fronts(lanes)) Front(f, look, region, left, r);
            foreach (var junction in lanes.Where(l => l.node && l.at.Length > 1).GroupBy(l => l.road)) Guides(junction.Select(l => new Way(l)).Where(w => w.length > kLarge).ToList(), look, left, r);
            return r;
        }

        // ---- the last metres before a junction ----

        /// <summary>
        /// The part of a lane, in metres along its piece, where the line to the next lane looks different, because a junction comes. It is painted up to `until`, and from there to `end` is nothing:
        /// the stop line or give way line lies there.
        /// </summary>
        internal sealed class Near
        {
            public double from, until, end; private readonly double m_Dash, m_Gap, m_Left;
            /// <summary>left: metres from `until` to the stop line, when that is on a later piece.</summary>
            public Near(double from, double until, double end, double dash, double gap, double left) { this.from = from; this.until = until; this.end = end; m_Dash = dash; m_Gap = gap; m_Left = left; }
            /// <summary>The same, counted from a place further back.</summary>
            public Near After(double metres) => new Near(from + metres, until + metres, end + metres, m_Dash, m_Gap, m_Left);
            /// <summary>What is painted between these two places, each from where to where. Dashes are counted back from the junction.</summary>
            public IEnumerable<double[]> Marks(double a, double b)
            {
                b = Math.Min(b, until); if (m_Gap == 0) { if (b > a) yield return new[] { a, b }; yield break; }
                for (double e = until + m_Left; e > a; e -= m_Dash + m_Gap) if (e - m_Dash < b) yield return new[] { Math.Max(a, e - m_Dash), Math.Min(b, e) };
            }
        }

        /// <summary>For Painter: of each lane that stops soon, where the line beside it changes: the one on its right, or on its left where traffic drives on the left. It goes back over several pieces of road, but not over another junction.</summary>
        public static Dictionary<LanePiece, Near> Nears(IList<LanePiece> lanes, Region region, bool left)
        {
            var look = s_Looks[region.name]; var r = new Dictionary<LanePiece, Near>(); var ending = Fronts(lanes).SelectMany(f => left ? f.Skip(1) : f.Take(f.Count - 1)).ToList(); if (ending.Count == 0) return r;
            var before = new List<LanePiece>[lanes.Count]; foreach (var l in lanes) if (l.to != null) foreach (int j in l.to) (before[j] = before[j] ?? new List<LanePiece>()).Add(l);
            var at = new Dictionary<LanePiece, int>(); for (int i = 0; i < lanes.Count; i++) at[lanes[i]] = i;
            foreach (var w in ending)
            {
                double all = w.lane.stops || look.giving ? look.near : 0, rest = all, gone = Math.Min(w.length, w.lane.stops ? look.before + look.stop : look.Deep); var l = w.lane; double length = w.length;
                while (true)
                {
                    double from = Math.Max(0, length - gone - rest); if (!r.TryGetValue(l, out var was) || was.from > from) r[l] = new Near(from, length - gone, length, look.nearDash, look.nearGap, all - rest); rest -= length - gone; gone = 0;
                    var b = before[at[l]]; if (rest <= 0 || b == null || b.Count != 1 || b[0].to.Length != 1 || r.ContainsKey(b[0])) break; l = b[0]; length = new Way(l).length;
                }
            }
            return r;
        }

        // ---- stop lines and give way lines ----

        /// <summary>A lane as a line that can be asked for the place after so many metres.</summary>
        private sealed class Way
        {
            public readonly LanePiece lane; public readonly double length, half; private readonly double[] m_Far;
            public Way(LanePiece l) { lane = l; half = l.width / 2; m_Far = new double[l.at.Length]; for (int i = 1; i < m_Far.Length; i++) m_Far[i] = m_Far[i - 1] + (l.at[i].Flat - l.at[i - 1].Flat).Length; length = m_Far[m_Far.Length - 1]; }
            private int Of(double s) { int i = 0; while (i < m_Far.Length - 2 && m_Far[i + 1] < s) i++; return i; }
            public V Along(double s) { int i = Of(s); return Unit(lane.at[i + 1].Flat - lane.at[i].Flat); }
            /// <summary>The place after s metres, and so far to the right of it.</summary>
            public P At(double s, double aside = 0)
            {
                int i = Of(s); double d = m_Far[i + 1] - m_Far[i], t = d < 1e-9 ? 0 : Math.Max(0, Math.Min(1, (s - m_Far[i]) / d)); P a = lane.at[i], b = lane.at[i + 1]; return new P(a.Flat + (b.Flat - a.Flat) * t + Right(Along(s)) * aside, a.y + (b.y - a.y) * t);
            }
            public P End => lane.at[lane.at.Length - 1]; public V In => Along(0); public V Out => Along(length);
            /// <summary>How far it turns, in radians. Above zero is to the right.</summary>
            public double Turn { get { double sum = 0; for (int i = 0; i + 2 < lane.at.Length; i++) { V a = lane.at[i + 1].Flat - lane.at[i].Flat, b = lane.at[i + 2].Flat - lane.at[i + 1].Flat; sum += Math.Atan2(-a.Cross(b), a.Dot(b)); } return sum; } }
        }

        private static V Unit(V v) { double l = v.Length; return l < 1e-9 ? new V(0, 0) : v * (1 / l); }
        private static V Right(V along) => new V(along.z, -along.x);

        /// <summary>b lies on the right of a, both go the same way, and there is no room between them.</summary>
        private static bool Beside(P a, V along, double halfA, P b, V alongB, double halfB)
        {
            V to = b.Flat - a.Flat; return along.Dot(alongB) > 0.9 && Math.Abs(to.Dot(Right(along)) - halfA - halfB) < 0.6 && Math.Abs(to.Dot(along)) < 6 && Math.Abs(b.y - a.y) < 1;
        }

        /// <summary>The lanes that end side by side and have the same line there, from left to right.</summary>
        private static List<List<Way>> Fronts(IList<LanePiece> lanes)
        {
            var r = new List<List<Way>>();
            foreach (var g in lanes.Where(l => !l.node && l.at.Length > 1 && (l.stops || l.yields && Gives(l, lanes))).GroupBy(l => new { l.road, l.stops }))
            {
                var all = g.Select(l => new Way(l)).ToList(); var right = all.Select(a => all.FirstOrDefault(b => b != a && Beside(a.End, a.Out, a.half, b.End, b.Out, b.half))).ToList();
                for (int i = 0; i < all.Count; i++) if (!right.Contains(all[i])) { var f = new List<Way>(); for (var w = all[i]; w != null && !f.Contains(w); w = right[all.IndexOf(w)]) f.Add(w); r.Add(f); }
            }
            return r;
        }

        /// <summary>A lane that only joins a highway gives way too, but no country paints a line across it.</summary>
        private static bool Gives(LanePiece l, IList<LanePiece> lanes)
        {
            if (!l.highway || l.to == null) return true; const double kTurns = 0.5;
            return l.to.Select(i => lanes[i]).Any(w => !w.node ? !w.highway : Math.Abs(new Way(w).Turn) > kTurns || w.to != null && w.to.Any(j => !lanes[j].node && !lanes[j].highway));
        }

        private static void Front(List<Way> f, Look look, Region region, bool left, List<Stroke> to)
        {
            Way first = f[0], last = f[f.Count - 1]; V d = Unit(f.Aggregate(new V(0, 0), (sum, w) => sum + w.Out)), across = Right(d); int road = first.lane.road; bool stops = first.lane.stops;
            // Square to the road, where the first of the lanes ends. It stays off the lines on both sides: another colour, or the line between both directions.
            double wide = stops ? look.stop : look.Deep, front = f.Min(w => w.End.Flat.Dot(d)) - (stops ? look.before : 0), aside = Math.Max(region.edge, 1.5 * region.wide);
            Func<Way, double, P> border = (w, off) => { double s = w.length; for (int i = 0; i < 4; i++) s = Math.Max(0, Math.Min(w.length, s - (w.At(s).Flat.Dot(d) - front))); var p = w.At(s); return new P(p.Flat + across * off, p.y); };
            P a = border(first, aside - first.half), b = border(last, last.half - aside); double length = (b.Flat - a.Flat).Dot(across); if (length < 0.5) return; b = new P(a.Flat + across * length, b.y);
            // So far from its left end, and so far back from the junction.
            Func<double, double, P> at = (x, back) => new P(a.Flat + across * x - d * back, a.y + (b.y - a.y) * x / length); Action<P, P, double> line = (p, q, w) => to.Add(new Stroke { at = new[] { p, q }, wide = w, rule = stops ? Rule.Stop : Rule.Yield, road = road });
            if (stops) { line(at(0, wide / 2), at(length, wide / 2), wide); return; }
            int n = Math.Max(1, (int)((length + look.space) / (look.mark + look.space))); double mark = Math.Min(look.mark, length), left0 = (length - n * mark - (n - 1) * look.space) / 2;
            for (int i = 0; i < n; i++)
            {
                double x = left0 + i * (mark + look.space); if (look.teeth) { Tooth(x, mark, look.wide, at, line); continue; }
                for (int row = 0; row < look.rows; row++) { double back = look.wide / 2 + row * (look.wide + look.between); line(at(x, back), at(x + mark, back), look.wide); }
            }
            if (look.sign == 0) return;
            foreach (var w in f)
            {
                double middle = (w.End.Flat - a.Flat).Dot(across), near = wide + look.signBefore, far = near + look.signLong, half = look.sign / 2; if (w.length < far + 1) continue;
                line(at(middle - half, near + look.signBase / 2), at(middle + half, near + look.signBase / 2), look.signBase); foreach (int side in new[] { -1, 1 }) line(at(middle + side * (half - look.signSide / 2), near + look.signBase / 2), at(middle + side * look.signSide / 4, far), look.signSide);
            }
        }

        /// <summary>A filled triangle made of three lines: one along each side up to the tip, and a wide one that fills the hole between them.</summary>
        private static void Tooth(double x, double mark, double high, Func<double, double, P> at, Action<P, P, double> line)
        {
            // The ones at the sides lie half their width inside. They stop a little before the tip, because their ends are square.
            double wide = mark / 4, inside = wide / 2 * Math.Sqrt(high * high + mark * mark / 4) / high, middle = x + mark / 2;
            foreach (int s in new[] { -1, 1 }) line(at(middle + s * (mark / 2 - inside), 0), at(middle, high * 0.85), wide); line(at(middle, 0), at(middle, high * 0.55), mark / 2);
        }

        // ---- lines through a junction ----

        /// <summary>Ways through a junction that are shorter than this need no line. So much stays free at both ends, for the game's zebra crossings.</summary>
        private const double kLarge = 15, kZebra = 5;
        /// <summary>From this radius on, a turn across the other traffic is so wide that drivers lose their way: as in the one junction of a SPUI.</summary>
        private const double kWideTurn = 25;
        private const double kTurn = 0.8, kStraight = 0.6;

        private static void Guides(List<Way> ways, Look look, bool left, List<Stroke> to)
        {
            var done = new List<Stroke>(); var turn = ways.ToDictionary(w => w, w => w.Turn); var pairs = new List<Way[]>();
            foreach (var a in ways) foreach (var b in ways)
            {
                if (a == b || !Beside(a.lane.at[0], a.In, a.half, b.lane.at[0], b.In, b.half) || !Beside(a.End, a.Out, a.half, b.End, b.Out, b.half)) continue; double ta = turn[a], tb = turn[b];
                if (Math.Abs(ta) > kTurn && Math.Abs(tb) > kTurn && ta * tb > 0 || Math.Abs(ta) < kStraight && Math.Abs(tb) < kStraight && ways.Any(o => Math.Abs(turn[o]) < kStraight && Swaps(a, o))) pairs.Add(new[] { a, b });
            }
            // Where two lanes may turn into several others, the shortest way is the one that is shown.
            foreach (var p in pairs.GroupBy(p => new { a = Place(p[0]), b = Place(p[1]), right = turn[p[0]] > kTurn, turns = Math.Abs(turn[p[0]]) > kTurn }).Select(g => g.OrderBy(p => p[0].length + p[1].length).First()))
                Dashes(Math.Min(p[0].length, p[1].length), t => { P a = p[0].At(t * p[0].length, p[0].half), b = p[1].At(t * p[1].length, -p[1].half); return new P((a.Flat + b.Flat) * 0.5, (a.y + b.y) / 2); }, look, p[0].lane.road, done);
            int sign = left ? 1 : -1; // to which side one turns across the other traffic
            foreach (var w in ways.Where(w => turn[w] * sign > kTurn && w.length / Math.Abs(turn[w]) > kWideTurn).GroupBy(Place).Select(g => g.OrderBy(w => w.length).First()))
                if (!ways.Any(o => turn[o] * sign > kTurn && (left ? Beside(o.lane.at[0], o.In, o.half, w.lane.at[0], w.In, w.half) : Beside(w.lane.at[0], w.In, w.half, o.lane.at[0], o.In, o.half)))) Dashes(w.length, t => w.At(t * w.length, -sign * w.half), look, w.lane.road, done);
            to.AddRange(done);
        }

        /// <summary>Where a way begins, the same for all that begin in one lane.</summary>
        private static string Place(Way w) { P p = w.lane.at[0]; return FormattableString.Invariant($"{Math.Round(p.x)},{Math.Round(p.z)}"); }

        /// <summary>The traffic that comes the other way crosses this one, so both change sides: as in a diverging diamond.</summary>
        private static bool Swaps(Way a, Way o)
        {
            if (a.In.Dot(o.In) > -0.5) return false; const int kParts = 8; Func<Way, int, V> at = (w, i) => w.At(w.length * i / kParts).Flat;
            for (int i = 0; i < kParts; i++) for (int j = 0; j < kParts; j++) if (Cross(at(a, i), at(a, i + 1), at(o, j), at(o, j + 1))) return true; return false;
        }

        private static bool Cross(V a, V b, V c, V d) => (b - a).Cross(c - a) * (b - a).Cross(d - a) < 0 && (d - c).Cross(a - c) * (d - c).Cross(b - c) < 0;

        /// <summary>Even dashes along a line whose places are asked for from 0 to 1. One that would lie over a dash of another line is left out.</summary>
        private static void Dashes(double length, Func<double, P> place, Look look, int road, List<Stroke> done)
        {
            double all = look.guideDash + look.guideGap, room = length - 2 * kZebra; int n = (int)((room + look.guideGap) / all); double start = (length - n * all + look.guideGap) / 2;
            for (int i = 0; i < n; i++)
            {
                double s = start + i * all; int parts = Math.Max(1, (int)Math.Ceiling(look.guideDash)); var at = Enumerable.Range(0, parts + 1).Select(k => place((s + look.guideDash * k / parts) / length)).ToArray();
                // A little longer on both ends, so that two never touch either.
                V a = at[0].Flat, b = at[parts].Flat, more = Unit(b - a) * 0.4; if (done.Any(o => { V c = o.at[0].Flat, d = o.at[o.at.Length - 1].Flat, m = Unit(d - c) * 0.4; return Cross(a - more, b + more, c - m, d + m); })) continue;
                done.Add(new Stroke { at = at, wide = look.guideWide, rule = Rule.Guide, road = road });
            }
        }
    }
}
