using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Colossal.UI.Binding;
using Game.SceneFlow;
using Newtonsoft.Json.Linq;
using RampSolver;
using UnityEngine;
using Script_ = System.Func<System.Collections.IEnumerator>;

namespace Instachange
{
    // What came to the mod after 0.1.0, for the test before 0.2.0 is published (owner, 27 December 2026: "Focusing on additions and not basic solving").
    public partial class TestSystem
    {
        /// <summary>While true the tool measures its waits though a test runs: see Waiting.cs.</summary>
        internal static bool Clock { get; private set; }
        /// <summary>The longest that a player should wait after letting go, in seconds (owner, 27 December 2026).</summary>
        private const double kWait = 1;
        /// <summary>A square may take longer, as long as the first shape that comes is the one that stays (owner, 27 December 2026: "4.7 seconds is fine if you get the intended shape right away").</summary>
        private const double kSquare = 5;

        private static IEnumerable<KeyValuePair<string, Script_>> Each(IEnumerable<string> types, Func<string, Script_> script) => types.Where(n => Catalog.Tiles.Any(t => t.type == n)).Select(n => C(n, script(n)));

        private IEnumerable<KeyValuePair<string, Script_>> Additions(string name)
        {
            switch (name)
            {
                case "road ends": return Bowed();
                case "editing": return Editing().Concat(Steadily());
                case "waits": return Each(new[] { "Turbine", "Stack", "Cloverstack", "Cloverleaf", "Pinavia", "Evenly split Y", "Narrow Y", "Diamond" }, t => () => Shape(t, v => Waits_())).Concat(new[] { C("Cloverleaf, red", () => Red("Cloverleaf", new[] { "max_height", "loop_radius" }, new[] { 6.0, 200 })), C("Turbine, red", () => Red("Turbine", new[] { "sweep_size" }, new[] { 0.0 })) });
                case "symmetry": return Each(Catalog.Tiles.Select(t => t.type).Where(t => t != null), t => () => Shape(t, v => Alone(1)));
                case "outer ramps": return Each(new[] { "Cloverleaf", "Cloverleaf with C-D roads", "Turbine", "Stack" }, t => () => Shape(t, v => Inward()));
                case "presets": return Each(Catalog.Tiles.Where(t => t.type != null && Preset.Of(t.type).Count > 0).GroupBy(t => Preset.Of(t.type)).Select(g => g.First().type), t => () => Shape(t, v => Squares(t)));
                case "elevation": return Each(new[] { "Diamond", "Turbine", "Trumpet" }, t => () => Shape(t, v => Lifted_()));
                case "one undo": return Each(new[] { "Cloverleaf", "Turbine", "Diamond", "Narrow Y" }, t => () => EachBack(t));
                case "cross": return new[] { C("every type on free land", CrossFree), C("on roads that are there", CrossThere) };
                case "panel": return new[] { C("one size for all types", PanelSize), C("road paint is off", PaintOff) };
                case "without the traffic mods": return Unruled();
                default: return null;
            }
        }

        // ---- a hand that is quick ----

        /// <summary>Takes what is at a place, moves by so much within so many seconds and lets go at once. m_Grabbed says whether it was taken.</summary>
        private IEnumerator Quick(P at, V by, float seconds, bool alone = false, bool other = false)
        {
            m_Grabbed = false; m_Hand.alone = alone; m_Hand.other = other; m_Hand.at = m_Hand.over = at; yield return Frames(3); m_Hand.held = true; m_Hand.Click(); yield return Until(() => m_Tool.Taken != null, 1); m_Grabbed = m_Tool.Taken != null;
            if (m_Grabbed && by.Length > 0) { float from = Now; while (Now - from < seconds) { m_Hand.at = m_Hand.over = new P(at.Flat + by * Math.Min(1, (Now - from) / seconds), at.y); yield return null; } m_Hand.at = m_Hand.over = new P(at.Flat + by, at.y); yield return null; }
            m_Hand.held = false; yield return Frames(2); m_Hand.alone = m_Hand.other = false;
        }
        private bool m_Grabbed;

        /// <summary>One change, and the time from letting go until it can be built, as the line in the log says it.</summary>
        private IEnumerator Clocked(string what, Func<IEnumerator> change)
        {
            var was = m_Tool.Plan; m_Grabbed = true; m_Tool.Waited = null; Clock = true; yield return change(); if (m_Grabbed) yield return Until(() => m_Tool.Waited != null, 12); Clock = false; string said = m_Tool.Waited;
            if (!m_Grabbed) m_To.Add(what, Results.kLook, "the pointer does not find it"); else if (said == null && m_Tool.Rests && m_Tool.Plan == was) m_To.Add(what, Results.kLook, "it changed nothing"); else if (said == null) m_To.Is(what, false, "it did not come to rest within 12 s"); else m_To.Is(what, m_Tool.WaitedFor <= kWait, said); yield return Rest(20);
        }

