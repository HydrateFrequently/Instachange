using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace RampSolver
{
    /// <summary>What came out: plans from best to worst, and why the others were not possible, the most frequent reason first.</summary>
    public sealed class Answer
    {
        public readonly List<Plan> plans = new List<Plan>();
        public readonly Dictionary<string, int> refused = new Dictionary<string, int>();
        public int tried;
        /// <summary>Only found with steeper slopes than usual.</summary>
        public bool steeper;
        /// <summary>The first fault of the solver itself on one of the tries, or null. Such a try is left out, and the others go on.</summary>
        public Exception fault;
        public Plan Best => plans.FirstOrDefault();
        public string Why => refused.Count == 0 ? null : refused.OrderByDescending(r => r.Value).First().Key;
    }

    public static class Solver
    {
        private static List<Recipe> s_All;
        /// <summary>Told of the first fault of each answer: the tests fail on it.</summary>
        public static Action<string, Exception> broke;
        public static IReadOnlyList<Recipe> Recipes => s_All ?? (s_All = Crossings.All().Concat(Ends.All()).Concat(Roads.All()).Concat(Rings.All()).Concat(Spiral.All()).Select(r => { r.squarely = r.joins == "road" && s_Squarely.Any(x => r.name.StartsWith(x, StringComparison.Ordinal)); return r; }).ToList());
        private static readonly string[] s_Squarely = { "Diamond", "Half diamond", "Double roundabout", "Single point", "Diverging diamond", "Roundabout" };

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Recipe> s_Mixed = new System.Collections.Concurrent.ConcurrentDictionary<string, Recipe>();
        /// <summary>A type by its whole name, also one of those that a player mixes (see Mixed), or null. Those are not in Recipes, because nobody picks them from a list.</summary>
        public static Recipe Find(string name) => name == null ? null : Recipes.FirstOrDefault(r => r.name == name) ?? (s_Mixed.TryGetValue(name, out var m) ? m : (m = Mixed.Make(name)) == null ? null : s_Mixed.GetOrAdd(name, m));

        /// <summary>
        /// Tries every type for this kind of junction, or those whose name has the word in it, and gives each one's answer, the best first. Types that
        /// weave, leave out directions or cannot be built yet only when they were asked for. seen: the best plan so far, each time it changes.
        /// </summary>
        public static List<KeyValuePair<Recipe, Answer>> Choose(Site site, string joins, string word, Action<Plan> seen = null, Func<bool> stop = null)
        {
            Func<bool> over = () => stop != null && stop(); Func<List<KeyValuePair<Recipe, Answer>>, bool> fits = l => l.Any(f => f.Value.Best != null); var loose = site.Copy(); loose.loose = true;
            if (!site.anyTurns)
            {
                // Turns that differ are better than nothing. But where a shape is shown that fits, a pull that stops, or other sizes that give way, are better than those.
                var alike = Even(site, joins, word, seen, stop); if (!site.anew || alike.Count == 0 || fits(alike) || over()) return alike;
                var other = Even(loose, joins, word, seen, stop); return fits(other) ? other : alike;
            }
            // Out of a shape that doesn't fit itself every way counts, and whether there is one is known far sooner without asking for turns that are alike. Those are taken where they fit too.
            var took = System.Diagnostics.Stopwatch.StartNew(); var any = Even(loose, joins, word, null, stop); double most = took.Elapsed.TotalSeconds * 2 + kEven;
            if (over() || !any.Any(f => f.Value.Best != null && Crossings.Differ(f.Key.name, f.Value.Best.turns.Values))) return any;
            var strict = site; if (site.turns != null && Crossings.Differ(any[0].Key.name, site.turns.Values)) { strict = site.Copy(); strict.turns = Stay(site); strict.homes = null; }
            var even = Even(strict, joins, word, seen, () => over() || took.Elapsed.TotalSeconds > most); return fits(even) ? even : any;
        }

        /// <summary>The right turns that keep their shape whatever happens, or null.</summary>
        private static Dictionary<string, double[]> Stay(Site site) { var r = site.turns?.Where(x => site.Still(x.Key)).ToDictionary(x => x.Key, x => x.Value); return r == null || r.Count == 0 ? null : r; }

        internal const string kUneven = "right1: no room for all right turns alike";
        /// <summary>So many seconds more than for a shape with turns that differ, one with turns that are alike is looked for.</summary>
        private const double kEven = 0.3;
        private static List<KeyValuePair<Recipe, Answer>> Even(Site site, string joins, string word, Action<Plan> seen, Func<bool> stop)
        {
            // Once the change is over, right turns that can't stay where they are shown are laid like new ones, and the others make room.
            var held = Chosen(site, joins, word, seen, stop); if (site.turns == null) return held; var homes = new Dictionary<string, double[]>(site.turns); if (site.homes != null) foreach (var x in site.homes) homes[x.Key] = x.Value;
            bool fits = held.Any(f => f.Value.Best != null); if (site.moving || site.hurry || stop != null && stop() || fits && !Homes(held, homes).Any(f => f.Value.plans.Any(p => p.homes.Count > 0))) return Homes(held, homes);
            // Those that went elsewhere go back once there is room again.
            var other = site.Copy(); other.turns = fits ? homes : Stay(site); if (fits && held.Count == 1 && other.beginAt == null) other.beginAt = held[0].Value.Best.used.ToDictionary(x => x.Key, x => x.Value); var found = Chosen(other, joins, word, fits ? null : seen, stop); return Homes(found.Any(f => f.Value.Best != null) || !fits ? found : held, homes);
        }

        /// <summary>Notes with each plan the shapes that its right turns had before they went elsewhere.</summary>
        private static List<KeyValuePair<Recipe, Answer>> Homes(List<KeyValuePair<Recipe, Answer>> found, IEnumerable<KeyValuePair<string, double[]>> homes)
        {
            foreach (var p in found.SelectMany(f => f.Value.plans)) foreach (var x in homes) if (p.turns.TryGetValue(x.Key, out var now) && Enumerable.Range(0, Corner.kNumbers).Any(i => Math.Abs(now[i] - x.Value[i]) > 0.01)) p.homes[x.Key] = x.Value; return found;
        }

        private static List<KeyValuePair<Recipe, Answer>> Chosen(Site site, string joins, string word, Action<Plan> seen, Func<bool> stop)
        {
            var tight = site.Tighter(); if (tight == null) return Real(site, joins, word, seen, stop);
            if (site.atOnce) { var now = Sized(tight, joins, word, seen, stop); if (now.Any(f => f.Value.Best != null)) return now; }
            // Realistic first. For a size a short look says whether that gets small enough: a search over all of the time would leave none for the tight bends.
            var first = site; if (site.Wanted > 0 && site.tries > kGlance) { first = site.Copy(); first.tries = kGlance; }
            var real = Real(first, joins, word, first == site ? seen : null, stop); if (real.Count == 0 || stop != null && stop()) return real;
            if (real.Any(f => site.Reaches(f.Value.Best))) return first == site ? real : Real(site, joins, word, seen, stop);
            var other = Sized(tight, joins, word, seen, stop); foreach (var f in other) f.Value.steeper = true;
            return Sorted(real.Select(f => { var o = other.First(x => x.Key == f.Key); return o.Value.Best == null || f.Value.Best != null && f.Value.Best.across <= o.Value.Best.across ? f : o; }));
        }
        /// <summary>How many tries say whether realistic bends reach a size.</summary>
        private const int kGlance = 50;

        /// <summary>One look at a type with every size given, in the same order as Choose: the place as it is, with steeper slopes, and with tight bends where they are allowed. Gives the place that has a plan, or null.</summary>
        public static Site Way(Site site, Recipe recipe)
        {
            if (site.atOnce && site.Tighter() is Site now && Run(now, recipe).Best != null) return now;
            var best = Run(site, recipe).Best; var way = site; if (best == null && site.Steeper() is Site steep) { best = Run(steep, recipe).Best; way = steep; }
            if (best != null && site.Reaches(best) || !(site.Tighter() is Site tight)) return best == null ? null : way;
            return Run(tight, recipe).Best != null ? tight : best == null ? null : way;
        }

        /// <summary>The same with a road for each direction. Not for a Spiral: it has a layout of its own for one road, and parted it needed 1 km to come together again.</summary>
        private static Site Parted(Site site, string joins) => joins == Spiral.kJoins ? null : site.Parted();

        /// <summary>With tight bends, and where nothing fits, with the two directions of a two-way highway apart.</summary>
        private static List<KeyValuePair<Recipe, Answer>> Sized(Site site, string joins, string word, Action<Plan> seen, Func<bool> stop)
        {
            var whole = Once(site, joins, word, seen, stop); var parted = whole.Any(f => f.Value.Best != null) || stop != null && stop() ? null : Parted(site, joins); return parted == null ? whole : Once(parted, joins, word, seen, stop);
        }

        /// <summary>Only with bends as on real roads: the same steps.</summary>
        private static List<KeyValuePair<Recipe, Answer>> Real(Site site, string joins, string word, Action<Plan> seen, Func<bool> stop)
        {
            var whole = Slopes(site, joins, word, seen, stop); var parted = whole.Count == 0 || whole.Any(f => f.Value.Best != null) || stop != null && stop() ? null : Parted(site, joins); if (parted == null) return whole;
            var other = Slopes(parted, joins, word, seen, stop); if (other.Any(f => f.Value.Best != null)) return other;
            // On the two-way road itself posts always stand in the way of a street over it. That says nothing here: what counts is why it fits no better with its directions apart.
            foreach (var f in whole) { var why = other.First(x => x.Key == f.Key).Value.refused; if (why.Count > 0 && f.Value.refused.Keys.Any(k => k.StartsWith(Roads.kPosts, StringComparison.Ordinal))) { foreach (string k in f.Value.refused.Keys.Where(k => k.StartsWith(Roads.kPosts, StringComparison.Ordinal)).ToList()) f.Value.refused.Remove(k); foreach (var x in why) f.Value.refused[x.Key] = x.Value + (f.Value.refused.TryGetValue(x.Key, out int n) ? n : 0); } }
            return whole;
        }

        private static List<KeyValuePair<Recipe, Answer>> Slopes(Site site, string joins, string word, Action<Plan> seen, Func<bool> stop)
        {
            if (site.steep && site.Steeper() is Site now) { var found = Once(now, joins, word, seen, stop); if (found.Any(f => f.Value.Best != null)) { foreach (var f in found) f.Value.steeper = true; return found; } if (site.holds) return found; }
            if (site.steepStreet && joins == "road" && site.Steeply() is Site asWas) { var found = Once(asWas, joins, word, seen, stop); if (found.Any(f => f.Value.Best != null)) return found; }
            var usual = Once(site, joins, word, seen, stop);
            if (site.onGround && joins == "road" && !(stop != null && stop()) && !usual.Any(f => f.Value.Best != null && f.Value.Best.aloft == 0) && site.Steeply() is Site street)
            {
                Func<List<KeyValuePair<Recipe, Answer>>, int> up = l => l.Where(f => f.Value.Best != null).Select(f => f.Value.Best.aloft).DefaultIfEmpty(int.MaxValue).Min();
                var found = Once(street, joins, word, seen, stop); if (up(found) < up(usual)) return found;
            }
            var steep = usual.Count == 0 || usual.Any(f => f.Value.Best != null) || stop != null && stop() ? null : site.Steeper(); if (steep == null) return usual;
            var other = Once(steep, joins, word, seen, stop); if (other.All(f => f.Value.Best == null)) return usual;
            foreach (var f in other) f.Value.steeper = true; return other;
        }

        /// <summary>Whether a type is for such a junction: those with spokes are for a star as well.</summary>
        public static bool Suits(Recipe r, string joins) => joins == "star" ? r.spokes > 0 : r.joins == joins;

        /// <summary>The types that Choose tries for a word, or for none. "=Trumpet" is that type alone, "Trumpet" also "Trumpet, other way round".</summary>
        public static List<Recipe> Types(string joins, string word)
        {
            var all = Recipes.Where(r => Suits(r, joins)).ToList(); bool exact = !string.IsNullOrEmpty(word);
            if (exact && word[0] == '=') { var one = Find(word.Substring(1)); all.Clear(); if (one != null && Suits(one, joins)) all.Add(one); }
            else if (exact) { var same = all.Where(r => string.Equals(r.name, word, StringComparison.OrdinalIgnoreCase) || r.name.StartsWith(word + ",", StringComparison.OrdinalIgnoreCase)).ToList(); all = same.Count > 0 ? same : all.Where(r => r.name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0).ToList(); }
            else all = all.Where(r => !r.weaves && !r.named && r.missing == 0).ToList();
            all.RemoveAll(r => r.drawn); return all;
        }

        /// <summary>What breaks the rules least, for a place where Choose found nothing, in the same form. Now and then this finds a plan without faults.</summary>
        public static List<KeyValuePair<Recipe, Answer>> Closest(Site site, string joins, string word, Action<Plan> seen = null, Func<bool> stop = null, Func<bool> dropped = null)
        {
            // It breaks some rule anyway, and with turns that differ it often breaks fewer.
            site = (site.Tighter() ?? site).Copy(); site.loose = true; var whole = Once(Nearest.Of(site, dropped), joins, word, seen, stop); var parted = whole.Any(f => f.Value.Best != null) ? null : Parted(site, joins); return parted == null ? whole : Once(Nearest.Of(parted, dropped), joins, word, seen, stop);
        }

        private static List<KeyValuePair<Recipe, Answer>> Once(Site site, string joins, string word, Action<Plan> seen, Func<bool> stop)
        {
            var all = Types(joins, word); Prepare(site); var found = new List<KeyValuePair<Recipe, Answer>>(); double least = 1e9; var gate = new object();
            System.Threading.Tasks.Parallel.ForEach(all, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, r =>
            {
                var a = Run(site, r, p => { lock (gate) if (p.score < least) { least = p.score; seen?.Invoke(p); } }, stop);
                lock (gate) found.Add(new KeyValuePair<Recipe, Answer>(r, a));
            });
            return Sorted(found);
        }

        /// <summary>The best first.</summary>
        private static List<KeyValuePair<Recipe, Answer>> Sorted(IEnumerable<KeyValuePair<Recipe, Answer>> found) => found.OrderBy(f => f.Value.Best == null ? 1e9 : f.Value.Best.score).ThenBy(f => f.Key.name).ToList();

        private static void Prepare(Site site) { if (site.land != null && site.graded == null) site.graded = new Grade(site, (site.limits.layers > 0 ? Layers.kFollow : 0.6) * Math.Min(site.limits.highwaySlope, site.limits.rampSlope)).At; }

        /// <summary>Looks for the best values of one recipe. seen: each better plan as it is found, for a preview.</summary>
        public static Answer Run(Site site, Recipe recipe, Action<Plan> seen = null, Func<bool> stop = null)
        {
            var r = new Answer(); double angle = site.Angle * 180 / Math.PI;
            // At an end the angle is the one between A+ and the way in; at a crossing either direction of the second road will do.
            if (site.Star && (site.spokes.Count < 3 || site.spokes.Count > recipe.spokes)) { r.refused[recipe.spokes == 0 ? $"{recipe.name} has no spokes" : $"{recipe.name} takes 3 to {recipe.spokes} spokes, and these are {site.spokes.Count}"] = 1; return r; }
            if (recipe.joins == "end") angle = 360 - angle;
            angle %= 180; if (site.flipped) angle = 180 - angle; // as it is in the mirror
            var takes = recipe.Angles(site); double slant = Math.Max(takes[0] - angle, angle - takes[1]); string slanted = slant > 0.01 ? FormattableString.Invariant($"{recipe.name} takes angles from {takes[0]:0} to {takes[1]:0} degrees, and this is {angle:0}") : null;
            if (slanted != null && !site.lenient) { r.refused[slanted] = 1; return r; }
            if (site.limits.layers > 0 && !recipe.layers.Contains((int)site.limits.layers)) { r.refused[recipe.layers.Length == 0 ? $"{recipe.name} has no through roads that cross, so layers can only be 0" : $"{recipe.name} takes layers {string.Join(", ", recipe.layers)}, and not {site.limits.layers:0}"] = 1; return r; }
            Prepare(site); site = Sides.For(site, recipe); if (site.Star) recipe = recipe.At(site.Between(out _).Min() * 180 / Math.PI);
            var knobs = Knobs(site, recipe, out string no); if (knobs == null) { r.refused[no] = 1; return r; }
            double wanted = site.Wanted; ((site.a ?? site.spokes.FirstOrDefault(s => s.highway != null)?.highway)?.middle ?? site.spokes[0].road).At(0, out double ahead);
            var inner = site.flipped ? site.Turned() : site; // where the recipes work
            var first = new Dictionary<string, string>();
            var starts = Starts.For(recipe.name, angle, knobs, Math.Abs(site.seed - 1), site.limits.RampLanes);
            // For a size the search also begins with all sizes small, larger and large. It goes on from what came nearest.
            if (wanted > 0) starts.AddRange(new[] { 0.0, 0.25, 0.5, 0.75, 1 }.Select(x => knobs.Select(k => k.whole || !k.Grows ? k.usual : k.from + (k.to - k.from) * x).ToArray()));
            // Among all the tight sizes those of real roads are only a corner, and a small plan often has just one or two bends that are tight.
            if (wanted > 0 && site.tighter) starts.AddRange(new[] { 0.0, 0.2, 0.4 }.Select(x => knobs.Select((k, i) => k.whole || !k.Grows ? k.usual : Math.Max(k.from, Math.Min(k.to, recipe.knobs[i].least + (recipe.knobs[i].to - recipe.knobs[i].least) * x))).ToArray()));
            var wishes = Wishes(site, recipe, knobs); int[] rungs = null; if (site.firstFit && wishes != null && !site.lenient) starts.InsertRange(0, Rungs(knobs, wishes, site.onGround ? s_Far : s_Rungs, out rungs));
            var search = new Search { site = site, stop = stop, inner = inner, recipe = recipe, knobs = knobs, starts = starts, random = new Tape(site.seed), wanted = wanted, ahead = ahead, slant = slant, slanted = slanted, wishes = wishes, tries = site.tries }; var good = search.good;
            int tries = knobs.All(k => k.from >= k.to) ? 1 : site.tries; // With everything given all are the same, except that the first also looks at who passes over whom. Later ones scored better in 9 of 882 cases, by less than 1 %.
            // From a shape that is shown a shorter search will do, unless nothing fits.
            bool begins = site.beginAt != null && wishes == null && tries > kBrief, brief = begins && wanted <= 0; if (brief) { search.tries = kBrief; starts.Insert(0, knobs.Select(k => site.beginAt.TryGetValue(k.name, out double v) ? Math.Max(k.from, Math.Min(k.to, v)) : k.usual).ToArray()); }
            // A size of the whole is looked for as always, but once it is reached that is enough. A start from the shape that is shown, or fewer tries, didn't get as small.
            Func<bool> enough = () => begins && r.Best != null && r.Best.onRoads == 0 && (brief || Math.Abs(Math.Log(r.Best.across / wanted)) < kSized);
            var pass = Watch.now.Value?.Begins(site, recipe, knobs);
            if (recipe.joins == Spiral.kJoins && wanted > 0) { Winds(search, r, seen, stop, pass); pass?.Ends(r); return r; }
            int now = 0; Func<int> end = () => rungs != null ? rungs[rungs.Length - 1] : enough() ? Math.Min(tries, kBrief) : (tries > 1 && r.Best != null && r.Best.onRoads > 0 ? 2 : 1) * tries;
            using (var tasks = tries > 1 ? new Ahead<Look>(search.Try) : null) for (int n = 0; n < end() && !(stop != null && stop()) && pass?.Enough != true; n++)
            {
                if (rungs != null && r.Best != null && r.Best.onRoads == 0 && (Array.IndexOf(rungs, n) >= 0 || n == 1 && recipe.joins == Spiral.kJoins)) break; // none that comes later is as near, and a Spiral that fits as it was wished for needs no wider one: looking for it took 1 to 2.5 s each time
                var at = search.Pick(n, ref now); int flips = search.Flips(n); r.tried++;
                var b = tasks == null ? search.Try(at, flips) : tasks.Get(n, at, flips, search.After(n, now, Math.Min(end(), n + 1 + Ahead<Look>.Far))); string why = b.why; if (b.late) break;
                if (b.fault != null && r.fault == null && !site.lenient) { r.fault = b.fault; broke?.Invoke(recipe.name, b.fault); } if (b.crash != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(b.crash).Throw();
                if (why != null) { string kind = Plain(why); r.refused.TryGetValue(first.TryGetValue(kind, out string f) ? f : why, out int c); if (f != null && Miss(why) < Miss(f)) r.refused.Remove(f); else if (f != null) why = f; first[kind] = why; r.refused[why] = c + 1; pass?.Tried(at, b.why, kind, null, false); continue; }
                bool best = Keep(search, r, at, b, seen); pass?.Tried(at, null, null, b.plan, best);
            }
            if (search.wishes != null && !site.lenient && !site.asFound && r.Best != null) Back(search, r, seen, stop, pass);
            pass?.Ends(r); return r;
        }

        /// <summary>
        /// The size of a spiral hangs on one value alone, the bend of its circles, and each try lays and checks the whole of it. So this goes straight for the size: from the circles that are shown, with the shape that the
        /// search came to there, by half the metres that are missing, and then between the two that came nearest. The usual search took 30 to 120 tries and 5 to 8 s (the owner's recordings, 1 January 2027).
        /// </summary>
        private static void Winds(Search search, Answer r, Action<Plan> seen, Func<bool> stop, IPass pass)
        {
            const int kMostWinds = 9; var knobs = search.knobs; int size = Array.FindIndex(knobs, k => k.name == Spiral.kRadius), shape = Array.FindIndex(knobs, k => k.name == Spiral.kShape); var at = knobs.Select(k => k.usual).ToArray(); var begin = search.site.beginAt;
            if (begin != null) foreach (int i in new[] { size, shape }) if (begin.TryGetValue(knobs[i].name, out double was)) at[i] = i == shape ? was : Math.Max(knobs[i].from, Math.Min(knobs[i].to, was));
            double from = knobs[size].from, to = knobs[size].to, low = double.NaN, lowAt = 0, high = double.NaN, highAt = 0; bool afresh = at[shape] == 0; at[size] = Math.Round(at[size], 3);
            for (int n = 0; n < kMostWinds && !(stop != null && stop()); n++)
            {
                var b = search.Try(at.ToArray(), search.Flips(n)); if (b.late) break; r.tried++; double x = at[size], next, had = at[shape];
                if (b.fault != null && r.fault == null && !search.site.lenient) { r.fault = b.fault; broke?.Invoke(search.recipe.name, b.fault); } if (b.crash != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(b.crash).Throw();
                if (b.why != null)
                {
                    r.refused.TryGetValue(b.why, out int c); r.refused[b.why] = c + 1; pass?.Tried(at, b.why, Plain(b.why), null, false);
                    if (!afresh) { afresh = true; at[shape] = 0; continue; } if (from >= to) break; next = !double.IsNaN(low) ? (low + x) / 2 : !double.IsNaN(high) ? (high + x) / 2 : x + (to - from) / 8; // wider circles leave more room
                }
                else
                {
                    bool best = Keep(search, r, at.ToArray(), b, seen); pass?.Tried(at, null, null, b.plan, best); double across = b.plan.across; if (Math.Abs(Math.Log(across / search.wanted)) < kSized && b.bad == 0 || from >= to) break; if (b.plan.lies.TryGetValue(Spiral.kShape, out double came)) at[shape] = came;
                    if (across < search.wanted) { if (double.IsNaN(low) || x > low) { low = x; lowAt = across; } } else if (double.IsNaN(high) || x < high) { high = x; highAt = across; }
                    if (!double.IsNaN(low) && !double.IsNaN(high)) { if (high - low < 1) break; double part = (search.wanted - lowAt) / Math.Max(1, highAt - lowAt); next = low + (high - low) * Math.Max(0.15, Math.Min(0.85, part)); }
                    else next = x + (search.wanted - across) / 2;
                }
                next = Math.Round(Math.Max(from, Math.Min(to, next)), 3); if (Math.Abs(next - x) < 0.01) { if (had == 0) break; at[shape] = 0; low = high = double.NaN; } at[size] = next; // at the end of its range another shape can still be smaller
            }
        }

        /// <summary>
        /// Where the roads of one type run with the sizes that are given, seen from above, or null when not even that can be drawn. Nothing is checked and there are no heights, so it takes only
        /// some milliseconds, and it can lie where nothing fits: it shows what is asked for. Each road by its name, in the coordinates of the site. A highway goes on further than it is built.
        /// </summary>
        public static Dictionary<string, V[]> Sketch(Site site, Recipe recipe)
        {
            if (site.tight && site.Tighter() is Site tighter) site = tighter; site = Sides.For(site, recipe); if (recipe.squarely) site = Warp.Laid(site); if (site.Star) recipe = recipe.At(site.Between(out _).Min() * 180 / Math.PI); var knobs = Knobs(site, recipe, out _); if (knobs == null) return null;
            Func<string, double> get = name => { int one = name.IndexOf('@'); if (one >= 0 && site.given.TryGetValue(name, out var own)) return own[own.Length == 3 ? 1 : 0]; string all = one < 0 ? name : name.Substring(0, one); return knobs.First(k => k.name == all).usual; };
            var inner = site.flipped ? site.Turned() : site; var plan = recipe.build(inner, get).plan; if (plan == null) { inner = Nearest.Tight(inner); inner.turns = null; inner.moving = false; plan = recipe.build(inner, get).plan; }
            if (plan != null) { if (site.flipped) plan = plan.Flipped(); Warp.Of(site)?.Bend(plan); Sides.Lay(site, plan); return plan.tracks.Where(t => t.kind != Kind.Fixed).ToDictionary(t => t.name, t => t.p.Where((_, i) => i % 2 == 0 || i == t.Count - 1).ToArray()); }
            // The roads go on from there whatever the ramps do.
            var r = new Dictionary<string, V[]>(); site = Warp.Laid(site, true); foreach (var h in new[] { site.a, site.b }) if (h != null) foreach (int side in new[] { 1, -1 }) r[h.middle.name + (side > 0 ? "+" : "-")] = h.middle.Beside("", side * h.gap / 2, false).p; if (site.road != null) r["road"] = site.road.p; return r;
        }

        /// <summary>Takes in a try that fits. True when it is the best so far.</summary>
        private static bool Keep(Search search, Answer r, double[] at, Look b, Action<Plan> seen)
        {
            var good = search.good; var knobs = search.knobs;
            // A post on a road is refused by the game: any plan without one is better, and the search goes on for it.
            if (!search.recipe.drawn && b.plan.score < search.least) { b.plan.onRoads = b.bad; if (b.bad > 0) b.plan.score += kBad + b.bad * (search.site.onGround ? kLift : 1); if (b.corners != 0) b.plan.score += kTight * b.corners; }
            for (int i = 0; i < knobs.Length; i++) b.plan.used[knobs[i].name] = at[i];
            foreach (var x in b.plan.lies) b.plan.used[x.Key] = x.Value;
            foreach (var g in search.site.given) if (knobs.Any(k => g.Key.StartsWith(k.name + "@", StringComparison.Ordinal))) b.plan.used[g.Key] = g.Value[0];
            int place = good.FindIndex(x => x.Key > b.plan.score); good.Insert(place < 0 ? good.Count : place, new KeyValuePair<double, double[]>(b.plan.score, at));
            if (b.plan.score >= search.least) return false; if (search.site.onGround && b.plan.low && b.plan.Raised() > kRaisedFrom) b.plan.onRoads += (int)Math.Ceiling(b.plan.Raised()); // so the search goes on for one that leaves it
            Volatile.Write(ref search.least, b.plan.score); seen?.Invoke(b.plan); r.plans.Insert(0, b.plan); if (r.plans.Count > 5) r.plans.RemoveAt(5); return true;
        }

        /// <summary>There a joint or a post that the game may refuse counts as so many metres: such a shape is thrown away in the end, and the old road came to lie on top.</summary>
        private const int kRefused = 100;
        /// <summary>What a metre counts that a road which is there goes up, where the player only points at a place: more than staying near the size of the beginning (see kStay). Otherwise a short interchange that raised a highway by 11 m won over a longer one that raised it by 6.</summary>
        private const double kLift = 40;

        /// <summary>For each size that should stay near a value: the value, and one over how far the size goes. Null without any.</summary>
        private static KeyValuePair<double, double>[] Wishes(Site site, Recipe recipe, Knob[] knobs)
        {
            if (!site.given.Values.Any(g => g.Length == 3)) return null;
            return knobs.Select(k => { var own = recipe.knobs.First(x => x.name == k.name); return site.given.TryGetValue(k.name, out var g) && g.Length == 3 && own.to > own.from ? new KeyValuePair<double, double>(g[1], 1 / (own.to - own.from)) : new KeyValuePair<double, double>(k.usual, 0); }).ToArray();
        }

        /// <summary>
        /// Each size by itself a little further from its wish, all others as they were wished for, and then further and further. Often one size is what stops a change, and one that goes on finds that in a few tries.
        /// ends: the numbers of the tries before which all steps of one length are through. The first try of all has every size as it was wished for.
        /// </summary>
        private static List<double[]> Rungs(Knob[] knobs, KeyValuePair<double, double>[] wishes, double[] steps, out int[] ends)
        {
            var r = new List<double[]>(); var after = new List<int>(); var wish = knobs.Select((k, i) => wishes[i].Value > 0 ? Math.Max(k.from, Math.Min(k.to, wishes[i].Key)) : k.usual).ToArray();
            double last = 0; foreach (double part in steps)
            {
                for (int i = 0; i < knobs.Length; i++) if (wishes[i].Value > 0 && !knobs[i].whole) foreach (int way in new[] { 1, -1 }) { double v = Math.Max(knobs[i].from, Math.Min(knobs[i].to, wish[i] + way * part / wishes[i].Value)); if (Math.Abs(v - wish[i]) <= last / wishes[i].Value + 0.001) continue; var at = wish.ToArray(); at[i] = v; r.Add(at); }
                after.Add(r.Count + 1); last = part;
            }
            ends = after.ToArray(); return r;
        }
        /// <summary>How many tries are enough from a shape that is shown. With 50 the interchange gets 1 % smaller, and with 120 from anywhere 2 %, but that takes twice as long and moves the roads further.</summary>
        private const int kBrief = 30;
        /// <summary>So near the size that was asked for, as a part of it, is there.</summary>
        private const double kSized = 0.01;
        /// <summary>How long those steps are, as parts of how far a size goes.</summary>
        private static readonly double[] s_Rungs = { 0.05, 0.1, 0.17, 0.27, 0.4, 0.6 }, s_Far = { 0.05, 0.1, 0.17, 0.27, 0.4, 0.55, 0.7, 0.85, 1 };

        /// <summary>Takes the best plan back towards the values that were wished for, one size after the other, each as far as it goes. What the search moved without need is as before then.</summary>
        private static void Back(Search search, Answer r, Action<Plan> seen, Func<bool> stop, IPass pass)
        {
            for (int round = 0; round < kBack; round++)
            {
                bool any = false;
                foreach (int i in Enumerable.Range(0, search.knobs.Length).OrderByDescending(i => search.Away(search.good[0].Value, i)).ToList())
                {
                    double part = 1; var from = search.good[0].Value; if (search.Away(from, i) < kThere) continue;
                    for (int n = 0; n < kHalves && !(stop != null && stop()) && pass?.Enough != true; n++, part /= 2)
                    {
                        if (search.knobs[i].whole && n > 0) break; var at = from.ToArray(); at[i] = Math.Round(from[i] + (search.wishes[i].Key - from[i]) * part, 3); r.tried++;
                        var b = search.Try(at, 0); bool best = b.crash == null && b.fault == null && !b.late && b.why == null && Keep(search, r, at, b, seen); if (!b.late) pass?.Tried(at, b.why, b.why == null ? null : Plain(b.why), b.plan, best); if (!best) continue;
                        any = true; from = at; if (part == 1) break;
                    }
                }
                if (!any) return;
            }
        }
        private const int kBack = 3, kHalves = 5;
        /// <summary>So near a wish, as a part of how far the size goes, counts as there.</summary>
        private const double kThere = 0.002;

        /// <summary>A search as far as it has come: what its tries need to know.</summary>
        private sealed class Search
        {
            public Site site, inner;
            /// <summary>Whether to stop now, also in the middle of a try.</summary>
            public Func<bool> stop;
            public Recipe recipe;
            public Knob[] knobs;
            public List<double[]> starts;
            public Tape random;
            /// <summary>What fitted, the best first.</summary>
            public readonly List<KeyValuePair<double, double[]>> good = new List<KeyValuePair<double, double[]>>();
            public double least = 1e9, wanted, ahead, slant;
            public string slanted;
            /// <summary>How many tries lead from anywhere to close around the best.</summary>
            public int tries;
            /// <summary>See Wishes.</summary>
            public KeyValuePair<double, double>[] wishes;
            /// <summary>How far a size is from its wish, as a part of how far it goes.</summary>
            public double Away(double[] at, int i) => Math.Abs(at[i] - wishes[i].Key) * wishes[i].Value;

            /// <summary>The sizes of a try. First the usual values and those known to be good, then anywhere, and after that closer and closer around the best few so far, and at last around the best
            /// alone. A step changes only some of the values: with six or seven at once nearly every step from a good place leads to a worse one.</summary>
            public double[] Pick(int n, ref int place)
            {
                bool anywhere = good.Count == 0 || n < tries * kLook || n >= tries; double left = 1 - (double)n / tries; double[] at;
                if (n > 0 && n <= starts.Count) at = starts[n - 1];
                else if (anywhere) { at = new double[knobs.Length]; for (int i = 0; i < at.Length; i++) { var k = knobs[i]; at[i] = n == 0 ? k.usual : k.whole ? k.from + n % (int)(k.to - k.from + 1) : k.from + random.Next(ref place) * (k.to - k.from); }
                    // Near to what was wished for at first, and further away with each try.
                    if (wishes != null) { double far = Math.Min(1, (n + 1) / (tries * kLook)); for (int i = 0; i < at.Length; i++) if (wishes[i].Value > 0 && !knobs[i].whole) at[i] = wishes[i].Key + (at[i] - wishes[i].Key) * far; } }
                else
                {
                    var from = good[left < kLast ? 0 : random.Next(ref place, Math.Min(good.Count, kFew))].Value; double near = kNear * left + 0.03; at = from.ToArray(); int late = Array.FindIndex(knobs, k => k.name == Crossings.kEntries), sure = random.Next(ref place, at.Length - (late < 0 ? 0 : 1)); if (late >= 0 && sure >= late) sure++;
                    // Whether entries are shared is never looked for, and it came later than the others: without it here the types have the shapes that they had before.
                    for (int i = 0; i < at.Length; i++) if (i != late && (i == sure || random.Next(ref place) < kSome) && !knobs[i].whole) at[i] = Math.Max(knobs[i].from, Math.Min(knobs[i].to, from[i] + (random.Next(ref place) - 0.5) * 2 * near * (knobs[i].to - knobs[i].from)));
                }
                // With no more digits than the answer tells, the same sizes give the same plan again.
                return at.Select(v => Math.Round(v, 3)).ToArray();
            }
            /// <summary>Whether a try also looks at who passes over whom.</summary>
            public int Flips(int n) => good.Count == 0 && ((site.lenient ? false : n % 4 == 0) || n <= starts.Count) ? 1 : 0;
            /// <summary>The tries after one, as they will be when that one changes nothing.</summary>
            public IEnumerable<KeyValuePair<double[], int>> After(int n, int place, int end) { for (int k = n + 1; k < end; k++) yield return new KeyValuePair<double[], int>(Pick(k, ref place), Flips(k)); }

            /// <summary>One try. It runs on several threads at once, so it only reads what is outside of it.</summary>
            /// <summary>What it costs that the ramps don't bend along with a road, and so differ from each other.</summary>
            private const double kUneven = 50;
            public Look Try(double[] at, int flips)
            {
                var site = this.site; var inner = this.inner; bool curved = recipe.joins == "road" && site.bends.Any(b => b.whole), street = site.bends.Any(b => b.road == "road");
                Func<string, double> Get = name =>
                {
                    int one = name.IndexOf('@'); if (one < 0) return at[Array.FindIndex(knobs, k => k.name == name)];
                    return site.given.TryGetValue(name, out var own) ? own[0] : at[Array.FindIndex(knobs, k => k.name.Length == one && name.StartsWith(k.name, StringComparison.Ordinal))];
                };
                var l = new Look(); Pull.s_Stop = site.lenient ? null : stop; // the nearest one is all that can be drawn, so that is always finished
                try
                {
                    // Where the land bends with a leg, a post may just miss its place: then what that adds to the ramps is spread otherwise.
                    string first = null; for (int way = 0; way == 0 || way < Warp.kWays && l.why != null && site.bends.Count > 0; way++)
                    {
                        // One way more for a street, and for a highway over a street that bends as a whole: it is bent first, and the interchange laid beside it. For some types with a street that is the first one.
                        if (way == Warp.kWays - 1 && !street && !curved) break; bool all = curved && way == Warp.kWays - 1, laid = all || street && way == (recipe.squarely ? 0 : Warp.kWays - 1); site = laid ? Warp.Laid(this.site, all) : this.site; inner = !laid ? this.inner : site.flipped ? site.Turned() : site;
                        var b = recipe.build(inner, Get); string tight = b.why; if (site.lenient && b.plan == null) b = recipe.build(Nearest.Tight(inner), Get); if (site.flipped && b.plan != null) { b.plan = b.plan.Flipped(); b.plan.mirror = true; }
                        if (b.plan != null) { b.plan.type = recipe.name; b.plan.bends = street && recipe.squarely ? Math.Max(0, way - 1) : way; b.plan.legsBend = this.site.bends.Count > 0 || this.site.sides.Count > 0; if (all) b.plan.malus += kUneven; b.plan.hurry = site.hurry; b.plan.tighter = site.tighter; b.plan.order = site.swapped; if (!site.Star) foreach (var h in new[] { site.a, site.b }) if (h != null && !b.plan.legs.Any(x => x.middle.name == h.middle.name)) b.plan.legs.Add(h); if (b.plan.roadEnds.Count == 0) b.plan.roadEnds.AddRange(site.roadEnds); foreach (var s in site.sides) if (s.into != null && Sides.Is(s.end)) b.plan.sideEnds[s.end] = s.into; }
                        if (site.lenient && b.plan != null)
                        {
                            if (b.plan.faults == null) b.plan.faults = new List<Fault>(); b.plan.Note(tight, 4); b.plan.Note(slanted, 1 + slant / 5);
                            l.why = Nearest.Judge(site, recipe, b.plan, flips); if (l.why == null && b.plan.winds) b.plan.Note(Spiral.Under(site, b.plan), 6);
                        }
                        else l.why = b.why ?? Judge(site, recipe, b.plan, flips) ?? Widen.Lay(b.plan) ?? (b.plan.winds ? Spiral.Under(site, b.plan) : null);
                        if (way == 0) first = l.why; if (way == 0 || l.why == null) l.plan = b.plan; if (!street && b.plan?.warped != true && !(curved && b.plan != null)) break; // it failed before anything was bent, or has too little room: it would again
                    }
                    l.why = l.why == null ? null : first;
                }
                catch (Pull.Late) { l.late = true; l.why = "no time left"; }
                catch (Exception e) { l.fault = e; l.why = recipe.name + ": a fault of the mod on this place"; } // One type with a fault must not take the others down with it.
                finally { Pull.s_Stop = null; }
                if (l.why != null) return l;
                try
                {
                    // The size that was asked for is a wish. What comes nearest to it is best, and where it does not fit there is still a plan.
                    l.plan.across = l.plan.Across(ahead); if (wanted > 0) l.plan.score += kSize * Math.Abs(Math.Log(l.plan.across / wanted)); if (wishes != null) for (int i = 0; i < at.Length; i++) l.plan.score += kStay * Away(at, i);
                    if (site.onGround && Grounded(recipe) && l.plan.low) l.plan.score += kMetre * ((wanted > 0 ? Math.Abs(l.plan.across - wanted) : l.plan.across) + Costs(l.plan.Raised(), l.plan.OnWalls()));
                    if (!recipe.drawn && l.plan.score < Volatile.Read(ref least)) { var bits = Bits(l.plan); Count(l.plan, recipe); l.bad = ((recipe.joins == Spiral.kJoins ? Spiral.Faults(bits) : OnRoads(bits)) + l.plan.weak) * (site.onGround ? kRefused : 1) + (site.onGround ? l.plan.aloft + (l.plan.air > l.plan.AirMost || Grounded(recipe) && l.plan.TooSteep() ? kRefused : 0) /* red in the end, see Planner.Red */ : 0); l.corners = site.tighter || recipe.name.StartsWith("Single point", StringComparison.Ordinal) || recipe.name == "Diverging diamond" ? Corners.Tight(bits.bits) : 0; if (site.tighter && bits.bits.Any(x => x.off > kBeside)) l.corners += kBad / kTight; }
                }
                catch (Exception e) { l.crash = e; }
                return l;
            }
        }

        /// <summary>What a try came to: a plan, or why there is none. late: it was stopped on the way. bad and corners: posts on roads and tight corners, looked up only for a plan that was the best when it was made. crash: a fault behind all checks.</summary>
        private sealed class Look { public Plan plan; public string why; public int bad; public double corners; public bool late; public Exception fault, crash; }

        /// <summary>The name of a size for one ramp alone, such as "loop_radius@left2". Without a value of its own the ramp takes the size of all.</summary>
        public static string One(string knob, string ramp) => knob + "@" + ramp.Replace(' ', '_');

        /// <summary>Added to the score of a plan that is 2.7 times as large as was asked for. A tenth more or less then counts for more than all else.</summary>
        private const double kSize = 60;

        /// <summary>What counts for a size that is as far as it goes from where it should stay. A few parts in a hundred then count for more than all else.</summary>
        private const double kStay = 300;

        /// <summary>Of all tries: how many look anywhere, and how many at the end stay with the best. Then how far a step goes at first, how many of the values it changes, and between how many good places the search goes back and forth.</summary>
        private const double kLook = 1 / 3.0, kLast = 0.3, kNear = 0.35, kSome = 0.4;
        private const int kFew = 3;

        /// <summary>The sizes to look through: those of the type, or what was asked for. Null when that cannot be, and why.</summary>
        private static Knob[] Knobs(Site site, Recipe recipe, out string why)
        {
            why = null; var r = new List<Knob>(); Func<string, double> now = name => site.given.TryGetValue(name, out var g) ? g[g.Length - 1] : recipe.knobs.First(k => k.name == name).usual;
            foreach (var k in recipe.knobs)
            {
                if (recipe.Idle(k.name, now)) { double kept = site.given.TryGetValue(k.name, out var idle) ? idle[0] : k.usual; r.Add(new Knob(k.name, kept, kept, kept, k.about) { whole = k.whole }); continue; } // nothing to look for
                // The rules for bends count for the sizes as well.
                double floor = k.name == "loop_radius" ? site.limits.loop : k.name.EndsWith("_radius", StringComparison.Ordinal) && k.name != "ring_radius" && !k.street ? site.limits.ramp : 0; string rule = k.name == "loop_radius" ? "least_loop_radius" : "least_ramp_radius";
                bool all = k.gives && (site.given.ContainsKey(Settings.kSize) || site.limits.layers > 0 || site.limits.RampLanes > 1 || site.given.Keys.Any(n => n.StartsWith(Stack.kLevel + "@", StringComparison.Ordinal))), keeps = k.preset && !all; double usual = k.usual, from = keeps ? usual : site.tighter ? k.Tightest : all ? k.least : k.from, to = keeps ? usual : k.high > 0 && !all ? k.high : k.to;
                if (k.name == "road_over" && site.limits.layers > 0) { usual = Layers.FirstOver(site.limits.layers) ? 0 : 1; if (site.given.TryGetValue(k.name, out var o) && (o[0] > usual || o[o.Length - 1] < usual)) { why = $"road_over {o[0]:0} does not go with layers {site.limits.layers:0}: leave one of them out"; return null; } r.Add(new Knob(k.name, usual, usual, usual, k.about) { whole = true }); continue; }
                if (site.given.TryGetValue(k.name, out var g) || k.name == Crossings.kEntries && site.given.TryGetValue(Crossings.kExits, out g))
                {
                    from = g[0]; to = g[g.Length - 1]; usual = g.Length == 3 ? g[1] : (from + to) / 2;
                    if (k.whole)
                    {
                        if (from < k.least || to > k.to || from != Math.Floor(from) || to != Math.Floor(to)) { why = FormattableString.Invariant($"{recipe.name} takes {k.name} from {k.least:0} to {k.to:0}, whole numbers: {k.about}"); return null; }
                        if (g.Length != 3) usual = from;
                    }
                    if (to < floor && site.lenient) floor = 0; if (to < floor) { why = FormattableString.Invariant($"{k.name} {to:0.#} is less than {rule} {floor:0.#}: raise the first or lower the second"); return null; }
                }
                from = Math.Max(from, floor); to = Math.Max(to, from); r.Add(new Knob(k.name, from, Math.Max(from, Math.Min(to, usual)), to, k.about) { whole = k.whole, street = k.street });
            }
            return r.ToArray();
        }

        /// <summary>Added to the score of a plan with a post on a road, more than any good one has.</summary>
        private const double kBad = 100;

        /// <summary>With bends that tight one piece may not follow its line any more. From so many metres beside it on, another plan is better.</summary>
        private const double kBeside = 1.4;

        /// <summary>What a piece counts that its joints take up whole: enough that a somewhat larger plan without one is better.</summary>
        private const double kTight = 8;

        /// <summary>The pieces of a plan. Cutting it moves some of its ends, so it is done with a copy: the mirror of its mirror, as in the mirror itself some cuts fall elsewhere.</summary>
        internal static Pieces Bits(Plan plan) { var copy = plan.Flipped().Flipped(); Levels.Again(copy); return new Pieces(copy); }

        /// <summary>Fills the dips of a plan that is about to be built: see Arch. builds: whether a copy of the plan as it is then can be built. When it can't, the plan stays as it was.</summary>
        internal static void Smoother(Plan plan, Recipe recipe, Func<Plan, bool> builds)
        {
            // Only types with four levels: three flyovers and a loop keep their deepest dip whatever is tried, the ramps of a turbine pass over and under each other by turns, and the others have none.
            if (recipe.name != "Stack" && recipe.name != "Cloverstack" || plan.faults != null) return; int bad = -1; var was = Arch.Over(plan, recipe, () => OnRoads(Bits(plan)) <= bad, () => bad = OnRoads(Bits(plan)));
            if (was != null && !builds(plan.Flipped().Flipped())) foreach (var x in was) x.Key.y = x.Value;
        }

        /// <summary>How many posts would stand on a road.</summary>
        internal static int OnRoads(Pieces bits) { int n = 0; foreach (var p in PostList.Of(bits, 0)) if (p.room < 0) n++; return n; }

        /// <summary>By how many metres it did not fit, or 0. Of the same reason with other numbers the nearest miss is told: it says how much has to change.</summary>
        internal static double Miss(string why) { var m = System.Text.RegularExpressions.Regex.Match(why, @"(\d+) m too (short|little)"); return m.Success ? double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 0; }

        /// <summary>Reasons that only differ in their numbers count as one.</summary>
        internal static string Plain(string why) => System.Text.RegularExpressions.Regex.Replace(why, @"\d+(\.\d+)?", "#");

        /// <summary>Notes the joints that the game may refuse, and how far the whole stands above the land. The search does it only for plans that could become the best, so the others of an answer get it at the end:
        /// one that nobody had counted passed for one on the ground, and was taken though it stood 10 m up.</summary>
        internal static void Count(Plan p, Recipe recipe)
        {
            if (p.counted) return; p.counted = true; p.weak = recipe.joins == "road" ? (int)Math.Ceiling(Levels.Splits(p)) : 0; p.aloft = Grounded(recipe) ? (int)Math.Ceiling(Levels.Aloft(p)) : 0; p.air = Grounded(recipe) ? Levels.Aloft(p, true) : 0;
        }

        /// <summary>By how many metres an interchange with a street raises the highway that is there, or 0.</summary>
        internal static double Lifts(Plan p, Recipe recipe) { double r = Grounded(recipe) ? p.Raised() : 0; return r > kRaisedFrom ? r : 0; }

        /// <summary>Types whose lower road is to lie on the ground wherever one of its sizes allows that. See Levels.Aloft.</summary>
        internal static bool Grounded(Recipe recipe) => recipe != null && recipe.joins == "road" && !recipe.drawn;
        /// <summary>Whether that is the one with a single junction in the middle, which can have either road on top and has starts of its own.</summary>
        private static bool Single(Recipe recipe) => IsSingle(recipe.name, null);
        internal static bool IsSingle(string type, string other) => type?.TrimStart('=') == "Single point (SPUI)" || other == "Single point (SPUI)";
        /// <summary>
        /// What it counts that a road which is there is raised, in metres that the interchange may be larger instead: 25 for each metre up to 3, which is an embankment, and 1 for each metre of road that stands higher than that, on walls. Up to kRaisedFrom counts
        /// nothing, so a few decimetres never cost a longer interchange (R, 30 December 2026: "raising the whole thing up by 5-6 meters on concrete blocks looks really bad", and "that cannot entail raising the whole road").
        /// </summary>
        internal static double Costs(double raised, double walls) => raised <= kRaisedFrom ? 0 : 25 * Math.Min(raised, kBank) + walls + (walls > kWalls ? kRed : 0);
        /// <summary>Up to here an embankment, and more than this many metres of the road on walls is no way out: such a shape is red. See Planner.Red.</summary>
        internal const double kBank = 3, kWalls = 100;
        /// <summary>A shape that is red in the end counts as so many metres larger, so it never wins over a good one of any size.</summary>
        private const double kRed = 5000;
        /// <summary>So much of the score is a metre of size, where a raised road is weighed against it.</summary>
        private const double kMetre = 1.6;

        /// <summary>
        /// The heights of a Single point whose new street passes over a highway or avenue that is there, with that one exactly as high as it is. False where that has no room. Each way to it first with the usual ramps, unless the highway itself is so steep that they
        /// would hardly get away from it, and then with steeper ones. The usual heights only ever push roads up, and on a highway that falls they raised it by 6 to 24 m for hundreds of metres (R, 30 December 2026: "it does it on highways too").
        /// </summary>
        private static bool Pin(Site site, Recipe recipe, Plan p, IReadOnlyList<string> order, Func<string> climb)
        {
            if (!Grounded(recipe) || !p.low || p.real != null || p.faults != null || p.limits.layers > 0 || !p.tracks.Any(Plan.Stays) || p.tracks.Any(t => t.kind == Kind.Road && t.floor != null)) return false;
            double usual = p.limits.rampSlope, steep = p.Steepness(), more = Math.Min(kSteepest, Math.Max(kFollow, steep + kFast)); var tries = new List<double>(); if (usual - steep >= kAway - 0.005 || site.slopesGiven) tries.Add(0);
            if (!site.slopesGiven) { if (more > usual) tries.Add(more); if (p.limits.avenue && more < kAvenue) tries.Add(kAvenue); double most = Math.Min(kSteepest, steep + kAvenue); if ((site.steep || !Single(recipe)) && most > Math.Max(usual, more) + 0.001) tries.Add(most); }
            p.pinned = true; foreach (double x in tries) { p.follow = x; p.order = order; p.rough = null; string no = climb(); double split = no == null ? Levels.Splits(p) : 0; if (split > 0.01) no = FormattableString.Invariant($"split {split:0.0}"); s_Pins?.Invoke(FormattableString.Invariant($"{(x > 0 ? x : usual) * 100:0} %: {no ?? "stays"}")); if (no == null) return true; }
            // Where it has to be raised, steeper ramps raise it less: on a fall of 8 % by 6 instead of 13 m.
            p.pinned = false; p.follow = steep >= kFalls && !site.slopesGiven ? more : 0; p.order = order; p.rough = null; return false;
        }
        /// <summary>For checks: why a highway could not keep its line.</summary>
        internal static Action<string> s_Pins;
        /// <summary>How steep the ramps may be then: at least, by how much steeper than the highway with the usual ones and with these, from which fall of the highway on also where it is raised, at most, and at an avenue.</summary>
        private const double kFollow = 0.08, kAway = 0.04, kFast = 0.06, kFalls = 0.025, kSteepest = 0.12, kAvenue = 0.1;
        /// <summary>From so many metres on a highway that is there counts as raised.</summary>
        internal const double kRaisedFrom = 0.8;

        /// <summary>What a joint counts that the game would most likely refuse: more than anything a good plan has.</summary>
        internal const double kSplit = 40;

        /// <summary>Checks a plan and gives it its score, or says what is wrong with it.</summary>
        public static string Judge(Site site, Recipe recipe, Plan p, int flips)
        {
            if (p.winds) return Spiral.Judge(site, p);
            foreach (var m in p.mouths)
            {
                // A two-way highway needs a piece that goes on behind the last ramp. One in each direction gets it with its extra lane.
                if (m.host.both && m.host.kind == Kind.Main && m.host.floor == null && m.side != Side.On && Math.Min(m.station - m.host.first, m.host.Last - m.station) < kBehind && Stumps.At(p, m.host, m.station < 0 ? -1 : 1) == null) return $"{m.ramp.name} would need {m.host.name} to be longer";
                if (m.side == Side.On || m.station >= m.host.first - 1 && m.station <= m.host.Last + 1) continue; var to = Stumps.At(p, m.host, m.station < 0 ? -1 : 1);
                return to == null ? $"{m.ramp.name} would need {m.host.name} to be longer" : FormattableString.Invariant($"{m.host.name} is {Math.Max(m.host.first - m.station, m.station - m.host.Last):0} m too short for {m.ramp.name}: the interchange needs more room before the highway {to.stump.id}");
            }
            Whole.Meet(p); string both = Whole.Wrong(p) ?? Whole.Near(p); if (both != null) return both; p.Mate();
            bool weaves = p.weaves ?? recipe.weaves, back = false; var turns = p.carried.Count > 0 ? new RightTurns(p, site.moving ? site.aside : site.aside * 1.2, weaves, site.loose, site.still) : null; string why = turns?.Aside(); if (why != null) return why;
            if (p.legsBend) Warp.Measure(p); var warp = Warp.Of(site); if (warp != null) { p.warped = true; why = warp.Bend(p); if (why != null) return why; p.Mate(); why = Stumps.Short(p); if (why != null) { p.warped = false; return why; } turns = null; } why = Sides.Lay(site, p); if (why != null) return why; if (site.sides.Any(s => s.into != null)) { why = Stumps.Short(p); if (why != null) return why; } // from here on all lies where it will be
            // Whatever way they came to it: a change of a good, even shape doesn't end with an uneven one.
            Func<bool> uneven = () => site.alike && !site.loose && Crossings.Differ(recipe.name, p.turns.Values); if (uneven()) return kUneven;
            if (!weaves) { string w = Weaves(p); if (w != null) return w; }
            Func<string> climb = () => Levels.Solve(p, flips) ?? Stumps.Reached(p) ?? Spans(p); var order = p.order; bool stays = Pin(site, recipe, p, order, climb); if (!stays && site.holds) return "the highway that is there would have to be raised"; if (!stays) why = climb();
            // What stops it can be a right turn. Then the others go without them, and those find their own way between.
            if (stays) why = null; if (why != null && turns != null) { p.order = order; turns.Out(); why = climb(); back = true; } if (why != null) return why;
            if (p.Hurry()) { p.order = order; if (climb() != null) { p.sooner = null; p.order = order; why = climb(); if (why != null) return why; } }
            // A highway that is there and was raised to just where the game begins a bridge: it refuses the joints there, whatever the size (R, 30 December 2026: "more issues placing SPUIs down"). Lower isn't possible, as heights begin on the ground and go up only as far as the ramps
            // need it. So up a little more, until the whole joint is a bridge. Only when an interchange is placed, and where that has no room all stays as it was.
            if (!stays && site.firstFit && !site.moving && Single(recipe) && p.real == null && Levels.Clearable(p))
            {
                double split = Levels.Splits(p); if (split > 0) { p.clears = true; p.order = order; if (climb() != null || Levels.Splits(p) >= split - 0.01) { p.clears = false; p.order = order; why = climb(); if (why != null) return why; } }
            }
            if (p.Passes()) p.malus += Plan.kPastCost * p.tracks.Max(t => p.Past(t));
            foreach (var t in p.tracks) { double lacks = Math.Max(p.Lacks(t), p.Short(t)); if (lacks > 0) return FormattableString.Invariant($"the road that is there is {Math.Ceiling(lacks):0} m too short: it has to come down again before its next junction"); }
            if (back) { why = turns.Back(); if (why != null) return why; if (uneven()) return kUneven; p.Mate(); }
            // Rounding the heights where roads part can make a slope steeper than it was solved.
            foreach (var t in p.tracks) if (t.kind != Kind.Fixed && !t.level && !(p.pinned && Plan.Stays(t))) for (int i = 1; i < t.Count; i++) if (Math.Abs(t.y[i] - t.y[i - 1]) > p.Rise(t, i) + 0.015 * t.step) return FormattableString.Invariant($"too steep: {t.name} climbs {Math.Abs(t.y[i] - t.y[i - 1]) / t.step * 100:0.0}% at {t.p[i]}");
            if (p.legsBend) { why = Warp.Sharp(p, true); if (why != null) return why; }
            // Only where a road crosses: a turbine or stack can get hundreds of metres longer for it.
            if (recipe.joins == "road") p.malus += kSplit * Levels.Splits(p);
            double outside = Outside(site, p); if (site.mustStayInside && outside > 0) return FormattableString.Invariant($"{outside:0} m of ramps lie outside the given area");
            Rate(site, p, outside); return null;
        }

        /// <summary>How many metres of ramps lie outside the outline.</summary>
        internal static double Outside(Site site, Plan p)
        {
            double r = 0; if (site.inside != null) foreach (var t in p.Ramps) for (int i = 0; i < t.Count; i++) if (!Inside(site.inside, t.p[i])) r += t.step;
            return r;
        }

        /// <summary>Gives a plan its score: the less the better.</summary>
        internal static void Rate(Site site, Plan p, double outside)
        {
            double bends = 0, length = 0; foreach (var t in p.Ramps) { bends += t.rough; length += t.Length; }
            var size = p.Size; double tight = p.Ramps.Min(t => t.radius), high = 0;
            foreach (var t in p.Ramps) for (int i = 0; i < t.Count; i++) high += Math.Abs(t.y[i] - p.Ground(t, i)) * t.step;
            // How much further the ramps turn than from one road to the other: a ramp that swings out and back does not flow.
            double extra = p.Ramps.Sum(t => t.radius < 50 ? 0 : t.turned - Math.Abs(t.heading[t.Count - 1] - t.heading[0]));
            double lifted = !p.low ? 0 : p.tracks.Where(t => t.kind == Kind.Main).Max(t => Enumerable.Range(0, t.Count).Max(i => p.Counts(t, i) ? t.y[i] - p.Ground(t, i) : 0));
            p.score = p.malus + 0.7 * lifted + kRaised * Layers.Raised(p) + site.size * (Math.Max(size.x, size.z) / 150 + length / 2500 + outside / 100) + site.flow * (bends * 4e4 + 60 / tight + 0.5 * extra) + site.height * (p.Top / 15 + high / 40000 + (Layers.Digs(p) ? Layers.Depth(p) / 15 : 0));
        }

        /// <summary>What a metre counts that a road was lifted off the ground, when an arrow put it there.</summary>
        private const double kRaised = 0.25;

        /// <summary>On each side of a highway every exit has to come before every entry. Otherwise those who enter and those who leave cross.</summary>
        internal static string Weaves(Plan p)
        {
            foreach (var g in p.mouths.Where(m => m.host.kind == Kind.Main && m.side != Side.On).GroupBy(m => m.host.name + m.side))
            {
                var l = g.OrderBy(m => m.station).ToList();
                for (int i = 1; i < l.Count; i++)
                {
                    double d = l[i].station - l[i - 1].station;
                    if (l[i].leaves && !l[i - 1].leaves && d < p.limits.weave) return $"{l[i - 1].ramp.name} enters just before {l[i].ramp.name} leaves, so traffic weaves";
                    // Between two exits, or two entries, there has to be room for the lane of the second.
                    if (l[i].leaves == l[i - 1].leaves && d < 60) return $"{l[i - 1].ramp.name} and {l[i].ramp.name} are too close together on the highway";
                }
            }
            return null;
        }

        /// <summary>
        /// For each place of a track whether its posts can stand there: not on a road below, with its extra lanes, and not right beside it.
        /// wide: with some room to spare.
        /// </summary>
        public static bool[] Free(Plan p, Track up, bool wide) { var free = Free(p, up, out var more); return wide ? more : free; }

        /// <summary>Both at once: wide is the one with room to spare.</summary>
        internal static bool[] Free(Plan p, Track up, out bool[] wide)
        {
            var free = new bool[up.Count]; wide = new bool[up.Count]; for (int i = 0; i < free.Length; i++) free[i] = wide[i] = true; var posts = new V[up.Count][];
            foreach (var m in p.meetings)
            {
                if (m.same || m.Over != up) continue;
                var low = m.Under; int more = 1 + (int)Math.Ceiling((2 * p.limits.lane + 10 + p.limits.pillar) / up.step), a = Math.Max(0, (m.aOver ? m.ia : m.ib).Min() - more), b = Math.Min(up.Count - 1, (m.aOver ? m.ia : m.ib).Max() + more);
                var il = m.aOver ? m.ib : m.ia; int beyond = 4 + (int)Math.Ceiling(10 / low.step), from = Math.Max(0, il.Min() - beyond), to = Math.Min(low.Count - 1, il.Max() + beyond);
                for (int j = from; j <= to; j++)
                {
                    if (Layers.Covered(p, low, j)) continue;
                    double right = 0; int lanes = low.kind == Kind.Fixed ? low.lanes : p.Lanes(low, low.Station(j), out right, 5);
                    double bare = low.width / 2 + p.limits.pillar, add = Math.Max(0, lanes - low.lanes) * p.limits.lane / 2, near = bare + 0 + add, far = bare + 2 + add, sure = far * far * (1 + 1e-9); var at = right == 0 ? low.p[j] : low.Beside(low.Station(j), right, out _);
                    for (int i = a; i <= b; i++)
                    {
                        if (!free[i]) continue; // nor is there room to spare
                        foreach (var q in posts[i] ?? (posts[i] = Posts(p, up, i)))
                        {
                            double x = at.x - q.x, z = at.z - q.z, d = x * x + z * z; if (d > sure) continue;
                            d = Math.Sqrt(d); if (d < far) wide[i] = false; if (d < near) { free[i] = false; break; }
                        }
                    }
                }
            }
            return free;
        }

        /// <summary>Where the posts of a pillar stand at a place. Where a lane begins or ends the game may take those of either side: all of them.</summary>
        internal static V[] Posts(Plan p, Track up, int i)
        {
            double s = up.Station(i), back, on, off0 = p.limits.Post(up, p.Lanes(up, s + -1 * 2, out back, 5)), off1 = p.limits.Post(up, p.Lanes(up, s + 1 * 2, out on, 5)); V at = up.p[i], side = V.Right(up.heading[i]);
            if (up.beside > 0) { back = on = -up.beside; off0 = off1 = p.limits.Post(up); }
            if (off0 == off1 && back == on) return off0 == 0 ? new[] { at + side * back } : new[] { at + side * (back - off0), at + side * (back + off0) };
            var r = new List<V>(4); if (off0 == 0) r.Add(at + side * back); else { r.Add(at + side * (back - off0)); r.Add(at + side * (back + off0)); }
            for (int k = off1 == 0 ? 0 : -1; k <= 1; k += 2)
            {
                var q = at + side * (on + k * off1); bool other = true; foreach (var z in r) if (!((z - q).Length > 0.1)) { other = false; break; }
                if (other) r.Add(q);
            }
            return r.ToArray();
        }

        private const double kBehind = 30;
        /// <summary>A bridge needs a place for a pillar at least every so many metres, and none may stand on a road below.</summary>
        internal static string Spans(Plan p)
        {
            foreach (var t in p.meetings.Where(m => !m.same).Select(m => m.Over).Distinct())
            {
                var free = Free(p, t, false); var rise = Layers.Rise(p, t);
                for (int i = 0, run = 0; i < free.Length; i++)
                {
                    run = free[i] || rise[i] <= Pieces.kHigh ? 0 : run + 1; // near the ground it stands on that
                    if ((run + 1) * t.step > p.limits.bridge) return $"{t.name} has no place for a pillar over {Math.Round((run + 1) * t.step)} m at {t.p[i]}";
                }
            }
            return null;
        }

        public static bool Inside(V[] outline, V q)
        {
            bool r = false;
            for (int i = 0, j = outline.Length - 1; i < outline.Length; j = i++)
                if (outline[i].z > q.z != outline[j].z > q.z && q.x < (outline[j].x - outline[i].x) * (q.z - outline[i].z) / (outline[j].z - outline[i].z) + outline[i].x) r = !r;
            return r;
        }
    }
}
