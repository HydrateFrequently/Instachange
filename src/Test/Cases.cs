using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Colossal.IO.AssetDatabase;
using Game.Assets;
using Newtonsoft.Json.Linq;
using RampSolver;
using UnityEngine;
using Script_ = System.Func<System.Collections.IEnumerator>;

namespace Instachange
{
    // What the test does in the game. Each case begins with an empty field and ends with one. Types, settings, handles and arrows come from the tool itself, so what is new there is tested too.
    public partial class TestSystem
    {
        private static List<KeyValuePair<string, Script_>> List() => new List<KeyValuePair<string, Script_>>();
        private static KeyValuePair<string, Script_> C(string name, Script_ script) => new KeyValuePair<string, Script_>(name, script);

        private IEnumerable<KeyValuePair<string, Script_>> Group(string name, News news)
        {
            switch (name)
            {
                case "first": return new[] { C(Order.kSmoke, First), C("panels", Panels), C("follows the pointer", Follow) };
                case "types": return Catalog.Tiles.Select(t => C(t.title, () => Type(t)));
                case "roads there": return There(news);
                case "shaping": return new[] { "Single point (SPUI)", "Turbine", "Dogbone", "Trumpet", "Cloverleaf" }.Concat(news?.Types ?? new string[0]).Distinct().Where(n => Catalog.Tiles.Any(t => t.type == n)).SelectMany(Shaping);
                case "ramps": return new[] { "Cloverleaf", "Turbine", "Diamond", "Single point (SPUI)", "Trumpet" }.Where(n => Catalog.Tiles.Any(t => t.type == n)).Select(n => C(n, () => Shape(n, Ramps)));
                case "does not fit": return new[] { C("Cloverleaf, wide loops and low", () => Nothing("Cloverleaf", c => { c("max_height", 6); c("loop_radius", 200); })), C("Turbine, much too small", () => Nothing("Turbine", c => c("sweep_size", 0))), C("Single point, much too wide", () => Nothing("Single point (SPUI)", c => c("slip_radius", 1e9))) };
                case "spokes": return Spokes();
                case "other kinds": return new[] { "Cloverleaf", "Turbine", "Cloverstack", "Diamond", "Partial cloverleaf A" }.Where(n => Catalog.Tiles.Any(t => t.type == n)).Select(n => C(n, () => Kinds(n)));
                case "options": return Options();
                case "flip": return new[] { "Trumpet", "Narrow Y", "Folded diamond", "Partial cloverleaf A", "Single point (SPUI)", "Cloverstack", "Three flyovers and a loop", "Pinavia" }.Where(n => Catalog.Tiles.Any(t => t.type == n)).Select(n => C(n, () => Flipped(n)));
                case "tight": return Catalog.Tiles.Where(t => t.type != null).Select(t => C(t.title, () => Tightest(t.type)));
                case "ditches": return new[] { C("Diamond, roads show in the preview", () => Showing("Diamond")), C("Diamond, highway in a ditch", () => InDitch("Diamond", 5, -1)), C("Diamond, road in a ditch", () => InDitch("Diamond", 6, 1)), C("Diamond, road on raised land", () => InDitch("Diamond", 8, 0)) };
                case "joined ends": return new[] { C("Diamond, its road", () => Joining("Diamond", true, "Medium Road", 0)), C("Diamond, its highway", () => Joining("Diamond", false, Lay.kHighway, 24)), C("Trumpet, a highway with two lanes", () => Joining("Trumpet", false, "Highway Oneway - 2 lanes", 24)), C("Cloverleaf, a two-way highway", () => Joining("Cloverleaf", false, Lay.kTwoway, 0)), C("Cloverleaf, one end alone with Shift", () => Bending("Cloverleaf")), C("Cloverleaf, close ends join when it is placed", () => Closing("Cloverleaf")) };
                case "undo": return Undos();
                case "lanes": return Lanes();
                case "angles": return Angles();
                case "hill": return Catalog.Tiles.Where(t => t.type != null).Select(t => C(t.title, () => Hill(t)));
                case "clean-up": return new[] { C("one interchange", () => Clean(false)), C("whole city", () => Clean(true)) };
                case "saved": return new[] { C("save and load", Saved) };
                case "paint": return Paints();
                case "my city": return new[] { C("whole city", MyCity) };
                default: return Additions(name);
            }
        }

        // ---- parts of cases ----

        private void Answer(string what, JObject told) => m_To.Is(what, m_Tool.Buildable && m_Tool.Plan?.Broken == false, m_Tool.Buildable && m_Tool.Plan?.Broken == false ? $"{told["type"]}, {told["across_m"]} m, {told["took_s"]} s" : Why(told), told);

        /// <summary>Builds what is shown, compares what stands there then, and takes a picture. click: placed with a click on the map first, which may not build it.</summary>
        private IEnumerator Build(bool click, bool picture = true)
        {
            var plan = m_Tool.Plan; var rules = m_Tool.Ruled; if (plan == null || !m_Tool.Buildable || plan.Broken) yield break; // a plan that does not fit is shown, and not built
            if (click) { m_Hand.Click(); yield return Frames(10); m_To.Is("a click places it and builds nothing", m_Tool.Placed && !m_Tool.JustBuilt); yield return Rest(); if (!m_Tool.Buildable) { m_To.Is("it can be built once it is placed", false, Why(Told())); yield break; } plan = m_Tool.Plan; rules = m_Tool.Ruled; }
            m_Tool.Set("build", 1); yield return Until(() => m_Tool.JustBuilt, 5); if (!m_To.Is("is built", m_Tool.JustBuilt)) yield break;
            m_Hand.at = null; yield return Frames(10); yield return Until(() => !m_Rules.Busy, 25); yield return Frames(20); Compare(plan, rules, "");
            // The game drops a setting against lights that it finds needless, and puts the lights there the next time. So twice.
            if (rules != null && plan.type == "Diverging diamond") { World.GetOrCreateSystemManaged<TouchSystem>().Enabled = true; for (int i = 0; i < 2; i++) yield return Renew(m_Rules.AtRamps(plan)); Compare(plan, rules, ", after a road beside it changed"); }
            if (picture) yield return Shot("built", plan); m_Built = plan; m_BuiltRules = rules;
        }
        private Drawn m_Built; private Rules m_BuiltRules;

        private void Compare(Drawn plan, Rules rules, string when)
        {
            var s = m_Rules.Look(plan, rules); m_To.Is("every node stands where it was planned" + when, s.found == s.nodes, $"{s.found} of {s.nodes}{(s.joined > 0 ? $", {s.joined} of them inside a road that goes on" : "")}{(s.gone.Count > 0 ? ": " + string.Join("; ", s.gone.Take(6)) : "")}"); m_To.Is("every way through can be driven" + when, s.ways > 0 && s.driven == s.ways, $"{s.driven} of {s.ways}{(s.cut.Count > 0 ? ", not " + string.Join("; ", s.cut.Take(6)) : "")}", s.stops.Count == 0 ? null : new JObject { ["not everywhere"] = new JArray(s.stops) });
            if (s.lights + s.dark > 0) m_To.Is("traffic lights are where they should be" + when, s.lit == s.lights && s.darkLit == 0, $"{s.lit} of {s.lights}, and {s.darkLit} too many"); if (s.bare > 0) m_To.Is("no crosswalk lies across the road" + when, s.painted == 0, $"{s.painted} of {s.bare} are still there"); if (s.sides > 0) m_To.Is("people get along the road on both sides" + when, s.walked == s.sides, $"{s.walked} of {s.sides}");
            if (s.onto > 0 && rules != null) m_To.Is("no traffic lights on the ramps onto the highway" + when, s.onto == 4 && s.ontoLit == 0, $"{s.ontoLit} of {s.onto}"); if (rules == null) return;
            m_To.Is("every junction has the planned roads" + when, s.unmatched.Count == 0, s.unmatched.Count == 0 ? $"{s.matched}" : string.Join("; ", s.unmatched.Take(6))); m_To.Is("no wanted turn is missing" + when, s.missing.Count == 0, s.missing.Count == 0 ? null : string.Join("; ", s.missing.Take(8)), s.lanes.Count == 0 ? null : new JObject { ["lanes"] = new JArray(s.lanes) }); if (s.rare.Count > 0) m_To.Add("a wanted turn is only there as one the game calls unsafe" + when, Results.kLook, $"{s.rare.Count}: " + string.Join("; ", s.rare.Take(8)));
            m_To.Add("no other turn is open" + when, s.extra.Count == 0 ? Results.kPass : Results.kLook, s.extra.Count == 0 ? null : $"{s.extra.Count}: " + string.Join("; ", s.extra.Take(8)));
            if (OtherMod.Traffic.On || OtherMod.Manager.On) m_To.Add("the traffic mods got their rules" + when, Results.kPass, $"lanes at {s.connected} junctions, right of way at {s.priorities}, phases at {s.groups}");
        }

        // ---- first ----

        private IEnumerator First()
        {
            yield return Find(false); yield return Pick("Diamond"); yield return Aim(m_Field); var told = Told(); Answer("the game takes a diamond", told); yield return Shot("preview", m_Tool.Plan); yield return Build(true); yield return Empty();
            m_To.Is("the field is empty again", !Roads().Any(r => !m_Start.Contains(r.id) && !r.owned));
        }

        /// <summary>The panels in the game's own browser, and whether what they send arrives.</summary>
        private IEnumerator Panels()
        {
            yield return Find(false); yield return Pick("Diamond"); yield return Aim(m_Field); yield return Shot("before it is placed", m_Tool.Plan); m_Tool.Set("placed", 1); yield return Frames(5); yield return Rest(); yield return Shot("simple", m_Tool.Plan);
            m_Tool.Set("advanced", 1); yield return Shot("advanced", m_Tool.Plan);
            double was = m_Tool.choice.angle, to = 80; if (!Script($"engine.trigger('instachange.set', 'angle', {to});")) { m_To.Add("a panel's setting arrives", Results.kLook, "a script could not be run in the panels"); yield break; }
            yield return Until(() => Math.Abs(m_Tool.choice.angle - to) < 0.01, 3); m_To.Is("a panel's setting arrives", Math.Abs(m_Tool.choice.angle - to) < 0.01, $"angle {was} to {m_Tool.choice.angle}"); yield return Rest(); m_Tool.Renew();
        }

        /// <summary>How smooth it is while the preview goes along, for a small type and a large one.</summary>
        private IEnumerator Follow()
        {
            yield return Find(false);
            foreach (string type in new[] { "Diamond", "Stack" })
            {
                yield return Pick(type); yield return Aim(m_Field); yield return Frames(30); m_WorstFrame = m_FrameSum = 0; m_FrameCount = 0; yield return Wait(3); string rests = Speed(); m_WorstFrame = m_FrameSum = 0; m_FrameCount = 0; float from = Now;
                while (Now - from < 5) { double a = (Now - from) * 1.2; m_Hand.at = Ground(m_Field + new V(250 * Math.Cos(a) - 250, 250 * Math.Sin(a))); yield return null; }
                double mean = m_FrameSum / Math.Max(1, m_FrameCount), worst = m_WorstFrame; m_To.Add(type + ": frames while it follows", mean < 0.06 && worst < 0.4 ? Results.kPass : Results.kLook, $"{Speed()}, at rest {rests}");
            }
        }