        private static V Outward(Drawn plan, Drawn.Handle h) { var way = h.pull ?? h.at.Flat - plan.aim.at; return way * (1 / Math.Max(1, way.Length)); }

        /// <summary>Points, a road end, arrows and sliders, changed as quickly as a player does. No wait after letting go may be longer than a second.</summary>
        private IEnumerator Waits_()
        {
            foreach (var x in m_Tool.Handles.Where(h => h.knob != Drawn.kBend).GroupBy(h => h.knob).Select(g => g.First()).OrderBy(h => h.knob == Settings.kStub ? 0 : 1).Take(3).ToList()) foreach (int side in new[] { 1, -1 })
            {
                yield return Again(); if (m_Tool.Plan == null) yield break; var all = m_Tool.Handles.Where(h => h.knob == x.knob && h.own == x.own).ToList(); if (all.Count == 0) continue; var hit = all.OrderBy(h => (h.at.Flat - x.at.Flat).Length).First(); double far = x.knob == Settings.kStub ? 250 : 80;
                yield return Clocked($"{x.knob} pulled quickly {(side > 0 ? "out" : "in")}, {far} m", () => Quick(hit.at, Outward(m_Tool.Plan, hit) * (side * far), 0.4f));
            }
            yield return Again(); foreach (int i in new[] { 0, m_Tool.Arrows.Count / 2 }.Distinct())
            {
                yield return Again(); if (i >= m_Tool.Arrows.Count || Camera.main == null) break; var a = m_Tool.Arrows[i]; yield return Clocked($"level arrow {(a.ramp ?? (a.first ? "first road" : "second road"))} {(a.up ? "up" : "down")}", () => Press(a));
            }
            var recipe = Solver.Recipes.First(r => r.name == m_Tool.choice.type.name); foreach (string row in Sheet.Few(recipe).Where(n => Sheet.Of(recipe).Any(r => r.name == n && !r.toggle)).Take(2).ToList())
            {
                yield return Again(); if (m_Tool.Plan == null || !m_Tool.Plan.used.TryGetValue(row, out double now)) continue; var r = Sheet.Find(m_Tool.choice.type, row); double to = Math.Max(r.least, Math.Min(r.most, now * 1.15 + r.step)); if (Math.Abs(to - now) < 0.1) continue; yield return Clocked("slider " + row, () => SetTo("fix:" + row, to));
            }
            yield return Again(); if (m_Tool.choice.MostAngle > 105) yield return Clocked("slider angle", () => SetTo("angle", 100)); yield return Again();
        }

        /// <summary>
        /// One that doesn't fit and so is red goes along with the mouse like any other: the first change comes within half a second. In the owner's first game with the Wait: lines it stood still for the whole pull (27 December 2026).
        /// </summary>
        private IEnumerator Red(string type, string[] names, double[] sizes)
        {
            const double kFirst = 0.5; yield return Find(false); yield return Empty(); yield return Pick(type); yield return Aim(m_Field); m_Tool.Set("placed", 1); yield return Frames(3); yield return Rest();
            for (int i = 0; i < names.Length; i++) { var row = Sheet.Find(m_Tool.choice.type, names[i]) ?? throw new InvalidOperationException("no setting " + names[i]); m_Tool.Set("fix:" + names[i], Math.Max(row.least, Math.Min(row.most, sizes[i]))); } yield return Frames(3); yield return Rest();
            if (m_Tool.Plan == null || !m_Tool.Plan.Broken) { m_To.Add("it is red", Results.kLook, m_Tool.Plan == null ? "there is no shape: " + Why(Told()) : "it fits all the same, so this says nothing"); yield return Empty(); yield break; }
            var h = m_Tool.Handles.FirstOrDefault(x => x.knob == Settings.kStub); if (h.knob == null) { m_To.Is("its road ends have points", false); yield return Empty(); yield break; }
            var was = m_Tool.Plan; V by = Outward(was, h) * 150; m_Hand.at = m_Hand.over = h.at; yield return Frames(3); m_Hand.held = true; m_Hand.Click(); yield return Until(() => m_Tool.Taken != null, 1); if (!m_To.Is("it is taken", m_Tool.Taken != null)) { m_Hand.held = false; yield return Empty(); yield break; }
            float from = Now, last = from; double first = -1, still = 0; Drawn seen = was; int shapes = 0; while (Now - from < 2) { m_Hand.at = m_Hand.over = new P(h.at.Flat + by * ((Now - from) / 2), h.at.y); yield return null; if (m_Tool.Plan == null || m_Tool.Plan == seen) continue; seen = m_Tool.Plan; shapes++; if (first < 0) first = Now - from; still = Math.Max(still, Now - last); last = Now; } still = Math.Max(still, Now - last);
            m_To.Is("a red one goes along within half a second", first >= 0 && first <= kFirst, first < 0 ? "it stood still for the whole pull" : FormattableString.Invariant($"first change after {first:0.00} s, {shapes} shapes in 2 s, the longest standstill {still:0.00} s")); yield return Shot("red, held", m_Tool.Plan, 75);
            m_Hand.held = false; yield return Frames(3); yield return Rest(20); yield return Empty();
        }

