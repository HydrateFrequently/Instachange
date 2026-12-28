using System;
using System.Collections.Generic;
using System.Linq;
using Line = System.Collections.Generic.KeyValuePair<RampSolver.V, double>;

namespace RampSolver
{
    /// <summary>
    /// Everything about one right turn that does not depend on its shape, so that it can be laid again and again. While an interchange is being shaped, its right turns keep the shapes that are shown and
    /// go along with the roads that they join (see Site.turns). One that gets into the way of something, or has no room to climb, looks for the nearest place itself; nothing else moves for it (see RightTurns).
    /// </summary>
    internal sealed class Corner
    {
        /// <summary>One bend between the highways, one line between two roads, one that goes around on a straight line across its corner, and one that folds in, over or under the loops and sweeps there.</summary>
        public const int kBend = 0, kStraight = 1, kAround = 2, kInside = 3;
        /// <summary>
        /// A shape as six numbers. With 2 it splits off from another ramp, with 1 it merges into one; its kind; from where to where: in metres along the highway, or in parts of the usual distance along the other ramp;
        /// how far outside of everything the line across the corner lies, or for one inside, where its two straights meet; its bend, in parts of the usual one.
        /// </summary>
        public const int kNumbers = 6;

        /// <summary>With which exits of its own a right turn runs, and in what kind of shape.</summary>
        public static int Way(double[] s) => (int)s[0] * 10 + (int)s[1];
        /// <summary>Only in such a shape (see Way), or -1.</summary>
        public int only = -1;

        public Plan plan; public string name; public Track from, to, fa, fb; public double turn, radius, split, held; public IList<Track> around;
        private double m_Reach = -1, m_Middle;

        /// <summary>How far out everything goes that it has to go around, along the middle of its corner. What lies nearly across the middle counts little, or this would jump when a flyover comes over it.</summary>
        internal double Reach()
        {
            if (m_Reach >= 0) return m_Reach; m_Reach = 0; from.At(0, out double h); m_Middle = h + turn / 2; V axis = V.Right(m_Middle);
            foreach (var o in around) { double most = -1e9, sum = 0; foreach (var q in o.p) { double d = q.Dot(axis); sum += d; if (d > most) most = d; } sum /= o.p.Length; if (sum > 0) m_Reach = Math.Max(m_Reach, most * Math.Min(1, sum / kSide)); }
            return m_Reach;
        }
        private const double kSide = 60;

        /// <summary>Whether a right turn goes from the exit of one left turn straight to the entry of another one, close by both.</summary>
        public static bool Beside(double[] shape) => shape.Length > 1 && shape[0] == 3 && shape[1] == kStraight;
        /// <summary>The numbers for a shape that was laid some other way. sa, sb: from where to where; line: how far out it crosses its corner, or 0.</summary>
        public double[] Tell(bool leaves, bool joins, int kind, double sa, double sb, double line, double bend) =>
            new[] { (leaves ? 2 : 0) + (joins ? 1 : 0), kind, leaves ? sa / split : sa, joins ? (fb.Last - sb) / split : sb, kind == kAround ? line - Reach() : 0, bend / radius };

        /// <summary>Whether the roads that this shape joins are there.</summary>
        public bool Has(int way) => ((way & 2) == 0 || fa != null) && ((way & 1) == 0 || fb != null);

