using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// How far lanes are moved to the side, so that a ramp leaves and joins in a softer curve. Where a lane bends at a junction, the way through the junction and the pieces before and behind
    /// it get the evenest curve that keeps the rules: lanes come no closer to each other, stay side by side for as long as the game had them so, and stay on the road. Lanes that run straight
    /// on do not move. What a joint gives depends on nothing but the lanes near it. Knows nothing of the game; docs/painting.md says what was read there.
    /// </summary>
    internal static class Easing
    {
        /// <summary>How far a place where a piece begins or ends may move, metres. 0: the game's places stay, and only what lies between them moves. The game itself would stand up to half a lane.</summary>
        internal const double kAtEnds = 0;

        /// <summary>The most that any place moves. The road has 2 m beside its outer lanes. Less than kTiny is not worth it.</summary>
        internal const double kMost = 1, kTiny = 0.1;
        /// <summary>Up to this gap two lanes lie side by side, as in Painter: so long cars can change over, and the line between them is dashed.</summary>
        internal const double kTouch = 0.45;
        /// <summary>On a highway the game forbids changing lanes where a piece bends more than this (its radius is under 115 m). A piece that was flatter stays flatter.</summary>
        internal const double kPassing = Math.PI / 360;
        /// <summary>So far the change reaches at least on each side of a joint, if the road is as long. It ends where a piece ends, because the game holds a piece as one curve.</summary>
        private const double kReach = 30;
        /// <summary>A way through a junction that turns less has no bend to soften, and one that turns more is a street corner. Radians.</summary>
        private const double kLeast = 0.05, kCorner = 0.6;
        private const double kLevel = 2.5;
        /// <summary>Two lanes that lie over each other by more than this are just parting or meeting, and not beside each other. And what is left of a gap for what the sums don't see.</summary>
        private const double kInside = -0.3, kSpare = 0.03;

        /// <summary>
        /// For each lane that moves, how many metres to the right each of its places goes. Lanes that stay are not in it. The same on both sides of the road, so left changes nothing. The list has to
        /// have the whole joint: the lanes on both sides of it for 30 m and up to where that piece ends, and all lanes beside them.
        /// </summary>
        public static Dictionary<LanePiece, double[]> Of(IList<LanePiece> lanes, bool left) => Of(lanes, kAtEnds);

        internal static Dictionary<LanePiece, double[]> Of(IList<LanePiece> lanes, double atEnds)
        {
            Lanes.Link(lanes); var r = new Dictionary<LanePiece, double[]>(); var from = new int[lanes.Count]; var before = new int[lanes.Count]; for (int i = 0; i < lanes.Count; i++) foreach (int j in lanes[i].to) { from[j]++; before[j] = i; }
            var ways = new List<Way>();
            for (int i = 0; i < lanes.Count; i++)
            {
                var l = lanes[i]; if (!l.node || !l.highway || l.stops || l.yields || l.at.Length < 3 || from[i] != 1 || l.to.Length != 1 || Length(l.at) < 5) continue; int a = before[i], b = l.to[0]; if (lanes[a].node || lanes[b].node || !lanes[a].highway || !lanes[b].highway) continue;
                double turn = Math.Abs(Turn(l.at)); if (turn < kLeast || turn > kCorner) continue; ways.Add(new Way { lane = i, a = a, b = b, fixedA = lanes[a].to.Length > 1, fixedB = from[b] > 1 });
            }
            // Lanes that go the same way through a junction move together. Each only takes half of the room to a lane that may move as well.
            var groups = ways.GroupBy(w => new { node = lanes[w.lane].road, a = lanes[w.a].road, b = lanes[w.b].road, right = Turn(lanes[w.lane].at) > 0 }).Select(g => g.Select(w => Path(lanes, from, before, w, atEnds)).ToList()).ToList(); var moving = new HashSet<LanePiece>(groups.SelectMany(g => g).SelectMany(t => t.pieces).Select(p => p.lane));
            foreach (var all in groups)
            {
                var given = Soften(lanes, all, atEnds, moving); if (given == null) continue;
                foreach (var m in given) { if (!r.TryGetValue(m.Key, out var was)) r[m.Key] = m.Value; else for (int i = 0; i < was.Length; i++) was[i] += m.Value[i]; }
            }
            return r;
        }

        /// <summary>The places of a lane after they are moved.</summary>
        internal static P[] Moved(P[] at, double[] aside)
        {
            int n = at.Length - 1; return at.Select((p, i) => { V along = n > 1 && i == 0 ? (at[1].Flat - at[0].Flat) * 4 - (at[2].Flat - at[0].Flat) : n > 1 && i == n ? (at[n].Flat - at[n - 1].Flat) * 4 - (at[n].Flat - at[n - 2].Flat) : at[Math.Min(n, i + 1)].Flat - at[Math.Max(0, i - 1)].Flat; double l = along.Length; return l < 1e-9 ? p : new P(p.Flat + new V(along.z, -along.x) * (aside[i] / l), p.y); }).ToArray();
        }

        /// <summary>A lane's curve after it is moved, as the one curve that the game can hold. at and aside: its places, and what Of says for them. off: the most that a place lies beside the curve.</summary>
        internal static Curved Bent(P[] at, double[] aside, out double off)
        {
            // Its directions at its ends are worked out, not fitted, so that the next piece runs on from it without a kink.
            var moved = Moved(at, aside); int n = at.Length - 1; if (n < 3) return Fit(moved, out off); var was = Fit(at, out _);
            Func<bool, V> way = end => { V along = was.Along(end ? 1 : 0), right = new V(along.z, -along.x); int k = end ? n : 0; return along * (1 - Bend(was, end ? 1 : 0) * aside[k]) + right * Slope(at, aside, end); }; return Fit(moved, out off, new[] { way(false), way(true) });
        }

        /// <summary>How fast the move grows at an end, for each metre along the lane: from the four places next to it, as a move is made of cubes.</summary>
        private static double Slope(P[] at, double[] aside, bool end)
        {
            int n = at.Length - 1, sign = end ? -1 : 1; var s = new double[4]; Func<int, int> k = i => end ? n - i : i; for (int i = 1; i < 4; i++) s[i] = s[i - 1] + sign * (at[k(i)].Flat - at[k(i - 1)].Flat).Length;
            double r = 0; for (int i = 1; i < 4; i++) { double part = 1 / s[i]; for (int j = 1; j < 4; j++) if (j != i) part *= s[j] / (s[j] - s[i]); r += part * (aside[k(i)] - aside[k(0)]); } return r;
        }

        /// <summary>The curve that comes nearest to these places. It begins and ends exactly at the first and the last, and there runs the two ways that are given, if any.</summary>
        internal static Curved Fit(P[] at, out double off, V[] ways = null)
        {
            int n = at.Length - 1; P a = at[0], d = at[n]; var t = new double[n + 1]; for (int i = 1; i <= n; i++) t[i] = t[i - 1] + (at[i].Flat - at[i - 1].Flat).Length; double all = Math.Max(1e-9, t[n]); for (int i = 0; i <= n; i++) t[i] /= all;
            Curved c = Line(a, d); if (n < 3) { off = Off(c, at, t); return c; } V u0 = new V(0, 0), u1 = u0; if (ways != null) { u0 = ways[0] * (1 / ways[0].Length); u1 = ways[1] * (1 / ways[1].Length); }
            for (int round = 0; round < 60; round++)
            {
                double bb = 0, bc = 0, cc = 0, p0 = 0, p1 = 0; V pb = new V(0, 0), pc = pb; double yb = 0, yc = 0;
                for (int i = 1; i < n; i++)
                {
                    double s = t[i], u = 1 - s, b = 3 * u * u * s, k = 3 * u * s * s; V rest = at[i].Flat - a.Flat * (u * u * u) - d.Flat * (s * s * s); double y = at[i].y - a.y * (u * u * u) - d.y * (s * s * s);
                    bb += b * b; bc += b * k; cc += k * k; pb += rest * b; pc += rest * k; yb += y * b; yc += y * k; if (ways == null) continue; rest = rest - a.Flat * b - d.Flat * k; p0 += rest.Dot(u0) * b; p1 -= rest.Dot(u1) * k;
                }
                double det = bb * cc - bc * bc; if (det < 1e-9) break; V vb = (pb * cc - pc * bc) * (1 / det), vc = (pc * bb - pb * bc) * (1 / det);
                if (ways != null) { double cross = -bc * u0.Dot(u1), both = bb * cc - cross * cross; if (both < 1e-9) break; vb = a.Flat + u0 * Math.Max(0.01, (p0 * cc - p1 * cross) / both); vc = d.Flat - u1 * Math.Max(0.01, (p1 * bb - p0 * cross) / both); }
                c = new Curved(a, new P(vb, (yb * cc - yc * bc) / det), new P(vc, (yc * bb - yb * bc) / det), d);
                for (int i = 1; i < n; i++) { V v = Speed(c, t[i]); t[i] = Math.Max(0, Math.Min(1, t[i] + (at[i].Flat - c.At(t[i]).Flat).Dot(v) / Math.Max(1e-9, v.Dot(v)))); } // the place on the curve beside this one
            }
            off = Off(c, at, t); return c;
        }

        /// <summary>How much a curve bends at a place, 1 / radius. Above 0 to the right.</summary>
        internal static double Bend(Curved c, double t) { V v = Speed(c, t), w = ((c.c.Flat - c.b.Flat * 2 + c.a.Flat) * (1 - t) + (c.d.Flat - c.c.Flat * 2 + c.b.Flat) * t) * 6; double l = v.Length; return l < 1e-6 ? 0 : -v.Cross(w) / (l * l * l); }

        /// <summary>How much the game takes a piece to bend: the most that its direction changes on a quarter of it, for each metre straight across.</summary>
        internal static double Curviness(Curved c) => Enumerable.Range(0, 4).Max(i => { double cos = Math.Max(-1, Math.Min(1, c.Along(i / 4.0).Dot(c.Along((i + 1) / 4.0)))); return 2 * Math.Sin(Math.Acos(cos) / 2) / Math.Max(1e-6, (c.At((i + 1) / 4.0).Flat - c.At(i / 4.0).Flat).Length); });

        private static V Speed(Curved c, double t) { double u = 1 - t; return ((c.b.Flat - c.a.Flat) * (u * u) + (c.c.Flat - c.b.Flat) * (2 * u * t) + (c.d.Flat - c.c.Flat) * (t * t)) * 3; }
        private static Curved Line(P a, P d) { V v = (d.Flat - a.Flat) * (1 / 3.0); double y = (d.y - a.y) / 3; return new Curved(a, new P(a.Flat + v, a.y + y), new P(d.Flat - v, d.y - y), d); }
        private static double Off(Curved c, P[] at, double[] t) => at.Select((p, i) => (c.At(t[i]).Flat - p.Flat).Length).Max();
        private static double Length(P[] at) { double r = 0; for (int i = 1; i < at.Length; i++) r += (at[i].Flat - at[i - 1].Flat).Length; return r; }
        /// <summary>From its first direction to its last, to the right.</summary>
        private static double Turn(P[] at) { int n = at.Length - 1; V a = at[1].Flat - at[0].Flat, b = at[n].Flat - at[n - 1].Flat; return -Math.Atan2(a.Cross(b), a.Dot(b)); }

        // ---- one joint ----

        /// <summary>A way through a junction, the lanes before and behind it, and whether those stay because another way uses them too.</summary>
        private sealed class Way { public int lane, a, b; public bool fixedA, fixedB; }

        /// <summary>One piece of the path that is softened: where it begins on the path, and its curve. part: -1 before the junction, 0 the way through it, 1 behind.</summary>
        private sealed class Piece { public LanePiece lane; public Curved curve; public double from, length; public int part; }

        /// <summary>A path with the pieces that move, and how long the part before and the part behind is.</summary>
        private sealed class Course { public readonly List<Piece> pieces = new List<Piece>(); public double before, way, behind; public bool fixedA, fixedB; }

        private static Course Path(IList<LanePiece> lanes, int[] from, int[] before, Way w, double atEnds)
        {
            var t = new Course { fixedA = w.fixedA, fixedB = w.fixedB }; var ahead = new List<int> { w.a }; var behind = new List<int> { w.b }; Func<int, bool> even = i => lanes[i].highway && Math.Abs(Turn(lanes[i].at)) < kLeast;
            // Past a junction where the lane runs straight on, but only if places there may move.
            if (atEnds > 0)
            {
                for (int i = w.a; ahead.Sum(j => Length(lanes[j].at)) < kReach && from[i] == 1 && lanes[before[i]].to.Length == 1 && even(before[i]);) ahead.Add(i = before[i]);
                for (int i = w.b; behind.Sum(j => Length(lanes[j].at)) < kReach && lanes[i].to.Length == 1 && from[lanes[i].to[0]] == 1 && even(lanes[i].to[0]);) behind.Add(i = lanes[i].to[0]);
            }
            ahead.Reverse(); double at = 0; Action<int, int> add = (i, part) => { var c = Fit(lanes[i].at, out _); double l = c.Length; t.pieces.Add(new Piece { lane = lanes[i], curve = c, from = at, length = l, part = part }); at += l; };
            foreach (int i in ahead) add(i, -1); t.before = at; add(w.lane, 0); t.way = at - t.before; foreach (int i in behind) add(i, 1); t.behind = at - t.before - t.way; return t;
        }

        /// <summary>
        /// The six things that shape the change: how far to the side the way through the junction begins, how much it turns there, the same at its end, and how far along the road the curve
        /// keeps its first and its last direction. All that moves follows from them and is a curve that the game can hold.
        /// </summary>
        private const int kShape = 6;
        /// <summary>The seventh is the most that the path bends anywhere, which is what is to become small.</summary>
        private const int kAll = kShape + 1, kTop = kShape;

        /// <summary>How far each of the six moves the place that lies this part of a piece's length from its beginning, for 1 of it.</summary>
        private static void Shape(Course t, Piece p, double u, double[] to)
        {
            Array.Clear(to, 0, kAll); double s = p.from + u * p.length;
            if (p.part < 0) { double L = t.before, x = s / L; to[0] = x * x * (3 - 2 * x); to[1] = L * x * x * (x - 1); }
            else if (p.part > 0) { double L = t.behind, x = 1 - (s - t.before - t.way) / L; to[2] = x * x * (3 - 2 * x); to[3] = -L * x * x * (x - 1); }
            else
            {
                double L = t.way, v = 1 - u; to[0] = v * v * (3 - 2 * v); to[1] = L * u * v * v; to[2] = u * u * (3 - 2 * u); to[3] = -L * u * u * v;
                V first = p.curve.Along(0), last = p.curve.Along(1), here = p.curve.Along(u); V right = new V(here.z, -here.x); to[4] = L * v * v * u * first.Dot(right); to[5] = -L * v * u * u * last.Dot(right);
            }
        }

        private static double Times(double[] a, double[] x) { double r = 0; for (int i = 0; i < kAll; i++) r += a[i] * x[i]; return r; }

        /// <summary>Something that has to hold: that much, and for 1 of each of the six so much more, is not below 0.</summary>
        private struct Limit { public double have; public double[] more; }

        private static Dictionary<LanePiece, double[]> Soften(IList<LanePiece> lanes, List<Course> all, double atEnds, HashSet<LanePiece> moving)
        {
            var wish = new List<Limit>(); var limits = new List<Limit>(); var free = new bool[kAll]; free[kTop] = true; bool a = all.All(t => !t.fixedA), b = all.All(t => !t.fixedB); free[0] = a && atEnds > 0; free[1] = a; free[2] = b && atEnds > 0; free[3] = b; free[4] = free[5] = true;
            var own = new HashSet<LanePiece>(all.SelectMany(t => t.pieces.Select(p => p.lane))); const double h = 0.01;
            foreach (var t in all)
            {
                double most = Most(t.pieces.First(p => p.part == 0).curve), was = double.NaN; double[] wasMore = null; var near = Near(lanes, own, t); double right = Math.Sign(Turn(t.pieces.First(p => p.part == 0).lane.at));
                foreach (var p in t.pieces)
                {
                    int n = Math.Max(4, (int)Math.Ceiling(p.length / (p.part == 0 ? 0.5 : 1.5))); double step = p.length / n;
                    for (int i = 0; i <= n; i++)
                    {
                        double u = i / (double)n, on = Place(p, u); double[] m = new double[kAll], lo = new double[kAll], hi = new double[kAll]; Shape(t, p, u, m); Shape(t, p, u - h, lo); Shape(t, p, u + h, hi);
                        // No place may bend more than the seventh says, unless it did so before: a ramp may be tighter further on.
                        double bend = Bend(p.curve, on); var more = new double[kAll]; for (int k = 0; k < kAll; k++) more[k] = (lo[k] - 2 * m[k] + hi[k]) / (h * h * p.length * p.length);
                        foreach (int way in new[] { -1, 1 }) { var top = more.Select(x => -way * x).ToArray(); top[kTop] = 1; limits.Add(Scaled(Math.Max(0, Math.Abs(bend) - most) - way * bend, top, kBends)); }
                        double heavy = Math.Sqrt(kEven * step * (i == 0 || i == n ? 0.5 : 1)); wish.Add(Scaled(bend, more, heavy)); if (wasMore != null) wish.Add(Scaled(bend - was, more.Select((x, k) => x - wasMore[k]).ToArray(), kLeap)); was = bend; wasMore = more;
                        limits.Add(Scaled(Math.Max(0, bend * right) + kBack, more.Select(x => x * right).ToArray(), kBends)); limits.Add(new Limit { have = kMost - kSpare, more = m }); limits.Add(new Limit { have = kMost - kSpare, more = m.Select(x => -x).ToArray() });
                        foreach (int side in new[] { -1, 1 })
                        {
                            double gap = Gap(near, p.curve, p.lane.width, on, side, out var other); if (gap < kInside || gap > 4) continue; double share = moving.Contains(other) ? 0.5 : 1;
                            limits.Add(new Limit { have = Math.Max(0, gap) * share, more = m.Select(x => -side * x).ToArray() }); if (gap <= kTouch) limits.Add(new Limit { have = Math.Max(0, kTouch - kSpare - gap) * share, more = m.Select(x => side * x).ToArray() });
                        }
                    }
                }
            }
            for (int e = 0; e < kShape; e++) if (free[e] && e != 1 && e != 3) foreach (int way in new[] { -1, 1 }) { var m = new double[kAll]; m[e] = way; limits.Add(new Limit { have = e < 4 ? atEnds : kPull, more = m }); }
            { var m = new double[kAll]; m[kTop] = Math.Sqrt(kLength); wish.Add(new Limit { more = m }); }
            var x0 = Least(wish, limits, free);
            // The sums above take small turns as straight. What comes out is measured, and if it breaks a rule, a part of it may not.
            foreach (double part in new[] { 1, 0.85, 0.7, 0.5, 0.3 }) { var r = Whole(lanes, all, own, x0.Select(x => x * part).ToArray()); if (r != null) return r; }
            return null;
        }

        /// <summary>What counts beside the tightest place: how much the rest bends, and leaps in it from one place to the next. As metres of road that bend as much as the tightest place.</summary>
        private const double kLength = 40, kEven = 0.1, kLeap = 1.5;
        private static double Most(Curved c) => Enumerable.Range(0, 33).Max(i => Math.Abs(Bend(c, i / 32.0)));

        /// <summary>A lane may bend this much the other way before or behind a ramp's curve (a radius of 500 m, which nobody sees). More would be a wiggle.</summary>
        private const double kBack = 0.002;
        /// <summary>How much the ends of a way may be drawn out or in along the road, as a part of its length and times 3. Beyond that the sums are no longer right.</summary>
        private const double kPull = 0.4;

        private static Limit Scaled(double have, double[] more, double by) => new Limit { have = have * by, more = more.Select(x => x * by).ToArray() };

        /// <summary>What each lane gets, or null when it would break a rule or is not worth it.</summary>
        private static Dictionary<LanePiece, double[]> Whole(IList<LanePiece> lanes, List<Course> all, HashSet<LanePiece> own, double[] x)
        {
            var r = new Dictionary<LanePiece, double[]>(); double most = 0; var m = new double[kAll];
            foreach (var t in all)
            {
                var near = Near(lanes, own, t); double bent = 0, bends = 0;
                foreach (var p in t.pieces)
                {
                    int n = p.lane.at.Length; var d = new double[n]; double whole = Length(p.lane.at), far = 0; for (int i = 0; i < n; i++) { if (i > 0) far += (p.lane.at[i].Flat - p.lane.at[i - 1].Flat).Length; Shape(t, p, far / whole, m); d[i] = Times(m, x); if (Math.Abs(d[i]) < 1e-6) d[i] = 0; most = Math.Max(most, Math.Abs(d[i])); }
                    var c = Bent(p.lane.at, d, out double off); if (off > 0.05) return null; if (p.part != 0 && Curviness(c) > Math.Max(kPassing * 0.97, Curviness(p.curve) * 1.001)) return null;
                    for (int i = 0; i <= 32; i++) { bent = Math.Max(bent, Math.Abs(Bend(p.curve, i / 32.0))); bends = Math.Max(bends, Math.Abs(Bend(c, i / 32.0))); } r[p.lane] = d;
                    // Side by side for as long as before, and no closer.
                    int steps = Math.Max(4, (int)Math.Ceiling(p.length / 0.25)); foreach (int side in new[] { -1, 1 })
                    {
                        int had = 0, has = 0; bool closer = false; for (int i = 0; i < steps; i++) { double u = (i + 0.5) / steps, g0 = Gap(near, p.curve, p.lane.width, u, side, out _), g1 = Gap(near, c, p.lane.width, u, side, out _); if (g0 >= kInside && g0 <= kTouch) had++; if (g1 >= kInside && g1 <= kTouch) has++; closer |= g0 >= kInside && g1 < Math.Min(0, g0) - 0.01; }
                        if (has < had - 1 || closer) return null;
                    }
                }
                if (bends > bent * 0.95) return null;
            }
            if (most < kTiny) return null; foreach (var still in r.Where(l => l.Value.All(v => Math.Abs(v) < 0.005)).Select(l => l.Key).ToList()) r.Remove(still); return r;
        }

        /// <summary>The place on a piece's curve that lies this part of its length from its beginning.</summary>
        private static double Place(Piece p, double part)
        {
            double want = part * p.length, far = 0; V was = p.curve.a.Flat; const int n = 32; for (int i = 1; i <= n; i++) { V q = p.curve.At(i / (double)n).Flat; double l = (q - was).Length; if (far + l >= want) return (i - 1 + (l < 1e-9 ? 0 : (want - far) / l)) / n; far += l; was = q; } return 1;
        }

        // ---- what lies beside ----

        /// <summary>The other lanes that may lie beside a path.</summary>
        private static List<LanePiece> Near(IList<LanePiece> lanes, HashSet<LanePiece> own, Course t)
        {
            var at = t.pieces.SelectMany(p => p.lane.at).ToList(); double x0 = at.Min(p => p.x) - 9, x1 = at.Max(p => p.x) + 9, z0 = at.Min(p => p.z) - 9, z1 = at.Max(p => p.z) + 9;
            return lanes.Where(l => !own.Contains(l) && l.at.Length > 1 && !(l.at.All(p => p.x < x0) || l.at.All(p => p.x > x1) || l.at.All(p => p.z < z0) || l.at.All(p => p.z > z1))).ToList();
        }

        /// <summary>How far the nearest other lane on this side (1: right) is from a place, from border to border. Very much when there is none.</summary>
        private static double Gap(List<LanePiece> near, Curved c, double width, double u, int side, out LanePiece other)
        {
            P at = c.At(u); V along = c.Along(u), right = new V(along.z, -along.x); double best = 1e9; other = null;
            foreach (var l in near) for (int i = 0; i + 1 < l.at.Length; i++)
            {
                V a = l.at[i].Flat - at.Flat, b = l.at[i + 1].Flat - at.Flat; double sa = a.Dot(along), sb = b.Dot(along); if (sa > 0 == sb > 0 || Math.Abs(l.at[i].y - at.y) > kLevel) continue; double x = a.Dot(right) + (b - a).Dot(right) * (sa / (sa - sb));
                double gap = x * side - (l.width + width) / 2; if (x * side > 0 && gap < best) { best = gap; other = l; }
            }
            return best;
        }

        // ---- the sums ----

        /// <summary>
        /// The six for which the squares of the wishes are least while the limits hold; there always is an answer, because with nothing moved they hold. It goes from limit to limit, pushes the answer back over each one that it breaks,
        /// and takes a push back where it is no longer needed (Hildreth's way).
        /// </summary>
        private static double[] Least(List<Limit> wish, List<Limit> limits, bool[] free)
        {
            // Without limits the answer is one set of equations. Its inverse also tells what a push does to each of the six.
            var m = new double[kAll, 2 * kAll]; var to = new double[kAll]; foreach (var w in wish) for (int i = 0; i < kAll; i++) { to[i] -= w.have * w.more[i]; for (int j = 0; j < kAll; j++) m[i, j] += w.more[i] * w.more[j]; }
            for (int i = 0; i < kAll; i++) { m[i, i] += kStill; m[i, kAll + i] = 1; if (free[i]) continue; to[i] = 0; for (int j = 0; j < kAll; j++) m[i, j] = m[j, i] = 0; m[i, i] = 1; m[i, kAll + i] = 0; }
            for (int i = 0; i < kAll; i++) { double by = m[i, i]; for (int k = 0; k < 2 * kAll; k++) m[i, k] /= by; for (int j = 0; j < kAll; j++) if (j != i) { double f = m[j, i]; for (int k = 0; k < 2 * kAll; k++) m[j, k] -= f * m[i, k]; } }
            Func<double[], double[]> back = v => Enumerable.Range(0, kAll).Select(i => { double r = 0; for (int j = 0; j < kAll; j++) r += m[i, kAll + j] * v[j]; return r; }).ToArray();
            var x = back(to); var ways = limits.Select(l => back(l.more)).ToList(); var give = limits.Select((l, i) => Times(l.more, ways[i])).ToList(); var push = new double[limits.Count];
            // Only the limits that have been in the way so far, and then the one that is broken most.
            var close = new List<int>(); const double good = 1e-4;
            for (int more = 0; more < 200; more++)
            {
                int worst = -1; double least = -good; for (int i = 0; i < push.Length; i++) { if (give[i] < 1e-12) continue; double v = limits[i].have + Times(limits[i].more, x); if (v < least) { least = v; worst = i; } } if (worst < 0) break; if (!close.Contains(worst)) close.Add(worst);
                for (int round = 0; round < 3000; round++)
                {
                    double most = 0; foreach (int i in close) { double now = Math.Max(0, push[i] - (limits[i].have + Times(limits[i].more, x)) / give[i]), by = now - push[i]; if (by == 0) continue; push[i] = now; most = Math.Max(most, Math.Abs(by) * give[i]); for (int k = 0; k < kAll; k++) x[k] += ways[i][k] * by; }
                    if (most < good / 10) break;
                }
            }
            return x;
        }

        /// <summary>A bend counts so many times, to weigh as much as metres do.</summary>
        private const double kBends = 100;
        /// <summary>So that nothing moves that needn't.</summary>
        private const double kStill = 1e-7;
    }
}
