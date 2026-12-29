using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>
    /// A highway that winds up in circles, as at the Nanpu Bridge in Shanghai. Its line and its heights are laid out together, because each follows from the other, so it doesn't go
    /// through Levels: that knows no road over itself. The game puts posts straight down from a deck, 2 to 7 m from its middle, and never onto a road. So one turn can't stand right over
    /// another one: each lies as far outside the one below as its posts need. Where the gap between the two directions is wide enough, the posts of one turn stand in the gap of the other.
    /// </summary>
    internal static class Spiral
    {
        public const string kName = "Spiral", kJoins = "climb", kHeight = "climb_height", kRadius = "spiral_radius", kTurn = "exit_angle";
        private const double kStep = 5, kEase = 50, kSoft = 40, kOut = 50, kSpare = 2, kWider = 60, kLonger = 100, kTurnAll = 2 * Math.PI;

        public static IEnumerable<Recipe> All()
        {
            yield return new Recipe
            {
                name = kName, about = "a highway that winds up in circles, for a high bridge with little land before it", joins = kJoins, least = -1e9, most = 1e9, layers = new int[0], build = Build,
                knobs = new[]
                {
                    new Knob(kHeight, 20, 40, 60, "from the low end to the high end") { preset = true },
                    new Knob(kRadius, 65, 65, 200, "bend of the lowest and tightest turn") { preset = true },
                    new Knob(kTurn, 0, 0, 359, "degrees from the way in to the way out") { preset = true, hard = true },
                }
            };
        }

        /// <summary>How far each turn lies outside the one before: the least with which no post of a higher one stands on a lower one. gap: between the middles of the two directions.</summary>
        internal static double Shift(Limits l, int lanes, double gap, int over)
        {
            double w = l.Width(lanes), post = l.Post(new Track { kind = Kind.Main, width = w }, lanes), need = w / 2 + l.pillar + post + kSpare;
            for (double s = need; ; s += 0.5) { bool good = true; for (int k = 1; k <= over && good; k++) good = Math.Abs(k * s - gap) >= need; if (good) return s; }
        }

        private static Built Build(Site site, Func<string, double> k)
        {
            var h = site.a; var l = site.limits; double height = k(kHeight), turn = k(kTurn) * Math.PI / 180, inner = k(kRadius), r0 = inner + h.gap / 2, slope = l.highwaySlope; h.middle.At(0, out double heading);
            for (int n = 0; ; n++)
            {
                double all = turn + n * kTurnAll; if (all < Math.PI / 2) continue; int over = (int)Math.Ceiling(all / kTurnAll - 1e-6); double shift = Shift(l, h.lanes, h.gap, over);
                // The inner direction is the shorter one, so it is the steeper one.
                double run = all * inner + shift * all * all / (2 * kTurnAll); if (height / (run + 2 * kOut - kSoft) > slope) { if (n < 12) continue; return FormattableString.Invariant($"{kName}: too steep to climb {height:0} m"); }
                if (height / all * kTurnAll < l.clear * 1.02 && all > kTurnAll * 0.9) return FormattableString.Invariant($"{kName}: a turn climbs only {height / all * kTurnAll:0.#} m, and it has to pass {l.clear:0.#} m over itself");
                // Where the way in runs out under the higher turns, those have to bridge both of its directions at once. The further out they lie, the more squarely they cross it.
                Plan first = null, bad = null; for (double more = 0; more <= kWider; more += 1) { Plan p = null;
                    // Each direction ends at a pillar, so the way out goes on until none of those would stand on the way in.
                    for (double on = 0; on <= kLonger; on += 10) { p = Lay(site, h, heading, height, all, r0, shift + more, on); Levels.Again(p); if (Stands(p)) break; }
                    if (over < 2 && all < kTurnAll * 0.75) return p; if (Solver.Spans(p) != null) { bad = bad ?? p; continue; } if (Solver.OnRoads(Solver.Bits(p)) == 0) return p; first = first ?? p; } return first ?? bad;
            }
        }

        private static bool Stands(Plan p)
        {
            foreach (var t in p.tracks.Where(t => t.kind == Kind.Main)) { int i = Climbs(t) ? t.Count - 1 : 0; Solver.Free(p, t, out var wide); if (!wide[i]) return false; } return true;
        }

        private static Plan Lay(Site site, Highway h, double heading, double height, double all, double r0, double shift, double on)
        {
            var l = site.limits; var plan = site.Begin(kName); plan.winds = true; double c = shift / kTurnAll, w = l.Width(h.lanes), far = r0 + shift * all / kTurnAll + h.gap / 2 + w;
            // The way in has to come out from under the higher turns. The way out leaves on the outside.
            double low = all > kTurnAll * 0.9 ? Math.Sqrt(Math.Max(0, far * far - (r0 - h.gap / 2 - w / 2) * (r0 - h.gap / 2 - w / 2))) : 0; Func<string, double> leg = end => Math.Max(30, plan.stubs.TryGetValue("A_" + end, out double own) ? own : l.leg);
            bool swap = site.turned; // in the mirror the highway is driven the other way: its low end stays where the way in is
            double before = low + leg(swap ? "ahead" : "behind"), after = kOut + on + leg(swap ? "behind" : "ahead");
            // The bend goes over from straight to round and back within kEase metres, half of them before the round part.
            var p = new List<V>(); var turned = new List<double>(); V at = new V(); double a = 0, s = 0; const double kFine = 1; double round = 0;
            Func<double, double> bend = x => 1 / (r0 + c * Math.Max(0, Math.Min(all, x)));
            p.Add(at); turned.Add(0); double left = before; for (; left > 0; left -= kFine) { at += V.Along(0) * kFine; p.Add(at); turned.Add(0); }
            double ended = -1; for (; ended < 0 || s < ended + after; s += kFine)
            {
                double b = ended >= 0 ? 0 : bend(a) * Math.Min(1, s / kEase); double rest = all - a, tail = kEase * bend(all) / 2; if (ended < 0 && rest < tail) b = Math.Min(b, bend(all) * Math.Sqrt(Math.Max(0, rest / tail)));
                double by = Math.Min(rest, Math.Max(b * kFine, ended < 0 && rest < 0.002 ? rest : 0)); at += V.Along(a + by / 2) * kFine; a += by; if (ended < 0) round = s; if (ended < 0 && all - a < 1e-6) ended = s; p.Add(at); turned.Add(a);
            }
            // Its middle is at the pointer. That of the line itself runs out a little with the easing, so it is taken from the lowest turn.
            V o = new V(); int many = 0; for (int i = 0; i < p.Count; i++) if (turned[i] > 0.4 && turned[i] < Math.Min(all, kTurnAll) - 0.4) { o += p[i] + V.Along(turned[i] + Math.PI / 2) * (r0 + c * turned[i]); many++; } o = o * (1.0 / Math.Max(1, many));
            var line = p.Select(q => (swap ? new V(-(q - o).x, (q - o).z) : q - o).Turn(heading)).ToList(); if (swap) line.Reverse(); // the way out comes first there
            // Height goes along with the turning, softly in and out, so both directions are level with each other everywhere.
            // It begins a little before the turn and goes on a little behind it.
            double from = before - kOut, to = before + round + kOut, len = to - from; Func<double, double> rise = x => { x = Math.Max(0, Math.Min(len, x)); double e = kSoft, top = len - e; return (x < e ? x * x / (2 * e) : x < top ? x - e / 2 : top - (len - x) * (len - x) / (2 * e)) / top; };
            var up = p.Select((_, i) => rise(i * kFine - from)).ToList(); if (swap) up.Reverse();
            double ground = plan.Ground(swap ? line[line.Count - 1] : line[0]); var middle = Track.Through("A", Kind.Main, line, kStep, up.Select(u => ground + u * height).ToList()); middle.first = -middle.Length / 2; middle.radius = r0;
            foreach (var t in new[] { middle.Beside("A+", h.gap / 2, false), middle.Beside("A-", -h.gap / 2, true) }) { t.kind = Kind.Main; t.lanes = h.lanes; t.width = w; plan.Add(t, 0); }
            plan.highest = Math.Max(plan.highest, site.set.Contains("max_height") ? 0 : height + 5); plan.ways.Add("A+ to A+"); plan.ways.Add("A- to A-"); return plan;
        }

        /// <summary>Where the road lies over itself: one meeting for each turn between the two, upper road first.</summary>
        internal static void Meet(Plan plan, List<Meeting> to)
        {
            var own = plan.tracks.Where(t => t.kind == Kind.Main).ToList();
            foreach (var a in own) foreach (var b in own)
            {
                double near = (a.width + b.width) / 2 + 1.5; var found = new SortedDictionary<int, List<KeyValuePair<int, int>>>();
                for (int i = 0; i < a.Count; i++)
                {
                    var least = new Dictionary<int, KeyValuePair<double, int>>();
                    for (int j = 0; j < b.Count; j++)
                    {
                        if (a.y[i] < b.y[j] + 0.1) continue; double x = a.p[i].x - b.p[j].x, z = a.p[i].z - b.p[j].z, d = x * x + z * z; if (d > near * near) continue;
                        int k = (int)Math.Round((Turned(a, i) - Turned(b, j)) / kTurnAll); if (k < 1) continue; if (!least.TryGetValue(k, out var was) || d < was.Key) least[k] = new KeyValuePair<double, int>(d, j);
                    }
                    foreach (var x in least) { if (!found.TryGetValue(x.Key, out var l)) found[x.Key] = l = new List<KeyValuePair<int, int>>(); l.Add(new KeyValuePair<int, int>(i, x.Value.Value)); }
                }
                foreach (var l in found.Values) for (int i = 0, n; i < l.Count; i = n)
                {
                    n = i + 1; while (n < l.Count && l[n].Key == l[n - 1].Key + 1) n++; var part = l.Skip(i).Take(n - i).ToList(); var m = new Meeting { a = a, b = b, aOver = true, ia = part.Select(x => x.Key).ToArray(), ib = part.Select(x => x.Value).ToArray() };
                    m.at = a.p[m.ia[m.ia.Length / 2]]; m.alongIa = new[] { (double)m.ia.Min(), m.ia.Max() }; m.alongIb = new[] { (double)m.ib.Min(), m.ib.Max() }; m.beside = m.alongIb; m.alongA = m.ia.Length * a.step; m.alongB = (m.ib.Max() - m.ib.Min() + 1) * b.step; to.Add(m);
                }
            }
        }

        private static bool Climbs(Track t) => t.y[t.Count - 1] > t.y[0];
        private static double Low(Track t) => t.heading[Climbs(t) ? 0 : t.Count - 1];
        /// <summary>How far the road has turned from its low end up to a place, always counted as more.</summary>
        private static double Turned(Track t, int i) => Math.Abs(t.heading[i] - Low(t));

        /// <summary>The checks that Levels makes for other plans, and the score.</summary>
        internal static string Judge(Site site, Plan p)
        {
            Levels.Again(p); var l = p.limits;
            foreach (var t in p.tracks.Where(t => t.kind == Kind.Main)) for (int i = 0; i < t.Count; i++)
            {
                if (i > 0 && Math.Abs(t.y[i] - t.y[i - 1]) > (l.highwaySlope + 0.002) * t.step) return FormattableString.Invariant($"too steep: {t.name} climbs {Math.Abs(t.y[i] - t.y[i - 1]) / t.step * 100:0.0}% at {t.p[i]}");
                double over = t.y[i] - p.Ground(t, i); if (over < -l.dig - 0.01) return FormattableString.Invariant($"{t.name} would lie {-over:0} m below the land at {t.p[i]}"); if (over > p.highest) return FormattableString.Invariant($"too high: {t.name} is {over:0} m above the ground at {t.p[i]}");
            }
            foreach (var m in p.meetings) for (int n = 0; n < m.ia.Length; n++)
            {
                double d = m.a.y[m.ia[n]] - m.b.y[m.ib[n]], need = p.Clear(m.Under, m.Over); if (Math.Abs(d) < need - 0.05) return FormattableString.Invariant($"{m.Over.name} passes only {Math.Abs(d):0.0} m over {m.Under.name} at {m.at}, and {need:0.#} are needed");
            }
            string why = Solver.Spans(p); if (why != null) return why; double length = p.tracks.Where(t => t.kind == Kind.Main).Sum(t => t.Length); p.score = p.malus + length / 2500; return null;
        }
    }
}
