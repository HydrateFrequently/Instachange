using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// The open ditch of a plan whose lower road lies in one (Layers.kFirstDitch and kSecondDitch): which height above the ground the game has to take
    /// each road for, and how the land beside the ditch is to be shaped. The same for a plan whose upper roads lie on raised land (kFirstRaised and
    /// kSecondRaised), which is a ditch upside down. An interchange that is lowered as a whole lies in a ditch too, with all of its roads. Knows nothing of the game.
    /// </summary>
    internal sealed class Ditch
    {
        /// <summary>How steep the sides are, in degrees. The game shows bare rock from 0.75 on (TerrainMaterialSystem, _SplatRockLimit): about 40 degrees, if that is the slope. By itself it makes them as steep as the last one.</summary>
        public const string kSides = "ditch_sides";
        public const double kLeast = 10, kUsual = 18, kMost = 55;

        /// <summary>The land stays level so far beside a road. The game's own sides rise by so much per metre.</summary>
        private const double kFlat = 2, kOwn = 1.4;
        /// <summary>From here on a road is a bridge for the game, and from here on it stands on a pillar (as Pieces.kHigh).</summary>
        private const double kBridge = 8, kHigh = 3;
        /// <summary>So much higher a road passes over another one at least. Two that are nearer in height belong together.</summary>
        private const double kApart = 4;
        private const double kCell = 40, kStep = 3;

        /// <summary>One place of a road in the ditch: where, how high, and half its width.</summary>
        private struct Spot { public V at, way; public double y, half; public bool bank; }
        private readonly Dictionary<long, List<Spot>> m_Cells = new Dictionary<long, List<Spot>>();
        /// <summary>How far the land is dug away or raised at most, and how far apart in height the roads on raised land lie.</summary>
        private double m_Deep, m_Apart;
        /// <summary>The roads lie on raised land, and in no ditch.</summary>
        public readonly bool raised;
        /// <summary>The whole interchange is lowered. Then a border over a road below counts too, not only the middle.</summary>
        private bool m_Lowered;
        private Ditch(bool raised) { this.raised = raised; from = new V(1e9, 1e9); to = new V(-1e9, -1e9); }
        /// <summary>The roads of the plan that lie in it, or on the raised land.</summary>
        public readonly List<Drawn.Road> roads = new List<Drawn.Road>();
        /// <summary>The corners of the land that can change.</summary>
        public V from, to;

        /// <summary>
        /// The ditch of a plan or its raised land, or null. ground: the land as it is. width: from border to border, by road type.
        /// others: the roads that are there already and stay, with their widths. Raised land must not bury them, and passes over them on bridges.
        /// </summary>
        public static Ditch Of(Drawn plan, Func<V, double> ground, Func<string, double> width, IEnumerable<KeyValuePair<Curved, double>> others = null)
        {
            if (plan == null) return null; if (plan.layers == Layers.kFirstRaised || plan.layers == Layers.kSecondRaised) return Heap(plan, ground, width, others); bool lowered = plan.elevation < 0; if (!lowered && plan.layers != Layers.kFirstDitch && plan.layers != Layers.kSecondDitch) return null;
            // Raised as a whole, the lower road of a ditch can come up above the ground. It still counts for the roads that pass over it, though nothing is dug for it.
            double spare = Math.Max(0, plan.elevation); var r = new Ditch(false) { m_Lowered = lowered };
            foreach (var x in plan.roads)
            {
                var c = new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]); int n = Math.Max(2, (int)Math.Ceiling(((x.curve[1].Flat - x.curve[0].Flat).Length + (x.curve[2].Flat - x.curve[1].Flat).Length + (x.curve[3].Flat - x.curve[2].Flat).Length) / kStep)); double half = width(x.prefab) / 2; bool any = false;
                for (int i = 0; i <= n; i++)
                {
                    var p = c.At(i / (double)n); double deep = ground(p.Flat) - p.y; if (deep + spare < 0.5) continue; if (deep + spare > (lowered ? 0.5 : 2)) any = true; r.m_Deep = Math.Max(r.m_Deep, deep);
                    r.Add(new Spot { at = p.Flat, y = p.y, half = half });
                    r.from = new V(Math.Min(r.from.x, p.x), Math.Min(r.from.z, p.z)); r.to = new V(Math.Max(r.to.x, p.x), Math.Max(r.to.z, p.z));
                }
                if (any) r.roads.Add(x);
            }
            return r.roads.Count == 0 ? null : r;
        }

        private void Add(Spot s) { long cell = Cell(Floor(s.at.x), Floor(s.at.z)); if (!m_Cells.TryGetValue(cell, out var l)) m_Cells[cell] = l = new List<Spot>(); l.Add(s); }

        private static Ditch Heap(Drawn plan, Func<V, double> ground, Func<string, double> width, IEnumerable<KeyValuePair<Curved, double>> others)
        {
            var r = new Ditch(true); var all = plan.roads.Select(x => new KeyValuePair<Curved, double>(new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]), width(x.prefab))).ToList(); int own = all.Count; if (others != null) all.AddRange(others);
            var spots = new List<Spot>(); var of = new List<int>(); double low = 1e9, high = -1e9;
            for (int k = 0; k < all.Count; k++)
            {
                var c = all[k].Key; int n = Math.Max(2, (int)Math.Ceiling(c.Length / kStep));
                for (int i = 0; i <= n; i++)
                {
                    // Over a tunnel the land may be raised.
                    var p = c.At(i / (double)n); if (k >= own && p.y < ground(p.Flat) - Layers.kTunnel) continue; var s = new Spot { at = p.Flat, way = c.Along(i / (double)n), y = p.y, half = all[k].Value / 2 };
                    low = Math.Min(low, p.y); high = Math.Max(high, p.y); spots.Add(s); of.Add(k); r.Add(s);
                }
            }
            r.m_Apart = Math.Max(0, high - low); var banks = spots.Select((s, i) => of[i] < own && s.y - ground(s.at) >= 0.5 && !r.Over(s.at, s.y, s.way, s.half, kHigh)).ToArray(); var on = new HashSet<int>(); r.m_Cells.Clear();
            for (int i = 0; i < spots.Count; i++)
            {
                var s = spots[i]; s.bank = banks[i]; r.Add(s); if (!s.bank) continue; double up = s.y - ground(s.at); if (up > 2) on.Add(of[i]); r.m_Deep = Math.Max(r.m_Deep, up);
                r.from = new V(Math.Min(r.from.x, s.at.x), Math.Min(r.from.z, s.at.z)); r.to = new V(Math.Max(r.to.x, s.at.x), Math.Max(r.to.z, s.at.z));
            }
            foreach (int k in on.OrderBy(k => k)) r.roads.Add(plan.roads[k]); return r.roads.Count == 0 ? null : r;
        }

        /// <summary>On raised land: whether a road is so much above another one that it passes over, or above the banks beside that. It is a bridge there.</summary>
        private bool Over(V at, double y, V way, double half, double least)
        {
            double far = m_Apart / kOwn + 45; for (int x = Floor(at.x - far), e = Floor(at.x + far); x <= e; x++) for (int z = Floor(at.z - far), f = Floor(at.z + far); z <= f; z++)
                if (m_Cells.TryGetValue(Cell(x, z), out var l)) foreach (var s in l) if (s.y <= y - kApart && y - s.y - kOwn * Math.Max(0, Layers.Away(s.at - at, way, half) - s.half - kFlat) >= least) return true;
            return false;
        }

        /// <summary>How high the banks of the raised roads lie at a place, or a very low number where they don't reach.</summary>
        private double Bank(V at, double rise)
        {
            double r = -1e9, far = Reach(rise); for (int x = Floor(at.x - far), e = Floor(at.x + far); x <= e; x++) for (int z = Floor(at.z - far), f = Floor(at.z + far); z <= f; z++)
                if (m_Cells.TryGetValue(Cell(x, z), out var l)) foreach (var s in l) if (s.bank) { double d = (s.at - at).Length; if (d <= far) r = Math.Max(r, s.y - rise * Math.Max(0, d - s.half - kFlat)); }
            if (r < -1e8) return r;
            // No higher than the other roads there let it: their own banks begin beside them.
            far = m_Deep / kOwn + 25; for (int x = Floor(at.x - far), e = Floor(at.x + far); x <= e; x++) for (int z = Floor(at.z - far), f = Floor(at.z + far); z <= f; z++)
                if (m_Cells.TryGetValue(Cell(x, z), out var l)) foreach (var s in l) r = Math.Min(r, s.y + kOwn * Math.Max(0, (s.at - at).Length - s.half - kFlat));
            return r;
        }

        private static int Floor(double v) => (int)Math.Floor(v / kCell);
        private static long Cell(int x, int z) => ((long)x << 32) ^ (uint)z;

        /// <summary>The lowest that the sides of the ditch lie at a place, seen from the roads in it below a height, or a very large number.</summary>
        private double Side(V at, double rise, double below, V way = default, double half = 0)
        {
            double r = 1e9, far = Reach(rise) + half; for (int x = Floor(at.x - far), e = Floor(at.x + far); x <= e; x++) for (int z = Floor(at.z - far), f = Floor(at.z + far); z <= f; z++)
                if (m_Cells.TryGetValue(Cell(x, z), out var l)) foreach (var s in l) if (s.y <= below) r = Math.Min(r, s.y + rise * Math.Max(0, (half > 0 ? Layers.Away(s.at - at, way, half) : (s.at - at).Length) - s.half - kFlat));
            return r;
        }

        /// <summary>How far from the middle of a road its sides can go.</summary>
        private double Reach(double rise) => m_Deep / rise + 25;

        /// <summary>
        /// The height above the ground that the game has to take a place of a road for, when by its own measure it is so much (0 from -4 to 4). In the ditch
        /// that is none, because the road lies on the ground there, and over the ditch it is a bridge. On raised land it is none too, and a bridge over other
        /// roads. way, half: the direction of the road there and half its width.
        /// </summary>
        public double Node(P at, double own, V way = default, double half = 0) => raised ? Over(at.Flat, at.y, way, half, kHigh) ? kBridge : 0 : at.y - Side(at.Flat, kOwn, at.y - kApart, way, m_Lowered ? half : 0) >= kHigh ? Math.Max(own, kBridge) : Math.Max(own, 0);

        /// <summary>The same for the middle of a piece: a bridge as soon as any place of it is.</summary>
        public double Middle(IList<P> along, double own, double half = 0) => raised ? Enumerable.Range(0, along.Count).Any(i => Over(along[i].Flat, along[i].y, along[Math.Min(along.Count - 1, i + 1)].Flat - along[Math.Max(0, i - 1)].Flat, half, kBridge)) ? kBridge : 0 : Enumerable.Range(0, along.Count).Any(i => along[i].y - Side(along[i].Flat, kOwn, along[i].y - kApart, along[Math.Min(along.Count - 1, i + 1)].Flat - along[Math.Max(0, i - 1)].Flat, m_Lowered ? half : 0) >= kBridge) ? Math.Max(own, kBridge) : Math.Max(own, 0);

        /// <summary>The corners of the land that the sides reach, with these degrees.</summary>
        public void Area(double sides, out V from, out V to) { double far = Reach(Rise(sides)); from = this.from - new V(far, far); to = this.to + new V(far, far); }

        /// <summary>How high the land may lie at a place, or a very large number where the ditch does not reach.</summary>
        public double Land(V at, double sides) => Side(at, Rise(sides), 1e9);

        /// <summary>How high the land has to lie at a place where it lies so high now.</summary>
        public double Shaped(V at, double now, double sides) => raised ? Math.Max(now, Bank(at, Rise(sides))) : Math.Min(now, Land(at, sides));

        private static double Rise(double sides) => Math.Tan(Math.Max(kLeast, Math.Min(kMost, sides)) * Math.PI / 180);

        /// <summary>How far from the middle of a road in the ditch its side reaches the land again, on level land.</summary>
        public static double Wide(double deep, double half, double sides) => half + kFlat + Math.Max(0, deep) / Rise(sides);

        /// <summary>The upper edges of the ditch or the feet of the raised land, as short lines on the land. ground: the land as it is.</summary>
        public List<P[]> Edges(double sides, Func<V, double> ground, Func<string, double> width)
        {
            var r = new List<P[]>(); double rise = Rise(sides);
            foreach (var x in roads)
            {
                var c = new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]); int n = Math.Max(1, (int)Math.Ceiling(c.Length / 12)); double half = width(x.prefab) / 2;
                foreach (int side in new[] { -1, 1 })
                {
                    P? was = null;
                    for (int i = 0; i <= n; i++)
                    {
                        double t = i / (double)n; var p = c.At(t); V way = c.At(Math.Min(1, t + 0.01)).Flat - c.At(Math.Max(0, t - 0.01)).Flat; double deep = raised ? p.y - ground(p.Flat) : ground(p.Flat) - p.y; P? now = null;
                        if (deep > 0.5 && way.Length > 1e-6 && !(raised && Over(p.Flat, p.y, way, half, kHigh)))
                        {
                            V v = p.Flat + new V(way.z, -way.x) * (side * Wide(deep, half, sides) / way.Length); double y = ground(v);
                            // None where it would run through the ditch of another road.
                            if (raised ? Bank(v, rise) < y + 1.5 : Side(v, rise, 1e9) > y - 1.5) now = new P(v, y);
                        }
                        if (was != null && now != null) r.Add(new[] { was.Value, now.Value }); was = now;
                    }
                }
            }
            return r;
        }

        /// <summary>Whether there is water where the ditch is dug, which would run in, or where the raised land would dam it up.</summary>
        public bool Wet(double sides, Func<V, double?> water)
        {
            Area(sides, out var a, out var b); for (double x = a.x; x <= b.x; x += 12) for (double z = a.z; z <= b.z; z += 12) { var v = new V(x, z); if (raised) { if (water(v) is double level && Bank(v, Rise(sides)) > level) return true; continue; } double land = Land(v, sides); if (land < 1e8 && water(v) is double w && land < w) return true; }
            return false;
        }
    }
}
