using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// Arrows and words on the road. First it finds the places where lanes part, end or turn, then it goes back from there along each lane that this concerns and sets signs on it.
    /// Where a lane goes comes from LanePiece.to and from what lies beside it. Sources of the numbers, and which of them are guesses: docs/painting.md.
    /// </summary>
    internal static class Signs
    {
        /// <summary>What one part of the world paints. Metres, and km/h.</summary>
        private sealed class Look
        {
            /// <summary>From this speed on, an arrow that points ahead is so long: pairs of speed and length. One that turns, and one with both, is so many times that.</summary>
            public double[] size; public double turn = 1, both = 1;
            /// <summary>How much of an arrow is its head.</summary>
            public double head = 0.33;
            /// <summary>The words in a lane that leaves the highway and in one that turns, as the driver meets them, before the arrow, and how high letters are.</summary>
            public string[] leave = { }, turns = { }; public double letter = 2.44;
            /// <summary>From where lanes part to the tip of the last arrow, and from one arrow to the next. Lanes that leave get arrows only if they are at least so long.</summary>
            public double first, every, least;
            /// <summary>The same for a lane that ends, how many arrows it has at most, and how long it has to be. slant: how far the arrow leads to the side; bent: how much of it goes straight on first.</summary>
            public double endFirst, endEvery, endLeast, slant, bent; public int ends;
            /// <summary>The same before a junction. ahead: lanes that only go straight on have an arrow there too.</summary>
            public double stopFirst, stopEvery; public int stops; public bool ahead = true;
            /// <summary>Arrows ahead in the lane beside two that leave. Arrows with two heads in the lane beside the place where the lane that leaves begins. Speeds painted on the lanes.</summary>
            public bool beside, before, speeds;
        }

        private static readonly Dictionary<string, Look> kLooks = new Dictionary<string, Look>
        {
            ["USA"] = new Look { size = new[] { 0, 2.9, 70, 5.8 }, turn = 0.84, both = 1.34, leave = new[] { "EXIT", "ONLY" }, turns = new[] { "ONLY" }, first = 20, every = 150, endFirst = 30, endEvery = 60, endLeast = 100, ends = 2, slant = 1.73, stopFirst = 5, stopEvery = 30, stops = 2, ahead = false },
            ["England"] = new Look { size = new[] { 0, 4.0, 65, 6, 90, 9 }, first = 30, every = 90, least = 200, endFirst = 37.5, endEvery = 54, endLeast = 200, ends = 2, slant = 1.3, bent = 0.3, stopFirst = 10, stopEvery = 25, stops = 3 },
            ["Germany"] = new Look { size = new[] { 0, 5.0, 90, 7.5 }, first = 30, every = 75, endFirst = 30, endEvery = 50, endLeast = 250, ends = 3, slant = 1.3, bent = 0.35, stopFirst = 5, stopEvery = 25, stops = 3, beside = true },
            ["Japan"] = new Look { size = new[] { 0, 5.0, 80, 7 }, head = 0.38, first = 30, every = 50, endFirst = 30, endEvery = 50, ends = 2, slant = 1.3, bent = 0.35, stopFirst = 5, stopEvery = 25, stops = 3 },
            ["China"] = new Look { size = new[] { 0, 3, 45, 4.5, 60, 6, 100, 9 }, head = 0.38, first = 5, every = 40, endFirst = 5, endEvery = 40, ends = 2, slant = 1.3, bent = 0.35, stopFirst = 3, stopEvery = 40, stops = 3, before = true, speeds = true, letter = 6 }
        };

        /// <summary>Places along a lane are kStep apart. Lanes less than kApart from border to border lie side by side; with kGone between them they have parted. Nobody needs a sign further than kFar before that.</summary>
        private const double kStep = 2, kApart = 1, kGone = 2.5, kAhead = 60, kFar = 800, kLevel = 2.5, kCell = 8;
        /// <summary>Paint stays so far from the lines, and signs so far from each other along the lane.</summary>
        private const double kOff = 0.3, kRoom = 8;
        private const int kMain = 1, kExit = 2, kElse = 4;
        private const int kLeft = 1, kStraight = 2, kRight = 4;

        public static List<Stroke> Paint(IList<LanePiece> lanes, Region region, bool left) => kLooks.TryGetValue(region.name, out var look) ? new Work(lanes, look, left).All() : new List<Stroke>();

        private static V Unit(V v) { double l = v.Length; return l < 1e-9 ? new V(0, 0) : v * (1 / l); }
        private static V Right(V along) => new V(along.z, -along.x);
        private static P Between(P a, P b, double t) => new P(a.Flat + (b.Flat - a.Flat) * t, a.y + (b.y - a.y) * t);

        /// <summary>A place on a lane: which piece, and the how-manieth of its places.</summary>
        private struct Spot { public int lane, i; public Spot(int lane, int i) { this.lane = lane; this.i = i; } public static readonly Spot None = new Spot(-1, 0); public bool Is => lane >= 0; }

        private sealed class Work
        {
            private readonly IList<LanePiece> all; private readonly Look look; private readonly bool left;
            private readonly P[][] at; private readonly V[][] along; private readonly double[] step; private readonly List<int>[] from; private readonly Spot[][][] beside;
            private readonly Dictionary<long, List<Spot>> near = new Dictionary<long, List<Spot>>(), taken = new Dictionary<long, List<Spot>>(); private readonly List<Stroke> done = new List<Stroke>();

            public Work(IList<LanePiece> all, Look look, bool left)
            {
                this.all = all; this.look = look; this.left = left; Lanes.Link(all); int n = all.Count; at = new P[n][]; along = new V[n][]; step = new double[n]; from = new List<int>[n]; beside = new Spot[n][][]; for (int i = 0; i < n; i++) from[i] = new List<int>();
                for (int i = 0; i < n; i++)
                {
                    foreach (int j in all[i].to) if (j != i) from[j].Add(i); Even(i);
                    for (int k = 0; k < at[i].Length; k++) { long c = Key(at[i][k].Flat, 0, 0); if (!near.TryGetValue(c, out var l)) near[c] = l = new List<Spot>(); l.Add(new Spot(i, k)); }
                }
                for (int i = 0; i < n; i++) beside[i] = new[] { -1, 1 }.Select(side => Enumerable.Range(0, at[i].Length).Select(k => Beside(i, k, side)).ToArray()).ToArray();
            }

            public List<Stroke> All()
            {
                foreach (var p in Partings()) Leave(p);
                for (int i = 0; i < all.Count; i++) if (all[i].highway && !all[i].node) End(i);
                var seen = new HashSet<int>(); for (int i = 0; i < all.Count; i++) if (!all[i].node && !seen.Contains(i) && all[i].to.Any(j => all[j].node)) Junction(i, seen);
                return done;
            }

            // ---- lanes ----

            private static long Key(V p, int dx, int dz) => ((long)Math.Floor(p.x / kCell) + dx) * 1000003L + (long)Math.Floor(p.z / kCell) + dz;

            private void Even(int i)
            {
                var a = all[i].at; var far = new double[a.Length]; for (int k = 1; k < a.Length; k++) far[k] = far[k - 1] + (a[k].Flat - a[k - 1].Flat).Length;
                double length = far[a.Length - 1]; int n = Math.Max(1, (int)Math.Round(length / kStep)), q = 0; at[i] = new P[n + 1]; along[i] = new V[n + 1]; step[i] = length / n;
                for (int k = 0; k <= n; k++) { double s = length * k / n; while (q < a.Length - 2 && far[q + 1] < s) q++; double d = a.Length < 2 ? 0 : far[q + 1] - far[q]; at[i][k] = d < 1e-9 ? a[q] : Between(a[q], a[q + 1], (s - far[q]) / d); }
                for (int k = 0; k <= n; k++) along[i][k] = Unit(at[i][Math.Min(n, k + 1)].Flat - at[i][Math.Max(0, k - 1)].Flat);
            }

            /// <summary>The lane that lies right beside this one, with traffic the same way.</summary>
            private Spot Beside(int i, int k, int side)
            {
                var p = at[i][k]; V a = along[i][k], r = Right(a); var best = Spot.None; double least = 1e9;
                for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) if (near.TryGetValue(Key(p.Flat, dx, dz), out var l)) foreach (var o in l)
                {
                    if (o.lane == i || Math.Abs(at[o.lane][o.i].y - p.y) > kLevel || along[o.lane][o.i].Dot(a) < 0.95) continue; V to = at[o.lane][o.i].Flat - p.Flat; double ahead = Math.Abs(to.Dot(a)), aside = to.Dot(r) * side, gap = aside - (all[i].width + all[o.lane].width) / 2;
                    if (ahead > 0.75 * kStep || gap < -0.6 || gap > kApart || ahead + Math.Abs(gap) >= least) continue; least = ahead + Math.Abs(gap); best = o;
                }
                return best;
            }

            private Spot Next(Spot s, int side) => beside[s.lane][side < 0 ? 0 : 1][s.i];

            /// <summary>The lanes from here to one side, this one first.</summary>
            private List<Spot> Row(Spot s, int side) { var r = new List<Spot>(); for (; s.Is && r.Count < 12 && r.All(o => o.lane != s.lane); s = Next(s, side)) r.Add(s); return r; }

            /// <summary>Where this lane goes on. Where there are several ways: the leftmost (-1), the rightmost (1), or the straightest (0).</summary>
            private int Onward(int i, int side)
            {
                var to = all[i].to; if (to.Length == 0) return -1; if (to.Length == 1) return to[0]; int n = at[i].Length - 1; V r = Right(along[i][n]);
                Func<int, double> aside = j => { var e = Ahead(new Spot(j, 0), 20, 0, out _); return (at[e.lane][e.i].Flat - at[i][n].Flat).Dot(r); }; return to.OrderBy(j => side == 0 ? Math.Abs(aside(j)) : -side * aside(j)).ThenBy(j => j).First();
            }

            private Spot Ahead(Spot s, double metres, int side, out double gone)
            {
                gone = 0; for (int guard = 0; guard < 400; guard++)
                {
                    int n = at[s.lane].Length - 1, k = Math.Min(n - s.i, (int)Math.Ceiling((metres - gone) / Math.Max(0.1, step[s.lane]) - 1e-6)); if (k > 0) { gone += k * step[s.lane]; s.i += k; } if (gone >= metres - 1e-6 || s.i < n) return s;
                    int j = all[s.lane].to.Length > 1 && side == 0 ? all[s.lane].to.OrderBy(q => -along[q][at[q].Length - 1].Dot(along[s.lane][n])).First() : Onward(s.lane, side); if (j < 0) return s; s = new Spot(j, 0);
                }
                return s;
            }

            private double Gap(Spot a, Spot b) => (at[a.lane][a.i].Flat - at[b.lane][b.i].Flat).Length - (all[a.lane].width + all[b.lane].width) / 2;

            // ---- lanes that part ----

            /// <summary>Here the lanes a and what is left of it part from b and what is right of it. Both are the same lane where one lane has two ways.</summary>
            private sealed class Parting { public Spot a, b; public Spot[] after; }

            private List<Parting> Partings()
            {
                var r = new List<Parting>();
                for (int i = 0; i < all.Count; i++)
                {
                    if (!all[i].highway) continue; int n = at[i].Length - 1;
                    for (int k = 0; k <= n; k++)
                    {
                        var o = beside[i][1][k]; if (!o.Is || !all[o.lane].highway) continue; if (k < n && beside[i][1][k + 1].Is) continue;
                        if (Split(i, k, o)) continue; var a = new Spot(i, k); if (!Apart(a, o, 6)) continue; var after = After(a, o);
                        // Back to where the lines of the two part.
                        while (a.i > 0 && Gap(a, o) > 0.25 && Next(new Spot(a.lane, a.i - 1), 1).Is) { a.i--; o = Next(a, 1); } if (!r.Any(p => Close(p.a, a) && Close(p.b, o))) r.Add(new Parting { a = a, b = o, after = after });
                    }
                    if (all[i].to.Length < 2) continue; var ways = all[i].to.Where(j => all[j].highway).OrderBy(j => { var e = Ahead(new Spot(j, 0), 20, 0, out _); return (at[e.lane][e.i].Flat - at[i][n].Flat).Dot(Right(along[i][n])); }).ToList();
                    for (int w = 0; w + 1 < ways.Count; w++) { Spot a = new Spot(ways[w], 0), b = new Spot(ways[w + 1], 0), here = new Spot(i, n); if (Apart(a, b, 30)) r.Add(new Parting { a = here, b = here, after = After(a, b) }); }
                }
                return r;
            }

            /// <summary>The two have only just come out of the same lane, so that one is the place where they part.</summary>
            private bool Split(int i, int k, Spot o)
            {
                int first = k; while (first > 0 && beside[i][1][first - 1].lane == o.lane) first--; double together = (k - first) * step[i]; int start = beside[i][1][first].i; return first < 2 ? together < 10 && from[i].Any(p => from[o.lane].Contains(p)) : start > 1 && !beside[i][1][first - 1].Is && together < 30;
            }

            private bool Close(Spot a, Spot b) { P p = at[a.lane][a.i], q = at[b.lane][b.i]; return (p.Flat - q.Flat).Length < 6 && Math.Abs(p.y - q.y) < kLevel; }

            private Spot[] After(Spot a, Spot b) => new[] { Ahead(a, kAhead, 1, out _), Ahead(b, kAhead, -1, out _) };

            /// <summary>From here on the two go away from each other and don't come back, on a highway and not over a junction.</summary>
            private bool Apart(Spot a, Spot b, double same)
            {
                double touch = 0, last = -1e9; for (double s = 6; s <= 2 * kAhead; s += 6)
                {
                    var p = Ahead(a, s, 1, out double x); var q = Ahead(b, s, -1, out double y); if (Turn(p.lane) || Turn(q.lane)) return false; if (x < s - 1 || y < s - 1) return false;
                    double gap = Gap(p, q); if (gap > -0.6 && gap < kApart && Next(p, 1).Is) touch += 6; if (touch > same || gap < last - 0.5) return false; if (gap > kGone) return true; last = gap;
                }
                return false;
            }

            /// <summary>A way through a junction that turns.</summary>
            private bool Turn(int i) => all[i].node && Math.Abs(Bend(i)) > 25;
            /// <summary>How many degrees it bends to the right.</summary>
            private double Bend(int i) { double sum = 0; var a = along[i]; for (int k = 1; k < a.Length; k++) sum += Math.Atan2(a[k].Cross(a[k - 1]), a[k].Dot(a[k - 1])); return sum * 180 / Math.PI; }

            private int Wide(Spot s) => Row(s, -1).Count + Row(s, 1).Count - 1;
            private double Bent(Spot from, Spot to) => Math.Acos(Math.Max(-1, Math.Min(1, along[from.lane][from.i].Dot(along[to.lane][to.i]))));

            private void Leave(Parting p)
            {
                // The road that leaves is the slower one, or the narrower, or the one that bends, or the one on the outside.
                double va = all[p.after[0].lane].speed, vb = all[p.after[1].lane].speed; int na = Wide(p.after[0]), nb = Wide(p.after[1]); double ba = Bent(p.a, p.after[0]), bb = Bent(p.b, p.after[1]);
                bool right = va > 0 && vb > 0 && Math.Abs(va - vb) > 15 ? vb < va : na != nb ? nb < na : Math.Abs(ba - bb) > 0.05 ? bb > ba : !left; int out_ = right ? 1 : -1; bool one = p.a.lane == p.b.lane; int stay = right ? na : nb;
                List<Spot> main = Row(right ? p.a : p.b, -out_), exit = Row(right ? p.b : p.a, out_); var goes = Goes(main, exit); int turn = right ? kRight : kLeft; double length = 0;
                foreach (var s in exit.Skip(one ? 1 : 0))
                {
                    var way = Back(s, kFar, q => goes.TryGetValue(q, out int g) && g == kExit, q => Row(q, -out_).Skip(1).Any(o => goes.TryGetValue(o.lane, out int g) && (g & kMain) != 0)); length = Math.Max(length, way.Length); if (way.Length < look.least) continue;
                    string[] words = stay > 1 ? look.leave : look.turns; foreach (double d in Places(way.Length, look.first, look.every, 9, Long(turn, s.lane) + words.Length * 5 * look.letter)) Set(way, d, turn, words);
                    // Where the lane begins, the one beside it is told.
                    var start = way.Start; var next = Next(start, -out_); if (!look.before || !next.Is || way.Length > kFar - 20 || !goes.ContainsKey(next.lane)) continue; var other = Back(next, 80, q => all[q].to.All(j => goes.ContainsKey(j)), q => true); foreach (double d in new[] { 3, look.every }) Set(other, d, kStraight | turn, null);
                }
                if (one) { var way = Back(p.a, kFar, q => goes.TryGetValue(q, out int g) && g == (kMain | kExit), q => true); foreach (double d in Places(way.Length, look.first, look.every, 2, Long(kStraight | turn, p.a.lane))) Set(way, d, kStraight | turn, null); }
                else if (look.beside && exit.Count > 1) { var way = Back(main[0], length, q => goes.TryGetValue(q, out int g) && (g & kMain) != 0, q => true); foreach (double d in Places(way.Length, look.first, look.every, 9, Long(kStraight, main[0].lane))) Set(way, d, kStraight, null); }
                if (look.speeds && stay > 1) Speeds(right ? p.after[0] : p.after[1]);
            }

            /// <summary>Where the pieces before these lead: only on, only out, or both.</summary>
            private Dictionary<int, int> Goes(List<Spot> main, List<Spot> exit)
            {
                var r = new Dictionary<int, int>(); var far = new Dictionary<int, double>(); var fixed_ = new HashSet<int>(); var todo = new Queue<int>(); Action<Spot, int> set = (s, g) => { r.TryGetValue(s.lane, out int was); r[s.lane] = was | g; far[s.lane] = s.i * step[s.lane]; if (fixed_.Add(s.lane)) todo.Enqueue(s.lane); }; foreach (var s in main) set(s, kMain); foreach (var s in exit) set(s, kExit);
                for (int guard = 0; todo.Count > 0 && guard < 20000; guard++)
                {
                    int i = todo.Dequeue(); if (far[i] > kFar) continue;
                    foreach (int p in from[i])
                    {
                        if (fixed_.Contains(p)) continue; int g = all[p].to.Aggregate(0, (sum, j) => sum | (r.TryGetValue(j, out int x) ? x : kElse)); double d = far[i] + step[p] * (at[p].Length - 1); if (r.TryGetValue(p, out int old) && old == g) continue; if (!far.ContainsKey(p) || d < far[p]) far[p] = d; r[p] = g; todo.Enqueue(p);
                    }
                }
                return r;
            }

            // ---- lanes that end ----

            private void End(int i)
            {
                int n = at[i].Length - 1; var e = new Spot(i, n);
                foreach (int side in new[] { left ? 1 : -1, left ? -1 : 1 })
                {
                    var o = Next(e, side); if (!o.Is) continue; var on = Ahead(o, 40, 0, out double gone); if (gone < 39 || all[o.lane].to.Contains(i)) continue;
                    if (all[i].to.Length == 0 ? Begins(i) : !Merges(e, o)) continue;
                    var way = Back(e, kFar, q => all[q].to.Length == 1, q => Next(q, side).Is); if (way.Length < look.endLeast) return;
                    foreach (double d in Places(way.Length, look.endFirst, look.endEvery, look.ends, Long(kStraight, i))) Set(way, d, 0, null, side); return;
                }
            }

            /// <summary>Something goes on from here, although nobody has said so.</summary>
            private bool Begins(int i)
            {
                int n = at[i].Length - 1; var p = at[i][n]; for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) if (near.TryGetValue(Key(p.Flat, dx, dz), out var l) && l.Any(o => o.i == 0 && o.lane != i && Math.Abs(at[o.lane][0].y - p.y) < kLevel && (at[o.lane][0].Flat - p.Flat).Length < 2.5 && along[o.lane][0].Dot(along[i][n]) > 0.5)) return true; return false;
            }

            /// <summary>This lane goes over into the one beside it, and not the other way round.</summary>
            private bool Merges(Spot e, Spot o)
            {
                var p = Ahead(e, 40, 0, out _); var q = Ahead(o, 40, 0, out _); if ((at[p.lane][p.i].Flat - at[q.lane][q.i].Flat).Length > 1.5) return false; Func<Spot, Spot, double> aside = (a, b) => Math.Abs((at[b.lane][b.i].Flat - at[a.lane][a.i].Flat).Dot(Right(along[a.lane][a.i]))); return aside(e, p) > aside(o, q) + 1.5;
            }

            // ---- junctions ----

            private void Junction(int i, HashSet<int> seen)
            {
                var e = new Spot(i, at[i].Length - 1); var row = Row(e, -1).Concat(Row(e, 1).Skip(1)).Where(s => all[s.lane].to.Any(j => all[j].node) && (at[s.lane].Length - 1 - s.i) * step[s.lane] < 5).ToList(); foreach (var s in row) seen.Add(s.lane);
                Func<int, int> ways = q => all[q].to.Aggregate(0, (sum, j) => { double b = Bend(j); return sum | (Math.Abs(b) > 150 ? 0 : b > 25 ? kRight : b < -25 ? kLeft : kStraight); }); var goes = row.Select(s => ways(s.lane)).ToList(); if (row.Count < 2 || goes.All(g => g == goes[0])) return;
                for (int k = 0; k < row.Count; k++)
                {
                    int g = goes[k]; if (g == 0 || g == kStraight && !look.ahead) continue; bool one = g == kLeft || g == kRight; int lane = row[k].lane; var way = Back(new Spot(lane, at[lane].Length - 1), 150, q => all[q].to.Length == 1, q => true);
                    // The words stand before the arrow, but the first arrow of all stands before the words.
                    bool nearest = true; foreach (double d in Places(way.Length, look.stopFirst, look.stopEvery, look.stops, Long(g, lane))) { Set(way, d, g, one && nearest ? look.turns : null); nearest = false; }
                }
            }

            // ---- signs along a lane ----

            /// <summary>A lane from some place back to where the traffic comes from.</summary>
            private sealed class Way { public readonly List<Spot> spots = new List<Spot>(); public readonly List<double> far = new List<double>(); public double Length => far.Count == 0 ? 0 : far[far.Count - 1]; public Spot Start => spots[spots.Count - 1]; }

            /// <summary>go: whether the piece before may be used. here: what has to be so all the way; it may fail for a few metres, where pieces meet.</summary>
            private Way Back(Spot s, double most, Func<int, bool> go, Func<Spot, bool> here)
            {
                var w = new Way(); double far = 0, bad = 0; int good = 0; var been = new HashSet<int>();
                while (been.Add(s.lane))
                {
                    for (; s.i >= 0; s.i--)
                    {
                        w.spots.Add(s); w.far.Add(far); if (here(s)) { bad = 0; good = w.spots.Count; } else if ((bad += step[s.lane]) > 8 || far > most) goto end; if (far > most) goto end; if (s.i > 0) far += step[s.lane];
                    }
                    int here_ = s.lane, p = from[here_].Where(go).OrderBy(q => -along[q][at[q].Length - 1].Dot(along[here_][0])).ThenBy(q => (at[q][at[q].Length - 1].Flat - at[here_][0].Flat).Length).Concat(new[] { -1 }).First(); if (p < 0) break; s = new Spot(p, at[p].Length - 1);
                }
                end: w.spots.RemoveRange(good, w.spots.Count - good); w.far.RemoveRange(good, w.far.Count - good); if (good == 0) { w.spots.Add(s); w.far.Add(0); } return w;
            }

            /// <summary>Where the tips of the arrows go. A lane that is too short for the usual distance gets the second one as far back as it can.</summary>
            private static IEnumerable<double> Places(double length, double first, double every, int most, double size)
            {
                double last = length - size - kRoom; if (last < first) { if (last > 3) yield return last; yield break; }
                int n = Math.Min(most, 1 + (int)((last - first) / every)); for (int k = 0; k < n; k++) yield return first + k * every; if (n == 1 && most > 1 && last - first > Math.Max(20, size + 15)) yield return last;
            }

            private double Long(int turn, int lane)
            {
                double v = all[lane].speed > 0 ? all[lane].speed : all[lane].highway ? 110 : 50, r = 0; for (int k = 0; k < look.size.Length; k += 2) if (v >= look.size[k]) r = look.size[k + 1]; return r * (turn == kStraight ? 1 : turn == kLeft || turn == kRight ? look.turn : turn == 0 ? 0.95 : look.both);
            }

            /// <summary>An arrow with its tip so far before the end of the way, and the words that the driver meets before it. Turn 0: this lane ends, go to that side.</summary>
            private void Set(Way way, double tip, int turn, string[] words, int side = 0)
            {
                double length = Long(turn, way.spots[0].lane); var parts = turn == 0 ? Shapes.Slant(length, look.slant * length / 5.5, look.bent, look.head * 0.85, side) : Shapes.Arrow(length, look.head, turn); if (!Put(way, tip, length, parts, Rule.Arrow, false) || words == null) return;
                double d = tip + length; foreach (string word in words.Reverse()) { d += 4 * look.letter; if (!Put(way, d, look.letter, Shapes.Word(word, look.letter), Rule.Word, false)) return; d += look.letter; }
            }

            private void Speeds(Spot s)
            {
                foreach (var o in Row(s, -1).Concat(Row(s, 1).Skip(1)))
                {
                    double v = all[o.lane].speed; if (v < 60 || !all[o.lane].highway) continue; var way = Back(o, 40, q => all[q].highway, q => true); Put(way, 4, look.letter, Shapes.Word(((int)Math.Round(v / 10) * 10).ToString(), look.letter), Rule.Word, true);
                }
            }

            /// <summary>Lays strokes onto the lane, bent as it bends, if there is room. Rather a little further back than over the end of a road.</summary>
            private bool Put(Way way, double tip, double length, List<Shapes.Line> parts, Rule rule, bool yellow)
            {
                Func<double, Spot> spot = d => { int k = way.far.BinarySearch(d); if (k < 0) k = ~k; return way.spots[Math.Min(way.spots.Count - 1, k)]; };
                foreach (double more in new[] { 0.0, 3, 6, 9, 12, -1 })
                {
                    double end = tip + Math.Max(0, more); if (end + length > way.Length) continue; var a = spot(end); var b = spot(end + length); if (more >= 0 && (all[a.lane].road != all[b.lane].road || a.lane != b.lane && (all[a.lane].node || all[b.lane].node))) continue;
                    var under = way.spots.Where((s, k) => way.far[k] > end - 2 && way.far[k] < end + length + 2).ToList(); if (under.Any(Taken)) return false; foreach (var s in under) { long c = Key(at[s.lane][s.i].Flat, 0, 0); if (!taken.TryGetValue(c, out var l)) taken[c] = l = new List<Spot>(); l.Add(s); }
                    double room = under.Min(s => all[s.lane].width) / 2 - kOff, most = parts.Max(p => p.at.Max(q => Math.Abs(q.x)) + p.wide / 2), squeeze = Math.Min(1, room / most);
                    foreach (var p in parts)
                    {
                        var pts = new List<P>(); for (int k = 0; k + 1 < p.at.Length; k++) { V u = p.at[k], v = p.at[k + 1]; int n = Math.Max(1, (int)Math.Ceiling(Math.Abs(v.z - u.z) / 1.5)); for (int q = k == 0 ? 0 : 1; q <= n; q++) { V x = u + (v - u) * (q / (double)n); pts.Add(At(way, end + length - x.z, x.x * squeeze)); } }
                        done.Add(new Stroke { at = pts.ToArray(), wide = p.wide, yellow = yellow, rule = rule, road = all[spot(end + length - p.at.Average(q => q.z)).lane].road });
                    }
                    return true;
                }
                return false;
            }

            /// <summary>Another sign lies here, on this lane or on one that lies over it.</summary>
            private bool Taken(Spot s)
            {
                var p = at[s.lane][s.i]; for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) if (taken.TryGetValue(Key(p.Flat, dx, dz), out var l) && l.Any(o => Math.Abs(at[o.lane][o.i].y - p.y) < kLevel && Near(s, o))) return true; return false;
            }
            private bool Near(Spot s, Spot o) { V d = at[o.lane][o.i].Flat - at[s.lane][s.i].Flat, a = along[s.lane][s.i]; return Math.Abs(d.Dot(a)) < 2 && Math.Abs(d.Dot(Right(a))) < all[s.lane].width * 0.7; }

            private P At(Way way, double back, double aside)
            {
                int k = way.far.BinarySearch(back); if (k < 0) k = ~k; k = Math.Max(1, Math.Min(way.far.Count - 1, k)); while (k < way.far.Count - 1 && way.far[k] - way.far[k - 1] < 1e-6) k++; double d = way.far[k] - way.far[k - 1], t = d < 1e-6 ? 0 : Math.Max(0, Math.Min(1, (back - way.far[k - 1]) / d)); Spot a = way.spots[k - 1], b = way.spots[k];
                var p = Between(at[a.lane][a.i], at[b.lane][b.i], t); return new P(p.Flat + Right(Unit(along[a.lane][a.i] * (1 - t) + along[b.lane][b.i] * t)) * aside, p.y);
            }
        }

        /// <summary>
        /// Arrows and letters as thick lines, seen from above: x metres to the right of the middle of the lane, z metres along it from the end that the driver meets first. A line has the same width
        /// all the way and square ends, so a pointed head is put together from a few that lie over each other.
        /// </summary>
        internal static class Shapes
        {
            internal struct Line { public V[] at; public double wide; }
            private static Line Thick(double wide, params V[] at) => new Line { at = at, wide = wide };

            /// <summary>An arrow of this length. turn: which of its heads it has; head: how much of it the one ahead takes.</summary>
            public static List<Line> Arrow(double length, double head, int turn)
            {
                double w = Stem(length), b = 0.3 + length * 0.04, side = 0.5 + length * 0.035, tall = length * 0.18; bool on = (turn & kStraight) != 0, l = (turn & kLeft) != 0, r = (turn & kRight) != 0; var all = new List<Line>(); double reach = 0.33 + length * 0.03 + (on ? 0.12 : 0);
                // The heads to the side sit lower where one goes ahead too.
                double middle = on ? length * (1 - head) - tall - 0.1 : length - tall, bend = Math.Min(middle - 0.2, length * 0.3), x = on || l == r ? 0 : (r ? -1 : 1) * (reach + side - w / 2) / 2;
                all.Add(Thick(w, new V(x, 0), new V(x, on ? length - w / 4 * length * head / b : middle - bend + 0.05))); if (on) all.AddRange(Point(new V(x, length), new V(0, 1), b, length * head, w));
                foreach (int s in new[] { -1, 1 })
                {
                    if (!(s < 0 ? l : r)) continue; double foot = x + s * reach; all.Add(Thick(w, Curve(new V(x, middle - bend), new V(x, middle - bend * 0.25), new V(foot + s * w / 2, middle)))); all.AddRange(Triangle(new V(foot + s * side, middle), new V(foot, middle + tall), new V(foot, middle - tall), !on));
                }
                return all;
            }

            /// <summary>The arrow in a lane that ends: it leads to that side.</summary>
            public static List<Line> Slant(double length, double aside, double bent, double head, int side)
            {
                double w = Stem(length), b = 0.3 + length * 0.04, h = length * head; V tip = new V(side * (aside / 2 - 0.1), length), knee = new V(-side * aside / 2, length * bent); if (bent == 0) knee = new V(-side * (aside / 2 - 0.1), 0); V go = Unit(tip - knee); var all = new List<Line>();
                if (bent > 0) all.Add(Thick(w, new V(knee.x, 0), knee + new V(0, w / 3))); all.Add(Thick(w, knee, tip - go * (w / 4 * h / b))); all.AddRange(Point(tip, go, b, h, w)); return all;
            }

            private static double Stem(double length) => 0.11 + length * 0.014;

            private static V[] Curve(V a, V b, V c) => Enumerable.Range(0, 7).Select(i => { double t = i / 6.0; return a * ((1 - t) * (1 - t)) + b * (2 * t * (1 - t)) + c * (t * t); }).ToArray();

            /// <summary>A long head, b to each side and h long, around a stem of width w that reaches almost to its tip: one line along each side, and a block between their lower ends.</summary>
            private static IEnumerable<Line> Point(V tip, V go, double b, double h, double w)
            {
                double l = Math.Sqrt(b * b + h * h), t = (b - w / 2) / 2 * h / l, c = b - t * l / h, cut = t * (h * h - b * b) / (2 * b * h) * 0.8, up = t * b / l * 0.5; V right = Right(go); Func<double, double, V> at = (x, down) => tip + right * x - go * down;
                foreach (int s in new[] { -1, 1 }) { V edge = Unit(at(s * b, h) - tip), inward = (at(0, h) - at(s * b, h)) * (h / l / b) - go * (b / l); inward = Unit(inward); yield return Thick(t, tip + edge * cut + inward * (t / 2), tip + edge * (l - up) + inward * (t / 2)); }
                yield return Thick(2 * c, at(0, c * h / b), at(0, h));
            }

            /// <summary>Any head: a line along each of its sides, and one in the hole between them where it is large. Each line ends a little before the corner, so that its square end hardly sticks out.</summary>
            private static IEnumerable<Line> Triangle(V a, V b, V c, bool fine)
            {
                double ab = (a - b).Length, bc = (b - c).Length, ca = (c - a).Length, r = Math.Abs((b - a).Cross(c - a)) / (ab + bc + ca), t = r * (fine ? 0.72 : 1.2); var p = new[] { a, b, c };
                for (int i = 0; i < 3; i++)
                {
                    V u = p[i], v = p[(i + 1) % 3], o = p[(i + 2) % 3], go = Unit(v - u), inward = Right(go); if (inward.Dot(o - u) < 0) inward = inward * -1; Func<V, V, double> cut = (q, to) => { double cos = Unit(to - q).Dot(Unit(o - q)), tan = Math.Sqrt(1 - cos * cos) / cos; return tan > 0 ? Math.Min(0.7 * t / tan, (v - u).Length / 3) : 0; };
                    yield return Thick(t, u + go * cut(u, v) + inward * (t / 2), v - go * cut(v, u) + inward * (t / 2));
                }
                if (fine) { V m = (a * bc + b * ca + c * ab) * (1 / (ab + bc + ca)), go = Unit(c - b); yield return Thick(r * 0.8, m - go * (bc * 0.13), m + go * (bc * 0.13)); }
            }

            // ---- letters ----

            /// <summary>Straight lines of each letter in a box from 0,0 to 4,6: x and z of both ends, one digit each.</summary>
            private static readonly Dictionary<char, string> kLetters = new Dictionary<char, string>
            {
                ['A'] = "0026 2640 1232", ['B'] = "0006 0636 0333 0030 4045", ['C'] = "0006 0040 0646", ['D'] = "0006 0636 4145 3000", ['E'] = "0006 0040 0333 0646", ['F'] = "0006 0333 0646", ['G'] = "0006 0040 0646 4043 4323", ['H'] = "0006 4046 0343", ['I'] = "2026",
                ['J'] = "4046 0040 0002", ['K'] = "0006 0246 1440", ['L'] = "0006 0040", ['M'] = "0006 4046 0622 2246", ['N'] = "0006 4046 0640", ['O'] = "0006 4046 0040 0646", ['P'] = "0006 0646 4643 4303", ['Q'] = "0006 4046 0040 0646 2240", ['R'] = "0006 0646 4643 4303 2340",
                ['S'] = "0040 4043 4303 0306 0646", ['T'] = "2026 0646", ['U'] = "0006 4046 0040", ['V'] = "0620 2046", ['W'] = "0610 1024 2430 3046", ['X'] = "0046 0640", ['Y'] = "2023 2306 2346", ['Z'] = "0040 0046 0646",
                ['0'] = "0006 4046 0040 0646", ['1'] = "2026 2614", ['2'] = "0040 0003 0343 4346 4606", ['3'] = "4046 0040 1343 0646", ['4'] = "3036 3602 0242", ['5'] = "0040 4043 4303 0306 0646", ['6'] = "0006 0040 4043 4303 0646", ['7'] = "0646 4610", ['8'] = "0006 4046 0040 0343 0646", ['9'] = "4046 0040 0343 0306 0646"
            };

            /// <summary>A word in letters of this height, stretched along the road as the driver sees it from far away. Lines across the road are thicker for the same reason.</summary>
            public static List<Line> Word(string word, double high)
            {
                const double kWide = 0.44, kGap = 0.18, kThick = 0.13; double cross = Math.Min(0.4, high * 0.12); var all = new List<Line>(); Func<char, double> wide = c => c == 'I' ? kThick : c == '1' ? kWide * 0.7 : kWide; double x = -(word.Sum(wide) + kGap * (word.Length - 1)) / 2;
                foreach (char c in word)
                {
                    double w = wide(c), shift = c == 'I' ? w / 2 : 0; foreach (string s in kLetters[c].Split(' '))
                    {
                        bool flat = s[1] == s[3]; Func<int, V> at = k => new V(x + (c == 'I' ? shift : kThick / 2 + (s[k] - '0') / 4.0 * (w - kThick)), cross / 2 + (s[k + 1] - '0') / 6.0 * (high - cross)); V a = at(0), b = at(2);
                        // The ends reach to the border of the letter.
                        if (flat) { double sign = Math.Sign(b.x - a.x); a.x -= sign * kThick / 2; b.x += sign * kThick / 2; } else if (s[0] == s[2]) { double sign = Math.Sign(b.z - a.z); a.z -= sign * cross / 2; b.z += sign * cross / 2; } else { V go = Unit(b - a) * (cross / 2); a = a - go; b = b + go; }
                        all.Add(Thick(flat ? cross : kThick, a, b));
                    }
                    x += w + kGap;
                }
                return all;
            }
        }
    }
}
