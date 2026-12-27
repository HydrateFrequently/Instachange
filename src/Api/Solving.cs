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

        private static string Text(JObject o) => o.ToString(Formatting.None);
        private static void Warn(string m) { try { warn(m); } catch (Exception) { } }

        private static async Task<JObject> Ask(string question, Action<string> better, CancellationToken stop)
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
            s_Marking?.Cancel(); // the marks of the player's panel make way for a question
            try { await s_One.WaitAsync(stop).ConfigureAwait(false); } catch (OperationCanceledException) { return Plans(new JObject[0], true); }
            try
            {
                var place = await Read(city => Place.Read(q, city)).ConfigureAwait(false);
                return place == null ? Problems(q.problems) : await Solve(q, place, better, stop).ConfigureAwait(false);
            }
            finally { s_One.Release(); }
        }

        private static Task<T> Read<T>(Func<ICity, T> f) => (game ?? throw new Refusal("no_city", Name.kShown + " is not loaded yet, or no city is.")).Read(f);

        private static async Task<JObject> Solve(Question q, Place place, Action<string> better, CancellationToken stop)
        {
            var watch = Stopwatch.StartNew(); bool cut = false; string text = q.diagnostics ? Case.Write(place.site, q.type ?? "", Place.kCell, Place.kReach) : null;
            Func<bool> enough = () => { if (!stop.IsCancellationRequested && watch.Elapsed.TotalSeconds <= q.seconds) return false; Volatile.Write(ref cut, true); return true; }; // only asked while there is more to try
            var done = new Dictionary<Plan, Finished>(); Plan newest = null, shown = null;
            Func<Recipe, Plan, Finished> finish = (r, p) => { if (!done.TryGetValue(p, out var f)) done[p] = f = Finished.Of(place, r, p, q.diagnostics); return f; };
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
            var found = await usual.ConfigureAwait(false);
            foreach (var f in found) if (f.Value.fault != null) Warn($"solver, {f.Key.name}, tries left out: {f.Value.fault}");
            var faults = new HashSet<string>(found.Where(f => f.Value.fault != null).Select(f => f.Key.name)); var refused = new Dictionary<string, JObject>();
            foreach (var f in found.Where(f => f.Value.Best == null && f.Value.Why != null)) refused[f.Key.name] = Refused(f.Key.name, f.Value.Why.StartsWith(f.Key.name + " takes angles from ", StringComparison.Ordinal) ? place.Angle(f.Key) ?? f.Value.Why : f.Value.Why);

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
            if (text != null) answer["case"] = text;
            if (!q.nearest || fits.Count > 0 || stop.IsCancellationRequested) return answer;

            // Nothing fits, but the player wants to see what comes nearest, and to change it until it does.
            newest = shown = null; watch.Restart(); double most = Math.Max(1, q.seconds / 2); Func<JObject, JObject> near = x => { var o = Plans(new JObject[0], false); o["nearest"] = x; return o; };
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
                var place = await Read(city => Place.Read(q, city)).ConfigureAwait(false); var recipe = place == null ? null : Solver.Types(place.joins, place.type).FirstOrDefault(); if (recipe == null) return;
                bool joins = place.old.Count > 0 || place.meets.Count > 0 || place.stumps.Count > 0; // on free land every plan goes with the roads that are there
                Func<Plan, bool> suits = p => !joins || Finished.Of(place, recipe, p, false).why == null;
                await Task.Run(() =>
                {
                    var site = Solver.Way(place.site, recipe); if (site == null) return;
                    Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(rows, System.Collections.Concurrent.EnumerablePartitionerOptions.NoBuffering), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, r =>
                    {
                        if (stop.IsCancellationRequested) return; var ends = Reach.Of(site, recipe, r.name, r.usual, r.least, r.most, r.step, suits, () => stop.IsCancellationRequested);
                        if (ends != null) seen(r.name, ends[0], ends[1]);
                    });
                }).ConfigureAwait(false);
            }
            finally { s_One.Release(); }
        }

        /// <summary>
        /// The same plan with one setting a little lower and a little higher, where that fits: first the plan itself, then up to two others. question: with all
        /// sizes given. It takes some looks only, so it does not wait for a search and ends none.
        /// </summary>
        internal static async Task<List<JObject>> Beside(string question, Row row, CancellationToken stop)
        {
            var r = new List<JObject>(); var q = Question.Read(question); if (q.problems.Count > 0) return r;
            var place = await Read(city => Place.Read(q, city)).ConfigureAwait(false); var recipe = place == null ? null : Solver.Types(place.joins, place.type).FirstOrDefault(); if (recipe == null) return r;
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
            var q = Question.Read(question); if (q.problems.Count > 0) return null; var place = await Read(city => Place.Read(q, city)).ConfigureAwait(false); var recipe = place == null ? null : Solver.Types(place.joins, place.type).FirstOrDefault(); if (recipe == null) return null;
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
