using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// A chain of changes to one interchange, as a player makes them one after the other without beginning anew, also after one that did not fit (owner, 27 December 2026: the tests should be about "editing the interchanges").
    /// The same number gives the same chain. The test in the game and tests/stage.sh both run it, so that one that goes wrong in the game can be looked at outside it. Knows nothing of the game.
    /// </summary>
    internal sealed class Edits
    {
        /// <summary>One change. Either a point is pulled, an arrow clicked, or a setting gets a value, as the panel sends it.</summary>
        public sealed class Edit
        {
            public string kind, text, name; public Drawn.Handle handle; public V by; public double seconds, value; public bool alone; public Drawn.Arrow arrow;
            public bool Pulls => kind == "pull" || kind == "pull with Shift";
        }

        /// <summary>What stands on the map at rest. told: all that the player has set. good: it fits and the game takes it. steps: how many changes Undo can take back.</summary>
        public sealed class State { public Drawn plan; public string told, refused; public bool good, placed, rests; public int steps; }

        /// <summary>So many seconds after letting go a pull has to be there (owner, 27 December 2026), a square within more as long as its first shape stays, and any change before a player would give up.</summary>
        public const double kPull = 1, kSquare = 5, kAny = 5;
        /// <summary>A pull may let one ramp of a kind differ by so many metres more from the others than before.</summary>
        private const double kUneven = 1.1;

        private readonly int m_Seed; private int m_Count;
        /// <summary>The state before each change that Undo still knows, by how many changes it knew then.</summary>
        private readonly Dictionary<int, State> m_Before = new Dictionary<int, State>();
        private readonly List<string> m_Did = new List<string>();
        private readonly List<double> m_Pulls = new List<double>();
        public Edits(int seed) { m_Seed = seed; }

        /// <summary>The last changes, for whoever looks for the reason.</summary>
        public string Did => string.Join(" | ", m_Did.Skip(Math.Max(0, m_Did.Count - 8)));
        public int Red { get; private set; }

        private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        /// <summary>The next change, or null when what was thrown is not there. Each one has its own dice, so one that can't be done does not change those that follow.</summary>
        public Edit Next(State now, IReadOnlyList<Drawn.Handle> points, IReadOnlyList<Drawn.Arrow> arrows, Choice c, Aim aim)
        {
            var dice = new Random(m_Seed * 1000 + m_Count++); double what = dice.NextDouble(), which = dice.NextDouble(), far = dice.NextDouble(), turn = dice.NextDouble(), quick = dice.NextDouble(); Func<int, int> one = n => Math.Min(n - 1, (int)(which * n));
            // After one that does not fit a player tries something else about as often as he takes it back.
            if (now.steps > 0 && what < (now.good ? 0.08 : 0.35)) return new Edit { kind = "undo", name = "undo", value = 1, text = "Undo" };
            what = dice.NextDouble();
            if (what < 0.55)
            {
                if (points.Count == 0 || now.plan == null) return null; var h = points[one(points.Count)]; bool alone = turn < 0.3; var way = h.pull ?? h.at.Flat - now.plan.aim.at; way = way * (1 / Math.Max(1, way.Length));
                // Most pulls go about along the size, in or out, some to the side.
                double metres = 6 + far * far * (h.knob == Settings.kStub ? 300 : 120); double angle = (dice.NextDouble() - 0.5) * 1.2 + (dice.NextDouble() < 0.5 ? Math.PI : 0); var by = new V(way.x * Math.Cos(angle) - way.z * Math.Sin(angle), way.x * Math.Sin(angle) + way.z * Math.Cos(angle)) * metres; double seconds = 0.15 + quick * 0.75;
                return new Edit { kind = alone ? "pull with Shift" : "pull", handle = h, by = by, seconds = seconds, alone = alone, text = $"{(alone ? "Shift + pull" : "pull")} {h.own ?? h.knob}{(h.own == null && h.track != null ? " of " + h.track : "")} {N(by.x)},{N(by.z)} in {N(seconds)} s" };
            }
            if (what < 0.67) { var all = arrows.Where(a => !a.off).ToList(); if (all.Count == 0) return null; var a = all[one(all.Count)]; return new Edit { kind = "arrow", arrow = a, text = $"arrow {a.ramp ?? (a.first ? "first road" : "second road")} {(a.up ? "up" : "down")}" }; }
            if (what < 0.82)
            {
                var rows = Sheet.Of(c.Shape).Where(r => !r.toggle && now.plan != null && now.plan.used.ContainsKey(r.name)).ToList(); if (rows.Count == 0) return null; var r = rows[one(rows.Count)]; double was = now.plan.used[r.name], to = /* some go all the way */ turn < 0.15 ? r.least : turn > 0.85 ? r.most : Math.Max(r.least, Math.Min(r.most, was + (far - 0.5) * 0.6 * Math.Max(Math.Abs(was), (r.most - r.least) / 4))); to = Math.Round(to / r.step) * r.step;
                return Math.Abs(to - was) < 0.06 ? null : new Edit { kind = "slider", name = "fix:" + r.name, value = to, text = $"{r.name} {N(was)} to {N(to)}" };
            }
            if (what < 0.9) { var all = Preset.Of(c.type?.name); var fit = Enumerable.Range(0, all.Count).Where(i => all[i].type == c.type.name && all[i].Fits(c, aim)).ToList(); if (fit.Count == 0) return null; int n = fit[one(fit.Count)]; return new Edit { kind = "square", name = "preset", value = n, text = "square " + all[n].name }; }
            switch (one(5))
            {
                case 0: return new Edit { kind = "elevation", name = "elevation", value = far < 0.5 ? 1 : 0, text = far < 0.5 ? "raised" : "lowered" };
                case 1: return new Edit { kind = "flip", name = "flip", value = 1, text = "Flip" };
                case 2: { int to = 2 + (int)(far * 2.99); return new Edit { kind = "lanes", name = "lanes", value = to, text = "lanes " + to }; }
                case 3: { double to = Math.Round(Math.Max(c.LeastAngle, Math.Min(c.MostAngle, c.angle + (far - 0.5) * 40))); return new Edit { kind = "angle", name = "angle", value = to, text = "angle " + N(to) }; }
                default: return now.plan == null ? null : new Edit { kind = "size", name = "size", value = Math.Round(now.plan.across * (0.9 + far * 0.4)), text = "size " + N(now.plan.across * (0.9 + far * 0.4)) };
            }
        }

        /// <summary>What is wrong after a change, or null. wait: the seconds from letting go until it was there, or null when nothing was said about it. shapes: how many were shown one after the other.</summary>
        public string After(Edit did, State was, State now, Choice c, double? wait, int shapes = 1)
        {
            var bad = new List<string>(); m_Did.Add(did.text + (now.good ? "" : now.plan == null ? " (nothing fits)" : " (red)")); if (!now.good) Red++;
            if (!now.rests) bad.Add("it does not come to rest"); if (!now.placed) bad.Add("it is no longer placed"); if (now.plan == null && now.refused == null) bad.Add("it is gone from the map without a reason");
            if (did.Pulls && was.good && !now.good && Calm.Stays(did.handle.knob)) bad.Add("a pull turned one red that fitted" + (now.refused == null ? "" : ": " + now.refused));
            if (did.Pulls && was.plan != null && now.plan == null && now.refused != null) bad.Add("a pull left nothing on the map: " + now.refused);
            if (wait is double s) { double most = did.Pulls ? kPull : did.kind == "square" ? kSquare : kAny; if (did.Pulls) m_Pulls.Add(s); if (s > most) bad.Add($"it took {N(s)} s"); }
            if (did.kind == "square" && shapes > 1) bad.Add($"{shapes} shapes came one after the other");
            if (did.kind == "undo")
            {
                if (now.steps != was.steps - 1) bad.Add($"Undo knew {was.steps} changes and now {now.steps}"); if (m_Before.TryGetValue(was.steps - 1, out var then)) bad.AddRange(Back(then, now));
            }
            else if (now.steps > was.steps) { if (now.steps > was.steps + 1) bad.Add($"one change is {now.steps - was.steps} steps to take back"); m_Before[was.steps] = was; }
            else if (now.steps == was.steps && now.told != was.told && !(did.name != null && Steps.Slides(did.name))) bad.Add("Undo does not know it");
            if (now.plan != null && !now.plan.Broken) { if (did.kind == "pull") { string uneven = Uneven(was.plan, now.plan); if (uneven != null) bad.Add(uneven); } foreach (var x in now.plan.used) if (x.Key != Ends.kArms && c.Locked(x.Key) is double set && Math.Abs(set - x.Value) > 0.11) bad.Add($"{x.Key} is locked at {N(set)} and is {N(x.Value)}"); }
            return bad.Count == 0 ? null : string.Join("; ", bad.Take(4));
        }

        /// <summary>What is not as it was after Undo.</summary>
        public static List<string> Back(State then, State now)
        {
            var bad = new List<string>(); if (then.told != now.told) bad.Add("Undo left other settings: " + string.Join(", ", now.told.Split('\n').Except(then.told.Split('\n')).Take(3))); if (then.good && !now.good) bad.Add("Undo left it red, and it fitted before"); else if (then.good && then.plan.key != now.plan.key && Off(then.plan, now.plan) > 1) bad.Add($"Undo brought another shape, {N(Off(then.plan, now.plan))} m off"); return bad;
        }

        /// <summary>A plain pull moves all of a kind: how far they differ stays as it was.</summary>
        internal static string Uneven(Drawn before, Drawn after)
        {
            if (before == null || before.type != after.type) return null;
            foreach (var g in before.used.Where(x => x.Key.IndexOf('@') > 0).GroupBy(x => x.Key.Split('@')[0])) { var all = g.ToList(); if (all.Count < 2 || all.Any(x => !after.used.ContainsKey(x.Key))) continue; double a = all.Max(x => x.Value) - all.Min(x => x.Value), b = all.Max(x => after.used[x.Key]) - all.Min(x => after.used[x.Key]); if (b - a > kUneven) return $"a plain pull made {g.Key} differ by {N(b)} m, before {N(a)} m"; }
            return null;
        }

        /// <summary>Whether pulls got slower the longer it went on: the middle one of the second half against that of the first. Null when it did not, or with too few.</summary>
        public string Slower() { int half = m_Pulls.Count / 2; if (half < 3) return null; Func<IEnumerable<double>, double> middle = l => { var s = l.OrderBy(x => x).ToList(); return s[s.Count / 2]; }; double a = middle(m_Pulls.Take(half)), b = middle(m_Pulls.Skip(half)); return b > 0.4 && b > a * 2 ? $"a pull took {N(a)} s in the first half and {N(b)} s in the second" : null; }
        public string Pulls => m_Pulls.Count == 0 ? "no pulls" : $"{m_Pulls.Count} pulls, the longest wait {N(m_Pulls.Max())} s";

        /// <summary>How many metres the ramps of two shapes lie apart on average, each seen from its own middle. The highways and roads don't count, because their ends follow the land.</summary>
        public static double Off(Drawn x, Drawn y)
        {
            Func<Drawn, List<V>> run = d => d.roads.Where(r => !Pointed.Highway(r.track) && !r.track.StartsWith("road", StringComparison.Ordinal)).SelectMany(r => { var k = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); int n = 1 + (int)((r.curve[3].Flat - r.curve[0].Flat).Length / 15); return Enumerable.Range(0, n + 1).Select(i => k.At(i / (double)n).Flat - d.aim.at); }).ToList();
            var a = run(x); var b = run(y); if (a.Count == 0 || b.Count == 0) return a.Count == b.Count ? 0 : 1e6; return Math.Max(a.Average(p => b.Min(q => (p - q).Length)), b.Average(p => a.Min(q => (p - q).Length)));
        }
    }
}
