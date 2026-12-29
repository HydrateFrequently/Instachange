using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>
    /// Heights only at the crossings and joints of a plan, to see quickly that nothing can fit. It asks for less than Levels.Solve does: every height here is at most as high as the
    /// lowest one there. So what is too high here is too high there as well, and a plan that fits is never turned down. All crossings count together, because roads mostly fail
    /// by lifting each other, round and round; a crossing by itself hardly ever does.
    /// </summary>
    internal sealed class Rough
    {
        /// <summary>A meeting with the numbers of its places. ja, jb: the stretches of a joint that have to be of one kind. ab: the room that b needs above a. topA: the highest a lies there by itself.</summary>
        private sealed class Spot { public Meeting m; public bool joint; public int[] a, b, ja, jb; public double ab, ba, topA, topB; }
        private readonly List<Meeting> m_Of;
        private readonly List<Spot> m_Spots = new List<Spot>();
        private readonly Dictionary<Track, SortedDictionary<int, int>> m_Places = new Dictionary<Track, SortedDictionary<int, int>>();
        private int m_Count;
        /// <summary>For each place: how high the road lies there by itself, the land, whether its height counts, and how much the road may climb from the place before.</summary>
        private readonly double[] m_Low, m_Ground, m_Rise, m_Y;
        private readonly bool[] m_Counts;
        /// <summary>The places of each road, in order.</summary>
        private readonly int[][] m_Lines;
        private readonly double m_Most, m_OnGround, m_Bridge;

        private Rough(Plan plan, double wider)
        {
            m_Of = plan.meetings; m_Most = plan.highest + 0.02; m_OnGround = Levels.OnGround(plan); m_Bridge = Levels.OnBridge(plan);
            foreach (var m in plan.meetings)
            {
                // Roads that are there have reasons of their own, which are told with metres: they are left to Levels.
                if (m.a.kind == Kind.Fixed || m.b.kind == Kind.Fixed) continue; var x = new Spot { m = m }; m_Spots.Add(x);
                if (m.same)
                {
                    int n = m.ia.Length; var ks = new[] { 0, n / 2, n - 1 }.Distinct().ToArray(); x.a = ks.Select(k => At(m.a, m.ia[k])).ToArray(); x.b = ks.Select(k => At(m.b, m.ib[k])).ToArray(); x.joint = Levels.Joint(m); if (!x.joint) continue;
                    var r = Levels.Stretch(plan, m, m.a, m.b, m.ia); x.ja = Ends(m.a, r[0], r[1]); r = Levels.Stretch(plan, m, m.b, m.a, m.ib); x.jb = Ends(m.b, r[0], r[1]); continue;
                }
                double wa = wider / m.a.step, wb = wider / m.b.step; x.a = Ends(m.a, m.alongIa[0] - wa, m.alongIa[1] + wa); x.b = Ends(m.b, m.alongIb[0] - wb, m.alongIb[1] + wb);
                x.topA = Top(plan, m.a, m.alongIa[0] - wa, m.alongIa[1] + wa); x.topB = Top(plan, m.b, m.alongIb[0] - wb, m.alongIb[1] + wb); x.ab = plan.Clear(m.a, m.b); x.ba = plan.Clear(m.b, m.a);
            }
            m_Low = new double[m_Count]; m_Ground = new double[m_Count]; m_Rise = new double[m_Count]; m_Y = new double[m_Count]; m_Counts = new bool[m_Count]; m_Lines = m_Places.Values.Select(l => l.Values.ToArray()).ToArray(); int at = 0;
            foreach (var t in m_Places)
            {
                double usual = plan.Slope(t.Key) * t.Key.step; var own = plan.Own(t.Key); Func<int, double> g = i => own == null || i >= own.Length ? usual : own[i]; double[] low = plan.Lows(t.Key), ground = plan.Grounds(t.Key); plan.arches.TryGetValue(t.Key, out var arch); var ks = t.Value.Keys.ToArray(); var ns = m_Lines[at++];
                for (int k = 0; k < ks.Length; k++) { m_Ground[ns[k]] = ground[ks[k]]; m_Counts[ns[k]] = plan.Counts(t.Key, ks[k]); m_Rise[ns[k]] = k == 0 ? 0 : own == null ? usual * (ks[k] - ks[k - 1]) : Enumerable.Range(ks[k - 1] + 1, ks[k] - ks[k - 1]).Sum(g); }
                int q = 0; double y = -1e9; for (int i = 0; i < low.Length && q < ks.Length; i++) { y = Math.Max(y - g(i), arch == null ? low[i] : Math.Max(arch[i], low[i])); if (i == ks[q]) m_Low[ns[q++]] = y; }
                q = ks.Length - 1; y = -1e9; for (int i = low.Length - 1; i >= 0 && q >= 0; i--) { y = Math.Max(y - g(i + 1), low[i]); if (i == ks[q]) { m_Low[ns[q]] = Math.Max(m_Low[ns[q]], y); q--; } }
            }
        }

        private int At(Track t, int i) { if (!m_Places.TryGetValue(t, out var l)) m_Places[t] = l = new SortedDictionary<int, int>(); if (!l.TryGetValue(i, out int n)) l[i] = n = m_Count++; return n; }
        private int[] Ends(Track t, double from, double to) { int i = Math.Max(0, (int)Math.Ceiling(from - 1e-9)), k = Math.Min(t.Count - 1, (int)Math.Floor(to + 1e-9)); return i > k ? new int[0] : i == k ? new[] { At(t, i) } : new[] { At(t, i), At(t, k) }; }
        private static double Top(Plan plan, Track t, double from, double to) { double r = -1e9; var y = plan.Lows(t); for (int i = Math.Max(0, (int)Math.Ceiling(from)), e = Math.Min(t.Count - 1, (int)to); i <= e; i++) if (y[i] > r) r = y[i]; return r; }

        /// <summary>Whether no heights can fit with the bridges as they are now. What it works with is kept in the plan until its lines or lowest heights change: see Plan.rough.</summary>
        public static bool Hopeless(Plan plan, double wider)
        {
            if (plan.rough == null || plan.rough.m_Of != plan.meetings) plan.rough = new Rough(plan, wider); return plan.rough.TooHigh();
        }

        /// <summary>Lifts one place to a height, and says by how much.</summary>
        private double Lift(int n, double to) { double d = to - m_Y[n]; if (d <= 0) return 0; m_Y[n] = to; return d; }

        private bool TooHigh()
        {
            var y = m_Y; Array.Copy(m_Low, y, y.Length);
            for (int turn = 0; turn < 300; turn++)
            {
                double moved = 0;
                foreach (var x in m_Spots)
                {
                    int[] a = x.a, b = x.b;
                    if (x.m.same)
                    {
                        for (int k = 0; k < a.Length; k++) moved = Math.Max(moved, Math.Max(Lift(a[k], y[b[k]]), Lift(b[k], y[a[k]]))); if (!x.joint) continue;
                        double ground = x.m.up ? Levels.kDown : m_OnGround; bool up = false; foreach (int n in x.ja) up |= y[n] - m_Ground[n] > ground; foreach (int n in x.jb) up |= y[n] - m_Ground[n] > ground; if (!up) continue;
                        foreach (int n in x.ja) moved = Math.Max(moved, Lift(n, m_Ground[n] + m_Bridge)); foreach (int n in x.jb) moved = Math.Max(moved, Lift(n, m_Ground[n] + m_Bridge));
                    }
                    else { bool over = x.m.aOver; double top = over ? x.topB : x.topA; foreach (int n in over ? b : a) if (y[n] > top) top = y[n]; top += over ? x.ba : x.ab; foreach (int n in over ? a : b) moved = Math.Max(moved, Lift(n, top)); }
                }
                foreach (var l in m_Lines)
                {
                    for (int i = 1; i < l.Length; i++) Lift(l[i], y[l[i - 1]] - m_Rise[l[i]]); for (int i = l.Length - 2; i >= 0; i--) Lift(l[i], y[l[i + 1]] - m_Rise[l[i + 1]]);
                    foreach (int n in l) if (y[n] - m_Ground[n] > m_Most && m_Counts[n]) return true;
                }
                if (moved < 0.01) return false;
            }
            return false; // it goes on for so long: Levels has to say
        }
    }
}