        /// <summary>Lays it, or null where that makes no ramp. fits: whether it has room among the others.</summary>
        public Track Lay(double[] s, out bool fits)
        {
            fits = false; int way = (int)s[0], kind = (int)s[1]; if (!Has(way)) return null; double line = Reach() + s[4], bend = radius * s[5], least = plan.limits.ramp; Track a = (way & 2) != 0 ? fa : from, b = (way & 1) != 0 ? fb : to, t;
            if (kind == kInside) t = Fold(line, s[3], bend);
            else if (kind == kBend) t = plan.Fit(name, from, to, turn, new[] { Part.Rest(Math.Max(least, bend)) }, -bend, bend, 0.1, out _);
            else
            {
                double sa = a == fa ? Math.Max(Crossings.kSplit, split * s[2]) : s[2], sb = b == fb ? Math.Min(fb.Last - Crossings.kSplit, fb.Last - split * s[3]) : s[3];
                t = kind == kStraight ? plan.Link(name, a, sa, b, sb, null, new[] { bend }, least, 0.1, out _) : plan.Link(name, a, sa, b, sb, new[] { new Line(V.Right(m_Middle) * line, m_Middle) }, new[] { bend, bend }, least, 0.1, out _);
            }
            if (t == null) return null; if (kind == kBend && !(plan.Out(t).station < -40 && plan.In(t).station > 40)) { Crossings.Drop(plan, t); return null; }
            plan.ramps[Solver.One(Settings.kOuter, name)] = Out(t); plan.ramps[Solver.One(Settings.kOuterRun, name)] = Crosses(s) ? held : 0; plan.turns[name] = s;
            fits = Crossings.Free(t, around, a, b, Crosses(s)) && Crossings.Apart(plan, t); return t;
        }

        /// <summary>How far out a line crosses the middle of the corner.</summary>
        private double Out(Track t) { Reach(); V along = V.Along(m_Middle), mid = t.p[0]; foreach (var q in t.without?.p ?? t.p) if (Math.Abs(q.Dot(along)) < Math.Abs(mid.Dot(along))) mid = q; return mid.Dot(V.Right(m_Middle)); }

        // ---- inside the loops and sweeps ----

        /// <summary>Whether a shape passes over or under the loops and sweeps of its corner.</summary>
        public static bool Crosses(double[] s) => s[1] == kInside;

        /// <summary>It leaves its highway, soon bends towards the middle, turns there, and bends out again shortly before it joins the other one. corner: how far out its two straights meet. far: where it leaves and joins.</summary>
        private Track Fold(double corner, double far, double bend)
        {
            Reach(); V c = V.Right(m_Middle) * corner; int lanes = plan.limits.RampLanes; plan.Start(from, -far, Side.Right, out var p, out double h0, lanes); plan.Stop(to, far, Side.Right, out var q, out double h1, lanes);
            V one = c - (p + V.Along(h0) * kEnd), two = q - V.Along(h1) * kEnd - c; double a = Math.Atan2(one.z, one.x), b = Math.Atan2(two.z, two.x);
            // Where a straight already points the right way it needs no bend near its end.
            var by = new List<Line>(); var bends = new List<double>(); if (Math.Abs(Track.Wrap(a - h0)) > kEven) { by.Add(new Line(c, a)); bends.Add(kBack); } bends.Add(bend); if (Math.Abs(Track.Wrap(h1 - b)) > kEven) { by.Add(new Line(c, b)); bends.Add(kBack); }
            return plan.Link(name, from, -far, to, far, by, bends, plan.limits.ramp, kUnder, out _);
        }
        /// <summary>The bends near its ends, and how far from the ends they lie.</summary>
        private const double kBack = 200, kEnd = 60, kEven = 0.0101;
        /// <summary>Its place among the levels: below all others. A sweep rises on its way, and one that went over its lower half and under its upper half would have to change over within a few metres.</summary>
        private const double kUnder = -1;
        /// <summary>So much further out its ends lie when it was put on a level above the ground: it needs the way to climb.</summary>
        private const double kClimb = 100;
        /// <summary>How far from where it was asked to run it may lie. Then so much further it stays inside, or outside, once it is, so that it doesn't change back and forth.</summary>
        private const double kAway = 70, kStride = 10; internal const double kSlack = 4;
        /// <summary>Where its ends may lie, further out than usual: the first that has room. And its bends, in parts of the usual one.</summary>
        private static readonly double[] s_Further = { 0, 20, -20, 40, -40 }, s_Widths = { 0.35, 0.28 };

