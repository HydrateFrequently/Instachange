using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// The land beside the roads of an interchange: banks and cuts with natural sides where the game would build walls and low bridges
    /// (R, 30 December 2026: "raising the whole thing up by 5-6 meters on concrete blocks looks really bad"). It takes a finished plan and changes none of its heights. Of each piece it says whether it lies on
    /// shaped land, which the game then takes for the ground, or stays as the game builds it by itself: high above the land, over another road, or where the sides have no room. Knows nothing of the game.
    /// The sides are as gentle as asked for where there is room, and steeper only beside what is in the way (R, 31 December 2026: "nice gentle slopes so the bedrock doesn't show if you have the room for it").
    /// See docs/game.md, "Banks and cuts".
    /// </summary>
    internal sealed class Banks
    {
        /// <summary>The highest bank and the deepest cut. Higher is a bridge, so that no interchange becomes a hill, and from 12 m down the game makes a tunnel.</summary>
        public const double kHigh = 10, kDeep = 11.95;
        /// <summary>A ditch that the player has asked for stays one however deep it is, as told by itself the game makes a tunnel of it.</summary>
        public const double kDitch = 30;
        /// <summary>From here on the game counts a road as raised or lowered, and builds walls.</summary>
        private const double kWalls = 4, kBridge = 8, kPillar = 3;
        /// <summary>The land stays level so far beside a road, rises so much per metre where the game shapes it by itself, and may be shaped so far beside a road at most.</summary>
        private const double kFlat = 2, kOwn = 1.4, kFar = 60;
        /// <summary>Roads that differ less in height don't pass over each other, and so near together the borders of two roads are in each other's way.</summary>
        private const double kApart = 1.5, kNear = 1;
        /// <summary>What is left of a bank or cut where the land is reached.</summary>
        private const double kLoose = 0.3;
        private const double kStep = 6, kCell = 40;
        /// <summary>Where the sides have no room they may get as steep as this, in degrees, which should still be grass. So many steps lie between.</summary>
        public const double kSteep = 35;
        private const int kTries = 4;
        /// <summary>The sides get steeper and gentler again along the road by so much per metre at most, and are as steep as beside a house for so many places before and after it.</summary>
        private const double kChange = 0.01;
        private const int kAround = 3;

        private struct Spot { public V at, way; /* up: so high above the land as it is */ public double y, up, half; public int road; }
        /// <summary>A short straight part of a road on the ground. far: how far from its middle the land changes, 0: it changes nothing, and only keeps the land beside it from being buried or dug away.</summary>
        private struct Strip { public V from, to; public double fromY, toY, half, far; /* how much the land rises per metre on the left and the right of it, at both ends */ public Sides begins, ends; }
        private struct Sides { public double left, right; public double Most => Math.Max(left, right); public static Sides Max(Sides a, Sides b, double less) => new Sides { left = Math.Max(a.left, b.left - less), right = Math.Max(a.right, b.right - less) }; }

        private readonly List<Strip> m_Strips = new List<Strip>();
        /// <summary>For each road of the plan its places, and whether the land is brought up or down to it where the game would build something else.</summary>
        private readonly Spot[][] m_On;
        /// <summary>How steep the sides of each road are, or null where the land beside it isn't shaped, and all roads by place.</summary>
        private readonly Sides[][] m_Steep;
        private readonly bool[] m_Set;
        private readonly double m_Rise;
        /// <summary>The sides that it was made for, in degrees.</summary>
        public readonly double sides;
        /// <summary>The corners of the land that can change.</summary>
        public V from = new V(1e9, 1e9), to = new V(-1e9, -1e9);
        /// <summary>Whether any land changes.</summary>
        public bool Any => from.x <= to.x;
        /// <summary>Of each road of the plan, whether it lies on a bank or in a cut in place of walls or a bridge.</summary>
        public IReadOnlyList<bool> Set => m_Set;

        /// <summary>Which roads lie on the ground by themselves.</summary>
        private readonly bool[] m_Low, m_Else;
        /// <summary>Why a road stays as the game builds it, for the tests.</summary>
        public readonly string[] Why;

        private Banks(int roads, double sides) { m_On = new Spot[roads][]; m_Steep = new Sides[roads][]; m_Set = new bool[roads]; m_Low = new bool[roads]; m_Else = new bool[roads]; Why = new string[roads]; this.sides = Math.Max(Ditch.kLeast, Math.Min(Ditch.kMost, sides)); m_Rise = Math.Tan(this.sides * Math.PI / 180); }

        /// <summary>The roads that lie in a cut, by place: what passes over them is a bridge there.</summary>
        private readonly Dictionary<long, List<Spot>> m_Cuts = new Dictionary<long, List<Spot>>();

        /// <summary>For all types, but not where the player has chosen a tunnel or raised land or lowers the whole: those have their own shape (see Ditch).</summary>
        public static bool For(Drawn plan) => plan != null && plan.elevation >= 0 && (plan.layers < Layers.kFirstTunnel || plan.layers == Layers.kFirstDitch || plan.layers == Layers.kSecondDitch);

        /// <summary>ground: the land as it is. width: by road type. others: the roads that stay, with their widths. closed: a place where the land must stay, for a house or something else that stands or lies there. water: its surface, or null.</summary>
        public static Banks Of(Drawn plan, Func<V, double> ground, Func<string, double> width, IEnumerable<KeyValuePair<Curved, double>> others, Func<V, bool> closed, Func<V, double?> water, double sides)
        {
            if (!For(plan)) return null; int n = plan.roads.Count; var r = new Banks(n, sides); var up = new double[n][]; var cells = new Dictionary<long, List<Spot>>();
            // The roads one beside the other on all threads, as this has to be done before the preview is drawn. The first height is asked for here, so that the map of the land is there for all of them.
            var half = plan.roads.Select(x => width(x.prefab) / 2).ToArray(); if (n > 0) { V one = plan.roads[0].curve[0].Flat; ground(one); water(one); closed?.Invoke(one); }
            Parallel.For(0, n, i => { var x = plan.roads[i]; r.m_On[i] = Along(new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]), half[i], i, ground); var u = new double[r.m_On[i].Length]; for (int k = 0; k < u.Length; k++) u[k] = r.m_On[i][k].up; up[i] = u; });
            V low0 = new V(1e9, 1e9), high0 = new V(-1e9, -1e9); foreach (var l in r.m_On) foreach (var s in l) { low0 = new V(Math.Min(low0.x, s.at.x), Math.Min(low0.z, s.at.z)); high0 = new V(Math.Max(high0.x, s.at.x), Math.Max(high0.z, s.at.z)); }
            const double kAway = kFar + 40; bool near(V v) => v.x > low0.x - kAway && v.x < high0.x + kAway && v.z > low0.z - kAway && v.z < high0.z + kAway;
            foreach (var l in r.m_On) { foreach (var s in l) { Put(cells, s); r.Cover(s); } }
            var stay = (others ?? new KeyValuePair<Curved, double>[0]).Select(o => Along(o.Key, o.Value / 2, -1, ground)).Select(l => l.Where(s => s.up > -Layers.kTunnel && near(s.at)).ToArray()).ToList(); foreach (var s in stay.SelectMany(l => l)) { Put(cells, s); r.Cover(s); }

            // On the ground by the game's own measure. Those that are not may be brought there, one by one.
            var low = up.Select(u => u.All(h => Math.Abs(h) < kWalls)).ToArray(); var far = new double[n][]; var steep = new Sides[n][]; var gentle = new bool[n]; double deep = plan.layers == Layers.kFirstDitch || plan.layers == Layers.kSecondDitch ? kDitch : kDeep; var ends = new List<int>[n == 0 ? 0 : plan.roads.Max(x => Math.Max(x.from, x.to)) + 1];
            for (int i = 0; i < n; i++) foreach (int k in new[] { plan.roads[i].from, plan.roads[i].to }) (ends[k] = ends[k] ?? new List<int>()).Add(i);
            Parallel.For(0, n, i =>
            {
                if (up[i].Any(h => h > kHigh || h < -deep)) { r.Why[i] = "too high or deep"; return; } if (!low[i] && r.m_On[i].Any(s => Crosses(cells, s, plan))) { r.Why[i] = "another road"; return; }
                gentle[i] = r.Room(r.m_On[i], ground, closed, water, out far[i], out steep[i]); r.m_Set[i] = !low[i] && gentle[i]; if (!gentle[i]) r.Why[i] = "no room";
            });
            // Where three or more meet they are one surface, and the game takes that only when all of it is of one kind.
            for (bool more = true; more;)
            {
                more = false; foreach (var e in ends) if (e != null && e.Count > 2 && e.Any(i => !low[i] && !r.m_Set[i])) foreach (int i in e) if (r.m_Set[i]) { r.m_Set[i] = false; r.Why[i] = "meets a bridge"; gentle[i] = false; more = true; }
            }
            foreach (var s in r.m_On.SelectMany(l => l)) if (s.up < -2 && (s.up > -Layers.kTunnel || r.m_Set[s.road])) Put(r.m_Cuts, s);
            for (int i = 0; i < n; i++) { r.m_Low[i] = low[i] && !r.m_Set[i]; r.m_Else[i] = !low[i] && !r.m_Set[i]; } r.Even(plan, steep, gentle); for (int i = 0; i < n; i++) if (low[i] || r.m_Set[i]) { if (gentle[i]) r.m_Steep[i] = steep[i]; r.Lay(r.m_On[i], gentle[i] ? far[i] : null, gentle[i] ? steep[i] : null); }
            foreach (var l in stay) for (int k = 0; k + 1 < l.Length; k++) if (Math.Abs(l[k].up) < kWalls && Math.Abs(l[k + 1].up) < kWalls && (l[k + 1].at - l[k].at).Length < 2.5 * kStep) r.Lay(new[] { l[k], l[k + 1] }, null, null);
            return r;
        }

        private static Spot[] Along(Curved c, double half, int road, Func<V, double> ground)
        {
            // The length of its corner points is enough here: at most a little more than its own.
            double length = ((c.b.Flat - c.a.Flat).Length + (c.c.Flat - c.b.Flat).Length + (c.d.Flat - c.c.Flat).Length + (c.d.Flat - c.a.Flat).Length) / 2; int n = Math.Max(2, (int)Math.Ceiling(length / kStep)); var r = new Spot[n + 1];
            for (int i = 0; i <= n; i++) { double t = i / (double)n; var p = c.At(t); V way = c.Along(t); double l = way.Length; r[i] = new Spot { at = p.Flat, y = p.y, up = p.y - ground(p.Flat), half = half, way = l < 1e-6 ? new V(1, 0) : way * (1 / l), road = road }; }
            return r;
        }

        private static long Cell(int x, int z) => ((long)x << 32) ^ (uint)z;
        private static int Floor(double v) => (int)Math.Floor(v / kCell);
        private static void Put(Dictionary<long, List<Spot>> cells, Spot s) { long c = Cell(Floor(s.at.x), Floor(s.at.z)); if (!cells.TryGetValue(c, out var l)) cells[c] = l = new List<Spot>(); l.Add(s); }

        /// <summary>Whether another road lies above or below here, or so near beside it at another height that no bank has room between them. Two roads on the ground may not overlap, whatever their heights. Not one that begins or ends where this one does: they are one surface there.</summary>
        private static bool Crosses(Dictionary<long, List<Spot>> cells, Spot s, Drawn plan)
        {
            var own = plan.roads[s.road]; double reach = s.half + 40;
            for (int x = Floor(s.at.x - reach), e = Floor(s.at.x + reach); x <= e; x++) for (int z = Floor(s.at.z - reach), f = Floor(s.at.z + reach); z <= f; z++) if (cells.TryGetValue(Cell(x, z), out var l)) foreach (var o in l)
            {
                // Most are too far away to matter, whatever their heights.
                double by = Math.Abs(o.y - s.y), dx = o.at.x - s.at.x, dz = o.at.z - s.at.z, far = s.half + o.half + kStep / 2 + kFlat + 1 + by / kOwn; if (dx * dx + dz * dz > far * far) continue;
                // Under a bridge there is room, and what passes over a cut becomes one.
                if (o.road == s.road || by < kApart || o.y > s.y && (o.up >= kBridge || o.road >= 0 && s.up < -2 && by >= kWalls)) continue; if (o.road >= 0) { var other = plan.roads[o.road]; if (other.from == own.from || other.from == own.to || other.to == own.from || other.to == own.to) continue; }
                // The spots of the other one are up to so far apart, so half of that counts as its own.
                double apart = Layers.Away(o.at - s.at, s.way, s.half) - o.half - kStep / 2; if (apart < kNear) return true; if (o.y < s.y && by - kOwn * Math.Max(0, apart - kFlat) > 1) return true;
            }
            return false;
        }

        /// <summary>The sides get steeper little by little along a road, and from one road to the next, so that no notch is left beside a house.</summary>
        private void Even(Drawn plan, Sides[][] steep, bool[] gentle)
        {
            var nodes = new Dictionary<int, double>(); bool any = false; for (int i = 0; i < steep.Length; i++) if (gentle[i] && steep[i].Any(s => s.Most > m_Rise)) any = true; if (!any) return;
            for (int i = 0; i < steep.Length; i++) if (gentle[i]) { var was = (Sides[])steep[i].Clone(); for (int k = 0; k < was.Length; k++) for (int o = Math.Max(0, k - kAround); o <= Math.Min(was.Length - 1, k + kAround); o++) steep[i][k] = Sides.Max(steep[i][k], was[o], 0); }
            // Twice, so that it goes on past a short piece as well.
            for (int turn = 0; turn < 3; turn++) for (int i = 0; i < steep.Length; i++) if (gentle[i])
            {
                var s = steep[i]; var l = m_On[i]; int last = s.Length - 1, a = plan.roads[i].from, b = plan.roads[i].to; if (nodes.TryGetValue(a, out double x)) s[0] = Sides.Max(s[0], new Sides { left = x, right = x }, 0); if (nodes.TryGetValue(b, out x)) s[last] = Sides.Max(s[last], new Sides { left = x, right = x }, 0);
                for (int k = 1; k <= last; k++) s[k] = Sides.Max(s[k], s[k - 1], kChange * (l[k].at - l[k - 1].at).Length); for (int k = last - 1; k >= 0; k--) s[k] = Sides.Max(s[k], s[k + 1], kChange * (l[k].at - l[k + 1].at).Length);
                nodes[a] = Math.Max(s[0].Most, nodes.TryGetValue(a, out x) ? x : 0); nodes[b] = Math.Max(s[last].Most, nodes.TryGetValue(b, out x) ? x : 0);
            }
        }

        /// <summary>Whether the sides reach the land again on both sides of the whole piece, before anything that has to stay. Each is as gentle as it can be there. far: how far from the middle at each place. steep: how much each side rises per metre.</summary>
        private bool Room(Spot[] road, Func<V, double> ground, Func<V, bool> closed, Func<V, double?> water, out double[] far, out Sides[] steep)
        {
            far = new double[road.Length]; steep = new Sides[road.Length]; double least = m_Rise, last = Math.Max(least, Math.Tan(kSteep * Math.PI / 180)); int tries = last > least + 0.01 ? kTries : 0; double rise(int k) => tries == 0 ? least : least + (last - least) * k / tries;
            for (int i = 0; i < road.Length; i++)
            {
                var s = road[i]; if (s.y > ground(s.at) + kLoose && water(s.at) != null) return false; double most = s.half + kFlat; var here = new Sides();
                for (int side = -1; side <= 1; side += 2)
                {
                    var aside = new V(s.way.z, -s.way.x) * side; double d = 0; int k = 0; for (; k <= tries; k++) if (Reach(s, aside, rise(k), ground, closed, water, out d)) break; if (k > tries) return false;
                    most = Math.Max(most, d); if (side < 0) here.left = rise(k); else here.right = rise(k);
                }
                // Where the bank ends its side goes round the end, so nothing that has to stay may lie there either.
                if (i == 0 || i == road.Length - 1) { int k = 0; for (; k <= tries; k++) if (Round(s, i == 0 ? -1 : 1, most, rise(k), ground, closed, water)) break; if (k > tries) return false; here = Sides.Max(here, new Sides { left = rise(k), right = rise(k) }, 0); }
                far[i] = most; steep[i] = here;
            }
            return true;
        }

        /// <summary>Whether the land beside a road is shaped.</summary>
        public bool Shapes(int road) => m_Steep[road] != null;

        /// <summary>The lines where the sides end, as short lines on the land. ground: the land as it is. There is none where a side ends at another road, or where the road lies about as high as the land.</summary>
        public List<P[]> Edges(Func<V, double> ground)
        {
            var r = new List<P[]>(); for (int i = 0; i < m_On.Length; i++) if (m_Steep[i] != null) foreach (int side in new[] { -1, 1 })
            {
                P? was = null; for (int k = 0; k < m_On[i].Length; k++)
                {
                    var s = m_On[i][k]; P? now = null; V aside = new V(s.way.z, -s.way.x) * side; double rise = side < 0 ? m_Steep[i][k].left : m_Steep[i][k].right, foot = s.half + kFlat, lo = foot; double over(double d) { double land = ground(s.at + aside * d), change = land - s.y; return Math.Abs(change) - rise * (d - foot); }
                    if (Above(s.at, s.y, s.way, s.half) <= 1 && over(foot) > 1)
                    {
                        double hi = foot; while (hi < s.half + kFar && over(hi) > 0) { lo = hi; hi += 3; }
                        for (int n = 0; n < 4; n++) { double mid = (lo + hi) / 2; if (over(mid) > 0) lo = mid; else hi = mid; }
                        V v = s.at + aside * hi; bool free = true; for (double d = foot; free && d < hi + 3; d += 3) free = On(s.at + aside * Math.Min(d, hi), s) == 0; if (free) now = new P(v, ground(v));
                    }
                    if (was != null && now != null) r.Add(new[] { was.Value, now.Value }); was = now;
                }
            }
            return r;
        }

        private bool Reach(Spot s, V aside, double rise, Func<V, double> ground, Func<V, bool> closed, Func<V, double?> water, out double d)
        {
                    for (d = s.half; ; d += 3)
                    {
                        V v = s.at + aside * d; double land = ground(v), slope = rise * Math.Max(0, d - s.half - kFlat), change = land > s.y + slope + kLoose ? -1 : land < s.y - slope - kLoose ? 1 : 0; if (change == 0 && d >= s.half + kFlat) return true;
                        if (d > s.half + kFar) return false; if (change == 0) continue; if (closed != null && closed(v)) return false; double? wet = water(v); if (wet != null && (change > 0 || s.y + slope < wet)) return false;
                        // The land beyond another road is shaped for that one.
                        if (d > s.half + kNear) { int on = On(v, s); if (on == 1) return true; if (on == -1) return false; }
                    }
        }

        private bool Round(Spot s, int end, double most, double rise, Func<V, double> ground, Func<V, bool> closed, Func<V, double?> water)
        {
                for (int k = 1; k < 8; k++)
                {
                    double turn = Math.PI * k / 8, c = Math.Cos(turn), e = Math.Sin(turn) * end; var aim = new V(s.way.z * c + s.way.x * e, -s.way.x * c + s.way.z * e);
                    for (double d = s.half + kFlat; d <= most + 4; d += 3)
                    {
                        V v = s.at + aim * d; double land = ground(v), slope = rise * (d - s.half - kFlat); if (land <= s.y + slope + kLoose && land >= s.y - slope - kLoose) break;
                        /* the next piece goes on there, but behind it the side can still reach a house */ if (d > s.half + kNear) { int on = On(v, s); if (on == 1) continue; if (on == -1) break; } if (closed != null && closed(v)) return false; double? wet = water(v); if (wet != null && (land < s.y || s.y + slope < wet)) return false;
                    }
                }
            return true;
        }

        /// <summary>1 where another road of the plan lies, -1 where one lies that stays, otherwise 0.</summary>
        private int On(V v, Spot from)
        {
            if (!m_Under.TryGetValue(Fine(v.x, v.z), out var l)) return 0; int r = 0; foreach (var o in l) if (o.road != from.road) { double x = o.at.x - v.x, z = o.at.z - v.z, far = Math.Max(o.half, kStep / 2); if (x * x + z * z < far * far) { if (o.road < 0) return -1; r = 1; } } return r;
        }
        /// <summary>By small squares the roads that lie there, as each side is followed step by step and asks at each.</summary>
        private readonly Dictionary<long, List<Spot>> m_Under = new Dictionary<long, List<Spot>>();
        private const double kFine = 12;
        private static long Fine(double x, double z) => Cell((int)Math.Floor(x / kFine), (int)Math.Floor(z / kFine));
        private void Cover(Spot s)
        {
            double far = Math.Max(s.half, kStep / 2); int x1 = (int)Math.Floor((s.at.x + far) / kFine), z1 = (int)Math.Floor((s.at.z + far) / kFine); for (int x = (int)Math.Floor((s.at.x - far) / kFine); x <= x1; x++) for (int z = (int)Math.Floor((s.at.z - far) / kFine); z <= z1; z++) { long c = Cell(x, z); if (!m_Under.TryGetValue(c, out var l)) m_Under[c] = l = new List<Spot>(); l.Add(s); }
        }

        private void Lay(Spot[] l, double[] far, Sides[] steep)
        {
            for (int i = 0; i + 1 < l.Length; i++)
            {
                if (Above(l[i].at, l[i].y, l[i].way, l[i].half) > 1 || Above(l[i + 1].at, l[i + 1].y, l[i + 1].way, l[i + 1].half) > 1) continue; double f = far == null ? 0 : Math.Max(far[i], far[i + 1]) + 4; m_Strips.Add(new Strip { from = l[i].at, to = l[i + 1].at, fromY = l[i].y, toY = l[i + 1].y, half = l[i].half, far = f, begins = steep == null ? default : steep[i], ends = steep == null ? default : steep[i + 1] }); if (f == 0) continue;
                from = new V(Math.Min(from.x, Math.Min(l[i].at.x, l[i + 1].at.x) - f), Math.Min(from.z, Math.Min(l[i].at.z, l[i + 1].at.z) - f)); to = new V(Math.Max(to.x, Math.Max(l[i].at.x, l[i + 1].at.x) + f), Math.Max(to.z, Math.Max(l[i].at.z, l[i + 1].at.z) + f));
            }
        }

        /// <summary>How high a road stands here over the cut of a lower one, with sides as steep as the game's own, or a very low number.</summary>
        private double Above(V at, double y, V way, double half)
        {
            double r = -1e9; if (m_Cuts.Count == 0) return r; double reach = half + 30; for (int x = Floor(at.x - reach), e = Floor(at.x + reach); x <= e; x++) for (int z = Floor(at.z - reach), f = Floor(at.z + reach); z <= f; z++)
                if (m_Cuts.TryGetValue(Cell(x, z), out var l)) foreach (var s in l) if (s.y <= y - kWalls) r = Math.Max(r, Math.Min(y - s.y - kOwn * Math.Max(0, Layers.Away(s.at - at, way, half) - s.half - kFlat), y - s.y)); return r;
        }

        // ---- what the game is told ----

        /// <summary>Whether a place of a road that is laid lies on one of these roads of the plan. The game measures from the land as it is, with the old roads still in it, so those that lie there by themselves are told so too.</summary>
        private bool Has(P at, bool[] which)
        {
            for (int i = 0; i < m_On.Length; i++) if (which[i]) for (int k = 0; k + 1 < m_On[i].Length; k++)
            {
                Spot a = m_On[i][k], b = m_On[i][k + 1]; V v = b.at - a.at; double l = v.Length; if (l < 1e-6) continue; double t = Math.Max(0, Math.Min(1, (at.Flat - a.at).Dot(v) / (l * l))); if ((a.at + v * t - at.Flat).Length < 1 && Math.Abs(a.y + (b.y - a.y) * t - at.y) < 1) return true;
            }
            return false;
        }

        /// <summary>The height above the ground that the game has to take the end of a road for. A piece is a bridge as soon as one of its ends is one (NetCompositionHelpers.GetElevationFlags), so where a bank meets a bridge their node lies on the ground.</summary>
        public double Node(P at, double own, V way = default, double half = 0) => Has(at, m_Set) ? 0 : Above(at.Flat, at.y, way, half) >= kPillar ? Math.Max(own, kBridge) : Has(at, m_Low) ? 0 : own;

        /// <summary>The same for a whole piece, by places along it. from, to: what its ends had by themselves. A bridge stays one where its end has been put on the ground, and what passes over a cut becomes one.</summary>
        public double Middle(IList<P> along, double own, double from, double to, double half = 0)
        {
            var middle = along[along.Count / 2]; bool low = Has(middle, m_Low), set = Has(middle, m_Set), other = Has(middle, m_Else); if (set && !low && !other) return 0; double most = Math.Max(own, Math.Max(from, to)); if (!low && most >= kBridge) return most;
            // Before anything lies on the ground: a road on the land as it is hangs in the air where the cut of another one is dug under it, and the game refuses two roads on the ground that cross (OverlapExisting).
            for (int i = 0; i < along.Count; i++) if (Above(along[i].Flat, along[i].y, along[Math.Min(along.Count - 1, i + 1)].Flat - along[Math.Max(0, i - 1)].Flat, half) >= kWalls) return Math.Max(most, kBridge); return (low || set) && !other ? 0 : most >= kBridge ? most : own;
        }

        // ---- the land ----

        [ThreadStatic] private static float[] s_Up, s_Down, s_Top, s_Floor;
        private static float[] Fresh(ref float[] a, int n, float v) { if (a == null || a.Length < n) a = new float[n]; for (int i = 0; i < n; i++) a[i] = v; return a; }

        /// <summary>
        /// Shapes a piece of the land's map, for the preview and for the city alike. heights: row by row, 0 to 65535. first: where its first place lies. step: from place to place. high, low: a height is so many metres at 65535, and at 0.
        /// set: gets each place that changes, with its new height in the numbers of the map, before that is written.
        /// </summary>
        public void Shape(ushort[] heights, int wide, int deep, V first, V step, double high, double low, Action<int, int, ushort> set)
        {
            int n = wide * deep; double per = (high - low) / 65535; const float kNone = 1e9f;
            // As high as the banks want it, as low as the cuts want it, and what the roads on the ground let it be at most and at least.
            float[] up = Fresh(ref s_Up, n, -kNone), down = Fresh(ref s_Down, n, kNone), top = Fresh(ref s_Top, n, kNone), floor = Fresh(ref s_Floor, n, -kNone);
            foreach (var s in m_Strips)
            {
                double wx = s.to.x - s.from.x, wz = s.to.z - s.from.z, length = Math.Sqrt(wx * wx + wz * wz); if (length < 1e-3) continue; wx /= length; wz /= length; double keep = s.half + kFlat + (kHigh + kDeep) / kOwn, far = Math.Max(keep, s.far), /* round its ends the strip goes on as steep as it is, or a wide road would lie as high as it does further on */ past = (s.half + kFlat) / length, ox = first.x - s.from.x, oz = first.z - s.from.z;
                int i0 = Math.Max(0, (int)Math.Ceiling((Math.Min(0, wx * length) - far - ox) / step.x)), i1 = Math.Min(wide - 1, (int)Math.Floor((Math.Max(0, wx * length) + far - ox) / step.x)), j0 = Math.Max(0, (int)Math.Ceiling((Math.Min(0, wz * length) - far - oz) / step.z)), j1 = Math.Min(deep - 1, (int)Math.Floor((Math.Max(0, wz * length) + far - oz) / step.z));
                for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++)
                {
                    double dx = ox + i * step.x, dz = oz + j * step.z, t = (dx * wx + dz * wz) / length, on = Math.Max(-past, Math.Min(1 + past, t)); if (t < 0) t = 0; else if (t > 1) t = 1; double ax = dx - wx * length * t, az = dz - wz * length * t, d = Math.Sqrt(ax * ax + az * az); if (d > far) continue;
                    double y = s.fromY + (s.toY - s.fromY) * on, away = Math.Max(0, d - s.half - kFlat); int k = i + j * wide;
                    // What a road keeps to itself ends where the road does: past it another piece goes on, or a bridge over a cut, which has to be dug there.
                    if (d <= keep) { double beyond = Math.Abs(dx * wx + dz * wz - length * t), beside = Math.Max(0, Math.Abs(dx * wz - dz * wx) - s.half - kFlat), own = kOwn * Math.Sqrt(beyond * beyond + beside * beside); float a = (float)(y + own), b = (float)(y - own); if (a < top[k]) top[k] = a; if (b > floor[k]) floor[k] = b; }
                    if (d <= s.far)
                    {
                        // Round an end it goes over from one side to the other.
                        double left = s.begins.left + (s.ends.left - s.begins.left) * t, right = s.begins.right + (s.ends.right - s.begins.right) * t, rise = left == right || d < 1e-6 ? Math.Max(left, right) : left + (right - left) * (0.5 + 0.5 * (dx * wz - dz * wx) / d); float a = (float)(y + rise * away), b = (float)(y - rise * away); if (a < down[k]) down[k] = a; if (b > up[k]) up[k] = b; }
                }
            }
            for (int j = 0, k = 0; j < deep; j++) for (int i = 0; i < wide; i++, k++)
            {
                if (up[k] <= -kNone && down[k] >= kNone) continue; double now = heights[k] * per + low, then = Math.Max(Math.Min(now, down[k]), Math.Min(up[k], top[k])); if (floor[k] > then) then = Math.Max(then, Math.Min(now, floor[k])); if (Math.Abs(then - now) < 0.02) continue;
                ushort h = (ushort)Math.Round(Math.Max(0, Math.Min(65535, (then - low) / per))); if (h == heights[k]) continue; set?.Invoke(i, j, h); heights[k] = h;
            }
        }
    }
}
