using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Instachange;
using RampSolver;

/// <summary>A long session by chance in which the interchange mostly still follows the mouse, over roads that are there, and is built, taken back and built upon. Arguments after "loose": the seed, the seconds, how rough the land is, and how the name of the type begins.</summary>
internal static class Loose
{
    private static readonly Dictionary<string, int> s_Count = new Dictionary<string, int>(); private static readonly List<string> s_Did = new List<string>(); private static int s_Wrong;
    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
    private static void Add(string what) { s_Count.TryGetValue(what, out int n); s_Count[what] = n + 1; }
    private static void Wrong(string kind, string text) { s_Wrong++; Add("WRONG " + kind); if (s_Count["WRONG " + kind] <= 5) Console.WriteLine($"WRONG {kind}: {text}\n   after: {string.Join(" | ", s_Did.Skip(Math.Max(0, s_Did.Count - 14)))}"); }

    public static int Run(int seed, double seconds, double rough, string only)
    {
        var random = new Random(seed); Func<double> chance = random.NextDouble; Player p = null; InterchangeTool tool = null; Choice c = null; FakeCity city = null; double end = UnityEngine.Time.realtimeSinceStartup + seconds; Action last = null; var places = new List<V>(); int cities = 0; double refuse = double.TryParse(Environment.GetEnvironmentVariable("REFUSE"), NumberStyles.Float, CultureInfo.InvariantCulture, out double rf) ? rf : 0; long before = GC.GetTotalMemory(true); double worst = 0; int frames = 0;
        var types = Solver.Recipes.Where(r => !r.drawn && Catalog.Of(r.name) != null && (only == null || r.name.StartsWith(only, StringComparison.Ordinal))).ToList();
        while (UnityEngine.Time.realtimeSinceStartup < end)
        {
            // A new city now and then, with roads of all kinds that cross, end and run side by side.
            city = Play.Land(rough, seed * 100 + cities++); city.left = chance() < 0.25; if (chance() < 0.3) city.locked.Add("Highway Oneway - " + random.Next(1, 6) + " lanes"); if (chance() < 0.3) { double level = 500 - rough / 3; city.water = v => city.Ground(v) < level ? level : (double?)null; } places.Clear(); s_Did.Clear(); last = null;
            for (int i = 0; i < 3; i++)
            {
                V at = new V(i * 3000, 0); places.Add(at); s_Did.Add($"land {i}: {Roads(city, at, random)}");
            }
            if (p != null) { worst = Math.Max(worst, p.worst); frames += p.frames; } p = new Player(city); p.takes = d => refuse <= 0 || (uint)(d.key ?? "").GetHashCode() % 1000 >= refuse * 1000; OptionsPage.Lines = chance() < 0.3; tool = p.tool; c = p.Choice; V mouse = places[0]; p.See(mouse); p.Over(mouse); Preset square = null; var made = new Stack<Action>(); Unity.Entities.World.One.GetOrCreateSystemManaged<UndoSystem>().back = e => { if (made.Count > 0) lock (city) made.Pop()(); };
            s_Did.Add("picks " + p.Pick(types[random.Next(types.Count)].name));
            for (int step = 0; step < 45 && UnityEngine.Time.realtimeSinceStartup < end; step++)
            {
                try
                {
                    double what = chance(); string did; if (what < 0.4)
                    {
                        V to = chance() < 0.25 ? places[random.Next(places.Count)] + V.Along(chance() * 7) * (chance() * 900) : mouse + V.Along(chance() * 7) * (chance() * 200); int n = random.Next(1, 25); if ((to - mouse).Length > 600) { p.See(to); n = 1; } for (int i = 1; i <= n; i++) { p.Over(mouse + (to - mouse) * (i / (double)n)); p.Frame(); } mouse = to; did = $"moves to {N(to.x)} {N(to.z)}";
                    }
                    else if (what < 0.52) { did = "picks " + p.Pick(types[random.Next(types.Count)].name); square = null; }
                    else if (what < 0.66) { var l = Preset.Of(c.type?.name); if (l.Count == 0) continue; int i = random.Next(l.Count); bool fits = l[i].Fits(c, tool.Target); tool.Set("preset", i); square = fits ? l[i] : square; did = "square " + l[i].name + (fits ? "" : " (grey)"); }
                    else if (what < 0.72) { bool on = !tool.Placed; if (chance() < 0.5) { OptionsHit(); did = "key H"; } else { tool.Set("placed", on ? 1 : 0); did = on ? "freezes" : "unfreezes"; } p.Frame(); }
                    else if (what < 0.8)
                    {
                        p.Rest(); var plan = tool.Plan; if (!tool.Buildable || plan == null) continue; int notes = Notes; tool.Set("build", 1); p.Frame(); if (Notes == notes) { Wrong("build", "nothing was built: " + p.Why); continue; } lock (city) made.Push(city.Build(plan)); Add("built"); did = $"builds {plan.type}, {plan.roads.Count} roads"; square = null; p.Frame();
                    }
                    else if (what < 0.86) { string kind = tool.Undoes; if (kind == null) continue; int notes = Notes; tool.Set("undo", 1); p.Run(kind == "built" ? 14 : 6); did = "undo " + kind; square = null; if (kind == "built") { if (Notes != notes - 1) Wrong("undo built", "it is still there"); else Add("taken back"); } }
                    else if (what < 0.92) { var rows = Sheet.Of(c.Shape).Where(r => r.name != "max_height").ToList(); var r = rows[random.Next(rows.Count)]; double to = Math.Round((r.least + chance() * (r.most - r.least)) / r.step) * r.step; tool.Set("fix:" + r.name, to); did = r.name + " " + N(to); square = null; }
                    else if (what < 0.95) { tool.End(); tool.Begin(); did = "puts the tool away and takes it again"; }
                    else { string n = new[] { "flip", "reset", "variant", "snapRoads", "snapEnds", "lanes", "through" }[random.Next(7)]; double v = n == "through" ? random.Next(3) : n == "lanes" ? random.Next(1, 6) : random.Next(2); tool.Set(n, v); did = n + " " + v; if (n == "reset") square = null; }
                    s_Did.Add(did); Add("did " + did.Split(' ')[0]); bool rest = chance() < 0.75; if (!rest) p.Run(random.Next(1, 20)); else if (!p.Rest()) Wrong("no rest", did + ": " + p.Wait); foreach (var t in p.Trouble()) if (t.Contains("rules of a plan that does not fit")) Add("no rules for a red one"); else Wrong("log", t); if (!rest) continue; s_Did[s_Did.Count - 1] += p.Good ? " (ok)" : tool.Plan == null ? " (none)" : " (red)"; Check(p, did, square);
                    string state = p.panel.GetType().GetMethod("State", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(p.panel, null).ToString(); Newtonsoft.Json.Linq.JObject.Parse(state);
                }
                catch (Exception e) { foreach (var t in p.Trouble()) Wrong("log", t); Wrong("fault", e.ToString()); break; }
            }
        }
        p = null; tool = null; Console.WriteLine($"loose, seed {seed}, rough {rough}, cities {cities}, frames {frames}, slowest frame {worst * 1000:0} ms, memory {before / 1e6:0} to {GC.GetTotalMemory(true) / 1e6:0} MB, threads {System.Diagnostics.Process.GetCurrentProcess().Threads.Count}, wrong {s_Wrong}"); foreach (var x in s_Count.OrderBy(x => x.Key, StringComparer.Ordinal)) Console.WriteLine($"   {x.Value,5} {x.Key}"); Environment.Exit(s_Wrong > 0 ? 1 : 0); return 0;
    }
    /// <summary>Roads of one of the kinds that an interchange can lie on.</summary>
    public static string Roads(FakeCity city, V at, Random random)
    {
        Func<double> chance = random.NextDouble;
        double a = chance() * Math.PI; V one = V.Along(a), two = V.Along(a + (35 + chance() * 110) * Math.PI / 180); int kind = random.Next(5);
        string type = "Highway Oneway - " + random.Next(1, 5) + " lanes"; if (type.Contains("- 1 ")) type = "Highway Oneway - 1 lane"; Func<V, double> high = v => city.Ground(v) + 9;
        if (kind == 0) city.Highway(at - one * 1400, at + one * 1400, type: type); if (kind == 1) { city.Highway(at - one * 1400, at + one * 1400, type: type); city.Highway(at - two * 1400, at + two * 1400, height: high); }
        if (kind == 2) { city.Highway(at - one * 1400, at + one * 1400, type: type); city.Road(chance() < 0.5 ? "Medium Road" : "Small Road", Enumerable.Range(0, 21).Select(k => { V v = at + two * (-1000 + 100 * k); return new P(v, high(v)); }).ToArray()); } if (kind == 3) city.Highway(at + one * 150, at + one * 1500, type: type);
        if (kind == 4) city.Road("Highway Twoway - 4 lanes", Enumerable.Range(0, 25).Select(k => { V v = at + one * (-1200 + 100 * k); return new P(v, city.Ground(v)); }).ToArray());
        return new[] { "one highway", "two that cross", "a road over a highway", "one that ends", "two-way" }[kind];
    }
    private static int Notes => Unity.Entities.World.One.GetOrCreateSystemManaged<UndoSystem>().all.Count;
    private static void OptionsHit() => OptionsPage.FreezePressed = true;

    private static void Check(Player p, string did, Preset square)
    {
        var tool = p.tool; var c = p.Choice; var plan = tool.Plan; if (plan == null) { if (tool.Refused == null && tool.Target != null && tool.Last == null) Wrong("nothing", did + ": neither a plan nor a reason: " + p.Why); return; } if (plan.Broken) return;
        foreach (var x in plan.used) if (x.Key != Ends.kArms && c.Locked(x.Key) is double set && Math.Abs(set - x.Value) > 0.11) Wrong("lock", $"{did}: {plan.type}: {x.Key} is locked at {N(set)}, and the plan has {N(x.Value)}");
        if (c.type != null && plan.type != c.type.name) Wrong("type", $"{did}: {plan.type} for {c.type.name}"); if (plan.flipped != c.flip) Wrong("flip", did); if (!plan.aim.Same(tool.Target)) Wrong("place", did);
        if (square != null) { Add("squares looked at"); if (!c.Is(square)) Wrong("square", $"{did}: {square.type}, {square.name} is no longer lit"); }
        // Every road that the plan replaces or joins is there.
        foreach (var id in plan.remove) if (!p.city.Alive(id)) Wrong("gone", did + ": it replaces a road that is not there"); foreach (var n in plan.nodes) if (n.joins != null && !p.city.Alive(n.joins.Value)) Wrong("gone", did + ": it joins a node that is not there");
    }
}
