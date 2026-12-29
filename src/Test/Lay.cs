using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// Roads that a test puts into its city before it points at them: highways, straight or bent, and roads that cross them. They are written as a plan is,
    /// so the game builds them in the same way. Knows nothing of the game.
    /// </summary>
    internal sealed class Lay
    {
        public const string kHighway = "Highway Oneway - 3 lanes", kTwoway = "Highway Twoway - 2 lanes";
        /// <summary>About how long one piece is, how much a road over another rises, and from where to where beside the crossing it does.</summary>
        private const double kPiece = 150, kNear = 160, kFar = 560;
        public const double kOver = 11;

        private readonly Func<V, double> m_Ground;
        private readonly bool m_Left;
        public readonly Drawn roads = new Drawn();

        public Lay(Func<V, double> ground, bool left) { m_Ground = ground; m_Left = left; }

        /// <summary>
        /// Both directions of a highway, or one road with both when gap is 0. at: a place on it. compass: where it leads there. radius: 0 for straight, above 0 it
        /// bends to the right. from, to: its ends, metres along it from that place. over: metres above the ground at that place.
        /// </summary>
        public Lay Way(string prefab, V at, double compass, double from, double to, double gap = 24, double radius = 0, double over = 0)
        {
            Func<double, double, V> on = (s, side) =>
            {
                double h = (90 - compass) * Math.PI / 180, turned = radius == 0 ? 0 : s / radius; var v = radius == 0 ? V.Along(h) * s : V.Right(h) * (radius * (1 - Math.Cos(turned))) + V.Along(h) * (radius * Math.Sin(turned));
                return at + v + V.Right(h - turned) * side;
            };
            Func<double, V> along = s => V.Along((90 - compass) * Math.PI / 180 - (radius == 0 ? 0 : s / radius));
            // Land under the middle of both directions counts for both, or one would lie higher than the other.
            Func<double, double> high = s => { double t = Math.Max(0, Math.Min(1, (kFar - Math.Abs(s)) / (kFar - kNear))); return m_Ground(on(s, 0)) + over * t * t * (3 - 2 * t); };
            foreach (int way in gap == 0 ? new[] { 1 } : new[] { 1, -1 })
            {
                double side = gap / 2 * (m_Left ? -1 : 1) * way; int n = Math.Max(1, (int)Math.Round((to - from) / kPiece)), before = roads.nodes.Count; double step = (to - from) / n; string track = $"laid {roads.roads.Count}";
                Func<int, double> place = i => way > 0 ? from + step * i : to - step * i;
                var ids = new int[n + 1]; // roads that begin or end at the same place share the node there
                for (int i = 0; i <= n; i++) { var p = new P(on(place(i), side), high(place(i))); int same = roads.nodes.FindIndex(x => (x.at.Flat - p.Flat).Length < 0.1); if (same < 0 || same >= before) { same = roads.nodes.Count; roads.nodes.Add(new Drawn.Joint { at = p }); } ids[i] = same; }
                for (int i = 0; i < n; i++)
                {
                    P a = roads.nodes[ids[i]].at, d = roads.nodes[ids[i + 1]].at; V u = along(place(i)) * way, w = along(place(i + 1)) * way; double third = (d.Flat - a.Flat).Length / 3;
                    if (radius != 0) { double half = Math.Abs(step / radius) / 2; third = (d.Flat - a.Flat).Length / (3 * Math.Pow(Math.Cos(half / 2), 2)); } // the usual length for an arc
                    roads.roads.Add(new Drawn.Road { prefab = prefab, track = track, from = ids[i], to = ids[i + 1], curve = new[] { a, new P(a.Flat + u * third, a.y + (d.y - a.y) / 3), new P(d.Flat - w * third, d.y - (d.y - a.y) / 3), d } });
                }
            }
            return this;
        }
    }
}
