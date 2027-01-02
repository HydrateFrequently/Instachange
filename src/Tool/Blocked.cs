using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// Whether a road or railway that is there makes an order of the two highways impossible, for the grey arrows. Only what no size can change: a highway in an open ditch lies at least 8 m deep where the other one
    /// crosses it, passes under nothing that lies on the ground (see Layers.Reached) and doesn't end before it is up again. So right beside the crossing it can neither pass over a railway nor end before it.
    /// All else is left to the solver.
    /// </summary>
    internal static class Blocked
    {
        /// <summary>The depth of a ditch, and so many metres that the solver takes less exactly. kOver: the least that a road can be over another one (clearance_existing).</summary>
        private const double kDitch = 8, kLoose = 0.5, kOver = 6;
        /// <summary>From about here on a road may pass under what is there. Two roads that meet at less than this angle run along each other.</summary>
        private const double kBridge = 8, kAcross = 30;
        /// <summary>The slope that the solver takes when nothing fits with the usual one, see Site.Steeper.</summary>
        private const double kSteeper = 0.06;
        /// <summary>Nothing further out can be in the way: from there every slope is up again on level land.</summary>
        private const double kFar = 250;

        /// <summary>Where a lane comes or goes the middle of a direction jumps aside by a few metres. It is still one road.</summary>
        private const double kShift = 8;

        private sealed class Line { public string track; public List<P> at; public double[] far; }

        /// <summary>The roads nearby that can matter, read once for all arrows of a plan. slope: the highway slope that was set, or 0.</summary>
        internal sealed class Near
        {
            private readonly ICity m_City; private readonly Drawn m_Plan; private readonly double m_Slope; private readonly List<Segment> m_There; private readonly Dictionary<bool, string> m_Ditch = new Dictionary<bool, string>();

            public Near(Drawn plan, ICity city, double slope)
            {
                m_City = city; m_Plan = plan; var r = new V(kFar, kFar); var gone = new HashSet<Id>(plan.remove); var nodes = new HashSet<Id>(); double own = 0;
                foreach (var id in plan.remove) if (city.Segment(id) is Segment s) { nodes.Add(s.start); nodes.Add(s.end); own = Math.Max(own, Math.Abs(s.curve.d.y - s.curve.a.y) / Math.Max(1, s.curve.Length)); }
                // A highway that is there may be steeper than any new one.
                m_Slope = Math.Max(Math.Max(kSteeper, slope), own * 1.5);
                // What comes together with the highway itself goes or moves with it.
                m_There = city.Near(plan.aim.at - r, plan.aim.at + r).Where(s => s.width > 0 && !gone.Contains(s.id) && !nodes.Contains(s.start) && !nodes.Contains(s.end) && s.curve.Length >= 8).ToList();
            }

            /// <summary>Why an order can't be, as the id of a text, or null.</summary>
            public string Why(int order)
            {
                foreach (bool first in new[] { true, false }) if (Layers.Level(order, first) == Layers.kInDitch) { if (!m_Ditch.TryGetValue(first, out string no)) m_Ditch[first] = no = Ditch(first); return no; }
                return null;
            }

            private string Ditch(bool first)
            {
                if (m_There.Count == 0 || m_Plan.elevation != 0) return null; var low = Lines(first); var up = Lines(!first); if (!first) low.RemoveAll(l => l.track.StartsWith("road", StringComparison.Ordinal)); // a street may be steeper
                foreach (var l in low)
                {
                    var under = up.SelectMany(u => Meet(l, u.at)).ToList(); if (under.Count == 0) continue;
                    foreach (var s in m_There)
                    {
                        var c = s.curve; foreach (double t in Meet(l, Enumerable.Range(0, 17).Select(i => c.At(i / 16.0)).ToList()))
                        {
                            P at = At(l, t); double y = c.At(On(c, at.Flat)).y, ground = m_City.Ground(at.Flat); if (y - ground > kBridge || y - ground < -kBridge) continue; // a bridge or a tunnel is in nobody's way
                            double from = under.OrderBy(u => Math.Abs(u - t)).First(), d = Math.Abs(t - from), bottom = Enumerable.Range(-6, 13).Max(i => m_City.Ground(At(l, from + 5 * i).Flat)) + kLoose - kDitch;
                            if (bottom + m_Slope * d >= y + kOver) continue; bool ends = false; for (double x = 0; x <= d && !ends; x += 5) ends = bottom + m_Slope * x >= m_City.Ground(At(l, from + Math.Sign(t - from) * x).Flat) - kLoose;
                            if (!ends) return s.track ? "BLOCKED_RAIL" : "BLOCKED_ROAD";
                        }
                    }
                }
                return null;
            }

            /// <summary>The directions of one of the two highways, each as one line.</summary>
            private List<Line> Lines(bool first)
            {
                var r = new List<Line>();
                foreach (var g in m_Plan.roads.Where(x => x.track != null && (first ? x.track[0] == 'A' && Pointed.Highway(x.track) : x.track[0] == 'B' && Pointed.Highway(x.track) || x.track.StartsWith("road", StringComparison.Ordinal))).GroupBy(x => x.track))
                {
                    var l = new Line { track = g.Key, at = new List<P>() };
                    foreach (var x in g) { var c = new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]); if (l.at.Count > 0 && (l.at[l.at.Count - 1].Flat - c.a.Flat).Length > kShift) { r.Add(l); l = new Line { track = g.Key, at = new List<P>() }; } int n = 1 + (int)(c.Length / 10); for (int i = l.at.Count == 0 ? 0 : 1; i <= n; i++) l.at.Add(c.At(i / (double)n)); }
                    r.Add(l);
                }
                foreach (var l in r) { l.far = new double[l.at.Count]; for (int i = 1; i < l.at.Count; i++) l.far[i] = l.far[i - 1] + (l.at[i].Flat - l.at[i - 1].Flat).Length; } return r;
            }
        }

        private static P At(Line l, double t)
        {
            int i = Array.BinarySearch(l.far, t); if (i < 0) i = ~i; i = Math.Max(1, Math.Min(l.at.Count - 1, i)); double d = l.far[i] - l.far[i - 1], x = d < 1e-9 ? 0 : Math.Max(0, Math.Min(1, (t - l.far[i - 1]) / d)); P a = l.at[i - 1], b = l.at[i];
            return new P(a.Flat * (1 - x) + b.Flat * x, a.y * (1 - x) + b.y * x);
        }

        private static double On(Curved c, V p) { c.Distance(p, out double t); return t; }

        /// <summary>Where another line crosses it, in metres along it.</summary>
        private static IEnumerable<double> Meet(Line l, List<P> o)
        {
            for (int i = 1; i < l.at.Count; i++) for (int k = 1; k < o.Count; k++)
            {
                V a = l.at[i - 1].Flat, u = l.at[i].Flat - a, b = o[k - 1].Flat, v = o[k].Flat - b; double det = u.Cross(v), all = u.Length * v.Length; if (all < 1e-9 || Math.Abs(det) < Math.Sin(kAcross * Math.PI / 180) * all) continue;
                double x = (b - a).Cross(v) / det, y = (b - a).Cross(u) / det; if (x >= 0 && x < 1 && y >= 0 && y < 1) yield return l.far[i - 1] + x * u.Length;
            }
        }
    }
}