        private IEnumerator Press(Drawn.Arrow a) { m_Hand.at = m_Hand.over = a.at; yield return Frames(3); m_Hand.over = m_Tool.Spot(a, Camera.main); yield return Frames(3); m_Grabbed = m_Tool.OverArrow(out _); if (m_Grabbed) m_Hand.Click(); yield return Frames(2); }
        private IEnumerator SetTo(string name, double v) { m_Tool.Set(name, v); yield return Frames(2); }

        // ---- a plain pull moves all of a kind, Shift one ----

        /// <summary>The size of each ramp that has this point, by its own name.</summary>
        private Dictionary<string, double> Sizes(string knob) => m_Tool.Handles.Where(h => h.knob == knob && h.own != null).GroupBy(h => h.own).ToDictionary(g => g.Key, g => g.First().value);

        /// <summary>
        /// A plain pull moves all ramps of a kind by as much. Then Shift moves one alone, and after that a plain pull still moves all, that one too, and what was made different stays so (owner, 27 December 2026:
        /// "extremely important", tested in every build).
        /// </summary>
        private IEnumerator Alone(int most)
        {
            yield return Again(); var kinds = m_Tool.Handles.Where(h => h.own != null && h.knob != Settings.kStub).GroupBy(h => h.knob).Where(g => g.Select(h => h.own).Distinct().Count() > 1).Select(g => g.First()).Take(most).ToList();
            if (kinds.Count == 0) { m_To.Add("ramps of one kind", Results.kPass, "it has no two of a kind with a point"); yield break; }
            foreach (var first in kinds)
            {
                /* loops and outer ramps often stand as far out as they go */ int way = first.knob == Settings.kOuter || first.knob == "loop_radius" ? -1 : 1; yield return Again(); foreach (var x in new[] { new { how = "a plain pull", by = 12.0, alone = false }, new { how = "with Shift", by = 15.0, alone = true }, new { how = "a plain pull after that", by = -10.0, alone = false } })
                {
                    var h = m_Tool.Handles.FirstOrDefault(y => y.own == first.own && y.knob == first.knob); if (h.own == null) break; string what = $"{h.own}, {x.how}"; var before = Sizes(h.knob); yield return Drag(h, x.by * way, what, x.alone, 0); m_Hand.alone = false; var after = Sizes(h.knob);
                    if (!after.TryGetValue(h.own, out double now) || !before.TryGetValue(h.own, out double was) || Math.Abs(now - was) < 1) { m_To.Add(what + ": it moves", Results.kLook, "it stayed where it was"); continue; }
                    Func<string, double> went = k => after.TryGetValue(k, out double to) ? to - before[k] : 0; var others = before.Keys.Where(k => k != h.own && after.ContainsKey(k)).ToList(); double by = now - was; Func<IEnumerable<string>, string> say = l => FormattableString.Invariant($"it went {by:0.#} m, but ") + string.Join(", ", l.Select(k => FormattableString.Invariant($"{k} {went(k):0.#} m")));
                    if (x.alone) { var along = others.Where(k => Math.Abs(went(k)) > 1.1).ToList(); m_To.Is(what + ": no other goes along", along.Count == 0, along.Count == 0 ? null : say(along)); continue; }
                    var stay = others.Where(k => Math.Abs(went(k)) < 0.2 * Math.Abs(by) || went(k) * by < 0).ToList(); m_To.Is(what + ": all of its kind go along", stay.Count == 0, stay.Count == 0 ? $"{others.Count + 1} ramps" : say(stay));
                    var less = others.Where(k => !stay.Contains(k) && Math.Abs(went(k) - by) > 1.1).ToList(); if (less.Count > 0) m_To.Add(what + ": by the same distance", Results.kLook, say(less));
                }
                yield return Shot(first.knob + " with one apart", m_Tool.Plan, 75);
            }
            yield return Again();
        }

        // ---- the outer ramps ----