        /// <summary>
        /// The shape inside that crosses the middle of the corner so many metres out, or as near to that as there is room, or null. Its ends stay about where they are outside, and only its middle goes in
        /// (owner, 27 December 2026: "Fold instead of jumping"). The same place gives the same shape, wherever the pull came from.
        /// </summary>
        public double[] Inside(double wanted)
        {
            double usual = Ring() / Math.Max(0.3, Math.Cos(turn / 2)) + 160; bool climbs = plan.stack.TryGetValue(name, out int level) && level > 0;
            double far = Math.Max(Least(), climbs ? Math.Max(held, usual + kClimb) : held > 0 ? held : usual), at = wanted; Func<double, double[]> look = w => { foreach (double more in s_Further) if (far + more >= Least() && Folded(w, far + more) is double[] s) return s; return null; };
            // Asked further in than it can go it stays at the last place that has room, however far that is.
            double most = Math.Max(kAway, Ring() - wanted); var best = look(at); for (double off = kStride; best == null && off <= most; off += kStride) foreach (int way in new[] { 1, -1 })
            {
                double there = wanted + way * off; if (way < 0 && off > kAway || there < kStride || (best = look(there)) == null) continue; at = there;
                double no = there - way * kStride; for (int i = 0; i < 5; i++) { double mid = (no + at) / 2; var s = look(mid); if (s == null) no = mid; else { at = mid; best = s; } } break;
            }
            return best;
        }

        /// <summary>How near to the crossing its ends may lie on both highways: behind the other exits, and before the other entries.</summary>
        private double Least()
        {
            double least = 60; foreach (var m in plan.mouths) if (m.side == Side.Right) { if (m.host == from && m.leaves) least = Math.Max(least, kOwn - m.station); if (m.host == to && !m.leaves) least = Math.Max(least, kOwn + m.station); } return Math.Ceiling(least);
        }

        /// <summary>How far out along the middle of the corner the loops and sweeps in it reach.</summary>
        internal double Ring()
        {
            if (m_Ring >= 0) return m_Ring; Reach(); V axis = V.Right(m_Middle); m_Ring = 0; foreach (var o in around) { double most = -1e9, sum = 0; foreach (var q in o.p) { double d = q.Dot(axis); sum += d; if (d > most) most = d; } if (sum > 0) m_Ring = Math.Max(m_Ring, most); } return m_Ring;
        }
        private double m_Ring = -1;

        /// <summary>From one exit to the next, a little more than the least: see Crossings.Apart.</summary>
        private const double kOwn = 121;

        /// <summary>Folded in between two such ends, with the widest bend that has room. How far out it lies grows with where its straights meet.</summary>
        private double[] Folded(double wanted, double far)
        {
            double open = Math.Max(0.3, Math.Cos(turn / 2)), last = 0;
            foreach (double part in s_Widths)
            {
                double bend = Math.Max(plan.limits.ramp, radius * part), corner = wanted - bend * (1 / open - 1), c0 = 0, o0 = 0; if (bend == last) break; last = bend;
                for (int i = 0; i < 12; i++)
                {
                    var t = Fold(corner, far, bend); if (t == null) break; double o = Out(t), off = wanted - o; bool near = Math.Abs(off) < 0.02, fits = near && Crossings.Free(t, around, from, to, true) && Crossings.Apart(plan, t);
                    Crossings.Drop(plan, t); if (fits) return new[] { 0, kInside, -far, far, corner - Reach(), bend / radius }; if (near) break;
                    double grows = i > 0 && Math.Abs(corner - c0) > 1e-6 ? (o - o0) / (corner - c0) : 1; c0 = corner; o0 = o; corner += Math.Max(-40, Math.Min(40, off / (grows > 0.2 && grows < 5 ? grows : 1)));
                }
            }
            return null;
        }

