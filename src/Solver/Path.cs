using System;
using System.Collections.Generic;

namespace RampSolver
{
    /// <summary>A part of a ramp: a straight of so many metres, or a bend. rest: this bend turns by whatever is left of the whole turn.</summary>
    public struct Part
    {
        public double length, turn, radius;
        public bool rest;
        /// <summary>A plain arc, as round at its ends as in its middle: for a turn at traffic lights, where cars are slow and room is short.</summary>
        public bool plain;
        public static Part Straight(double m) => new Part { length = m };
        public static Part Bend(double turn, double radius) => new Part { turn = turn, radius = radius };
        public static Part Rest(double radius) => new Part { rest = true, radius = radius };
    }

    /// <summary>
    /// The lines of ramps. A bend begins and ends gradually: it tightens evenly, holds, and opens again. Such a bend keeps its
    /// shape at every size, so everything about it is worked out once for radius 1.
    /// </summary>
    public static class Path
    {
        /// <summary>How much longer a bend of radius 1 is than a plain arc, because it begins and ends gradually. A loop keeps most of its circle.</summary>
        public static double Ease(double turn) => Math.Min(Math.Abs(turn) * 0.5, 0.7);

        /// <summary>The places of a bend of radius 1 that starts at 0,0 along x.</summary>
        private static V[] Unit(double turn, int n, bool plain = false)
        {
            double a = Math.Abs(turn), e = plain ? 0 : Ease(turn), all = a + e, h = all / n, sign = Math.Sign(turn);
            // The same ramp is tried again and again a little further out, with the same bends, so the last ones are kept. Nobody changes them.
            var known = s_Units ?? (s_Units = new Bend[64]); int slot = (int)(((ulong)BitConverter.DoubleToInt64Bits(turn) + (ulong)n) * 0x9E3779B97F4A7C15UL >> 58); var old = known[slot]; if (old != null && old.turn == turn && old.places.Length == n + 1 && old.plain == plain) return old.places;
            var r = new V[n + 1];
            double u = sign * Head(0, a, e, all), c0 = Math.Cos(u), s0 = Math.Sin(u), x = 0, z = 0, part = h / 6; // each step ends where the next one begins
            for (int i = 1; i <= n; i++)
            {
                double v = sign * Head((i - 0.5) * h, a, e, all), w = sign * Head(i * h, a, e, all), c1 = Math.Cos(w), s1 = Math.Sin(w);
                x += (c0 + Math.Cos(v) * 4 + c1) * part; z += (s0 + Math.Sin(v) * 4 + s1) * part; r[i] = new V(x, z); c0 = c1; s0 = s1;
            }
            if (n <= kKept) known[slot] = new Bend { turn = turn, plain = plain, places = r }; return r;
        }
        /// <summary>Longer ones are not kept: each thread has 64 of them.</summary>
        private const int kKept = 2000;
        private sealed class Bend { public double turn; public bool plain; public V[] places; }
        [ThreadStatic] private static Bend[] s_Units;

        /// <summary>How far it has turned after so many metres.</summary>
        private static double Head(double s, double a, double e, double all) => s <= 0 ? 0 : s >= all ? a : s < e ? s * s / (2 * e) : s <= all - e ? s - e / 2 : a - (all - s) * (all - s) / (2 * e);

        /// <summary>Where a bend of radius 1 ends.</summary>
        public static V End(double turn)
        {
            // A ramp is fitted between the same two directions many times, so the last ones are kept.
            var known = s_Ends ?? (s_Ends = new KeyValuePair<double, V>[256]); int at = (int)((ulong)BitConverter.DoubleToInt64Bits(turn) * 0x9E3779B97F4A7C15UL >> 56); if (known[at].Key == turn && turn != 0) return known[at].Value;
            var u = Unit(turn, 8 + (int)(Math.Abs(turn) * 8)); V end = u[u.Length - 1]; known[at] = new KeyValuePair<double, V>(turn, end); return end;
        }
        [ThreadStatic] private static KeyValuePair<double, V>[] s_Ends;

        /// <summary>The middle of a bend of radius 1.</summary>
        public static V Middle(double turn) { int half = 4 + (int)(Math.Abs(turn) * 4); return Unit(turn, 2 * half)[half]; }
        /// <summary>The places of a bend of radius 1 from its middle on, seen from there and along the heading that it has there.</summary>
        internal static V[] Half(double turn)
        {
            int half = 12 + (int)(Math.Abs(turn) * 12); var u = Unit(turn, 2 * half); var r = new V[half + 1]; for (int i = 0; i <= half; i++) r[i] = (u[half + i] - u[half]).Turn(-turn / 2); return r;
        }

