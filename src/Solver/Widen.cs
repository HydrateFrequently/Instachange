using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>
    /// Exit ramps that leave the highway with one lane and get more before the street, so that more cars can wait at its lights. Figure 504.3J of California's Highway Design
    /// Manual: the lane begins 30 m or more behind the place where ramp and highway part. Here it opens on the outer side, away from the highway, as everywhere in the solver.
    /// </summary>
    internal static class Widen
    {
        /// <summary>Metres behind the place where the ramp and the highway part, and with each number of lanes, and what is left at least with all of them.</summary>
        private const double kAfter = 30, kStep = Narrow.kStep, kLast = Pieces.kStreetEnd;
        /// <summary>A lane more needs so much room beside it. At the street itself the ramps lie side by side in any case.</summary>
        private const double kFree = 1, kCorner = 30, kBend = 1.4;

        /// <summary>Ramps that leave a highway and end at a street or at a roundabout, with how many lanes they can have there.</summary>
        private static IEnumerable<(Track ramp, Mouth exit, int most)> Exits(Plan plan)
        {
            foreach (var m in plan.mouths)
            {
                var t = m.ramp; if (!m.leaves || m.side == Side.On || t.kind != Kind.Ramp || t.level || t.collector || m.host.kind != Kind.Main && !m.host.collector) continue;
                if (plan.mouths.Any(o => o != m && (o.ramp == t || o.host == t))) continue; // it joins a road, or parts itself
                V end = t.p[t.Count - 1]; Track on = null; double least = 1e9; foreach (var o in plan.tracks) if (o != t && o.kind != Kind.Fixed && o.kind != Kind.Main && (o.kind == Kind.Road || o.level)) { double d = o.p.Min(q => (q - end).Length) - o.width / 2; if (d < least) { least = d; on = o; } }
                if (on != null) yield return (t, m, on.level ? Math.Max(t.lanes, on.lanes) : 5);
            }
        }

        /// <summary>Gives the exit ramps their lanes. Null, or which one has no room for them.</summary>
        public static string Lay(Plan plan)
        {
            int asked = (int)plan.limits.streetLanes; if (asked < 2) return null; plan.narrows.RemoveAll(w => w.street); string no = null;
            foreach (var x in Exits(plan).ToList())
            {
                var (t, exit, most) = x;
                int lanes = Math.Min(asked, most), more = lanes - t.lanes; if (more <= 0) continue; double from = t.first + plan.Beside(exit) + kAfter, to = t.Last - kLast - (more - 1) * kStep;
                bool[] free = Solver.Free(plan, t, true); var rise = Layers.Rise(plan, t); Func<double, bool> stands = s => { int i = t.Index(s); return rise[i] <= Pieces.kHigh || free[i]; };
                // As early as there is room all the way down to the street. A loop keeps one lane until most of its bend is over, if it is long enough.
                double at = -1e9; double end = t.heading[t.Count - 1]; foreach (double turn in new[] { kBend, 1e9 }) for (double s = t.Station(t.Index(from) + 1); s <= to + 0.01 && at < -1e8; s += t.step) if (Math.Abs(end - t.heading[t.Index(s)]) < turn && Enumerable.Range(0, more).All(i => stands(s + i * kStep)) && Clear(plan, t, s, more)) at = s;
                if (at < -1e8) { no = no ?? $"{t.name}: no room for {lanes} lanes at the street"; continue; }
                plan.narrows.Add(new Narrow(t, 1, lanes) { street = true, at = Enumerable.Range(0, more).Select(i => at + (more - 1 - i) * kStep).ToArray() });
            }
            return no;
        }

        private static bool Clear(Plan plan, Track t, double from, int more)
        {
            for (int i = t.Index(from); i < t.Count && t.Last - t.Station(i) > kCorner; i++)
            {
                int now = Math.Min(more, 1 + (int)((t.Station(i) - from) / kStep)); V side = V.Right(t.heading[i]);
                foreach (var o in plan.tracks)
                {
                    if (o == t) continue; double near = o.width / 2 + kFree + 2;
                    for (int j = 0; j < o.Count; j++)
                    {
                        if (Math.Abs(o.y[j] - t.y[i]) >= plan.limits.clear - 1 || Math.Abs(o.p[j].x - t.p[i].x) > 60 || Math.Abs(o.p[j].z - t.p[i].z) > 60) continue;
                        for (int lane = 0; lane < now; lane++) if ((t.p[i] + side * (t.width / 2 + (lane + 0.5) * plan.limits.lane) - o.p[j]).Length < near) return false;
                    }
                }
            }
            return true;
        }
    }
}