        private string Speed() => FormattableString.Invariant($"{m_FrameCount / Math.Max(0.01, m_FrameSum):0} a second, the longest {m_WorstFrame * 1000:0} ms");

        // ---- types ----

        private IEnumerator Type(Catalog.Tile tile)
        {
            yield return Find(false); yield return Pick(tile.type); yield return Aim(m_Field); var told = Told(); Answer("the game takes it", told); if (!m_Tool.Buildable) yield return Shot("refused", m_Tool.Plan); yield return Build(true); yield return Empty();
        }

        // ---- roads that are there ----

        private double Out => Math.Min(1500, m_Half) - 60;

        private static readonly int[] kSix = { 70, 80, 90, 100, 110 };

        private IEnumerable<KeyValuePair<string, Script_>> There(News news)
        {
            string[] roads = { "Diamond", "Single point (SPUI)", "Diverging diamond", "Dogbone", "Double roundabout", "Partial cloverleaf A", "Trumpet", "Turbine" }, cross = { null, "Turbine", "Cloverstack", "Pinavia", "Roundabout, three levels" }; var r = List(); const string h = Lay.kHighway, spui = "Single point (SPUI)"; Func<string, string> title = t => t ?? "Best fit";
            Action<string, string, Func<Lay[]>, Action> add = (t, where, lay, set) => { if (t == null || Catalog.Tiles.Any(x => x.type == t)) r.Add(C(title(t) + where, () => On(t, lay, set))); };
            foreach (string t in roads) add(t, " on a highway", () => new[] { New().Way(h, m_Field, 0, -Out, Out) }, null);
            // New types that are not among those above, each on roads that it is for.
            foreach (var x in Catalog.Tiles.Where(x => x.type != null && news != null && news.Types.Any(n => n == x.type || n == x.title) && !roads.Contains(x.type) && !cross.Contains(x.type))) if (x.Recipe.joins == "cross") add(x.type, " where two highways cross on two levels", () => new[] { New().Way(h, m_Field, 0, -Out, Out), New().Way(h, m_Field, 90, -Out, Out, 24, 0, Lay.kOver) }, null); else add(x.type, " on a highway", () => new[] { New().Way(h, m_Field, 0, -Out, Out) }, null);
            // Bent highways, where the game refused single points.
            foreach (double radius in new[] { 1500.0, 900 }) foreach (string t in new[] { spui, "Diamond" }) add(t, $" on a bend of {radius} m", () => new[] { New().Way(h, m_Field, 0, -Out, Out, 24, radius) }, null);
            foreach (int n in new[] { 1, 3 }) add(spui, $" on a bend of 900 m, road with {n} lanes each way", () => new[] { New().Way(h, m_Field, 0, -Out, Out, 24, 900) }, () => m_Tool.Set("roadLanes", n));
            foreach (string t in cross) add(t, " where two highways cross on two levels", () => new[] { New().Way(h, m_Field, 0, -Out, Out), New().Way(h, m_Field, 90, -Out, Out, 24, 0, Lay.kOver) }, null);
            foreach (string t in cross) add(t, " where two highways cross on one level", () => new[] { New().Way(h, m_Field, 0, -Out, Out), New().Way(h, m_Field, 90, -Out, Out) }, null);
            foreach (string road in new[] { "Medium Road", "Large Road" }) foreach (string t in new[] { null, "Diamond", spui }) add(t, $" where a {road.ToLowerInvariant()} crosses", () => new[] { New().Way(h, m_Field, 0, -Out, Out), New().Way(road, m_Field, 90, -Out, Out, 0) }, null);
            foreach (string t in new[] { "Diamond", "Trumpet", "Double roundabout" }) add(t, " on a two-way highway", () => new[] { New().Way(Lay.kTwoway, m_Field, 0, -Out, Out, 0) }, null);
            // Both directions right beside each other, as many cities have them, and a two-way highway that gets five lanes: one of them was lifted over the other. Only the game says whether it takes roads so close.
            foreach (string t in new[] { "Trumpet", "Cloverleaf" })
            {
                foreach (double radius in new[] { 0.0, 1500 }) foreach (int n in new[] { 0, 5 }) r.Add(C($"{t}, both directions side by side{(radius > 0 ? $" on a bend of {radius} m" : "")}{(n > 0 ? $", now {n} lanes" : "")}", () => Beside(t, by => New().Way(h, m_Field, 0, -Out, Out, Here.Named(h, out _).width + by, radius), n)));
                r.Add(C(t + " on a two-way highway with four lanes, now 5 lanes each way", () => Beside(t, _ => New().Way("Highway Twoway - 4 lanes", m_Field, 0, -Out, Out, 0), 5)));
            }
            // A single point on a bent highway on a slope, and with a road of six lanes at all angles: the cause for the game's no there is likely, not proven.
            foreach (double radius in new[] { 1500.0, 900 }) foreach (int n in new[] { 2, 3 }) r.Add(C($"{spui} on a bend of {radius} m on a slope, road with {n} lanes each way", () => On(spui, () => new[] { New().Way(h, m_Hill, 0, -640, 640, 24, radius) }, () => m_Tool.Set("roadLanes", n), true)));
            foreach (int a in kSix) add(spui, $" on a highway, six-lane road at {a} degrees", () => new[] { New().Way(h, m_Field, 0, -Out, Out) }, () => { m_Tool.Set("roadLanes", 3); m_Tool.Set("angle", a); });
            add(spui, " on an avenue", () => new[] { New().Way("Large Road", m_Field, 0, -Out, Out, 0) }, null);
            return r;
        }

        private Lay New() => new Lay(p => Here.Ground(p), m_Tool.choice.left);

        /// <summary>Lays roads, one lot after the other so that they meet as when a player draws them, points at the middle of the field, builds and compares.</summary>
        private IEnumerator On(string type, Func<Lay[]> roads, Action set, bool hill = false)
        {
            yield return Find(hill); V at = hill ? m_Hill : m_Field; yield return Empty(); foreach (var l in roads()) { yield return Put(l.roads); if (m_Layer.Built) continue; m_To.Add("the test's own roads stand", Results.kLook, "the game refused them, so this case says nothing about the mod"); yield return Empty(); yield break; }
            yield return Pick(type); set?.Invoke(); yield return Aim(at); var told = Told(); var aim = m_Tool.Target;
            m_To.Is("the tool sees the roads that are there", aim != null && (!aim.Free || aim.star != null), aim == null ? "it points at nothing" : $"highway {(aim.highway != null ? "yes" : "no")}, second {(aim.second != null ? "yes" : "no")}");
            yield return Shot("preview", m_Tool.Plan); Answer("the game takes it", told); yield return Build(true); yield return Empty();
        }

        /// <summary>Both directions of the highway lie close beside each other and stay on one level. lanes: 0 leaves them as they are.</summary>
        private IEnumerator Beside(string type, Func<double, Lay> road, int lanes)
        {
            // The game refused them 0.1 m apart on 29 December 2026. So they are laid as close as it takes them.
            bool stands = false; yield return Find(false); yield return Empty(); foreach (double by in new[] { 0.1, 0.5, 1, 1.5, 2.5 }) { yield return Put(road(by).roads); stands = m_Layer.Built; if (!stands) { yield return Empty(); continue; } m_To.Add("the test's own roads stand", Results.kPass, FormattableString.Invariant($"both directions {by:0.0} m apart, or on one road")); break; }
            if (!stands) { m_To.Add("the test's own roads stand", Results.kLook, "the game refused them, so this case says nothing about the mod"); yield return Empty(); yield break; }
            yield return Pick(type); yield return Aim(m_Field); if (lanes > 0) { m_Tool.Set("lanes", lanes); yield return Rest(); yield return Aim(m_Field); } var told = Told(); var plan = m_Tool.Plan;
            if (plan != null) { double apart = Uneven(plan, out int looked); m_To.Add("both directions lie on one level", looked == 0 ? Results.kLook : apart < 0.5 ? Results.kPass : Results.kFail, looked == 0 ? "the plan has no two directions beside each other" : FormattableString.Invariant($"{apart:0.0} m at most, at {looked} places")); }
            yield return Shot("preview", plan); Answer("the game takes it", told); yield return Build(true); yield return Empty();
        }

