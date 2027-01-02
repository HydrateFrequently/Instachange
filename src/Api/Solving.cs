using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>From a question to its answer, beside the game. See docs/interface.md.</summary>
    internal static class Solving
    {
        /// <summary>The game, once the mod is loaded.</summary>
        internal static volatile IGame game;
        internal static Action<string> warn = m => { };

        internal const int kPlans = 5; private const int kFirst = 100, kShow = 300; // ms between looks for a plan until there is one, and then for a better one
        /// <summary>One search uses half of the processors, so there is never a second one beside it.</summary>
        private static readonly SemaphoreSlim s_One = new SemaphoreSlim(1, 1);

        /// <summary>What the question whose turn it is does now, and since when. An answer that takes far longer than its seconds allow is told in the log with this, because outside the game none does (owner's recording, 27 December 2026: 27 seconds instead of 8).</summary>
        private static string s_Doing = "nothing"; private static readonly Stopwatch s_Since = Stopwatch.StartNew(); private static string s_Before = "";
        private static void Doing(string what) { lock (s_Since) { string took = FormattableString.Invariant($"{s_Doing} {s_Since.Elapsed.TotalSeconds:0.00} s"); s_Before = s_Doing == "nothing" ? "" : s_Before + took + ", "; s_Doing = what; s_Since.Restart(); } }
        /// <summary>The steps of the question whose turn it is, each with its seconds, the one it is at last.</summary>
        internal static string Steps { get { lock (s_Since) return s_Before + FormattableString.Invariant($"{s_Doing} {s_Since.Elapsed.TotalSeconds:0.00} s"); } }

        /// <summary>Follows one question from its beginning to its answer, for the recordings of a test build. See Watch.</summary>
        internal interface IAsked : IWatch { /// <summary>This is over now.</summary>
            void Over(string step); /// <summary>The place as it was read: its middle, and the land as the solver knows it from there.</summary>
            void Stands(V middle, Func<V, double> land); void Answered(JObject answer); }
        /// <summary>Gives the one who follows a question, or null. open: it asks for a shape on level land where nothing stands. Null in a build for players.</summary>
        internal static Func<string, bool, IAsked> watch;
        private static IAsked Followed(string question, bool open) { try { return watch?.Invoke(question, open); } catch (Exception e) { Warn("solver, recording: " + e); return null; } }

        private static volatile CancellationTokenSource s_Marking;

        public static async Task<string> Answer(string question, Action<string> better, CancellationToken stop)
        {
            try { return Text(await Ask(question, better, stop).ConfigureAwait(false)); }
            catch (Exception e)
            {
                if (e is Refusal r) return Text(Problems(new[] { r }));
                Warn("solver: " + e); return Text(Problems(new[] { new Refusal("fault", $"{Name.kShown} failed on this question, which is a fault of the mod: {e.GetType().Name}, {e.Message}") }));
            }
        }

        /// <summary>
        /// For the player's own panel: the shape of a square for these lanes, this angle and these settings, in the open on level land with nothing in the way, or null when it doesn't fit even there. icon: the shape on its
        /// icon (see Preset.shape). The search begins there, because from the few sizes that make a square it can end at quite another shape. later: marks of the settings go on beside it.
        /// </summary>
        internal static async Task<JObject> Open(string question, JObject icon, CancellationToken stop, bool later = false, Preset start = null)
        {
            if (start != null)
            {
                // The smallest shape with other lanes, at another angle or with a size that the player has set. That can be smaller than what is near to the icon, but the search misses it now and then.
                var near = icon == null ? null : await Open(question, icon, stop, later).ConfigureAwait(false); var small = JObject.Parse(question); start.Smallest(small); small["seconds"] = near == null ? kSmall : kSmaller; var least = await Best(small, stop, later).ConfigureAwait(false);
                Func<JObject, double> across = x => (double)x["across_m"] + ((bool)x["steeper"] ? 1e5 : 0); return near == null || least != null && across(least) < across(near) * 0.98 ? least ?? near : near;
            }
            var q = JObject.Parse(question); q["nearest"] = false; icon = SpiralShapes.On(q, icon); if (icon == null) return await Best(q, stop, later).ConfigureAwait(false);
            var bare = (JObject)icon.DeepClone(); bare.Remove("right_turns"); var loose = (JObject)bare.DeepClone(); loose.Remove("swapped");
            // The right turns often keep the shape best, but not at every angle. Then all sizes may change, and more at last, because small ones like a swing need it where the crossing is slanted.
            foreach (var next in new[] { Near(q, icon, true), Near(q, bare, true), Near(q, icon, false), Near(q, loose, false, kFar) }) { next["nearest"] = false; next["seconds"] = 2; var r = await Best(next, stop, later).ConfigureAwait(false); if (r != null) return r; }
            q["seconds"] = 3; var last = await Best(q, stop, later).ConfigureAwait(false); return last != null && Alike(q, icon, last) ? last : null;
        }

        /// <summary>So long it looks for the smallest shape, and so long when it has one already that is nearly as small: the player waits for it.</summary>
        private const double kSmall = 1.5, kSmaller = 0.4;

        private static async Task<JObject> Best(JObject question, CancellationToken stop, bool later)
        {
            JObject r = null; try { r = (JObject)(await Ask(Text(question), null, stop, true, later).ConfigureAwait(false))["plans"]?.FirstOrDefault(); }
            catch (Refusal) { } // the question for the place itself says why
            stop.ThrowIfCancellationRequested(); return r;
        }

        /// <summary>Whether a plan has no size that lies far from that of the icon, except those that the question gives.</summary>
        private static bool Alike(JObject question, JObject icon, JObject plan)
        {
            var knobs = Solver.Find((string)plan["type"]).knobs; var used = (JObject)plan["settings_used"]; var given = (JObject)question["settings"];
            return ((JObject)icon["settings_used"]).Properties().All(x => { var k = given[x.Name] != null || used[x.Name] == null ? null : knobs.FirstOrDefault(y => y.name == x.Name); return k == null || Math.Abs((double)used[x.Name] - (double)x.Value) <= (k.whole || k.preset ? 0.001 : Give(k, (double)x.Value, kFar) + 0.1); });
        }

        private static double Give(Knob k, double value, double part) => part * Math.Max(Math.Abs(value), (k.to - k.from) / 4);

        /// <summary>A plan as Near takes it: only what makes its shape.</summary>
        internal static JObject Shape(Drawn d) { var o = new JObject { ["type"] = d.type, ["settings_used"] = JObject.FromObject(d.used) }; if (d.swapped != null) o["swapped"] = new JArray(d.swapped); if (d.turns != null) o["right_turns"] = d.turns; return o; }

        /// <summary>
        /// A question that keeps to the shape of a plan: each size that the question leaves open stays as near to that of the plan as it can and never goes far from it, numbers without steps between stay as they are, and
        /// bridges and right turns begin as they are there. one: only one of the sizes changes, or none.
        /// </summary>
        internal static JObject Near(JObject question, JObject plan, bool one, double give = kGive)
        {
            var q = (JObject)question.DeepClone(); var s = (JObject)q["settings"]; var recipe = Solver.Find((string)plan["type"]); if (recipe == null || s == null) return q;
            foreach (var x in ((JObject)plan["settings_used"]).Properties())
            {
                var k = s[x.Name] != null ? null : recipe.knobs.FirstOrDefault(y => y.name == x.Name); if (k == null) continue; double v = (double)x.Value;
                double by = Give(k, v, give); s[x.Name] = k.whole || k.preset && k.name != Spiral.kRadius /* on other highways the circles of the square may have no room at all */ ? (JToken)v : new JArray(Math.Max(Math.Min(v, k.least), v - by), v, Math.Min(Math.Max(v, k.to), v + by));
            }
            foreach (string part in new[] { "swapped", "right_turns" }) if (q[part] == null && plan[part] != null && plan[part].HasValues) q[part] = plan[part].DeepClone();
            q["hurry"] = true; if (one) { q["first_fit"] = true; q["nearest"] = false; } return q;
        }

        /// <summary>By which part of its value a size may change. With more a Turbine or flyovers find room on steep land too, but as quite another shape, and there nothing fits instead (owner, 27 December 2026).</summary>
        private const double kGive = 0.5;
        /// <summary>The same for the shape of a square at another angle, with other lanes or settings than on its icon.</summary>
        private const double kFar = 1;

        /// <summary>The city as if nothing stood there and all land were level.</summary>
        private sealed class Meadow : ICity
        {
            private readonly ICity m_City; public Meadow(ICity city) { m_City = city; }
            public int Number => m_City.Number; public bool Left => m_City.Left; public bool Alive(Id id) => m_City.Alive(id); public Segment Segment(Id id) => m_City.Segment(id); public Node Node(Id id) => m_City.Node(id);
            public List<Segment> Near(V from, V to) => new List<Segment>(); public List<Curved> Wires(V from, V to) => new List<Curved>(); public List<Curved> Buried(V from, V to) => new List<Curved>(); public double Ground(V p) => 500; public double? Water(V p) => null;
            public IReadOnlyList<RoadType> Roads => m_City.Roads; public RoadType Named(string name, out bool locked) => m_City.Named(name, out locked); public TurnFlags Turns => m_City.Turns;
        }

        private static string Text(JObject o) => o.ToString(Formatting.None);
        private static void Warn(string m) { try { warn(m); } catch (Exception) { } }

        private static async Task<JObject> Ask(string question, Action<string> better, CancellationToken stop, bool open = false, bool later = false)
        {
            var q = Question.Read(question);
            if (q.problems.Count > 0)
            {
                // The city may show more that is wrong. It says it now, without waiting for a search of somebody else.
                try { await Read(city => Place.Read(q, city)).ConfigureAwait(false); }
                catch (Refusal e) { q.problems.Add(e); }
                catch (Exception e) { Warn("solver, a question with mistakes: " + e); } // those that are known already are the answer
                return Problems(q.problems);
            }
            if (!later) s_Marking?.Cancel(); // the marks of the player's panel make way for a question
            var follows = Followed(question, open); JObject answer = null;
            try { await s_One.WaitAsync(stop).ConfigureAwait(false); } catch (OperationCanceledException) { follows?.Answered(null); return Plans(new JObject[0], true); }
            try
            {
                follows?.Over("waited"); Doing("reads the city"); var place = await Read(city => Place.Read(q, open ? new Meadow(city) : city)).ConfigureAwait(false); Doing("searches"); follows?.Over("read"); if (follows != null) { Watch.now.Value = follows; if (place != null) follows.Stands(place.origin, place.site.land); }
                if (place == null) return answer = Problems(q.problems); if (!place.changes || q.goesOn || !q.either) { answer = await Solve(q, place, better, stop).ConfigureAwait(false); if (place.changes && !q.goesOn) answer["changes"] = true; return answer; }
                // First the road as far as it stays the same, so that no more of it is rebuilt than has to be, and only where nothing fits also what it goes on as.
                bool nearest = q.nearest; q.nearest = false; answer = await Solve(q, place, better, stop).ConfigureAwait(false); q.nearest = nearest; if (((JArray)answer["plans"]).Count > 0 || stop.IsCancellationRequested) return answer;
                q.goesOn = true; place = await Read(city => Place.Read(q, open ? new Meadow(city) : city)).ConfigureAwait(false); return answer = place == null ? Problems(q.problems) : await Solve(q, place, better, stop).ConfigureAwait(false);
            }
            finally { Doing("nothing"); s_One.Release(); follows?.Answered(answer); }
        }

        /// <summary>The place of a question that has all sizes, with the road followed as far as its answer had it: see Mainline.goesOn.</summary>
        private static async Task<Place> Whole(Question q)
        {
            var place = await Read(city => Place.Read(q, city)).ConfigureAwait(false); if (place == null || !place.changes || q.goesOn || !q.either) return place; var recipe = Solver.Types(place.joins, place.type).FirstOrDefault(); if (recipe == null) return place;
            if (await Task.Run(() => { var site = Solver.Way(place.site, recipe); var p = site == null ? null : Solver.Run(site, recipe).Best; return p != null && Finished.Of(place, recipe, p, false).why == null; }).ConfigureAwait(false)) return place;
            q.goesOn = true; return await Read(city => Place.Read(q, city)).ConfigureAwait(false);
        }
        private static Task<T> Read<T>(Func<ICity, T> f) => (game ?? throw new Refusal("no_city", Name.kShown + " is not loaded yet, or no city is.")).Read(f);

        private static async Task<JObject> Solve(Question q, Place place, Action<string> better, CancellationToken stop)
        {
            var watch = Stopwatch.StartNew(); bool cut = false; string text = q.diagnostics ? Case.Write(place.site, q.type ?? "", Place.kCell, Place.kReach) : null;
            Func<bool> enough = () => { if (!stop.IsCancellationRequested && watch.Elapsed.TotalSeconds <= q.seconds) return false; Volatile.Write(ref cut, true); return true; }; // only asked while there is more to try
            var done = new Dictionary<Plan, Finished>(); Plan newest = null, shown = null;
            Func<Recipe, Plan, Finished> finish = (r, p) => { if (done.TryGetValue(p, out var f)) return f; Solver.Smoother(p, r, copy => Finished.Of(place, r, copy, false).why == null); return done[p] = Finished.Of(place, r, p, q.diagnostics); };
            Func<Task<List<KeyValuePair<Recipe, Answer>>>, Func<JObject, JObject>, Task> watching = async (solving, as1) =>
            {
                while (better != null && await Task.WhenAny(solving, Task.Delay(shown == null ? kFirst : kShow)).ConfigureAwait(false) != solving)
                {
                    var p = Volatile.Read(ref newest); if (p == null || p == shown || stop.IsCancellationRequested) continue;
                    shown = p;
                    try { var f = finish(Solver.Find(p.type), p); if (f.why == null) better(Text(as1(f.json))); }
                    catch (Exception e) { Warn("solver, a better plan: " + e); } // the search goes on, whatever happens to a plan on the way
                }
            };
            var usual = Task.Run(() => Solver.Choose(place.site, place.joins, place.type, p => Volatile.Write(ref newest, p), enough)); await watching(usual, x => Plans(new[] { x }, false)).ConfigureAwait(false);
            var found = await usual.ConfigureAwait(false); var follows = Watch.now.Value as IAsked; follows?.Over("searched");
            foreach (var f in found) if (f.Value.fault != null) Warn($"solver, {f.Key.name}, tries left out: {f.Value.fault}");
            var faults = new HashSet<string>(found.Where(f => f.Value.fault != null).Select(f => f.Key.name)); var refused = new Dictionary<string, JObject>();
            foreach (var f in found.Where(f => f.Value.Best == null && f.Value.Why != null)) refused[f.Key.name] = Refused(f.Key.name, f.Value.Why.StartsWith(f.Key.name + " takes angles from ", StringComparison.Ordinal) ? place.Angle(f.Key) ?? f.Value.Why : f.Value.Why);

            Doing("makes roads");
            // The best of each type first, then the second choices.
            var fits = new List<KeyValuePair<string, Finished>>();
            foreach (var x in found.SelectMany(f => f.Value.plans.Select((p, i) => new { recipe = f.Key, plan = p, i })).OrderBy(x => x.i).ThenBy(x => x.plan.score).ToList())
            {
                if (fits.Count == kPlans) break;
                Finished f;
                try { f = finish(x.recipe, x.plan); }
                catch (Exception e) { Warn($"solver, {x.recipe.name} as roads: {e}"); faults.Add(x.recipe.name); if (!refused.ContainsKey(x.recipe.name)) refused[x.recipe.name] = Refused(x.recipe.name, "a fault of the mod on this place"); continue; }
                if (f.why == null) fits.Add(new KeyValuePair<string, Finished>(x.recipe.name, f)); else if (!refused.ContainsKey(x.recipe.name)) refused[x.recipe.name] = Refused(x.recipe.name, f.why);
            }
            // The player goes on while this searches.
            var gone = fits.SelectMany(f => f.Value.needs).Distinct().ToList();
            var missing = new HashSet<Id>(await Read(city => city.Number == place.city ? gone.Where(e => !city.Alive(e)).ToList() : throw new Refusal("no_city", "Another city was loaded meanwhile.")).ConfigureAwait(false));
            foreach (var f in fits.ToList())
                if (f.Value.needs.Any(missing.Contains)) { fits.Remove(f); refused[f.Key] = Refused(f.Key, "the highway changed meanwhile: ask again", "place"); }
            foreach (var f in fits) refused.Remove(f.Key);
            var answer = Plans(fits.Select(f => f.Value.json), Volatile.Read(ref cut)); answer["refused"] = new JArray(refused.Values); answer["faults"] = new JArray(faults);
            if (text != null) answer["case"] = text; follows?.Over("roads");
            if (!q.nearest || fits.Count > 0 || stop.IsCancellationRequested) return answer;

            // Nothing fits, but the player wants to see what comes nearest, and to change it until it does.
            Doing("looks for the nearest"); newest = shown = null; watch.Restart(); double most = Math.Max(1, q.seconds / 2); Func<JObject, JObject> near = x => { var o = Plans(new JObject[0], false); o["nearest"] = x; return o; };
            var closest = Task.Run(() => Solver.Closest(place.site, place.joins, place.type, p => Volatile.Write(ref newest, p), () => stop.IsCancellationRequested || watch.Elapsed.TotalSeconds > most, () => stop.IsCancellationRequested)); await watching(closest, near).ConfigureAwait(false);
            foreach (var x in (await closest.ConfigureAwait(false)).SelectMany(f => f.Value.plans.Select(p => new { recipe = f.Key, plan = p })).OrderBy(x => x.plan.score).Take(3 * kPlans).ToList())
            {
                Finished f; try { f = finish(x.recipe, x.plan); } catch (Exception e) { Warn($"solver, {x.recipe.name} as roads, with faults: {e}"); continue; }
                if (f.why == null) { answer["nearest"] = f.json; break; }
            }
            return answer;
        }

        /// <summary>
        /// For the player's own panel: how far each setting can go while all others keep their values (see Reach). The question has to give every size of its type.
        /// seen: a setting with its least and most, as soon as they are known, on another thread. It ends early when the question itself does not fit.
        /// </summary>
        internal static async Task Marks(string question, IReadOnlyList<Row> rows, Action<string, double, double> seen, CancellationToken stop)
        {
            var q = Question.Read(question); if (q.problems.Count > 0) return;
            var own = CancellationTokenSource.CreateLinkedTokenSource(stop); stop = own.Token; s_Marking = own;
            try { await s_One.WaitAsync(stop).ConfigureAwait(false); } catch (OperationCanceledException) { return; }
            try
            {
                var place = await Whole(q).ConfigureAwait(false); var recipe = place == null ? null : Solver.Types(place.joins, place.type).FirstOrDefault(); if (recipe == null) return;
                bool joins = place.old.Count > 0 || place.meets.Count > 0 || place.stumps.Count > 0; // on free land every plan goes with the roads that are there
                Func<Plan, bool> suits = p => !joins || Finished.Of(place, recipe, p, false).why == null;
                Doing("looks how far the settings go"); await Task.Run(() =>
                {
                    var site = Solver.Way(place.site, recipe); if (site == null) return;
                    Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(rows, System.Collections.Concurrent.EnumerablePartitionerOptions.NoBuffering), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, r =>
                    {
                        if (stop.IsCancellationRequested) return; var ends = Reach.Of(site, recipe, r.name, r.usual, r.least, r.most, r.step, suits, () => stop.IsCancellationRequested);
                        if (ends != null) seen(r.name, ends[0], ends[1]);
                    });
                }).ConfigureAwait(false);
            }
            finally { Doing("nothing"); s_One.Release(); }
        }

        /// <summary>
        /// The same plan with one setting a little lower and a little higher, where that fits: first the plan itself, then up to two others. question: with all
        /// sizes given. It takes some looks only, so it does not wait for a search and ends none.
        /// </summary>
        internal static async Task<List<JObject>> Beside(string question, Row row, CancellationToken stop)
        {
            var r = new List<JObject>(); var q = Question.Read(question); if (q.problems.Count > 0) return r;
            var place = await Whole(q).ConfigureAwait(false); var recipe = place == null ? null : Solver.Types(place.joins, place.type).FirstOrDefault(); if (recipe == null) return r;
            return await Task.Run(() =>
            {
                var site = Solver.Way(place.site, recipe); if (site == null) return r; Func<Site, JObject> make = s => { var p = s == null || stop.IsCancellationRequested ? null : Solver.Run(s, recipe).Best; if (p == null) return null; var f = Finished.Of(place, recipe, p, false); return f.why == null ? f.json : null; };
                var now = make(site); if (now == null) return r; r.Add(now);
                double far = row.toggle ? 1 : Math.Max(row.step, (row.most - row.least) * 0.08);
                foreach (int way in new[] { -1, 1 })
                    foreach (double by in new[] { far, far / 4, row.step }.Where(x => x >= row.step).Distinct())
                    {
                        double v = Math.Round(row.usual + way * by, 3); if (v < row.least || v > row.most) continue;
                        var other = make(site.With(row.name, v)); if (other != null) { r.Add(other); break; }
                    }
                return r;
            }).ConfigureAwait(false);
        }

        /// <summary>Where the roads run for a question with all sizes given, each by its name, seen from above: see Solver.Sketch. It does not wait for a search and ends none. Null when it can't be drawn.</summary>
        internal static async Task<Dictionary<string, V[]>> Sketch(string question)
        {
            var q = Question.Read(question); if (q.problems.Count > 0) return null; var place = await Whole(q).ConfigureAwait(false); var recipe = place == null ? null : Solver.Types(place.joins, place.type).FirstOrDefault(); if (recipe == null) return null;
            return Solver.Sketch(place.site, recipe)?.ToDictionary(x => x.Key, x => x.Value.Select(v => v + place.origin).ToArray());
        }

        private static JObject Plans(IEnumerable<JObject> plans, bool stopped)
        {
            var l = new JArray(plans); return new JObject { ["ok"] = l.Count > 0, ["stopped"] = stopped, ["plans"] = l, ["refused"] = new JArray(), ["faults"] = new JArray() };
        }

        private static JObject Problems(IEnumerable<Refusal> problems)
        {
            var o = Plans(new JObject[0], false); var said = new HashSet<string>(); var l = new JArray();
            foreach (var p in problems) if (said.Add(p.Message)) l.Add(new JObject { ["code"] = p.code, ["text"] = p.Message });
            o["problems"] = l; return o;
        }

        private static JObject Refused(string type, string why, string code = null)
        {
            var o = new JObject { ["type"] = type, ["code"] = code ?? Code(why), ["text"] = why }; double metres = Solver.Miss(why); if (metres > 0) o["missing_m"] = (int)metres; return o;
        }

        /// <summary>The kind of a reason, from the sentence that the solver gives.</summary>
        internal static string Code(string why)
        {
            if (why.Contains("a fault of the mod")) return "fault";
            if (why.Contains("outside the given area")) return "outside";
            if (Solver.Miss(why) > 0 || why.Contains("too short") || why.Contains("not free for long enough") || why.Contains("to be longer") || why.StartsWith("its leg is ", StringComparison.Ordinal)) return "too_short";
            if (why.Contains("too steep") || why.Contains("no room to climb") || why.Contains("m above the ground") || Regex.IsMatch(why, @"m too (high|low)$") && why.Contains("would reach")) return "too_steep";
            if (Regex.IsMatch(why, @"\b(existing|planned) \d")) return "in_the_way";
            return why.Contains("no one-way road unlocked") ? "locked" : "no_fit";
        }
    }
}