        /// <summary>The right turns pulled in as far as they go, in three steps. The interchange may not grow for it, and what comes of it is built and compared: some of them fold in below the loops.</summary>
        private IEnumerator Inward()
        {
            yield return Again(); var h = m_Tool.Handles.FirstOrDefault(x => x.knob == Settings.kOuter); if (h.knob == null) { m_To.Add("a point on an outer ramp", Results.kLook, "there is none"); yield break; } double from = h.value, across = m_Tool.Plan.across, last = from;
            for (int i = 1; i <= 3; i++)
            {
                h = m_Tool.Handles.FirstOrDefault(x => x.knob == Settings.kOuter && x.own == h.own); if (h.knob == null || m_Tool.Plan == null) break; string what = $"pull {i} inward"; yield return Clocked(what + ": the wait after letting go", () => Quick(h.at, Outward(m_Tool.Plan, h) * -60, 0.8f)); var now = m_Tool.Handles.FirstOrDefault(x => x.knob == Settings.kOuter && x.own == h.own); if (now.knob == null) { m_To.Is(what + ": it is still there", false, Why(Told())); break; }
                m_To.Is(what + ": it does not jump back out", now.value <= last + 3, FormattableString.Invariant($"{last:0} m from the middle, then {now.value:0} m")); last = now.value; yield return Shot(what, m_Tool.Plan, 75);
            }
            if (m_Tool.Plan == null) yield break; m_To.Add("it goes in", last < from - 10 ? Results.kPass : Results.kLook, FormattableString.Invariant($"from {from:0} to {last:0} m")); m_To.Is("the interchange does not grow for it", m_Tool.Plan.across <= across * 1.05, FormattableString.Invariant($"{across:0} m across, then {m_Tool.Plan.across:0} m")); Answer("the game takes it", Told()); yield return Build(false); yield return Empty();
        }

        // ---- the squares with classic variations ----

        /// <summary>Each square of a type: a click gives a shape that fits, that square alone is lit, and it comes within a second. After a change by hand one Undo brings that back. The last one is built.</summary>
        private IEnumerator Squares(string type)
        {
            var all = Preset.Of(type); double slowest = 0; string which = null; var swapped = new List<string>(); var keys = new Dictionary<string, string>();
            Func<List<int>> open = () => Enumerable.Range(0, all.Count).Where(i => all[i].Fits(m_Tool.choice, m_Tool.Target)).ToList(); var fit = open(); if (fit.Count < all.Count) m_To.Add("grey squares", Results.kLook, string.Join(", ", all.Where((x, i) => !fit.Contains(i)).Select(x => x.name))); if (fit.Count == 0) { m_To.Is("a square can be clicked", false); yield break; }
            foreach (int n in fit)
            {
                var p = all[n]; if (n == fit[0] && fit.Count > 1) { yield return SetTo("preset", fit[1]); yield return Rest(20); } m_Tool.Waited = null; Clock = true; yield return SetTo("preset", n); yield return Until(() => m_Tool.Waited != null, 12); Clock = false; yield return Rest(20); if (m_Tool.Waited == null || m_Tool.WaitedFor > slowest) { slowest = m_Tool.Waited == null ? 12 : m_Tool.WaitedFor; which = p.name; }
                if (m_Tool.Waited != null && m_Tool.WaitedShapes > 1) swapped.Add($"{p.name}, {m_Tool.WaitedShapes} shapes");
                var told = Told(); Answer(p.name + ": the game takes it", told); if (!m_Tool.Buildable) yield return Shot(p.name + " refused", m_Tool.Plan, 75); var lit = all.Where(x => m_Tool.choice.Is(x)).Select(x => x.name).ToList(); m_To.Is(p.name + ": only its square is lit", lit.Count == 1 && lit[0] == p.name, string.Join(", ", lit));
                if (m_Tool.Plan == null) continue; if (keys.TryGetValue(m_Tool.Plan.key, out string twin)) m_To.Add(p.name + ": a shape of its own", Results.kLook, "the same as " + twin); keys[m_Tool.Plan.key] = p.name;
            }
            m_To.Is("the first shape that comes is the one that stays", swapped.Count == 0, string.Join("; ", swapped)); m_To.Is("the slowest square is there within 5 seconds", slowest <= kSquare, FormattableString.Invariant($"{which}, {slowest:0.00} s")); yield return Shot("the squares", m_Tool.Plan, 75);
            string row = Sheet.Few(m_Tool.choice.type).FirstOrDefault(x => m_Tool.Plan != null && m_Tool.Plan.used.ContainsKey(x)); if (row != null)
            {
                yield return SetTo("fix:" + row, m_Tool.Plan.used[row] * 1.1 + 2); yield return Rest(20); var was = m_Tool.Plan; yield return SetTo("preset", fit[0]); yield return Rest(20); m_Tool.Set("undo", 1); yield return Frames(3); yield return Rest(20); m_To.Is("one Undo brings back what was set by hand", was != null && m_Tool.Plan != null && m_Tool.Plan.key == was.key);
            }
            // Away from a right angle some shapes don't come out as their squares show: those are grey, and a click does nothing.
            if (m_Tool.choice.MostAngle > 105)
            {
                yield return SetTo("angle", 100); yield return Rest(20); var now = open(); foreach (int n in Enumerable.Range(0, all.Count).Where(i => !now.Contains(i)).Take(2).ToList()) { var was = m_Tool.Plan; string told = m_Tool.choice.Told(); yield return SetTo("preset", n); yield return Rest(20); m_To.Is(all[n].name + " is grey at 100 degrees, and a click does nothing", m_Tool.choice.Told() == told && m_Tool.Plan == was); }
                yield return SetTo("angle", 90); yield return Rest(20);
            }
            yield return SetTo("preset", fit[fit.Count - 1]); yield return Rest(20); yield return Build(false); yield return Empty();
        }

