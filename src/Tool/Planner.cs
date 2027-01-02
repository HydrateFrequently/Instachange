using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// Looks for plans beside the game, one question at a time. The tool starts it and asks each frame what is new; a new question ends the one before.
    /// It goes through Api, as other mods do, so both get the same answers.
    /// </summary>
    internal sealed class Planner
    {
        private sealed class Search { public JObject asked; public bool checks, kept, placing; /* see Checked */ public Aim aim; public double rotation, near; public Drawn shown; public readonly CancellationTokenSource stop = new CancellationTokenSource(); }

        private readonly object m_Lock = new object();
        private Search m_Now;
        private List<Drawn> m_New;
        private bool m_Done, m_Told;
        private Reason m_Reason;
        private Drawn m_Near;

        /// <summary>Told of each question, only to record a pull in a build with GameTest.</summary>
        public Action<JObject> Asking;
        /// <summary>Told of each step of a search, only to time them in a build with GameTest. It can come from any thread.</summary>
        public Action<string> Stepping;
        private void Step(Search s, string what) { if (!s.stop.IsCancellationRequested) Stepping?.Invoke(what); }
        /// <summary>Before each question: what else looks for something makes way.</summary>
        public Action Starting;

        public bool Busy { get { lock (m_Lock) return m_Now != null && !m_Done; } }
        /// <summary>It searches, or its last answer has not been fetched with News yet. An answer can come in the middle of a frame, after the tool has asked what is new. Whoever takes the search for over then, and has no plan, takes it for one that found nothing.</summary>
        public bool Waited { get { lock (m_Lock) return m_Now != null && !(m_Done && m_Told); } }

        /// <summary>calm: a shape is on the map already and would jump with every better one on the way, so only the last answer counts, and with shown, that shape, also those near enough to it: see Calm.s_Tries.</summary>
        /// like: the question for the shape that it has to stay near to, see Choice.Like, or null. It is solved once, and only as many of its sizes change as the land asks for.
        /// starts: for the best type, the shapes with which each type begins: whichever is found becomes as small as that.
        /// known: the question for a shape that fitted here with the same settings, see Known, or null. It is asked first, and only when it doesn't fit any more the search begins.
        /// last: the shape that fitted at the place before, or null. Where the one with which it begins has no room it is tried before all others.
        /// type: the one that is asked for, to look for something else to show where it can't be drawn with what is joined, see Aim.Instead. Null where a shape stands to go back to.
        /// longer: nobody set the length of the ramps or the size, so ramps may get longer before a road that is there is raised.
        /// placing: the place is new or a setting was changed, so one of the two roads of a Single point has to lie on the land there, see Landed. kept: the sizes are held as they were, and which road goes over with them, though nobody asked for that.
        /// lands: the shape before had a road on the land, or was red because it had none, so a pull or a change that leaves both in the air is no good either. Then the pull ends where they still lie there.
        public void Start(JObject question, Aim aim, double rotation, bool calm = false, Drawn shown = null, Preset.Shape like = null, JObject known = null, Dictionary<string, Preset.Shape> starts = null, JObject last = null, Recipe type = null, bool placing = false, bool kept = false, bool longer = false, bool lands = false)
        {
            Starting?.Invoke(); Asking?.Invoke(question); var s = new Search { asked = question, kept = kept, placing = placing, checks = placing && Checks(question) || lands && Checks(question, true), aim = aim, rotation = rotation, shown = calm && Calm.s_Like == Calm.Like.Now ? shown : null, near = Calm.s_Tries.value >= Calm.s_Tries.most ? double.MaxValue : Calm.s_Tries.value };
            lock (m_Lock) { m_Marking?.Cancel(); m_Marking = null; m_Now?.stop.Cancel(); m_Now = s; m_New = null; m_Near = null; m_Done = m_Told = false; m_Reason = null; }
            Step(s, "asked");
            lock (m_Shapes) foreach (var x in m_Shapes.Where(x => !x.Value.plan.IsCompleted && x.Key != like?.question).ToList()) { x.Value.stop.Cancel(); m_Shapes.Remove(x.Key); } // those for the panel make way
            Run(s, question, like, like == null ? null : Open(like, false), known, starts, last, type, placing, kept, longer, like != null || starts != null || calm && (shown == null || s.near <= 0));
        }

        private sealed class Opened { public Task<JObject> plan; public readonly CancellationTokenSource stop = new CancellationTokenSource(); }
        /// <summary>The shapes of squares that were looked for, by their questions. One goes on while the pointer moves, because each place needs the same one.</summary>
        private readonly Dictionary<string, Opened> m_Shapes = new Dictionary<string, Opened>();
        private const int kShapes = 200;

        private Task<JObject> Open(Preset.Shape of, bool later)
        {
            lock (m_Shapes)
            {
                if (m_Shapes.TryGetValue(of.question, out var o) && !o.plan.IsFaulted && !o.plan.IsCanceled) return o.plan; if (m_Shapes.Count >= kShapes) foreach (string x in m_Shapes.Where(x => x.Value.plan.IsCompleted).Select(x => x.Key).ToList()) m_Shapes.Remove(x);
                m_Shapes[of.question] = o = new Opened(); return o.plan = Solving.Open(of.question, of.icon, o.stop.Token, later, of.search || of.icon == null ? of.start : null);
            }
        }

        /// <summary>Looks which of these squares fit at all, one after the other, for the panel. A question of the player's ends it.</summary>
        public async void Suit(IReadOnlyList<Preset.Shape> all)
        {
            foreach (var x in all)
            {
                if (Busy) return;
                try { await Open(x, true).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }
                catch (Exception e) { Solving.warn("tool, whether a preset fits: " + e); return; }
            }
        }

        /// <summary>Whether the square fits with these settings in the open, or null while that is not known.</summary>
        public bool? Suits(Preset.Shape of) { lock (m_Shapes) return m_Shapes.TryGetValue(of.question, out var o) && o.plan.Status == TaskStatus.RanToCompletion ? o.plan.Result != null : (bool?)null; }

        public void Stop() { lock (m_Lock) { m_Marking?.Cancel(); m_Marking = null; m_Now?.stop.Cancel(); m_Now = null; m_New = null; m_Near = null; m_Done = m_Told = false; m_Reason = null; } }

        /// <summary>
        /// The answer as it is now, to have it back after other questions: a shape that doesn't fit stands only here, and would be gone after a pull that ends where it began. Null while a search goes on.
        /// </summary>
        public Action Keep()
        {
            lock (m_Lock)
            {
                if (m_Now == null || !m_Done) return null; var now = m_Now; var near = m_Near; var reason = m_Reason;
                return () => { lock (m_Lock) { m_Marking?.Cancel(); m_Marking = null; if (m_Now != now) m_Now?.stop.Cancel(); m_Now = now; m_New = null; m_Near = near; m_Reason = reason; m_Done = m_Told = true; } };
            }
        }

        private async void Run(Search s, JObject asked, Preset.Shape like, Task<JObject> shape, JObject known, Dictionary<string, Preset.Shape> starts, JObject last, Recipe type, bool placing, bool kept, bool longer, bool calm)
        {
            // The road that is there counts as far as it stays the same. Where nothing at all fits on that it is asked once more, with what it goes on as: see Mainline.goesOn.
            var first = asked; asked = (JObject)asked.DeepClone(); if (asked["goes_on"] == null) asked["goes_on"] = false; if (known != null && known["goes_on"] == null) { known = (JObject)known.DeepClone(); known["goes_on"] = false; }
            var icon = like?.icon;
            string text = null, least = null, question = asked.ToString(Formatting.None); placing &= Solver.Grounded(Solver.Find(((string)asked["type"])?.TrimStart('='))) && asked["settings"]?["layers"] == null && (bool?)asked["moving"] != true; var time = System.Diagnostics.Stopwatch.StartNew(); calm &= Calm.s_Like == Calm.Like.Now; var ask = Calm.s_Solver ?? Api.Solve; double seconds = (double?)asked["seconds"] ?? 40, most = seconds + ((bool?)asked["nearest"] == true ? Math.Max(1, seconds / 2) : 0) + kSpare;
            bool ends = (bool?)asked["goes_on"] == false; Action goOn = () => { Step(s, "the road goes on"); first = (JObject)first.DeepClone(); first["goes_on"] = true; Run(s, first, like, shape, null, starts, last, type, placing, kept, longer, calm); };
            Func<string, Action<string>, Task<string>> solve = (q, better) => InTime(ask(q, better, s.stop.Token), most - time.Elapsed.TotalSeconds);
            try
            {
                if (known != null)
                {
                    text = await solve(known.ToString(Formatting.None), null).ConfigureAwait(false); if (s.stop.IsCancellationRequested) return;
                    if (((JArray)JObject.Parse(text)["plans"]).HasValues && !(placing && (High(text) || Lifts(text)))) { if (calm || Calm.s_Like != Calm.Like.Now) Calm.Live.answer = time.Elapsed.TotalSeconds; Take(s, text, true); return; }
                }
                if (shape != null) { icon = await InTime(shape, most - time.Elapsed.TotalSeconds).ConfigureAwait(false) ?? icon; Step(s, "first shape"); if (s.stop.IsCancellationRequested) return; if (icon != null) question = Solving.Near(asked, icon, true).ToString(Formatting.None); }
                // Where nothing is there yet all begins on the land itself (Site.onLand). But the shape of the tile stays where it fits above that: at 5 of 60 places on hills it became up to twice as large (31 December 2026).
                async Task<string> tile(string had, params JObject[] others)
                {
                    if (asked["highway"] != null || (bool?)asked["on_land"] == false || icon?["across_m"] == null || like?.start == null || !((JArray)JObject.Parse(had)["plans"]).HasValues || Across(had) <= (double)icon["across_m"] + kGrown) return had;
                    var next = new[] { JObject.Parse(question) }.Concat(others).ToList(); bool top = placing && !kept && asked["settings"]?["road_over"] == null;
                    for (int i = 0; i < next.Count; i++)
                    {
                        var usual = (JObject)next[i].DeepClone(); usual["on_land"] = false; usual["nearest"] = false; string t = await solve(usual.ToString(Formatting.None), null).ConfigureAwait(false); Step(s, "like the tile"); if (s.stop.IsCancellationRequested) return had;
                        var plan = (JObject)((JArray)JObject.Parse(t)["plans"]).FirstOrDefault(); if (plan == null || Weak(t) || Across(t) >= Across(had) - kGrown) continue; if (!s.checks || !InAir(t) && !TooSteep(t)) return t;
                        // The same with the other road on top, as in Landed.
                        if (top && Solver.IsSingle((string)plan["type"], null)) { top = false; next.Insert(i + 1, Turned(asked, plan)); }
                    }
                    return had;
                }
                if ((placing || icon != null && like?.start != null) && (Over(asked, icon, kept) ?? Leaves(asked, icon, placing)) is JObject over)
                {
                    // First only shapes that leave it exactly where it is, whatever their size, and only where none has room the one that raises it least ("i'd rather it be slow and work", R, 30 December 2026).
                    bool single = Solver.IsSingle((string)over["type"], (string)icon?["type"]); over["on_ground"] = true; var still = (JObject)over.DeepClone(); still["holds_line"] = true; still["seconds"] = single ? kHolds : kOver; if (single && still["settings"]["reach"] is JArray reach && reach.Count == 3) reach[0] = Math.Min((double)reach[1], kShortest);
                    if (!single && icon != null) still["first_fit"] = true; // the size of the beginning or near it, or it is for the next question to weigh size against height
                    text = await solve(still.ToString(Formatting.None), null).ConfigureAwait(false); Step(s, "on the line"); if (s.stop.IsCancellationRequested) return;
                    // With steeper ramps, at most 10 % steeper than the road and at most 12 %, a set size or ramp length leaves it there too, where it was raised by up to 20 m before.
                    if ((!((JArray)JObject.Parse(text)["plans"]).HasValues || Weak(text)) && single && !Caution.s_Slopes.Any(n => asked["settings"][n] != null)) { still["steep"] = true; still["seconds"] = kOver; text = await solve(still.ToString(Formatting.None), null).ConfigureAwait(false); Step(s, "steeper"); if (s.stop.IsCancellationRequested) return; }
                    // More lanes leave the held ramps too short, and the old road went up by 2 to 4 m. Longer ramps leave it where it is.
                    if ((!((JArray)JObject.Parse(text)["plans"]).HasValues || Weak(text)) && kept && longer && !((JObject)over["settings"]).Properties().Any(x => x.Name.StartsWith("reach@", StringComparison.Ordinal)) && over["settings"]["reach"] is JValue held && (double)held < kLongest)
                    {
                        still.Remove("steep"); still["seconds"] = kOver; still["first_fit"] = true; still["settings"]["reach"] = new JArray((double)held, (double)held, kLongest); text = await solve(still.ToString(Formatting.None), null).ConfigureAwait(false); Step(s, "longer"); if (s.stop.IsCancellationRequested) return;
                    }
                    // Also where it only stays with a much larger interchange: then the cheaper one of the two is taken, see Solver.Costs.
                    bool none = !((JArray)JObject.Parse(text)["plans"]).HasValues || Weak(text);
                    string stood = none ? null : text; if (none || Larger(text, icon)) { over["seconds"] = kOver; text = await solve(over.ToString(Formatting.None), null).ConfigureAwait(false); Step(s, "raised least"); if (s.stop.IsCancellationRequested) return; if (stood != null && (!((JArray)JObject.Parse(text)["plans"]).HasValues || Weak(text) || High(text) || TooSteep(text) || OnWalls(text) /* red in the end, so never instead of a good one */ || Worth(stood) <= Worth(text) + kMuch /* a little smaller is no reason to move it */)) text = stood; }
                    text = await tile(text, still, over).ConfigureAwait(false); if (s.stop.IsCancellationRequested) return;
                    // Raised by more than an embankment, or not at all: then the new street passes under it in a cutting, and it keeps its height (R, 30 December 2026: "that cannot entail raising the whole road then. Terraform instead").
                    if (placing && (!((JArray)JObject.Parse(text)["plans"]).HasValues || Weak(text) || High(text) || TooSteep(text) || Walls(text) > 0) && Below(over) is JObject below)
                    {
                        string under = await solve(below.ToString(Formatting.None), null).ConfigureAwait(false); Step(s, "under it"); if (s.stop.IsCancellationRequested) return;
                        if (((JArray)JObject.Parse(under)["plans"]).HasValues && !Weak(under) && !High(under) && !TooSteep(under) && !Lifts(under)) text = under;
                    }
                    if (((JArray)JObject.Parse(text)["plans"]).HasValues && !Weak(text) && placing && (High(text) || TooSteep(text) || OnWalls(text))) least = text; // both would hang in the air: only where nothing else lies on the land
                    else if (((JArray)JObject.Parse(text)["plans"]).HasValues && !Weak(text)) { if (calm || Calm.s_Like != Calm.Like.Now) Calm.Live.answer = time.Elapsed.TotalSeconds; Take(s, text, true); return; }
                }
                text = await solve(question, calm ? (Action<string>)null : better => Take(s, better, false)).ConfigureAwait(false); Step(s, "as usual");
                // The same shape may fit here and still be refused by the game, where a highway goes onto a bridge just at a ramp. Then it goes on as if it had no room, and comes back only if nothing better is found.
                string weak = null; Action other = () => { if (icon != null && Weak(text)) { weak = weak ?? text; var o = JObject.Parse(text); o["plans"] = new JArray(); text = o.ToString(Formatting.None); } }; other();
                if (icon != null && last != null && !((JArray)JObject.Parse(text)["plans"]).HasValues && !s.stop.IsCancellationRequested) text = await solve(Solving.Near(asked, last, true).ToString(Formatting.None), null).ConfigureAwait(false); other();
                // Mostly one size alone makes the room that the land lacks, which is quick and keeps the shape best. Only where that fails all may change.
                if (icon != null && !((JArray)JObject.Parse(text)["plans"]).HasValues && !s.stop.IsCancellationRequested) { var all = Solving.Near(asked, icon, false); double left = seconds - time.Elapsed.TotalSeconds; all["seconds"] = Math.Max(0.5, like.start != null ? Math.Min(kKeepMost, left * kKeep) : left); if (like.start != null) all["nearest"] = false; text = await solve(all.ToString(Formatting.None), null).ConfigureAwait(false); other(); }
                if (like?.start != null && !s.stop.IsCancellationRequested && (icon == null || !((JArray)JObject.Parse(text)["plans"]).HasValues))
                {
                    // Nothing like the shape with which it begins has room here. Then the smallest that has, and with tight bends only where the player allows them and nothing else fits.
                    bool tight = asked["settings"][Settings.kTight] != null; var small = (JObject)asked.DeepClone(); like.start.Smallest(small); small["seconds"] = Math.Max(0.5, (seconds - time.Elapsed.TotalSeconds) * (tight ? kKeep : 0.8)); text = await solve(small.ToString(Formatting.None), null).ConfigureAwait(false);
                    if (tight && !s.stop.IsCancellationRequested && !((JArray)JObject.Parse(text)["plans"]).HasValues) { var any = (JObject)asked.DeepClone(); any["seconds"] = Math.Max(0.5, seconds - time.Elapsed.TotalSeconds); text = await solve(any.ToString(Formatting.None), null).ConfigureAwait(false); }
                    // The red one is as large as the good ones beside it, and its road ends lie where they would, so that one can still join a road there.
                    if (icon != null && (bool?)asked["nearest"] == true && !s.stop.IsCancellationRequested && !((JArray)JObject.Parse(text)["plans"]).HasValues) { var red = Solving.Near(asked, icon, false, 0); red["seconds"] = 1; string t = await solve(red.ToString(Formatting.None), null).ConfigureAwait(false); if (JObject.Parse(t)["nearest"]?.HasValues == true) text = t; }
                }
                if (weak != null && (Weak(text) || !((JArray)JObject.Parse(text)["plans"]).HasValues)) text = weak;
                if (!kept && (placing || like?.start != null) && asked["settings"]?["reach"] == null && (bool?)asked["moving"] != true && !s.stop.IsCancellationRequested && Raised(text) && Down(asked, (JObject)((JArray)JObject.Parse(text)["plans"])[0]) is JObject down)
                {
                    down["on_ground"] = true; string low = await solve(down.ToString(Formatting.None), null).ConfigureAwait(false); if (((JArray)JObject.Parse(low)["plans"]).HasValues && !Raised(low) && !Weak(low)) text = low;
                }
                // A pull, or a size after one, took the ramps so far that they no longer come down, and both roads rose by several metres. With the slopes that a new place gets there it stays on the land, or at least much lower, in the same shape. Asked anew each time and not kept: where they are not needed any more the shape has to be the one from before.
                if (!placing && like == null && asked["swapped"] != null && !s.stop.IsCancellationRequested && Solver.Grounded(Solver.Find(((string)asked["type"])?.TrimStart('='))) && Checks(asked, true) && (bool?)asked["steep"] != true && !Caution.s_Slopes.Any(n => asked["settings"]?[n] != null) && ((JArray)JObject.Parse(text)["plans"]).HasValues && InAir(text))
                {
                    var steep = (JObject)asked.DeepClone(); steep.Remove("steep_street"); steep["steep"] = true; steep["nearest"] = false; string low = await solve(steep.ToString(Formatting.None), null).ConfigureAwait(false); if (((JArray)JObject.Parse(low)["plans"]).HasValues && (!InAir(low) || Air(low) < Air(text) - 1) && !TooSteep(low) && !Weak(low)) text = Passing(low);
                }
                text = await tile(text).ConfigureAwait(false); if (s.stop.IsCancellationRequested) return;
                // An interchange that began above the land, and with this change no longer fits so.
                if (!placing && asked["highway"] == null && (bool?)asked["on_land"] == false && !s.stop.IsCancellationRequested && Checks(asked, true) && (!((JArray)JObject.Parse(text)["plans"]).HasValues || Weak(text) || InAir(text) || TooSteep(text)))
                {
                    var lower = (JObject)asked.DeepClone(); lower["on_land"] = true; lower["nearest"] = false; string t = await solve(lower.ToString(Formatting.None), null).ConfigureAwait(false); if (((JArray)JObject.Parse(t)["plans"]).HasValues && !Weak(t) && !InAir(t) && !TooSteep(t)) text = t;
                }
                if (placing && !s.stop.IsCancellationRequested) text = await Landed(s, asked, text, least, kept, solve, time, most).ConfigureAwait(false);
                if (starts != null && !s.stop.IsCancellationRequested) text = await Small(s, asked, text, starts, solve, seconds, time).ConfigureAwait(false);
                if (type != null && !s.stop.IsCancellationRequested) text = await Instead(s, asked, text, type, icon, like?.start, solve).ConfigureAwait(false);
                if (ends && !s.stop.IsCancellationRequested && JObject.Parse(text) is JObject none1 && (bool?)none1["changes"] == true && (((JArray)none1["plans"]).HasValues ? s.checks && InAir(text) /* red too: ramps that are too short to come down */ : !(none1["nearest"] is JObject fits && !(fits["breaks"] is JArray b && b.HasValues) && Fault(s, fits) == null) /* the nearest can have nothing wrong with it: then it is offered as it is */ && (!none1["refused"].HasValues || none1["refused"].Any(x => (string)x["code"] == "too_short" || (string)x["code"] == "in_the_way"))) /* a longer road helps nothing else */) { goOn(); return; }
                Step(s, "answer");
                if (calm || Calm.s_Like != Calm.Like.Now) Calm.Live.answer = time.Elapsed.TotalSeconds; Take(s, text, true);
            }
            catch (OperationCanceledException) when (s.stop.IsCancellationRequested) { }
            catch (TimeoutException)
            {
                if (s.stop.IsCancellationRequested) return; Solving.warn(FormattableString.Invariant($"tool: no answer after {time.Elapsed.TotalSeconds:0.0} s, though it had {seconds:0.0} s: {Solving.Steps}")); Calm.Live.answer = time.Elapsed.TotalSeconds;
                // What was found until then counts, checked like any other answer.
                string rest = !s.checks ? null : new[] { text, least }.Where(t => t != null && ((JArray)JObject.Parse(t)["plans"]).HasValues).OrderBy(t => Sound(s, t) ? 0 : 1).FirstOrDefault(); if (rest != null) Take(s, rest, true); s.stop.Cancel(); if (rest != null) return;
                lock (m_Lock) if (m_Now == s) { m_Reason = Reason.Of(Legs(s) ? "many_legs" : "no_fit", null, 0); m_Done = true; }
            }
            catch (Exception e) { Solving.warn("tool: " + e); lock (m_Lock) if (m_Now == s) { m_Reason = Reason.Of("fault", null, 0); m_Done = true; } }
        }

        /// <summary>The answer has neither a plan nor one that comes near: then the map would be empty. With roads joined another type is drawn in another way where that fits, and else in red without them, with the reason that nothing fits with them.</summary>
        private static async Task<string> Instead(Search s, JObject asked, string text, Recipe type, JObject icon, Preset start, Func<string, Action<string>, Task<string>> solve)
        {
            var o = JObject.Parse(text); if (((JArray)o["plans"]).HasValues || o["nearest"]?.HasValues == true) return text; var joined = s.aim.Instead(asked, type, out var alone); if (alone == null) return text;
            Func<JObject, bool, Task<JObject>> ask = async (q, near) =>
            {
                q["seconds"] = 1; q["nearest"] = near; JObject r = null; if (icon != null) { r = JObject.Parse(await solve(Solving.Near(q, icon, false).ToString(Formatting.None), null).ConfigureAwait(false)); if (((JArray)r["plans"]).HasValues || s.stop.IsCancellationRequested) return r; }
                if (start != null) start.Smallest(q); var small = JObject.Parse(await solve(q.ToString(Formatting.None), null).ConfigureAwait(false)); return ((JArray)small["plans"]).HasValues || r?["nearest"]?.HasValues != true ? small : r;
            };
            foreach (var q in joined) { var r = await ask(q, false).ConfigureAwait(false); if (s.stop.IsCancellationRequested) return text; if (((JArray)r["plans"]).HasValues) return r.ToString(Formatting.None); }
            var free = await ask(alone, true).ConfigureAwait(false); var show = ((JArray)free["plans"]).FirstOrDefault() ?? (free["nearest"]?.HasValues == true ? free["nearest"] : null); if (show == null) return text;
            var why = (o["problems"] ?? new JArray()).Concat(o["refused"] ?? new JArray()).FirstOrDefault(); show = show.DeepClone(); show["joined"] = false; show["breaks"] = new JArray(new JObject { ["code"] = Reason.kApart, ["text"] = (string)why?["text"] ?? "it does not fit with what is joined" }); o["nearest"] = show; return o.ToString(Formatting.None);
        }

        /// <summary>Whether the best shape of an answer stands above the land as a whole: its ramps are a little too short to come down. See Levels.Aloft.</summary>
        private static bool Raised(string text) => (int?)((JArray)JObject.Parse(text)["plans"]).FirstOrDefault()?["raised_m"] > 0;

        /// <summary>
        /// The same shape with ramps that may only be longer, and with none of its joints asked for on a bridge. That is a handful of tries, so an interchange is placed about as quickly as without it: a whole search for one on the ground took a second more on R's recordings
        /// (30 December 2026). Null where the length of the ramps is set.
        /// </summary>
        private static JObject Down(JObject asked, JObject plan, double far = 0)
        {
            var q = (JObject)asked.DeepClone(); var set = q["settings"] as JObject; if (set == null) return null;
            foreach (var x in ((JObject)plan["settings_used"]).Properties()) { if (set[x.Name] != null || x.Name.IndexOf('@') >= 0) continue; double v = (double)x.Value; set[x.Name] = x.Name == "reach" ? new JArray(v, v, Math.Max(v, Math.Min(kLongest, Math.Max(far, v * 1.6)))) : (JToken)v; }
            q["swapped"] = new JArray(); q["hurry"] = true; q["first_fit"] = true; q["nearest"] = false; q["seconds"] = kDown; return q;
        }
        /// <summary>The longest and shortest ramps of a Single point, and how many seconds that may take: with everything on the ground, with the new street over the old road, and with that one exactly where it is.</summary>
        private const double kLongest = 420, kShortest = 150, kDown = 0.25, kOver = 1, kHolds = 2;

        /// <summary>The same answer, but the next one doesn't start from its slopes (Choice.AskOn, Choice.m_Steep).</summary>
        private static string Passing(string text) { var o = JObject.Parse(text); foreach (var p in (JArray)o["plans"]) p["steeper"] = false; return o.ToString(Formatting.None); }
        /// <summary>
        /// Whether both roads of the best shape stand in the air: the lower one is more than this above the lowest that it could lie at by itself. A bridge over a valley, water or another road is no such thing, nor is a height that the player set.
        /// </summary>
        private static bool InAir(string text) => Air(text) > ((double?)((JArray)JObject.Parse(text)["plans"]).FirstOrDefault()?["air_most_m"] ?? 1.5);
        /// <summary>Whether the interchange made the highway steeper than the most that the panel allows: then it is shown in red, and another shape is worth more.</summary>
        private static bool TooSteep(string text) => (double?)((JArray)JObject.Parse(text)["plans"]).FirstOrDefault()?["extremes"]?["highway_slope_added"] > 11.5;
        private static double Air(string text) => (double?)((JArray)JObject.Parse(text)["plans"]).FirstOrDefault()?["air_m"] ?? 0;

        /// <summary>The question for a shape with the other road on top, in the same sizes.</summary>
        private static JObject Turned(JObject asked, JObject shape, bool sizes = true)
        {
            var q = (JObject)asked.DeepClone(); q["swapped"] = new JArray(); q["on_ground"] = true; q["hurry"] = true; q["nearest"] = false; q["seconds"] = kLanded; if (sizes) foreach (var x in ((JObject)shape["settings_used"]).Properties()) if (q["settings"][x.Name] == null && x.Name.IndexOf('@') < 0) q["settings"][x.Name] = x.Value.DeepClone();
            q["settings"]["road_over"] = 1 - Math.Round((double?)shape["settings_used"]["road_over"] ?? 0); return q;
        }

        /// <summary>Whether the best shape of an answer raises the road that is there.</summary>
        private static bool Lifts(string text) => (double?)((JArray)JObject.Parse(text)["plans"]).FirstOrDefault()?["old_raised_m"] > 0;

        /// <summary>Whether the lower road doesn't lie on the land, whatever the reason: then it is worth looking for another shape.</summary>
        private static bool High(string text) => High(((JArray)JObject.Parse(text)["plans"]).FirstOrDefault()); private static bool High(JToken plan) => (int?)plan?["raised_m"] > 1 || (double?)plan?["air_m"] > ((double?)plan?["air_most_m"] ?? 1.5);

        /// <summary>
        /// Where both roads would stand in the air: another shape in which one of them lies on the land, or this one in red (R, 30 December 2026: "it would be good if it didn't raise the roads liket his. it's so broken now"). least: the shape that raises the old road
        /// least, or null. First the other shapes of the answer, then the other road on top, then a search with the sizes that are free, and at last steeper roads: on land that falls by 4 % the usual ramps hardly get away from the highway.
        /// </summary>
        private static async Task<string> Landed(Search s, JObject asked, string text, string least, bool kept, Func<string, Action<string>, Task<string>> solve, System.Diagnostics.Stopwatch time, double most)
        {
            Func<string, bool> has = t => ((JArray)JObject.Parse(t)["plans"]).HasValues; if (has(text) && OnWalls(text) && least != null && OnWalls(least) && Worth(least) < Worth(text)) text = least; if (has(text) && !High(text) && !TooSteep(text) && !Walled(s, text)) return text; if (!has(text) && least == null) return text;
            var o = JObject.Parse(text); var low = o["plans"].FirstOrDefault(p => !High(p) && !Walled(s, p) && !((double?)p["extremes"]?["highway_slope_added"] > 11.5) && ((int?)p["weak_joints"] ?? 0) == 0); if (low != null) { o["plans"] = new JArray(low.DeepClone()); return o.ToString(Formatting.None); }
            Func<string, double> up = t => (double)((int?)((JArray)JObject.Parse(t)["plans"])[0]["raised_m"] ?? 0) + (InAir(t) ? 1000 : 0) + (TooSteep(t) ? 2000 : 0) + (Walled(s, t) ? 500 : 0); var best = has(text) && (least == null || up(text) <= up(least)) ? text : least; var set = (JObject)asked["settings"]; var next = new List<JObject>();
            JObject shape = (JObject)((JArray)JObject.Parse(best)["plans"])[0], same = (JObject)asked.DeepClone(), other = null; bool free = Solver.IsSingle((string)shape["type"], null) && (set["road_over"] == null || kept); same["swapped"] = new JArray();
            if (free)
            {
                next.Add(other = Turned(same, shape, !kept));
            }
            if (!kept) next.Add(same);
            if (!Caution.s_Slopes.Any(n => set[n] != null)) foreach (var q in kept && free ? new[] { other, same } : new[] { same }) { var steep = (JObject)q.DeepClone(); steep["steep"] = true; next.Add(steep); }
            // And at last with new roads that begin lower, on the land itself: see Site.onLand.
            if (asked["highway"] != null) foreach (var q in new[] { same, other }.Where(next.Contains)) { var lower = (JObject)q.DeepClone(); lower["on_land"] = true; next.Add(lower); }
            foreach (var q in next)
            {
                double left = most - time.Elapsed.TotalSeconds; if (time.Elapsed.TotalSeconds > Math.Min(kEnough, most - 2 * kLanded) && !(q == next[0] && left > kDown * 2)) break; /* the last question of a change has only half a second, and without a single try it ended in red */ q["on_ground"] = true; q["hurry"] = true; q["nearest"] = false; q["seconds"] = Math.Min(kLanded, left - kDown); string t = await solve(q.ToString(Formatting.None), null).ConfigureAwait(false); if (s.stop.IsCancellationRequested) return text;
                if (!has(t) || Weak(t)) continue; if (!High(t) && !TooSteep(t) && !Walled(s, t)) return t; if (up(t) < up(best) - 1) best = t;
            }
            return best; // and red, see Checked
        }

        /// <summary>
        /// The last word on every answer for a new place, whatever way it came and whatever the clock says, also on those that show while the search goes on: one of them stayed on the map as good when the last one was red (R's PC under load, 30 December 2026).
        /// A shape with both roads in the air, or with the old one raised along a longer way, goes where another one is there, and else it is shown in red. A height or an order of the roads that the player set is no fault.
        /// </summary>
        private static void Checked(Search s, JObject o, bool done)
        {
            var plans = (JArray)o["plans"]; var first = plans.FirstOrDefault(); bool worse = first != null && Fault(s, first) != null; // then another one has to be whole, or it is no better
            foreach (var p in plans.Where(p => Fault(s, p) != null || worse && (((int?)p["weak_joints"] ?? 0) > 0 || (double?)p["extremes"]?["highway_slope_added"] > 11.5)).ToList()) p.Remove(); var red = done && worse && plans.Count == 0 ? first.DeepClone() : null;
            // The nearest shape can have no fault of its own. Then it would count as one that fits.
            if (red == null && plans.Count == 0 && o["nearest"] is JObject near && !(near["breaks"] is JArray b && b.HasValues) && Fault(s, near) != null) red = near.DeepClone();
            if (red == null) return; red["joined"] = true; red["breaks"] = new JArray(Fault(s, red)); o["nearest"] = red;
        }
        /// <summary>Whether a shape, or the best one of an answer, will be red because it puts the road that is there on walls. Then it is worth looking for another one, as with both roads in the air.</summary>
        private static bool Walled(Search s, string text) => Walled(s, ((JArray)JObject.Parse(text)["plans"]).FirstOrDefault()); private static bool Walled(Search s, JToken plan) => s.checks && plan != null && (double?)plan["old_on_walls_m"] > Solver.kWalls && Fault(s, plan) != null;
        private static bool Sound(Search s, string text) => ((JArray)JObject.Parse(text)["plans"]).Any(p => Fault(s, p) == null);
        private static bool Checks(JObject asked, bool moving = false) => asked["settings"]?["layers"] == null && (moving || (bool?)asked["moving"] != true) && ((double?)asked["settings"]?["elevation"] ?? 0) == 0;
        private static JObject Fault(Search s, JToken plan)
        {
            var asked = s.asked; double air = (double?)plan["air_m"] ?? 0, up = (double?)plan["old_on_walls_m"] ?? 0;
            if (air > ((double?)plan["air_most_m"] ?? 1.5)) return new JObject { ["code"] = asked["highway"] == null && asked["existing_road"] == null && (double?)plan["air_most_m"] > 2 ? "in_air_slope" : "in_air", ["text"] = FormattableString.Invariant($"{kInAir}, the lower one by {air:0.0} m") }; // only a new highway can be turned
            // Where both roads are there one of them has to move, and the player may want the old one on top.
            if (s.placing && up > Solver.kWalls && asked["existing_road"] == null && (s.kept || (double?)(asked["settings"]?["road_over"] as JValue) != 0)) return new JObject { ["code"] = "on_walls", ["text"] = FormattableString.Invariant($"{kOnWalls} for {up:0} m, up to {(double)plan["old_raised_m"]:0.0} m high") };
            return null;
        }
        /// <summary>Whether the best shape of an answer raises the road that is there along a longer way by more than an embankment.</summary>
        private static bool OnWalls(string text) => Walls(text) > Solver.kWalls;
        private static double Walls(string text) => (double?)((JArray)JObject.Parse(text)["plans"]).FirstOrDefault()?["old_on_walls_m"] ?? 0;
        internal const string kOnWalls = "the road that is there would stand on walls";
        internal const string kInAir = "both roads would stand in the air";
        /// <summary>So many seconds has each of these tries, and after so many no other one begins.</summary>
        private const double kEnough = 6;
        private const double kLanded = 1.5;

        /// <summary>Whether the best shape of an answer has a joint that the game may refuse.</summary>
        private static bool Weak(string text) => (int?)((JArray)JObject.Parse(text)["plans"]).FirstOrDefault()?["weak_joints"] > 0;

        /// <summary>
        /// Over a road that is there a Single point first tries its new street on top, so that the road stays on the ground (R, 30 December 2026, chose "Your road stays on the ground"). The question for that, or null where the player said which one goes over, or both roads
        /// are there already. Where it doesn't fit all goes on as before.
        /// </summary>
        /// icon: the shape to begin with, or null where the sizes are given or free. kept: which road goes over comes from the shape that is kept, and nobody asked for it.
        private static JObject Over(JObject asked, JObject icon, bool kept)
        {
            var set = asked["settings"]; if ((string)icon?["type"] != "Single point (SPUI)" && (string)asked["type"] != "=Single point (SPUI)" || asked["highway"] == null || asked["existing_road"] != null || set == null || set["road_over"] != null && !kept || set["layers"] != null) return null;
            var q = (JObject)asked.DeepClone(); q["settings"]["road_over"] = 1; if (icon != null) return Down(q, icon, kLongest);
            q["swapped"] = new JArray(); q["hurry"] = true; q["nearest"] = false; return q;
        }

        /// <summary>The same for the other types with a street, which always passes over: the question itself, or with sizes near the shape of the beginning. Null where no road is there, or a street as well.</summary>
        private static JObject Leaves(JObject asked, JObject icon, bool placing)
        {
            var type = Solver.Find(((string)asked["type"])?.TrimStart('=')); if (!placing || !Solver.Grounded(type) || Solver.IsSingle(type.name, null) || asked["highway"] == null || asked["existing_road"] != null || asked["settings"]?["layers"] != null) return null;
            var q = icon != null ? Solving.Near(asked, icon, false) : (JObject)asked.DeepClone(); q["hurry"] = true; q["nearest"] = false; return q;
        }
        /// <summary>Whether a new street may pass under the road that is there in an open cutting. Off in 0.2.2: the game refused a Diamond over a road in a ditch (OverlapExisting, 30 December 2026), which is the same geometry. True turns it on again.</summary>
        internal static bool s_Under = false;
        /// <summary>The same question with the new street under the road that is there, in an open cutting. Null for a type that has no such order, or at a height that the player set.</summary>
        private static JObject Below(JObject over)
        {
            if (!s_Under) return null; var type = Solver.Find(((string)over["type"])?.TrimStart('=')); if (type == null || !type.layers.Contains(Layers.kSecondDitch) || ((double?)over["settings"]["elevation"] ?? 0) != 0) return null;
            var q = (JObject)over.DeepClone(); var set = (JObject)q["settings"]; set.Remove("road_over"); set["layers"] = Layers.kSecondDitch; q["cutting"] = true; q["swapped"] = new JArray(); q["seconds"] = kOver; return q;
        }
        /// <summary>What the best shape of an answer costs, in metres of size: see Solver.Costs.</summary>
        private static double Worth(string text) { var p = ((JArray)JObject.Parse(text)["plans"])[0]; return (double)p["across_m"] + Solver.Costs((double?)p["old_raised_m"] ?? 0, (double?)p["old_on_walls_m"] ?? 0); }
        /// <summary>Whether it is so much larger than the shape of the beginning that raising the road a little could be worth more.</summary>
        private static bool Larger(string text, JObject icon) => icon?["across_m"] != null && (double)((JArray)JObject.Parse(text)["plans"])[0]["across_m"] > (double)icon["across_m"] + kMuch; private const double kMuch = 60, kGrown = 5;
        private static double Across(string text) => (double)((JArray)JObject.Parse(text)["plans"])[0]["across_m"];

        /// <summary>Which part of the time that is left goes to keeping the shape before something else is looked for.</summary>
        private const double kKeep = 0.4;
        /// <summary>And no more seconds than this: what is found later is hardly smaller, and the player waits for it.</summary>
        private const double kKeepMost = 0.8;

        /// <summary>The same types as in an answer for the best type, each in the shape with which it begins where that has room.</summary>
        private async Task<string> Small(Search s, JObject asked, string text, Dictionary<string, Preset.Shape> starts, Func<string, Action<string>, Task<string>> solve, double seconds, System.Diagnostics.Stopwatch time)
        {
            var o = JObject.Parse(text); var plans = (JArray)o["plans"]; var done = new HashSet<string>();
            for (int i = 0; i < plans.Count; i++)
            {
                string type = (string)plans[i]["type"]; if (!done.Add(type) || !starts.TryGetValue(type, out var like) || time.Elapsed.TotalSeconds > seconds * kKeep) continue;
                var icon = await InTime(Open(like, false), Math.Max(0.1, seconds - time.Elapsed.TotalSeconds)).ConfigureAwait(false) ?? like.icon; if (s.stop.IsCancellationRequested) return text; if (icon == null) continue;
                var q = (JObject)asked.DeepClone(); q["type"] = "=" + type; var found = (JArray)JObject.Parse(await solve(Solving.Near(q, icon, true).ToString(Formatting.None), null).ConfigureAwait(false))["plans"]; if (s.stop.IsCancellationRequested) return text; if (found.Count == 0) continue;
                // Others of the same type are only variations of its search, so they go.
                plans[i] = found[0]; for (int k = plans.Count - 1; k > i; k--) if ((string)plans[k]["type"] == type) plans.RemoveAt(k);
            }
            return o.ToString(Formatting.None);
        }

        /// <summary>So many seconds more than it was given an answer may take, for reading the city and the tries that are under way. Whatever holds it up then, the player doesn't wait for it (owner, 27 December 2026: "we can't have 8 second solving pauses").</summary>
        internal static double kSpare = 1.5;
        private static async Task<T> InTime<T>(Task<T> work, double seconds)
        {
            var end = new CancellationTokenSource(); if (await Task.WhenAny(work, Task.Delay(TimeSpan.FromSeconds(Math.Max(0.1, seconds)), end.Token)).ConfigureAwait(false) == work) { end.Cancel(); return await work.ConfigureAwait(false); }
            var ignored = work.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted); throw new TimeoutException();
        }

        /// <summary>Whether it asks for more legs of a spiral than have room on every highway: then that is the reason, also where the time ran out before the search could say so.</summary>
        private static bool Legs(Search s) => s.asked["settings"]?[Spiral.kLegs] is JValue legs && legs.Type != JTokenType.Null && (double)legs > Spiral.kSure;

        private void Take(Search s, string text, bool done)
        {
            if (s.stop.IsCancellationRequested) return;
            var o = JObject.Parse(text); if (s.checks) Checked(s, o, done); var plans = o["plans"].Select(p => Drawn.Of(p, s.aim, s.rotation)).ToList(); Reason reason = null; var near = o["nearest"] == null ? null : Drawn.Of(o["nearest"], s.aim, s.rotation);
            if (!done && s.shown != null) { plans.RemoveAll(p => p.type != s.shown.type || Calm.Jump(s.shown, p) > s.near); near = null; if (plans.Count == 0) return; s.shown = plans[0]; }
            if (done && plans.Count == 0)
            {
                // What is wrong with the plan that is shown. Without one, the reason that is nearest to a solution: what lacks only some metres comes first.
                var r = near != null ? near.worst : (o["problems"] ?? new JArray()).Concat(o["refused"] ?? new JArray()).OrderBy(x => (int?)x["missing_m"] ?? int.MaxValue).FirstOrDefault();
                reason = Reason.Of(r) ?? Reason.Of("no_fit", null, 0); if (Legs(s) && (reason.title == "no_fit" || reason.title == "too_steep" || reason.title == "too_short")) reason = new Reason { title = "many_legs", advice = "DO_many_legs", said = reason.said };
            }
            lock (m_Lock) { if (m_Now != s) return; if (plans.Count > 0) m_New = plans; if (near != null && m_Near?.key != near.key) m_Near = near; m_Done = done; m_Reason = reason; }
        }

        /// <summary>Plans that came since the last call, best first, or null. done: the search is over.</summary>
        public List<Drawn> News(out bool done) { lock (m_Lock) { var r = m_New; m_New = null; done = m_Told = m_Done; return r; } }

        // ---- how far each setting can go ----

        private CancellationTokenSource m_Marking;
        private Dictionary<string, double[]> m_Marks = new Dictionary<string, double[]>();
        /// <summary>Whether the marks are for the last question of Mark. The ones before stay until then, because most of them move only a little.</summary>
        private readonly HashSet<string> m_Known = new HashSet<string>();

        /// <summary>Looks how far each of the rows can go from its usual value while the others stay. A new search ends it.</summary>
        public void Mark(JObject question, IReadOnlyList<Row> rows)
        {
            var stop = new CancellationTokenSource(); lock (m_Lock) { m_Marking?.Cancel(); m_Marking = stop; m_Known.Clear(); }
            Marking(question.ToString(Formatting.None), rows, stop.Token);
        }

        private async void Marking(string question, IReadOnlyList<Row> rows, CancellationToken stop)
        {
            try { await Solving.Marks(question, rows, (name, least, most) => { lock (m_Lock) if (!stop.IsCancellationRequested) { m_Marks[name] = new[] { least, most }; m_Known.Add(name); } }, stop).ConfigureAwait(false); }
            catch (Refusal) { } // the city went away
            catch (Exception e) { Solving.warn("tool, marks: " + e); }
        }

        /// <summary>The least and the most of a setting, or null. fresh: they are for the plan that Mark was last asked about.</summary>
        public double[] Marks(string name, out bool fresh) { lock (m_Lock) { fresh = m_Marking != null && m_Known.Contains(name); return m_Marks.TryGetValue(name, out var v) ? v : null; } }
        public void ForgetMarks() { lock (m_Lock) { m_Marking?.Cancel(); m_Marking = null; m_Marks.Clear(); m_Known.Clear(); m_Touching?.Cancel(); m_Touched = null; m_TouchedBy = null; } }

        // ---- what a setting changes ----

        private CancellationTokenSource m_Touching;
        private string m_TouchedBy;
        private List<P[]> m_Touched;

        /// <summary>Looks which stretches of a plan a setting changes. row: with the value of the plan as the usual one. question: with every size as the plan has it.</summary>
        public void Touch(JObject question, Drawn plan, Row row)
        {
            var stop = new CancellationTokenSource(); lock (m_Lock) { m_Touching?.Cancel(); m_Touching = stop; }
            Touching(question.ToString(Formatting.None), plan, row, stop.Token);
        }

        private async void Touching(string question, Drawn plan, Row row, CancellationToken stop)
        {
            try
            {
                var l = (await Solving.Beside(question, row, stop).ConfigureAwait(false)).Select(p => Drawn.Of(p, plan.aim, plan.rotation).roads).ToList(); var r = l.Count == 0 || Instachange.Touched.Only(row.name) ? new List<P[]>() : Instachange.Touched.By(plan.roads, l[0], l.Skip(1).ToList()); if (r.Count == 0) r = Instachange.Touched.About(row.name, plan.roads, plan.aim.ground);
                lock (m_Lock) if (!stop.IsCancellationRequested) { m_Touched = r; m_TouchedBy = row.name; }
            }
            catch (Refusal) { } // the city went away
            catch (Exception e) { Solving.warn("tool, what a setting changes: " + e); }
        }

        /// <summary>The stretches that a setting changes, or null while that is not known. After a change of the plan the ones before stay until the new ones are there.</summary>
        public List<P[]> Touched(string name) { lock (m_Lock) return m_TouchedBy == name ? m_Touched : null; }

        /// <summary>Where nothing fits, the plan that comes nearest, or null. It is the same object until there is a better one.</summary>
        public Drawn Near { get { lock (m_Lock) return m_Near; } }

        /// <summary>Why there is no plan, or null.</summary>
        public Reason Refused { get { lock (m_Lock) return m_Done ? m_Reason : null; } }
    }
}
