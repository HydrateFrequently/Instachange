using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// A road as it was before an interchange took its place, or what is left of one that was joined with it since. startUp, endUp and up: how high the game had it above the land
    /// at both nodes and between them, on the left and the right of the road (Game.Net.Elevation).
    /// </summary>
    internal sealed class Former
    {
        /// <summary>The road in the city that this is, or was.</summary>
        public Id id;
        public Curved curve;
        /// <summary>Its nodes. The curve can end beside them.</summary>
        public P start, end;
        public V startUp, endUp, up;

        /// <summary>A piece of it. Its new ends are nodes that lie on the curve.</summary>
        public Former Piece(double from, double to)
        {
            var c = Touched.Cut(new[] { curve.a, curve.b, curve.c, curve.d }, from, to);
            return new Former { id = id, curve = new Curved(c[0], c[1], c[2], c[3]), start = from <= 0 ? start : c[0], end = to >= 1 ? end : c[3], startUp = from <= 0 ? startUp : up, endUp = to >= 1 ? endUp : up, up = up };
        }

        /// <summary>How high a node of it lies above the land, for a place that is one of its ends or somewhere between them.</summary>
        public V Up(P at) => Near(at, start) || Near(at, curve.a) ? startUp : Near(at, end) || Near(at, curve.d) ? endUp : up;
        private static bool Near(P p, P q) => (p.Flat - q.Flat).Length < 0.5 && Math.Abs(p.y - q.y) < 3;

        /// <summary>Whether a road from one place to another, with a third one between them, runs along this one.</summary>
        public bool Has(P from, P middle, P to) => new[] { middle, from, to }.All(p => { double off = curve.Distance(p.Flat, out double t); return off < 1 || (p.Flat - start.Flat).Length < 1 || (p.Flat - end.Flat).Length < 1; }) && Math.Abs(curve.At(On(middle)).y - middle.y) < 2;
        private double On(P p) { curve.Distance(p.Flat, out double t); return t; }
    }

    /// <summary>
    /// Finds the roads of an interchange that was built, to take it away again. The game, the player and other mods split roads and join them, and then they are other ones. So
    /// they are found by where they run. Knows nothing of the game.
    /// </summary>
    internal static class Traces
    {
        /// <summary>So far beside a built road, and above or below it, one still counts as that road, in metres.</summary>
        private const double kOff = 1, kHigh = 2.5;
        /// <summary>A road that lies on a built one for less than this only touches it.</summary>
        private const double kLeast = 4;
        private const int kParts = 48;

        /// <summary>
        /// Those of the roads that belong to the interchange. built: where its roads ran. ends: the nodes where it met roads that stayed. kept: of roads that were joined with one
        /// of its roads, what lies outside. As parts of the road, from 0 to 1.
        /// </summary>
        public static List<Segment> Find(IEnumerable<Segment> near, IReadOnlyList<Curved> built, IReadOnlyList<P> ends, out List<Tuple<Segment, double, double>> kept)
        {
            var r = new List<Segment>(); kept = new List<Tuple<Segment, double, double>>(); var boxes = built.Select(Box).ToList();
            foreach (var s in near)
            {
                if (s.owned) continue; var mine = Box(s.curve); var those = built.Where((c, i) => Meet(mine, boxes[i])).ToList(); if (those.Count == 0) continue;
                double length = s.curve.Length; var on = new bool[kParts + 1]; for (int i = 0; i <= kParts; i++) on[i] = On(s.curve, i / (double)kParts, those);
                if (on.Count(x => x) * length / (kParts + 1) < Math.Min(kLeast, length * 0.8)) continue; r.Add(s); if (on.All(x => x)) continue;
                // One or two pieces of it lie outside, each up to the node where the interchange began.
                for (int i = 0; i <= kParts; i++)
                {
                    if (on[i]) continue; int k = i; while (k < kParts && !on[k + 1]) k++;
                    double from = i == 0 ? 0 : Edge(s.curve, (i - 1) / (double)kParts, i / (double)kParts, those, ends, length), to = k == kParts ? 1 : Edge(s.curve, (k + 1) / (double)kParts, k / (double)kParts, those, ends, length); i = k;
                    if ((to - from) * length > 2) kept.Add(Tuple.Create(s, from, to));
                }
            }
            return r;
        }

        /// <summary>Where a road leaves the interchange: at the node that was there, or else at the last place on it.</summary>
        private static double Edge(Curved c, double on, double off, List<Curved> those, IReadOnlyList<P> ends, double length)
        {
            for (int i = 0; i < 20; i++) { double t = (on + off) / 2; if (On(c, t, those)) on = t; else off = t; }
            double best = on, near = 12; foreach (var p in ends) { if (c.Distance(p.Flat, out double t) > 2 || Math.Abs(c.At(t).y - p.y) > kHigh) continue; double far = Math.Abs(t - on) * length; if (far < near) { near = far; best = t; } }
            return best;
        }

        private static bool On(Curved c, double t, List<Curved> those)
        {
            P p = c.At(t); V way = c.Along(t);
            foreach (var o in those) if (o.Distance(p.Flat, out double at) < kOff && Math.Abs(o.At(at).y - p.y) < kHigh && Math.Abs(o.Along(at).Dot(way)) > 0.98) return true;
            return false;
        }

        private static double[] Box(Curved c) { var x = new[] { c.a.x, c.b.x, c.c.x, c.d.x }; var z = new[] { c.a.z, c.b.z, c.c.z, c.d.z }; return new[] { x.Min(), z.Min(), x.Max(), z.Max() }; }
        private static bool Meet(double[] a, double[] b) => a[0] <= b[2] + kOff && b[0] <= a[2] + kOff && a[1] <= b[3] + kOff && b[1] <= a[3] + kOff;
    }
}
