using System;

namespace RampSolver
{
    /// <summary>How far one setting can go while everything else keeps its value. One look at a plan with all sizes given is cheap, so this tries values.</summary>
    public static class Reach
    {
        /// <summary>In how many strides it goes from the value to each end. What lies behind a gap that is wider than one of them is not found, and neither is a narrower gap.</summary>
        private const int kStrides = 6;

        /// <summary>
        /// The least and the most, in multiples of the step, up to where it first stops fitting. site: with every size of the type given, and fitting. suits: whether
        /// the plan also goes with what the solver does not know. Null when it was stopped.
        /// </summary>
        public static double[] Of(Site site, Recipe recipe, string name, double now, double least, double most, double step, Func<Plan, bool> suits, Func<bool> stop)
        {
            Func<double, bool> fits = v => { var s = site.With(name, Math.Round(v, 3)); var best = s == null ? null : Solver.Run(s, recipe).Best ?? (s.Tighter() is Site tight ? Solver.Run(tight, recipe).Best : null); return best != null && suits(best); };
            var r = new[] { End(now, least, step, fits, stop), End(now, most, step, fits, stop) }; return stop() ? null : r;
        }

        private static double End(double now, double end, double step, Func<double, bool> fits, Func<bool> stop)
        {
            if (Math.Abs(end - now) < 1e-6) return now; double way = end > now ? step : -step, from = way > 0 ? Math.Floor(now / step + 1e-6) * step : Math.Ceiling(now / step - 1e-6) * step; // the player sets multiples of the step
            int all = (int)Math.Floor(Math.Abs(end - from) / step + 1e-6), good = 0, bad = all + 1;
            for (int i = 1; i <= kStrides && !stop(); i++) { int n = (int)Math.Ceiling((double)all * i / kStrides); if (n == good) continue; if (fits(from + way * n)) good = n; else { bad = n; break; } }
            while (bad - good > 1 && good < all && !stop()) { int n = (good + bad) / 2; if (fits(from + way * n)) good = n; else bad = n; }
            return good == 0 ? now : from + way * good;
        }
    }
}
