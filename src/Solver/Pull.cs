using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>
    /// Pulls a ramp through a place, and the whole ramp gives way. What is kept as small as it can be is not how far the line moves but how fast its bend changes against the
    /// bend it had: so the change spreads from end to end, and there is no bulge. Its ends stay where they are and point where they did. Where a bend would get tighter than
    /// the least, the ends slide along their roads, only as far as that takes.
    /// </summary>
    internal sealed class Pull
    {
        /// <summary>Of the ramp, evenly in its length: that many pieces. The bend grows or falls evenly within each.</summary>
        private readonly int m_Parts; private const int kFewest = 60, kMostParts = 240; private const double kPiece = 8;
        private const double kStep = 8, kClose = 0.005, kLoose = 0.5;

        /// <summary>Where the ramp begins and ends, and how it points there, when its end has slid so many metres along its road.</summary>
        public Func<double, KeyValuePair<V, double>> start, stop;
        /// <summary>The bend at each place, times the length: how it was, and what is added.</summary>
        private double[] m_Was, m_More;
        private double m_Length, m_At, m_Out, m_In, m_Full;
        /// <summary>How much of it stays straight at each end.</summary>
        public double stub;
        /// <summary>Whether it begins and ends at a road that ramps leave and join, with a straight piece, and not at a junction.</summary>
        public bool joinsOut = true, joinsIn = true;
        /// <summary>The tightest bend that is allowed, and how far the ends may slide.</summary>
        public double least;
        /// <summary>From where to where each end may slide, in metres along its road.</summary>
        public double[] roomOut = { 0, 0 }, roomIn = { 0, 0 };
        /// <summary>For a ramp that turns one way only: how round it may be the other way, so that it stays one curve and does not become an S. 0: as it likes.</summary>
        public double back;

        /// <summary>places: how the ramp runs now. at: where along it it is held, from 0 to 1.</summary>
        public Pull(IList<V> places, IList<double> headings, double length, double at)
        {
            m_Parts = Math.Max(kFewest, Math.Min(kMostParts, (int)(length / kPiece))); m_More = new double[m_Parts + 1]; m_Length = length; m_At = at; int n = places.Count - 1; m_Was = new double[m_Parts + 1]; m_Full = headings[n] - headings[0];
            Func<double, double> head = t => { double f = Math.Max(0, Math.Min(t, 1)) * n; int i = Math.Min(n - 1, (int)f); return headings[i] + (headings[i + 1] - headings[i]) * (f - i); };
            double w = 1.0 / m_Parts; for (int i = 1; i < m_Parts; i++) m_Was[i] = (head((i + 0.75) * w) - head((i - 0.75) * w)) / (1.5 * w);
            // What was lost by that goes back in evenly, so that it turns by as much as before.
            double sum = m_Was.Sum() * w; if (Math.Abs(sum) > 0.01) for (int i = 1; i < m_Parts; i++) m_Was[i] *= m_Full / sum;
        }

        private double[] Pack() { var x = new double[m_Parts + 5]; Array.Copy(m_More, x, m_Parts + 1); x[m_Parts + 1] = m_Length / 100; x[m_Parts + 2] = m_At; x[m_Parts + 3] = m_Out / 100; x[m_Parts + 4] = m_In / 100; return x; }
        private void Unpack(double[] x) { Array.Copy(x, m_More, m_Parts + 1); m_Length = x[m_Parts + 1] * 100; m_At = Math.Max(0.02, Math.Min(0.98, x[m_Parts + 2])); m_Out = x[m_Parts + 3] * 100; m_In = x[m_Parts + 4] * 100; }

        /// <summary>The line for these values, with its heading at each place, so many places for each piece.</summary>
        private void Line(double[] x, int fine, out V[] p, out double[] h)
        {
            var s = start(x[m_Parts + 3] * 100); int n = m_Parts * fine; p = new V[n + 1]; h = new double[n + 1]; p[0] = s.Key; h[0] = s.Value; double w = 1.0 / m_Parts, step = w / fine, length = x[m_Parts + 1] * 100;
            V last = V.Along(h[0]); // each step begins as the one before ended
            for (int i = 0; i < m_Parts; i++)
            {
                double a = m_Was[i] + x[i], b = m_Was[i + 1] + x[i + 1], from = h[i * fine];
                for (int k = 1; k <= fine; k++)
                {
                    double f0 = (k - 1.0) / fine, f1 = (double)k / fine, half = (f0 + f1) / 2; int j = i * fine + k; h[j] = from + (a * f1 + (b - a) * f1 * f1 / 2) * w;
                    V now = V.Along(h[j]); p[j] = p[j - 1] + (last + V.Along(from + (a * half + (b - a) * half * half / 2) * w) * 4 + now) * (length * step / 6); last = now;
                }
            }
        }

        private double[] Miss(double[] x, V to) { Line(x, 1, out var p, out var h); return Miss(x, to, p, h); }
        /// <summary>The place on the line so far along it, from 0 to 1.</summary>
        private V Lies(double[] x, double along, V[] p, double[] h)
        {
            double f = Math.Max(0, Math.Min(along, 0.99999)) * m_Parts; int i = (int)f; f -= i;
            // Between two places on a curve through them, not on the chord.
            double l = x[m_Parts + 1] * 100 / m_Parts; V a = p[i], d = p[i + 1], va = V.Along(h[i]) * l, vd = V.Along(h[i + 1]) * l; double g = f * f, c = g * f;
            return a * (2 * c - 3 * g + 1) + va * (c - 2 * g + f) + d * (3 * g - 2 * c) + vd * (c - g);
        }
        /// <summary>How far it is from what it has to do. First its end. Then the place that it is held at. When all of it moves, in place of that: how far each of some places is beside where it should be.</summary>
        private double[] Miss(double[] x, V to, V[] p, double[] h)
        {
            var e = stop(x[m_Parts + 4] * 100); var r = new double[3 + Rows]; r[0] = (p[m_Parts].x - e.Key.x) / 100; r[1] = (p[m_Parts].z - e.Key.z) / 100; r[2] = h[m_Parts] - e.Value - Turns;
            if (m_Places == null) { V at = Lies(x, x[m_Parts + 2], p, h); r[3] = (at.x - to.x) / 100; r[4] = (at.z - to.z) / 100; }
            else for (int k = 0; k < m_Places.Length; k++) r[3 + k] = (Lies(x, s_Along[k], p, h) - m_Places[k] - to).Dot(m_Asides[k]) / 100;
            return r;
        }
        /// <summary>The same for a line that only begins elsewhere: x with its first end slid to where y has it. It keeps its form and turns with its road, so it isn't laid again.</summary>
        private double[] Slid(double[] y, double[] x, V to, V[] p, double[] h)
        {
            var was = start(x[m_Parts + 3] * 100); var now = start(y[m_Parts + 3] * 100); double turn = now.Value - was.Value, sin = Math.Sin(turn), cos = Math.Cos(turn); Func<V, V> goes = v => { V a = v - was.Key; return now.Key + new V(a.x * cos - a.z * sin, a.x * sin + a.z * cos); };
            var e = stop(y[m_Parts + 4] * 100); var r = new double[3 + Rows]; V end = goes(p[m_Parts]); r[0] = (end.x - e.Key.x) / 100; r[1] = (end.z - e.Key.z) / 100; r[2] = h[m_Parts] + turn - e.Value - Turns;
            if (m_Places == null) { V at = goes(Lies(x, x[m_Parts + 2], p, h)); r[3] = (at.x - to.x) / 100; r[4] = (at.z - to.z) / 100; }
            else for (int k = 0; k < m_Places.Length; k++) r[3 + k] = (goes(Lies(x, s_Along[k], p, h)) - m_Places[k] - to).Dot(m_Asides[k]) / 100;
            return r;
        }
        private int Rows => m_Places?.Length ?? 2;

        /// <summary>When all of it moves: some places along it, where they were, and which way is aside there. How hard they are held to their distance from each other, how easily the ends slide then, and how far its middle may stay behind, to which 15 percent of the way are added.</summary>
        private static readonly double[] s_Along = { 0.2, 0.3, 0.4, 0.5, 0.6, 0.7, 0.8 }; private const double kRigid = 10000, kLag = 5, kEasily = 1e-3; private V[] m_Places, m_Asides; private double? m_StayOut, m_StayIn;

        /// <summary>All of it goes that way, as much in its shape as it can, and the ends slide along their roads. The result is how far it came, from 0 to 1.</summary>
        public double Move(V by)
        {
            Line(Pack(), 1, out var p, out var h); m_Places = s_Along.Select(t => Lies(Pack(), t, p, h)).ToArray(); m_Asides = s_Along.Select(t => V.Right(h[(int)(t * m_Parts)])).ToArray();
            double r = To(new V(0, 0), by); m_Places = null; return r;
        }
        /// <summary>Full turns that the headings at both ends don't show.</summary>
        private double Turns => m_Turns ?? (m_Turns = Math.Round((m_Full - (stop(0).Value - start(0).Value)) / (2 * Math.PI)) * 2 * Math.PI).Value;
        private double? m_Turns;

        /// <summary>Asked now and then on the way to a place, on the thread that sets it. A ramp that can't follow takes thousands of tries, together up to two seconds, and by then the player has long moved on.</summary>
        [ThreadStatic] internal static Func<bool> s_Stop;
        /// <summary>There was no time left, so this says nothing about the shape.</summary>
        internal sealed class Late : Exception { }
        private const int kAsks = 10;

        /// <summary>One place to go to. stiff: how hard it is to slide the ends.</summary>
        private bool Solve(V to, double stiff)
        {
            const int kLong = 0, kWhere = 1, kOut = 2, kIn = 3, kMiss = 4; int kOther = kMiss + 3 + Rows; const double hard = 20000; double w = 1.0 / m_Parts;
            // The added bend goes together with the length and with what it has to do, but not with the other three values: those columns of b would be 0.
            var filled = new[] { kLong }.Concat(Enumerable.Range(kMiss, kOther + 1 - kMiss)).ToArray();
            var x = Pack(); int soft = Math.Max(1, (int)Math.Ceiling(stub / m_Length * m_Parts)); Line(x, 1, out var p, out var h); var miss = Miss(x, to, p, h);
            for (int pass = 0; pass < 60; pass++)
            {
                if (pass % kAsks == kAsks - 1 && s_Stop != null && s_Stop()) throw new Late();
                // What is wanted of the added bend (main and side: a matrix with three diagonals), of the other values, and between the two.
                var main = new double[m_Parts + 1]; var side = new double[m_Parts]; var b = new double[kOther + 1][]; foreach (int c in filled) b[c] = new double[m_Parts + 1]; var d = new double[kOther, kOther + 1];
                // How fast the added bend changes.
                for (int i = 0; i < m_Parts; i++) { double v = x[i + 1] - x[i]; main[i] += m_Parts; main[i + 1] += m_Parts; side[i] -= m_Parts; b[kOther][i] += m_Parts * v; b[kOther][i + 1] -= m_Parts * v; }
                // Too tight, or round the other way than the ramp as a whole.
                for (int i = 1; i < m_Parts; i++)
                {
                    double k = m_Was[i] + x[i], sign = Math.Sign(k), most = sign * m_Full < 0 ? back : least; if (!(most > 0)) continue; double c = -100 / most, over = Math.Abs(k) + x[m_Parts + 1] * c; if (over <= 0) continue;
                    main[i] += hard; b[kLong][i] += hard * sign * c; d[kLong, kLong] += hard * c * c; b[kOther][i] -= hard * sign * over; d[kLong, kOther] -= hard * c * over;
                }
                // The straight pieces at the ends stay.
                for (int i = 0; i <= m_Parts; i++) if (i < (joinsOut ? soft : 1) || i > m_Parts - (joinsIn ? soft : 1)) { main[i] += 1e9; b[kOther][i] -= 1e9 * x[i]; }
                foreach (int s in new[] { kOut, kIn }) { double? stay = s == kOut ? m_StayOut : m_StayIn; double firm = stay != null ? 1e9 : stiff; d[s, s] = firm; d[s, kOther] = -firm * (x[m_Parts + 1 + s] - (stay ?? 0) / 100); } d[kLong, kLong] += 1e-3; d[kWhere, kWhere] += 1e-3;
                // More bend at one place turns all that comes after it around that place.
                double f = Math.Max(0, Math.Min(x[m_Parts + 2], 0.99999)) * m_Parts; int n = (int)f; f -= n; V end = p[m_Parts]; double l = x[m_Parts + 1];
                for (int i = 1; i < m_Parts; i++) { V e = end - p[i]; b[kMiss][i] = -e.z * w / 100; b[kMiss + 1][i] = e.x * w / 100; b[kMiss + 2][i] = w; }
                Action<int, int, double> set = (r, c, v) => { d[r, kMiss + c] = v; d[kMiss + c, r] = v; };
                set(kLong, 0, (end.x - p[0].x) / l / 100); set(kLong, 1, (end.z - p[0].z) / l / 100);
                // A place on it that is held one way.
                Action<int, double, V> hold = (row, along, way) =>
                {
                    V at = Lies(x, along, p, h); int last = (int)(Math.Max(0, Math.Min(along, 0.99999)) * m_Parts); for (int i = 1; i <= last; i++) { V a = at - p[i]; b[kMiss + row][i] = (a.x * way.z - a.z * way.x) * w / 100; } set(kLong, row, (at - p[0]).Dot(way) / l / 100);
                };
                if (m_Places == null) { hold(3, x[m_Parts + 2], new V(1, 0)); hold(4, x[m_Parts + 2], new V(0, 1)); V along = V.Along(h[n] + (h[n + 1] - h[n]) * f) * l; set(kWhere, 3, along.x); set(kWhere, 4, along.z); }
                else for (int k = 0; k < m_Places.Length; k++) { hold(3 + k, s_Along[k], m_Asides[k]); d[kMiss + 3 + k, kMiss + 3 + k] = -1 / kRigid; }
                // Where its last end slides to does not change the line.
                foreach (int s in new[] { kOut, kIn }) { var y = (double[])x.Clone(); y[m_Parts + 1 + s] += 0.01; var there = s == kOut ? Slid(y, x, to, p, h) : Miss(y, to, p, h); for (int i = 0; i < miss.Length; i++) set(s, i, (there[i] - miss[i]) / 0.01); }
                for (int i = 0; i < miss.Length; i++) d[kMiss + i, kOther] = -miss[i];
                // First without the added bend, then that.
                for (int i = 1; i <= m_Parts; i++) { double q = side[i - 1] / main[i - 1]; main[i] -= q * side[i - 1]; foreach (int c in filled) { var l1 = b[c]; l1[i] -= q * l1[i - 1]; } } var one = new double[m_Parts + 1]; for (int i = 0; i <= m_Parts; i++) one[i] = 1 / main[i];
                var inner = new double[kOther + 1][]; foreach (int c in filled) { var from = b[c]; var l1 = inner[c] = new double[m_Parts + 1]; for (int i = m_Parts; i >= 0; i--) l1[i] = (from[i] - (i < m_Parts ? side[i] * l1[i + 1] : 0)) * one[i]; }
                // b went through the same steps, so that its columns times inner are what they were before them.
                var part = new double[m_Parts + 1]; foreach (int r in filled) { if (r == kOther) continue; var l1 = b[r]; for (int i = 0; i <= m_Parts; i++) part[i] = l1[i] * one[i]; foreach (int c in filled) { if (c < r) continue; double sum = 0; var l2 = b[c]; for (int i = 0; i <= m_Parts; i++) sum += part[i] * l2[i]; d[r, c] -= sum; if (c != r && c != kOther) d[c, r] -= sum; } }
                var o = Gauss(d); if (o == null) return false; double step = Math.Max(Math.Abs(o[kLong]) / Math.Max(0.3, l * 0.3), Math.Abs(o[kWhere]) / 0.1); var more = new double[m_Parts + 1];
                for (int i = 0; i <= m_Parts; i++) { more[i] = inner[kOther][i]; foreach (int c in filled) if (c != kOther) more[i] -= inner[c][i] * o[c]; step = Math.Max(step, Math.Abs(more[i]) / 1.5); }
                double go = Math.Min(1, 1 / Math.Max(1e-9, step)); for (int i = 0; i <= m_Parts; i++) x[i] += more[i] * go; for (int i = 0; i < 4; i++) x[m_Parts + 1 + i] += o[i] * go;
                if (!(x[m_Parts + 1] > 0.2)) return false; Line(x, 1, out p, out h); miss = Miss(x, to, p, h);
                if (go == 1 && step < 1e-3 && miss.Take(m_Places == null ? 5 : 3).All(v => Math.Abs(v) * 100 < kClose)) { Unpack(x); return true; }
            }
            return false;
        }

        public double Tightest { get { double k = 0; for (int i = 0; i <= m_Parts; i++) k = Math.Max(k, Math.Abs(m_Was[i] + m_More[i])); return m_Length / Math.Max(k, 1e-6); } }
        /// <summary>How much its bends change per metre, squared and added up: as in Track.rough.</summary>
        public double Rough { get { double r = 0, step = m_Length / m_Parts; for (int i = 0; i < m_Parts; i++) { double v = (m_Was[i + 1] + m_More[i + 1] - m_Was[i] - m_More[i]) / m_Length / step; r += v * v * step; } return r; } }

        /// <summary>Goes there in small steps, as a hand does, and stops where it can't follow any more. The result is how far it came, from 0 to 1.</summary>
        public double To(V from, V to)
        {
            double far = (to - from).Length, came = 0, step = far < 0.01 ? 1 : Math.Min(1, kStep / far); bool first = true;
            while (first || came < 1)
            {
                double next = first ? 0 : Math.Min(1, came + step); var at = from + (to - from) * next; var keep = Pack(); bool ok = Solve(at, m_Places == null ? 1e7 : kEasily) && Fine;
                if (!ok && m_Places == null)
                {
                    // The hardest ends with which no bend is too tight: then they slide no further than they have to, and never by a jump.
                    double soft = 0; for (double hard = 1e3; hard > 1e-3; hard /= 4) { Unpack(keep); if (Solve(at, hard) && Fine) { soft = hard; break; } }
                    if (soft > 0) { double up = soft * 4; for (int k = 0; k < 6; k++) { double mid = Math.Sqrt(soft * up); Unpack(keep); if (Solve(at, mid) && Fine) soft = mid; else up = mid; } Unpack(keep); ok = Solve(at, soft) && Fine; }
                }
                // All of it moves on where one end can't.
                for (int k = 0; k < 2 && ok && m_Places != null && !(Within(m_Out, roomOut) && Within(m_In, roomIn)); k++)
                {
                    if (!Within(m_Out, roomOut)) m_StayOut = m_Out < 0 ? roomOut[0] : roomOut[1]; if (!Within(m_In, roomIn)) m_StayIn = m_In < 0 ? roomIn[0] : roomIn[1]; Unpack(keep); ok = Solve(at, kEasily) && Fine;
                }
                if (ok && m_Places != null) { var x = Pack(); Line(x, 1, out var p, out var h); ok = Math.Abs(Miss(x, at, p, h)[3 + s_Along.Length / 2]) * 100 < kLag + at.Length * 0.15; }
                if (ok && Within(m_Out, roomOut) && Within(m_In, roomIn)) { came = next; first = false; continue; }
                Unpack(keep); if (first) return -1; step /= 2; if (step * far < 0.5) return came;
            }
            return 1;
        }
        private static bool Within(double v, double[] room) => v > room[0] - kLoose && v < room[1] + kLoose;
        private bool Fine => Tightest > least * 0.97 && (back == 0 || Back > back * 0.8);
        public double Back { get { double k = 0; for (int i = 0; i <= m_Parts; i++) k = Math.Max(k, -(m_Was[i] + m_More[i]) * Math.Sign(m_Full)); return m_Length / Math.Max(k, 1e-6); } }

        public void Result(out V[] p, out double[] h) => Line(Pack(), Math.Max(1, 360 / m_Parts), out p, out h);

        private static double[] Gauss(double[,] a)
        {
            int n = a.GetLength(0); for (int c = 0; c < n; c++)
            {
                int best = c; for (int r = c + 1; r < n; r++) if (Math.Abs(a[r, c]) > Math.Abs(a[best, c])) best = r; if (Math.Abs(a[best, c]) < 1e-14) return null;
                if (best != c) for (int k = c; k <= n; k++) { double t = a[c, k]; a[c, k] = a[best, k]; a[best, k] = t; }
                for (int r = c + 1; r < n; r++) { double f = a[r, c] / a[c, c]; if (f != 0) for (int k = c; k <= n; k++) a[r, k] -= f * a[c, k]; }
            }
            var x = new double[n]; for (int r = n - 1; r >= 0; r--) { double s = a[r, n]; for (int k = r + 1; k < n; k++) s -= a[r, k] * x[k]; x[r] = s / a[r, r]; if (double.IsNaN(x[r])) return null; }
            return x;
        }

        // ---- for a plan ----

        /// <summary>How a ramp runs, and where its ends are.</summary>
        internal sealed class Shape
        {
            public V[] p; private double[] m_Heading; private double m_Step, m_Radius, m_Rough, m_Turned, m_Out, m_In;
            public Shape(Plan plan, Track t) { p = t.p; m_Heading = t.heading; m_Step = t.step; m_Radius = t.radius; m_Rough = t.rough; m_Turned = t.turned; m_Out = plan.Out(t)?.station ?? 0; m_In = plan.In(t)?.station ?? 0; }
            public void Give(Plan plan, Track t)
            {
                t.p = p; t.heading = m_Heading; t.step = m_Step; t.radius = m_Radius; t.rough = m_Rough; t.turned = m_Turned; var a = plan.Out(t); var b = plan.In(t); if (a != null) a.station = m_Out; if (b != null) b.station = m_In;
            }
        }

        /// <summary>
        /// Lays a ramp as if the others had not been pulled, and lets it make way from there. So it keeps its place as long as they are out of its way, and comes back when they are.
        /// Null when it can't, or when none of them was pulled: then it has to go around them as they are now.
        /// </summary>
        internal static Track Beside(Plan plan, IEnumerable<Track> others, Func<Track> lay, Func<Track, bool> free)
        {
            var pulled = others.Where(o => o?.without != null).ToList(); if (pulled.Count == 0) return null; var now = pulled.Select(o => new Shape(plan, o)).ToList(); foreach (var o in pulled) o.without.Give(plan, o);
            var ends = pulled.ToDictionary(o => o, o => o.Last); var r = lay(); for (int i = 0; i < pulled.Count; i++) now[i].Give(plan, pulled[i]); if (r == null) return null;
            // It parts from another ramp as far from the beginning of that as before, and joins it as far from its end.
            var a = plan.Out(r); var b = plan.In(r); if (b != null && ends.TryGetValue(b.host, out double last)) b.station += b.host.Last - last; bool shares = a != null && pulled.Contains(a.host) || b != null && pulled.Contains(b.host);
            if (!shares && free(r) || Give(plan, r, others, () => free(r))) return r; Crossings.Drop(plan, r); return null;
        }

        /// <summary>The settings, followed by "@" and the name of the ramp as in Solver.One: where along the ramp it is held, from 0 to 1, and how many metres to the right of where it would run it goes there. With traffic on the left: to the left.</summary>
        public const string kAt = "pull_at", kAside = "pull_aside";
        /// <summary>The same for a ramp that moves as a whole, before it is pulled: how many metres to the right, and how many ahead, both seen from its middle.</summary>
        public const string kMoveAside = "move_aside", kMoveAhead = "move_ahead";
        /// <summary>The value of a setting when the traffic of the ramp runs the other way in a mirror. To the right stays to the right.</summary>
        public static double Turned(string name, double v) => name.StartsWith(kAt + "@", StringComparison.Ordinal) ? 1 - v : name.StartsWith(kMoveAhead + "@", StringComparison.Ordinal) || name.StartsWith(Settings.kLedAside + "@", StringComparison.Ordinal) || name.StartsWith(Settings.kBentAside + "@", StringComparison.Ordinal) ? 0 - v : v;
        internal const double kFirst = 0.05, kLast = 0.95, kMost = 1500;
        /// <summary>No bend gets tighter than this by a pull, unless the ramp had tighter ones: a loop, and any other ramp. Then so much tighter than it was. And the bend of an S that a pull may make.</summary>
        private const double kLoop = 50, kRamp = 170, kTighter = 0.77, kBack = 1000;
        /// <summary>How far an end may slide along its road, and so near to the crossing or to the end of a ramp it may come.</summary>
        private const double kSlide = 300, kNear = 40;

        /// <summary>How a ramp was pulled. before: how it would run without, but moved as a whole. came: how far aside it could go. move, moved: how far to the right and ahead it was asked to move and did. ahead: that way.</summary>
        internal sealed class Done { public double at, asked, came; public V place; public V[] before; public double tightest; public V move, moved, ahead;
            /// <summary>In a mirror with all traffic the other way: to the right stays to the right.</summary>
            public Done Flipped() => new Done { at = 1 - at, asked = asked, came = came, tightest = tightest, move = new V(move.x, -move.z), moved = new V(moved.x, -moved.z), ahead = new V(ahead.x, -ahead.z), place = new V(-place.x, place.z), before = before.Reverse().Select(v => new V(-v.x, v.z)).ToArray() };
        }

        /// <summary>A ramp has got its place: pulls it, if that was asked for, and puts its ends where they have slid to.</summary>
        internal static void Apply(Plan plan, Track t)
        {
            string name = t.name.Replace(' ', '_'); bool held = plan.pulls.TryGetValue(name, out var ask) && Math.Abs(ask.Value) >= 0.05, goes = plan.moves.TryGetValue(name, out V by) && by.Length >= 0.05; if (!held && !goes) return;
            var done = new Done { at = held ? ask.Key : 0.5, asked = held ? ask.Value : 0, move = goes ? by : new V(0, 0) }; t.At(0.5 * t.Length, out double ahead); done.ahead = V.Along(ahead);
            if (goes) { var all = Of(plan, t, 0.5); double part = Math.Max(0, all.Move(V.Right(ahead) * by.x + done.ahead * by.z)); if (part > 0) all.Take(plan, t); done.moved = by * part; }
            done.before = t.p; V from = t.At(done.at * t.Length, out double way), aside = V.Right(way);
            if (held) { var pull = Of(plan, t, ask.Key); done.came = Math.Max(0, pull.To(from, from + aside * ask.Value)) * ask.Value; if (done.came != 0) pull.Take(plan, t); }
            done.place = from + aside * done.came; done.tightest = t.radius; plan.pulled[t.name] = done;
        }

        /// <summary>
        /// An outer ramp makes way for others that were pulled: it goes aside too, away from the crossing, where they reach furthest over it, and only as far as it takes. It keeps the place that it had
        /// in mind, so it comes back when they do. free: whether it lies well now. False when it can't get out of the way like that.
        /// </summary>
        internal static bool Give(Plan plan, Track t, IEnumerable<Track> others, Func<bool> free)
        {
            // The furthest place to its right that one of them covers. The ones that it parts from or joins lie beside it anyway.
            Track a = plan.Out(t)?.host, b = plan.In(t)?.host; double far = 0, at = 0.5;
            foreach (var o in others) if (o != a && o != b) foreach (var q in o.p) { double s = t.Nearest(q); if (s < 1 || s > t.Length - 1) continue; double off = (q - t.At(s, out double h)).Dot(V.Right(h)) + (o.width + t.width) / 2 + kBeside; if (off > far) { far = off; at = s / t.Length; } }
            // Close to an end it can hardly bend away. Held nearer to its middle, the end slides out of the way as well.
            at = Math.Max(kHeld, Math.Min(1 - kHeld, at)); var pull = Of(plan, t, at); pull.back = Math.Min(pull.back, kEasy); V from = t.At(at * t.Length, out double way), aside = V.Right(way); var was = new Shape(plan, t); var before = t.without; double now = 0, no = 0;
            bool began = false; Func<double, bool> lies = more => { if (pull.To(from + aside * (began ? now : more), from + aside * more) < 1) return false; began = true; now = more; was.Give(plan, t); t.without = before; pull.Take(plan, t); return true; };
            for (double more = 0; more <= kAway; more += more < 20 ? 5 : 10)
            {
                if (!lies(more)) { if (began || more > kAway / 4) break; no = more; continue; } if (!free()) { no = more; continue; }
                // As little as it takes, so that it moves evenly with the pull.
                double yes = more; while (yes - no > 0.7) { double mid = (yes + no) / 2; if (!lies(mid)) break; if (free()) yes = mid; else no = mid; }
                if (lies(yes) && free()) return true; break;
            }
            was.Give(plan, t); t.without = before; plan.Join(t); return false;
        }
        private const double kBeside = 3.5, kHeld = 0.3, kAway = 250, kEasy = 400;

        /// <summary>A ramp of a plan, held at a place along it.</summary>
        private static Pull Of(Plan plan, Track t, double at)
        {
            var a = plan.Out(t); var b = plan.In(t); double turned = Math.Abs(t.heading[t.Count - 1] - t.heading[0]), sa = a?.station ?? 0, sb = b?.station ?? 0;
            V p0 = t.p[0], p1 = t.p[t.Count - 1]; double h0 = t.heading[0], h1 = t.heading[t.Count - 1];
            Func<Mouth, double, double, bool, KeyValuePair<V, double>> end = (m, s, u, first) =>
            {
                if (m == null) return new KeyValuePair<V, double>(first ? p0 : p1, first ? h0 : h1); V p; double h;
                if (first) plan.Start(m.host, s + u, m.side, out p, out h, t.lanes); else plan.Stop(m.host, s + u, m.side, out p, out h, t.lanes); return new KeyValuePair<V, double>(p, h);
            };
            var r = new Pull(t.p, t.heading, t.Length, at) { start = u => end(a, sa, u, true), stop = u => end(b, sb, u, false), joinsOut = a != null && a.side != Side.On, joinsIn = b != null && b.side != Side.On, stub = plan.limits.stub, back = kBack, roomOut = Room(plan, a), roomIn = Room(plan, b) };
            r.least = plan.tightest != null ? turned > Math.PI ? plan.tightest.loop : plan.tightest.ramp : Math.Min(turned > Math.PI ? Math.Max(kLoop, plan.limits.loop) : Math.Max(kRamp, plan.limits.ramp), r.Tightest * kTighter); r.back = a == null || b == null ? r.least : Math.Min(kBack, r.Back * kTighter); return r;
        }

        /// <summary>The ramp gets this shape.</summary>
        private void Take(Plan plan, Track t)
        {
            Result(out var line, out var head); var n = Track.Through(t.name, Kind.Ramp, line); double full = 2 * Math.PI * Math.Round((head[0] - n.heading[0]) / (2 * Math.PI)); for (int i = 0; i < n.Count; i++) n.heading[i] += full; n.heading[0] = head[0]; n.heading[n.Count - 1] = head[head.Length - 1];
            t.without = t.without ?? new Shape(plan, t); t.p = n.p; t.heading = n.heading; t.step = n.step; t.radius = Tightest; t.rough = Rough; t.turned = 0; for (int i = 1; i < head.Length; i++) t.turned += Math.Abs(head[i] - head[i - 1]);
            var a = plan.Out(t); var b = plan.In(t); if (a != null) a.station += m_Out; if (b != null) b.station += m_In; plan.Join(t);
        }

        /// <summary>From where to where the end at this mouth may slide.</summary>
        private static double[] Room(Plan plan, Mouth m)
        {
            if (m == null) return new double[] { 0, 0 }; double back = kSlide, on = kSlide;
            // On a highway it stays on its side of the crossing. On another ramp it stays between the ends of that.
            if (m.host.Carries) { if (m.station > 0) back = Math.Min(back, m.station - kNear); else on = Math.Min(on, -m.station - kNear); }
            else { back = Math.Min(back, m.station - m.host.first - kNear); on = Math.Min(on, m.host.Last - m.station - kNear); }
            // Traffic that joins just before an exit needs all the room it has there to change lanes. So an entry and the exit after it never come closer to each other.
            foreach (var x in plan.mouths.Where(x => x.host == m.host && x.side == m.side && x.leaves != m.leaves))
            {
                double apart = x.station - m.station; bool after = apart > 0; if (after == m.leaves) continue;
                double spare = Math.Max(0, Math.Abs(apart) - plan.limits.weave); if (after) on = Math.Min(on, spare); else back = Math.Min(back, spare);
            }
            return new[] { -Math.Max(0, back), Math.Max(0, on) };
        }
    }
}