        /// <summary>From the corner of two lines back to where a bend of radius 1 between them begins. The other side is as long.</summary>
        public static double Tangent(double turn, bool plain) => plain ? Math.Tan(Math.Abs(turn) / 2) : Tangent(turn);
        public static double Tangent(double turn) { var e = End(turn); return e.x - e.z / Math.Tan(turn); }

        public static double Total(IEnumerable<Part> parts, double turn, out double rest)
        {
            double t = 0; foreach (var p in parts) if (!p.rest) t += p.turn;
            return rest = turn - t;
        }

        /// <summary>Where the parts lead, starting at 0,0 along x. The whole of it turns by turn.</summary>
        public static V Reach(IList<Part> parts, double turn)
        {
            Total(parts, turn, out double rest);
            var at = new V(); double h = 0;
            foreach (var p in parts)
            {
                double t = p.rest ? rest : p.turn;
                if (p.radius > 0) { if (Math.Abs(t) > 1e-6) { at += (End(t) * p.radius).Turn(h); h += t; } }
                else at += V.Along(h) * p.length;
            }
            return at;
        }

        /// <summary>The parts as a track.</summary>
        public static Track Lay(string name, V from, double heading, IList<Part> parts, double turn, double step = 5) => Lay(name, from, heading, parts, turn, step, null);

        /// <summary>The same, or null where it runs into something in that room.</summary>
        internal static Track Lay(string name, V from, double heading, IList<Part> parts, double turn, double step, IRoom room)
        {
            Total(parts, turn, out double rest); double whole = 0; foreach (var p in parts) whole += p.radius > 0 ? p.radius * (Math.Abs(p.rest ? rest : p.turn) + 1) : Math.Abs(p.length);
            if (!(whole < 2 * kLongest)) throw new ArgumentException(FormattableString.Invariant($"{name}: a line of {whole / 1000:0} km"));
            var pts = new List<V> { from }; var at = from; double h = heading, tight = 1e9, rough = 0, turned = 0;
            foreach (var p in parts)
            {
                double t = p.rest ? rest : p.turn;
                if (p.radius > 0)
                {
                    if (Math.Abs(t) <= 1e-6) continue;
                    var u = Unit(t, Math.Max(8, (int)((Math.Abs(t) + Ease(t)) * p.radius / 2.5)), p.plain);
                    double c = Math.Cos(h), s = Math.Sin(h), size = p.radius; for (int i = 1; i < u.Length; i++) { double x = u[i].x * size, z = u[i].z * size; pts.Add(new V(at.x + (x * c - z * s), at.z + (x * s + z * c))); }
                    at = pts[pts.Count - 1]; h += t; turned += Math.Abs(t); tight = Math.Min(tight, p.radius);
                    double soft = Math.Max(p.radius, 60); rough += 2 / (soft * soft * soft * Ease(t)); // the corner at a junction is slow anyway
                }
                else if (p.length > 1e-6) { at += V.Along(h) * p.length; pts.Add(at); }
            }
            var r = Track.Through(name, Kind.Ramp, pts, step, null, room); if (r == null) return null;
            // The ends point exactly as they were asked to, and full turns count on from there.
            double full = 2 * Math.PI * Math.Round((heading - r.heading[0]) / (2 * Math.PI)); for (int i = 0; i < r.Count; i++) r.heading[i] += full;
            r.heading[0] = heading; r.heading[r.Count - 1] = heading + turn;
            r.radius = tight; r.rough = rough; r.turned = turned;
            return r;
        }

        /// <summary>
        /// Lines from corner to corner with a bend at each corner: as wide as asked where there is room, tighter where there is not, and null with
        /// a reason where even least does not fit. through: a place and heading for each line; the first begins and the last ends there.
        /// plain: arcs, for turns at a junction. turns: below 0 for a bend that has to go to the right, above 0 to the left, also when that is the long way round.
        /// </summary>
        public static Track Corners(string name, IList<KeyValuePair<V, double>> through, IList<double> radius, double least, out string why, IList<double> turns = null, bool plain = false) => Corners(name, through, radius, least, null, out why, turns, plain);

        /// <summary>What a line that is being laid has to keep clear of. Most right turns that are tried run into another ramp, so that is looked at as early as possible, and never says more than Crossings.Free would.</summary>
        internal interface IRoom
        {
            /// <summary>Whether the straight from there to there, on that one of its lines, runs into something for certain.</summary>
            bool Blocked(int line, V from, V to);
            /// <summary>Whether a line through these places, so far apart, runs into something.</summary>
            bool Hits(V[] places, double step);
            string Why { get; }
        }

