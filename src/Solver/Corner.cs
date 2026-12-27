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
        /// <summary>One bend between the highways, one line between two roads, one that goes around on a straight line across its corner, and two that pass over or under the loops and sweeps there: one plain curve, and one that folds in.</summary>
        public const int kBend = 0, kStraight = 1, kAround = 2, kThrough = 3, kInside = 4;
        /// <summary>
        /// A shape as six numbers. With 2 it splits off from another ramp, with 1 it merges into one; its kind; from where to where: in metres along the highway, or in parts of the usual distance along the other ramp;
        /// how far outside of everything the line across the corner lies, or for one inside, where the two lines beside the highways meet; its bend, in parts of the usual one.
        /// </summary>
        public const int kNumbers = 6;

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
                t = kind == kStraight || kind == kThrough ? plan.Link(name, a, sa, b, sb, null, new[] { bend }, least, 0.1, out _) : plan.Link(name, a, sa, b, sb, new[] { new Line(V.Right(m_Middle) * line, m_Middle) }, new[] { bend, bend }, least, 0.1, out _);
            }
            if (t == null) return null; if (kind == kBend && !(plan.Out(t).station < -40 && plan.In(t).station > 40)) { Crossings.Drop(plan, t); return null; }
            plan.ramps[Solver.One(Settings.kOuter, name)] = Out(t); plan.ramps[Solver.One(Settings.kOuterRun, name)] = Crosses(s) ? held : 0; plan.turns[name] = s; Crossings.Own(plan, name, way == 0, Crosses(s));
            fits = Crossings.Free(t, around, a, b, Crosses(s)) && Crossings.Apart(plan, t); return t;
        }

        /// <summary>How far out a line crosses the middle of the corner.</summary>
        private double Out(Track t) { Reach(); V along = V.Along(m_Middle), mid = t.p[0]; foreach (var q in t.without?.p ?? t.p) if (Math.Abs(q.Dot(along)) < Math.Abs(mid.Dot(along))) mid = q; return mid.Dot(V.Right(m_Middle)); }

        // ---- inside the loops and sweeps ----

        /// <summary>Whether a shape passes over or under the loops and sweeps of its corner.</summary>
        public static bool Crosses(double[] s) => s[1] >= kThrough;

        /// <summary>It leaves its highway, bends back beside it, turns, and bends out again to join the other one. corner: how far out the two lines beside the highways meet. far: where it leaves and joins.</summary>
        private Track Fold(double corner, double far, double bend)
        {
            Reach(); V c = V.Right(m_Middle) * corner; double h = m_Middle - turn / 2;
            return plan.Link(name, from, -far, to, far, new[] { new Line(c, h), new Line(c, h + turn) }, new[] { kBack, bend, kBack }, plan.limits.ramp, 0.1, out _);
        }
        /// <summary>The bends beside the highways, how much further out than they have to be its ends may lie for them, and how far from where it was asked to run it may lie. Then so much further it stays folded, or plain, once it is, so that it doesn't change back and forth.</summary>
        private const double kBack = 300, kRoom = 320, kAway = 70, kStride = 10; internal const double kSlack = 4;
        private static readonly double[] s_Widths = { 1, 0.85, 0.72, 0.6, 0.5, 0.42, 0.35 };

        /// <summary>
        /// The shape inside that crosses the middle of the corner so many metres out, or as near to that as there is room, or null. First one plain curve, which gets smaller. Only where that can't get
        /// any smaller it folds in, with a bend beside each highway (owner, 27 December 2026). The same place gives the same shape, wherever the pull came from. shown: the shape that it has now, or null.
        /// </summary>
        public double[] Inside(double wanted, double[] shown)
        {
            double at = wanted, near = Least(), most = near + kRoom; bool folded = shown != null && (int)shown[1] == kInside;
            Func<double, double[]> look = w => (folded && Plain(w - kSlack) == null ? Folded(w, most) : null) ?? Plain(w) ?? Folded(w, most); var best = look(at);
            for (double off = kStride; best == null && off <= kAway; off += kStride) foreach (int way in new[] { 1, -1 })
            {
                double there = wanted + way * off; if (there < kStride || (best = look(there)) == null) continue; at = there;
                double no = there - way * kStride; for (int i = 0; i < 5; i++) { double mid = (no + at) / 2; var s = look(mid); if (s == null) no = mid; else { at = mid; best = s; } } break;
            }
            if (best == null || (int)best[1] == kThrough) return best; var same = Folded(at, near); if (same != null) return same;
            for (double no = near, yes = most; yes - no > 3;) { double mid = Math.Ceiling((no + yes) / 2); if (mid >= yes) break; var s = Folded(at, mid); if (s == null) no = mid; else { yes = mid; best = s; } }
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

        /// <summary>One plain curve: the one around the outside, only smaller. Its ends slide in as far as the other exits let them. From there on its bend gets tighter, down to the least.</summary>
        private double[] Plain(double wanted)
        {
            double open = Math.Max(0.3, Math.Cos(turn / 2)), far = Math.Max(Least(), (Ring() / open + 160) * wanted / Ring()), bend = Bend(wanted, far); if (bend < plan.limits.ramp) return null;
            var s = new[] { 0, kThrough, -far, far, 0, bend / radius }; var t = Curve(far, bend); if (t == null) return null;
            bool fits = Math.Abs(Out(t) - wanted) < 0.05 && Crossings.Free(t, around, from, to, true) && Crossings.Apart(plan, t); Crossings.Drop(plan, t); return fits ? s : null;
        }
        /// <summary>From one exit to the next, a little more than the least: see Crossings.Apart.</summary>
        private const double kOwn = 121;
        private Track Curve(double far, double bend) => plan.Link(name, from, -far, to, far, null, new[] { bend }, plan.limits.ramp, 0.1, out _);

        /// <summary>The bend with which a plain curve between two such places crosses the middle of the corner where it should. How far out it does grows evenly with the bend. 0: with none.</summary>
        private double Bend(double wanted, double far)
        {
            double a = plan.limits.ramp, b = a * 1.5; var t = Curve(far, a); if (t == null) return 0; double oa = Out(t); Crossings.Drop(plan, t); if (oa > wanted + 0.02) return 0; t = Curve(far, b); if (t == null) return 0; double ob = Out(t); Crossings.Drop(plan, t);
            for (int i = 0; i < 6 && Math.Abs(ob - wanted) > 0.01; i++) { if (Math.Abs(ob - oa) < 1e-6) return 0; double c = Math.Max(plan.limits.ramp, b + (wanted - ob) * (b - a) / (ob - oa)); a = b; oa = ob; b = c; t = Curve(far, b); if (t == null) return 0; ob = Out(t); Crossings.Drop(plan, t); }
            return Math.Abs(ob - wanted) < 0.05 ? b : 0;
        }

        /// <summary>Folded in, with the widest bend that has room.</summary>
        private double[] Folded(double wanted, double far)
        {
            double open = Math.Max(0.3, Math.Cos(turn / 2)), last = 0;
            foreach (double part in s_Widths)
            {
                double bend = Math.Max(plan.limits.ramp, radius * part), corner = wanted - bend * (1 / open - 1); if (bend == last) break; last = bend;
                for (int i = 0; i < 6; i++)
                {
                    var t = Fold(corner, far, bend); if (t == null) break; double off = wanted - Out(t); bool fits = Math.Abs(off) < 0.02 && Crossings.Free(t, around, from, to, true) && Crossings.Apart(plan, t);
                    Crossings.Drop(plan, t); if (fits) return new[] { 0, kInside, -far, far, corner - Reach(), bend / radius }; if (Math.Abs(off) < 0.02) break; corner += off;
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
            if (plan.turns.TryGetValue(name, out var now) && Crosses(now)) { foreach (double x in s_Beside) foreach (double y in s_Later) foreach (double b in s_Tight) look(new[] { 0, now[1], now[2] - y, now[3] + y, now[1] == kInside ? now[4] + x : 0, now[1] == kInside ? now[5] * b : now[5] * b * (1 + x / 60) }); return l.OrderBy(x => x.Key).Select(x => x.Value).ToList(); }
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
