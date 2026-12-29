using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Instachange;
using Newtonsoft.Json.Linq;
using RampSolver;
using static ApiTest;

/// <summary>
/// Questions that nobody wrote by hand: every type with settings picked by chance, at their ends and beyond, on bends and at odd angles. Whatever is asked, the answer is a plan
/// that is whole or a reason, and never a fault of the mod. FUZZ in the environment is how many questions (60 without it), FUZZ_SEED where the chances start.
/// </summary>
internal static class FuzzTest
{
    private static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    internal static void Run()
    {
        Test("fuzz: questions picked by chance", () =>
        {
            int count = int.TryParse(Environment.GetEnvironmentVariable("FUZZ"), out int n) ? n : 60, seed = int.TryParse(Environment.GetEnvironmentVariable("FUZZ_SEED"), out int s) ? s : 1;
            // On a thread that writes "12,5", as a thread of another mod can on a computer set to German: the texts of an answer still have a point.
            var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone(); comma.NumberFormat.NumberDecimalSeparator = ","; var usual = CultureInfo.CurrentCulture; CultureInfo.CurrentCulture = comma;
            try {
            var all = JObject.Parse(Api.Describe(null)); var types = all["types"].Where(t => (string)t["junction"] != "roads_meet").ToList(); var general = all["settings"].ToList(); var random = new Random(seed); int plans = 0, reasons = 0;
            for (int i = 0; i < count; i++)
            {
                var t = types[random.Next(types.Count)]; double least = (double)t["least"], most = (double)t["most"]; Func<double> chance = random.NextDouble;
                // Mostly inside what is allowed, sometimes right at an end, and now and then beyond it.
                Func<double, double, bool, double> pick = (from, to, whole) => { double c = chance(), v = c < 0.15 ? from : c < 0.3 ? to : c < 0.315 ? from - (to - from) * 0.5 - 1 : c < 0.33 ? to + (to - from) * 0.5 + 1 : from + chance() * (to - from); return whole ? Math.Round(v) : Math.Round(v, 2); };
                var set = new List<string>();
                foreach (var k in t["settings"]) if (chance() < 0.35) set.Add($"'{k["name"]}':{N(pick((double)k["least"], (double)k["most"], (bool)k["whole"]))}");
                foreach (var g in general) if (chance() < 0.12 && (string)g["name"] != "tries") { double a = (double)g["least"], b = (double)g["most"]; set.Add($"'{g["name"]}':{N(pick(a, b, a == Math.Round(a) && b == Math.Round(b) && b - a <= 10))}"); }
                set.Add("'tries':" + (10 + random.Next(30))); if (chance() < 0.3) set.Add("'variant':" + random.Next(1, 6));
                double heading = Math.Round(chance() * 360), angle = Math.Round(pick(least, most, false)); var q = new List<string> { $"'junction':'{t["junction"]}'", $"'at':[{N(chance() * 4000 - 2000)},{N(chance() * 4000 - 2000)}]", $"'heading_deg':{N(heading)}", $"'second_heading_deg':{N(heading + angle)}", $"'type':'{((string)t["name"]).Replace("'", "")}'", "'settings':{" + string.Join(",", set) + "}", "'seconds':6" };
                foreach (string bend in new[] { "bend_radius", "second_bend_radius" }) if (chance() < 0.25) q.Add($"'{bend}':{N((chance() < 0.5 ? -1 : 1) * (400 + chance() * 3000))}");
                if (chance() < 0.2) q.Add("'flip':true"); if (chance() < 0.2) q.Add("'nearest':true"); if (chance() < 0.15) q.Add($"'carriageway_gap':{N(8 + chance() * 60)}"); if (chance() < 0.1) q.Add("'diagnostics':true");
                string question = "{" + string.Join(",", q) + "}"; JObject r;
                var city = new FakeCity(); try { Solving.game = city; r = JObject.Parse(Api.Solve(question.Replace('\'', '"'), null, default).Result); }
                catch (Exception e) { Check(false, $"{question}: {e}"); continue; }
                string said = string.Join("; ", (r["problems"] ?? new JArray()).Concat(r["refused"] ?? new JArray()).Select(x => x["code"] + ": " + x["text"]));
                Check(((JArray)r["faults"]).Count == 0 && !said.Contains("fault"), $"{question}: {r["faults"]} {said}");
                if ((bool)r["ok"]) { plans++; foreach (var p in r["plans"]) Check(((JArray)p["roads"]).Count > 0 && p["roads"].All(road => road["curve"].SelectMany(c => c).All(v => !double.IsNaN((double)v) && !double.IsInfinity((double)v) && Math.Abs((double)v) < 1e5)), $"{question}: a plan with a place that is no place"); Whole(city, r, question, (string)t["name"] != "Half diamond"); }
                else { reasons++; Check(said.Length > 0, $"{question}: neither a plan nor a reason"); if (Environment.GetEnvironmentVariable("FUZZ_SAY") != null) Console.WriteLine("  " + Question.Cut(said, 150)); }
            }
            Console.WriteLine($"fuzz: {count} questions from seed {seed}, {plans} with plans, {reasons} with reasons");
            } finally { CultureInfo.CurrentCulture = usual; }
        });
        Test("fuzz: a player who drags and clicks by chance", () =>
        {
            int count = int.TryParse(Environment.GetEnvironmentVariable("FUZZ"), out int n) ? n : 60, seed = int.TryParse(Environment.GetEnvironmentVariable("FUZZ_SEED"), out int s) ? s : 1;
            var city = new FakeCity(); Solving.game = city; var warned = new List<string>(); var before = Solving.warn; Solving.warn = m => { lock (warned) warned.Add(m); };
            var random = new Random(seed); Func<double> chance = random.NextDouble; var planner = new Planner(); int plans = 0, near = 0, none = 0; string did = "";
            try
            {
                Choice c = null; Aim aim = null; Drawn plan = null;
                for (int i = 0; i < count; i++)
                {
                    try
                    {
                        if (c == null || chance() < 0.12)
                        {
                            var type = Solver.Recipes[random.Next(Solver.Recipes.Count)]; c = new Choice(); c.Pick(type); aim = Aim.At(city, new V(chance() * 2000 - 1000, chance() * 2000 - 1000), c); plan = null; did = "picks " + type.name;
                        }
                        else if (plan == null) { c.FreeAll(); did += ", resets all"; }
                        else
                        {
                            var handles = plan.Handles(); double what = chance();
                            if (what < 0.45 && handles.Count > 0)
                            {
                                var h = handles[random.Next(handles.Count)]; bool one = h.own != null && chance() < 0.3; double to = chance() < 0.1 ? h.value * 4 + 50 : chance() < 0.1 ? 0 : h.value * (0.5 + chance()) + (chance() - 0.5) * 10;
                                if (h.knob != Settings.kStub) { c.Drag(plan, h, one, to); did += $", drags {(one ? h.own : h.knob)} from {N(h.value)} to {N(to)}"; }
                                else { c.rotation += Math.Round((chance() - 0.5) * 80); did += ", turns it"; }
                            }
                            else if (what < 0.55) { c.Hold(plan); c.angle = Math.Round(c.LeastAngle + chance() * (c.MostAngle - c.LeastAngle)); did += ", angle " + N(c.angle); }
                            else if (what < 0.65) { bool second = chance() < 0.5; double to = Math.Round((chance() * 2 - 1) * c.MostBend, 2); c.Bend(second, to); did += ", bends to " + N(to); }
                            else if (what < 0.75) { int to = random.Next(0, 5); c.Order(to, plan.type); did += ", levels " + to; }
                            else if (what < 0.82) { int to = random.Next(1, 7); c.SetLanes(to, aim); did += ", lanes " + to; }
                            else if (what < 0.9 && handles.Any(h => h.own != null)) { var h = handles.Where(x => x.own != null).ElementAt(random.Next(handles.Count(x => x.own != null))); string ramp = h.own.Substring(h.own.IndexOf('@') + 1); bool did2 = c.Switch(plan, ramp); did += $", switches {ramp} ({did2})"; }
                            else if (what < 0.95) { c.TurnOver(aim, plan, true); did += ", flips"; }
                            else { c.FreeAll(); did += ", resets all"; }
                        }
                        // The switch for tight bends goes on and off in between, as on the options page, and sizes go down to the end of the slider.
                        if (chance() < 0.15) { Sheet.Tight = !Sheet.Tight; planner.ForgetMarks(); if (!Sheet.Tight) c.Raise(); did += Sheet.Tight ? ", allows tight bends" : ", forbids tight bends"; }
                        if (chance() < 0.12) { c.Across = c.Ends[0]; did += ", smallest size"; }
                        planner.Start(c.Ask(aim, 3), aim, c.rotation); for (int w = 0; w < 1500 && planner.Busy; w++) System.Threading.Thread.Sleep(10);
                        Check(!planner.Busy, did + ": still looking after 15 s"); var got = planner.News(out bool done); var refused = planner.Refused; plan = got?.FirstOrDefault() ?? planner.Near;
                        Check(refused == null || refused.title != "fault", did + ": a fault"); Check(plan != null || refused != null, did + ": neither a plan nor a reason");
                        if (got != null && got.Count > 0) { plans++; Check(!plan.Broken && plan.faults.Count == 0 && plan.roads.Count > 0, did + ": a plan that is not whole: " + string.Join("; ", plan.faults)); } else if (plan != null) near++; else none++;
                        // The marks of the sliders are still being looked for when the next question comes.
                        if (got != null && got.Count > 0) { var recipe = Solver.Find(plan.type); planner.Mark(c.AskAs(aim, plan), Sheet.Of(recipe.At(c.Between(aim))).Where(r => !r.toggle && plan.used.ContainsKey(r.name)).Select(r => r.From(plan.used[r.name])).ToList()); if (chance() < 0.5) System.Threading.Thread.Sleep(random.Next(300)); }
                        if (plan != null) { plan.Handles(); plan.Arrows(0); Rules.Of(plan, name => city.Named(name, out _), city.Left); }
                    }
                    catch (Exception e) { Check(false, did + ": " + e); c = null; }
                    lock (warned) { foreach (string w in warned) Check(false, did + ": " + Question.Cut(w, 600)); warned.Clear(); }
                    if (did.Length > 700) did = "…" + did.Substring(did.Length - 600);
                }
            }
            finally { planner.Stop(); planner.ForgetMarks(); Solving.warn = before; Sheet.Tight = false; }
            Console.WriteLine($"fuzz: {count} steps of a player from seed {seed}, {plans} plans, {near} shown though they do not fit, {none} with a reason alone");
        });
    }
}