        /// <summary>No ramp is as long as this, with its corners.</summary>
        internal const double kLongest = 20000;
        internal static Track Corners(string name, IList<KeyValuePair<V, double>> through, IList<double> radius, double least, IRoom room, out string why, IList<double> turns, bool plain)
        {
            why = null;
            int n = through.Count - 1;
            var corner = new V[n + 2]; var turn = new double[n]; var r = new double[n]; var tan = new double[n];
            corner[0] = through[0].Key; corner[n + 1] = through[n].Key;
            for (int i = 0; i < n; i++)
            {
                double a = through[i].Value, b = through[i + 1].Value;
                turn[i] = Track.Wrap(b - a);
                if (turns != null && turns[i] * turn[i] < 0) turn[i] += 2 * Math.PI * Math.Sign(turns[i]); // the long way round
                V u = V.Along(a), v = V.Along(b); double x = u.Cross(v);
                if (Math.Abs(x) < 0.01) { why = $"{name}: two of its lines run side by side"; return null; }
                corner[i + 1] = through[i].Key + u * ((through[i + 1].Key - through[i].Key).Cross(v) / x);
                r[i] = radius[i]; tan[i] = Tangent(turn[i], plain);
            }
            var free = new double[n + 1];
            for (int i = 0; i <= n; i++) free[i] = (corner[i + 1] - corner[i]).Dot(V.Along(through[i].Value));
            // A bend of more than half a turn has its corner behind it: it uses up less than nothing of its lines.
            for (int pass = 0; pass < 12; pass++)
                for (int i = 0; i <= n; i++)
                {
                    double before = i > 0 ? r[i - 1] * tan[i - 1] : 0, after = i < n ? r[i] * tan[i] : 0, used = before + after;
                    if (used <= free[i] + 0.01) continue;
                    double give = Math.Max(before, 0) + Math.Max(after, 0), k = give > 0 ? 1 - (used - free[i]) / give : -1;
                    if (k <= 0) { why = FormattableString.Invariant($"{name}: {used - free[i]:0} m too little room between its ends"); return null; }
                    if (before > 0) r[i - 1] *= k; if (after > 0) r[i] *= k;
                }
            // Only a bend that was asked for as a tight one, like the corner at a junction, may be one.
            for (int i = 0; i < n; i++) if (Math.Abs(turn[i]) > 0.02 && r[i] < (radius[i] >= 100 ? Math.Max(least, 50) : least)) { why = FormattableString.Invariant($"{name}: a bend of {r[i]:0} m, and {least:0} m is the least"); return null; }
            // Two ramps can lie so that the one between them would have no length.
            if (!((through[n].Key - through[0].Key).Length > 1)) { why = $"{name}: its two ends are at one place"; return null; }
            // All of it has to have room first: that is another reason than another ramp in the way.
            if (room != null)
            {
                bool lies = true; for (int i = 0; i <= n; i++) lies &= free[i] - (i > 0 ? r[i - 1] * tan[i - 1] : 0) - (i < n ? r[i] * tan[i] : 0) >= -0.5;
                for (int i = 1; lies && i < n; i++) { V way = V.Along(through[i].Value); if (room.Blocked(i, corner[i] + way * (r[i - 1] * tan[i - 1]), corner[i + 1] - way * (r[i] * tan[i]))) { why = room.Why; return null; } }
            }
            // Pulled far out in one flick, a ramp is asked for bends of 50 km, or its lines run nearly side by side: hundreds of such lines were laid and kept, and filled the memory.
            double whole = 0; for (int i = 0; i <= n; i++) { whole += Math.Abs(free[i]); if (i < n) whole += r[i] * (Math.Abs(turn[i]) + Math.Abs(tan[i]) + 1); }
            if (!(whole < kLongest)) { why = FormattableString.Invariant($"{name}: it would be more than {kLongest / 1000:0} km long"); return null; }
            var parts = new List<Part>(2 * n + 1); double all = 0;
            for (int i = 0; i <= n; i++)
            {
                double l = free[i] - (i > 0 ? r[i - 1] * tan[i - 1] : 0) - (i < n ? r[i] * tan[i] : 0);
                if (l < -0.5) { why = FormattableString.Invariant($"{name}: {-l:0} m too little room between its ends"); return null; }
                parts.Add(Part.Straight(Math.Max(0, l)));
                if (i < n) { parts.Add(new Part { turn = turn[i], radius = r[i], plain = plain }); all += turn[i]; }
            }
            var t = Lay(name, through[0].Key, through[0].Value, parts, all, 5, room); if (t == null) why = room.Why; return t;
        }
    }
}
