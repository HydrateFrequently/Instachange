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
        /// <summary>One bend between the highways, one line between two roads, and one that goes around on a straight line across its corner.</summary>
        public const int kBend = 0, kStraight = 1, kAround = 2;
        /// <summary>
        /// A shape as six numbers. With 2 it splits off from another ramp, with 1 it merges into one; its kind; from where to where: in metres along the highway, or in parts of the usual distance along the other ramp;
        /// how far outside of everything the line across the corner lies; its bend, in parts of the usual one.
        /// </summary>
        public const int kNumbers = 6;

        public Plan plan; public string name; public Track from, to, fa, fb; public double turn, radius, split; public IList<Track> around;
        private double m_Reach = -1, m_Middle;

        /// <summary>How far out everything goes that it has to go around, along the middle of its corner. What lies nearly across the middle counts little, or this would jump when a flyover comes over it.</summary>
        private double Reach()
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
            if (kind == kBend) t = plan.Fit(name, from, to, turn, new[] { Part.Rest(Math.Max(least, bend)) }, -bend, bend, 0.1, out _);
            else
            {
                double sa = a == fa ? Math.Max(Crossings.kSplit, split * s[2]) : s[2], sb = b == fb ? Math.Min(fb.Last - Crossings.kSplit, fb.Last - split * s[3]) : s[3];
                t = kind == kStraight ? plan.Link(name, a, sa, b, sb, null, new[] { bend }, least, 0.1, out _) : plan.Link(name, a, sa, b, sb, new[] { new Line(V.Right(m_Middle) * line, m_Middle) }, new[] { bend, bend }, least, 0.1, out _);
            }
            if (t == null) return null; if (kind == kBend && !(plan.Out(t).station < -40 && plan.In(t).station > 40)) { Crossings.Drop(plan, t); return null; }
            V axis = V.Right(m_Middle), along = V.Along(m_Middle), mid = t.p[0]; foreach (var q in t.without?.p ?? t.p) if (Math.Abs(q.Dot(along)) < Math.Abs(mid.Dot(along))) mid = q;
            plan.ramps[Solver.One(Settings.kOuter, name)] = mid.Dot(axis); plan.ramps[Solver.One(Settings.kOuterRun, name)] = 0; plan.turns[name] = s; fits = Crossings.Free(t, around, a, b) && Crossings.Apart(plan, t); return t;
        }

        /// <summary>The same with a tighter bend, where the usual one has no room between its ends any more. Null when none has.</summary>
        public Track Tighter(double[] s) { foreach (double part in new[] { 0.8, 0.65, 0.5, 0.35, 0.2 }) { var t = s.ToArray(); t[5] *= part; var r = Lay(t, out _); if (r != null) return r; } return null; }

        /// <summary>All shapes with room among the others that lie no further than most metres from this line, the nearest first.</summary>
        public List<double[]> Others(V[] line, double most)
        {
            var l = new List<KeyValuePair<double, double[]>>(); double out0 = Reach() / Math.Max(0.3, Math.Cos(turn / 2)) + 160;
            Action<double[]> look = s => { var t = Lay(s, out bool fits); if (t == null) return; double far = Far(t, line); Crossings.Drop(plan, t); if (fits && far <= most) l.Add(new KeyValuePair<double, double[]>(far, s)); };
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
