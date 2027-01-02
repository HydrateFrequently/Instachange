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
        /// <summary>For how many metres the line beside a lane that joins or leaves is special.</summary>
        public double besideFar = 300;
        /// <summary>The line between both directions: its dashes where each has one lane, 0 for solid, those shortly before a junction, and whether it is two lines there, and with more lanes.</summary>
        public double middleDash, middleGap, middleNearDash, middleNearGap, middleWide = 0.15; public bool middleTwo, middleTwoWide = true;
        /// <summary>The same for roads that are no highways.</summary>
        public Region street;
        public Region For(LanePiece lane) => lane.highway || street == null ? this : street;

        public static readonly Region[] All =
        {
            new Region { name = "USA", dash = 3.05, gap = 9.14, wide = 0.15, besideDash = 0.91, besideGap = 2.74, besideWide = 0.3, edge = 0.15, yellow = true, stripe = 0.3, every = 3, arms = 45,
                street = new Region { name = "USA", dash = 3.05, gap = 9.14, wide = 0.15, besideDash = 0.91, besideGap = 2.74, besideWide = 0.2, edge = 0.15, yellow = true, stripe = 0.3, every = 3, arms = 45, besideFar = 30, middleTwo = true } },
            new Region { name = "England", dash = 2, gap = 7, wide = 0.15, besideDash = 1, besideGap = 1, besideWide = 0.2, edge = 0.2, stripe = 0.6, every = 3, arms = 45,
                street = new Region { name = "England", dash = 1, gap = 5, wide = 0.1, besideDash = 1, besideGap = 1, besideWide = 0.15, edge = 0.1, stripe = 0.3, every = 3, arms = 45, besideFar = 30, middleDash = 2, middleGap = 4, middleNearDash = 4, middleNearGap = 2, middleWide = 0.1, middleTwoWide = false } },
            new Region { name = "Germany", dash = 6, gap = 12, wide = 0.15, besideDash = 6, besideGap = 6, besideWide = 0.3, edge = 0.3, stripe = 0.5, every = 4, arms = 26.6,
                street = new Region { name = "Germany", dash = 3, gap = 6, wide = 0.12, besideDash = 3, besideGap = 3, besideWide = 0.25, edge = 0.12, stripe = 0.5, every = 4, arms = 26.6, besideFar = 30, middleDash = 3, middleGap = 6, middleWide = 0.12 } },
            new Region { name = "Japan", dash = 8, gap = 12, wide = 0.15, besideDash = 3, besideGap = 3, besideWide = 0.45, edge = 0.2, stripe = 0.45, every = 2.07, arms = 45,
                street = new Region { name = "Japan", dash = 5, gap = 5, wide = 0.15, besideDash = 2, besideGap = 2, besideWide = 0.3, edge = 0.15, stripe = 0.45, every = 2.07, arms = 45, besideFar = 30, middleDash = 5, middleGap = 5, middleWide = 0.15 } },
            new Region { name = "China", dash = 6, gap = 9, wide = 0.15, besideDash = 3, besideGap = 3, besideWide = 0.45, edge = 0.2, yellow = true, stripe = 0.45, every = 2.05, arms = 45,
                street = new Region { name = "China", dash = 2, gap = 4, wide = 0.15, besideDash = 2, besideGap = 2, besideWide = 0.3, edge = 0.15, yellow = true, stripe = 0.45, every = 2.05, arms = 45, besideFar = 30, middleDash = 4, middleGap = 6, middleWide = 0.15 } }
        };
    }

    /// <summary>
    /// Works out the paint of roads from nothing but their lanes. For each side of each lane it looks at what lies beside it: nothing, so the road ends there and the line is solid; another lane,
    /// so the line is dashed; a lane that joins or leaves, so the dashes are short and wide; a narrow gap to a lane that parts or meets, so it is filled with stripes; or the inside of another
    /// lane, so there is no line. Knows nothing of the game.
    /// Each piece of a lane is painted by itself, and looks no further than about 350 m along the road. So a road that is painted again alone comes out as it was, and joins what lies around it.
    /// </summary>
    internal static class Painter
    {
        /// <summary>Metres from one place to the next at which it looks what lies beside a lane. In between it finds the spot where that changes to 2 cm.</summary>
        private const double kStep = 2, kFine = 0.02;
        /// <summary>A gap wider than kPaved is no longer asphalt: the game's highways have 2 m beside their lanes. Roads that lie more than kLevel apart in height have nothing to do with each other.
        /// Lanes that touch may miss each other by kTouch, and end kReach apart. Borders closer than kSame are the same one.</summary>
        private const double kPaved = 4, kLevel = 2.5, kTouch = 0.45, kReach = 0.5, kSame = 0.01;
        /// <summary>So far from where a lane joins or leaves, the line beside it says so. Longer than the lanes beside a highway are.</summary>
        private const double kBeside = 300;
        /// <summary>What is shorter than this between two others is taken as what lies before it: lanes never meet to the centimetre.</summary>
        private const double kShort = 2.5;

        /// <summary>What lies beside a lane. Where several do, the last of these counts. Covered: the line lies in another lane, which has a line of its own near by.
        /// Mouth: the same, but at least half of that other lane lies beside this one, as where a lane begins, ends or leaves.</summary>
        private enum What { Edge, Gap, Against, Lane, Covered, Mouth, Crossing }
        /// <summary>gap: metres to the lane beside. over: how far that lane reaches past the border of this one. at: where on it, and how high it is there.</summary>
        private struct Side { public What what; public Way other; public double gap, over, at, high; }
        /// <summary>Between these two places it is the same all along.</summary>
        private struct Run { public double from, until; public What what; }
        /// <summary>Where dashes are counted from, in metres before the beginning of a piece, and how long the stretch is that must hold a whole number of them. 0: any number.
        /// loose: it ends or begins with the road, and only holds a whole number where that needs little stretching.</summary>
        private struct Count
        {
            public double since, whole; public bool loose;
            /// <summary>How long a dash and a gap are together, and where the nearest place between two of these lies.</summary>
            public double Step(double all) { if (whole <= 0) return all; double r = whole / Math.Max(1, Math.Round(whole / all)); return loose && Math.Abs(r / all - 1) > 0.15 ? all : r; }
            public double Between(double s, double all) { double step = Step(all); return Math.Round((s + since) / step) * step - since; }
        }
        private struct Near { public Way way; public int from, until; }

        /// <summary>One piece of a lane, with places at even distances.</summary>
        private sealed class Way
        {
            public LanePiece lane; public int index; public double half, length, bends; public P[] at; public V[] along; public Near[][] near;
            /// <summary>All that go on from here or lead here, and the one of them that does so straight on, if that is mutual.</summary>
            public List<Way> to = new List<Way>(), from = new List<Way>(); public Way next, before; public bool opens;
            public Run[][] sides = new Run[2][];
            /// <summary>Metres along the line at the outer side to the next place where a lane joins or leaves, from the beginning and from the end of this piece on.</summary>
            public double first = 1e9, last = 1e9;
            public Count count;
            public int Steps => at.Length - 1;
        }

        /// <summary>
        /// left: traffic drives on the left. Then the yellow edge is the right one, because it is the one beside the traffic that comes the other way.
        /// </summary>
        public static List<Stroke> Paint(IEnumerable<LanePiece> lanes, Region region, bool left)
        {
            var all = lanes as IList<LanePiece> ?? lanes.ToList(); var ways = Ways(all); var nears = StreetPaint.Nears(all, region, left); int outer = left ? 0 : 1; Surround(ways);
            foreach (var w in ways) for (int side = 0; side < 2; side++) w.sides[side] = Runs(w, side);
            Parts(ways, outer); foreach (var w in ways) w.count = Counted(w); var r = new List<Stroke>(); foreach (var w in ways) for (int side = 0; side < 2; side++) Lines(w, side, region, left, nears, r); return r;
        }

        // ---- lanes as ways ----

        private static V Unit(V v) { double l = v.Length; return l < 1e-9 ? new V(0, 0) : v * (1 / l); }
        private static V Right(V along) => new V(along.z, -along.x);
        private static P Between(P a, P b, double t) => new P(a.Flat + (b.Flat - a.Flat) * t, a.y + (b.y - a.y) * t);

        /// <summary>Everything that gets lines. What crosses at a junction of streets does not, and ways that turn back neither.</summary>
        private static List<Way> Ways(IList<LanePiece> all)
        {
            Instachange.Lanes.Link(all); var crossing = Crossings(all); var ways = new Way[all.Count];
            for (int i = 0; i < all.Count; i++) { var l = all[i]; if (l.at.Length > 1 && !(l.node && (crossing.Contains(l.road) || Turns(l) < kBack))) ways[i] = Even(l, i); }
            foreach (var w in ways) if (w != null) foreach (int j in w.lane.to) if (j != w.index && ways[j] != null) { w.to.Add(ways[j]); ways[j].from.Add(w); }
            for (int i = 0; i < all.Count; i++) if (ways[i] == null) foreach (int j in all[i].to) if (ways[j] != null) ways[j].opens = true;
            var r = ways.Where(w => w != null).ToList(); foreach (var w in r) { var n = Straightest(w.to); if (n != null && Straightest(n.from) == w) { w.next = n; n.before = w; } } return r;
        }

        private static Way Straightest(List<Way> l) { Way r = null; foreach (var w in l) if (r == null || Before(w, r)) r = w; return r; }
        /// <summary>Which of two goes straighter. Of two that are the same, always the same one, whatever else is there.</summary>
        private static bool Before(Way a, Way b)
        {
            if (Math.Abs(a.bends - b.bends) > 0.02) return a.bends < b.bends; P p = a.at[a.at.Length / 2], q = b.at[b.at.Length / 2]; if (Math.Abs(p.x - q.x) > 0.001) return p.x < q.x; if (Math.Abs(p.z - q.z) > 0.001) return p.z < q.z; return a.lane.road != b.lane.road ? a.lane.road < b.lane.road : a.index < b.index;
        }

        /// <summary>How far the direction at the end has turned from that at the beginning: 1 for not at all, -1 for back.</summary>
        private static double Turns(LanePiece l) => Unit(l.at[1].Flat - l.at[0].Flat).Dot(Unit(l.at[l.at.Length - 1].Flat - l.at[l.at.Length - 2].Flat));
        private const double kBack = -0.87, kCross = 0.9;

        /// <summary>
        /// The junctions where ways cross: nothing is painted inside them here. All others are places where a road goes on, or where lanes only part or meet, and lines run on through them.
        /// </summary>
        internal static HashSet<int> Crossings(IList<LanePiece> all)
        {
            var r = new HashSet<int>(); foreach (var g in all.Where(l => l.node && l.at.Length > 1).GroupBy(l => l.road))
            {
                var l = g.Where(x => Turns(x) > kBack).ToList(); bool crossing = false; for (int i = 0; i < l.Count && !crossing; i++) for (int j = 0; j < i && !crossing; j++) crossing = Cross(l[i].at, l[j].at); if (crossing) r.Add(g.Key);
            }
            return r;
        }

        private static bool Cross(P[] a, P[] b)
        {
            for (int i = 0, n = Math.Min(8, a.Length - 1); i < n; i++) for (int j = 0, m = Math.Min(8, b.Length - 1); j < m; j++)
            {
                V p = a[i * (a.Length - 1) / n].Flat, u = a[(i + 1) * (a.Length - 1) / n].Flat - p, q = b[j * (b.Length - 1) / m].Flat, v = b[(j + 1) * (b.Length - 1) / m].Flat - q; double d = u.Cross(v); if (Math.Abs(d) < 1e-9 || Unit(u).Dot(Unit(v)) > kCross) continue;
                double s = (q - p).Cross(v) / d, t = (q - p).Cross(u) / d; if (s > 0 && s < 1 && t > 0 && t < 1 && s * n + i > 0.02 * n && t * m + j > 0.02 * m && s + i < n - 0.02 * n && t + j < m - 0.02 * m) return true;
            }
            return false;
        }

        private static Way Even(LanePiece l, int index)
        {
            var a = l.at; var far = new double[a.Length]; for (int i = 1; i < a.Length; i++) far[i] = far[i - 1] + (a[i].Flat - a[i - 1].Flat).Length; double length = far[a.Length - 1]; if (length < 0.1) return null;
            int n = Math.Max(1, (int)Math.Ceiling(length / kStep)), k = 0; var w = new Way { lane = l, index = index, half = l.width / 2, length = length, at = new P[n + 1], along = new V[n + 1] };
            for (int i = 0; i <= n; i++) { double s = length * i / n; while (k < a.Length - 2 && far[k + 1] < s) k++; double d = far[k + 1] - far[k]; w.at[i] = Between(a[k], a[k + 1], d < 1e-9 ? 0 : (s - far[k]) / d); }
            for (int i = 1; i < n; i++) w.along[i] = Unit(w.at[i + 1].Flat - w.at[i - 1].Flat);
            // At its ends a bend goes on as it was.
            V b = Unit(w.at[1].Flat - w.at[0].Flat), e = Unit(w.at[n].Flat - w.at[n - 1].Flat); w.along[0] = n < 2 ? b : Unit(b * 2 - w.along[1]); w.along[n] = n < 2 ? e : Unit(e * 2 - w.along[n - 1]);
            V over = w.at[n].Flat - w.at[0].Flat; w.bends = Math.Abs(over.Dot(Right(w.along[0]))) + Math.Abs(over.Dot(Right(w.along[n]))); return w;
        }

        /// <summary>A place on a lane, so far from its beginning and to the right of its middle. Past its ends it is that of the lane that goes on there.</summary>
        private static P At(Way w, double s, double aside)
        {
            On(ref w, ref s); int n = w.Steps; double x = Math.Max(0, Math.Min(n, s / w.length * n)); int i = Math.Min(n - 1, (int)x); double t = x - i; var p = Between(w.at[i], w.at[i + 1], t); return new P(p.Flat + Right(Unit(w.along[i] * (1 - t) + w.along[i + 1] * t)) * aside, p.y);
        }
        private static void On(ref Way w, ref double s) { while (s > w.length && w.next != null) { s -= w.length; w = w.next; } while (s < 0 && w.before != null) { w = w.before; s += w.length; } }

        // ---- what lies beside a lane ----

        private const double kCell = 24; private const int kBlock = 8;

        /// <summary>For every 16 m of each lane, the stretches of others that could be beside it.</summary>
        private static void Surround(List<Way> ways)
        {
            var cells = new Dictionary<long, List<KeyValuePair<Way, int>>>(); Func<long, long, long> key = (x, z) => x * 4000037L + z;
            Action<Way, int, double, Action<long>> each = (w, b, more, f) =>
            {
                double x0 = 1e18, x1 = -1e18, z0 = 1e18, z1 = -1e18; for (int i = b * kBlock; i <= Math.Min(w.Steps, (b + 1) * kBlock); i++) { var p = w.at[i]; x0 = Math.Min(x0, p.x); x1 = Math.Max(x1, p.x); z0 = Math.Min(z0, p.z); z1 = Math.Max(z1, p.z); }
                for (long x = (long)Math.Floor((x0 - more) / kCell); x <= (long)Math.Floor((x1 + more) / kCell); x++) for (long z = (long)Math.Floor((z0 - more) / kCell); z <= (long)Math.Floor((z1 + more) / kCell); z++) f(key(x, z));
            };
            foreach (var w in ways) for (int b = 0; b * kBlock < w.Steps; b++) each(w, b, 0, k => { if (!cells.TryGetValue(k, out var l)) cells[k] = l = new List<KeyValuePair<Way, int>>(); l.Add(new KeyValuePair<Way, int>(w, b)); });
            var seen = new List<KeyValuePair<Way, int>>(); foreach (var w in ways)
            {
                w.near = new Near[(w.Steps + kBlock - 1) / kBlock][]; for (int b = 0; b < w.near.Length; b++)
                {
                    seen.Clear(); each(w, b, kPaved + w.half + kMost, k => { if (cells.TryGetValue(k, out var l)) foreach (var o in l) if (o.Key != w && Close(w, b, o.Key, o.Value)) seen.Add(o); });
                    seen.Sort((p, q) => p.Key.index != q.Key.index ? p.Key.index - q.Key.index : p.Value - q.Value); var r = new List<Near>();
                    foreach (var o in seen) { int from = o.Value * kBlock, until = Math.Min(o.Key.Steps, from + kBlock); if (r.Count > 0 && r[r.Count - 1].way == o.Key && r[r.Count - 1].until >= from) { var last = r[r.Count - 1]; last.until = Math.Max(last.until, until); r[r.Count - 1] = last; } else r.Add(new Near { way = o.Key, from = from, until = until }); }
                    w.near[b] = r.ToArray();
                }
            }
        }
        /// <summary>No lane is wider than twice this.</summary>
        private const double kMost = 3;

        private static bool Close(Way a, int i, Way b, int j)
        {
            int k = Math.Min(a.Steps, i * kBlock + kBlock / 2), l = Math.Min(b.Steps, j * kBlock + kBlock / 2); P p = a.at[k], q = b.at[l]; double reach = kBlock * kStep + kPaved + a.half + b.half; V d = p.Flat - q.Flat; return d.Dot(d) < reach * reach && Math.Abs(p.y - q.y) < kLevel + 2 * kBlock * kStep * 0.15;
        }

        private static Side Beside(Way w, int side, double s)
        {
            int n = w.Steps; double x = Math.Max(0, Math.Min(n, s / w.length * n)); int i = Math.Min(n - 1, (int)x); double t = x - i; P p = Between(w.at[i], w.at[i + 1], t); V along = Unit(w.along[i] * (1 - t) + w.along[i + 1] * t), outward = Right(along) * (side == 0 ? -1 : 1); double bx = p.x + outward.x * w.half, bz = p.z + outward.z * w.half; var best = new Side { what = What.Edge, gap = 1e9 };
            var near = w.near[i / kBlock]; for (int c = 0; c < near.Length; c++)
            {
                // The place of the other lane that is nearest to the border of this one.
                var o = near[c].way; int seg = -1; double least = (kPaved + o.half + 1) * (kPaved + o.half + 1), part = 0;
                for (int k = near[c].from; k < near[c].until; k++)
                {
                    P a = o.at[k], b = o.at[k + 1]; double ux = b.x - a.x, uz = b.z - a.z, vx = bx - a.x, vz = bz - a.z, u = (ux * vx + uz * vz) / (ux * ux + uz * uz); u = u < 0 ? 0 : u > 1 ? 1 : u; vx -= u * ux; vz -= u * uz; double d = vx * vx + vz * vz; if (d < least) { least = d; seg = k; part = u; }
                }
                if (seg < 0) continue; P f = Between(o.at[seg], o.at[seg + 1], part); if (Math.Abs(f.y - p.y) > kLevel) continue; V go = Unit(o.along[seg] * (1 - part) + o.along[seg + 1] * part), off = new V(f.x - bx, f.z - bz); double past = Math.Abs(off.Dot(go)); if (past > kReach) continue; if (part > 0 && part < 1 || seg > 0 && part <= 0 || seg < o.Steps - 1 && part >= 1) past = 0; // else it has ended before here
                double across = off.Dot(outward), way = along.Dot(go), gap = across - o.half, over = across + o.half; if (over < -kSame || gap < -kTouch && past > kFine) continue; What what;
                if (way > 0.8) { if (gap > kTouch) { if (gap >= kPaved || Math.Abs(f.y - p.y) > 1) continue; what = What.Gap; } else if (gap >= -kTouch) what = What.Lane; else if (over > kSame) what = over > o.half ? What.Mouth : What.Covered; else if (Before(o, w)) what = What.Covered; else continue; }
                else if (off.Length < o.half - 0.1) what = What.Crossing; else if (way < -0.8 && Math.Abs(gap) < kTouch) what = What.Against; else continue;
                if (what > best.what || what == best.what && (what == What.Mouth ? over > best.over : gap < best.gap)) best = new Side { what = what, other = o, gap = gap, over = over, at = (seg + part) / o.Steps * o.length, high = f.y };
            }
            return best;
        }

        private static Run[] Runs(Way w, int side)
        {
            int n = w.Steps; var r = new List<Run>(); double from = 0, was = 0; What now = Beside(w, side, 0).what;
            Action<double, What> turn = (s, what) => { r.Add(new Run { from = from, until = s, what = now }); from = s; now = what; };
            for (int i = 1; i <= n; i++) { double s = w.length * i / n; What what = Beside(w, side, s).what; if (what != now) Change(w, side, was, now, s, what, turn); was = s; }
            r.Add(new Run { from = from, until = w.length, what = now });
            // Two that lie side by side are one once what was between them is gone. Only a hair is left out at the ends of the piece, because what looks short may go on in the next one, and where a line would run into a lane.
            for (int i = 0; i < r.Count && r.Count > 1; i++) if (r[i].until - r[i].from < (i > 0 && i < r.Count - 1 && r[i].what < What.Covered ? kShort : 0.3)) { int to = i > 0 ? i - 1 : 1; r[to] = new Run { from = Math.Min(r[to].from, r[i].from), until = Math.Max(r[to].until, r[i].until), what = r[to].what }; r.RemoveAt(i); i = -1; }
            for (int i = r.Count - 1; i > 0; i--) if (r[i].what == r[i - 1].what) { r[i - 1] = new Run { from = r[i - 1].from, until = r[i].until, what = r[i].what }; r.RemoveAt(i); } return r.ToArray();
        }

        private static void Change(Way w, int side, double a, What x, double b, What y, Action<double, What> turn)
        {
            if (x == y) return; double mid = (a + b) / 2; if (b - a < kFine) { turn(mid, y); return; } What z = Beside(w, side, mid).what; Change(w, side, a, x, mid, z, turn); Change(w, side, mid, z, b, y, turn);
        }

        // ---- where lanes join and leave ----

        /// <summary>After this the lane that lay beside has left, or has come over into this one, or ended.</summary>
        private static bool Parted(What w) => w == What.Edge || w == What.Gap || w == What.Mouth;

        /// <summary>The same against the traffic. A lane that just begins beside another one is nothing special: only one that comes in from elsewhere.</summary>
        private static bool Joined(What w) => w == What.Gap;

        /// <summary>For each line between two lanes: how far it is along it to where one of the two joins or leaves the other.</summary>
        private static void Parts(List<Way> ways, int outer)
        {
            var open = new Queue<Way>(); Action<Way, double, bool> set = (w, d, last) => { if (d >= kBeside || d >= (last ? w.last : w.first) - 0.001) return; if (last) w.last = d; else w.first = d; open.Enqueue(w); };
            foreach (var w in ways)
            {
                var r = w.sides[outer]; if (r[0].what == What.Lane) { if (r.Length > 1 && Parted(r[1].what)) set(w, r[0].until, false); if (w.from.Any(o => Joined(o.sides[outer].Last().what))) set(w, 0, false); }
                var e = r[r.Length - 1]; if (e.what == What.Lane) { if (r.Length > 1 && Joined(r[r.Length - 2].what)) set(w, w.length - e.from, true); if (w.to.Any(o => Parted(o.sides[outer][0].what))) set(w, 0, true); }
            }
            while (open.Count > 0)
            {
                var w = open.Dequeue(); var r = w.sides[outer]; if (r.Length == 1) { set(w, w.first + w.length, true); set(w, w.last + w.length, false); }
                if (r[0].what == What.Lane) foreach (var o in w.from) if (o.sides[outer].Last().what == What.Lane) set(o, w.first, true); if (r[r.Length - 1].what == What.Lane) foreach (var o in w.to) if (o.sides[outer][0].what == What.Lane) set(o, w.last, false);
            }
        }

        // ---- where dashes lie ----

        /// <summary>From one piece to the next the dashes are counted on. So that this needs no beginning of the whole road, some pieces begin a new count, and between two of those lies a whole
        /// number of dashes: they are stretched by a few percent. A piece does so when it is longer than kLong, or the longest within kAround along the lane, or the first of those by the number of its road.
        /// None of this looks further than the sum of these three.</summary>
        private const double kAround = 30, kLong = 60, kFar = 260;

        private static bool First(Way a, Way b)
        {
            Func<Way, double> size = w => Math.Round(Math.Log(w.length) * 2); double x = size(a), y = size(b); if (x != y) return x > y; Func<int, uint> mix = i => { uint h = (uint)i * 2654435761u; return h ^ h >> 15; }; return a.lane.road != b.lane.road ? mix(a.lane.road) != mix(b.lane.road) ? mix(a.lane.road) > mix(b.lane.road) : a.lane.road > b.lane.road : Before(a, b);
        }
        private static bool Heads(Way w)
        {
            if (w.length > kLong) return true; double far = 0; for (var o = w.next; o != null && o != w && far < kAround; far += o.length, o = o.next) if (First(o, w)) return false; far = 0; for (var o = w.before; o != null && o != w && far < kAround; far += o.length, o = o.before) if (First(o, w)) return false; return true;
        }

        private static Count Counted(Way w)
        {
            var head = w; double back = 0; while (!Heads(head) && head.before != null && head.before != w && back < kFar) { head = head.before; back += head.length; }
            double on = 0; var o = head; do { on += o.length; o = o.next; } while (o != null && o != head && on - head.length < kFar && !Heads(o)); bool far = on - head.length >= kFar;
            if (Heads(head)) return new Count { since = back, whole = far ? 0 : on, loose = o == null };
            // Before the first of them the dashes are counted backwards from that.
            return head.before == null && back < kFar && !far && o != null ? new Count { since = back - on, whole = on, loose = true } : new Count { since = back };
        }

        // ---- the paint ----

        private static void Lines(Way w, int side, Region region, bool left, Dictionary<LanePiece, StreetPaint.Near> nears, List<Stroke> to)
        {
            region = region.For(w.lane); var runs = w.sides[side]; double far = region.besideFar; int sign = side == 0 ? -1 : 1, outer = left ? 0 : 1; bool inner = side != outer;
            for (int i = 0; i < runs.Length; i++)
            {
                var r = runs[i]; switch (r.what)
                {
                    case What.Edge: case What.Gap:
                        // White where lanes part, also on the side that is yellow else.
                        Line(w, s => sign * (w.half - region.edge / 2), r.from, r.until, region.edge, region.yellow && inner && r.what == What.Edge, Rule.Edge, to); if (r.what == What.Gap && !inner) Stripes(w, side, r, region, to); break;
                    case What.Against: if (inner) Between(w, side, r, region, to); break;
                    case What.Mouth: if (!Leads(w, side, r)) break; if (inner) { while (r.until > r.from && Its(w, side, r.until - kFine)) r.until -= 0.1; while (r.until > r.from && Its(w, side, r.from + kFine)) r.from += 0.1; } Dashes(w, side, r.from, r.until, Special(w, side, r, inner, far), region, to, inner ? Along(w, side, r) : w.count); break;
                    case What.Lane:
                        if (inner) break; double end = r.until; if (nears.TryGetValue(w.lane, out var near) && near.from < r.until) { end = Math.Max(r.from, near.from); foreach (var m in near.Marks(end, r.until)) Line(w, Middle(w, side, r), m[0], m[1], region.wide, false, Rule.Lane, to); }
                        // Near the place where one of the two joins or leaves the other, the dashes are short and wide.
                        double all = region.dash + region.gap; Ends(w, side, i, out double before, out double after);
                        double a = before >= far ? r.from : Math.Max(r.from, Math.Min(r.until, w.count.Between(r.from + far - before, all))), b = after >= far ? r.until : Math.Max(r.from, Math.Min(r.until, w.count.Between(r.until - far + after, all))); if (a >= b) a = b = r.until;
                        Dashes(w, side, r.from, Math.Min(a, end), true, region, to, w.count, r); Dashes(w, side, a, Math.Min(b, end), false, region, to, w.count, r); Dashes(w, side, b, end, true, region, to, w.count, r); break;
                }
            }
        }

        /// <summary>The line between both directions. As two lines, each direction paints its own. A single one is painted by one of the two, along the border they share.</summary>
        private static void Between(Way w, int side, Run r, Region region, List<Stroke> to)
        {
            int sign = side == 0 ? -1 : 1; var o = Beside(w, side, (r.from + r.until) / 2).other; bool one = o != null && Alone(w, 1 - side) && Alone(o, 1 - side);
            if (one ? region.middleTwo : region.middleTwoWide) { Line(w, s => sign * (w.half - region.middleWide), r.from, r.until, region.middleWide, region.yellow, Rule.Middle, to); return; }
            if (o != null && (w.along[0].x + 1e-6 * w.along[0].z < 0)) return; Func<double, double> border = s => sign * w.half;
            // Shortly before and after a junction where ways cross it looks different.
            const double kNear = 30; double a = Opens(w) || o != null && Closes(o) ? Math.Min(r.until, Math.Max(r.from, kNear)) : r.from, b = Closes(w) || o != null && Opens(o) ? Math.Max(a, Math.Min(r.until, w.length - kNear)) : r.until;
            Action<double, double, double, double> part = (from, until, dash, gap) =>
            {
                if (gap == 0) { Line(w, border, from, until, region.middleWide, region.yellow, Rule.Middle, to); return; } double step = w.count.Step(dash + gap), on = dash * step / (dash + gap);
                for (double k = Math.Floor((from + w.count.since) / step); k * step - w.count.since < until; k++) { double mid = (k + 0.5) * step - w.count.since; Line(w, border, Math.Max(from, mid - on / 2), Math.Min(until, mid + on / 2), region.middleWide, region.yellow, Rule.Middle, to); }
            };
            part(r.from, a, region.middleNearDash, region.middleNearGap); part(a, b, region.middleDash, region.middleGap); part(b, r.until, region.middleNearDash, region.middleNearGap);
        }
        private static bool Alone(Way w, int side) => w.sides[side].All(x => x.what != What.Lane);
        /// <summary>It leads into a junction where ways cross, or comes out of one: nothing is painted in there.</summary>
        private static bool Closes(Way w) => w.to.Count == 0 && w.lane.to.Length > 0;
        private static bool Opens(Way w) => w.opens;

        /// <summary>The line lies halfway between the two lanes, where these do not quite touch.</summary>
        private static Func<double, double> Middle(Way w, int side, Run r) => s => { var b = Beside(w, side, Math.Max(Math.Min(r.from + kFine, r.until), Math.Min(Math.Max(r.until - kFine, r.from), s))); return (side == 0 ? -1 : 1) * (w.half + (b.what == What.Lane ? Math.Max(0, b.gap) / 2 : 0)); };

        /// <summary>Of two lanes that lie partly over each other, the one that goes on: it keeps its lane on the other side, or runs much straighter. The line between them is painted along that one.</summary>
        private static bool Leads(Way w, int side, Run r)
        {
            double s = (r.from + r.until) / 2; var b = Beside(w, side, s); if (b.what != What.Mouth) return false; var o = b.other; bool mine = Beside(w, 1 - side, s).what == What.Lane, its = Beside(o, side, b.at).what == What.Lane; return mine != its ? mine : w.bends < o.bends / 2;
        }

        /// <summary>For the line beside a lane: how far before and after this stretch of it a lane joins or leaves.</summary>
        private static void Ends(Way w, int side, int i, out double before, out double after)
        {
            var runs = w.sides[side]; before = i > 0 ? Joined(runs[i - 1].what) ? 0 : 1e9 : w.first; after = i < runs.Length - 1 ? Parted(runs[i + 1].what) ? 0 : 1e9 : w.last;
        }

        /// <summary>Where a lane begins beside this one, the first dashes are as those that follow. Everywhere else in a mouth they are the short, wide ones.</summary>
        private static bool Special(Way w, int side, Run r, bool inner, double far)
        {
            var x = Beside(w, side, Math.Min(r.from + kFine, r.until)); var y = Beside(w, side, Math.Max(r.until - kFine, r.from)); if (y.over <= x.over) return true;
            var o = inner ? y.other : w; double s = (inner ? y.at : r.until) + 0.5; if (o == null) return true; On(ref o, ref s); int outer = inner ? 1 - side : side, i = Array.FindIndex(o.sides[outer], q => s <= q.until); if (i < 0 || o.sides[outer][i].what != What.Lane) return true;
            Ends(o, outer, i, out double before, out double after); return s - o.sides[outer][i].from + before < far || o.sides[outer][i].until - s + after < far;
        }

        /// <summary>The lane on the inner side is already whole here, and paints the line.</summary>
        private static bool Its(Way w, int side, double s) { var b = Beside(w, side, s); return b.other != null && Beside(b.other, 1 - side, b.at).what == What.Lane; }

        /// <summary>Where a lane begins or ends on the inner side, the dashes are counted as along that one: it paints the line from where it is whole.</summary>
        private static Count Along(Way w, int side, Run r)
        {
            double a = Math.Min(r.from + kFine, r.until), b = Math.Max(r.until - kFine, r.from); var x = Beside(w, side, a); var y = Beside(w, side, b); if (x.other == null || y.other != x.other) return w.count; bool opens = y.over > x.over; var c = x.other.count; c.since += opens ? y.at - b : x.at - a; return c;
        }

        /// <summary>A dash lies in the middle of its part of the road, so that where one count ends and the next begins there is half a gap on both sides.</summary>
        private static void Dashes(Way w, int side, double from, double until, bool beside, Region region, List<Stroke> to, Count count, Run? run = null)
        {
            if (until - from < 0.05) return; double on = beside ? region.besideDash : region.dash, all = on + (beside ? region.besideGap : region.gap), step = count.Step(all); on *= step / all; double wide = beside ? region.besideWide : region.wide; var aside = run == null ? s => (side == 0 ? -1 : 1) * w.half : Middle(w, side, run.Value);
            for (double k = Math.Floor((from + count.since) / step); k * step - count.since < until; k++)
            {
                double mid = (k + 0.5) * step - count.since, a = Math.Max(from, mid - on / 2), b = Math.Min(until, mid + on / 2); bool cut = a == 0 && w.before != null || b == w.length && w.next != null; if (b - a > (cut ? 0.05 : 0.3)) Line(w, aside, a, b, wide, false, beside ? Rule.Beside : Rule.Lane, to);
            }
        }

        private static void Line(Way w, Func<double, double> aside, double from, double until, double wide, bool yellow, Rule rule, List<Stroke> to)
        {
            if (until - from < 0.1) return; /* no one sees less, and pieces of a road can overlap by a few centimetres */ int n = Math.Max(1, (int)Math.Ceiling((until - from) / 2)); var at = new P[n + 1]; for (int i = 0; i <= n; i++) { double s = from + (until - from) * i / n; at[i] = At(w, s, aside(s)); } to.Add(new Stroke { at = at, wide = wide, yellow = yellow, rule = rule, road = w.lane.road });
        }

        /// <summary>Where the gap beside a lane begins and ends, also in the pieces before and after, in metres from the beginning of this one.</summary>
        private static void Whole(Way w, int side, Run r, out double from, out double until)
        {
            from = r.from; until = r.until; double at = 0; if (from == 0) for (var o = w.before; o != null && o != w && at < kBeside && o.sides[side].Last().what == What.Gap; o = o.before) { at += o.length; from = o.sides[side].Last().from - at; if (o.sides[side].Length > 1) break; }
            at = 0; if (until == w.length) for (Way was = w, o = w.next; o != null && o != w && at < kBeside && o.sides[side][0].what == What.Gap; was = o, o = o.next) { at += was.length; until = at + o.sides[side][0].until; if (o.sides[side].Length > 1) break; }
        }

        /// <summary>Fills the gap beside a lane. Each stripe is a V whose tip points to where the traffic comes from. An arm belongs whole to the piece where its tip lies.</summary>
        private static void Stripes(Way w, int side, Run run, Region region, List<Stroke> to)
        {
            Whole(w, side, run, out double from, out double until); double back = 1 / Math.Tan(region.arms * Math.PI / 180); int sign = side == 0 ? -1 : 1; double high = 0;
            Func<double, double> gap = s => { var o = w; s = Math.Max(from + kFine, Math.Min(until - kFine, s)); On(ref o, ref s); var b = Beside(o, side, s); high = b.high; return b.what == What.Gap ? b.gap : 0; };
            // The tips lie at even distances from where the lanes touch, so they stay when the wide end changes. Lanes that touch nowhere just lie side by side.
            double first = gap(from), last = gap(until); if (Math.Min(first, last) > 2 * kTouch) return; bool opens = last >= first; double every = region.every, reach = kPaved / 2 * back;
            for (double k = opens ? Math.Floor((run.from - from) / every) : Math.Floor((until - reach - run.until) / every); ; k++)
            {
                double tip = opens ? from + k * every : until - reach - k * every; if (opens ? tip >= run.until : tip < run.from) break; if (tip < run.from || tip >= run.until) continue;
                // From the middle outwards to the lane. One that has no room on both sides is left out.
                double b = gap(tip) / 2; for (int i = 0; i < 12; i++) b = gap(tip + b * back) / 2; if (b < Math.Max(0.3, region.stripe) || tip + b * back > until || gap(tip) <= 0 || gap(tip + b * back) <= 0) continue;
                foreach (int arm in new[] { -1, 1 }) { Func<double, P> place = u => { double s = tip + u * back, g = gap(s), t = 0.5 + arm * u / g; var o = w; On(ref o, ref s); var p = At(o, s, sign * (o.half + g * t)); return new P(p.Flat, p.y + (high - p.y) * t); }; to.Add(new Stroke { at = new[] { place(0), place(b) }, wide = region.stripe, rule = Rule.Stripe, road = w.lane.road }); }
            }
        }

        // ---- lanes of a plan ----

        /// <summary>One road of a plan. cut: how much of its two ends belongs to the junctions there.</summary>
        private sealed class Laid
        {
            public Curved c; public RoadType k; public double wide, length; public double[] aside, cut = new double[2]; public bool[] back; public int from, to, index; public LanePiece[] lanes; public P[] line; private double[] m_Far;
            public Laid Measure() { line = Enumerable.Range(0, 65).Select(i => c.At(i / 64.0)).ToArray(); m_Far = new double[65]; for (int i = 1; i < 65; i++) m_Far[i] = m_Far[i - 1] + (line[i].Flat - line[i - 1].Flat).Length; length = m_Far[64]; return this; }
            public double Part(double s) { int i = 1; while (i < 64 && m_Far[i] < s) i++; return (i - 1 + Math.Max(0, Math.Min(1, (s - m_Far[i - 1]) / Math.Max(1e-9, m_Far[i] - m_Far[i - 1])))) / 64; }
            /// <summary>Away from one of its ends: a place so far from there and to the right of that direction, and the direction itself.</summary>
            public V Out(int end, double s, double right, out V go) { double t = Part(end == 0 ? s : length - s); go = c.Along(t) * (end == 0 ? 1 : -1); return c.At(t).Flat + Painter.Right(go) * right; }
            public double Off(V p) { double r = 1e18; for (int i = 1; i < 65; i++) { V a = line[i - 1].Flat, u = line[i].Flat - a; double t = Math.Max(0, Math.Min(1, (p - a).Dot(u) / Math.Max(1e-9, u.Dot(u)))); r = Math.Min(r, (a + u * t - p).Length); } return r; }
        }
        private sealed class End { public Laid road; public int end, lane; public LanePiece piece; public V at, go; }

        /// <summary>
        /// The lanes of an interchange that is not built yet, with the ways through its junctions. Those of a road that stands are read in the game.
        /// As in the game a junction reaches so far that its roads no longer lie over each other, and a ramp leaves the highway inside one.
        /// </summary>
        public static List<LanePiece> Lanes(Drawn plan, Func<string, RoadType> type, bool left)
        {
            var roads = new List<Laid>();
            for (int i = 0; i < plan.roads.Count; i++)
            {
                var x = plan.roads[i]; var k = type(x.prefab); if (k == null || !k.road) continue; var l = new Laid { c = new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]), k = k, wide = k.highway ? 4 : 3, from = x.from, to = x.to, index = i }.Measure(); var lanes = new List<KeyValuePair<double, bool>>();
                if (k.oneway) for (int j = 0; j < k.lanes; j++) lanes.Add(new KeyValuePair<double, bool>((j - (k.lanes - 1) / 2.0) * l.wide, false)); else foreach (int way in new[] { 1, -1 }) { int all = x.Lanes(k, way < 0); for (int j = 0; j < all; j++) lanes.Add(new KeyValuePair<double, bool>(way * (left ? -1 : 1) * (k.Beside(way < 0 != x.against) + (j - (all - 1) / 2.0) * l.wide), way < 0)); }
                l.aside = lanes.Select(j => j.Key).ToArray(); l.back = lanes.Select(j => j.Value).ToArray(); roads.Add(l);
            }
            var nodes = roads.SelectMany(l => new[] { new { n = l.from, l, end = 0 }, new { n = l.to, l, end = 1 } }).GroupBy(e => e.n).OrderBy(g => g.Key).Select(g => new { g.Key, ends = g.Select(e => new KeyValuePair<Laid, int>(e.l, e.end)).ToList() }).ToList();
            foreach (var n in nodes) foreach (var e in n.ends) foreach (var o in n.ends) if (o.Key != e.Key) e.Key.cut[e.Value] = Math.Max(e.Key.cut[e.Value], Taken(e.Key, e.Value, o.Key, o.Value, n.ends.Count > 2)); foreach (var l in roads) { double all = l.cut[0] + l.cut[1], most = Math.Max(0, l.length - 2); if (all > most) for (int i = 0; i < 2; i++) l.cut[i] *= most / all; }
            var r = new List<LanePiece>(); foreach (var l in roads) { l.lanes = l.aside.Select((aside, i) => { double a = l.Part(l.cut[0]), b = l.Part(l.length - l.cut[1]); int n = Math.Max(2, (int)Math.Ceiling((l.length - l.cut[0] - l.cut[1]) / 2)); var at = Enumerable.Range(0, n + 1).Select(j => { double t = a + (b - a) * j / n; var p = l.c.At(t); return new P(p.Flat + Right(l.c.Along(t)) * aside, p.y); }); return new LanePiece { at = (l.back[i] ? at.Reverse() : at).ToArray(), width = l.wide, road = l.index, highway = l.k.highway, to = new int[0], stops = plan.lights.Contains(l.back[i] ? l.from : l.to) }; }).ToArray(); r.AddRange(l.lanes); }
            foreach (var n in nodes) Through(n.ends, plan.roads.Count + n.Key, left, r); return r;
        }

        /// <summary>How much of one end of a road the junction with another one takes.</summary>
        private static double Taken(Laid a, int i, Laid b, int j, bool junction)
        {
            a.Out(i, 0, 0, out V go); b.Out(j, 0, 0, out V its); Func<Laid, int, double[]> across = (l, e) => l.aside.Select(x => l.Out(e, 0, e == 0 ? x : -x, out _).Dot(Right(go))).ToArray(); var p = across(a, i); var q = across(b, j); double facing = go.Dot(its), r = facing > -0.87 ? 0 : 3 * Math.Sqrt(Math.Max(Math.Abs(p.Min() - q.Min()), Math.Abs(p.Max() - q.Max()))) * -facing;
            if (facing > -0.87) { while (r < a.length * 0.9 && (b.Off(a.Out(i, r, a.k.width / 2, out _)) < b.k.width / 2 || b.Off(a.Out(i, r, -a.k.width / 2, out _)) < b.k.width / 2)) r++; if (!a.k.highway || !b.k.highway) r += 2; } if (junction && !a.k.highway) r = Math.Max(r, 4); return r;
        }

        /// <summary>The ways through one junction, in the direction of the traffic. Where roads only go on, part or meet, each lane leads to the one nearest across; else as traffic turns at a crossing.</summary>
        private static void Through(List<KeyValuePair<Laid, int>> ends, int road, bool left, List<LanePiece> all)
        {
            var come = new List<End>(); var leave = new List<End>();
            foreach (var e in ends) for (int i = 0; i < e.Key.aside.Length; i++) { bool comes = e.Value == 1 != e.Key.back[i]; V at = e.Key.Out(e.Value, 0, e.Value == 0 ? e.Key.aside[i] : -e.Key.aside[i], out V go); (comes ? come : leave).Add(new End { road = e.Key, end = e.Value, lane = i, piece = e.Key.lanes[i], at = at, go = comes ? go * -1 : go }); }
            Func<End, End, bool> on = (s, t) => s.road != t.road && s.go.Dot(t.go) > 0.5; var pairs = new HashSet<KeyValuePair<End, End>>(); Action<End, End> join = (s, t) => { if (s != null && t != null) pairs.Add(new KeyValuePair<End, End>(s, t)); };
            // Where two are as near, the one that the ramp leads away from.
            Func<End, V, double> across = (e, r) => e.at.Dot(r) + 0.01 * (e.piece.at[leave.Contains(e) ? 0 : e.piece.at.Length - 1].Flat).Dot(r);
            if (!come.Any(s => leave.Any(t => s.road != t.road && !on(s, t))) || !come.Any(s => leave.Any(t => s.road != t.road && !on(s, t) && s.go.Dot(t.go) > -0.87)))
            {
                foreach (var way in come.GroupBy(s => leave.FirstOrDefault(t => on(s, t))).Where(w => w.Key != null))
                {
                    V r = Right(way.Key.go); var s = way.OrderBy(e => across(e, r)).ToList(); var t = leave.Where(e => s.Any(q => on(q, e))).OrderBy(e => across(e, r)).ToList(); if (s.Count == t.Count) { for (int i = 0; i < s.Count; i++) join(s[i], t[i]); continue; }
                    foreach (var e in t) join(s.OrderBy(q => Math.Abs(across(q, r) - across(e, r))).First(), e); foreach (var e in s) if (!pairs.Any(p => p.Key == e)) join(e, t.OrderBy(q => Math.Abs(across(q, r) - across(e, r))).First());
                }
            }
            else foreach (var a in come.GroupBy(s => s.road)) foreach (var b in leave.GroupBy(t => t.road)) if (a.Key != b.Key)
            {
                var s = a.OrderBy(x => x.at.Dot(Right(x.go))).ToList(); var t = b.OrderBy(x => x.at.Dot(Right(x.go))).ToList(); if (s[0].go.Dot(t[0].go) > 0.85) { for (int i = 0; i < Math.Min(s.Count, t.Count); i++) if (left) join(s[i], t[i]); else join(s[s.Count - 1 - i], t[t.Count - 1 - i]); } else if (Right(s[0].go).Dot(t[0].go) > 0) join(s[s.Count - 1], t[t.Count - 1]); else join(s[0], t[0]);
            }
            foreach (var p in pairs)
            {
                var a = p.Key.piece.at; var b = p.Value.piece.at; P from = a[a.Length - 1], to = b[0]; double far = (to.Flat - from.Flat).Length; if (far < 0.05) { p.Key.piece.to = p.Key.piece.to.Concat(new[] { all.IndexOf(p.Value.piece) }).ToArray(); continue; }
                V u = Unit(from.Flat - a[a.Length - 2].Flat) * (far / 3), v = Unit(b[1].Flat - to.Flat) * (far / 3); var c = new Curved(from, new P(from.Flat + u, from.y + (to.y - from.y) / 3), new P(to.Flat - v, from.y + (to.y - from.y) * 2 / 3), to); int n = Math.Max(2, (int)Math.Ceiling(c.Length / 2));
                p.Key.piece.to = p.Key.piece.to.Concat(new[] { all.Count }).ToArray(); all.Add(new LanePiece { at = Enumerable.Range(0, n + 1).Select(i => c.At(i / (double)n)).ToArray(), width = Math.Min(p.Key.piece.width, p.Value.piece.width), road = road, node = true, highway = p.Key.piece.highway && p.Value.piece.highway, to = new[] { all.IndexOf(p.Value.piece) } });
            }
        }
    }
}