        /// <summary>The same with a tighter bend, where the usual one has no room between its ends any more. Null when none has.</summary>
        public Track Tighter(double[] s) { foreach (double part in new[] { 0.8, 0.65, 0.5, 0.35, 0.2 }) { var t = s.ToArray(); t[5] *= part; var r = Lay(t, out _); if (r != null) return r; } return null; }

        /// <summary>All shapes with room among the others that lie no further than most metres from this line, the nearest first.</summary>
        public List<double[]> Others(V[] line, double most)
        {
            var l = new List<KeyValuePair<double, double[]>>(); double out0 = Reach() / Math.Max(0.3, Math.Cos(turn / 2)) + 160;
            Action<double[]> look = s => { var t = Lay(s, out bool fits); if (t == null) return; double far = Far(t, line); Crossings.Drop(plan, t); if (fits && far <= most) l.Add(new KeyValuePair<double, double[]>(far, s)); };
            if (plan.turns.TryGetValue(name, out var now) && Crosses(now)) { foreach (double x in s_Beside) foreach (double y in s_Later) foreach (double b in s_Tight) look(new[] { 0, now[1], now[2] - y, now[3] + y, now[4] + x, now[5] * b }); return l.OrderBy(x => x.Key).Select(x => x.Value).ToList(); }
            foreach (double b in s_Bends) look(new[] { 0, kBend, 0, 0, 0, b });
            for (int way = 3; way >= 0; way--)
            {
                if (!Has(way)) continue; bool leaves = (way & 2) != 0, joins = (way & 1) != 0;
                if (way == 3) foreach (double part in s_Parts) look(new[] { way, kStraight, part, part, 0, 3 });
                foreach (double x in s_Out)
                {
                    if (way != 3) look(new[] { way, kStraight, leaves ? Math.Max(0, 1 - x / split) : -out0 - x, joins ? Math.Max(0, 1 - x / split) : out0 + x, 0, 3 });
                    double later = 1 + 0.55 * Math.Min(1, x / 380); look(new[] { way, kAround, leaves ? later : -out0 - x, joins ? later : out0 + x, 14 + x * 0.134, 1.6 });
                }
            }
            return l.OrderBy(x => x.Key).Select(x => x.Value).ToList();
        }
        private static readonly double[] s_Beside = { 0, 6, -6, 14, -14, 25, -25, 40, -40 }, s_Later = { 0, 40, 100 }, s_Tight = { 1, 0.7, 0.5 };
        private static readonly double[] s_Bends = { 0.5, 0.7, 0.85, 1, 1.2, 1.4, 1.7, 2.1 }, s_Parts = { 0.4, 0.6, 0.8, 1, 1.15, 1.3, 1.45, 1.6, 1.8 },
            s_Out = { 0, 5, 10, 17, 25, 35, 45, 57, 70, 85, 100, 120, 140, 165, 190, 215, 240, 275, 310, 380, 500, 650 };

        /// <summary>A shape between two of the same kind, or null.</summary>
        public static double[] Between(double[] a, double[] b, double part)
        {
            if (a[0] != b[0] || a[1] != b[1]) return null; var r = (double[])a.Clone(); for (int i = 2; i < kNumbers; i++) r[i] = a[i] + (b[i] - a[i]) * part; return r;
        }

        private const int kPlaces = 16;
        /// <summary>Places along it, evenly apart.</summary>
        public static V[] Places(Track t)
        {
            var p = t.p; var r = new V[kPlaces + 1]; for (int i = 0; i <= kPlaces; i++) { double s = (p.Length - 1) * i / (double)kPlaces; int j = Math.Min(p.Length - 2, (int)s); r[i] = p[j] + (p[j + 1] - p[j]) * (s - j); } return r;
        }
        /// <summary>How far a place along it lies from that line at most.</summary>
        public static double Far(Track t, V[] line) { double r = 0; var p = Places(t); for (int i = 0; i < p.Length; i++) r = Math.Max(r, (p[i] - line[i]).Length); return r; }
    }
}
