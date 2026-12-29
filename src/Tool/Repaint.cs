using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>A lane as the game has it: its curve in the direction of its traffic, and the two points of the game's own network that it leads from and to.</summary>
    internal sealed class ReadLane
    {
        /// <summary>The number by which the game side knows it again.</summary>
        public long lane;
        public P[] curve; public double width, speed; public ulong from, to; public bool node, highway;
        /// <summary>For a way through a junction: whoever takes it has to stop or give way before it.</summary>
        public bool stops, yields;
        /// <summary>A way that the game keeps for cars that have no better one.</summary>
        public bool rare;
    }

    /// <summary>What a road or junction is for the paint.</summary>
    internal enum Role { None, /// <summary>Only read, because the paint beside it depends on it.</summary>
        Around, Painted }

    /// <summary>The one place that says which roads get our paint. All others stay the game's.</summary>
    internal static class Which
    {
        /// <summary>highway: the road is a highway or a ramp, or one of those ends at the junction. beside: the road ends at such a junction, or the junction is the other end of such a road.</summary>
        public static Role Of(bool junction, bool highway, bool beside) => highway ? Role.Painted : !beside ? Role.None : junction ? Role.Around : Role.Painted;
    }

    /// <summary>The space that the lanes of a road take, with half their width.</summary>
    internal struct Box
    {
        public double x0, x1, y0, y1, z0, z1;

        public static Box Of(IEnumerable<ReadLane> lanes)
        {
            var b = new Box { x0 = 1e9, y0 = 1e9, z0 = 1e9, x1 = -1e9, y1 = -1e9, z1 = -1e9 };
            foreach (var l in lanes) foreach (var p in l.curve) { double h = l.width / 2; b.x0 = Math.Min(b.x0, p.x - h); b.x1 = Math.Max(b.x1, p.x + h); b.z0 = Math.Min(b.z0, p.z - h); b.z1 = Math.Max(b.z1, p.z + h); b.y0 = Math.Min(b.y0, p.y); b.y1 = Math.Max(b.y1, p.y); }
            return b;
        }

        /// <summary>Seen from above.</summary>
        public double Far(Box b) { double x = Math.Max(0, Math.Max(b.x0 - x1, x0 - b.x1)), z = Math.Max(0, Math.Max(b.z0 - z1, z0 - b.z1)); return Math.Sqrt(x * x + z * z); }
        /// <summary>So close that the one can change the paint of the other. A little more than what Painter still takes for one road.</summary>
        public bool Touches(Box b) => Far(b) < 5 && Math.Max(b.y0 - y1, y0 - b.y1) < 3;
    }

    /// <summary>One road or junction as it was read. Never changed afterwards, so any thread may look at it.</summary>
    internal sealed class ReadRoad
    {
        public readonly int road; public readonly Role role; public readonly ReadLane[] lanes; public readonly Box box;
        /// <summary>The same number again: the same lanes in the same places. And: the same entities and points of the game too. The game can give new ones each time it makes a junction anew, so those alone are no other look.</summary>
        public readonly ulong shape, names;

        public ReadRoad(int road, Role role, IEnumerable<ReadLane> all)
        {
            this.road = road; this.role = role; lanes = all.OrderBy(l => l.curve[0].x).ThenBy(l => l.curve[0].z).ThenBy(l => l.curve[3].x).ThenBy(l => l.curve[3].z).ThenBy(l => l.from).ThenBy(l => l.to).ToArray(); box = Box.Of(lanes); var s = Sum.New; var n = Sum.New; s.Add((int)role);
            foreach (var l in lanes) { foreach (var p in l.curve) s.Add(p); s.Add(l.width); s.Add(l.speed); s.Add((l.node ? 1 : 0) | (l.highway ? 2 : 0) | (l.stops ? 4 : 0) | (l.yields ? 8 : 0) | (l.rare ? 16 : 0)); n.Add(l.lane); n.Add((long)l.from); n.Add((long)l.to); }
            shape = s.value; names = n.value;
        }

        /// <summary>
        /// This road, with its lanes where they were before when they still are, to 5 cm: the game bends the ways of a junction to the lanes beside it a little differently when it makes only some of them anew.
        /// Without that our own work would lead to more of it.
        /// </summary>
        public ReadRoad Like(ReadRoad before)
        {
            const double kOff = 0.05; if (before == null || before.role != role || before.lanes.Length != lanes.Length) return this; var left = before.lanes.ToList(); var r = new List<ReadLane>();
            foreach (var l in lanes)
            {
                int i = left.FindIndex(o => o.node == l.node && o.highway == l.highway && o.stops == l.stops && o.yields == l.yields && o.rare == l.rare && Math.Abs(o.width - l.width) < 0.01 && Math.Abs(o.speed - l.speed) < 0.01 && Enumerable.Range(0, 4).All(k => (o.curve[k].Flat - l.curve[k].Flat).Length < kOff && Math.Abs(o.curve[k].y - l.curve[k].y) < kOff));
                if (i < 0) return this; r.Add(new ReadLane { lane = l.lane, curve = left[i].curve, width = left[i].width, speed = left[i].speed, from = l.from, to = l.to, node = l.node, highway = l.highway, stops = l.stops, yields = l.yields, rare = l.rare }); left.RemoveAt(i);
            }
            return new ReadRoad(road, role, r);
        }
    }

    /// <summary>One number for much, so that much can be compared at once. Lengths count to the centimetre.</summary>
    internal struct Sum
    {
        public ulong value;
        public static Sum New => new Sum { value = 14695981039346656037 };
        public void Add(long v) { value = (value ^ (ulong)v) * 1099511628211; value ^= value >> 29; }
        public void Add(double v) => Add((long)Math.Round(v * 100));
        public void Add(P p) { Add(p.x); Add(p.y); Add(p.z); }
    }

    /// <summary>All roads and junctions that are painted or read, and which of them lie so that one can change the paint of another.</summary>
    internal sealed class RoadMap
    {
        /// <summary>As far as a lane can change the paint: a lane that joins changes the dashes 300 m away (Painter), and lanes that are moved softly change it from a little farther still.</summary>
        public const double kReach = 460;
        private const double kCell = 128;
        private readonly Dictionary<int, ReadRoad> m_Roads = new Dictionary<int, ReadRoad>();
        private readonly Dictionary<long, List<int>> m_Cells = new Dictionary<long, List<int>>();

        public int Count => m_Roads.Count;
        public IEnumerable<ReadRoad> All => m_Roads.Values;
        public ReadRoad this[int road] => m_Roads.TryGetValue(road, out var r) ? r : null;

        private static IEnumerable<long> Cells(Box b, double more)
        {
            for (long x = (long)Math.Floor((b.x0 - more) / kCell); x <= (long)Math.Floor((b.x1 + more) / kCell); x++) for (long z = (long)Math.Floor((b.z0 - more) / kCell); z <= (long)Math.Floor((b.z1 + more) / kCell); z++) yield return x * 1000003L + z;
        }

        public void Put(ReadRoad r) { Remove(r.road); m_Roads[r.road] = r; foreach (long c in Cells(r.box, 0)) { if (!m_Cells.TryGetValue(c, out var l)) m_Cells[c] = l = new List<int>(); l.Add(r.road); } }
        public void Remove(int road) { if (!m_Roads.TryGetValue(road, out var r)) return; m_Roads.Remove(road); foreach (long c in Cells(r.box, 0)) if (m_Cells.TryGetValue(c, out var l)) { l.Remove(road); if (l.Count == 0) m_Cells.Remove(c); } }
        public void Clear() { m_Roads.Clear(); m_Cells.Clear(); }

        /// <summary>
        /// The roads whose paint can have to do with these places: those that hang together with them, from one that touches to the next, and are not farther away than that in a straight line.
        /// The way along the roads is never shorter than the straight line, so none is missed. A road that passes over or lies apart is not among them.
        /// </summary>
        public List<ReadRoad> Near(IList<Box> from, double metres = kReach)
        {
            var seen = new HashSet<int>(); var r = new List<ReadRoad>(); var open = new Queue<Box>(from);
            while (open.Count > 0) { var b = open.Dequeue(); foreach (long c in Cells(b, 5)) if (m_Cells.TryGetValue(c, out var l)) foreach (int i in l) { if (seen.Contains(i)) continue; var o = m_Roads[i]; if (!b.Touches(o.box)) continue; seen.Add(i); if (!from.Any(f => f.Far(o.box) <= metres)) continue; r.Add(o); open.Enqueue(o.box); } }
            return r;
        }
    }

    /// <summary>What waits for paint. What has changed last comes first, because that is where the player looks.</summary>
    internal sealed class RepaintQueue
    {
        private readonly Dictionary<int, long> m_Asked = new Dictionary<int, long>();
        private readonly HashSet<int> m_Waiting = new HashSet<int>();
        private long m_Last;

        public int Count => m_Waiting.Count;
        public void Add(int road) { m_Asked[road] = ++m_Last; m_Waiting.Add(road); }
        public void Forget(int road) { m_Asked.Remove(road); m_Waiting.Remove(road); }
        /// <summary>The numbers go on, so that nothing from before counts as asked for now.</summary>
        public void Clear() { m_Asked.Clear(); m_Waiting.Clear(); }

        /// <summary>False when the road has changed again since, or is gone: then what was worked out for it is old.</summary>
        public bool Fresh(int road, long asked) => m_Asked.TryGetValue(road, out long now) && now == asked;

        /// <summary>The next portion: the newest, and those of the others that lie around it, because they need the same lanes. With the number under which each was asked for.</summary>
        public Dictionary<int, long> Take(RoadMap map, int most)
        {
            var r = new Dictionary<int, long>(); if (m_Waiting.Count == 0) return r; int first = -1; long newest = long.MinValue; foreach (int i in m_Waiting) { long n = m_Asked[i]; if (n > newest) { newest = n; first = i; } } Action<int> take = i => { if (m_Waiting.Remove(i)) r[i] = m_Asked[i]; }; take(first); var at = map[first]; if (at == null) return r;
            foreach (var o in map.Near(new[] { at.box }, 1000).Where(o => m_Waiting.Contains(o.road)).OrderBy(o => o.box.Far(at.box)).ThenBy(o => o.road)) { if (r.Count >= most) break; take(o.road); }
            return r;
        }
    }

    /// <summary>The paint of one road, worked out and ready for the game.</summary>
    internal sealed class Painted
    {
        internal struct Line { public P[] curve; public double wide; public bool yellow; public Rule rule; }
        public int road; public long asked;
        /// <summary>A road, and no highway, ramp or junction.</summary>
        public bool street;
        public readonly List<Line> lines = new List<Line>();
        /// <summary>Lanes that lie elsewhere now: where the game puts them, and where they are to be.</summary>
        public readonly List<KeyValuePair<P[], P[]>> moved = new List<KeyValuePair<P[], P[]>>();
        /// <summary>The same number again: it looks the same.</summary>
        public ulong Same { get { var s = Sum.New; foreach (var l in lines) { foreach (var p in l.curve) s.Add(p); s.Add(l.wide); s.Add((l.yellow ? 1 : 0) + 2 * (int)l.rule); } s.Add(lines.Count); foreach (var m in moved) { foreach (var p in m.Key) s.Add(p); foreach (var p in m.Value) s.Add(p); } return s.value; } }
    }

    /// <summary>From what was read to what is painted. Knows nothing of the game and changes nothing, so it runs on any thread.</summary>
    internal static class Repaint
    {
        /// <summary>The lanes of these roads as the painter takes them. of: which lane each of them is.</summary>
        public static List<LanePiece> Pieces(IEnumerable<ReadRoad> roads, out List<ReadLane> of)
        {
            var all = roads.OrderBy(r => r.road).SelectMany(r => r.lanes.Select(l => new { r.road, lane = l })).ToList();
            // A way for want of a better one counts only where there is none: a lane that ends has often no other.
            var well = new HashSet<ulong>(all.Where(l => l.lane.node && !l.lane.rare).Select(l => l.lane.from)); all.RemoveAll(l => l.lane.rare && well.Contains(l.lane.from)); of = all.Select(l => l.lane).ToList();
            var starts = new Dictionary<ulong, List<int>>(); for (int i = 0; i < all.Count; i++) { if (!starts.TryGetValue(all[i].lane.from, out var l)) starts[all[i].lane.from] = l = new List<int>(); l.Add(i); }
            var pieces = all.Select((x, i) =>
            {
                var l = x.lane; var to = starts.TryGetValue(l.to, out var next) ? next.Where(j => j != i).ToArray() : new int[0]; bool ends(Func<ReadLane, bool> f) => !l.node && to.Any(j => all[j].lane.node && f(all[j].lane));
                return new LanePiece { at = Places(l.curve).Select(t => At(l.curve, t)).ToArray(), width = l.width, road = x.road, node = l.node, highway = l.highway, speed = l.speed, to = to, stops = ends(n => n.stops), yields = ends(n => n.yields) };
            }).ToList();
            return pieces;
        }

        /// <summary>The paint of the wanted roads, which are among these. ease: also move lanes softly.</summary>
        public static List<Painted> Of(IEnumerable<ReadRoad> roads, IDictionary<int, long> wanted, bool left, bool ease, Func<IList<LanePiece>, List<Stroke>> paint)
        {
            var known = roads.ToDictionary(r => r.road); var pieces = Pieces(known.Values, out var of); var r = new Dictionary<int, Painted>(); foreach (var w in wanted) if (known.TryGetValue(w.Key, out var k) && k.role == Role.Painted) r[w.Key] = new Painted { road = w.Key, asked = w.Value, street = k.lanes.All(l => !l.node && !l.highway) };
            if (ease)
            {
                var by = Easing.Of(pieces, left);
                for (int i = 0; i < pieces.Count; i++)
                {
                    if (!by.TryGetValue(pieces[i], out var aside) || known[pieces[i].road].role != Role.Painted || aside.All(a => Math.Abs(a) < 0.005)) continue;
                    var curve = Aside(of[i].curve, pieces[i].at, aside); pieces[i].at = Places(of[i].curve).Select(t => At(curve, t)).ToArray(); if (r.TryGetValue(pieces[i].road, out var p)) p.moved.Add(new KeyValuePair<P[], P[]>(of[i].curve, curve));
                }
            }
            foreach (var s in paint(pieces)) if (r.TryGetValue(s.road, out var p)) foreach (var c in Curves(s.at)) p.lines.Add(new Painted.Line { curve = c, wide = s.wide, yellow = s.yellow, rule = s.rule });
            return r.Values.OrderByDescending(p => p.asked).ToList();
        }

        // ---- curves ----

        public static P At(P[] c, double t) { double u = 1 - t, a = u * u * u, b = 3 * u * u * t, d = 3 * u * t * t, e = t * t * t; return new P(c[0].Flat * a + c[1].Flat * b + c[2].Flat * d + c[3].Flat * e, c[0].y * a + c[1].y * b + c[2].y * d + c[3].y * e); }

        /// <summary>Where along the curve its places are, one about every 2 m.</summary>
        public static double[] Places(P[] c)
        {
            const double kStep = 2; double rough = (c[1].Flat - c[0].Flat).Length + (c[2].Flat - c[1].Flat).Length + (c[3].Flat - c[2].Flat).Length; int m = Math.Max(8, (int)Math.Ceiling(rough)); var far = new double[m + 1]; V was = c[0].Flat;
            for (int i = 1; i <= m; i++) { V p = At(c, i / (double)m).Flat; far[i] = far[i - 1] + (p - was).Length; was = p; }
            int n = Math.Max(1, (int)Math.Ceiling(far[m] / kStep - 1e-6)), k = 0; var r = new double[n + 1]; r[n] = 1; for (int i = 1; i < n; i++) { double s = far[m] * i / n; while (far[k + 1] < s) k++; r[i] = (k + (s - far[k]) / (far[k + 1] - far[k])) / m; } return r;
        }

        /// <summary>The curve, moved to the right by so much at each of its places. The game keeps one curve for a lane, so it is the one that comes nearest, with its ends exact.</summary>
        public static P[] Aside(P[] c, P[] at, double[] by)
        {
            var t = Places(c); int n = t.Length - 1; Func<int, V> off = i => { V v = at[Math.Min(n, i + 1)].Flat - at[Math.Max(0, i - 1)].Flat; double l = v.Length; return l < 1e-9 ? new V(0, 0) : new V(v.z, -v.x) * (by[i] / l); };
            V first = off(0), last = off(n), pb = new V(0, 0), pc = new V(0, 0); double bb = 0, bc = 0, cc = 0;
            for (int i = 1; i < n; i++) { double u = 1 - t[i], b = 3 * u * u * t[i], d = 3 * u * t[i] * t[i]; V rest = off(i) - first * (u * u * u) - last * (t[i] * t[i] * t[i]); bb += b * b; bc += b * d; cc += d * d; pb += rest * b; pc += rest * d; }
            double det = bb * cc - bc * bc; V x = det < 1e-6 ? first : (pb * cc - pc * bc) * (1 / det), y = det < 1e-6 ? last : (pc * bb - pb * bc) * (1 / det); return new[] { new P(c[0].Flat + first, c[0].y), new P(c[1].Flat + x, c[1].y), new P(c[2].Flat + y, c[2].y), new P(c[3].Flat + last, c[3].y) };
        }

        /// <summary>A line through places as few curves of the kind that the game draws, nowhere more than 2 cm beside it. At a corner a new one begins.</summary>
        public static List<P[]> Curves(P[] at)
        {
            const double kOff = 0.02, kLongest = 100; var r = new List<P[]>(); int n = at.Length - 1; Func<int, V> along = i => at[i + 1].Flat - at[i].Flat; Func<V, V, double> turn = (a, b) => Math.Abs(Math.Atan2(a.x * b.z - a.z * b.x, a.Dot(b)));
            for (int i = 0; i < n;)
            {
                int j = i + 1; var best = Curve(at, i, j); double length = along(i).Length;
                for (int k = j; k < n && turn(along(k - 1), along(k)) < 0.35 && length < kLongest; k++) { length += along(k).Length; var c = Curve(at, i, k + 1); if (Off(c, at, i, k + 1) > kOff) { if (k > i + 6) break; continue; } best = c; j = k + 1; }
                r.Add(best); i = j;
            }
            return r;
        }

        private static P[] Curve(P[] at, int i, int j)
        {
            double length = 0; for (int k = i; k < j; k++) length += (at[k + 1].Flat - at[k].Flat).Length; double third = length / 3;
            // How the line runs at its end: as between the last two places, and half of the turn from there to the ones before.
            Func<int, int, V> way = (e, d) => { V a = at[e + d].Flat - at[e].Flat; a = a * (1 / Math.Max(1e-9, a.Length)); if (j - i < 2) return a; V b = at[e + 2 * d].Flat - at[e + d].Flat; b = b * (1 / Math.Max(1e-9, b.Length)); V w = a * 1.5 - b * 0.5; return w * (1 / Math.Max(1e-9, w.Length)); };
            V f = way(i, 1), l = way(j, -1); double up = (at[i + 1].y - at[i].y) / Math.Max(1e-9, (at[i + 1].Flat - at[i].Flat).Length), down = (at[j - 1].y - at[j].y) / Math.Max(1e-9, (at[j - 1].Flat - at[j].Flat).Length); return new[] { at[i], new P(at[i].Flat + f * third, at[i].y + up * third), new P(at[j].Flat + l * third, at[j].y + down * third), at[j] };
        }

        private static double Off(P[] c, P[] at, int i, int j)
        {
            var t = Places(c); var p = t.Select(x => At(c, x)).ToArray(); double most = 0; int k = 0;
            for (int m = i + 1; m < j; m++)
            {
                Func<int, double> off = s => { V a = p[s].Flat, d = p[s + 1].Flat - a, w = at[m].Flat - a; double u = Math.Max(0, Math.Min(1, w.Dot(d) / Math.Max(1e-12, d.Dot(d)))); double y = p[s].y + (p[s + 1].y - p[s].y) * u - at[m].y; return Math.Sqrt((w - d * u).Dot(w - d * u) + y * y); };
                while (k < p.Length - 2 && off(k + 1) <= off(k)) k++; most = Math.Max(most, off(k));
            }
            return most;
        }
    }
}
