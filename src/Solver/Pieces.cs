using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>A place with its height.</summary>
    public struct P
    {
        public double x, y, z;
        public P(V v, double y) { x = v.x; this.y = y; z = v.z; }
        public V Flat => new V(x, z);
    }

    /// <summary>One road between two nodes as the game builds it: a curve with four points. Traffic of a one-way road runs from a to d.</summary>
    public sealed class Bit
    {
        public string track;
        public Kind kind;
        public int lanes;
        public bool twoWay;
        /// <summary>For a highway that is one two-way road: its lanes along the piece.</summary>
        public int forward;
        /// <summary>Part of a roundabout.</summary>
        public bool ring;
        /// <summary>An avenue: Track.street.</summary>
        public bool street;
        public P a, b, c, d;
        /// <summary>Numbers of its nodes. The curve ends beside the node where a road gets a lane more or parts.</summary>
        public int from, to;
        public double length;
        /// <summary>Metres that the curve is beside the planned line at most.</summary>
        public double off;
        /// <summary>From border to border, with its extra lanes.</summary>
        public double width;
        /// <summary>Turning that may not be made where it arrives at its last node, and, on a two-way road, at its first.</summary>
        public Turning banTo, banFrom;
        public double Height(double t) { double u = 1 - t; return a.y * u * u * u + 3 * b.y * u * u * t + 3 * c.y * u * t * t + d.y * t * t * t; }
        /// <summary>The length of the curve on the map, which is what the game measures.</summary>
        public double Run()
        {
            // Written out, as At is, because Mono calls a function for each step with a V.
            double r = 0, wasX = a.x, wasZ = a.z;
            for (int n = 1; n <= 24; n++)
            {
                double t = n / 24.0, u = 1 - t, i = u * u * u, j = 3 * u * u * t, k = 3 * u * t * t, l = t * t * t, x = a.x * i + b.x * j + c.x * k + d.x * l, z = a.z * i + b.z * j + c.z * k + d.z * l, dx = x - wasX, dz = z - wasZ;
                r += Math.Sqrt(dx * dx + dz * dz); wasX = x; wasZ = z;
            }
            return r;
        }
        public V At(double t) { double u = 1 - t, i = u * u * u, j = 3 * u * u * t, k = 3 * u * t * t, l = t * t * t; return new V(a.x * i + b.x * j + c.x * k + d.x * l, a.z * i + b.z * j + c.z * k + d.z * l); }
    }

    /// <summary>
    /// Cuts the lines of a finished plan into roads. Nodes are where ramps leave and join, where a lane begins or ends, and on bridges where a pillar
    /// can stand: the game puts pillars at the nodes, so none is over another road.
    /// </summary>
    public sealed class Pieces
    {
        public readonly List<Bit> bits = new List<Bit>();
        public readonly List<P> nodes = new List<P>();
        /// <summary>The nodes that get traffic lights.</summary>
        public readonly List<int> lights = new List<int>();
        internal const double kShortest = 24;
        private const double kLongest = 140, kSame = 13, kFit = 0.35;
        /// <summary>
        /// An extra lane is as long as the longest piece, 140 m, so whether it stayed one piece hung on the last digit: asked again with the rounded numbers
        /// of its own answer, the same interchange got a node more or less there.
        /// </summary>
        private const double kHair = 0.01;

        private sealed class Stop { public double s; public int node; }
        private readonly Plan m_Plan;
        public Plan plan => m_Plan;
        private readonly int m_Most;
        private readonly Dictionary<Track, double[]> m_Rise = new Dictionary<Track, double[]>();
        private double[] Rise(Track t) { if (!m_Rise.TryGetValue(t, out var r) || r.Length != t.Count) m_Rise[t] = r = Layers.Rise(m_Plan, t); return r; }
        private readonly Dictionary<Track, List<Stop>> m_Stops = new Dictionary<Track, List<Stop>>();
        private readonly List<int> m_Into = new List<int>(); // a node that became part of another one

        /// <summary>most: the most lanes that a one-way highway of this city can have.</summary>
        public Pieces(Plan plan, int most = 5)
        {
            m_Plan = plan; m_Most = most; var roads = plan.tracks.Where(t => t.kind != Kind.Fixed).ToList();
            Handover.Slide(plan); Whole.Fold(plan); roads = plan.tracks.Where(t => t.kind != Kind.Fixed).ToList();
            foreach (var t in roads) m_Stops[t] = new List<Stop>();
            Slide(plan); Widen.Lay(plan);
            foreach (var m in plan.mouths)
            {
                int n = Node(); Put(m.ramp, m.leaves ? m.ramp.first : m.ramp.Last, n);
                Put(m.host, m.side == Side.On ? (m.leaves ? m.host.Last : m.host.first) : m.station, n);
            }
            foreach (var w in plan.narrows) { var t = roads.FirstOrDefault(x => x.name == w.track); if (t != null) foreach (double s in w.at) Put(t, s, Node()); }
            foreach (var w in plan.begins) { var t = roads.FirstOrDefault(x => x.name == w.Key.Replace(Spiral.kEnd, "")); if (t != null) Begins(t, t.Index(t.Nearest(w.Value))); }
            Ends(roads);
            // Where a lane more begins or ends.
            foreach (var m in plan.mouths)
            {
                if (m.side == Side.On || !m.host.Carries || m.runs && m_Plan.Lanes(m.ramp, m.leaves ? m.ramp.first + 1 : m.ramp.Last - 1, out _, 5) < 2) continue;
                double s = m.station + (m.leaves ? -1 : 1) * m.extra;
                if (s > m.host.first + kShortest && s < m.host.Last - kShortest && !m_Stops[m.host].Any(x => Math.Abs(x.s - s) < kShortest)) Put(m.host, s, Node());
            }
            // And where lanes that are there begin or end.
            foreach (var w in plan.wides)
            {
                var t = roads.FirstOrDefault(x => x.name == w.track); if (t == null) continue;
                foreach (double s in new[] { w.from, w.to }) if (s > t.first + kShortest && s < t.Last - kShortest && !m_Stops[t].Any(x => Math.Abs(x.s - s) < kShortest)) Put(t, s, Node());
            }
            Tunnels();
            foreach (var t in roads) Cut(t);
            foreach (var even in m_Halves) even();
            Places(); Rules();
        }

        private void Rules()
        {
            Func<V, int> at = v => { int n = 0; for (int i = 1; i < nodes.Count; i++) if ((nodes[i].Flat - v).Length < (nodes[n].Flat - v).Length) n = i; return n; };
            foreach (var v in m_Plan.lights) lights.Add(at(v));
            foreach (var x in m_Plan.bans)
            {
                int n = at(x.at); Func<V, bool> same = way => x.heading == null || way.Dot(V.Along(x.heading.Value)) > 0;
                foreach (var b in bits.Where(b => b.track == x.track)) { if (b.to == n && same(b.d.Flat - b.c.Flat)) b.banTo |= x.turns; if (b.twoWay && b.from == n && same(b.a.Flat - b.b.Flat)) b.banFrom |= x.turns; }
            }
        }

        private static Turning Mirrored(Turning t) => t & Turning.Straight | ((t & Turning.Left) != 0 ? Turning.Right : 0) | ((t & Turning.Right) != 0 ? Turning.Left : 0);

        /// <summary>The node where an extra lane begins or ends has a pillar too. Where one cannot stand there, the lane is made a little shorter or longer.</summary>
        private static void Slide(Plan plan)
        {
            foreach (var m in plan.mouths) m.extra = plan.Extra(m); plan.Mate();
            foreach (var g in plan.mouths.Where(m => m.side != Side.On && m.host.Carries && m.host.kind != Kind.Fixed).GroupBy(m => m.host).OrderBy(g => g.Key.y.Max()))
            {
                var t = g.Key; bool[] free = Solver.Free(plan, t, out var wide); var rise = Layers.Rise(plan, t);
                foreach (var m in g.Where(m => m.mate == null))
                {
                    if (m.runs && plan.Lanes(m.ramp, m.leaves ? m.ramp.first + 1 : m.ramp.Last - 1, out _, 5) < 2) continue; // it has no end
                    int way = m.leaves ? -1 : 1; double best = m.extra, least = 1e9;
                    for (double by = 0; by <= Math.Max(30, m.extra * 0.4); by += t.step)
                        foreach (int side in new[] { 1, -1 })
                        {
                            double x = m.extra + side * by; if (x < 40) continue; int i = t.Index(m.station + way * x); if (i <= 0 || i >= t.Count - 1) continue;
                            x = (t.Station(i) - m.station) * way; bool high = rise[i] > kHigh;
                            // With too little left behind it the lane would get no end of its own, and run on to the end of the leg.
                            bool last = t.floor == null && (m.leaves ? t.Station(i) - t.first : t.Last - t.Station(i)) <= kShortest || plan.narrows.Any(w => w.track == t.name && w.end == way && w.at.Any(s => (s - t.Station(i)) * way <= kShortest));
                            // Right behind another exit, or right before another entry, the piece between the two would be all joint, and the game refuses it as InvalidShape.
                            double from = t.Station(i); bool close = g.Any(o => o != m && o.leaves == m.leaves && (from - o.station) * -way > 0.01 && (from - o.station) * -way < plan.Beside(o));
                            double bad = by + (!high || wide[i] ? 0 : free[i] ? 100 : 1000) + (last ? 500 : 0) + (close ? 300 : 0); if (bad < least - 0.01) { least = bad; best = by == 0 && bad == 0 ? m.extra : x; }
                        }
                    m.extra = best;
                }
            }
        }

        /// <summary>A node where the circles of a road that winds begin, or where its leg could end, or as little further out as a pillar can stand.</summary>
        private void Begins(Track t, int at)
        {
            var free = Solver.Free(m_Plan, t, false); int way = at < t.Count / 2 ? -1 : 1, i = at; while (i > 0 && i < t.Count - 1 && !free[i]) i += way;
            if (t.Station(i) > t.first + kShortest && t.Station(i) < t.Last - kShortest) Put(t, t.Station(i), Node());
        }

        private int Node() { m_Into.Add(m_Into.Count); return m_Into.Count - 1; }
        private int Root(int n) { while (m_Into[n] != n) n = m_Into[n]; return n; }

        /// <summary>Puts a node on a track, or joins it to the one that is there already.</summary>
        private void Put(Track t, double s, int node)
        {
            // The seam of a ring is no real place: it is taken out later, so nothing may be joined to it.
            if (t.level) s = Math.Max(t.first + 0.01, Math.Min(t.Last - 0.01, s));
            var near = m_Stops[t].FirstOrDefault(x => Math.Abs(x.s - s) < kSame && !(t.level && (x.s <= t.first || x.s >= t.Last)));
            if (near != null) { m_Into[Root(node)] = Root(near.node); return; }
            m_Stops[t].Add(new Stop { s = s, node = node });
        }

        /// <summary>The ends that no ramp's mouth has given a node: they meet other ends, or stand on another road.</summary>
        private void Ends(List<Track> roads)
        {
            var open = new List<Tuple<Track, bool>>();
            foreach (var t in roads) foreach (bool start in new[] { true, false }) if (!m_Stops[t].Any(x => Math.Abs(x.s - (start ? t.first : t.Last)) < 1)) open.Add(Tuple.Create(t, start));
            foreach (var e in open)
            {
                var t = e.Item1; var at = t.p[e.Item2 ? 0 : t.Count - 1]; int n = Node(); double s = e.Item2 ? t.first : t.Last;
                m_Stops[t].Add(new Stop { s = s, node = n });
                foreach (var o in roads)
                {
                    if (o == t && !t.level || o != t && !m_Plan.joints.Any(j => j.Has(t, o) && (j.at - at).Length < j.reach + 5)) continue;
                    if (o == t) { if (!e.Item2) m_Into[Root(n)] = Root(m_Stops[t].First(x => Math.Abs(x.s - t.first) < 1).node); continue; } // a ring closes
                    bool end = false;
                    if (!o.level) foreach (var x in m_Stops[o]) if ((x.s < o.first + 1 || x.s > o.Last - 1) && (o.At(x.s, out _) - at).Length < kSame) { m_Into[Root(n)] = Root(x.node); end = true; }
                    if (end || t.kind == Kind.Main && o.kind == Kind.Main) continue;
                    int k = 0; double x0 = o.p[0].x - at.x, z0 = o.p[0].z - at.z, least = x0 * x0 + z0 * z0;
                    for (int i = 1; i < o.p.Length; i++) { x0 = o.p[i].x - at.x; z0 = o.p[i].z - at.z; double q = x0 * x0 + z0 * z0; if (q < least && Math.Sqrt(q) < Math.Sqrt(least)) { least = q; k = i; } }
                    double there = o.Station(k) + (at - o.p[k]).Dot(V.Along(o.heading[k]));
                    if ((o.At(there, out _) - at).Length < o.width / 2 + 3 && (o.level || there > o.first + kSame && there < o.Last - kSame)) Put(o, there, n);
                }
            }
        }

        /// <summary>
        /// A node on both sides of every place where a road passes under another one in a tunnel, there where it is a tunnel already. The game cuts a piece
        /// at 12 m below the land by itself, and counts the height at such a cut as 0. So a piece that comes up out of the tunnel is an open cutting for it
        /// up to the next node, and a road on the ground can't cross that. Read from the game's code (CourseSplitSystem), 1.7.
        /// </summary>
        private void Tunnels()
        {
            var under = new Dictionary<Track, List<int[]>>();
            foreach (var m in m_Plan.meetings)
            {
                var t = m.Under; if (m.same || t.kind == Kind.Fixed || t.level || !m_Stops.ContainsKey(t)) continue;
                var l = Layers.Reach(m); if (!Enumerable.Range(l[0], l[1] - l[0] + 1).All(i => Layers.Deep(m_Plan, t, i))) continue;
                if (!under.TryGetValue(t, out var all)) under[t] = all = new List<int[]>(); all.Add(new[] { l[0], l[1] });
            }
            foreach (var x in under)
            {
                // Roads that pass over it one right after the other count as one: a node behind the first would lie under the second.
                var t = x.Key; var wide = new List<int[]>(); foreach (var l in x.Value.OrderBy(l => l[0])) { var was = wide.LastOrDefault(); if (was != null && l[0] <= was[1]) was[1] = Math.Max(was[1], l[1]); else wide.Add(l); }
                foreach (var l in wide)
                {
                    int from = l[0], to = l[1], lo = from, hi = to; while (lo > 0 && Layers.Deep(m_Plan, t, lo - 1)) lo--; while (hi < t.Count - 1 && Layers.Deep(m_Plan, t, hi + 1)) hi++;
                    if (lo > 0) Mouth(t, lo, Math.Max(lo, from - 1)); if (hi < t.Count - 1) Mouth(t, Math.Min(hi, to + 1), hi);
                }
            }
        }

        /// <summary>One node between two places, as far as can be from the others and from where a ramp lies beside the road.</summary>
        private void Mouth(Track t, int from, int to)
        {
            var stops = m_Stops[t]; if (stops.Any(x => x.s >= t.Station(from) - 0.01 && x.s <= t.Station(to) + 0.01)) return;
            int best = -1; double most = -1e9;
            for (int i = from; i <= to; i++)
            {
                double s = t.Station(i), room = Math.Min(kShortest, stops.Count == 0 ? 1e9 : stops.Min(x => Math.Abs(x.s - s)));
                foreach (var m in m_Plan.mouths)
                {
                    double at = m.host == t && m.side != Side.On ? m.station : m.ramp == t && m.side != Side.On ? m.leaves ? t.first : t.Last : 1e9; if (at > 1e8) continue;
                    double d = (s - at) * (m.host == t ? m.Way : m.leaves ? 1 : -1); if (d > 0 && d < m_Plan.Beside(m)) room -= 5;
                }
                if (room > most + 0.01) { most = room; best = i; }
            }
            if (best >= 0 && most > kSame) stops.Add(new Stop { s = t.Station(best), node = Node() });
        }

        private void Cut(Track t)
        {
            var stops = m_Stops[t].OrderBy(x => x.s).ToList(); var free = Solver.Free(m_Plan, t, out var wide);
            if (t.level && stops.Count > 2)
            {
                // A ring has no beginning: it starts at the first road that meets it.
                stops.RemoveAt(stops.Count - 1); stops.RemoveAt(0); int at = t.Index(stops[0].s), n = t.Count - 1; double by = stops[0].s; var was = free; var was2 = wide; var was3 = Rise(t);
                t = t.Turned(at); m_Rise[t] = Enumerable.Range(0, n + 1).Select(i => was3[(at + i) % n]).ToArray(); free = Enumerable.Range(0, n + 1).Select(i => was[(at + i) % n]).ToArray(); wide = Enumerable.Range(0, n + 1).Select(i => was2[(at + i) % n]).ToArray();
                foreach (var x in stops) x.s -= by; stops.Add(new Stop { s = t.Last, node = stops[0].node });
            }
            for (int i = 0; i + 1 < stops.Count; i++)
            {
                double a = stops[i].s, b = stops[i + 1].s; int n = stops[i].node; double right; int lanes = m_Plan.Lanes(t, (a + b) / 2, out right, m_Most); foreach (var w in m_Plan.wides) if (w.track == t.name && w.lanes > lanes && (a + b) / 2 > w.from && (a + b) / 2 < w.to) { lanes = w.lanes; right = w.right; }
                // Both ends are one node where a highway ends within a few metres of the last merge: that rest is left out, a road can't lead from a node to itself.
                if (b - a <= 1 || b - a < kSame && Root(n) == Root(stops[i + 1].node)) continue;
                // Beside a ramp, until the two are apart, a road stays one piece: the game makes that stretch one surface.
                double early = kShortest, late = kShortest;
                foreach (var m in m_Plan.mouths)
                {
                    double from = m.host == t && m.side != Side.On ? m.station : m.ramp == t && m.side != Side.On ? m.leaves ? t.first : t.Last : 1e9; if (from > 1e8) continue;
                    bool on = m.host == t ? m.Way > 0 : m.leaves;
                    if (on && Math.Abs(from - a) < 2) early = Math.Max(early, m_Plan.Beside(m));
                    if (!on && Math.Abs(from - b) < 2) late = Math.Max(late, m_Plan.Beside(m));
                }
                foreach (var w in m_Plan.narrows)
                    if (!w.street && w.one && w.track == t.name && Math.Abs((w.end < 0 ? t.first : t.Last) - (w.end < 0 ? a : b)) < 1) { double beside = m_Plan.limits.Beside(w.lanes, w.lanes); if (w.end < 0) early = Math.Max(early, beside); else late = Math.Max(late, beside); }
                m_From = a; m_To = b; m_More = new[] { Moves(t, i > 0), Moves(t, i + 2 < stops.Count) };
                var cuts = Simple(t, a, b, right, wide, early, late) ?? Search(t, a, b, right, free, wide, early, late);
                if (cuts.Count == 2 && (t.kind == Kind.Ramp || t.kind == Kind.Road && !t.twoWay && !t.level) && early <= kShortest && late <= kShortest) { int first = bits.Count; double from = a; m_Halves.Add(() => Halve(first, t, from, b, right, wide, cuts[0])); }
                if ((t.kind == Kind.Road || t.street) && !t.level && b == stops[stops.Count - 1].s && late <= kShortest) Longer(t, a, b, right, wide, a + early, cuts);
                foreach (double cut in cuts)
                {
                    int next = cut == b ? stops[i + 1].node : Node();
                    bits.Add(Make(t, a, cut, right, lanes, n, next)); n = next; a = cut;
                }
            }
        }

        /// <summary>The least length of the last piece of a street.</summary>
        internal const double kStreetEnd = 60;

        /// <summary>
        /// Makes a short last piece of a street longer, at the cost of the one before. Where the street went on as an old one, the game refused a last piece of
        /// 24 m as InvalidShape, for all plans with a medium or a large road (2026-12-26), and took the type whose last piece was 71 m.
        /// </summary>
        private void Longer(Track t, double a, double b, double right, bool[] wide, double least, List<double> cuts)
        {
            int k = cuts.Count - 2; if (k < 0 || b - cuts[k] >= kStreetEnd) return; double from = k > 0 ? cuts[k - 1] : a; if (k > 0) least = from + kShortest;
            for (double s = Grid(t, Math.Max(least, Math.Min(b - kStreetEnd, (from + b) / 2))); s < cuts[k] - 0.01; s += t.step) if (s >= least && Good(t, from, s, right, wide, false) && Good(t, s, b, right, wide, true)) { cuts[k] = s; return; }
        }

        /// <summary>The ramps of two pieces. They are cut anew once all pieces are there, because it takes the roads at both ends to know where.</summary>
        private readonly List<Action> m_Halves = new List<Action>();

        /// <summary>
        /// Cuts a ramp of two pieces where the joints at its ends take the same part of each, or as near to that as it can be cut. A short rest gets folded,
        /// because the joint at its end takes 15 to 30 m of it. See Corners.
        /// </summary>
        private void Halve(int first, Track t, double a, double b, double right, bool[] wide, double was)
        {
            Bit p = bits[first], q = bits[first + 1], all = Make(t, a, b, right, p.lanes, p.from, q.to);
            Func<int, List<Bit>> at = n => bits.Where(x => x != p && x != q && (Root(x.from) == Root(n) || Root(x.to) == Root(n))).ToList();
            double one = Corners.Back(all, false, at(p.from), n => Root(n)), two = Corners.Back(all, true, at(q.to), n => Root(n)); if (one + two < 1) one = two = 1;
            double best = Grid(t, a + (b - a) * one / (one + two)), off = Math.Abs(was - best);
            // On a street the joint of a ramp that merges takes next to nothing, and the piece there could come out a few metres long.
            double least = m_Plan.mouths.Any(m => m.host == t && m.side != Side.On) || m_Plan.narrows.Any(w => w.street && w.track == t.name) ? kShortest : 1;
            for (double d = 0; d < off - 0.01; d += t.step)
                foreach (double s in new[] { best - d, best + d })
                    if (s > a + least && s < b - least && Good(t, a, s, right, wide, false) && Good(t, s, b, right, wide, true))
                    {
                        bits[first] = Make(t, a, s, right, p.lanes, p.from, p.to); bits[first + 1] = Make(t, s, b, right, q.lanes, q.from, q.to); return;
                    }
        }

        /// <summary>Always the longest piece that is good, or null where that leads nowhere. The last cut is the end.</summary>
        private List<double> Simple(Track t, double a, double b, double right, bool[] wide, double early, double late)
        {
            var r = new List<double>(); double least = a + early, end = late > kShortest ? b - late : b;
            while (!(b - a < kLongest + kHair && Good(t, a, b, right, wide, true)))
            {
                double cut = Grid(t, Math.Min(a + kLongest, end - (end == b ? kShortest : 0)));
                while (cut >= least && !Good(t, a, cut, right, wide, false)) cut -= t.step;
                if (cut < least) return null;
                r.Add(cut); a = cut; least = a + kShortest;
            }
            r.Add(b); return r;
        }

        /// <summary>
        /// The best of all ways to cut a stretch, where no simple one will do. A pillar on a road is by far the worst, and the game puts one in the middle
        /// of a bridge piece that is too long; then come lines that are off, pillars right beside a road, and short pieces.
        /// </summary>
        private List<double> Search(Track t, double a, double b, double right, bool[] free, bool[] wide, double early, double late)
        {
            const double kLeast = 16, kOnRoad = 25;
            var at = new List<double> { a }; for (double s = Grid(t, a + kLeast) + t.step; s < b - kLeast + 0.01; s += t.step) if (s >= a + kLeast) at.Add(s);
            at.Add(b); int last = at.Count - 1; const double kNone = 1e9; var cost = new double[at.Count]; for (int i = 1; i < cost.Length; i++) cost[i] = kNone; var from = new int[at.Count]; var least = new double[at.Count]; var rise = Rise(t);
            for (int j = 1; j <= last; j++)
            {
                int k = t.Index(at[j]), low = j; double end = j == last || rise[k] <= kHigh || wide[k] ? 0 : free[k] ? 1.5 : kOnRoad;
                // First what each way costs at least, without its line.
                for (int i = j - 1; i >= 0; i--)
                {
                    double l = at[j] - at[i]; if (l > kLongest + kHair && !(i == 0 && j == last && l < kLongest * 1.4)) break; low = i; least[i] = kNone; if (l < kLeast && last > 1) continue;
                    least[i] = cost[i] + end + 0.2 + (l < kShortest ? 2.5 : l < 45 ? 0.6 : 0) + (l > kLongest + kHair ? 1 : 0) + (i == 0 && j < last && l < early - 0.01 || j == last && i > 0 && l < late - 0.01 ? 8 : 0);
                }
                // Then the lines, the cheapest first, until none that is left can be better. Of two that cost the same the shorter piece is taken.
                while (true)
                {
                    int i = -1; double c = kNone; for (int x = j - 1; x >= low; x--) if (least[x] < c) { c = least[x]; i = x; }
                    if (i < 0 || c > cost[j]) break; least[i] = kNone; if (c == cost[j] && i < from[j]) continue;
                    double s = at[i], l = at[j] - s; if (!Try(t, s, at[j], right, kFit, c, cost[j])) continue;
                    double off = m_Try.off; c += off < kFit ? 0 : off + (off > 1.2 ? 9 : 0);
                    if (c <= cost[j] && l > m_Plan.limits.bridge * 0.8 && High(t, s, at[j]))
                    {
                        int parts = Math.Max(Parts(), Moved(s, at[j]) ? 2 : 1); if (Parts() < parts) c += free[t.Index(s + l / 2)] || rise[t.Index(s + l / 2)] <= kHigh ? 0 : kOnRoad; else for (int q = 1; q < parts; q++) { int x = t.Index(s + l * q / parts); c += rise[x] <= kHigh ? 0.5 : wide[x] ? 1 : free[x] ? 3 : kOnRoad; }
                    }
                    if (c < cost[j] || c == cost[j] && c < kNone && i > from[j]) { cost[j] = c; from[j] = i; }
                }
            }
            var r = new List<double>(); for (int j = last; j > 0; j = from[j]) r.Insert(0, at[j]); return r;
        }

        private bool High(Track t, double a, double b)
        {
            var rise = Rise(t); for (int x = t.Index(a), k = t.Index(b); x <= k; x++) if (rise[x] > kHigh) return true;
            return false;
        }

        /// <summary>Below this height above the land, or above a ditch, a road has no pillars.</summary>
        internal const double kHigh = 3;

        /// <summary>The place of the line before a distance: where a pillar can stand is known for those.</summary>
        private static double Grid(Track t, double s) => t.first + Math.Floor((s - t.first) / t.step + 1e-6) * t.step;

        /// <summary>A piece from a to b follows the line closely, is not too long for a bridge, and ends where a pillar can stand.</summary>
        private bool Good(Track t, double a, double b, double right, bool[] free, bool last)
        {
            int k = t.Index(b); bool high = High(t, a, b);
            if (high && b - a > m_Plan.limits.bridge + 1) return false;
            if (!last && Rise(t)[k] > kHigh && !free[k]) return false;
            return Try(t, a, b, right, Math.Max(kFit, last ? t.loose : 0), 0, 0) && !(high && (Parts() > 1 || Moved(a, b) && !free[t.Index((a + b) / 2)]));
        }

        /// <summary>
        /// So far at most the game moves the node of a street where a ramp joins it, which makes the piece longer (NodeAlignSystem, 2.1 m seen on 26 December 2026). A piece of 77 m between two such nodes then got
        /// a pillar in its middle, on the owner's two-way highway (29 December 2026).
        /// </summary>
        internal const double kMoves = 2.2;
        private static double Moves(Track t, bool joint) => joint && t.kind == Kind.Road && t.twoWay && !t.level ? kMoves : 0;
        /// <summary>The stretch that is being cut, and by how much each of its ends may move.</summary>
        private double m_From, m_To; private double[] m_More;
        /// <summary>Whether the piece that was tried is short enough, and too long only when its ends move.</summary>
        private bool Moved(double a, double b) { double more = (a == m_From ? m_More[0] : 0) + (b == m_To ? m_More[1] : 0); return more > 0 && b - a + more > m_Plan.limits.bridge && PostList.Cuts(m_Try.Run() + more, m_Plan.limits.bridge) > 1; }

        /// <summary>In how many pieces the game would cut the one that was tried. It is no longer than the way over its four points, and mostly that says enough.</summary>
        private int Parts()
        {
            var q = m_Try; double x0 = q.b.x - q.a.x, z0 = q.b.z - q.a.z, x1 = q.c.x - q.b.x, z1 = q.c.z - q.b.z, x2 = q.d.x - q.c.x, z2 = q.d.z - q.c.z, bridge = m_Plan.limits.bridge;
            return Math.Sqrt(x0 * x0 + z0 * z0) + Math.Sqrt(x1 * x1 + z1 * z1) + Math.Sqrt(x2 * x2 + z2 * z2) < bridge ? 1 : PostList.Cuts(q.Run(), bridge);
        }

        /// <summary>A place beside a track, with the heading of the track there. On a straight road the next place has the same sine and cosine.</summary>
        private sealed class Spot
        {
            public double x, z, h; private double m_Of = double.NaN, m_Sin, m_Cos;
            /// <summary>The same as Track.Beside, written out, because most of the time for the pieces goes into this.</summary>
            public void Go(Track t, double s, double right)
            {
                var p = t.p; double first = t.first, step = t.step, last = first + step * (p.Length - 1), f = (s - first) / step, end = p.Length - 1.000001; if (f > end) f = end; if (!(f > 0)) f = 0;
                int i = (int)f; f -= i; double g = 1 - f; h = t.heading[i] + (t.heading[i + 1] - t.heading[i]) * f; x = p[i].x * g + p[i + 1].x * f + 0.0; z = p[i].z * g + p[i + 1].z * f + 0.0;
                double past = s < first ? s - first : s > last ? s - last : 0; if (past == 0 && right == 0) return;
                if (h != m_Of) { m_Of = h; m_Sin = Math.Sin(h); m_Cos = Math.Cos(h); }
                if (past != 0) { x += m_Cos * past; z += m_Sin * past; } x += m_Sin * right; z += -m_Cos * right;
            }
        }
        private readonly Spot m_Spot = new Spot();
        /// <summary>The line of a piece that is only tried, without its heights.</summary>
        private readonly Bit m_Try = new Bit();

        /// <summary>
        /// Tries the line of a piece, in m_Try. Its off is only exact from fit on. False as soon as that is reached, or, when there is a cost, as soon as the
        /// line costs more than the most.
        /// </summary>
        private bool Try(Track t, double a, double b, double right, double fit, double cost, double most) { Lay(m_Try, t, a, b, right, out _, out _); return Off(m_Try, t, a, b, right, fit, cost, most); }

        /// <summary>The curve of a piece on the map, and how long its handles are.</summary>
        private double Lay(Bit bit, Track t, double a, double b, double right, out double h0, out double h1)
        {
            var q = m_Spot; q.Go(t, a, right); double x0 = q.x, z0 = q.z, l = b - a; h0 = q.h;
            // As long as the line itself where it is moved to the side of a bend.
            double k = 0, wasX = x0, wasZ = z0; int n = Math.Max(4, (int)(l / 5));
            for (int i = 1; i <= n; i++) { q.Go(t, a + l * i / n, right); double dx = q.x - wasX, dz = q.z - wasZ; k += Math.Sqrt(dx * dx + dz * dz); wasX = q.x; wasZ = q.z; }
            q.Go(t, b, right); h1 = q.h; k /= 3; double turn = Math.Abs(Track.Wrap(h1 - h0)); if (turn > 0.2 && turn < 2.6) k *= 4 * Math.Tan(turn / 4) / turn; // the handles of a round bend
            bit.a.x = x0; bit.a.z = z0; bit.d.x = q.x; bit.d.z = q.z; bit.b.x = x0 + Math.Cos(h0) * k; bit.b.z = z0 + Math.Sin(h0) * k; bit.c.x = q.x - Math.Cos(h1) * k; bit.c.z = q.z - Math.Sin(h1) * k; return k;
        }

        /// <summary>The places of a piece, in sixths, where it is held against the line: first the middle, which is off the most. And how far along the line is looked for the nearest place.</summary>
        private static readonly int[] s_Sixths = { 3, 2, 4, 1, 5 }, s_Near = { 0, -1, 1, -2, 2, -3, 3, -4, 4 };

        /// <summary>Works out how far a curve is off the line. See Try.</summary>
        private bool Off(Bit bit, Track t, double a, double b, double right, double fit, double cost, double most)
        {
            var q = m_Spot; double l = b - a, off = 0;
            foreach (int i in s_Sixths)
            {
                double w = i / 6.0, u = 1 - w, e = u * u * u, f = 3 * u * u * w, g = 3 * u * w * w, h = w * w * w, x = bit.a.x * e + bit.b.x * f + bit.c.x * g + bit.d.x * h, z = bit.a.z * e + bit.b.z * f + bit.c.z * g + bit.d.z * h, least = 1e18, best = 1e9;
                foreach (int j in s_Near)
                {
                    q.Go(t, a + l * (w + j * 0.01), right); double dx = q.x - x, dz = q.z - z, d = dx * dx + dz * dz; if (d >= least) continue;
                    least = d; best = Math.Sqrt(d); if (best <= off || best < fit) break; // it only gets less
                }
                if (best > off) off = best; if (best < fit || fit == 0) continue;
                if (most == 0 || cost + (off + (off > 1.2 ? 9 : 0)) > most) return false;
            }
            bit.off = off; return true;
        }

        private Bit Make(Track t, double a, double b, double right, int lanes, int from, int to)
        {
            var bit = new Bit { track = t.name, kind = t.kind, lanes = lanes, twoWay = t.twoWay, forward = t.forward, ring = t.level, street = t.street, from = from, to = to, length = b - a, width = t.width + (lanes - t.lanes) * m_Plan.limits.lane };
            double k = Lay(bit, t, a, b, right, out double h0, out double h1), l = k; Off(bit, t, a, b, right, 0, 0, 0); if (bit.off > kFar) Closer(bit, t, a, b, right, h0, h1, ref k, ref l);
            double y0 = t.Height(a), y1 = t.Height(b), s0 = Slope(t, a), s1 = Slope(t, b); bit.a.y = y0; bit.d.y = y1; bit.b.y = y0 + s0 * k; bit.c.y = y1 - s1 * l;
            return bit;
        }

        /// <summary>
        /// A line further beside the road than this is laid closer. That is one short, sharp turn that has to stay one piece, because another ramp lies beside
        /// it: its line bends more in the middle than at its ends, and the handles of a round bend cut the corner.
        /// </summary>
        private const double kFar = 1.2;

        /// <summary>Finds the handles, longer or shorter by up to a third, with which a piece is the least off its line.</summary>
        private void Closer(Bit bit, Track t, double a, double b, double right, double h0, double h1, ref double k, ref double l)
        {
            double was = k, one = 1, two = 1, least = bit.off;
            Action<double, double> hands = (c, d) => { bit.b.x = bit.a.x + Math.Cos(h0) * was * c; bit.b.z = bit.a.z + Math.Sin(h0) * was * c; bit.c.x = bit.d.x - Math.Cos(h1) * was * d; bit.c.z = bit.d.z - Math.Sin(h1) * was * d; Off(bit, t, a, b, right, 0, 0, 0); };
            for (double by = 0.16; by > 0.015; by /= 2)
            {
                double x = one, y = two;
                for (int i = -2; i <= 2; i++) for (int j = -2; j <= 2; j++) { double p = x + i * by, q = y + j * by; if (p < 0.67 || p > 1.34 || q < 0.67 || q > 1.34) continue; hands(p, q); if (bit.off < least - 1e-6) { least = bit.off; one = p; two = q; } }
            }
            hands(one, two); k = was * one; l = was * two;
        }

        /// <summary>
        /// The slope of a road at a place, one for the pieces on both sides of a node. Where a ramp leaves or joins it is that of the road there: a slope
        /// that begins or ends right at a joint gives an ugly surface.
        /// </summary>
        private double Slope(Track t, double s)
        {
            double near = t.step * 2;
            if (!t.level && (s < t.first + 1 || s > t.Last - 1))
            {
                bool leaves = s < t.first + 1;
                foreach (var m in m_Plan.mouths) if (m.ramp == t && m.leaves == leaves && !m.host.level && (m.side != Side.On || t.kind == Kind.Ramp && m.host.kind != Kind.Ramp)) return (m.against ? -1 : 1) * Slope(m.host, m.side == Side.On ? (m.leaves ? m.host.Last : m.host.first) : m.station);
            }
            double a = Math.Max(t.first, s - near), b = Math.Min(t.Last, s + near); return (t.Height(b) - t.Height(a)) / (b - a);
        }

        /// <summary>Numbers the nodes from 0. Each is in the middle of the ends that meet there, except on a road that carries on, whose line it is on.</summary>
        private void Places()
        {
            var number = new Dictionary<int, int>(); var ends = new List<List<P>>(); var through = new List<List<P>>(); var whole = new HashSet<int>(); // nodes of a two-way highway: a ramp ends beside the middle of it, in its own direction
            Func<int, P, bool, int> Give = (n, at, main) => { n = Root(n); int k; if (!number.TryGetValue(n, out k)) { number[n] = k = ends.Count; ends.Add(new List<P>()); through.Add(new List<P>()); } (main ? through : ends)[k].Add(at); return k; };
            // Where a ramp merges into a street, or leaves it, it lies beside it as it does at a highway.
            Func<Bit, P, bool> merges = (b, p) => b.kind == Kind.Road && !b.ring && m_Plan.mouths.Any(m => m.host.kind == Kind.Road && m.side != Side.On && m.host.name == b.track && (m.host.At(m.station, out _) - p.Flat).Length < kSame);
            foreach (var b in bits) { bool on = b.kind == Kind.Road || b.kind == Kind.Main && b.twoWay; b.from = Give(b.from, b.a, on && !merges(b, b.a)); b.to = Give(b.to, b.d, on && !merges(b, b.d)); if (on && b.kind == Kind.Main) { whole.Add(b.from); whole.Add(b.to); } }
            for (int k = 0; k < ends.Count; k++) { var l = through[k].Count > 1 ? through[k] : ends[k].Concat(through[k]).ToList(); nodes.Add(new P(new V(l.Average(p => p.x), l.Average(p => p.z)), l.Average(p => p.y))); }
            // A ramp that ends at a normal road ends in its middle.
            Func<Bit, P, bool> beside = (b, p) => m_Plan.joints.Any(j => j.beside && Array.IndexOf(j.names, b.track) >= 0 && (j.at - p.Flat).Length < j.reach);
            foreach (var b in bits) if (b.kind == Kind.Ramp || b.kind == Kind.Main) { if (through[b.from].Count > 1 && !whole.Contains(b.from) && !beside(b, b.a)) b.a = nodes[b.from]; if (through[b.to].Count > 1 && !whole.Contains(b.to) && !beside(b, b.d)) b.d = nodes[b.to]; }
        }

        /// <summary>For traffic on the left: everything back out of the mirror.</summary>
        public void Mirror()
        {
            Func<P, P> f = p => new P(new V(-p.x, p.z), p.y);
            foreach (var b in bits) { b.a = f(b.a); b.b = f(b.b); b.c = f(b.c); b.d = f(b.d); b.banTo = Mirrored(b.banTo); b.banFrom = Mirrored(b.banFrom); }
            for (int i = 0; i < nodes.Count; i++) nodes[i] = f(nodes[i]);
        }

        /// <summary>Whether traffic gets from one road to another. The names are those of tracks; a two-way road can be driven both ways.</summary>
        public bool Drives(string from, string to, bool toEnd = true)
        {
            var seen = new HashSet<int>(); var next = new Queue<int>();
            var first = bits.Where(b => b.track == from).ToList(); if (first.Count == 0) return false;
            next.Enqueue(first[0].from); seen.Add(first[0].from);
            while (next.Count > 0) { int n = next.Dequeue(); foreach (var b in bits) { if (b.from == n && seen.Add(b.to)) next.Enqueue(b.to); if (b.twoWay && b.to == n && seen.Add(b.from)) next.Enqueue(b.from); } }
            var last = bits.Last(b => b.track == to); return seen.Contains(last.to);
        }
    }
}
