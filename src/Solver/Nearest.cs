using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>A rule that a plan breaks. weight: how bad that is, to find the plan with the least.</summary>
    public sealed class Fault { public string text; public double weight; }

    /// <summary>
    /// The plan that breaks the rules least, for a place where nothing fits: somebody can look at it and change its sizes until it does. It goes the
    /// same way as every other plan, but where a rule is broken it notes that and goes on. What keeps a plan from being drawn at all is let go step
    /// by step: bends tighter than allowed, then steeper slopes, then a crossing where one road runs through the other.
    /// </summary>
    public static class Nearest
    {
        /// <summary>Added to the score of a plan with faults, more than any whole one has, and for each point of their weight.</summary>
        private const double kBroken = 1000, kWeight = 100;
        /// <summary>How many times as steep as allowed roads may get, one after the other.</summary>
        private static readonly double[] s_Steeper = { 1, 1.25, 1.6, 2.2, 3 };
        private const int kTries = 40, kThrough = 24;
        private const double kHighest = 90, kLonger = 1200;

        /// <summary>The same place for a search that takes plans with faults too. Whether one has any, Plan.faults says.</summary>
        public static Site Of(Site site, Func<bool> dropped = null) { var r = site.Copy(); r.lenient = true; r.turns = null; r.dropped = dropped; r.tries = Math.Min(site.tries, kTries); return r; }

        /// <summary>For a plan whose bends have no room at this place: with the tightest ones that there are.</summary>
        internal static Site Tight(Site site) { var r = site.Copy(); r.limits.ramp = Math.Min(site.limits.ramp, 25); r.limits.loop = Math.Min(site.limits.loop, 25); return r; }

        /// <summary>Notes what is wrong. Of the same fault with other numbers the worst counts.</summary>
        internal static void Note(this Plan p, string text, double weight)
        {
            if (text == null) return; if (p.faults == null) p.faults = new List<Fault>(); string kind = Solver.Plain(text); var same = p.faults.FirstOrDefault(f => Solver.Plain(f.text) == kind);
            if (same == null) p.faults.Add(new Fault { text = text, weight = weight }); else if (weight > same.weight) { same.text = text; same.weight = weight; }
        }

        /// <summary>Gives a plan its heights, its faults and its score. A reason only when it can't even be drawn.</summary>
        internal static string Judge(Site site, Recipe recipe, Plan p, int flips)
        {
            var asked = site.limits; p.limits = asked.Copy(); p.highest = Math.Max(asked.highest, kHighest);
            foreach (var m in p.mouths)
            {
                if (m.side == Side.On || m.station >= m.host.first - 1 && m.station <= m.host.Last + 1) continue;
                double off = Math.Max(m.host.first - m.station, m.station - m.host.Last); if (m.host.kind == Kind.Ramp || off > kLonger) return $"{m.ramp.name} would need {m.host.name} to be longer";
                var to = Stumps.At(p, m.host, m.station < 0 ? -1 : 1); p.Note(FormattableString.Invariant($"{m.host.name} is {Math.Ceiling(off):0} m too short for {m.ramp.name}{(to == null ? "" : ": the interchange needs more room before the highway " + to.stump.id)}"), 1 + off / 10);
                Lengthen(m.host, m.station + Math.Sign(m.station - m.host.first) * (p.Lane(m.leaves) + 100));
            }
            Whole.Meet(p); string both = Whole.Wrong(p); if (both != null) return both; p.Note(Whole.Near(p), 2); p.warped = true; if (p.legsBend) Warp.Measure(p); p.Note(Warp.Of(site)?.Bend(p), 2); p.Note(Sides.Lay(site, p), 2); p.Mate(); if (!recipe.weaves) p.Note(Solver.Weaves(p), 3);
            int known = p.faults.Count; string why = Climb(site, p, flips); if (why != null) return why;
            if (p.Hurry()) { p.faults.RemoveRange(known, p.faults.Count - known); why = Climb(site, p, flips); if (why != null) return why; if (p.Passes()) p.malus += Plan.kPastCost * p.tracks.Max(t => p.Past(t)); }
            foreach (var t in p.tracks)
            {
                if (t.kind == Kind.Fixed) continue; double most = 0; string where = "";
                for (int i = 0; i < t.Count; i++) { double h = t.y[i] - p.Ground(t, i); if (h > most && p.Counts(t, i)) { most = h; where = t.p[i].ToString(); } }
                if (most > asked.highest) p.Note(FormattableString.Invariant($"{t.name} is {Math.Ceiling(most - 1e-6):0} m above the ground at {where}, and {asked.highest:0.#} m is the most"), 1 + (most - asked.highest) / 3);
            }
            Stumps.Reached(p); p.Note(Solver.Spans(p), 1.5);
            foreach (var t in p.tracks) { double lacks = p.Lacks(t); if (lacks > 0) p.Note(FormattableString.Invariant($"the road that is there is {Math.Ceiling(lacks):0} m too short: it has to come down again before its next junction"), 1 + lacks / 10); }
            // Where nothing had to be steeper than allowed, the same rounding is allowed as for every plan.
            double spare = p.limits.rampSlope > asked.rampSlope + 1e-9 ? 0.003 : 0.015, k = p.limits.rampSlope / asked.rampSlope;
            foreach (var t in p.tracks) if (t.kind != Kind.Fixed && !t.level)
            {
                double least = p.Slope(t) / k, most = 0, worst = -1e9; int at = 0; var own = p.Own(t);
                // A highway that is there may be as steep as it is, whatever k.
                for (int i = 1; i < t.Count; i++) { double g = Math.Abs(t.y[i] - t.y[i - 1]) / t.step, may = own != null && own[i] > p.Slope(t) * t.step + 1e-9 ? own[i] / t.step : p.Slope(t) / k; if (g - may > worst) { worst = g - may; most = g; least = may; at = i; } }
                if (most > least + spare) p.Note(FormattableString.Invariant($"too steep: {t.name} climbs {most * 100:0.0}% at {t.p[at]}"), 0.5 + (most - least) * 50);
            }
            if (recipe.joins == "road") p.malus += Solver.kSplit * Levels.Splits(p);
            double outside = Solver.Outside(site, p); if (site.mustStayInside && outside > 0) p.Note(FormattableString.Invariant($"{outside:0} m of ramps lie outside the given area"), 1 + outside / 50);
            Solver.Rate(site, p, outside); if (p.faults.Count > 0) p.score += kBroken + kWeight * p.faults.Sum(f => f.weight); return null;
        }

        /// <summary>The heights, with slopes as little steeper as will do. Where no slope helps, two roads run through each other at the place where that ends.</summary>
        private static string Climb(Site site, Plan p, int flips)
        {
            int before = p.faults.Count;
            Func<double, string> at = k =>
            {
                p.limits.rampSlope = site.limits.rampSlope * k; p.limits.highwaySlope = site.limits.highwaySlope * k; p.limits.roadSlope = site.limits.roadSlope * k; p.limits.junctionSlope = site.limits.junctionSlope * k; p.limits.streetSlope = site.limits.streetSlope * k; p.faults.RemoveRange(before, p.faults.Count - before);
                return Levels.Solve(p, k == 1 && p.through.Count == 0 ? flips : 0);
            };
            string why = Least(at, site.dropped);
            if (why != null)
            {
                // As steep as may be, to find the places where that does not help either, and then no steeper than it takes.
                double most = s_Steeper[s_Steeper.Length - 1];
                while ((why = at(most)) != null) { if (site.dropped != null && site.dropped() || p.stuck == null || p.through.Count >= kThrough) return why; p.through.Add(p.stuck); }
                why = Least(at, site.dropped);
            }
            if (why == null) foreach (var m in p.through) p.Note($"{m.Over.name} runs into {m.Under.name} at {m.at}: there is no room to climb over", 5);
            return why;
        }

        /// <summary>The first of the slopes that works, or the reason why the last one does not.</summary>
        private static string Least(Func<double, string> at, Func<bool> dropped) { string why = null; foreach (double k in s_Steeper) if ((why = at(k)) == null || dropped != null && dropped()) break; return why; }

        /// <summary>Lets a road run straight on until a distance, as Track.At sees it anyway.</summary>
        internal static void Lengthen(Track t, double to)
        {
            bool start = to < t.first; int n = (int)Math.Ceiling((start ? t.first - to : to - t.Last) / t.step); if (n < 1) return; int last = t.Count - 1, end = start ? 0 : last; double h = t.heading[end]; V at = t.p[end], u = V.Along(h) * t.step;
            Func<double[], double[]> more = l => l == null ? null : start ? Enumerable.Repeat(l[0], n).Concat(l).ToArray() : l.Concat(Enumerable.Repeat(l[last], n)).ToArray();
            t.p = start ? Enumerable.Range(0, n).Select(i => at - u * (n - i)).Concat(t.p).ToArray() : t.p.Concat(Enumerable.Range(1, n).Select(i => at + u * i)).ToArray(); t.heading = more(t.heading); t.y = more(t.y); t.floor = more(t.floor); if (start) t.first -= n * t.step;
        }
    }
}
