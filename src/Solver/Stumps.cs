using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>The open end of a highway that is there, which a leg of the interchange runs into: its two nodes, and which way it goes on.</summary>
    public sealed class Stump
    {
        public string id = "";
        /// <summary>Of a spiral: the end that runs into it, as "A_bridge" or "A_leg_2", or null for the nearest one.</summary>
        public string leg;
        /// <summary>Halfway between the two nodes.</summary>
        public V at;
        /// <summary>Away from the interchange, and how much it climbs that way for each metre.</summary>
        public double heading, grade;
        /// <summary>The two nodes, to the right and to the left as seen going away, with their heights.</summary>
        public V right, left;
        public double rightY, leftY;
        /// <summary>Both directions go on in one two-way road, with one node: then the lanes that each direction has there, and right and left are where the
        /// middles of the two carriageways have to come so that their inner lanes run straight on into it. 0: two one-way roads.</summary>
        public int rightLanes, leftLanes;
        public bool One => rightLanes > 0;
        /// <summary>The lanes of its two one-way roads, or 0 where they are not known or some number between them and those of the leg can't be built: then all change at the node.</summary>
        public int rightInto, leftInto;
        /// <summary>The leg bends into it with everything beside it: see Warp.Join.</summary>
        public bool bent;
        /// <summary>The side of its road that runs into it, 1 ahead and -1 behind, where the question says so: a leg can bend so far that this place lies nearer to another one. 0: the side it lies on.</summary>
        internal int way;
        /// <summary>Whether that side of a road runs into it. at: the crossing, along: the direction of that side.</summary>
        internal bool On(int side, V at, V along) => way != 0 ? way == side : (this.at - at).Dot(along) > 0;

        public double Gap => Math.Abs((right - left).Dot(V.Right(heading)));

        /// <summary>In a mirror, where the other carriageway is the one that goes away.</summary>
        public Stump Mirrored() => new Stump { id = id, leg = leg, at = new V(-at.x, at.z), heading = Math.PI - heading, grade = grade, right = new V(-left.x, left.z), left = new V(-right.x, right.z), rightY = leftY, leftY = rightY, rightLanes = leftLanes, leftLanes = rightLanes, rightInto = leftInto, leftInto = rightInto, bent = bent, way = way };
    }

    /// <summary>Where one carriageway runs into its node of a stump.</summary>
    public sealed class Meet
    {
        public Stump stump; public V node; public double y, station;
        /// <summary>1: at the end of the track, -1: at its beginning.</summary>
        public int end;
        /// <summary>The first metres climb as the stump does: longer where the two directions come together there, so that both are one surface.</summary>
        private double Same => stump.One ? Narrow.kStep : 30;
        /// <summary>The lanes of the highway that is there, in this direction.</summary>
        public int Lanes => end > 0 ? stump.rightLanes : stump.leftLanes;
        /// <summary>The same where they are roads of their own: see Stump.rightInto.</summary>
        public int Into => end > 0 ? stump.rightInto : stump.leftInto;

        /// <summary>How far to the right of the track the node lies.</summary>
        public double Aside(Track t) { var q = t.At(station, out double h); double d = (node - q).Dot(V.Right(h)); return Math.Abs(d) < 0.05 ? 0 : d; }

        /// <summary>The metres that a carriageway needs to get over to the node.</summary>
        public double Room(Plan p, Track t) { double d = Math.Abs(Aside(t) - p.Shift(t, end)); if (stump.One) return Narrow.Room(p.limits, d, t.lanes, Lanes); return d < 0.3 ? 0 : Math.Max(60, Math.Sqrt(6 * d * Math.Min(kOver, p.limits.legBend))); }
        /// <summary>The tightest bend on the way over to a node, in metres. It is only that tight where there is no more room: the way over takes all that is left behind the last ramp.</summary>
        private const double kOver = 350;

        /// <summary>The lowest height at a distance, given the one that the land asks for: from the node on no steeper than the road may be.</summary>
        public double Floor(double s, double land, double deepest, double slope)
        {
            double away = (station - s) * end, g = Math.Max(-slope, Math.Min(slope, stump.grade)); // away: back towards the interchange
            if (away <= Same) return y - g * away;
            double at = y - g * Same, most = 0.9 * slope * (away - Same);
            return Math.Max(at - most, Math.Max(Math.Min(deepest, at + most), Math.Min(at + most, land))); // one that ends in a tunnel is deeper there than anything else may lie
        }
    }

    /// <summary>
    /// Where a carriageway runs into a highway whose two directions are one road. On the way its lanes end one by one on the outer side, so that the inner
    /// ones run straight on, and it comes in at a small angle, as the game's own interchanges do it: those have 11 to 22 degrees on each side. Here
    /// both sides together have the angle of a ramp's joint, which is known to pass.
    /// </summary>
    public sealed class Narrow
    {
        /// <summary>Metres with each number of lanes, enough for the borders of both directions to part before the next node.</summary>
        public const double kStep = 60;
        private const double kBend = 500;
        public string track;
        /// <summary>An exit ramp that gets lanes before the street, see Widen.</summary>
        public bool street;
        /// <summary>1: at the end of the track, -1: at its beginning. lanes: how many it has there.</summary>
        public int end, lanes;
        /// <summary>The two directions run on into one road there.</summary>
        public bool one = true;
        /// <summary>Where the number of lanes changes, from the end on.</summary>
        public double[] at;

        /// <summary>The metres in which it comes over from its own line, in one bend.</summary>
        public static double Over(Limits l, double aside) { double d = Math.Abs(aside); return d < 0.05 ? 0 : 2 * d / Math.Min(l.stubAngle / 2, Math.Sqrt(2 * d / kBend)); }
        /// <summary>The metres that are needed for that and for the lanes.</summary>
        public static double Room(Limits l, double aside, int lanes, int into) => Math.Max(Over(l, aside), Math.Abs(lanes - into) * kStep + Pieces.kShortest);

        public Narrow(Track t, int end, int lanes)
        {
            track = t.name; this.end = end; this.lanes = lanes;
            at = Enumerable.Range(1, Math.Abs(t.lanes - lanes)).Select(i => end < 0 ? t.first + i * kStep : t.Last - i * kStep).ToArray();
        }
        /// <summary>The same where the highway that is there has two roads. Its lanes begin or end one by one, so many metres from each other.</summary>
        public Narrow(Track t, int end, int lanes, double step) : this(t, end, lanes) { one = false; for (int i = 0; i < at.Length; i++) at[i] = end < 0 ? t.first + (i + 1) * step : t.Last - (i + 1) * step; }
        /// <summary>The metres from one such change to the next, given what is left before the last ramp, or 0 where that is too little: then all lanes change at the node, as in a highway that the player draws.</summary>
        internal static double Step(double left, int more) { double s = Math.Floor((left - Pieces.kShortest) / (Math.Abs(more) + 0.5) / 10) * 10; return s < kLeast ? 0 : Math.Min(kMost, s); }
        private const double kLeast = 40, kMost = 120;
        /// <summary>How many of the changes lie between the interchange and a place.</summary>
        public int Passed(double s) => at.Count(x => end < 0 ? s < x : s > x);
    }

    /// <summary>Where a leg ends that the player bent by itself, on the middle line of its road. was: how far the roads went on after what needs them when it was put there. Legs that get longer from then on take it along.</summary>
    public struct Goal { public V at; public double was; internal string leg, road;
        /// <summary>The one track that it is for, or null. See Sides.</summary>
        internal string only; public Goal Mirrored() => new Goal { at = new V(-at.x, at.z), was = was, road = road, only = only };
        /// <summary>Whether a road can be the one whose end it is. Another one that comes close to it ended there as well: a Dogbone's street got 260 m longer.</summary>
        internal bool Of(Track t) => only != null ? t.name == only : road == null || (t.kind == Kind.Road ? road == "road" && !t.Extra : road != "road" && (t.name[0] != 'A' && t.name[0] != 'B' || t.name[0] == road[0])); }

    /// <summary>The open end of a road that is there and that belongs to the interchange: nothing goes on from there, so what is new may. road: which one, A, B or road. The place lies on its middle line.</summary>
    public struct OldEnd
    {
        public V at; public string road; public OldEnd Mirrored() => new OldEnd { at = new V(-at.x, at.z), road = road };
        /// <summary>Whether a track belongs to that road.</summary>
        internal bool Of(Track t) => t.kind == Kind.Road ? !t.Extra && t.name == road : t.kind == Kind.Main && t.name[0] == road[0] && road != "road";
    }

    /// <summary>Legs that run into highways that are there.</summary>
    public static class Stumps
    {
        /// <summary>A leg goes on for so long behind the nodes while it is worked out, so that everything is smooth there.</summary>
        private const double kPast = 20;

        /// <summary>The bends that are tried, the widest first: for highways, and for normal roads.</summary>
        private static readonly double[] s_Wide = { 1000, 700, 500, 350, 250 }, s_Road = { 1000, 500, 250, 150, 80 }, s_Ramp = { 700, 500, 350, 250, 150, 100 };

        /// <summary>Whether a straight leg from the crossing can bend into an open end: heading is the direction of the leg there, and to.heading the way on.</summary>
        /// <param name="curve">By how many radians the leg turns to the right with each metre: 0 for a straight one.</param>
        public static bool Bends(V from, double heading, V to, double on, bool road, double curve = 0)
        {
            double far = (to - from).Length, least = (road ? s_Road : s_Wide).Last(); for (double s = far - 20; s >= 0; s -= 20) if (Bend(Along(from, heading, curve, s), heading - curve * s, to, on, least) != null) return true; return false;
        }

        /// <summary>A place on a leg that leaves a place in a direction and turns to the right by so many radians with each metre.</summary>
        private static V Along(V from, double heading, double curve, double s) { double half = curve * s / 2; return from + V.Along(heading - half) * (Math.Abs(half) < 1e-9 ? s : s * Math.Sin(half) / half); }

        /// <summary>The same as below for a normal road. Its new middle line is in road.</summary>
        public static string Join(ref Track road, IList<Stump> stumps, double keepAhead = 0, double keepBehind = 0)
        {
            var h = new Highway { middle = road, keepAhead = keepAhead, keepBehind = keepBehind }; string no = Join(h, stumps, 1500, true); road = h.middle; return no;
        }

        /// <summary>
        /// Bends the legs of a highway so that they end at stumps. Near the crossing it keeps its line for as long as it can. Null, or why it cannot.
        /// Every stump has to lie on the side that its leg goes to.
        /// </summary>
        public static string Join(Highway h, IList<Stump> stumps, double half = 1500, bool road = false)
        {
            var sides = new List<V>[2];
            for (int k = 0; k < 2; k++)
            {
                int way = k == 0 ? -1 : 1; var line = sides[k] = new List<V>();
                Func<double, KeyValuePair<V, double>> At = s => { var q = h.middle.At(way * s, out double a); return new KeyValuePair<V, double>(q, way > 0 ? a : a + Math.PI); };
                var mine = stumps.Where(s => (s.at - At(0).Key).Dot(h.middle.At(way * 400, out _) - At(0).Key) > 0).ToList();
                if (mine.Count > 1) return $"{mine[0].id} and {mine[1].id} lie on the same side of the crossing, and a leg can only run into one of them";
                if (mine.Count == 0) { for (double s = 5; s <= half; s += 5) line.Add(At(s).Key); continue; }
                var to = mine[0]; double far = (to.at - At(0).Key).Length; List<V> found = null;
                // Straight for long and a wide bend first; then less of both.
                double keep = way > 0 ? h.keepAhead : h.keepBehind; foreach (double least in keep > 0 ? new[] { keep, 400.0, 0 } : new[] { 400.0, 0 })
                {
                    foreach (double radius in road ? s_Road : s_Wide)
                    {
                        for (double s = far - 20; s >= least && found == null; s -= 20) { var p = At(s); var l = Bend(p.Key, p.Value, to.at, to.heading, radius); if (l == null) continue; found = new List<V>(); for (double x = 5; x < s; x += 5) found.Add(At(x).Key); if (s > 0) found.Add(p.Key); found.AddRange(l); }
                        if (found != null) break;
                    }
                    if (found != null) break;
                }
                if (found == null) return FormattableString.Invariant($"no bend of at least {(road ? s_Road : s_Wide).Last():0} m radius leads from the crossing into {to.id}, {far:0} m away: turn the {(road ? "road" : "highway")}'s heading more towards it, or move the crossing");
                line.AddRange(found); for (double s = 5; s <= kPast; s += 5) line.Add(to.at + V.Along(to.heading) * s);
                h.stumps.Add(to);
            }
            if (h.keepAhead > 0 || h.keepBehind > 0) { h.middle = Steps(h.middle, sides); return null; }
            var m = Track.Through(h.middle.name, h.middle.kind, Enumerable.Reverse(sides[0]).Concat(new[] { h.middle.At(0, out _) }).Concat(sides[1]).ToList());
            var middle = h.middle.At(0, out _); m.first = -m.Nearest(middle); m.lanes = h.middle.lanes; m.width = h.middle.width; m.twoWay = h.middle.twoWay; h.middle = m;
            return null;
        }

        /// <summary>The bend of a leg that is led to a place: so wide where there is room, for highways and for normal roads. And how far such a leg goes on at least after its bend begins, and at most behind its end.</summary>
        private const double kLed = 700, kLedRoad = 250, kLedLeast = 20, kLedOn = 700;

        /// <summary>
        /// Bends one leg alone: up to a distance from the crossing the road stays as it is, then it goes in one bend, and straight on from there, to a place. way: 1 for the leg ahead, -1 for the one behind.
        /// ahead and aside: that place as seen from the crossing along this leg, aside to the right. Where the bend would be too tight, it goes as near to it as it can. Gives where it ends.
        /// </summary>
        public static V Lead(ref Track middle, int way, double from, double ahead, double aside, bool road)
        {
            var was = middle; V at = was.At(0, out double u); if (way < 0) u += Math.PI; V to = at + V.Along(u) * ahead + V.Right(u) * aside; from = Math.Max(5, Math.Min(from, 1300));
            V p = was.At(way * from, out double h); double there = h; if (way < 0) h += Math.PI; V along = V.Along(h), side = V.Right(h); double x = Math.Max(kLedLeast, (to - p).Dot(along)), z = (to - p).Dot(side), left = z < 0 ? -1 : 1, turn = 0, on = x, r = 0; z = Math.Abs(z); side = side * left;
            if (z > 0.1)
            {
                double least = (road ? s_Road : s_Wide).Last(); r = Math.Min(road ? kLedRoad : kLed, Math.Max(least, (x * x + z * z) / (2 * z))); double far = Math.Sqrt(x * x + (z - r) * (z - r));
                on = Math.Sqrt(Math.Max(0, far * far - r * r)); turn = Math.Max(0, Math.Atan2(z - r, x) + Math.Atan2(r, on));
            }
            double bend = r * turn; Func<double, V> After = s => { double a = s >= bend ? turn : s / r, more = Math.Max(0, s - bend); return p + along * (r * Math.Sin(a) + more * Math.Cos(a)) + side * (r * (1 - Math.Cos(a)) + more * Math.Sin(a)); };
            // The rest keeps every one of its places, or the other end would move by a few metres.
            double all = Math.Max(from + bend + on + kLedOn, way > 0 ? was.Last : -was.first); int first = way > 0 ? 0 : Math.Min(0, (int)Math.Floor((-all - was.first) / was.step)), last = way > 0 ? Math.Max(was.Count - 1, (int)Math.Ceiling((all - was.first) / was.step)) : was.Count - 1;
            var m = new Track { name = was.name, kind = was.kind, step = was.step, first = was.first + first * was.step, lanes = was.lanes, width = was.width, twoWay = was.twoWay, keeps = true, p = new V[last - first + 1], heading = new double[last - first + 1] };
            for (int i = first; i <= last; i++) { double s = (was.first + i * was.step) * way; m.p[i - first] = s <= from ? was.p[i] : After(s - from); m.heading[i - first] = s <= from ? was.heading[i] : there - left * (s - from >= bend ? turn : (s - from) / r); }
            m.radius = bend > 0 ? Math.Min(was.radius, r) : was.radius; middle = m; return After(bend + on);
        }

        /// <summary>A new line for a road through the places behind and ahead of its middle, with its steps as they were, so that what does not bend stays where it is.</summary>
        private static Track Steps(Track was, List<V>[] sides)
        {
            V at = was.At(0, out double h); var l = new V[2][];
            for (int k = 0; k < 2; k++)
            {
                var r = new List<V>(); V from = at; double left = was.step; foreach (V to in sides[k]) { double d = (to - from).Length, on = left; while (on <= d + 1e-6) { r.Add(from + (to - from) * (on / Math.Max(1e-9, d))); on += was.step; } left = on - d; from = to; }
                if (left > 1e-3 && r.Count > 1) r.Add(r[r.Count - 1] * 2 - r[r.Count - 2]); // not shorter than it was
                l[k] = r.ToArray();
            }
            var m = new Track { name = was.name, kind = was.kind, step = was.step, first = -l[0].Length * was.step, lanes = was.lanes, width = was.width, twoWay = was.twoWay, keeps = true, p = l[0].Reverse().Concat(new[] { at }).Concat(l[1]).ToArray() };
            m.heading = new double[m.p.Length]; m.Head(); double turn = 2 * Math.PI * Math.Round((h - m.heading[l[0].Length]) / (2 * Math.PI)); for (int i = 0; i < m.heading.Length; i++) m.heading[i] += turn; return m;
        }

        /// <summary>The line of a leg from a place to an open end: straight on for so far at least, with the widest bends that fit, and then straight for as long as it can. Null when there is none.</summary>
        internal static List<V> Into(V from, double heading, V to, double on, double keep, bool ramp)
        {
            double far = (to - from).Length; foreach (double radius in ramp ? s_Ramp : s_Wide) for (double s = far - 20; s >= keep; s -= 20)
            {
                var l = Bend(from + V.Along(heading) * s, heading, to, on, radius); if (l == null) continue; var r = new List<V>(); for (double x = 0; x < s - 0.1; x += 5) r.Add(from + V.Along(heading) * x); r.Add(from + V.Along(heading) * s); r.AddRange(l); return r;
            }
            return null;
        }
        /// <summary>The least of the bends above.</summary>
        internal static double Least(bool ramp) => (ramp ? s_Ramp : s_Wide).Last();

        /// <summary>Two bends, one after the other, from a place to another with the headings given there. Null when one of them is too tight or turns too far.</summary>
        private static List<V> Bend(V a, double ha, V b, double hb, double least)
        {
            V v = b - a, s = V.Along(ha), e = V.Along(hb), t = s + e; double q = 2 * (s.Dot(e) - 1), d;
            if (v.Dot(s) <= 0 || v.Dot(e) <= 0) return null;
            if (Math.Abs(q) < 1e-9) d = v.Dot(v) / (2 * v.Dot(t));
            else { double k = 2 * v.Dot(t), root = Math.Sqrt(k * k - 4 * q * v.Dot(v)); d = (k - root) / (2 * q); } // q is below 0, so there is one above 0
            if (!(d > 1)) return null;
            V half = (a + s * d + b - e * d) * 0.5; var r = new List<V>();
            return Arc(a, ha, half, least, r) && Arc(b, hb + Math.PI, half, least, null) ? Back(r, b, hb, half) : null;
        }

        private static List<V> Back(List<V> r, V b, double hb, V half) { var l = new List<V>(); Arc(b, hb + Math.PI, half, 0, l); l.Reverse(); r.AddRange(l.Skip(1)); r.Add(b); return r; }

        /// <summary>An arc from a place with a heading to another place, without its first point.</summary>
        private static bool Arc(V a, double heading, V to, double least, List<V> into)
        {
            var d = to - a; double c = d.Length, turn = 2 * Track.Wrap(Math.Atan2(d.z, d.x) - heading);
            if (Math.Abs(turn) > 1.7) return false;
            double radius = Math.Abs(turn) < 1e-6 ? 1e9 : c / (2 * Math.Sin(Math.Abs(turn) / 2)); if (radius < least) return false;
            if (into == null) return true;
            double length = Math.Abs(turn) < 1e-6 ? c : radius * Math.Abs(turn); int n = Math.Max(1, (int)Math.Round(length / 5));
            for (int i = 1; i <= n; i++) { double f = (double)i / n, x = turn * f; into.Add(Math.Abs(turn) < 1e-6 ? a + d * f : a + V.Along(heading + x / 2) * (2 * radius * Math.Sin(Math.Abs(x) / 2))); }
            return true;
        }

        /// <summary>The stump that a carriageway runs into at its end (1) or its beginning (-1), or null.</summary>
        public static Meet At(Plan p, Track t, int end)
        {
            bool own = t.Extra, road = own || t.kind == Kind.Road && t.twoWay && !t.level; if (t.kind != Kind.Main && !road || road && (own ? p.sideEnds.Count : p.roadEnds.Count) == 0) return null; Stump mine = null; if (own && !p.sideEnds.TryGetValue(p.Stub(t, end), out mine)) return null;
            var q = end > 0 ? t.p[t.Count - 1] : t.p[0]; double h = end > 0 ? t.heading[t.Count - 1] : t.heading[0] + Math.PI;
            foreach (var s in own ? new List<Stump> { mine } : road ? p.roadEnds : p.legs.SelectMany(l => l.stumps))
            {
                var d = q - s.at; if (Math.Cos(h - s.heading) < 0.9 || Math.Abs(d.Dot(V.Along(s.heading)) - kPast) > 10 || Math.Abs(d.Dot(V.Right(s.heading))) > 60) continue;
                // Traffic keeps right: what goes away does so on the right.
                var m = new Meet { stump = s, node = end > 0 ? s.right : s.left, y = end > 0 ? s.rightY : s.leftY, end = end }; double near = end > 0 ? t.Last : t.first; var at = t.At(near, out double g);
                m.station = near + (m.node - at).Dot(V.Along(g)); return m;
            }
            return null;
        }

        /// <summary>Why there is too little room between the last ramp and a stump, or null.</summary>
        internal static string Short(Plan p)
        {
            foreach (var t in p.tracks) foreach (int end in new[] { -1, 1 }) { var m = At(p, t, end); string no = m == null ? null : Short(p, t, m, out _); if (no != null) return no; }
            return null;
        }
        private static string Short(Plan p, Track t, Meet m, out double lacks)
        {
            lacks = 0; if (!p.Needs(t, false, out double lo, out double hi)) return null; double left = m.end > 0 ? m.station - hi : lo - m.station; lacks = 20 + m.Room(p, t) - left;
            return lacks > 0 ? FormattableString.Invariant($"{t.name} is {lacks:0} m too short: the interchange needs more room before the {(t.kind == Kind.Road ? "road" : "highway")} {m.stump.id}") : null;
        }

        /// <summary>
        /// A road that comes down to the node still falls there, and the highway that is there goes on level: a corner of up to 5 % in a high Stack. So the last metres turn gradually into the slope of that highway, at the same height. How
        /// long that takes depends on what is left behind the last ramp. Where the road got too steep for it, too low, or something passes there, it does as much of it as it can.
        /// </summary>
        private static void Level(Plan p, Track t, Meet m)
        {
            int at = t.Index(m.station), by = Math.Max(1, (int)Math.Round(10 / t.step)), back = at - m.end * by; if (back < 0 || back >= t.Count) return; double off = (t.y[back] - t.y[at]) / Math.Abs(t.Station(back) - t.Station(at)) + m.stump.grade; if (Math.Abs(off) < 0.003) return;
            double left = kLevel; if (p.Needs(t, false, out double lo, out double hi)) left = Math.Min(left, m.end > 0 ? m.station - hi : lo - m.station);
            foreach (var x in p.meetings) if (x.a == t || x.b == t) { var on = x.a == t ? x.ia : x.ib; foreach (int i in on) left = Math.Min(left, (m.station - t.Station(i)) * m.end); } if (left < 2 * kTurn) return; double bend = Math.Max(kTurn, Math.Min(left / 2, Math.Abs(off) * kRound));
            var was = t.y.ToArray(); var low = p.Floors(t); foreach (double part in new[] { 1, 0.75, 0.5, 0.25 })
            {
                bool good = true; for (int i = 0; i < t.Count; i++) { double d = (m.station - t.Station(i)) * m.end; if (d <= 0 || d >= left) continue; double f = Math.Max(0, d - bend) / (left - bend); t.y[i] = was[i] - off * part * (d < bend ? d - d * d / (2 * bend) : bend / 2 * (1 - f * f * (3 - 2 * f))); if (t.y[i] < Math.Min(was[i], low[i]) - 0.05) good = false; }
                for (int i = 1; i < t.Count && good; i++) if ((m.station - t.Station(i)) * m.end < left + t.step && Math.Abs(t.y[i] - t.y[i - 1]) > p.Rise(t, i) + 0.01 * t.step) good = false;
                if (good) return; was.CopyTo(t.y, 0);
            }
        }
        /// <summary>So far back it may go down or up a little for that, at most. The turn into the other slope is so round, and so long at least.</summary>
        private const double kLevel = 400, kRound = 2000, kTurn = 30;

        /// <summary>Why a leg does not fit between the last ramp and its stump, or null: then the heights end exactly at the nodes.</summary>
        public static string Reached(Plan p)
        {
            foreach (var t in p.tracks)
                foreach (int end in new[] { -1, 1 })
                {
                    var m = At(p, t, end); if (m == null) continue;
                    string few = Short(p, t, m, out double lacks); if (few != null) { if (p.faults == null) return few; p.Note(few, 1 + lacks / 10); }
                    double off = m.y - t.Height(m.station); if (Math.Abs(off) > 0.6) { string no = FormattableString.Invariant($"{t.name} would reach the {(t.kind == Kind.Road ? "road" : "highway")} {m.stump.id} {Math.Abs(off):0.0} m too {(off < 0 ? "high" : "low")}"); if (p.faults == null) return no; p.Note(no, 1 + Math.Abs(off)); }
                    for (int i = 0; i < t.Count; i++) { double d = Math.Abs(t.Station(i) - m.station); if (d < 100) t.y[i] += off * (1 - d / 100); }
                    Level(p, t, m);
                }
            return null;
        }
    }
}
