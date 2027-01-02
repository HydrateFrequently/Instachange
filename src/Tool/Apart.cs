using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// Arrows and points that lie on top of each other on the screen. While the camera moves each is at its true place. As soon as it rests they slide apart, quickly but so that the eye can follow them,
    /// and then they are held where they are until the camera moves again, whatever the pointer and the plan do. Then they go back the same way.
    /// All places are on a screen 1080 high, from its lower left corner, and times are in seconds.
    /// </summary>
    internal sealed class Apart
    {
        // How it feels.
        /// <summary>So long the camera has to rest, and so long the slide takes: fast at first, with a soft end.</summary>
        public const float kRest = 0.1f, kSlide = 0.2f;
        /// <summary>When a frame takes longer than this, nobody could follow the slide: all go to their places at once.</summary>
        private const float kSlow = 0.07f;
        /// <summary>The clear gap around each thing, in pixels, so that a click that is a little off hits nothing instead of the neighbour. Easy to change: more of it moves more things aside.</summary>
        public const double kGap = 8;
        /// <summary>Two that are this far apart are clear of each other and stay, and nothing goes further than this.</summary>
        public const double kClear = kGap - 2, kMost = 170;
        /// <summary>The camera rests while it moves no more than this between two moments, and what is held is let go when it has moved further than this.</summary>
        private const double kStill = 0.4, kMoves = 4, kDrift = 5;
        /// <summary>After a click on an arrow a thing is held although its true place moved by so much. After a change of a size it only is when it moved by so little: it has to go with its road.</summary>
        private const double kKeeps = 90, kFollows = 12;
        /// <summary>An arrow is held as long as its road is no further away than it was and this.</summary>
        private const double kRoadKeeps = 160, kRoadFollows = 60;
        /// <summary>How much further away a place counts that is not in the direction where a thing would like to go, one that covers something that is still to be placed.</summary>
        private const double kAstray = 0.8, kCovers = 60;

        /// <summary>An arrow pair, which is a box around its place, or a point, which is a flat disc. way: where it would like to go. road: for arrows, the places of their road. along: for points, those of the road that they change. rank: the lowest is placed first.</summary>
        public struct Thing { public string key; public V at; public double left, right, down, up; public bool disc; /* The end of a road: all others make room for it, so it is right on that end (R, 31 December 2026). */ public bool stays; public V way; public Func<List<V>> road, along; public int rank; }

        private sealed class Spot { public V from, to, off, was, foot, seen; public float start; public double leash; public bool stands; }
        private readonly Dictionary<string, Spot> m_Spots = new Dictionary<string, Spot>();
        private Dictionary<string, V> m_Drawn = new Dictionary<string, V>(), m_Last = new Dictionary<string, V>();
        private double[] m_View, m_HeldView; private float m_MovedAt = -100, m_LeftAt = -100, m_Now; private bool m_Held;

        public void Forget() { m_Calm = 0; m_Late.Clear(); m_Spots.Clear(); m_Drawn.Clear(); m_Last.Clear(); m_View = m_HeldView = null; m_Held = false; m_LeftAt = -100; }
        /// <summary>This one was taken by the hand. It starts again from its true place.</summary>
        public void Drop(string key) { m_Calm = 0; m_Spots.Remove(key); m_Drawn.Remove(key); }

        /// <summary>Whether things are at rest: the camera is, and nothing slides.</summary>
        public bool Rests => m_Held && m_Spots.Values.All(s => m_Now - s.start >= kSlide);
        private int m_Calm;
        /// <summary>All rested for some moments, so another Step with the same things would change nothing. Pass takes its place then.</summary>
        public bool Quiet => m_Calm >= 3;
        public void Pass(float now) => m_Now = now;
        /// <summary>Goes up with each new arrangement.</summary>
        public int Times { get; private set; }
        /// <summary>Where all things are when the slide is over.</summary>
        public IEnumerable<KeyValuePair<string, V>> Goals => m_Spots.Select(s => new KeyValuePair<string, V>(s.Key, s.Value.to));
        /// <summary>Where a thing is drawn now, and what takes the click.</summary>
        public V At(string key, V real) => m_Drawn.TryGetValue(key, out V at) ? at : real;
        /// <summary>Where it was drawn the moment before: when frames are slow, that is what the player saw and clicked.</summary>
        public V Before(string key, V real) => m_Last.TryGetValue(key, out V at) ? at : real;
        /// <summary>Where it will stand when the slide is over. A click there counts already.</summary>
        public V Goal(string key, V real) => m_Held && m_Spots.TryGetValue(key, out var s) ? s.to : real;

        /// <summary>From 0 to 1 while a slide goes on.</summary>
        public static double Ease(double seconds) { double t = 1 - Math.Max(0, Math.Min(1, seconds / kSlide)); return 1 - t * t * t; }

        private static double Moved(double[] a, double[] b) { double most = 0; for (int i = 0; i < a.Length; i++) most = Math.Max(most, Math.Abs(a[i] - b[i])); return most; }

        /// <summary>
        /// The next moment. view: numbers that change by about one for each pixel that the camera moves the map. follow: the last change was that of a size, so points go with their roads.
        /// busy: the solver is still at work. The shapes come and go meanwhile, and nothing goes along with them. When it is done, what is still right stays and the rest moves once.
        /// covered: parts of the screen under a window, each as left, right, lower and upper edge. width: of the screen.
        /// </summary>
        public void Step(float now, double[] view, List<Thing> things, bool follow, bool busy, IList<double[]> covered, double width)
        {
            int times = Times; bool slow = now - m_Now > kSlow; m_Now = now; bool first = m_View == null, trembles = !first && Moved(m_View, view) > 1e-9; if (first || Moved(m_View, view) > kStill) m_MovedAt = now; m_View = view;
            if (m_Held && Moved(m_HeldView, view) > kMoves)
            {
                // Back to the true places. What was on its way turns round where it is.
                m_Held = false; m_LeftAt = slow ? now - 2 * kSlide : now; foreach (var t in things) if (m_Spots.TryGetValue(t.key, out var s)) s.off = Now(s) - t.at; else m_Spots[t.key] = new Spot();
            }
            if (!m_Held && now - m_MovedAt >= kRest)
            {
                m_Held = true;  m_HeldView = view; double left = 1 - Ease(now - m_LeftAt); var from = new Dictionary<string, V>(); foreach (var t in things) from[t.key] = t.at + (m_Spots.TryGetValue(t.key, out var s) ? s.off * left : new V());
                m_Spots.Clear(); m_Late.Clear(); Place(things, from, slow, covered, width);
            }
            else if (m_Held)
            {
                // Another plan. What is still near its true place stays, and the rest finds a new one between the others.
                bool some = false; foreach (var t in things) { if (!m_Spots.TryGetValue(t.key, out var s)) { some = true; continue; } if (busy || (t.at - s.seen).Length < kDrift) continue; bool near = (t.at - s.seen).Length < kKeeps; s.seen = t.at; s.stands = t.stays ? trembles && near /* the camera moved it, not its road */ : Stays(s, t, follow); some |= !s.stands; }
                // While the solver works nothing makes room for the end of a road that comes and goes. If one of those is still there afterwards, it does then.
                if (!busy && m_Late.Count > 0) some |= things.Any(t => !t.stays && m_Spots.TryGetValue(t.key, out var s) && Covers(things, t, s.to));
                var came = busy && some ? things.Where(t => t.stays && !m_Spots.ContainsKey(t.key)).Select(t => t.key).ToList() : null; if (some) Place(things, things.ToDictionary(t => t.key, t => m_Spots.TryGetValue(t.key, out var s) ? Now(s) : t.at), slow, covered, width, busy); if (came != null) m_Late.UnionWith(came); else if (!busy) m_Late.Clear();
            }
            var old = m_Last; m_Last = m_Drawn; m_Drawn = old; m_Drawn.Clear(); double back = 1 - Ease(now - m_LeftAt);
            foreach (var t in things)
            {
                m_Spots.TryGetValue(t.key, out var s); V at = s == null ? t.at : m_Held ? Now(s) : t.at + s.off * back; m_Drawn[t.key] = at;
            }
            m_Calm = Rests && times == Times ? m_Calm + 1 : 0;
        }

        private static V? OnRoad(Thing t, V to) { V? best = null; if (t.road != null) foreach (V v in t.road()) if (best == null || (v - to).Length < (best.Value - to).Length) best = v; return best; }
        private V Now(Spot s) => s.from + (s.to - s.from) * Ease(m_Now - s.start);
        private static bool Stays(Spot s, Thing t, bool follow)
        {
            if (OnRoad(t, s.foot) is V on) return (on - s.foot).Length < s.leash + (follow ? kRoadFollows : kRoadKeeps);
            return (t.at - s.was).Length < (follow ? kFollows : kKeeps);
        }

        private readonly HashSet<string> m_Late = new HashSet<string>();
        /// <summary>Whether a thing would stand there on the end of a road that is new or has moved. For all others there is a place already, and nobody goes away from them a second time.</summary>
        private bool Covers(List<Thing> things, Thing t, V to) => things.Any(o => { if (!o.stays) return false; bool stands = m_Spots.TryGetValue(o.key, out var s) && s.stands; return (!stands || m_Late.Contains(o.key)) && Touch(t, to, o, stands ? s.to : o.at, 0); });
        private void Place(List<Thing> things, Dictionary<string, V> from, bool slow, IList<double[]> covered, double width, bool busy = false)
        {
            Times++; var old = things.Where(t => m_Spots.TryGetValue(t.key, out var s) && s.stands && (t.stays || busy || !Covers(things, t, s.to))).Select(t => t.key).ToList(); var to = Arrange(things, old.ToDictionary(k => k, k => m_Spots[k].to), covered, width);
            foreach (var t in things)
            {
                if (old.Contains(t.key)) continue; V at = to[t.key];
                m_Spots[t.key] = new Spot { from = from[t.key], to = at, start = slow || (from[t.key] - at).Length < 0.01 ? m_Now - 2 * kSlide : m_Now, was = t.at, foot = t.at, seen = t.at, stands = true, leash = OnRoad(t, t.at) is V on ? (on - t.at).Length : 0 };
            }
        }

        private static V Middle(Thing t) => new V((t.left + t.right) / 2, (t.down + t.up) / 2);
        /// <summary>So far a pair of arrows goes straight down at most, and from when on a point is led towards another thing: the cosine of the angle.</summary>
        private const double kAlong = 110, kTowards = 0.25;
        /// <summary>A point goes up to so many times as far along its road as it would have to go straight out, and no more pixels than this. Beyond that it would no longer be plain where it came from.</summary>
        private const double kFurther = 3, kPoint = 70;

        /// <summary>Whether the way there leads over something that isn't at the crowded spot itself: nothing jumps over another thing.</summary>
        private static bool Passes(Thing t, V p, List<Thing> placed, Dictionary<string, V> at) => placed.Any(o => !Touch(t, t.at, o, at[o.key], 0) && Enumerable.Range(1, 7).Any(i => Touch(t, t.at + (p - t.at) * (i / 8.0), o, at[o.key], 0)));

        /// <summary>Whether two things would touch at these places.</summary>
        public static bool Touch(Thing a, V p, Thing b, V q, double gap = kGap)
        {
            if (!a.disc && !b.disc) return p.x + a.left - gap < q.x + b.right && p.x + a.right + gap > q.x + b.left && p.z + a.down - gap < q.z + b.up && p.z + a.up + gap > q.z + b.down;
            if (a.disc && !b.disc) return Touch(b, q, a, p, gap);
            double x, z, wide = b.right + gap, high = b.up + gap;
            if (a.disc) { x = q.x - p.x; z = q.z - p.z; wide += a.right; high += a.up; }
            else { x = q.x - Math.Max(p.x + a.left, Math.Min(p.x + a.right, q.x)); z = q.z - Math.Max(p.z + a.down, Math.Min(p.z + a.up, q.z)); }
            return x * x / (wide * wide) + z * z / (high * high) < 1;
        }

        /// <summary>
        /// A place for each thing. What touches nothing stays where it is. Of those that touch each other all leave the crowded spot, no further than they have to. The owner's rule: what belongs together, a pair of arrows, goes as a group.
        /// A point goes along the road that it changes, so that it stays plain which one that is. Where that would lead towards another thing or much further, or there is no room, it goes straight out of the crowd.
        /// Predictable comes first: the directions have a fixed order, a pair of arrows always tries down first, and the same view always gives the same answer, whatever was before.
        /// </summary>
        public static Dictionary<string, V> Arrange(List<Thing> things, Dictionary<string, V> held, IList<double[]> covered, double width)
        {
            var r = new Dictionary<string, V>(); Func<Thing, V, bool> open = (t, p) => p.x + t.left > 0 && p.x + t.right < width && p.z + t.down > 0 && p.z + t.up < 1080 && covered.All(c => p.x + t.right < c[0] || p.x + t.left > c[1] || p.z + t.up < c[2] || p.z + t.down > c[3]);
            var order = things.OrderBy(t => held.ContainsKey(t.key) ? -1 : t.rank).ThenBy(t => t.key, StringComparer.Ordinal).ToList(); var put = new List<Thing>();
            for (int i = 0; i < order.Count; i++)
            {
                var t = order[i]; if (held.TryGetValue(t.key, out V stood)) { r[t.key] = stood; put.Add(t); continue; }
                // What is out of sight stays there, and nothing makes room for it.
                if (!open(t, t.at)) { r[t.key] = t.at; continue; }
                double reach = kMost + 2 * (t.right - t.left + t.up - t.down); var near = things.Where(o => o.key != t.key && (o.at - t.at).Length < reach + o.right - o.left + o.up).ToList(); var rivals = near.Where(o => !held.ContainsKey(o.key) && Touch(t, t.at, o, o.at, kClear) && open(o, o.at)).ToList(); var placed = put.Where(o => (r[o.key] - t.at).Length < reach + o.right - o.left + o.up).ToList();
                if (t.stays && !placed.Any(o => o.stays && Touch(t, t.at, o, r[o.key], 0))) { r[t.key] = t.at; put.Add(t); continue; }
                if (rivals.Count == 0 && !placed.Any(o => Touch(t, t.at, o, r[o.key], kClear))) { r[t.key] = t.at; put.Add(t); continue; }
                // later: where something else belongs, also when that has moved away.
                var later = near.Where(o => !rivals.Any(x => x.key == o.key)).ToList(); V way = t.way.Length > 1e-6 ? t.way * (1 / t.way.Length) : new V(0, 1), best = t.at; double least = 1e9;
                if (t.along != null) foreach (V p in t.along())
                {
                    V d = p - t.at; double far = d.Length; if (far < 4 || far > kPoint) continue; double cost = far * (d.Dot(way) < 0 ? 1.3 : 1) / kFurther; if (cost >= least || !open(t, p)) continue;
                    if (rivals.Any(o => { V to = o.at + Middle(o) - t.at; return to.Length > 3 && d.Dot(to) > kTowards * far * to.Length; }) || rivals.Concat(later).Any(o => Touch(t, p, o, o.at)) || placed.Any(o => Touch(t, p, o, r[o.key])) || Passes(t, p, placed, r)) continue; least = cost; best = p;
                }
                if (!t.disc) for (double far = 2; far <= kAlong && least == 1e9; far += 2) { V p = t.at + way * far; if (open(t, p) && !rivals.Concat(later).Any(o => Touch(t, p, o, o.at)) && !placed.Any(o => Touch(t, p, o, r[o.key]))) { least = far; best = p; } }
                bool done = !t.disc && least < 1e9; if (!done) foreach (bool leave in new[] { true, false })
                {
                    for (double far = leave ? 4 : 0; far <= kMost && far < least; far += 4) for (int k = 0; k < (far == 0 ? 1 : 24); k++)
                    {
                        double turn = k * Math.PI / 12; V d = new V(way.x * Math.Cos(turn) - way.z * Math.Sin(turn), way.x * Math.Sin(turn) + way.z * Math.Cos(turn)), p = t.at + d * far; double cost = far * (1 + kAstray * (1 - Math.Cos(turn)));
                        if (cost >= least || !open(t, p) || placed.Any(o => Touch(t, p, o, r[o.key])) || leave && rivals.Any(o => Touch(t, p, o, o.at))) continue;
                        cost += kCovers * later.Count(o => Touch(t, p, o, o.at, 0)); if (cost < least) { least = cost; best = p; }
                    }
                    if (least < 1e9) break;
                }
                r[t.key] = best; put.Add(t);
            }
            return r;
        }

        // ---- what there is to place ----

        /// <summary>A name for each point that stays the same from plan to plan.</summary>
        public static List<string> Keys(List<Drawn.Handle> points)
        {
            var r = new List<string>(); var many = new Dictionary<string, int>(); foreach (var h in points) { string k = $"{h.knob} {h.own} {h.track} {h.bend}"; many.TryGetValue(k, out int n); many[k] = n + 1; r.Add(n == 0 ? k : k + " " + n); }
            return r;
        }
        public static string Key(Drawn.Arrow a) => "arrow " + Steady.Key(a);

        /// <summary>
        /// Everything that can be clicked, the hidden points too: so nothing moves when one shows. see: where a place is on the screen, and how many pixels a metre has there, or 0 behind the eye. box: what an arrow covers there, as left, right, lower and upper edge.
        /// Arrows go down the screen, both together, and points outwards: along their road, or away from the middle.
        /// </summary>
        public static List<Thing> Of(Drawn plan, List<Pointed.Spot> spots, List<Drawn.Handle> points, List<string> keys, List<Drawn.Arrow> arrows, Func<P, KeyValuePair<V, double>> see, Func<Drawn.Arrow, double[]> box)
        {
            var r = new List<Thing>(); if (plan == null) return r;
            foreach (var g in arrows.GroupBy(Steady.Key))
            {
                var a = g.First(); var at = see(a.at); if (at.Value <= 0) continue; var all = g.Select(box).ToList(); V p = at.Key;
                r.Add(new Thing { key = Key(a), at = p, left = all.Min(b => b[0]) - p.x, right = all.Max(b => b[1]) - p.x, down = all.Min(b => b[2]) - p.z, up = all.Max(b => b[3]) - p.z, way = new V(0, -1), road = () => spots.Where(s => Pointed.Of(a, s.thing)).Select(s => see(s.at)).Where(s => s.Value > 0).Select(s => s.Key).ToList(), rank = a.ramp == null ? 0 : 1 });
            }
            if (s_WaysFor != points || s_WaysOf != plan || s_Ways.Length != points.Count) { s_Ways = points.Select(h => Way(plan, h)).ToArray(); s_WaysFor = points; s_WaysOf = plan; }
            for (int i = 0; i < points.Count; i++)
            {
                var h = points[i]; var at = see(h.at); if (at.Value <= 0) continue; double wide = Pointed.kPoint * at.Value, high = 0; for (int k = 0; k < 4; k++) { V d = V.Along(k * Math.PI / 4) * Pointed.kPoint; high = Math.Max(high, Math.Abs(see(new P(h.at.Flat + d, h.at.y)).Key.z - at.Key.z)); }
                V away = s_Ways[i];
                V way = away.Length < 1 ? new V(1, 0) : see(new P(h.at.Flat + away * (10 / away.Length), h.at.y)).Key - at.Key; r.Add(new Thing { key = keys[i], at = at.Key, left = -wide, right = wide, down = -high, up = high, disc = true, way = way, along = () => Road(h, spots, see), stays = h.knob == Settings.kStub, rank = h.knob == Settings.kStub ? -1 : h.track != null && Pointed.Thing(h.track).Length == 1 ? 3 : 4 });
            }
            return r;
        }

        /// <summary>For each point where it would like to go, on the map. That stays the same while the camera moves.</summary>
        [ThreadStatic] private static V[] s_Ways; [ThreadStatic] private static List<Drawn.Handle> s_WaysFor; [ThreadStatic] private static Drawn s_WaysOf;
        private static V Way(Drawn plan, Drawn.Handle h)
        {
            V away = h.at.Flat - plan.aim.at; if (h.track != null && (Pointed.Thing(h.track).Length == 1 || Pointed.Thing(h.track) == "road")) { V along = Along(plan, h); if (along.Length > 0) away = along * (along.Dot(away) < 0 ? -1 : 1); } return away;
        }

        /// <summary>Places on the screen along the road of a point, close to each other.</summary>
        private static List<V> Road(Drawn.Handle h, List<Pointed.Spot> spots, Func<P, KeyValuePair<V, double>> see)
        {
            var r = new List<V>(); string thing = Pointed.Thing(h.track); if (thing == null) return r; P? last = null;
            foreach (var s in spots)
            {
                if (s.thing != thing) { last = null; continue; } if (last is P a && (s.at.Flat - a.Flat).Length < 12) for (int i = 1; i <= 4; i++) { var x = see(new P(a.Flat + (s.at.Flat - a.Flat) * (i / 4.0), a.y + (s.at.y - a.y) * i / 4)); if (x.Value > 0) r.Add(x.Key); }
                last = s.at;
            }
            return r;
        }

        /// <summary>The direction of the road that a point is on, right there.</summary>
        private static V Along(Drawn plan, Drawn.Handle h)
        {
            double best = 1e9; V r = new V(); string thing = Pointed.Thing(h.track); foreach (var x in plan.roads) if (Pointed.Thing(x.track) == thing) for (int i = 0; i < 4; i++) { V a = x.curve[0].Flat + (x.curve[3].Flat - x.curve[0].Flat) * (i / 4.0), b = x.curve[0].Flat + (x.curve[3].Flat - x.curve[0].Flat) * ((i + 1) / 4.0); double d = ((a + b) * 0.5 - h.at.Flat).Length; if (d < best && (b - a).Length > 0.1) { best = d; r = (b - a) * (1 / (b - a).Length); } }
            return r;
        }

        /// <summary>The parts of the screen under this mod's window, which is at the left edge, the tiles in the middle, and the bar at the bottom. Measured on the owner's recording: all grow with the height of the screen.</summary>
        public static List<double[]> Covered(double width, bool advanced) => new List<double[]> { new[] { 0, 398.0, 88, advanced ? 1080 : 738 }, new[] { width / 2 - 366, width / 2 + 366, 88, 318 }, new[] { 0, width, 0, 98 } };
    }
}