        // ---- the whole interchange up and down ----

        /// <summary>A bridge may come out some metres higher or lower, where a joint would lie half on the ground for the game. The free ends of the highways may also get longer.</summary>
        private const double kSpare = 5.5;

        /// <summary>
        /// The two buttons of the row Elevation, which the keys press too: every road and every point goes up or down by the step, the shape stays, one Undo takes a step back, and a pull keeps the height. The keys themselves need a hand.
        /// </summary>
        private IEnumerator Lifted_()
        {
            Func<Drawn, Dictionary<string, P>> starts = d => d.roads.GroupBy(r => r.track).ToDictionary(g => g.Key, g => g.First().curve[0]);
            foreach (bool up in new[] { true, false })
            {
                string way = up ? "raised" : "lowered"; yield return Again(); var was = m_Tool.Plan; if (was == null) yield break; var points = m_Tool.Handles.Where(h => h.track != null).ToList(); yield return Clocked(way + " by a step", () => SetTo("elevation", up ? 1 : 0)); var now = m_Tool.Plan; double by = m_Tool.choice.elevation;
                if (!m_To.Is(way + ": there is a shape", now != null && by != 0 && now.elevation == by, FormattableString.Invariant($"{by:0.#} m"), Told())) continue; Answer(way + ": the game takes it", Told()); var from = starts(was); var to = starts(now); var both = from.Keys.Where(to.ContainsKey).ToList();
                double high = both.Count == 0 ? 1e6 : both.Max(k => Math.Abs(to[k].y - from[k].y - by)), aside = both.Where(k => !Pointed.Highway(k) && k != "road").Select(k => (to[k].Flat - from[k].Flat).Length).DefaultIfEmpty(1e6).Max(); m_To.Is(way + ": all roads go by the step and stay in place", high < kSpare && aside < 3, FormattableString.Invariant($"{both.Count} roads, at most {high:0.0} m too high or low and {aside:0.0} m aside"));
                var off = points.Select(p => m_Tool.Handles.Where(h => h.knob == p.knob && h.own == p.own && h.track == p.track).Select(h => Math.Abs(h.at.y - p.at.y - by)).DefaultIfEmpty(1e6).Min()).ToList(); m_To.Is(way + ": the points go along", off.Count > 0 && off.Max() < kSpare, $"{off.Count(x => x < kSpare)} of {off.Count}"); yield return Shot(way, now, 35);
                m_Tool.Set("undo", 1); yield return Frames(3); yield return Rest(20); m_To.Is(way + ": one Undo brings it back", m_Tool.choice.elevation == 0 && m_Tool.Plan != null && m_Tool.Plan.key == was.key);
            }
            yield return Again(); yield return SetTo("elevation", 1); yield return Rest(20); double held = m_Tool.choice.elevation; var one = m_Tool.Handles.FirstOrDefault(h => h.own != null && h.knob != Settings.kStub); if (one.knob != null) { yield return Drag(one, 10, "a point pulled while raised", false, 0); m_To.Is("the height stays after a pull", m_Tool.Plan?.elevation == held, FormattableString.Invariant($"{held:0.#} m, then {m_Tool.Plan?.elevation:0.#} m")); }
            yield return Build(false); yield return Empty();
        }

        // ---- one step back for each kind of change ----