        /// <summary>How much higher one direction of the first highway lies than the other at most, where they run beside each other.</summary>
        private static double Uneven(Drawn plan, out int looked)
        {
            Func<char, List<P>> on = way => plan.roads.Where(x => x.track != null && x.track.Length > 1 && x.track[0] == 'A' && x.track[1] == way).SelectMany(x => { var c = new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]); return Enumerable.Range(0, 11).Select(i => c.At(i / 10.0)); }).ToList();
            var other = on('-'); double most = 0; looked = 0; if (other.Count == 0) return 0;
            foreach (var p in on('+')) { var q = other.OrderBy(x => (x.Flat - p.Flat).Length).First(); if ((q.Flat - p.Flat).Length > 40) continue; looked++; most = Math.Max(most, Math.Abs(q.y - p.y)); }
            return most;
        }

        // ---- options ----

        /// <summary>Settings that give a type other roads: ramps with two lanes, roundabouts, a corner without a loop, a lane that ends as an exit. And two interchanges that share a lane.</summary>
        private IEnumerable<KeyValuePair<string, Script_>> Options()
        {
            var r = List(); Action<string, string, string, double, Action> add = (type, what, setting, to, more) => { if (Catalog.Tiles.Any(t => t.type == type)) r.Add(C($"{type}, {what}", () => With(type, () => { m_Tool.Set("fix:" + setting, to); more?.Invoke(); }))); };
            foreach (string t in new[] { "Diamond", "Diverging diamond", "Stack", "Turbine", "Trumpet" }) add(t, "ramps with two lanes", "ramp_lanes", 2, null);
            foreach (string t in new[] { "Diamond", "Partial cloverleaf A" }) foreach (int n in new[] { 1, 3 }) add(t, n == 1 ? "roundabout on one side" : "roundabouts on both sides", "roundabouts", n, null);
            add("Road cloverleaf", "a corner without loop", "open_corner", 1, null);
            foreach (string t in new[] { "Diamond", "Cloverstack" }) { add(t, "lane ends at exit", "lane_drop", 1, null); add(t, "lane ends at exit for good", "lane_drop", 1, () => m_Tool.Set("fix:lane_back", 0)); }
            foreach (string t in new[] { "Diamond", "Cloverleaf" }) add(t, "a longer entry lane", "entry_lane", 310, null);
            // From there the key goes on to the next multiple of the game's own step.
            foreach (string t in new[] { "Diamond", "Cloverleaf", "Turbine" }) foreach (bool up in new[] { true, false }) if (Catalog.Tiles.Any(x => x.type == t)) r.Add(C($"{t}, {(up ? "raised" : "lowered")}", () => With(t, () => { m_Tool.choice.elevation = up ? 9 : -4; m_Tool.Set("elevation", up ? 1 : 0); })));
            r.Add(C("Cloverleaf, on land that another one left", Used)); r.Add(C("Diamond, raised inside a Pinavia", Inside)); r.Add(C("Diamond, one lane through two of them", Near)); return r;
        }

        /// <summary>The only one on used land, as a player has it who takes an interchange away: the cuttings of a lowered one stay. The game may refuse it for the land's sake, so that is only to look at.</summary>
        private IEnumerator Used()
        {
            yield return Find(false); yield return Empty(); yield return Pick("Diamond"); m_Tool.choice.elevation = -4; m_Tool.Set("elevation", 0); yield return Aim(m_Field); Answer("the game takes the lowered one", Told()); yield return Build(true, false); yield return Empty(false); yield return Frames(30);
            double deep = Range(Here, m_Field, m_Half); m_To.Add("its land stays", deep > 1 ? Results.kPass : Results.kLook, FormattableString.Invariant($"{deep:0.0} m up and down")); yield return Pick("Cloverleaf"); yield return Aim(m_Field); var told = Told(); bool good = m_Tool.Buildable && m_Tool.Plan?.Broken == false;
            m_To.Add("the game takes the next one", good ? Results.kPass : Results.kLook, good ? null : Why(told), told); yield return Shot("preview", m_Tool.Plan); yield return Build(true); yield return Empty();
        }

        /// <summary>One interchange above another one that is built (owner, 27 December 2026).</summary>
        private IEnumerator Inside()
        {
            yield return Find(false); yield return Empty(); yield return Pick("Pinavia"); yield return Aim(m_Field); Answer("the game takes the Pinavia", Told()); yield return Build(true, false);
            yield return Pick("Diamond"); m_Tool.Set("rotation", 45); m_Tool.choice.elevation = 15; m_Tool.Set("elevation", 1); yield return Aim(m_Field); var told = Told(); Answer("the game takes the one above it", told); yield return Shot("preview", m_Tool.Plan); yield return Build(true); yield return Empty();
        }

        private IEnumerator With(string type, Action set)
        {
            yield return Find(false); yield return Empty(); yield return Pick(type); set(); yield return Aim(m_Field); var told = Told(); Answer("the game takes it", told); yield return Shot("preview", m_Tool.Plan); yield return Build(true); yield return Empty();
        }

        /// <summary>Two diamonds on one highway, close enough that the lane between them runs from the entry of one to the exit of the other.</summary>
        private IEnumerator Near()
        {
            const double apart = 640; yield return Find(false); yield return Empty(); var l = New().Way(Lay.kHighway, m_Field, 0, -Out, Out); yield return Put(l.roads); if (!m_Layer.Built) { m_To.Add("the test's own roads stand", Results.kLook, "the game refused them, so this case says nothing about the mod"); yield return Empty(); yield break; }
            foreach (int side in new[] { -1, 1 })
            {
                yield return Pick("Diamond"); yield return Aim(m_Field + new V(0, side * apart / 2)); var told = Told(); Answer(side < 0 ? "the game takes the first" : "the game takes the second", told); if (side > 0) yield return Shot("preview", m_Tool.Plan); yield return Build(true, side > 0);
            }
            yield return Empty();
        }

        // ---- shaping ----

        /// <summary>Once placed: every handle dragged, every arrow clicked, sliders set to where their marks end, sizes and bends, and what lights up for each setting. Apart, so that none takes too long.</summary>
        private IEnumerable<KeyValuePair<string, Script_>> Shaping(string type) => new[]
        {
            C(type + ", what lights up", () => Shape(type, v => Lights(type, v))), C(type + ", points", () => Shape(type, Handles)), C(type + ", points of one ramp", () => Shape(type, v => Alone(2))), C(type + ", roads swung and bent", () => Shape(type, v => Roads(v))), C(type + ", arrows", () => Shape(type, Arrows)),
            C(type + ", sliders", () => Shape(type, v => Sliders(type))), C(type + ", size and bends", () => Shape(type, Bends)), C(type + ", built when shaped", () => Shape(type, v => Shaped()))
        };

        private IEnumerator Shape(string type, Func<double, IEnumerator> part)
        {
            yield return Find(false); yield return Empty(); yield return Pick(type); yield return Aim(m_Field); m_Tool.Set("placed", 1); m_Tool.Set("advanced", 1); yield return Frames(3); yield return Rest();
            if (m_Tool.Plan == null) { Answer("there is a plan to shape", Told()); yield break; } double view = Math.Max(300, m_Tool.Plan.across * 1.1); m_Angle = 75; Frame(m_Tool.Plan, 75); yield return Wait(1); yield return part(view);
        }

        /// <summary>One with other lanes and a point dragged, built with the button.</summary>
        private IEnumerator Shaped()
        {
            m_Tool.Set("roadLanes", 3); yield return Frames(2); yield return Rest(); var h = m_Tool.Handles.Where(x => x.knob != Settings.kStub).ToList(); if (h.Count > 0) yield return Drag(h[0], 8, "dragging " + h[0].knob, false, 0);
            if (m_Tool.Buildable) yield return Build(false); else m_To.Add("the shaped one can be built", Results.kLook, Why(Told())); yield return Empty();
        }

        /// <summary>Lets go of all that was set, at the same place.</summary>
        private IEnumerator Again() { m_Hand.over = null; m_Hand.held = m_Hand.alone = m_Hand.other = false; m_Tool.Set("reset", 1); yield return Frames(2); yield return Rest(); }

        /// <summary>What a change did: that it came out as set, and that all other sizes stayed.</summary>
        private void Kept(string what, string name, double to, Dictionary<string, double> before, string except = null)
        {
            var plan = m_Tool.Plan; bool fixed_ = m_Tool.choice.Fixed(name, out double got); m_To.Is(what + " is set", fixed_ && Math.Abs(got - to) <= Math.Max(1.1, Math.Abs(to) * 0.01), fixed_ ? FormattableString.Invariant($"{to:0.#}, and it is {got:0.#}") : "nothing was set"); if (plan == null) { m_To.Is(what + " shows a plan", false, Why(Told())); return; }
            var changed = Results.Changed(before, plan.used, except ?? name); bool gave = m_Tool.choice.Gave, outward = changed.Count == 1 && before.TryGetValue(Drawn.kJunction, out double near) && plan.used.TryGetValue(Drawn.kJunction, out double far) && far > near + 0.1; // a wider ring moves the junctions out: Choice.MoveOut
            m_To.Is(what + " leaves the other sizes alone, or they had to give way", changed.Count == 0 || gave || outward, changed.Count == 0 ? null : (gave || outward ? "they gave way: " : "") + string.Join(", ", changed.Take(6)));
            // Where it no longer fits the nearest plan is shown, and the game marks what it does not take.
            bool taken = m_Tool.Buildable && !plan.Broken; m_To.Add(what + ", the answer", taken ? Results.kPass : Results.kLook, taken ? "fits" : $"{(plan.Broken ? "breaks " + string.Join(", ", plan.breaks.Take(3)) : "refused")}, {m_Tool.Red()} roads red");
        }

        private const int kHandles = 7;

        private IEnumerator Handles(double view)
        {
            yield return Frames(3); var all = m_Tool.Handles.Where(h => h.knob != Drawn.kBend).GroupBy(h => h.knob).SelectMany(g => g.Take(2)).Take(kHandles).ToList(); int pictures = 0; m_To.Is("there are points to drag", all.Count > 0, $"{m_Tool.Handles.Count}, for {string.Join(", ", m_Tool.Handles.Select(h => h.knob).Distinct())}");
            for (int i = 0; i < all.Count; i++) foreach (double by in new[] { 12.0, -12 })
            {
                yield return Again(); yield return Drag(all[i], by, $"dragging {all[i].knob} {i + 1} by {by} m", false, pictures++ < 2 ? view : 0);
            }
        }

        /// <summary>Ramps that are taken themselves: pulled aside, all of its kind go along, and with Shift none does.</summary>
        private IEnumerator Ramps(double view)
        {
            foreach (bool alone in new[] { false, true }) foreach (string ramp in m_Tool.Plan.can.OrderBy(x => x, StringComparer.Ordinal).Take(2).ToList())
            {
                yield return Again(); var plan = m_Tool.Plan; if (plan == null) yield break; string what = alone ? $"{ramp} pulled with Shift" : $"{ramp} pulled"; var alike = Alike.Of(plan, ramp).Select(x => x.ramp).ToList(); var line = Pointed.Spots(plan).Where(x => x.thing == ramp).ToList(); if (line.Count < 4) continue; int i = (int)(line.Count * 0.35); P at = line[i].at; V way = line[i + 1].at.Flat - line[i - 1].at.Flat; way = way * (1 / Math.Max(1e-3, way.Length));
                m_Hand.alone = alone; m_Hand.at = m_Hand.over = at; yield return Frames(3); if (!m_Tool.OverRamp) { m_To.Add(what, Results.kLook, "the pointer does not find it"); continue; }
                m_Hand.held = true; m_Hand.Click(); yield return Until(() => m_Tool.Taken != null, 2); if (!m_To.Is(what + ": it is taken", m_Tool.Taken != null)) { m_Hand.held = false; continue; }
                V by = new V(way.z, -way.x) * 25; if ((at.Flat + by - plan.aim.at).Length < (at.Flat - plan.aim.at).Length) by = by * -1; yield return Pull(new Drawn.Handle { at = at }, by, what); yield return Shot(what + " held", m_Tool.Plan, 75);
                m_Hand.held = false; yield return Frames(3); yield return Rest(); var told = Told(); bool done = m_Tool.Plan != null && m_Tool.Plan.pulls.TryGetValue(ramp, out var p) && Math.Abs(p.came) > 5; m_To.Is(what + " is set", done, done ? null : Why(told), told);
                if (done && alike.Count > 0) { var along = alike.Where(m_Tool.Plan.pulls.ContainsKey).ToList(); bool right = along.Count == (alone ? 0 : alike.Count); m_To.Is(what + (alone ? ": no other goes along" : ": all of its kind go along"), right, right ? null : $"{along.Count} of {alike.Count} do"); }
                m_To.Add(what + ": the game takes it", m_Tool.Buildable && !m_Tool.Plan.Broken ? Results.kPass : Results.kLook, m_Tool.Buildable ? null : Why(told)); yield return Shot(what + " let go", m_Tool.Plan, 75);
            }
            m_Hand.alone = false;
        }

        /// <summary>The end of a road is pulled to the open end of another one and joins it, stays through a small pull, comes loose with a firm one and joins again. Then all of it is built.</summary>
        private IEnumerator Joining(string type, bool second, string prefab, double gap)
        {
            const double kOut = 760;
            yield return Find(false); yield return Empty(); yield return Pick(type); yield return Aim(m_Field); var h = m_Tool.Handles.FirstOrDefault(x => x.knob == Settings.kStub && x.Second == second && !x.turns); if (h.knob == null) { Answer("there is an end to pull", Told()); yield break; }
            V way = h.at.Flat - m_Tool.Plan.aim.at; way = way * (1 / way.Length); V end = m_Field + way * kOut; yield return Put(New().Way(prefab, end, Instachange.Aim.Compass(way), 0, 240, gap).roads); if (!m_Layer.Built) { m_To.Add("the test's own roads stand", Results.kLook, "the game refused them, so this case says nothing about the mod"); yield return Empty(); yield break; }
            yield return Pick(type); yield return Aim(m_Field); m_Tool.Set("placed", 1); yield return Frames(3); yield return Rest(); m_Framed = null; Turn(m_Field + way * 400, 1200, 75); yield return Wait(1);
            foreach (var x in new[] { new { what = "pulled to the open end", to = end, joined = true }, new { what = "a small pull", to = end - way * 30, joined = true }, new { what = "a firm pull", to = end - way * 140, joined = false }, new { what = "joined again", to = end, joined = true } })
            {
                h = m_Tool.Handles.FirstOrDefault(y => y.knob == Settings.kStub && y.Second == second && (y.at.Flat - m_Field).Dot(way) > 0); if (h.knob == null) { m_To.Is(x.what + ": the end has a point", false); break; } m_Hand.at = m_Hand.over = h.at; yield return Frames(3); m_Hand.held = true; m_Hand.Click(); yield return Until(() => m_Tool.Taken != null, 2);
                if (!m_To.Is(x.what + ": it is taken", m_Tool.Taken != null)) { m_Hand.held = false; break; } yield return Pull(h, x.to - h.at.Flat, x.what); string said = m_Tool.Joined; if (x.joined) yield return Shot(x.what + " held", m_Tool.Plan, 75); m_Hand.held = false; yield return Frames(3); yield return Rest();
                int n = m_Tool.Plan?.snapped.Count ?? 0; m_To.Is(x.what + (x.joined ? ": it is joined" : ": it is loose"), n == (x.joined ? 1 : 0), $"{n} joined ends, the pointer says {said ?? "nothing"}"); if (m_Tool.Plan == null) break;
            }
            Answer("the game takes it", Told()); yield return Shot("joined", m_Tool.Plan, 75); yield return Build(false); yield return Empty();
        }

        /// <summary>Open ends 20 m beyond the road ends: with the option off, as it is from the start, they stay apart, and with it on they join when it is placed. Then it is built.</summary>
        private IEnumerator Closing(string type)
        {
            yield return Find(false); yield return Empty(); yield return Pick(type); yield return Aim(m_Field); var plan = m_Tool.Plan; if (plan == null || plan.ends.Count == 0) { Answer("there are ends", Told()); yield break; }
            var lay = New(); foreach (var e in plan.ends) { V way = e.at.Flat - plan.aim.at; way = way * (1 / way.Length); lay = lay.Way(Lay.kHighway, e.at.Flat + way * 20, Instachange.Aim.Compass(way), 0, 240); } yield return Put(lay.roads); if (!m_Layer.Built) { m_To.Add("the test's own roads stand", Results.kLook, "the game refused them, so this case says nothing about the mod"); yield return Empty(); yield break; }
            foreach (bool on in new[] { false, true })
            {
                yield return Pick(type); m_Tool.Set("snapEnds", on ? 1 : 0); yield return Aim(m_Field); m_Tool.Set("placed", 1); yield return Frames(3); yield return Rest(); int n = m_Tool.Plan?.snapped.Count ?? 0; m_To.Is(on ? "with the option on they join" : "with the option off nothing joins", on ? n == plan.ends.Count : n == 0, $"{n} of {plan.ends.Count} joined"); if (!on) m_Tool.Set("placed", 0);
            }
            Answer("the game takes it", Told()); yield return Shot("joined", m_Tool.Plan, 75); yield return Build(false); m_Tool.Set("snapEnds", 0); yield return Empty();
        }

        /// <summary>The end of a road pulled aside with Shift: only that leg goes along, and the interchange does not turn. Then it is built.</summary>
        private IEnumerator Bending(string type)
        {
            yield return Find(false); yield return Empty(); yield return Pick(type); yield return Aim(m_Field); m_Tool.Set("placed", 1); yield return Frames(3); yield return Rest(); var plan = m_Tool.Plan; var h = m_Tool.Handles.FirstOrDefault(x => x.knob == Settings.kStub && !x.turns); if (h.knob == null) { Answer("there is an end to pull", Told()); yield break; }
            V way = h.at.Flat - m_Field; way = way * (1 / way.Length); V by = way * 250 + new V(way.z, -way.x) * 150; m_Framed = null; Turn(m_Field + way * 400, 1200, 75); yield return Wait(1); m_Hand.alone = true; m_Hand.at = m_Hand.over = h.at; yield return Frames(3); m_Hand.held = true; m_Hand.Click(); yield return Until(() => m_Tool.Taken != null, 2);
            if (m_To.Is("it is taken", m_Tool.Taken != null)) { yield return Pull(h, by, "pulled aside with Shift"); yield return Shot("bent held", m_Tool.Plan, 75); }
            m_Hand.held = false; yield return Frames(3); yield return Rest(); m_Hand.alone = false; var now = m_Tool.Plan; if (now == null) { Answer("a leg is bent", Told()); yield break; }
            foreach (var e in plan.ends) { var o = now.ends.FirstOrDefault(x => x.own == e.own); double off = o.own == null ? 1e6 : (o.at.Flat - e.at.Flat - (e.own == h.own ? by : new V())).Length; m_To.Is(e.own == h.own ? "it is where the pointer was" : e.End + " stays", off < 12, FormattableString.Invariant($"{off:0} m off")); }
            Answer("the game takes it", Told()); yield return Shot("bent", now, 75); yield return Build(false); yield return Empty();
        }

        private IEnumerator Drag(Drawn.Handle was, double by, string what, bool alone, double view)
        {
            // After a new search the same size may stand somewhere else.
            var found = m_Tool.Handles.Where(x => x.knob == was.knob && x.own == was.own).OrderBy(x => (x.at.Flat - was.at.Flat).Length).ToList(); if (found.Count == 0) { m_To.Add(what, Results.kLook, "it is not there any more"); yield break; }
            var h = found[0]; var before = new Dictionary<string, double>(m_Tool.Plan.used); var middle = m_Tool.Plan.aim.at; var way = h.at.Flat - middle; way = way * (1 / Math.Max(1, way.Length)); m_Hand.alone = alone; m_Hand.at = m_Hand.over = h.at; yield return Frames(3);
            if (m_Tool.Under == null || m_Tool.Under.Value.knob != h.knob) { m_To.Add(what, Results.kLook, m_Tool.Under == null ? "the pointer does not find it" : $"{m_Tool.Under.Value.knob} lies at the same place on the screen"); yield break; }
            m_Hand.held = true; m_Hand.Click(); yield return Until(() => m_Tool.Taken != null, 2); if (!m_To.Is(what + ": it is taken", m_Tool.Taken != null)) { m_Hand.held = false; yield break; }
            yield return Pull(h, way * by, what);
            if (view > 0) yield return Shot(what + " held", m_Tool.Plan, 75); m_Tool.Dragging(out string knob, out double to); m_Hand.held = false; yield return Frames(3); yield return Rest();
            string name = alone ? h.own ?? h.knob : knob; if (h.knob == Settings.kStub && !alone) name = h.knob; // Without Shift all ends of roads get longer together.
            if (Math.Abs(to - h.value) < 0.06) { m_To.Add(what + " is set", Results.kPass, FormattableString.Invariant($"it is at its end already, {to:0.#}, and stays there")); if (view > 0) yield return Shot(what + " let go", m_Tool.Plan, 75); yield break; }
            if (m_Tool.WentBack(out double good) && Math.Abs(good - to) > 1.1) { m_To.Add(what + " is set", Results.kLook, FormattableString.Invariant($"nothing can be drawn at {to:0.#}, so it went back to {good:0.#}")); to = good; }
            // The outer ramps go in or out together, each from its own distance.
            if (h.knob == Settings.kOuter && h.own != null) Kept(what, h.own, to, before, alone ? null : Settings.kOuter); else if (!alone && h.own != null && name != h.own && m_Tool.choice.Fixed(h.own, out _)) Kept(what, h.own, to, before, name); /* one with a size of its own goes along from there */ else Kept(what, name, to, before); if (view > 0) yield return Shot(what + " let go", m_Tool.Plan, 75);
        }

        /// <summary>Moves the held pointer over about two seconds, and looks whether the interchange comes along meanwhile.</summary>
        private IEnumerator Pull(Drawn.Handle h, V by, string what)
        {
            var seen = new HashSet<Drawn>(); var was = m_Tool.Plan; for (int i = 1; i <= 40; i++) { m_Hand.at = m_Hand.over = new P(h.at.Flat + by * (i / 40.0), h.at.y); yield return Wait(0.04f); if (m_Tool.Plan != null && m_Tool.Plan != was) seen.Add(m_Tool.Plan); }
            yield return Wait(0.3f); if (m_Tool.Plan != null && m_Tool.Plan != was) seen.Add(m_Tool.Plan); m_To.Add(what + ": the interchange comes along", seen.Count > 1 ? Results.kPass : Results.kLook, $"{seen.Count} plans while it was held");
            // The lines at the mouse show what comes, so once both rest they have to lie on the road.
            if (Outline.Has(h) && by.Length > 1 && m_Tool.Taken != null) { yield return Until(() => m_Tool.LinesOff is double d && d < Outline.kThere, 1.5f); if (!m_Tool.HasLines) m_To.Is(what + ": lines show where it goes", false); else if (m_Tool.LinesOff is double off) m_To.Add(what + ": the lines lie where the road does", off < Outline.kThere ? Results.kPass : Results.kLook, FormattableString.Invariant($"{off:0.0} m off")); }
        }

        /// <summary>Its end pulled to the side bends that side of a road, and nothing turns: the other ends stay. Then the bends.</summary>
        private IEnumerator Roads(double view)
        {
            yield return Again(); foreach (bool second in new[] { false, true })
            {
                yield return Again(); var h = m_Tool.Handles.FirstOrDefault(x => x.Swings && x.Second == second); if (h.knob == null) continue; string what = second ? "the second road's end pulled to the side" : "the first road's end pulled to the side"; var ends = m_Tool.Plan.ends.ToList(); double angle = m_Tool.choice.angle, rotation = m_Tool.choice.rotation; m_Hand.at = m_Hand.over = h.at; yield return Frames(3);
                if (m_Tool.Under?.Swings != true) { m_To.Add(what, Results.kLook, "the pointer does not find its end"); continue; } m_Hand.held = true; m_Hand.Click(); yield return Until(() => m_Tool.Taken != null, 2); if (!m_To.Is(what + ": it is taken", m_Tool.Taken != null)) { m_Hand.held = false; continue; }
                V way = h.at.Flat - m_Tool.Plan.aim.at; yield return Pull(h, new V(way.z, -way.x) * 0.15, what); yield return Shot(what + " held", m_Tool.Plan, 75); m_Hand.held = false; yield return Frames(3); yield return Rest(); var told = Told(); double off = m_Tool.Plan == null ? 999 : ends.Where(x => x.own != h.own).Select(x => (x.at.Flat - m_Tool.Plan.ends.FirstOrDefault(y => y.own == x.own).at.Flat).Length).DefaultIfEmpty(0).Max();
                m_To.Is(what + ": nothing turns, and the other ends stay", m_Tool.choice.rotation == rotation && m_Tool.choice.angle == angle && off < 15, FormattableString.Invariant($"{off:0} m")); m_To.Add(what + ": the game takes it", m_Tool.Buildable && !m_Tool.Plan.Broken ? Results.kPass : Results.kLook, m_Tool.Buildable ? null : Why(told)); yield return Shot(what + " let go", m_Tool.Plan, 75);
            }
            yield return Sideways(view);
        }

        /// <summary>A road pulled to the side halfway out bends that side alone. Once with the game's preview and once with lines.</summary>
        private IEnumerator Sideways(double view)
        {
            foreach (bool lines in new[] { false, true })
            {
                yield return Again(); var all = m_Tool.Handles.Where(x => x.knob == Drawn.kBend).ToList(); if (all.Count == 0) { m_To.Add("roads to bend", Results.kLook, "there are none"); yield break; } Lines(lines); var h = all[0]; string what = lines ? "a road pulled to the side halfway out, drawn as lines" : "a road pulled to the side halfway out";
                m_Hand.at = m_Hand.over = h.at; yield return Frames(3); if (m_Tool.Under?.knob != h.knob || m_Tool.Under?.bend != h.bend) { m_To.Add(what, Results.kLook, "the pointer does not find it"); Lines(false); continue; }
                m_Hand.held = true; m_Hand.Click(); yield return Until(() => m_Tool.Taken != null, 2); if (!m_To.Is(what + ": it is taken", m_Tool.Taken != null)) { m_Hand.held = false; Lines(false); yield break; }
                yield return Pull(h, new V(h.way.z, -h.way.x) * 40, what); yield return Shot(what + " held", m_Tool.Plan, 75); m_Hand.held = false; yield return Frames(3); yield return Rest(); Lines(false);
                double here = m_Tool.choice.BendOf(h.Second, h.Behind), there = m_Tool.choice.BendOf(h.Second, !h.Behind); m_To.Is(what + ": only that side bends", here != 0 && there == 0, FormattableString.Invariant($"{here:0.00} and {there:0.00} in 1 / km")); bool fits = m_Tool.Buildable && !m_Tool.Plan.Broken; var told = Told();
                m_To.Add(what + ", the answer", fits ? Results.kPass : Results.kLook, fits ? null : Why(told), told); if (!lines) yield return Shot(what + " let go", m_Tool.Plan, 75);
            }
        }

        /// <summary>With tight bends allowed, a type as small as its slider goes: whether the game takes it, builds it and traffic gets everywhere.</summary>
        private IEnumerator Tightest(string type)
        {
            yield return Find(false); yield return Empty(); Tight(true); yield return Pick(type); yield return Aim(m_Field); m_Tool.Set("placed", 1); yield return Frames(3); yield return Rest(); double least = m_Tool.choice.Ends[0], usual = m_Tool.Plan?.across ?? 0; m_Tool.Set("size", least); yield return Frames(3); yield return Rest();
            var told = Told(); Answer("the game takes it", told); if (m_Tool.Plan != null) m_To.Add("size", m_Tool.Plan.across < least * 1.2 ? Results.kPass : Results.kLook, $"{usual:0} m > {m_Tool.Plan.across:0} m, tightest bend {m_Tool.Plan.tight:0} m"); if (!m_Tool.Buildable) yield return Shot("refused", m_Tool.Plan);
            yield return Build(false); yield return Empty(); Tight(false);
        }

        /// <summary>The switch for tight bends on the mod's page. Off, it goes back to what the player has set.</summary>
        private void Tight(bool on)
        {
            if (!on && m_WasTight == null) return; var page = typeof(OptionsPage).GetField("s_Page", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.GetValue(null) as OptionsPage; if (page == null) return;
            if (on) { m_WasTight = m_WasTight ?? page.TightBends; page.TightBends = true; } else { page.TightBends = m_WasTight.Value; m_WasTight = null; }
        }
        private bool? m_WasTight;

        /// <summary>The switch for thick lines on the mod's page in the options. Off, it goes back to what the player has set.</summary>
        private void Lines(bool on)
        {
            if (!on && m_Lines == null) return; var page = typeof(OptionsPage).GetField("s_Page", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.GetValue(null) as OptionsPage; if (page == null) return;
            if (on) { m_Lines = m_Lines ?? page.PerformanceRendering; page.PerformanceRendering = true; } else { page.PerformanceRendering = m_Lines.Value; m_Lines = null; }
        }
        private bool? m_Lines;

        private IEnumerator Arrows(double view)
        {
            yield return Again(); int n = m_Tool.Arrows.Count, pictures = 0;
            for (int i = 0; i < n; i++)
            {
                yield return Again(); if (i >= m_Tool.Arrows.Count || Camera.main == null) yield break; var a = m_Tool.Arrows[i]; string what = $"arrow {(a.ramp != null ? a.ramp.Substring(a.ramp.IndexOf('@') + 1) : a.first ? "first road" : "second road")} {(a.up ? "up" : "down")}"; m_Hand.at = m_Hand.over = a.at; yield return Frames(3); m_Hand.over = m_Tool.Spot(a, Camera.main); yield return Frames(3);
                if (!m_Tool.OverArrow(out string text)) { m_To.Add(what, Results.kLook, "the pointer does not find it"); continue; } m_Hand.Click(); yield return Frames(3); yield return Rest(); var told = Told(); bool good = m_Tool.Plan != null && (a.ramp == null ? m_Tool.Plan.layers == a.to : m_Tool.Plan.levels.TryGetValue(a.ramp, out var l) && l[0] == a.to);
                m_To.Is(what, good, good ? $"{text}, {(m_Tool.Buildable && !m_Tool.Plan.Broken ? "the game takes it" : "not taken: " + Why(told))}" : Why(told), told); // The pointer has not moved: what is left of the pair stands where it stood.
                var left = m_Tool.Arrows.Where(x => x.ramp == a.ramp && x.first == a.first).ToList(); bool still = left.All(x => x.at.Flat.Equals(a.at.Flat) && x.at.y == a.at.y); m_To.Is(what + " stays under the pointer", still, still ? null : string.Join(", ", left.Select(x => $"{(x.up ? "up" : "down")} went {(x.at.Flat - a.at.Flat).Length:0.0} m, {x.at.y - a.at.y:0.0} m up")));
                if (good && pictures++ < 2) yield return Shot(what, m_Tool.Plan, 35);
            }
        }

        /// <summary>Which stretches light up while the pointer is on a setting.</summary>
        private IEnumerator Lights(string type, double view)
        {
            var recipe = Solver.Recipes.First(r => r.name == type); var none = new List<string>(); int n = 0, pictures = 0;
            foreach (var row in Sheet.Of(recipe).Where(r => !r.toggle)) { n++; m_Tool.Set("point:" + row.name, 1); yield return Until(() => m_Tool.Lit(row.name) != null, 4); var lit = m_Tool.Lit(row.name); if (lit == null || lit.Count == 0) none.Add(row.name); else if (pictures++ < 2) yield return Shot("lit by " + row.name, m_Tool.Plan, 75, 0.4f); m_Tool.Set("point:" + row.name, 0); }
            m_To.Is("settings light up what they change", none.Count < n, $"{n - none.Count} of {n}{(none.Count > 0 ? ", nothing for " + string.Join(", ", none) : "")}");
        }

        /// <summary>The marks say how far a slider goes while the others stay: at both of them there has to be a plan that fits.</summary>
        private IEnumerator Sliders(string type)
        {
            var recipe = Solver.Recipes.First(r => r.name == type); var main = Sheet.Few(recipe);
            foreach (var row in Sheet.Of(recipe).Where(r => main.Contains(r.name) && !r.toggle)) foreach (int end in new[] { 0, 1 })
            {
                yield return Again(); if (m_Tool.Plan == null || m_Tool.Plan.Broken) { m_To.Add("marks", Results.kLook, "none, because the interchange does not fit here"); yield break; } bool fresh = false; double[] marks = null; yield return Until(() => { marks = m_Tool.Marks(row.name, out fresh); return fresh; }, 40); if (!fresh || marks == null || m_Tool.Plan == null) { m_To.Add($"marks of {row.name}", Results.kLook, "they did not come in 40 s"); break; }
                double to = marks[end]; string what = $"slider {row.name} at its {(end == 0 ? "lower" : "upper")} mark"; var before = new Dictionary<string, double>(m_Tool.Plan.used); m_Tool.Set("fix:" + row.name, to); yield return Frames(2); yield return Rest(); Kept(what, row.name, to, before);
                bool fits = m_Tool.Plan != null && !m_Tool.Plan.Broken; m_To.Add(what + " fits", fits ? Results.kPass : Results.kLook, fits ? null : Why(Told()));
                // Past the mark the others give way.
                double past = (to + (end == 0 ? row.least : row.most)) / 2; if (Math.Abs(past - to) < row.step * 2) continue; what = $"slider {row.name} past its {(end == 0 ? "lower" : "upper")} mark"; m_Tool.Set("fix:" + row.name, past); yield return Frames(2); yield return Rest(); Kept(what, row.name, past, before);
            }
        }

        private IEnumerator Bends(double view)
        {
            // The size is a wish: the numbers say how near it comes.
            foreach (double by in new[] { 0.8, 1.3 })
            {
                yield return Again(); if (m_Tool.Plan == null) continue; double want = Math.Round(m_Tool.Plan.across * by / 10) * 10; m_Tool.Set("size", want); yield return Frames(2); yield return Rest(); var told = Told(); bool near = m_Tool.Buildable && Math.Abs(m_Tool.Plan.across - want) < want * 0.12;
                m_To.Add($"size {by:0.0} times", near ? Results.kPass : Results.kLook, m_Tool.Buildable ? $"wanted {want:0} m, got {m_Tool.Plan.across:0} m" : Why(told), told);
            }
            foreach (string name in new[] { "bend", "secondBend" })
            {
                yield return Again(); if (m_Tool.Target == null || !(name == "bend" ? m_Tool.Target.TakesBend : m_Tool.Target.TakesSecondBend)) continue; m_Tool.Set(name, 0.8); yield return Frames(2); yield return Rest(); var told = Told();
                m_To.Add($"{name} of 1,250 m", m_Tool.Buildable && !m_Tool.Plan.Broken ? Results.kPass : Results.kLook, m_Tool.Buildable && !m_Tool.Plan.Broken ? null : Why(told), told); yield return Shot(name, m_Tool.Plan, 75);
            }
        }

        // ---- does not fit ----

        /// <summary>Sizes that can't fit, each held to the ends of its slider. The nearest plan has to be shown, with the roads red that the game refuses, and a click on the map may not build it.</summary>
        private IEnumerator Nothing(string type, Action<Action<string, double>> sizes)
        {
            yield return Find(false); yield return Empty(); yield return Pick(type); yield return Aim(m_Field); m_Tool.Set("placed", 1); yield return Frames(3); yield return Rest();
            sizes((name, to) => { var row = Sheet.Find(m_Tool.choice.type, name) ?? throw new InvalidOperationException("no setting " + name); m_Tool.Set("fix:" + name, Math.Max(row.least, Math.Min(row.most, to))); });
            yield return Frames(3); yield return Rest(); var told = Told(); var plan = m_Tool.Plan;
            if (plan != null && !plan.Broken) { m_To.Add("it does not fit", Results.kLook, "it fits all the same", told); yield return Empty(); yield break; }
            m_To.Is("the nearest plan is shown", plan != null, plan == null ? Why(told) : "it breaks " + string.Join(", ", plan.breaks), told); m_To.Is("the tool says why", m_Tool.Refused != null, m_Tool.Refused?.title); if (plan == null) yield break;
            m_To.Add("the game marks what it refuses", m_Tool.Red() > 0 ? Results.kPass : Results.kLook, $"{m_Tool.Red()} roads red, {m_Tool.Marked().Count} icons"); yield return Shot("nearest", plan, 60);
            m_Tool.Set("placed", 0); yield return Frames(3); yield return Rest();
            if (m_Tool.Plan?.Broken == true) { m_Hand.Click(); yield return Frames(10); m_To.Is("a click places it and builds nothing", m_Tool.Placed && !m_Tool.JustBuilt); }
            m_Tool.Set("placed", 1); yield return Frames(3); yield return Rest(); var handle = m_Tool.Handles.FirstOrDefault(); if (m_Tool.Handles.Count > 0) { yield return Drag(handle, 10, "dragging it all the same", false, 0); } yield return Empty();
        }

        // ---- ramps of another kind ----

        /// <summary>Ctrl and a click on the points of ramps, one after the other, and the last one that fits is built.</summary>
        private IEnumerator Kinds(string type)
        {
            yield return Find(false); yield return Empty(); yield return Pick(type); yield return Aim(m_Field); m_Tool.Set("placed", 1); yield return Frames(3); yield return Rest(); if (m_Tool.Plan == null) { Answer("there is a plan", Told()); yield break; }
            double view = Math.Max(300, m_Tool.Plan.across * 1.1); m_Angle = 75; Frame(m_Tool.Plan, 75); yield return Wait(1); var tracks = m_Tool.Handles.Where(h => h.track != null && Choice.Becomes(m_Tool.Plan, h.track) != null).Select(h => h.track).Distinct().Take(3).ToList(); m_To.Add("ramps that can be of another kind", tracks.Count > 0 ? Results.kPass : Results.kLook, string.Join(", ", tracks));
            foreach (string track in tracks)
            {
                var all = m_Tool.Handles.Where(x => x.track == track).ToList(); if (all.Count == 0) { m_To.Add(track, Results.kLook, "it has no point any more"); continue; } string was = m_Tool.Plan.type + " " + Mixed.Of(m_Tool.Plan.type, m_Tool.Plan.used), what = $"{track}, {Choice.Becomes(m_Tool.Plan, track)}"; var h = all[0];
                m_Hand.at = m_Hand.over = h.at; m_Hand.other = true; yield return Frames(3); if (m_Tool.Under?.track != track) { m_Hand.other = false; m_To.Add(what, Results.kLook, "the pointer does not find it"); continue; }
                m_Hand.held = true; m_Hand.Click(); yield return Until(() => m_Tool.Taken != null, 2); m_Hand.held = false; yield return Frames(3); m_Hand.other = false; yield return Rest(); string now = m_Tool.Plan == null ? null : m_Tool.Plan.type + " " + Mixed.Of(m_Tool.Plan.type, m_Tool.Plan.used); var told = Told();
                m_To.Add(what, now != null && now != was && m_Tool.Buildable ? Results.kPass : Results.kLook, now == null ? Why(told) : now == was ? "it stayed as it was: " + (m_Tool.KindSaid ?? "nothing was said") : m_Tool.Buildable ? $"{was} > {now}" : Why(told), told); yield return Shot(track, m_Tool.Plan, 75);
            }
            if (m_Tool.Buildable) yield return Build(false); yield return Empty();
        }

        // ---- the mirror image ----

        /// <summary>The button "Flip" of the small panel, and once more until it is as before. The mirror image is built.</summary>
        private IEnumerator Flipped(string type)
        {
            yield return Find(false); yield return Empty(); yield return Pick(type); yield return Aim(m_Field); if (m_Tool.Plan == null) { Answer("there is a plan", Told()); yield break; }
            var was = Where(); m_Tool.Set("flip", 1); yield return Frames(3); yield return Rest(); var told = Told(); m_To.Is("it is the mirror image", m_Tool.Plan != null && m_Tool.Plan.flipped, "", told); Answer("the game takes it", told); yield return Shot("flipped", m_Tool.Plan, 75);
            m_Tool.Set("flip", 1); yield return Frames(3); yield return Rest(); var back = Where(); m_To.Is("flipped twice it is as before", m_Tool.Plan != null && !m_Tool.Plan.flipped && back.Length == was.Length && back.Zip(was, (p, q) => (p - q).Length).All(d => d < 3), $"{was.Length} > {back.Length} roads");
            m_Tool.Set("flip", 1); yield return Frames(3); yield return Rest(); yield return Build(true); yield return Empty();
        }
        /// <summary>Where the roads of the plan begin, by their names.</summary>
        private RampSolver.V[] Where() => m_Tool.Plan == null ? new RampSolver.V[0] : m_Tool.Plan.roads.GroupBy(r => r.track).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => g.First().curve[0].Flat).ToArray();

        // ---- undo ----

        private IEnumerable<KeyValuePair<string, Script_>> Undos()
        {
            const string h = Lay.kHighway; Func<Lay[]> none = () => new Lay[0], one = () => new[] { New().Way(h, m_Field, 0, -Out, Out) };
            return new[]
            {
                C("while shaping", ChangesBack), C("with the interface hidden", HiddenAndBack), C("Diamond on empty land", () => TakenBack("Diamond", none, null)), C("Diamond on a highway", () => TakenBack("Diamond", one, null)), C("Trumpet on a highway", () => TakenBack("Trumpet", one, null)), C("Diamond on a two-way highway", () => TakenBack("Diamond", () => new[] { New().Way(Lay.kTwoway, m_Field, 0, -Out, Out, 0) }, null)),
                C("Diamond on a two-way highway that gets more lanes", () => TakenBack("Diamond", () => new[] { New().Way(Lay.kTwoway, m_Field, 0, -Out, Out, 0) }, null, 3)), C("Single point on an avenue", () => TakenBack("Single point (SPUI)", () => new[] { New().Way("Large Road", m_Field, 0, -Out, Out, 0) }, null)),
                C("Turbine where two highways cross on two levels", () => TakenBack("Turbine", () => new[] { New().Way(h, m_Field, 0, -Out, Out), New().Way(h, m_Field, 90, -Out, Out, 24, 0, Lay.kOver) }, null)), C("Diamond where a medium road crosses", () => TakenBack("Diamond", () => new[] { New().Way(h, m_Field, 0, -Out, Out), New().Way("Medium Road", m_Field, 90, -Out, Out, 0) }, null)),
                // On uneven land the old road came back up to 1.1 m off, on the banks of earlier cases (29 December 2026): does that happen on a natural hill?
                C("Diamond on a hill where a medium road crosses", () => TakenBack("Diamond", () => new[] { New().Way(h, m_Hill, 0, -640, 640), New().Way("Medium Road", m_Hill, 90, -640, 640, 0) }, null, 0, null, true)),
                C("medians from Median Controller", MediansBack),
                C("Diamond in a ditch", () => TakenBack("Diamond", none, () => m_Tool.choice.Order(5, "Diamond")))
            };
        }

        /// <summary>The key that hides the interface, with an interchange that is not built: it stays on the map, takes no keys, and is there with its steps afterwards.</summary>
        private IEnumerator HiddenAndBack()
        {
            var hide = typeof(Game.UI.InGame.PhotoModeUISystem).GetMethod("SetOverlayHidden", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic); m_To.Is("the game can hide its interface as before", hide != null); if (hide == null) yield break;
            Action<bool> hidden = on => hide.Invoke(World.GetOrCreateSystemManaged<Game.UI.InGame.PhotoModeUISystem>(), new object[] { on });
            yield return Find(false); yield return Empty(); yield return Pick("Cloverleaf"); yield return Aim(m_Field); m_Tool.Set("placed", 1); yield return Frames(3); yield return Rest(); var first = m_Tool.Plan; if (first == null) { Answer("there is a plan", Told()); yield break; }
            m_Tool.Set("fix:loop_radius", 90); yield return Frames(3); yield return Rest(); var was = m_Tool.Plan;
            try { hidden(true); yield return Frames(120); m_To.Is("hidden: it stays on the map", m_Tool.Placed && m_Tool.Plan == was && m_Tool.Shown, m_Tool.Plan == null ? "there is no plan" : null); m_To.Is("hidden: the panel is gone", !m_Tool.Active); }
            finally { hidden(false); }
            yield return Frames(5); m_To.Is("back: the same interchange", m_Tool.Active && m_Tool.Placed && m_Tool.Plan == was && m_Tool.Shown, m_Tool.Plan == null ? "there is no plan" : null); m_Tool.Set("undo", 1); yield return Frames(3); yield return Rest(); m_To.Is("back: Undo takes back the step before", m_Tool.Placed && m_Tool.Plan != null && m_Tool.Plan.key == first.key, m_Tool.Plan == null ? "there is no plan" : null); yield return Empty();
        }

        /// <summary>Some changes to one that is placed, each taken back: every time the very same shape is there again.</summary>
        private IEnumerator ChangesBack()
        {
            yield return Find(false); yield return Empty(); yield return Pick("Cloverleaf"); yield return Aim(m_Field); m_Tool.Set("placed", 1); yield return Frames(3); yield return Rest(); if (m_Tool.Plan == null) { Answer("there is a plan", Told()); yield break; }
            m_To.Is("nothing to take back at first", m_Tool.Undoes != "step", m_Tool.Undoes); var was = new Stack<Drawn>(); var names = new List<string>();
            foreach (var x in new[] { new KeyValuePair<string, double>("fix:loop_radius", 90), new KeyValuePair<string, double>("flip", 1), new KeyValuePair<string, double>("preset", Preset.Of("Cloverleaf").ToList().FindIndex(p => p.type == "Cloverleaf" && p.sizes.Count > 0)), new KeyValuePair<string, double>("preset", Preset.Of("Cloverleaf").ToList().FindIndex(p => p.type != "Cloverleaf")), new KeyValuePair<string, double>("fix:max_height", 30), new KeyValuePair<string, double>("rotation", 30), new KeyValuePair<string, double>("placed", 0) }) { was.Push(m_Tool.Plan); names.Add(x.Key); m_Tool.Set(x.Key, x.Value); yield return Frames(3); if (x.Key != "placed") yield return Rest(); }
            for (int i = names.Count - 1; i >= 0; i--) { var before = was.Pop(); m_Tool.Set("undo", 1); yield return Frames(3); yield return Rest(); m_To.Is("back from " + names[i], m_Tool.Placed && m_Tool.Plan != null && before != null && m_Tool.Plan.key == before.key, m_Tool.Plan == null ? "there is no plan" : null); }
            m_To.Is("nothing left to take back", m_Tool.Undoes != "step", m_Tool.Undoes); yield return Shot("as at first", m_Tool.Plan, 75); m_Tool.Set("placed", 0); yield return Empty();
        }

        /// <summary>A road whose medians have another surface from the Median Controller mod keeps it, where it runs on through an interchange, and when that is taken back.</summary>
        private IEnumerator MediansBack()
        {
            const string kRoad = "XL Road Divided"; if (!OtherMod.Medians.On) { m_To.Add("Median Controller is there", Results.kLook, "it is not, so this was not tried"); yield break; }
            yield return Find(false); yield return Empty(); yield return Put(New().Way(kRoad, m_Field, 0, -Out, Out, 0).roads); if (!m_Layer.Built) { m_To.Add("the test's own roads stand", Results.kLook, "the game refused them, so this case says nothing about the mod"); yield return Empty(); yield break; }
            yield return Frames(30); Func<List<Id>> all = () => Roads().Where(s => !s.owned && s.type.name == kRoad).Select(s => s.id).ToList(); Func<string> count = () => { var have = MedianKeeper.Painted(World); return $"{all().Count(have.Contains)} of {all().Count} roads"; }; Func<bool> whole = () => { var have = MedianKeeper.Painted(World); return all().Count > 0 && all().All(have.Contains); };
            var not = all().Select(id => MedianKeeper.Paint(World, id)).Where(w => w != null).ToList(); yield return Frames(10);
            if (!whole())
            {
                // Whether that mod can paint this type of road is its own affair. Its list is what has to be kept, so the case goes on with rows written there.
                m_To.Add("the medians have another surface", Results.kLook, count() + (not.Count > 0 ? $", {not.Count} times: {string.Join("; ", not.Distinct().Take(3))}" : ", though it took them") + ". Written into its list instead, so only that is tried, not the look");
                var have = MedianKeeper.Painted(World); MedianKeeper.Enter(World, all().Where(id => !have.Contains(id)).ToList()); yield return Frames(10); if (!m_To.Is("its list holds them", whole(), count())) { yield return Empty(); yield break; }
            }
            yield return Pick("Diamond"); yield return Aim(m_Field); Answer("the game takes it", Told()); if (!m_Tool.Buildable) { yield return Empty(); yield break; }
            yield return Shot("before", m_Tool.Plan); m_Built = null; yield return Build(true); if (m_Built == null) { yield return Empty(); yield break; } yield return Frames(30); m_To.Is("the medians keep it", whole(), count()); yield return Shot("built", m_Built, 75);
            m_Tool.Set("undo", 1); yield return Until(() => m_Tool.Done(out _)?.StartsWith("UNDO", StringComparison.Ordinal) == true, 5); string said = m_Tool.Done(out _); m_To.Is("it is taken back", said == "UNDONE", said); yield return Frames(30); m_To.Is("and the medians still have it", whole(), count()); yield return Shot("taken back", m_Built); yield return Empty();
        }

        /// <summary>Builds one and takes it back, with bend after it was placed and changed by that: every road is there again as it was, nothing else is left, and the land and the money are as before.</summary>
        private IEnumerator TakenBack(string type, Func<Lay[]> roads, Action set, int lanes = 0, Script_ bend = null, bool hill = false)
        {
            yield return Find(hill); yield return Empty(); V at = hill ? m_Hill : m_Field; foreach (var l in roads()) { yield return Put(l.roads); if (m_Layer.Built) continue; m_To.Add("the test's own roads stand", Results.kLook, "the game refused them, so this case says nothing about the mod"); yield return Empty(); yield break; }
            yield return Pick(type); set?.Invoke(); yield return Aim(at); if (lanes > 0) { m_Tool.Set("lanes", lanes); yield return Rest(); yield return Aim(at); } if (bend != null) { m_Tool.Set("placed", 1); yield return Frames(3); yield return Rest(); if (m_Tool.Plan != null) yield return bend(); } var told = Told(); Answer("the game takes it", told); if (!m_Tool.Buildable) { yield return Empty(); yield break; }
            var undo = World.GetOrCreateSystemManaged<UndoSystem>(); var before = Roads().Where(s => !s.owned).Select(s => undo.Look(s.id)).ToList(); int money = undo.Money; var places = Enumerable.Range(-20, 41).SelectMany(x => Enumerable.Range(-20, 41).Select(z => at + new V(x * 25, z * 25))).ToList(); var land = places.Select(p => Here.Ground(p)).ToList();
            yield return Shot("before", m_Tool.Plan); m_Built = null; yield return Build(bend == null); if (m_Built == null || !m_To.Is("it can be taken back", m_Tool.Undoes == "built", m_Tool.Undoes)) { yield return Empty(); yield break; } int paid = money - undo.Money;
            m_Tool.Set("undo", 1); yield return Until(() => m_Tool.Done(out _)?.StartsWith("UNDO", StringComparison.Ordinal) == true, 5); string said = m_Tool.Done(out _); if (!m_To.Is("it is taken back", said == "UNDONE", said + (said == "UNDO_NOT" ? ": " + string.Join("; ", m_Tool.Hindered.Take(6).Select(m => FormattableString.Invariant($"{m.Key} at {m.Value.x - at.x:0},{m.Value.z - at.z:0}"))) : ""))) { yield return Shot("still there", m_Built); yield return Empty(); yield break; }
            yield return Frames(30); var after = Roads().Where(s => !s.owned).Select(s => undo.Look(s.id)).ToList(); Func<UndoSystem.Old, UndoSystem.Old, bool> same = (a, b) => a.prefab == b.prefab && (a.road.curve.a.Flat - b.road.curve.a.Flat).Length < 0.5 && (a.road.curve.d.Flat - b.road.curve.d.Flat).Length < 0.5 && (a.road.curve.At(0.5).Flat - b.road.curve.At(0.5).Flat).Length < 0.5;
            var pairs = before.Select(b => new { b, a = after.FirstOrDefault(a => same(a, b)) }).ToList();
            // Two roads may have become one, or one two. So what counts is that every part of a road has one of its type again, with no hole.
            Func<UndoSystem.Old, List<UndoSystem.Old>, bool> covered = (o, by) => Enumerable.Range(1, 19).All(i => { var p = o.road.curve.At(i / 20.0); return by.Any(x => x.prefab == o.prefab && x.road.curve.Distance(p.Flat, out double t) < 0.5 && Math.Abs(x.road.curve.At(t).y - p.y) < 1); });
            var holes = before.Where(b => !covered(b, after)).ToList(); int gone = holes.Count, more = after.Count(a => !covered(a, before)), joined = pairs.Count(p => p.a == null) - gone; m_To.Is("every road is there again", gone == 0, $"{before.Count - gone} of {before.Count}{(joined > 0 ? $", {joined} of them in one with others" : "")}{(gone > 0 ? ", a hole at " + string.Join("; ", holes.Take(4).Select(h => { var p = h.road.curve.At(0.5).Flat - at; return FormattableString.Invariant($"{p.x:0},{p.z:0}"); })) : "")}"); m_To.Is("nothing else is left", more == 0, $"{more} roads too many");
            var there = pairs.Where(p => p.a != null).ToList(); if (there.Count > 0) { double off = there.Max(p => new[] { 0, 0.5, 1 }.Max(t => Math.Abs(p.a.road.curve.At(t).y - p.b.road.curve.At(t).y))); m_To.Is("at the same height", off < 0.3, FormattableString.Invariant($"at most {off:0.00} m off")); int other = there.Count(p => !p.a.flags.Equals(p.b.flags) || p.a.plants.Length != p.b.plants.Length || (p.a.road.up - p.b.road.up).Length > 0.5 || (p.a.road.startUp - p.b.road.startUp).Length > 0.5 || (p.a.road.endUp - p.b.road.endUp).Length > 0.5); m_To.Is("bridges, trees and what was set on them too", other == 0, $"{other} roads are different"); }
            yield return Wait(2); var now = places.Select((p, i) => Math.Abs(Here.Ground(p) - land[i])).ToList(); m_To.Is("the land is as before", now.Max() < 0.5, FormattableString.Invariant($"at most {now.Max():0.00} m off")); int rest = money - undo.Money; m_To.Add("the money is back", Math.Abs(rest) <= Math.Abs(paid) / 100 ? Results.kPass : Results.kLook, $"it cost {paid}, and {rest} are missing (the city earns and pays meanwhile)");
            yield return Shot("taken back", m_Built); yield return Empty();
        }

        // ---- ditches ----

        /// <summary>The land makes way for the roads of a preview without a ditch, and the heights that the game counts with stay. Whether it looks right is for the pictures.</summary>
        private IEnumerator Showing(string type)
        {
            yield return Find(false); yield return Empty(); var view = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<LandViewSystem>(); double lies = Here.Ground(m_Field); yield return Pick(type); yield return Aim(m_Field); if (m_Tool.Plan == null) { Answer("there is a plan", Told()); yield break; }
            yield return Wait(1); m_To.Is("the land makes way for the roads", view.Changes && !view.Shows); m_To.Is("the heights themselves stay", Math.Abs(Here.Ground(m_Field) - lies) < 0.05); yield return Shot("preview", m_Tool.Plan, 35); yield return Shot("preview, near", m_Field, 160, 20); yield return Empty();
        }

        /// <summary>
        /// Clicks the arrows until one road lies in a ditch or on raised land, builds, and measures the land. Empty puts the land back afterwards.
        /// </summary>
        private IEnumerator InDitch(string type, int layers, int place)
        {
            yield return Find(false); yield return Empty(); V at = m_Field + new V(place * m_Half / 2, 0); yield return Pick(type); yield return Aim(at); m_Tool.Set("placed", 1); yield return Frames(3); yield return Rest(); if (m_Tool.Plan == null) { Answer("there is a plan", Told()); yield break; }
            double view = Math.Max(300, m_Tool.Plan.across); m_Angle = 35; Frame(m_Tool.Plan, 35); yield return Wait(1); var been = new HashSet<int> { m_Tool.Plan.layers }; var way = new List<int>(been);
            for (int i = 0; i < 8 && m_Tool.Plan != null && m_Tool.Plan.layers != layers; i++)
            {
                var next = m_Tool.Arrows.Where(a => !been.Contains(a.to)).OrderBy(a => a.to == layers ? 0 : 1).ToList(); if (next.Count == 0 || Camera.main == null) break; var arrow = next[0]; been.Add(arrow.to); way.Add(arrow.to); m_Hand.at = m_Hand.over = arrow.at; yield return Frames(3); m_Hand.over = m_Tool.Spot(arrow, Camera.main); yield return Frames(3);
                if (!m_Tool.OverArrow(out _)) { m_To.Add($"arrow to {arrow.to}", Results.kLook, "the pointer does not find it"); continue; } m_Hand.Click(); yield return Frames(3); yield return Rest();
            }
            m_Hand.over = null; var told = Told(); if (!m_To.Is("the arrows lead there", m_Tool.Plan?.layers == layers, "by way of " + string.Join(", ", way), told)) { yield return Empty(); yield break; }
            var ditch = m_Tool.Ditch; m_To.Is("the ditch or raised land is known", ditch != null); Answer("the game takes it", told); m_To.Is("no road is steeper than usual", !m_Tool.Plan.steeper);
            double lies = Here.Ground(at); yield return Wait(1); m_To.Is("the preview shows the land", Unity.Entities.World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<LandViewSystem>().Shows && Math.Abs(Here.Ground(at) - lies) < 0.05, "or it changes the heights themselves"); yield return Shot("preview", m_Tool.Plan, 35); yield return Shot("preview, near", at, 160, 20); if (!m_Tool.Buildable || ditch == null) { yield return Empty(); yield break; }
            // Where the road is deep down or high up: how high the land is there before and after. Not where it is a bridge.
            var deep = ditch.roads.SelectMany(r => new[] { r.curve[0], r.curve[3] }).Select(p => new { p, before = Here.Ground(p.Flat) }).Where(x => ditch.raised ? x.p.y - x.before > 6 && ditch.Shaped(x.p.Flat, x.before, 25) > x.p.y - 1 : x.before - x.p.y > 6).ToList(); yield return Build(false, false); yield return Wait(3);
            double off = deep.Count == 0 ? 1e9 : deep.Max(x => Math.Abs(Here.Ground(x.p.Flat) - x.p.y)); m_To.Is("the land is at the road", off < 2.5, deep.Count == 0 ? "no part of it is deep or high" : FormattableString.Invariant($"{deep.Count} places, {deep.Max(x => Math.Abs(x.before - x.p.y)):0.0} m deep or high, at most {off:0.0} m beside the road's height"));
            yield return Shot("built", m_Built, 35); yield return Shot("built, near", at, 160, 20); yield return Empty();
        }

        // ---- spokes ----

        /// <summary>Types that take more or fewer than four roads, on empty land and where such a junction of two-way highways is there already.</summary>
        private IEnumerable<KeyValuePair<string, Script_>> Spokes()
        {
            var r = List(); var types = Catalog.Tiles.Where(t => t.type != null && t.Recipe.spokes > 0).Select(t => t.type).ToList();
            foreach (string t in types) foreach (int n in new[] { 3, 5, 6 }) r.Add(C($"{t}, {n} spokes", () => Spoke(t, n)));
            foreach (string t in types.Take(1).Append("Pinavia").Append(null).Distinct()) foreach (int n in new[] { 3, 5 }) if (t == null || types.Contains(t)) r.Add(C($"{t ?? "Best fit"} where {n} highways meet", () => On(t, () => { var l = New(); for (int i = 0; i < n; i++) l.Way(Lay.kTwoway, m_Field, 360.0 * i / n, 0, Out, 0); return new[] { l }; }, null))); return r;
        }

        private IEnumerator Spoke(string type, int n)
        {
            yield return Find(false); yield return Empty(); yield return Pick(type); m_Tool.Set("spokes", n); if (m_Tool.choice.spokes != n) { m_To.Add("takes that many", Results.kPass, $"no, {m_Tool.choice.spokes} is the least"); yield break; }
            yield return Aim(m_Field); var told = Told(); Answer("the game takes it", told); if (!m_Tool.Buildable) yield return Shot("refused", m_Tool.Plan); yield return Build(true); yield return Empty();
        }

        // ---- lanes, angles, hills: only the preview ----

        private IEnumerable<KeyValuePair<string, Script_>> Lanes()
        {
            var r = List(); foreach (string t in new[] { "Single point (SPUI)", "Diamond" }) for (int n = 2; n <= Choice.kMostLanes; n++) for (int k = 1; k <= Choice.kRoads.Length; k++) { int a = n, b = k; r.Add(C($"{t}, highway {a}, road {b}", () => Only(t, () => { m_Tool.Set("lanes", a); m_Tool.Set("roadLanes", b); }))); }
            foreach (string t in new[] { "Turbine", "Trumpet", "Semi-directional T", "Full Y" }) for (int n = 2; n <= Choice.kMostLanes; n++) { int a = n; r.Add(C($"{t}, highways {a}", () => Only(t, () => m_Tool.Set("lanes", a)))); }
            foreach (string t in new[] { "Semi-directional T", "Evenly split Y", "Narrow Y" }) foreach (double arms in new[] { 180.0, 135, 120, 90, 70, 45, 25 }) { double a = arms; r.Add(C($"{t}, arms {a}", () => Only(t, () => m_Tool.Set("fix:" + Ends.kArms, a)))); }
            foreach (int x in kSix) r.Add(C($"Single point (SPUI), six-lane road at {x} degrees", () => Only("Single point (SPUI)", () => { m_Tool.Set("roadLanes", 3); m_Tool.Set("angle", x); })));
            foreach (Through way in new[] { Through.Single, Through.Avenue }) foreach (string t in new[] { "Single point (SPUI)", "Diamond" }) r.Add(C($"{t}, through road {way}", () => Only(t, () => m_Tool.Set("through", (int)way)))); return r;
        }

        private IEnumerable<KeyValuePair<string, Script_>> Angles()
        {
            var r = List(); foreach (var tile in Catalog.Tiles.Where(t => t.type != null)) { var recipe = tile.Recipe; foreach (double a in new[] { recipe.least, (recipe.least + 90) / 2, (recipe.most + 90) / 2, recipe.most }.Distinct()) r.Add(C($"{tile.title} at {a:0} degrees", () => Only(tile.type, () => m_Tool.Set("angle", a)))); } return r;
        }

        private IEnumerator Only(string type, Action set)
        {
            yield return Find(false); yield return Pick(type); set(); yield return Aim(m_Field); var told = Told(); bool good = m_Tool.Buildable && !m_Tool.Plan.Broken; Answer("the game takes it", told); if (!good) yield return Shot("refused", m_Tool.Plan);
        }

        private IEnumerator Hill(Catalog.Tile tile)
        {
            yield return Find(true); yield return Empty(); yield return Pick(tile.type); yield return Aim(m_Hill); var told = Told(); bool good = m_Tool.Buildable && !m_Tool.Plan.Broken; m_To.Add("the game takes it", good ? Results.kPass : Results.kLook, good ? $"{told["across_m"]} m" : Why(told), told); yield return Shot("preview", m_Tool.Plan, 35);
        }

        // ---- clean-up ----

        /// <summary>Builds diamonds without rules, cleans up, and compares with the rules that new ones get. The clean-up makes a save, whose name is in the results.</summary>
        private IEnumerator Clean(bool all)
        {
            yield return Find(false); yield return Empty(); yield return Pick("Diamond"); m_Tool.Set("tidy", 0); m_Tool.Set("realistic", 0); yield return Aim(m_Field); var plan = m_Tool.Plan; if (plan == null || !m_Tool.Buildable) { Answer("the diamond stands", Told()); yield break; }
            var city = Here; var rules = Rules.Of(plan, n => city.Named(n, out _), city.Left); yield return Build(true, false); var before = m_Rules.Look(plan, rules); m_To.Is("without rules more turns are open", before.extra.Count > 0, $"{before.extra.Count}");
            yield return Pick(Catalog.Clean); Existing one = null; if (!all) { var ramp = Roads().Where(s => !m_Start.Contains(s.id) && s.type.name == "Highway Oneway - 1 lane").OrderBy(s => (s.curve.At(0.5).Flat - m_Field).Length).FirstOrDefault(); one = ramp == null ? null : Existing.At(new Streets(Here), ramp.id); if (!m_To.Is("it finds the interchange", one != null, one == null ? null : $"{one.junctions.Count} junctions")) yield break; }
            yield return Sweep(one); if (m_Clean.Result != "CLEAN_DONE") yield break; yield return Frames(20); Compare(plan, rules, " after the clean-up"); yield return Shot("cleaned up", plan); m_Hand = new Hand(); yield return Empty();
        }

        /// <summary>The clean-up from its question to its end.</summary>
        private IEnumerator Sweep(Existing one)
        {
            m_WorstFrame = m_FrameSum = 0; m_FrameCount = 0; float from = Now; m_Clean.Begin(one, true, true); yield return Until(() => m_Clean.Now == CleanSystem.Stage.Asking || m_Clean.Now == CleanSystem.Stage.Idle, 240);
            m_To.Is("it asks first", m_Clean.Now == CleanSystem.Stage.Asking, FormattableString.Invariant($"{m_Clean.Found} interchanges found in {Now - from:0.0} s, the longest frame {m_WorstFrame * 1000:0} ms")); if (m_Clean.Now != CleanSystem.Stage.Asking) yield break;
            m_Clean.Yes(); yield return Until(() => m_Clean.Now != CleanSystem.Stage.Asking, 3); // the game's window is not shown, see CleanSystem.Silent
            m_To.Is("it saves before it changes anything", m_Clean.Now == CleanSystem.Stage.Saving); yield return Until(() => m_Clean.Now != CleanSystem.Stage.Saving, 300); if (!m_Order.mine) m_To.Is("the save is in the list", Save(m_Clean.Name) != null, m_Clean.Name); else m_To.Is("the save is in the list", Save(m_Clean.Name) != null);
            m_WorstFrame = 0; yield return Until(() => m_Clean.Now == CleanSystem.Stage.Idle, 300); m_To.Is("it comes to its end", m_Clean.Result == "CLEAN_DONE" || m_Clean.Result == "CLEAN_RIGHT", FormattableString.Invariant($"{m_Clean.Result}: {m_Clean.Cleaned} junctions cleaned up, {m_Clean.Kept} left as they were, {m_Clean.Missed} not read, the longest frame {m_WorstFrame * 1000:0} ms"));
        }

        private static SaveGameMetadata Save(string name) => AssetDatabase.user.GetAssets<SaveGameMetadata>().FirstOrDefault(m => m.isValidSaveGame && m.target != null && m.target.displayName == name);

        private IEnumerator MyCity() { yield return Pick(Catalog.Clean); yield return Sweep(null); }

        // ---- saving ----

        /// <summary>Builds two interchanges, saves the test city under a name of its own, loads it and compares again.</summary>
        private IEnumerator Saved()
        {
            yield return Find(false); yield return Empty(); var stands = new List<KeyValuePair<Drawn, Rules>>(); double beside = m_Half / 2;
            foreach (var x in new[] { new KeyValuePair<string, V>("Single point (SPUI)", new V(-beside, 0)), new KeyValuePair<string, V>("Diamond", new V(beside, 0)) })
            {
                yield return Pick(x.Key); m_Tool.Set("snapRoads", 0); m_Tool.Set("snapEnds", 0); yield return Aim(m_Field + x.Value); m_Built = null; if (m_Tool.Plan == null || !m_Tool.Buildable) { m_To.Add("the " + x.Key + " stands", Results.kLook, Why(Told())); continue; } yield return Build(true, false); if (m_Built != null) stands.Add(new KeyValuePair<Drawn, Rules>(m_Built, m_BuiltRules));
            }
            string name = $"{kCity} {DateTime.Now:yyyy-MM-dd HH-mm-ss}"; var saving = m_Clean.Keep(name); yield return Until(() => saving.IsCompleted, 240); if (!m_To.Is("the city is saved", saving.IsCompleted && saving.Result, name)) yield break; yield return Frames(30); var save = Save(name); if (!m_To.Is("the save is in the list", save != null)) yield break;
            yield return Load(save); yield return Wait(3); World.GetOrCreateSystemManaged<Game.Simulation.SimulationSystem>().selectedSpeed = 0; yield return Frames(30); foreach (var x in stands) Compare(x.Key, x.Value, $" after loading ({x.Key.type})");
            // The numbers of all roads are others now.
            var near = m_Field; double r = m_Half; m_Start = new HashSet<Id>(Roads().Where(s => { var p = s.curve.At(0.5).Flat - near; return Math.Max(Math.Abs(p.x), Math.Abs(p.z)) > r; }).Select(s => s.id)); yield return Empty();
        }
    }
}
