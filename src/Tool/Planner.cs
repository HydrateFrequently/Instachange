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
        private sealed class Search { public Aim aim; public double rotation, near; public Drawn shown; public readonly CancellationTokenSource stop = new CancellationTokenSource(); }

        private readonly object m_Lock = new object();
        private Search m_Now;
        private List<Drawn> m_New;
        private bool m_Done, m_Told;
        private Reason m_Reason;
        private Drawn m_Near;

        /// <summary>Told of each question, only to record a pull in a build with GameTest.</summary>
        public Action<JObject> Asking;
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
        public void Start(JObject question, Aim aim, double rotation, bool calm = false, Drawn shown = null, Preset.Shape like = null, JObject known = null, Dictionary<string, Preset.Shape> starts = null, JObject last = null)
        {
            Starting?.Invoke(); Asking?.Invoke(question); var s = new Search { aim = aim, rotation = rotation, shown = calm && Calm.s_Like == Calm.Like.Now ? shown : null, near = Calm.s_Tries.value >= Calm.s_Tries.most ? double.MaxValue : Calm.s_Tries.value };
            lock (m_Lock) { m_Marking?.Cancel(); m_Marking = null; m_Now?.stop.Cancel(); m_Now = s; m_New = null; m_Near = null; m_Done = m_Told = false; m_Reason = null; }
            lock (m_Shapes) foreach (var x in m_Shapes.Where(x => !x.Value.plan.IsCompleted && x.Key != like?.question).ToList()) { x.Value.stop.Cancel(); m_Shapes.Remove(x.Key); } // those for the panel make way
            Run(s, question, like, like == null ? null : Open(like, false), known, starts, last, like != null || starts != null || calm && (shown == null || s.near <= 0));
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

        private async void Run(Search s, JObject asked, Preset.Shape like, Task<JObject> shape, JObject known, Dictionary<string, Preset.Shape> starts, JObject last, bool calm)
        {
            var icon = like?.icon;
            string text, question = asked.ToString(Formatting.None); var time = System.Diagnostics.Stopwatch.StartNew(); calm &= Calm.s_Like == Calm.Like.Now; var ask = Calm.s_Solver ?? Api.Solve; double seconds = (double?)asked["seconds"] ?? 40, most = seconds + ((bool?)asked["nearest"] == true ? Math.Max(1, seconds / 2) : 0) + kSpare;
            Func<string, Action<string>, Task<string>> solve = (q, better) => InTime(ask(q, better, s.stop.Token), most - time.Elapsed.TotalSeconds);
            try
            {
                if (known != null)
                {
                    text = await solve(known.ToString(Formatting.None), null).ConfigureAwait(false); if (s.stop.IsCancellationRequested) return;
                    if (((JArray)JObject.Parse(text)["plans"]).HasValues) { if (calm || Calm.s_Like != Calm.Like.Now) Calm.Live.answer = time.Elapsed.TotalSeconds; Take(s, text, true); return; }
                }
                if (shape != null) { icon = await InTime(shape, most - time.Elapsed.TotalSeconds).ConfigureAwait(false) ?? icon; if (s.stop.IsCancellationRequested) return; if (icon != null) question = Solving.Near(asked, icon, true).ToString(Formatting.None); }
                text = await solve(question, calm ? (Action<string>)null : better => Take(s, better, false)).ConfigureAwait(false);
                if (icon != null && last != null && !((JArray)JObject.Parse(text)["plans"]).HasValues && !s.stop.IsCancellationRequested) text = await solve(Solving.Near(asked, last, true).ToString(Formatting.None), null).ConfigureAwait(false);
                // Mostly one size alone makes the room that the land lacks, which is quick and keeps the shape best. Only where that fails all may change.
                if (icon != null && !((JArray)JObject.Parse(text)["plans"]).HasValues && !s.stop.IsCancellationRequested) { var all = Solving.Near(asked, icon, false); double left = seconds - time.Elapsed.TotalSeconds; all["seconds"] = Math.Max(0.5, like.start != null ? Math.Min(kKeepMost, left * kKeep) : left); if (like.start != null) all["nearest"] = false; text = await solve(all.ToString(Formatting.None), null).ConfigureAwait(false); }
                if (like?.start != null && !s.stop.IsCancellationRequested && (icon == null || !((JArray)JObject.Parse(text)["plans"]).HasValues))
                {
                    // Nothing like the shape with which it begins has room here. Then the smallest that has, and with tight bends only where the player allows them and nothing else fits.
                    bool tight = asked["settings"][Settings.kTight] != null; var small = (JObject)asked.DeepClone(); like.start.Smallest(small); small["seconds"] = Math.Max(0.5, (seconds - time.Elapsed.TotalSeconds) * (tight ? kKeep : 0.8)); text = await solve(small.ToString(Formatting.None), null).ConfigureAwait(false);
                    if (tight && !s.stop.IsCancellationRequested && !((JArray)JObject.Parse(text)["plans"]).HasValues) { var any = (JObject)asked.DeepClone(); any["seconds"] = Math.Max(0.5, seconds - time.Elapsed.TotalSeconds); text = await solve(any.ToString(Formatting.None), null).ConfigureAwait(false); }
                    // The red one is as large as the good ones beside it, and its road ends lie where they would, so that one can still join a road there.
                    if (icon != null && (bool?)asked["nearest"] == true && !s.stop.IsCancellationRequested && !((JArray)JObject.Parse(text)["plans"]).HasValues) { var red = Solving.Near(asked, icon, false, 0); red["seconds"] = 1; string t = await solve(red.ToString(Formatting.None), null).ConfigureAwait(false); if (JObject.Parse(t)["nearest"]?.HasValues == true) text = t; }
                }
                if (starts != null && !s.stop.IsCancellationRequested) text = await Small(s, asked, text, starts, solve, seconds, time).ConfigureAwait(false);
                if (calm || Calm.s_Like != Calm.Like.Now) Calm.Live.answer = time.Elapsed.TotalSeconds; Take(s, text, true);
            }
            catch (OperationCanceledException) when (s.stop.IsCancellationRequested) { }
            catch (TimeoutException)
            {
                if (s.stop.IsCancellationRequested) return; Solving.warn(FormattableString.Invariant($"tool: no answer after {time.Elapsed.TotalSeconds:0.0} s, though it had {seconds:0.0} s: {Solving.Steps}")); Calm.Live.answer = time.Elapsed.TotalSeconds; s.stop.Cancel();
                lock (m_Lock) if (m_Now == s) { m_Reason = Reason.Of("no_fit", null, 0); m_Done = true; }
            }
            catch (Exception e) { Solving.warn("tool: " + e); lock (m_Lock) if (m_Now == s) { m_Reason = Reason.Of("fault", null, 0); m_Done = true; } }
        }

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

        private void Take(Search s, string text, bool done)
        {
            if (s.stop.IsCancellationRequested) return;
            var o = JObject.Parse(text); var plans = o["plans"].Select(p => Drawn.Of(p, s.aim, s.rotation)).ToList(); Reason reason = null; var near = o["nearest"] == null ? null : Drawn.Of(o["nearest"], s.aim, s.rotation);
            if (!done && s.shown != null) { plans.RemoveAll(p => p.type != s.shown.type || Calm.Jump(s.shown, p) > s.near); near = null; if (plans.Count == 0) return; s.shown = plans[0]; }
            if (done && plans.Count == 0)
            {
                // What is wrong with the plan that is shown. Without one, the reason that is nearest to a solution: what lacks only some metres comes first.
                var r = near != null ? near.worst : (o["problems"] ?? new JArray()).Concat(o["refused"] ?? new JArray()).OrderBy(x => (int?)x["missing_m"] ?? int.MaxValue).FirstOrDefault();
                reason = Reason.Of(r) ?? Reason.Of("no_fit", null, 0);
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