        /// <summary>Each kind of change once, on one that is just placed, and then one Undo: the shape of before is there again, and nothing else is left to take back.</summary>
        private IEnumerator EachBack(string type)
        {
            yield return Find(false); yield return Empty(); yield return Pick(type); yield return Aim(m_Field); m_Tool.Set("placed", 1); m_Tool.Set("advanced", 1); yield return Frames(3); yield return Rest(); if (m_Tool.Plan == null) { Answer("there is a plan", Told()); yield break; } m_Angle = 75; Frame(m_Tool.Plan, 75); yield return Wait(1);
            var h = m_Tool.Handles.FirstOrDefault(x => x.own != null && x.knob != Settings.kStub); var end = m_Tool.Handles.FirstOrDefault(x => x.knob == Settings.kStub && x.Swings); var bend = m_Tool.Handles.FirstOrDefault(x => x.knob == Drawn.kBend); var kind = m_Tool.Handles.FirstOrDefault(x => x.track != null && Choice.Becomes(m_Tool.Plan, x.track) != null); string ramp = m_Tool.Plan.can.OrderBy(x => x, StringComparer.Ordinal).FirstOrDefault(); var size = Sheet.Few(Solver.Recipes.First(r => r.name == type)).FirstOrDefault(n => m_Tool.Plan.used.ContainsKey(n)); var middle = m_Tool.Plan.aim.at; Func<V, V> aside = way => new V(way.z, -way.x);
            var all = new List<KeyValuePair<string, Script_>>(); Action<string, bool, Script_> add = (what, there, script) => { if (there) all.Add(C(what, script)); };
            add("a point pulled", h.knob != null, () => Quick(h.at, Outward(m_Tool.Plan, h) * 25, 0.6f)); add("a point pulled with Shift", h.knob != null, () => Quick(h.at, Outward(m_Tool.Plan, h) * 25, 0.6f, true));
            add("a road end pulled out", end.knob != null, () => Quick(end.at, Outward(m_Tool.Plan, end) * 120, 0.6f)); add("a road end pulled to the side", end.knob != null, () => Quick(end.at, aside(end.at.Flat - middle) * 0.2, 0.6f)); add("a road end pulled to the side with Shift", end.knob != null, () => Quick(end.at, aside(end.at.Flat - middle) * 0.2, 0.6f, true)); add("a road bent", bend.knob != null, () => Quick(bend.at, aside(bend.way) * 40, 0.6f));
            if (ramp != null) { var line = Pointed.Spots(m_Tool.Plan).Where(x => x.thing == ramp).ToList(); if (line.Count > 4) { int i = (int)(line.Count * 0.35); P at = line[i].at; V way = line[i + 1].at.Flat - line[i - 1].at.Flat, by = aside(way * (1 / Math.Max(1e-3, way.Length))) * 20; if ((at.Flat + by - middle).Length < (at.Flat - middle).Length) by = by * -1; add("a ramp pulled by its road", true, () => Quick(at, by, 0.6f)); } }
            add("a ramp of another kind", kind.knob != null, () => Quick(kind.at, new V(), 0, false, true)); if (m_Tool.Arrows.Count > 0) { var a = m_Tool.Arrows[0]; add("a level arrow", true, () => Press(a)); }
            add("a slider", size != null, () => SetTo("fix:" + size, m_Tool.Plan.used[size] * 1.1 + 2)); add("the angle", m_Tool.choice.MostAngle > 105, () => SetTo("angle", 100)); add("lanes", true, () => SetTo("lanes", 2)); add("flip", true, () => SetTo("flip", 1)); add("raised", true, () => SetTo("elevation", 1)); add("the size", true, () => SetTo("size", Math.Round(m_Tool.Plan.across * 1.2)));
            foreach (var x in all)
            {
                var was = m_Tool.Plan; if (was == null) yield break; yield return x.Value(); yield return Rest(20); if (m_Tool.Plan != null && m_Tool.Plan.key == was.key || m_Tool.Undoes != "step") { m_To.Add(x.Key, Results.kLook, "it changed nothing, so there is nothing to take back"); if (m_Tool.Undoes == "step") { m_Tool.Set("undo", 1); yield return Rest(20); } continue; }
                m_Tool.Set("undo", 1); yield return Frames(3); yield return Rest(20); bool same = m_Tool.Plan != null && m_Tool.Plan.key == was.key; m_To.Is(x.Key + ": one Undo brings the shape back", same && m_Tool.Undoes != "step", !same ? "it is another shape" : m_Tool.Undoes == "step" ? "there are more steps to take back" : null);
                for (int i = 0; i < 10 && m_Tool.Undoes == "step"; i++) { m_Tool.Set("undo", 1); yield return Frames(3); } if (!same) yield return Again(); yield return Rest(20);
            }
            m_Tool.Set("placed", 0); yield return Empty();
        }

        // ---- the cross at the pointer ----

        /// <summary>Whether the cross at the pointer has an arm for each leg of the shape, in its direction.</summary>
        private void Crossed(string what)
        {
            var plan = m_Tool.Plan; if (plan == null) { m_To.Add(what, Results.kLook, "there is no shape to compare with: " + Why(Told())); return; } Func<V, double> way = v => Instachange.Aim.Compass(v); Func<double, double, double> apart = (a, b) => { double d = Choice.Turn(a - b); return Math.Min(d, 360 - d); };
            var arms = new Cross().At(Here, m_Tool.choice, m_Tool.Target, 0).Select(l => way(l.way)).ToList(); var legs = plan.ends.Concat(plan.snapped).Select(e => way(e.at.Flat - plan.aim.at)).ToList();
            // Where a road is there already the end of the plan is where it meets that road, and both directions can end by themselves.
            var alone = arms.Where(a => !legs.Any(l => apart(a, l) < 12)).ToList(); var bare = legs.Where(l => !arms.Any(a => apart(a, l) < 12)).ToList(); m_To.Is(what, arms.Count > 0 && bare.Count == 0 && (alone.Count == 0 || !m_Tool.Target.Free), $"arms at {string.Join(", ", arms.Select(a => $"{a:0}"))}, legs at {string.Join(", ", legs.Select(a => $"{a:0}"))}");
        }

