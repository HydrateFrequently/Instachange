using System;
using System.Collections.Generic;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// The slopes beside the roads as something that can be taken on the map: point at one and the line where it ends is lit, pull that line away from the road and all of them get gentler
    /// (R, 30 December 2026: "It must be distinguised and easy to understand. Intuitive like pulling on the map is"). A line, because white points belong to the roads. Knows nothing of the game.
    /// </summary>
    internal sealed class Slope
    {
        /// <summary>The land stays level so far beside a road (as Banks and Ditch have it). So far outside of its line a slope is still taken, and nothing is looked for farther from a road.</summary>
        private const double kFlat = 2, kBeside = 5, kFar = 80, kStep = 6;
        private struct Spot { public V at; public double y, half; }
        private readonly List<Spot> m_Spots = new List<Spot>(), m_Else = new List<Spot>();
        /// <summary>The lines where the slopes end, in short straight parts that lie on the land.</summary>
        public readonly List<P[]> edges;

        /// <summary>roads: those that have the slopes. others: the rest of them. Each with half its width.</summary>
        public Slope(List<P[]> edges, IEnumerable<KeyValuePair<Curved, double>> roads, IEnumerable<KeyValuePair<Curved, double>> others) { this.edges = edges; Along(roads, m_Spots); Along(others, m_Else); }

        private static void Along(IEnumerable<KeyValuePair<Curved, double>> roads, List<Spot> to)
        {
            foreach (var r in roads) { int n = Math.Max(1, (int)Math.Ceiling(r.Key.Length / kStep)); for (int i = 0; i <= n; i++) { var p = r.Key.At(i / (double)n); to.Add(new Spot { at = p.Flat, y = p.y, half = r.Value }); } }
        }

        /// <summary>Where a slope is held: its foot beside the road, how high the road is there, which way is out, and how far out its line lies.</summary>
        public struct Grip { public V foot, way; public double y, wide; }

        /// <summary>The slope at a place, or null: on a road, on level land, or where no slope ends beyond it.</summary>
        public Grip? At(V v)
        {
            if (edges.Count == 0) return null; int near = -1; double least = kFar; for (int i = 0; i < m_Spots.Count; i++) { V d = m_Spots[i].at - v; if (Math.Abs(d.x) > kFar + 30 || Math.Abs(d.z) > kFar + 30) continue; double away = d.Length - m_Spots[i].half; if (away < least) { least = away; near = i; } }
            if (near < 0 || least < 0) return null; foreach (var o in m_Else) if ((o.at - v).Length < o.half) return null; var s = m_Spots[near]; V way = v - s.at; double far = way.Length; if (far < 1e-3) return null; way = way * (1 / far); double found = 1e9;
            // The next line that is crossed on the way out from the road, a little before the place at the soonest.
            foreach (var e in edges)
            {
                V a = e[0].Flat - s.at, b = e[1].Flat - e[0].Flat; double cross = way.x * b.z - way.z * b.x; if (Math.Abs(cross) < 1e-9) continue; double t = (a.x * b.z - a.z * b.x) / cross, k = (a.x * way.z - a.z * way.x) / cross;
                if (k >= -0.05 && k <= 1.05 && t >= far - kBeside && t < found) found = t;
            }
            double wide = found - s.half - kFlat; if (found > kFar + s.half || wide < 1) return null; return new Grip { foot = s.at + way * (s.half + kFlat), way = way, y = s.y, wide = wide };
        }

        /// <summary>How steep all slopes have to be, in whole degrees, for this one to end so far out. ground: the land as it is.</summary>
        public static double Sides(Grip g, double wide, Func<V, double> ground)
        {
            wide = Math.Max(0.5, wide); double r = Math.Atan2(Math.Abs(ground(g.foot + g.way * wide) - g.y), wide) * 180 / Math.PI; return Math.Round(Math.Max(Ditch.kLeast, Math.Min(Ditch.kMost, r)));
        }
    }
}
