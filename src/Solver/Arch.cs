using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>
    /// The lowest heights that fit let a road down again between two places where it has to be high: a highway went up for the joints of its ramps, down to the ground, and up again for the
    /// crossing (owner, 28 December 2026, about a stack: the highways seesaw, "ideally you should have some nice arching going on"). So once a plan fits, a road that lies high in several
    /// places goes over all of them in one arch, up once and down once. Where that does not fit, only the dips are filled, or only those of some roads, or none: a plan never gets lost by it.
    /// </summary>
    internal static class Arch
    {
        /// <summary>From so far above its lowest place on a road counts as high, and a dip of less than this stays.</summary>
        private const double kHigh = 1.5, kDip = 0.5, kWorth = 2;
        /// <summary>So many metres later a highway may come down for it at each end.</summary>
        private const double kLonger = 40;
        /// <summary>And so many metres more for each metre of a dip that goes away, where a new highway may end on a bridge. Both directions end at the same height, so mostly it comes down there too (Plan.Even).</summary>
        private const double kPerDip = 25;
        /// <summary>A lowered interchange may get only so much higher by it: its bridges come out higher already where a joint would lie half on the ground, and both together brought a Cloverstack that was lowered by 10 m down by only 5.</summary>
        private const double kLowered = 1;
        /// <summary>A road that is lifted lifts those above it, and they may dip then.</summary>
        private const int kRounds = 3;
        /// <summary>How much of a dip is filled where all of it does not fit, because the roads above would get too high.</summary>
        private static readonly double[] kShares = { 1, 0.75, 0.5, 0.25 };

        /// <summary>Lifts roads of a plan that fits. Each step has to take away at least twice as many metres of dips as the interchange gets higher by, and none may get deeper: where the ramps of a turbine pass over and under each other in turn, that is how they are. good: whether the posts of the plan as it is then stand no worse than before. begins: called once before anything changes. Gives the heights as they were, or null when nothing changed.</summary>
        internal static Dictionary<Track, double[]> Over(Plan plan, Recipe recipe, Func<bool> good, Action begins)
        {
            var roads = plan.tracks.Where(t => t.kind == Kind.Main && !t.level && t.y != null).ToList(); var ramps = plan.tracks.Where(t => t.kind == Kind.Ramp && !t.level && t.y != null).ToList();
            var was = plan.tracks.Where(t => t.y != null).ToDictionary(t => t, t => t.y); var given = plan.arches.ToList(); double splits = recipe.joins == "road" ? Levels.Splits(plan) : 0; bool lifted = false; var kept = was;
            Action<Dictionary<Track, double[]>> back = y => { foreach (var x in y) x.Key.y = x.Value; };
            var all = roads.Concat(ramps).ToList(); Func<double[]> look = () => { var each = all.Select(t => Dip(plan, t)).ToList(); return new[] { each.Sum(), each.Max(), all.Max(t => { var low = plan.Lows(t); double top = 0; for (int i = 0; i < t.Count; i++) top = Math.Max(top, t.y[i] - low[i]); return top; }) }; };
            if (all.Count == 0 || plan.limits.layers > 0 || plan.sunk.Count + plan.lifted.Count > 0) return null; // what was set by hand stays as it is
            var dips = look(); if (dips[1] < kDip) return null; double high = dips[2]; var dip = roads.ToDictionary(t => t, t => Dip(plan, t)); var ends = roads.ToDictionary(t => t, t => plan.Reach(t)); begins();
            Func<ICollection<Track>, bool, double, bool> lift = (which, full, share) =>
            {
                bool any = false; plan.arches.Clear(); foreach (var x in given) plan.arches[x.Key] = x.Value; foreach (var x in kept) if (lifted) plan.arches[x.Key] = x.Value;
                for (int round = 0; round < kRounds; round++)
                {
                    // From the second round on the ramps above come along.
                    bool more = false; foreach (var t in round == 0 ? which : which.Where(_ => share == 1).Union(ramps)) { var to = Of(plan, t, full && t.kind == Kind.Main, round == 0 ? share : 1); if (to == null) continue; plan.arches[t] = to; more = true; }
                    if (!more) break; var before = was.Keys.ToDictionary(t => t, t => t.y); /* what is worked out is written into them */ foreach (var t in was.Keys) t.y = t.y.ToArray(); if (Levels.Arched(plan) == null) { any = true; continue; } back(any ? before : kept); if (!any) return false; break;
                }
                if (!any) { back(kept); return true; } var left = look(); if (dips[0] - left[0] < Math.Max(0.1, kWorth * (left[2] - dips[2])) || left[1] > dips[1] + kDip || plan.limits.raise < 0 && left[2] > high + kLowered || roads.Any(t => Longer(plan, t, was[t], ends[t], roads.Max(o => dip[o] - Dip(plan, o)))) || Wrong(plan, recipe, splits) || !good()) { back(kept); return false; }
                lifted = true; dips = left; kept = was.Keys.ToDictionary(t => t, t => t.y); return true;
            };
            if (!lift(roads, true, 1)) foreach (var pair in roads.GroupBy(t => t.name[0])) if (!lift(pair.ToList(), true, 1) && !lift(pair.ToList(), false, 1)) foreach (var t in pair) foreach (double share in kShares) if (lift(new[] { t }, false, share)) break;
            if (!lift(ramps, false, 1)) foreach (var t in ramps) foreach (double share in kShares) if (lift(new[] { t }, false, share)) break;
            plan.arches.Clear(); foreach (var x in given) plan.arches[x.Key] = x.Value; plan.rough = null; return lifted ? was : null;
        }

        /// <summary>Whether a highway stays up much further out than before: it would be built that much further. ends: where it ended before. less: by how much the dip of a highway got less, where most.</summary>
        private static bool Longer(Plan plan, Track t, double[] y, double[] ends, double less)
        {
            if (plan.limits.legToGround < 0.5 && t.floor == null)
            {
                var now = plan.Reach(t); return ends != null && now != null && Math.Max(ends[0] - now[0], now[1] - ends[1]) > kLonger + kPerDip * Math.Max(0, less);
            }
            var low = plan.Lows(t); int a = 0, b = t.Count - 1; while (a < b && y[a] - low[a] < kDip) a++; while (b > a && y[b] - low[b] < kDip) b--; int far = (int)(kLonger / t.step); a -= far; b += far;
            for (int i = 0; i < t.Count; i++) if ((i < a || i > b) && t.y[i] - low[i] > kDip + 0.1) return true; return false;
        }

        /// <summary>What else Solver.Judge asks of heights.</summary>
        private static bool Wrong(Plan p, Recipe recipe, double splits)
        {
            if ((Stumps.Reached(p) ?? Solver.Spans(p)) != null) return true;
            foreach (var t in p.tracks)
            {
                if (Math.Max(p.Lacks(t), p.Short(t)) > 0) return true; if (t.kind == Kind.Fixed || t.level) continue;
                for (int i = 1; i < t.Count; i++) if (Math.Abs(t.y[i] - t.y[i - 1]) > p.Rise(t, i) + 0.015 * t.step) return true;
            }
            return recipe.joins == "road" && Levels.Splits(p) > splits;
        }

        /// <summary>How high a road has to lie so that it does not dip, or null when it doesn't. full: in one arch over all of its high places, or else just level from one to the next. Seen from how low it could lie, so that it still follows the land.</summary>
        private static double[] Of(Plan plan, Track t, bool full, double share)
        {
            var low = plan.Lows(t); int n = t.Count, a = -1, b = -1; var d = new double[n]; for (int i = 0; i < n; i++) { d[i] = t.y[i] - low[i]; if (d[i] > kHigh && plan.Counts(t, i)) { if (a < 0) a = i; b = i; } } if (b - a < 2) return null;
            var to = new double[n]; bool dips = false; double top = -1e9; for (int i = a; i <= b; i++) to[i] = top = Math.Max(top, d[i]); top = -1e9; for (int i = b; i >= a; i--) { top = Math.Max(top, d[i]); to[i] = Math.Min(to[i], top); if (to[i] - d[i] > kDip) dips = true; } if (!dips) return null;
            if (full)
            {
                // A line stretched over the high places.
                var on = new List<int>(); for (int i = a; i <= b; i++) { while (on.Count > 1 && (d[on[on.Count - 1]] - d[on[on.Count - 2]]) * (i - on[on.Count - 2]) <= (d[i] - d[on[on.Count - 2]]) * (on[on.Count - 1] - on[on.Count - 2])) on.RemoveAt(on.Count - 1); on.Add(i); }
                for (int k = 1; k < on.Count; k++) for (int i = on[k - 1]; i <= on[k]; i++) to[i] = d[on[k - 1]] + (d[on[k]] - d[on[k - 1]]) * (i - on[k - 1]) / (on[k] - on[k - 1]);
            }
            for (int i = 0; i < n; i++) to[i] = i < a || i > b ? t.y[i] : low[i] + d[i] + (to[i] - d[i]) * share; return to;
        }

        /// <summary>How far a road goes down between two higher places, seen like Of.</summary>
        internal static double Dip(Plan plan, Track t)
        {
            var low = plan.Lows(t); int n = t.Count; var before = new double[n]; double top = -1e9, most = 0; for (int i = 0; i < n; i++) before[i] = top = Math.Max(top, t.y[i] - low[i]);
            top = -1e9; for (int i = n - 1; i >= 0; i--) { top = Math.Max(top, t.y[i] - low[i]); most = Math.Max(most, Math.Min(top, before[i]) - (t.y[i] - low[i])); } return most;
        }
    }
}