        private IEnumerator CrossFree()
        {
            yield return Find(false); yield return Empty(); foreach (var tile in Catalog.Tiles.Where(t => t.type != null)) { yield return Pick(tile.type); m_Tool.Set("rotation", 40); yield return Aim(m_Field); Crossed(tile.title); }
        }

        private IEnumerator CrossThere()
        {
            yield return Find(false); yield return Empty(); yield return Put(New().Way(Lay.kHighway, m_Field, 0, -Out, Out).roads); if (!m_Layer.Built) { m_To.Add("the test's own roads stand", Results.kLook, "the game refused them, so this case says nothing about the mod"); yield return Empty(); yield break; }
            foreach (string type in new[] { "Diamond", "Trumpet", "Turbine", "Narrow Y", "Evenly split Y" }.Where(n => Catalog.Tiles.Any(t => t.type == n))) { yield return Pick(type); yield return Aim(m_Field); Crossed(type + " on a highway"); } yield return Empty();
        }

        // ---- the panel ----

        private string m_Seen; private bool m_Sees;

        /// <summary>Asks the page of the panels for something and waits for the answer, or null. js: gives a text.</summary>
        private IEnumerator Ask(string js)
        {
            if (!m_Sees) { m_Sees = true; try { GameManager.instance.userInterface.bindings.AddBinding(new TriggerBinding<string>("instachange", "testSeen", said => m_Seen = said)); } catch (Exception e) { Mod.log.Warn("Test, looking at the panel: " + e.Message); } }
            m_Seen = null; if (Script("(function(){var r='';try{r=" + js + ";}catch(e){r='error '+e;}engine.trigger('instachange.testSeen',''+r);})();")) yield return Until(() => m_Seen != null, 2);
        }

        /// <summary>Its place and size, the place of the tabs, whether the settings scroll, and which tab is open.</summary>
        private const string kPanel = "(function(){var q=function(s){return document.querySelector(s);},b=function(e){var r=e.getBoundingClientRect();return Math.round(r.left)+' '+Math.round(r.top)+' '+Math.round(r.right)+' '+Math.round(r.bottom);},p=q('.instachange-panel');if(!p)return'none';var t=q('.instachange-tabs'),o=q('.instachange-tab-button.instachange-on'),f=q('.instachange-foot');return [b(p),t?b(t):'',f?b(f):'',o?o.textContent:'',window.innerWidth+' '+window.innerHeight].join('|');})()";

        /// <summary>The window has one size each for Simple and Advanced, whatever the type and the tab (owner, 26 December 2026), and lies on the screen.</summary>
        private IEnumerator PanelSize()
        {
            yield return Find(false); yield return Empty(); foreach (bool advanced in new[] { false, true })
            {
                string mode = advanced ? "Advanced" : "Simple", usual = null; var other = new List<string>(); int n = 0;
                foreach (var tile in Catalog.Tiles.Where(t => !m_Order.Few || t.type == null || Order.kFew.Contains(t.type)))
                {
                    yield return Pick(tile); yield return Aim(m_Field); m_Tool.Set("placed", 1); m_Tool.Set("advanced", advanced ? 1 : 0); yield return Frames(4); yield return Rest(20); yield return Wait(0.15f); yield return Ask(kPanel); if (m_Seen == null || m_Seen.StartsWith("error", StringComparison.Ordinal)) { m_To.Add(mode, Results.kLook, "the panel could not be read: " + (m_Seen ?? "no answer")); yield break; }
                    var part = m_Seen.Split('|'); if (part.Length < 5) { other.Add(tile.title + " has no panel"); continue; } n++; string now = string.Join(" / ", part.Take(3)); usual = usual ?? now; if (now != usual) other.Add($"{tile.title} {now}");
                    if (n == 1) { var r = part[0].Split(' ').Select(double.Parse).ToArray(); var screen = part[4].Split(' ').Select(double.Parse).ToArray(); m_To.Is(mode + ": all of it is on the screen", r[0] >= 0 && r[1] >= 0 && r[2] <= screen[0] && r[3] <= screen[1], part[0] + " of " + part[4]); yield return Tabs(mode, usual); }
                }
                m_To.Is(mode + ": window, tabs and buttons stay in place for every type", other.Count == 0 && n > 0, other.Count == 0 ? $"{n} types, {usual}" : $"usually {usual}, but " + string.Join("; ", other.Take(4)));
            }
            m_Tool.Set("placed", 0); m_Tool.Set("advanced", 0);
        }

