using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>Where two tracks of a plan come closer than their widths: one surface, or one over the other.</summary>
    public sealed class Meeting
    {
        public Track a, b;
        /// <summary>Places of a and b beside each other.</summary>
        public int[] ia, ib;
        /// <summary>Where the tracks come together and part again, the first and the last place, between two points where it is there: so heights follow a size without steps.</summary>
        public double[] alongIa, alongIb;
        /// <summary>The places of b beside those two of a.</summary>
        internal double[] beside;
        public bool same, aOver;
        /// <summary>No joint: the two only run beside each other at one height (see Collector).</summary>
        public bool aside;
        /// <summary>A joint that lay on a bridge in the plan that is held.</summary>
        public bool up;
        public V at;
        /// <summary>Metres of each track inside the meeting.</summary>
        public double alongA, alongB;
        public Track Over => aOver ? a : b;
        public Track Under => aOver ? b : a;
    }

    /// <summary>
    /// Heights: the lowest ones that keep every slope and every clearance. Each demand only ever pushes a road up, so pushing until nothing moves gives
    /// the lowest answer. When it never stops, some roads demand of each other to be higher, and the place where it was still pushing says which.
    /// </summary>
    public static class Levels
    {
        /// <summary>Heights are smoothed over this many metres to both sides, and the demands are widened by as much, so that they hold afterwards.</summary>
        private const double kSmooth = 15;
        /// <summary>The same from where two roads come together, which lies between two points. On level land half of it is enough; on hills the lower road climbs beside the bridge too.</summary>
        private static double Wider(Plan plan) => plan.Uneven ? kSmooth : kSmooth / 2;

        /// <summary>Finds the meetings of a finished plan anew, after its lines changed.</summary>
        public static void Again(Plan plan)
        {
            plan.meetings = Meetings(plan);
            foreach (var x in plan.meetings) x.aOver = x.a.y[x.ia[x.ia.Length / 2]] > x.b.y[x.ib[x.ib.Length / 2]];
        }

        /// <summary>Without the roads that pass through where a new highway is cut away later: see Plan.Keep.</summary>
        public static List<Meeting> Meetings(Plan plan)
        {
            var r = new List<Meeting>(); var all = plan.tracks;
            var box = all.Select(t => new[] { t.p.Min(q => q.x), t.p.Min(q => q.z), t.p.Max(q => q.x), t.p.Max(q => q.z) }).ToArray();
            for (int i = 0; i < all.Count; i++)
                for (int j = 0; j < i; j++)
                {
                    if (plan.winds && Spiral.Winds(plan, all[i]) && Spiral.Winds(plan, all[j])) continue; // see below
                    // The two directions of one highway may lie right beside each other: they count as crossing only where they really overlap.
                    Track a = all[i], b = all[j]; double near = (a.width + b.width) / 2 + (Plan.Opposite(a, b) ? -0.5 : 1.5);
                    if (box[i][0] > box[j][2] + near || box[j][0] > box[i][2] + near || box[i][1] > box[j][3] + near || box[j][1] > box[i][3] + near) continue;
                    if (a.kind == Kind.Fixed && b.kind == Kind.Fixed) continue;
                    Pair(plan, a, b, near, r);
                }
            if (plan.winds) Spiral.Meet(plan, r);
            // A road beside a highway has its height all along, also where the two are apart.
            foreach (var t in all.Where(t => t.collector && !plan.winds))
            {
                var host = plan.Out(t)?.host; if (host == null) continue; var beside = new List<Meeting>(); Pair(plan, t, host, t.p.Max(q => (host.At(host.Nearest(q), out _) - q).Length) + 5, beside);
                foreach (var m in beside) { m.same = m.aside = true; r.Add(m); }
            }
            return r;
        }

        /// <summary>Numbers of places by the square of land that they lie in. Kept for each thread and used again and again, because a search asks for hundreds of thousands of them.</summary>
        private sealed class Buckets
        {
            private long[] m_Keys = new long[256];
            private int[] m_First = new int[256], m_Last = new int[256], m_Round = new int[256];
            /// <summary>For each number the next one in the same square, or -1.</summary>
            public int[] next = new int[256];
            /// <summary>The first number in each of the nine squares around the last place that was asked for, or -1.</summary>
            public readonly int[] around = new int[9];
            private int m_Now, m_AtX, m_AtZ;
            private bool m_Known;
            public int Count { get; private set; }

            public void Clear(int most)
            {
                if (next.Length < most) next = new int[2 * most]; int n = m_Keys.Length; while (n < 2 * most) n *= 2;
                if (n > m_Keys.Length) { m_Keys = new long[n]; m_First = new int[n]; m_Last = new int[n]; m_Round = new int[n]; m_Now = 0; }
                if (++m_Now == int.MaxValue) { Array.Clear(m_Round, 0, m_Round.Length); m_Now = 1; } m_Known = false; Count = 0;
            }

            private int Slot(long key) { int mask = m_Keys.Length - 1, i = (int)((ulong)key * 0x9E3779B97F4A7C15UL >> 40) & mask; while (m_Round[i] == m_Now && m_Keys[i] != key) i = i + 1 & mask; return i; }
            private static long Key(int x, int z) => (long)x << 32 ^ (uint)z;

            public void Add(int x, int z, int k)
            {
                long key = Key(x, z); int i = Slot(key); next[k] = -1; Count++;
                if (m_Round[i] == m_Now) next[m_Last[i]] = k; else { m_Round[i] = m_Now; m_Keys[i] = key; m_First[i] = k; } m_Last[i] = k;
            }

            public void Around(int cx, int cz)
            {
                if (m_Known && cx == m_AtX && cz == m_AtZ) return; m_Known = true; m_AtX = cx; m_AtZ = cz; int n = 0;
                for (int x = cx - 1; x <= cx + 1; x++) for (int z = cz - 1; z <= cz + 1; z++) { int i = Slot(Key(x, z)); around[n++] = m_Round[i] == m_Now ? m_First[i] : -1; }
            }
        }
        [ThreadStatic] private static Buckets s_Buckets;

        /// <summary>Adds where one road meets another.</summary>
        internal static void With(Plan plan, Track a, Track b, List<Meeting> to) => Pair(plan, a, b, (a.width + b.width) / 2 + 1.5, to);

        private static void Pair(Plan plan, Track a, Track b, double near, List<Meeting> to)
        {
            // Buckets of b, as wide as the reach. Only its places near the box around a count, and most pairs have none.
            double x0 = 1e18, z0 = 1e18, x1 = -1e18, z1 = -1e18; V[] pa = a.p, pb = b.p; foreach (var q in pa) { if (q.x < x0) x0 = q.x; if (q.x > x1) x1 = q.x; if (q.z < z0) z0 = q.z; if (q.z > z1) z1 = q.z; }
            x0 -= near + 1; z0 -= near + 1; x1 += near + 1; z1 += near + 1; double cell = Math.Max(near, b.step) + 0.01; var grid = s_Buckets ?? (s_Buckets = new Buckets()); grid.Clear(pb.Length);
            for (int k = 0; k < pb.Length; k++) { var q = pb[k]; if (q.x >= x0 && q.x <= x1 && q.z >= z0 && q.z <= z1) grid.Add((int)Math.Floor(q.x / cell), (int)Math.Floor(q.z / cell), k); }
            if (grid.Count == 0) return;
            var ia = new List<int>(); var ib = new List<int>();
            Action Close = () =>
            {
                if (ia.Count == 0) return;
                var m = new Meeting { a = a, b = b, ia = ia.ToArray(), ib = ib.ToArray(), at = a.p[ia[ia.Count / 2]] };
                Ends(m, near); m.alongA = ia.Count * a.step; m.alongB = (ib.Max() - ib.Min() + 1) * b.step;
                if (plan.Cut(m) || plan.through.Count > 0 && plan.Runs(m)) { ia.Clear(); ib.Clear(); return; }
                foreach (var g in plan.joints)
                    if (g.Has(a, b) && ia.Any(i => (a.p[i] - g.at).Length < g.reach)) { m.same = true; break; }
                m.same |= Whole.Level(plan, a, b, ia.Select(i => a.p[i])) || plan.winds && Spiral.Together(plan, a, b, ia.Select(i => a.p[i]));
                to.Add(m); ia.Clear(); ib.Clear();
            };
            for (int i = 0; i < a.Count; i++)
            {
                double ax = pa[i].x, az = pa[i].z, least = near * near; int cx = (int)Math.Floor(ax / cell), cz = (int)Math.Floor(az / cell), best = -1; grid.Around(cx, cz);
                for (int c = 0; c < 9; c++) for (int k = grid.around[c]; k >= 0; k = grid.next[k]) { double dx = ax - pb[k].x, dz = az - pb[k].z, q = dx * dx + dz * dz; if (q < least) { least = q; best = k; } }
                // A track may meet the same other one twice in a row, at places far apart along it: two meetings.
                if (best < 0) Close(); else { if (ib.Count > 0 && Math.Abs(best - ib[ib.Count - 1]) * b.step > 60) Close(); ia.Add(i); ib.Add(best); }
            }
            Close();
        }

        /// <summary>The place of b beside a point, counted in its points, near the one with number k. off: how far away that is.</summary>
        private static double Beside(Track b, V at, int k, out double off)
        {
            double best = k; off = (b.p[k] - at).Length;
            for (int i = Math.Max(0, k - 3); i < Math.Min(b.Count - 1, k + 3); i++)
            {
                var d = b.p[i + 1] - b.p[i]; double u = Math.Max(0, Math.Min(1, (at - b.p[i]).Dot(d) / Math.Max(1e-9, d.Dot(d)))), q = (b.p[i] + d * u - at).Length; if (q < off) { off = q; best = i + u; }
            }
            return best;
        }

        private static void Ends(Meeting m, double near)
        {
            var on = m.ia.Select((i, n) => Beside(m.b, m.a.p[i], m.ib[n], out _)).ToList(); var ends = new double[2]; var by = new[] { on[0], on[on.Count - 1] };
            for (int e = 0; e < 2; e++)
            {
                int n = e == 0 ? 0 : m.ia.Length - 1, i = m.ia[n], o = i + (e == 0 ? -1 : 1); ends[e] = i; if (o < 0 || o >= m.a.Count) continue;
                Beside(m.b, m.a.p[i], m.ib[n], out double inside); double there = Beside(m.b, m.a.p[o], m.ib[n], out double outside), part = outside - inside < 1e-6 ? 0 : Math.Max(0, Math.Min(1, (near - inside) / (outside - inside)));
                ends[e] = i + (o - i) * part; on.Add(by[e] = on[n] + (there - on[n]) * part);
            }
            m.beside = by; m.alongIa = ends; m.alongIb = new[] { on.Min(), on.Max() };
        }

        private static double At(double[] y, double i) { i = Math.Max(0, Math.Min(y.Length - 1, i)); int k = Math.Min((int)i, y.Length - 2); return y.Length < 2 ? y[0] : y[k] + (y[k + 1] - y[k]) * (i - k); }

        /// <summary>Decides who passes over whom by rank, and tries the other way where that gives nothing or is lower. Null and a reason when nothing fits.</summary>
        public static string Solve(Plan plan, int flips)
        {
            const double sure = 0.6; var order = plan.order; var sides = plan.tracks.Where(Beside).ToList(); foreach (var t in sides) t.sided = false; string why = Choose(plan, flips);
            if (!plan.Uneven || why != null || !plan.mouths.Any(m => m.side != Side.On && Beside(m.host) && m.host.floor == null && Cut(plan, m, sure, kClimbs) > 0)) return why;
            // On sloping land a larger reach can be long in coming, so there the joints are kept of one kind as those of a highway are, as long as that does not lift the highway.
            double up = Highest(plan); foreach (var t in sides) t.sided = true; plan.order = order; if (Choose(plan, flips) == null && Highest(plan) < up + 1) return null;
            foreach (var t in sides) t.sided = false; plan.order = order; why = Choose(plan, flips); if (why != null || plan.faults != null) return why;
            // A new highway has all the room that a larger reach takes.
            return plan.tracks.Any(t => t.kind == Kind.Main && t.floor != null) ? null : Folded(plan, sure);
        }

        /// <summary>The most that a highway lies over its land, or over where it lay before.</summary>
        private static double Highest(Plan plan)
        {
            double r = plan.Raised(); foreach (var t in plan.tracks) if (t.kind == Kind.Main && t.floor == null && t.y != null) for (int i = 0; i < t.Count; i++) r = Math.Max(r, t.y[i] - plan.Real(t, i)); return r;
        }

        private static string Choose(Plan plan, int flips)
        {
            // Other bridges can move the ends of the roads by more than 100 m, so an order that was asked for is only left where it does not fit.
            // Even then as few of them as possible change: first one alone, and only where that is not enough all are chosen anew.
            if (plan.order != null) { string no = Lay(plan, 0); if (no == null || plan.faults != null) return no; if (flips > 0 && Lay(plan, kOne) == null) return null; plan.order = null; }
            return Lay(plan, flips);
        }

        /// <summary>For flips: change one bridge of the order that was asked for.</summary>
        private const int kOne = -1;

        private static string Lay(Plan plan, int flips)
        {
            // A new highway is drawn much longer than it is built. How long it is built depends on its heights, so roads far out count only once it
            // turns out to reach them.
            plan.Keep(false); string why = Settle(plan, flips);
            for (int turn = 0; turn < 4 && why == null && plan.Keep(true); turn++) why = Settle(plan, flips);
            // It still grows, so nobody has looked at what it reaches now.
            return why ?? (plan.Tails && plan.Keep(true) ? "a road that bends gets longer and longer" : null);
        }

        private static string Settle(Plan plan, int flips)
        {
            var zones = plan.meetings = Meetings(plan); Layers.Order(plan);
            foreach (var m in zones)
            {
                double ra = plan.Rank(m.a, m.ia[m.ia.Length / 2]), rb = plan.Rank(m.b, m.ib[m.ib.Length / 2]);
                m.aOver = ra > rb;
            }
            Layers.Dig(plan); plan.rough = null; var usual = zones.Select(m => m.aOver).ToArray();
            if (plan.order != null) foreach (var m in zones) if (!Sure(plan, m)) { m.aOver = !m.aOver; if (!plan.order.Contains(Name(plan, zones, m))) m.aOver = !m.aOver; }
            var set = new HashSet<Meeting>(); Dictionary<Mouth, double> ends = null; plan.arches.Clear();
            if (plan.stack.Count > 0)
            {
                // Without the levels first, to see how high the ends of those ramps lie by themselves.
                if (Heights(plan) == null) ends = Stack.Ends(plan); set = Stack.Set(plan, out string no); if (no != null) return no; Layers.Dig(plan); plan.rough = null;
                for (int i = 0; i < zones.Count; i++) if (set.Contains(zones[i])) usual[i] = zones[i].aOver; // asked for, so not swapped by the search
            }
            plan.rough = null; foreach (var m in zones) m.up = plan.order != null && Joint(m) && !Halves(m) && plan.order.Contains(Name(plan, zones, m) + kUp);
            string why = Heights(plan); double cost = why == null ? Cost(plan) : 1e12;
            if (flips == kOne && why != null)
            {
                Meeting one = null;
                foreach (var m in zones)
                {
                    if (set.Contains(m) || Sure(plan, m)) continue;
                    m.aOver = !m.aOver; double c = Heights(plan) == null ? Cost(plan) : 1e12; m.aOver = !m.aOver; if (c < cost) { cost = c; one = m; }
                }
                if (one != null) { one.aOver = !one.aOver; why = null; }
            }
            if (flips > 0)
                for (int sweep = 0; sweep < flips; sweep++)
                {
                    bool better = false;
                    foreach (var m in zones)
                    {
                        if (set.Contains(m) || Sure(plan, m)) continue;
                        m.aOver = !m.aOver;
                        string w = Heights(plan); double c = w == null ? Cost(plan) : 1e12;
                        if (c < cost - 1) { cost = c; why = null; better = true; } else m.aOver = !m.aOver;
                    }
                    if (!better) break;
                }
            plan.swapped.Clear(); plan.swapped.AddRange(zones.Where((m, i) => m.aOver != usual[i]).Select(m => Name(plan, zones, m)));
            string last = Heights(plan);
            if (last != null) return why ?? last;
            plan.swapped.AddRange(zones.Where(m => Joint(m) && !Halves(m) && OnBridge(plan, m)).Select(m => Name(plan, zones, m) + kUp));
            if (set.Count > 0)
            {
                string lifted = ends == null ? null : Stack.Lifted(plan, ends); if (lifted != null) { if (plan.faults == null) return lifted; plan.Note(lifted, 2); }
                foreach (var x in Stack.Arches(plan)) plan.arches[x.Key] = x.Value; plan.rough = null;
                if (plan.arches.Count > 0 && (Heights(plan) != null || ends != null && lifted == null && Stack.Lifted(plan, ends) != null)) { plan.arches.Clear(); plan.rough = null; Heights(plan); }
            }
            Smooth(plan);
            string cut = plan.Uneven ? null : Folded(plan, 0.2); if (cut != null) { if (plan.faults == null) return cut; plan.Note(cut, 2); }
            string low = Layers.Reached(plan); if (plan.faults == null) return low; plan.Note(low, 3); return null;
        }

        /// <summary>The heights once more, with every road at least as high as Plan.arches says. Who passes over whom stays.</summary>
        internal static string Arched(Plan plan) { plan.rough = null; string why = Heights(plan); if (why != null) return why; Smooth(plan); return Layers.Reached(plan); }

        /// <summary>Whether it is settled which of the two passes over the other.</summary>
        private static bool Sure(Plan plan, Meeting m) => m.same || plan.locked.Contains(m.a.name + "/" + m.b.name) || plan.locked.Contains(m.b.name + "/" + m.a.name) || Layers.Keeps(plan, m);

        /// <summary>Behind the name of a joint in Plan.swapped: it lies on a bridge.</summary>
        private const string kUp = " up";
        private static bool OnBridge(Plan plan, Meeting m) => m.ia.Min(i => m.a.y[i] - plan.Ground(m.a, i)) > 2;

        /// <summary>A crossing with its upper road first, as Plan.swapped has it.</summary>
        private static string Name(Plan plan, List<Meeting> all, Meeting m) { var same = all.Where(x => !x.same && x.a == m.a && x.b == m.b).ToList(); int n = same.IndexOf(m); if (plan.mirror && n >= 0) n = same.Count - 1 - n; return m.Over.name + "/" + m.Under.name + (n > 0 ? "#" + (n + 1) : ""); }

        /// <summary>Metres of height, added up along every road.</summary>
        private static double Cost(Plan plan) { double c = 0; foreach (var t in plan.tracks) for (int i = 0; i < t.Count; i++) c += Math.Abs(t.y[i] - plan.Ground(t, i)) * t.step; return c; }

        /// <summary>What stays the same for a meeting while the heights are worked out: the ends of its places, and for a joint the stretches that have to be of one kind.</summary>
        private struct Known { public int upFrom, upTo, lowFrom, lowTo; public int[] ra, rb, off, all; public Track ramp, host, low; public double top; }

        private static Known Know(Plan plan, Meeting m)
        {
            var r = new Known(); if (Joint(m)) { r.ra = Stretch(plan, m, m.a, m.b, m.ia); r.rb = Stretch(plan, m, m.b, m.a, m.ib); } else if (m.same && !m.aside && plan.real == null) { Bridged(plan, m, ref r); if (plan.clears) Clears(plan, m, ref r); }
            if (!m.same) { Span(m.aOver ? m.ia : m.ib, out r.upFrom, out r.upTo); Span(m.aOver ? m.ib : m.ia, out r.lowFrom, out r.lowTo); } return r;
        }

        /// <summary>A ramp at a highway that is there already and is a bridge along the whole joint. OneKind can't lift that highway, but the ramp has to be a bridge just as far: it came down to the ground too soon, and the game refused the joint (owner, 29 December 2026).</summary>
        private static void Bridged(Plan plan, Meeting m, ref Known r)
        {
            Track ramp = m.a.kind == Kind.Ramp ? m.a : m.b, host = ramp == m.a ? m.b : m.a; if (ramp.kind != Kind.Ramp || ramp.level || host.kind != Kind.Main || host.floor == null || host.street) return;
            var at = Stretch(plan, m, host, ramp, host == m.a ? m.ia : m.ib); var g = plan.Grounds(host); double low = 1e9; for (int i = at[0]; i <= at[1]; i++) { if (host.floor[i] - g[i] < kCut + 0.1) return; low = Math.Min(low, host.floor[i]); }
            r.ramp = ramp; r.off = Stretch(plan, m, ramp, host, ramp == m.a ? m.ia : m.ib); r.off = new[] { Math.Max(0, r.off[0] - 3), Math.Min(ramp.Count - 1, r.off[1] + 3) }; r.top = low;
        }

        /// <summary>For Plan.clears: a joint of a ramp with a highway that is there, with the stretch of both that has to be of one kind, and on the highway a little before the node too. See Splits.</summary>
        private static void Clears(Plan plan, Meeting m, ref Known r)
        {
            Track ramp = m.a.kind == Kind.Ramp ? m.a : m.b, host = ramp == m.a ? m.b : m.a; if (!There(ramp, host)) return; int more = (int)Math.Ceiling(kBefore / host.step);
            r.host = host; if (r.ramp == null) r.off = Stretch(plan, m, ramp, host, ramp == m.a ? m.ia : m.ib); var at = Stretch(plan, m, host, ramp, host == m.a ? m.ia : m.ib); r.all = new[] { Math.Max(0, at[0] - more), Math.Min(host.Count - 1, at[1] + more) }; r.low = ramp;
        }
        private static bool There(Track ramp, Track host) => ramp.kind == Kind.Ramp && !ramp.level && host.kind == Kind.Main && host.floor != null && !host.street;
        /// <summary>Whether a highway that is there was raised at a joint.</summary>
        internal static bool Clearable(Plan plan) => plan.mouths.Any(x => { if (x.side == Side.On || !There(x.ramp, x.host)) return false; int i = x.host.Index(x.station); return x.host.y[i] - x.host.floor[i] > kRaised; });
        private const double kRaised = 0.5;
        /// <summary>Lifts such a joint until all of it is a bridge, where the highway was raised and the game would cut one of the two in it.</summary>
        private static double Clear(Plan plan, in Known k)
        {
            double lo = 1e9, hi = -1e9, bridge = OnBridge(plan), moved = 0; bool raised = false;
            for (int i = k.all[0]; i <= k.all[1]; i++) { double y = k.host.y[i] - plan.Ground(k.host, i); lo = Math.Min(lo, y); hi = Math.Max(hi, y); if (k.host.y[i] - k.host.floor[i] > kRaised) raised = true; }
            for (int i = k.off[0]; i <= k.off[1]; i++) { double y = k.low.y[i] - plan.Ground(k.low, i); lo = Math.Min(lo, y); hi = Math.Max(hi, y); }
            if (!raised || lo >= bridge || hi < kCut - (plan.Uneven ? 0.6 : 0.2)) return 0;
            for (int i = k.all[0]; i <= k.all[1]; i++) moved = Math.Max(moved, Lift(k.host, i, plan.Ground(k.host, i) + bridge)); for (int i = k.off[0]; i <= k.off[1]; i++) moved = Math.Max(moved, Lift(k.low, i, plan.Ground(k.low, i) + bridge)); return moved;
        }

        private static void Span(int[] l, out int from, out int to) { from = to = l[0]; foreach (int i in l) { if (i < from) from = i; if (i > to) to = i; } }

        /// <summary>The reason when a plan is turned down in a hurry.</summary>
        internal const string kHopeless = "too steep to fit";

        // This is where a search spends most of its time, so nothing here makes a text or a list before it is needed: only what was the last to push is noted.
        private static string Heights(Plan plan)
        {
            // Most tries of a search fail, and this sees it in a small part of the time.
            if (plan.hurry && plan.faults == null && Rough.Hopeless(plan, Wider(plan))) return kHopeless;
            foreach (var t in plan.tracks)
            {
                if (t.kind == Kind.Fixed) continue; t.pinned = plan.pinned && Plan.Stays(t);
                if (t.y == null || t.y.Length != t.Count) t.y = new double[t.Count];
                plan.arches.TryGetValue(t, out var arch); var low = plan.Lows(t); var y = t.y; if (arch == null) Array.Copy(low, y, y.Length); else for (int i = 0; i < y.Length; i++) y[i] = Math.Max(arch[i], low[i]);
            }
            var tracks = plan.tracks.ToArray(); var meetings = plan.meetings.ToArray(); var known = new Known[meetings.Length]; for (int n = 0; n < known.Length; n++) known[n] = Know(plan, meetings[n]); double wider = Wider(plan);
            Meeting pusher = null; bool join = false; Track highest = null; int highAt = 0; double highBy = 0, most = 0; Meeting above = plan.stuck = null;
            Func<string> pushed = () => pusher == null ? null : join ? $"{pusher.a.name} and {pusher.b.name} have to join on the ground or on a bridge" : pusher.same ? $"{pusher.a.name} and {pusher.b.name} have to be level" : $"{pusher.Over.name} has to pass over {pusher.Under.name}";
            for (int turn = 0; turn < 500; turn++)
            {
                double moved = 0;
                for (int n = 0; n < meetings.Length; n++)
                {
                    var m = meetings[n]; double[] a = m.a.y, b = m.b.y; double before = moved;
                    if (m.same)
                    {
                        int[] ia = m.ia, ib = m.ib;
                        for (int k = 0; k < ia.Length; k++)
                        {
                            double ya = a[ia[k]], yb = b[ib[k]]; if (ya == yb) continue; if (ya < yb ? m.a.pinned : m.b.pinned) { if (Held(m, k) is string no) return no; continue; } double d = ya < yb ? Lift(m.a, ia[k], yb) : Lift(m.b, ib[k], ya); if (d > moved) moved = d;
                        }
                        // Up to where they part, which is between two points: the next one is as high as it has to be for that.
                        for (int e = 0; e < 2; e++)
                        {
                            double sa = m.alongIa[e], sb = m.beside[e], ha = At(a, sa), hb = At(b, sb); int oa = e == 0 ? (int)Math.Floor(sa) : (int)Math.Ceiling(sa), ob = sb < m.ib[e == 0 ? 0 : m.ib.Length - 1] ? (int)Math.Floor(sb) : (int)Math.Ceiling(sb);
                            if (hb > ha && oa >= 0 && oa < a.Length) moved = Math.Max(moved, Lift(m.a, oa, hb - plan.Rise(m.a, oa) * Math.Abs(oa - sa))); if (ha > hb && ob >= 0 && ob < b.Length) moved = Math.Max(moved, Lift(m.b, ob, ha - plan.Rise(m.b, ob) * Math.Abs(ob - sb)));
                        }
                    }
                    else
                    {
                        Track up = m.Over, low = m.Under; double[] yu = up.y, yl = low.y; if (Stood(plan, m)) continue;
                        double[] eu = m.aOver ? m.alongIa : m.alongIb, el = m.aOver ? m.alongIb : m.alongIa;
                        int wide = (int)Math.Ceiling(kSmooth / low.step); double from = el[0] - wider / low.step, to = el[1] + wider / low.step, top = Math.Max(At(yl, from), At(yl, to));
                        for (int i = Math.Max(0, (int)Math.Ceiling(from)), e = Math.Min(low.Count - 1, (int)to); i <= e; i++) if (yl[i] > top) top = yl[i];
                        double? bridge = Layers.Bridge(plan, low, Math.Max(0, known[n].lowFrom - wide), Math.Min(low.Count - 1, known[n].lowTo + wide)); top += plan.Clear(low, up);
                        if (up.kind == Kind.Fixed) { double least = 1e9; foreach (int i in m.aOver ? m.ia : m.ib) least = Math.Min(least, yu[i]); if (least < top - 0.05) { plan.stuck = m; return FormattableString.Invariant($"{low.name} does not fit under {up.name} at {m.at}: {top - least:0.0} m too high"); } }
                        else if (up.pinned) { foreach (int i in m.aOver ? m.ia : m.ib) if (yu[i] < top - kGives) return $"{up.name} would have to be raised to pass over {low.name}"; }
                        else
                        {
                            // The points just outside are as high as they have to be for the road to be up at the edge.
                            from = eu[0] - wider / up.step; to = eu[1] + wider / up.step;
                            for (int i = Math.Max(0, (int)Math.Floor(from)), e = Math.Min(up.Count - 1, (int)Math.Ceiling(to)); i <= e; i++) { double d = Lift(up, i, top - plan.Rise(up, i) * Math.Max(0, Math.Max(from - i, i - to))); if (d > moved) moved = d; }
                            if (bridge != null) { int more = (int)Math.Ceiling(kSmooth / up.step); for (int i = Math.Max(0, known[n].upFrom - more), e = Math.Min(up.Count - 1, known[n].upTo + more); i <= e; i++) moved = Math.Max(moved, Lift(up, i, plan.Real(up, i) + bridge.Value)); }
                        }
                    }
                    if (moved > before) { pusher = m; join = false; if (!m.same) above = m; }
                }
                for (int n = 0; n < meetings.Length; n++) if (known[n].ramp != null)
                {
                    var k = known[n]; double up = 0; for (int i = k.off[0]; i <= k.off[1]; i++) up = Math.Max(up, Lift(k.ramp, i, Math.Min(k.top, plan.Ground(k.ramp, i) + kCut + (plan.Uneven ? 0.7 : 0.4)))); if (up > 0) { moved = Math.Max(moved, up); pusher = meetings[n]; join = true; }
                }
                if (plan.clears) for (int n = 0; n < meetings.Length; n++) if (known[n].host != null) { double up = Clear(plan, known[n]); if (up > 0) { moved = Math.Max(moved, up); pusher = meetings[n]; join = true; } }
                for (int n = 0; n < meetings.Length; n++) if (known[n].ra != null) { double up = OneKind(plan, meetings[n], known[n].ra, known[n].rb); if (up > 0) { moved = Math.Max(moved, up); pusher = meetings[n]; join = true; } }
                foreach (var t in tracks)
                {
                    if (t.kind == Kind.Fixed || t.pinned) continue;
                    double g = plan.Slope(t) * t.step; var y = t.y; var own = plan.Own(t);
                    if (own != null) { for (int i = 1; i < y.Length; i++) y[i] = Math.Max(y[i], y[i - 1] - own[i]); for (int i = y.Length - 2; i >= 0; i--) y[i] = Math.Max(y[i], y[i + 1] - own[i + 1]); continue; }
                    for (int i = 1; i < y.Length; i++) { double least = y[i - 1] - g; if (y[i] < least) y[i] = least; }
                    for (int i = y.Length - 2; i >= 0; i--) { double least = y[i + 1] - g; if (y[i] < least) y[i] = least; }
                }
                foreach (var t in tracks) if (t.kind == Kind.Fixed && t.floor != null) { t.floor = null; plan.stuck = plan.meetings.FirstOrDefault(m => !m.same && (m.a == t || m.b == t)); return $"{t.name} would have to be raised: {pushed()} at {pusher?.at ?? new V()}"; }
                if (moved < 0.01)
                {
                    // The highest place is told, and rounded up: it says what the limit would have to be.
                    Track over = null; int at = 0; double top = plan.highest;
                    foreach (var t in tracks) if (t.kind != Kind.Fixed) { double[] y = t.y, g = plan.Grounds(t); for (int i = 0; i < y.Length; i++) if (y[i] - g[i] > top && plan.Counts(t, i)) { top = y[i] - g[i]; over = t; at = i; } }
                    return over == null ? null : FormattableString.Invariant($"{over.name} is {Math.Ceiling(top - 1e-6):0} m above the ground at {over.p[at]}, and {plan.highest:0.#} m is the most");
                }
                // In a hurry it ends at the limit itself, so it measures like the check above: a floor can lie below the ground.
                bool hurry = plan.hurry && plan.faults == null;
                foreach (var t in tracks) if (t.kind != Kind.Fixed) { double[] y = t.y, f = hurry ? plan.Grounds(t) : plan.Floors(t); for (int i = 0; i < y.Length; i++) { double d = y[i] - f[i]; if (d > most && plan.Counts(t, i)) { most = highBy = d; highest = t; highAt = i; } } }
                if (most > plan.highest + (hurry ? 0.02 : 15)) break; // heights never come down again; further up it only says better by how much
                most = 0;
            }
            plan.stuck = above; return $"too steep to fit: {pushed()} at {pusher?.at ?? new V()}, and there is no room to climb{(highest == null ? "" : $": {highest.name} is already {highBy:0} m above the ground at {highest.p[highAt]}")}";
        }

        /// <summary>At a highway that keeps its line: why the ramp beside it can't be as high as it is there, or null. The two are measured at places up to half a step apart, so on a slope they differ by a little.</summary>
        private static string Held(Meeting m, int k)
        {
            bool a = m.a.pinned; Track host = a ? m.a : m.b, ramp = a ? m.b : m.a; if (ramp.pinned) return null; int i = (a ? m.ia : m.ib)[k], j = (a ? m.ib : m.ia)[k]; double step = Math.Max(i > 0 ? Math.Abs(host.y[i] - host.y[i - 1]) : 0, i < host.Count - 1 ? Math.Abs(host.y[i + 1] - host.y[i]) : 0);
            return ramp.y[j] - host.y[i] <= kGives + 0.6 * step ? null : $"{host.name} would have to be raised at {ramp.name}";
        }
        private const double kGives = 0.15;

        /// <summary>The two halves of a road that part (see Track.loose), or that meet again.</summary>
        private static bool Halves(Meeting m) => m.a.loose == 2 && m.b.loose == 2 && m.a.kind == Kind.Road && m.b.kind == Kind.Road;

        /// <summary>A new ramp beside the highway or ramp that it leaves or joins, or two halves of a road.</summary>
        internal static bool Joint(Meeting m) => m.same && !m.aside && !m.a.level && !m.b.level && m.a.floor == null && m.b.floor == null && (Halves(m) || (m.a.kind == Kind.Ramp || m.b.kind == Kind.Ramp) && m.a.kind != Kind.Fixed && m.b.kind != Kind.Fixed && Ramped(m.a) && Ramped(m.b));
        /// <summary>Whether its joints with ramps are kept of one kind. A frontage road only where Solve found that better.</summary>
        private static bool Ramped(Track t) => t.kind != Kind.Road || t.sided;

        /// <summary>A joint that was on a bridge comes down to the ground only from here, some way below the limit. So it does not go up and down while a size is dragged past that.</summary>
        internal const double kDown = 0.5;
        /// <summary>So far above the land a joint still lies on the ground, and from there on it is a bridge. The land is known every 40 m only, so where it is uneven the real one can lie higher or lower than this by about a metre.</summary>
        internal static double OnGround(Plan plan) => Least(plan) + Lifted(plan);
        private static double Least(Plan plan) => plan.Uneven ? 0.8 : 1.2;
        internal static double OnBridge(Plan plan) => plan.Uneven ? 5.5 : 5;
        /// <summary>Raised by about as much as the lowest bridge is high, the roads that would lie on the ground are bridges just so. Then a joint may be lifted a little until all of it is one, and needs not go up to the next kind for that.</summary>
        private static double Lifted(Plan plan)
        {
            double by = plan.real == null || Layers.Heaps(plan) ? 0 : plan.limits.raise, least = Least(plan), bridge = OnBridge(plan); return by <= kCut - least || by >= bridge + least ? 0 : bridge + least - by;
        }

        /// <summary>
        /// The game cuts a road where it goes from the ground onto a bridge or into a cutting: 2, 4 and 12 m above or below the land. It refuses a joint
        /// with such a cut in the stretch where the two are one surface (seen in its test city on 2026-12-25). So that stretch lies on the ground, or is
        /// lifted until all of it is a bridge. See Limits.Beside.
        /// </summary>
        private static double OneKind(Plan plan, Meeting m, int[] ra, int[] rb)
        {
            double? want = Wants(plan, m, ra, rb); if (want == null) return 0; double least = want.Value, moved = 0;
            foreach (bool a in new[] { true, false })
            {
                Track t = a ? m.a : m.b; var r = a ? ra : rb;
                for (int i = r[0]; i <= r[1]; i++) moved = Math.Max(moved, Lift(t, i, plan.Ground(t, i) + least));
            }
            return moved;
        }

        /// <summary>From how far above the land on all of such a stretch has to lie, or null where it is of one kind already.</summary>
        private static double? Wants(Plan plan, Meeting m, int[] ra, int[] rb)
        {
            double kGround = m.up ? OnGround(plan) - Least(plan) + kDown : OnGround(plan), kBridge = OnBridge(plan), lo = 1e9, hi = -1e9;
            for (int side = 0; side < 2; side++)
            {
                Track t = side == 0 ? m.a : m.b; var r = side == 0 ? ra : rb; double[] h = t.y, g = plan.Grounds(t);
                for (int i = r[0]; i <= r[1]; i++) { double y = h[i] - g[i]; if (y < lo) lo = y; if (y > hi) hi = y; }
            }
            double least = hi <= kGround ? -kGround : kBridge; double? want = lo >= least || hi <= -kBridge && lo > -11.5 || hi <= -Layers.kTunnel - 0.3 ? (double?)null : least;
            return plan.real == null || Layers.Heaps(plan) ? want : Really(plan, m, ra, rb, want);
        }

        /// <summary>
        /// The same for an interchange that is raised or lowered: what is of one kind by the heights that it was worked out for need not be so above the real land. want: what those ask for, and in what this gives, heights count as there.
        /// The cuts are the same below the ground. The mod does tell the game that a road in a ditch lies on the ground (see Ditch), but only once the game has cut it (CourseSplitSystem).
        /// </summary>
        private static double? Really(Plan plan, Meeting m, int[] ra, int[] rb, double? want)
        {
            double lo = 1e9, hi = -1e9, off = -1e9; for (int side = 0; side < 2; side++)
            {
                Track t = side == 0 ? m.a : m.b; var r = side == 0 ? ra : rb; double[] h = t.y, g = plan.Reals(t), f = plan.Grounds(t);
                for (int i = r[0]; i <= r[1]; i++) { double y = h[i] - g[i]; if (y < lo) lo = y; if (y > hi) hi = y; if (g[i] - f[i] > off) off = g[i] - f[i]; }
            }
            double spare = plan.Uneven ? 0.4 : 0, up = kCut - spare, bridge = OnBridge(plan), deep = Layers.kTunnel - spare - 0.2, least = hi > up && lo < bridge ? bridge : lo < -up && hi > -bridge ? -up : lo < -deep && hi > -Layers.kTunnel - spare - 0.3 ? -deep : -1e9;
            return least < -1e8 ? want : Math.Max(want ?? -1e9, least + off);
        }

        /// <summary>Whether the stretch of a joint where the two are one surface is all on the ground or all on a bridge.</summary>
        internal static bool Sound(Plan plan, Meeting m) { var k = Know(plan, m); return k.ra == null || Wants(plan, m, k.ra, k.rb) == null; }

        /// <summary>
        /// How far the lower one of a street and a highway stands above the lowest that it may lie at, all along where they cross, or 0 where it is on the ground. Heights only ever go up, so ramps that are a little too short to come down
        /// lifted the street and all that hangs on it, where a slightly larger interchange has everything on the land (R, 30 December 2026: "it raises the entire thing instead of usign the ground").
        /// </summary>
        /// alone: above the lowest that it could lie at without the interchange, see Alone, and not above the land.
        internal static double Aloft(Plan plan, bool alone = false)
        {
            double r = 0; if (plan.meetings == null) return 0;
            foreach (var m in plan.meetings)
            {
                Track low = m.Under, up = m.Over; if (m.same || !(low.kind == Kind.Road && up.kind == Kind.Main || low.kind == Kind.Main && up.kind == Kind.Road)) continue;
                if (alone && Bridged(plan, m)) continue;
                var at = m.aOver ? m.ib : m.ia; var floor = alone ? Alone(plan, low) : plan.Lows(low); double least = 1e9; foreach (int i in at) least = Math.Min(least, low.y[i] - floor[i]); if (least < 1e8) r = Math.Max(r, least);
            }
            return r > kAloft ? r : 0;
        }
        /// <summary>
        /// Whether the upper road is there already, is a bridge at the crossing, and stays where it is. Then a new street high above the land under it is no fault: nothing that is there was lifted
        /// (R, 30 December 2026: "keep the existing roads height as much as possible"). Over a valley those shapes were red, although only the street stands in the air, on pillars.
        /// </summary>
        private static bool Bridged(Plan plan, Meeting m)
        {
            Track up = m.Over; if (up.kind != Kind.Main || up.floor == null || up.street || m.Under.floor != null || plan.Raised() > Solver.kRaisedFrom) return false;
            var g = plan.Reals(up); foreach (int i in m.aOver ? m.ia : m.ib) if (up.floor[i] - g[i] < kStands) return false; return true;
        }
        /// <summary>From here on the game builds a bridge and no walls.</summary>
        private const double kStands = 8;

        /// <summary>The lowest that a road could lie without this interchange: on the land, or as high as it has to be for a valley, for water or for roads that are there under it, coming down no steeper than it may.</summary>
        private static double[] Alone(Plan plan, Track t)
        {
            // From the land as it is: what heights begin with (Lows) is evened out, and can lie some metres above it already.
            var from = plan.Lows(t); var ground = plan.Grounds(t); var land = t.floor != null ? from /* it is there, and may lie on a bank of its own */ : from.Select((v, i) => Math.Min(v, ground[i])).ToArray();
            var y = land.ToArray(); foreach (var m in plan.meetings) if (!m.same && m.Over == t && m.Under.kind == Kind.Fixed) { double top = (m.aOver ? m.ib : m.ia).Select(i => m.Under.y[i]).DefaultIfEmpty(-1e9).Max() + plan.Clear(m.Under, t); if (top - plan.Clear(m.Under, t) > -1e8 && plan.Clear(m.Under, t) < 100) foreach (int i in m.aOver ? m.ia : m.ib) y[i] = Math.Max(y[i], top); }
            // Over a valley it is held up from both sides. On land that only falls faster than it may, from one: that is no reason to leave the land, and there the other road has to lie on it.
            double[] fore = y.ToArray(), back = y.ToArray(); for (int i = 1; i < y.Length; i++) fore[i] = Math.Max(fore[i], fore[i - 1] - plan.Rise(t, i)); for (int i = y.Length - 2; i >= 0; i--) back[i] = Math.Max(back[i], back[i + 1] - plan.Rise(t, i + 1));
            // What it has to pass over holds it up on both sides.
            double[] over = y.Select((v, i) => v > land[i] + 0.01 ? v : -1e9).ToArray(); for (int i = 1; i < y.Length; i++) over[i] = Math.Max(over[i], over[i - 1] - plan.Rise(t, i)); for (int i = y.Length - 2; i >= 0; i--) over[i] = Math.Max(over[i], over[i + 1] - plan.Rise(t, i + 1));
            return y.Select((v, i) => Math.Max(over[i], Math.Min(fore[i], back[i]))).ToArray();
        }
        /// <summary>As much as a road may lie above uneven land and still be on the ground: see Least.</summary>
        private const double kAloft = 0.8;

        /// <summary>
        /// How badly the ramps lie at their joints with a highway that is there already. That one can't be moved, so OneKind leaves those joints alone, and
        /// where a ramp climbs too soon the game cuts it right behind the joint. It then refuses the joint with "Invalid shape" and "Overlapping items".
        /// Each such joint counts 1 to 2, more the nearer the cut is.
        /// </summary>
        /// <summary>places: gets where they are.</summary>
        internal static double Splits(Plan plan, List<P> places = null)
        {
            // The game moves the end of a bridge up to 8 m out, and the land is not known to the centimetre.
            double sure = plan.Uneven ? 0.6 : 0.2, r = 0;
            foreach (var m in plan.mouths)
            {
                if (m.side == Side.On || m.host.kind != Kind.Main || m.host.floor == null) continue; double worst = Cut(plan, m, sure);
                r += worst; if (worst > 0 && places != null) { V at = m.host.At(m.station, out _); places.Add(new P(at, m.host.Height(m.station))); }
            }
            return r;
        }

        /// <summary>How near to a joint one of its roads is cut between ground and bridge: 0 for not at all, else 1 to 2, more the nearer it is.</summary>
        private static double Cut(Plan plan, Mouth m, double sure, double before = kBefore)
        {
            double far = plan.Beside(m), worst = 0;
            // The highway counts on the other side of the joint too: a cut just before the node folds it as well.
            foreach (int side in new[] { 0, 1, 2 })
            {
                Track t = side == 0 ? m.ramp : m.host; double s = t == m.host ? m.station : m.leaves ? t.first : t.Last; int from = t.Index(s), way = m.leaves == side < 2 ? 1 : -1, n = (int)((side < 2 ? far : before) / t.step); double y = t.y[from] - plan.Real(t, from), low = -1e9, high = 1e9;
                foreach (double cut in s_Cuts) if (y < cut) high = Math.Min(high, cut); else low = Math.Max(low, cut);
                for (int j = 1; j <= n; j++)
                {
                    int i = from + j * way; if (i < 0 || i >= t.Count) break; y = t.y[i] - plan.Real(t, i);
                    if (y > low + sure && y < high - sure || Math.Abs(y - t.y[from] + plan.Real(t, from)) < 0.1) continue;
                    worst = Math.Max(worst, 2 - (double)j / n); break;
                }
            }
            return worst;
        }

        /// <summary>
        /// Why a ramp can't meet its frontage road where it is, or null. That road climbs to the road over the highway right behind its ramps, and where it is cut in their joint the game refuses it (31 December 2026).
        /// Lifting the joint until all of it is a bridge lifts the highway beside it too, so the ramp has to meet the road further out.
        /// </summary>
        private static string Folded(Plan plan, double sure)
        {
            foreach (var m in plan.mouths)
            {
                if (m.side == Side.On || !Beside(m.host) || m.host.floor != null || Cut(plan, m, sure, kClimbs) == 0) continue; double high = Math.Abs(m.host.Height(m.station) - plan.Real(m.host, m.host.Index(m.station)));
                return FormattableString.Invariant($"{m.ramp.name}: {Math.Ceiling(Math.Max(1, high) / Math.Max(0.02, plan.Slope(m.host)) / 4):0} m too little room before the road, take a larger reach");
            }
            return null;
        }

        /// <summary>A one-way frontage road takes ramps at its side, as a highway does; other streets meet them at a junction.</summary>
        private static bool Beside(Track t) => t.kind == Kind.Road && !t.twoWay && t.name.StartsWith(Frontage.kRoad, StringComparison.Ordinal);

        /// <summary>So far before a joint a cut still folds it. The game moves the end of a bridge up to 8 m, and the wider road needs some metres too.</summary>
        private const double kBefore = 20, kClimbs = 30 /* at a frontage road, which climbs right behind it */;
        /// <summary>So far above or below the land the game cuts a road in two.</summary>
        private const double kCut = 3.8;
        private static readonly double[] s_Cuts = { -Layers.kTunnel, -kCut, kCut };

        /// <summary>The part of a road that has to stay of one kind at a joint: where the two are one surface, and on until their borders have met.</summary>
        internal static int[] Stretch(Plan plan, Meeting m, Track t, Track other, int[] at)
        {
            int more = (int)(10 / t.step), a = at.Min() - more, b = at.Max() + more;
            foreach (var x in plan.mouths)
            {
                if (x.side == Side.On || !(x.ramp == t && x.host == other || x.host == t && x.ramp == other)) continue;
                double s = x.host == t ? x.station : x.leaves ? t.first : t.Last, far = plan.Beside(x); int i = t.Index(s), k = t.Index(s + (x.leaves ? far : -far));
                if (i < a - 2 || i > b + 2) continue; a = Math.Min(a, k); b = Math.Max(b, k);
            }
            return new[] { Math.Max(0, a), Math.Min(t.Count - 1, b) };
        }

        /// <summary>A bridge of the city between two roads that are there, where the interchange does not change the height of its own: it stands already, so nothing asks for more room.</summary>
        private static bool Stood(Plan plan, Meeting m)
        {
            if (m.a.kind == Kind.Fixed == (m.b.kind == Kind.Fixed) || plan.real != null) return false; bool a = m.a.kind != Kind.Fixed; Track t = a ? m.a : m.b, o = a ? m.b : m.a; if (t.floor == null) return false;
            int[] on = a ? m.ia : m.ib, by = a ? m.ib : m.ia; bool over = m.Over == t;
            for (int n = 0; n < on.Length; n++) { int i = on[n]; if ((over ? t.floor[i] - o.y[by[n]] : o.y[by[n]] - t.floor[i]) < kStood || !over && t.y[i] > t.floor[i] + 0.05) return false; }
            return true;
        }
        private const double kStood = 4;

        private static double Lift(Track t, int i, double h)
        {
            double d = h - t.y[i];
            if (d <= 0 || t.pinned) return 0;
            if (t.kind == Kind.Fixed) { if (d > 0.05) t.floor = t.y; return 0; } // noted, and answered after this round
            t.y[i] = h;
            return d;
        }

        /// <summary>Slopes begin and end gradually. Where roads are one surface they stay level with each other.</summary>
        private static void Smooth(Plan plan)
        {
            foreach (var t in plan.tracks)
            {
                if (t.kind == Kind.Fixed || t.pinned) continue;
                int w = Math.Max(1, (int)Math.Round(kSmooth / t.step)); var y = new double[t.Count];
                for (int i = 0; i < t.Count; i++)
                {
                    // At its ends the window gets narrower on both sides, so that the end itself stays.
                    int k = Math.Min(w, Math.Min(i, t.Count - 1 - i)); double s = 0;
                    for (int j = i - k; j <= i + k; j++) s += t.y[j];
                    y[i] = s / (2 * k + 1);
                }
                t.y = y;
            }
            // Where roads are one surface, the one that carries on leads: a highway before a ramp, and a ramp that others fork from before those.
            // What that moves the other one by fades out along it, so that it gets no step where they part.
            var same = plan.meetings.Where(m => m.same && m.a.kind != Kind.Fixed && m.b.kind != Kind.Fixed).ToList();
            foreach (var t in plan.tracks.OrderBy(t => Depth(plan, t, 0)))
            {
                if (t.kind == Kind.Fixed || t.pinned) continue;
                var by = new double[t.Count]; var set = new bool[t.Count]; bool any = false;
                foreach (var m in same)
                {
                    if (m.a != t && m.b != t) continue;
                    Track lead = m.a == t ? m.b : m.a; if (plan.Leads(t, lead)) continue;
                    int[] il = m.a == t ? m.ib : m.ia, io = m.a == t ? m.ia : m.ib; int from = Math.Max(0, il.Min() - 2), to = Math.Min(lead.Count - 1, il.Max() + 2);
                    for (int i = io.Min(), e = io.Max(); i <= e; i++)
                    {
                        if (set[i]) continue;
                        int n = from; for (int k = from; k <= to; k++) if ((lead.p[k] - t.p[i]).Length < (lead.p[n] - t.p[i]).Length) n = k;
                        by[i] = lead.Height(lead.Station(n) + (t.p[i] - lead.p[n]).Dot(V.Along(lead.heading[n]))) - t.y[i]; set[i] = any = true;
                    }
                }
                if (!any) continue;
                var last = new int[t.Count]; for (int i = 0, l = -1; i < t.Count; i++) { if (set[i]) l = i; last[i] = l; }
                for (int i = t.Count - 1, next = -1; i >= 0; i--)
                {
                    if (set[i]) { next = i; continue; }
                    double before = last[i] < 0 ? 0 : by[last[i]] * Math.Max(0, 1 - (i - last[i]) * t.step / kFade), after = next < 0 ? 0 : by[next] * Math.Max(0, 1 - (next - i) * t.step / kFade);
                    t.y[i] += last[i] >= 0 && next >= 0 && (next - last[i]) * t.step < kFade ? by[last[i]] + (by[next] - by[last[i]]) * (i - last[i]) / (next - last[i]) : before + after;
                }
                for (int i = 0; i < t.Count; i++) if (set[i]) t.y[i] += by[i];
            }
        }

        private const double kFade = 80;

        /// <summary>Highways first, then normal roads, then ramps, and those that fork from another ramp after it.</summary>
        private static int Depth(Plan plan, Track t, int deep)
        {
            if (t.kind == Kind.Main) return 0; if (t.kind == Kind.Road) return 1; int r = 2;
            if (deep < 5) foreach (var m in plan.mouths) if (m.ramp == t && m.side != Side.On && m.host.kind == Kind.Ramp) r = Math.Max(r, 1 + Depth(plan, m.host, deep + 1));
            return r;
        }
    }
}