        /// <summary>Clicks both tabs, as far as a script can click in the page.</summary>
        private IEnumerator Tabs(string mode, string usual)
        {
            foreach (int i in new[] { 1, 0 })
            {
                string was = m_Seen.Split('|')[3]; yield return Ask("(function(){var b=document.querySelectorAll('.instachange-tab-button')[" + i + "];['mousedown','mouseup','click'].forEach(function(n){b.dispatchEvent(new MouseEvent(n,{bubbles:true,cancelable:true,button:0}));});return 'ok';})()"); yield return Frames(6); yield return Ask(kPanel); var part = (m_Seen ?? "").Split('|');
                if (part.Length < 5 || part[3] == was) { m_To.Add($"{mode}: a click opens tab {i + 1}", Results.kLook, "a script can't click it, so it has to be tried by hand"); yield break; } m_To.Is($"{mode}: a click opens tab {i + 1}, and nothing moves", string.Join(" / ", part.Take(3)) == usual, part[3]); yield return Shot($"{mode} {part[3]}", m_Tool.Plan);
            }
        }

        /// <summary>As players get it: the switch is off at first, and then nothing of ours is on a road that was built.</summary>
        private IEnumerator PaintOff()
        {
            var page = typeof(OptionsPage).GetField("s_Page", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as OptionsPage; if (page == null) { m_To.Add("the switch", Results.kLook, "the page was not found"); yield break; }
            bool was = page.RoadPaint; var fresh = (OptionsPage)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(OptionsPage)); fresh.SetDefaults(); m_To.Is("the switch is off at first", !fresh.RoadPaint); PaintChoice.Set(false, PaintChoice.Start);
            yield return Find(false); yield return Empty(); yield return Pick("Diamond"); yield return Aim(m_Field); Answer("the game takes it", Told()); yield return Build(true); yield return Frames(60); var paint = World.GetOrCreateSystemManaged<RoadPaintSystem>(); m_To.Is("nothing of ours is on a road", paint.Pieces == 0 && paint.Roads == 0 && paint.MovedLanes == 0, $"{paint.Pieces} pieces on {paint.Roads} roads, {paint.MovedLanes} lanes moved"); PaintChoice.Set(was, PaintChoice.Start); yield return Empty();
        }

        // ---- without the traffic mods ----

        /// <summary>What was hidden, to be put back: the types of the mods Traffic and Traffic Manager.</summary>
        private readonly Dictionary<OtherMod, object> m_Hidden = new Dictionary<OtherMod, object>();
        private static readonly FieldInfo s_Types = typeof(OtherMod).GetField("m_Types", BindingFlags.NonPublic | BindingFlags.Instance);

        /// <summary>
        /// Has Instachange believe that Traffic and Traffic Manager are not there, so that it sets the game's own rules, as for players without them. The two mods still run and get nothing. So this tests our side, and only a
        /// start of the game without them tests the whole.
        /// </summary>
        private void HideMods(bool hide)
        {
            if (hide) foreach (var mod in new[] { OtherMod.Traffic, OtherMod.Manager }) if (mod.On && !m_Hidden.ContainsKey(mod)) { m_Hidden[mod] = s_Types.GetValue(mod); s_Types.SetValue(mod, null); }
            if (hide) return; foreach (var x in m_Hidden) s_Types.SetValue(x.Key, x.Value); m_Hidden.Clear();
        }

        private IEnumerable<KeyValuePair<string, Script_>> Unruled()
        {
            const string h = Lay.kHighway; Func<Script_, Script_> hidden = s => () => Hidden(s); Func<Lay[]> none = () => new Lay[0], one = () => new[] { New().Way(h, m_Field, 0, -Out, Out) }; var r = List();
            foreach (string t in new[] { "Single point (SPUI)", "Diamond", "Diverging diamond", "Dogbone", "Double roundabout", "Partial cloverleaf A", "Road cloverleaf", "Trumpet" }) if (Catalog.Tiles.Any(x => x.type == t)) r.Add(C(t, hidden(() => Type(Catalog.Tiles.First(x => x.type == t)))));
            r.Add(C("Single point (SPUI) on a highway", hidden(() => On("Single point (SPUI)", one, null)))); r.Add(C("Diamond where a medium road crosses", hidden(() => On("Diamond", () => new[] { New().Way(h, m_Field, 0, -Out, Out), New().Way("Medium Road", m_Field, 90, -Out, Out, 0) }, null))));
            r.Add(C("Single point (SPUI), taken back", hidden(() => TakenBack("Single point (SPUI)", none, null)))); return r;
        }

        private IEnumerator Hidden(Script_ script) { HideMods(true); m_To.Add("Instachange uses the game's own rules", !OtherMod.Traffic.On && !OtherMod.Manager.On ? Results.kPass : Results.kFail, m_Hidden.Count > 0 ? "the traffic mods still run, but get nothing" : "the traffic mods are not there"); yield return script(); HideMods(false); }
    }
}
