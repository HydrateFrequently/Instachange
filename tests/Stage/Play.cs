using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Instachange;
using Newtonsoft.Json.Linq;
using RampSolver;

/// <summary>A long session by chance with the real tool. Arguments: the seed, the seconds that it goes on, and how rough the land is in metres.</summary>
internal static class Play
{
    private static int s_Wrong; private static readonly Dictionary<string, int> s_Count = new Dictionary<string, int>(); private static readonly Dictionary<string, List<double>> s_Waits = new Dictionary<string, List<double>>();
    private static readonly List<string> s_Did = new List<string>(); private static readonly bool s_Say = Environment.GetEnvironmentVariable("SAY") != null;
    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
    private static void Add(string what) { s_Count.TryGetValue(what, out int n); s_Count[what] = n + 1; }
    private static void Wrong(string kind, string text) { s_Wrong++; Add("WRONG " + kind); if (s_Count["WRONG " + kind] <= 6) Console.WriteLine($"WRONG {kind}: {text}\n   after: {string.Join(" | ", s_Did.Skip(Math.Max(0, s_Did.Count - 14)))}"); }

    internal static FakeCity Land(double rough, int seed)
    {
        var r = new Random(seed); var f = Enumerable.Range(0, 7).Select(i => { double wave = new[] { 1900, 1300, 900, 640, 450, 330, 240 }[i], a = r.NextDouble() * Math.PI * 2; return new[] { Math.Cos(a) * 2 * Math.PI / wave, Math.Sin(a) * 2 * Math.PI / wave, r.NextDouble() * 6.28, rough * wave / 1900 * (0.7 + 0.6 * r.NextDouble()) }; }).ToArray();
        return new FakeCity { ground = v => 500 + f.Sum(k => k[3] * Math.Sin(k[0] * v.x + k[1] * v.z + k[2])) };
    }

    private static string Shape(Drawn d) => d == null ? "none" : d.type + " " + string.Join(" ", d.used.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + N(x.Value)));

    private static int Main(string[] args)
    {
        // What the recorder has written goes again, unless KEEP says that it is wanted.
        string kept = Colossal.PSI.Environment.EnvPath.kUserDataPath; AppDomain.CurrentDomain.ProcessExit += (s, e) => { if (!Directory.Exists(kept)) return; if (Environment.GetEnvironmentVariable("KEEP") != null) Console.WriteLine("recorded: " + kept); else Directory.Delete(kept, true); };
        if (args.Length > 0 && args[0] == "checks") { int n = Checks.Run(); Environment.Exit(n); return n; }
        if (args.Length > 0 && args[0] == "loose") return Loose.Run(int.Parse(args[1]), double.Parse(args[2], CultureInfo.InvariantCulture), double.Parse(args[3], CultureInfo.InvariantCulture), args.Length > 4 ? args[4] : null);
        if (args.Length > 0 && args[0] == "even") { int n = Even.Run(args.Length > 1 ? int.Parse(args[1]) : 4, args.Length > 2 ? int.Parse(args[2]) : 1, args.Length > 3 ? args[3] : "Turbine"); Environment.Exit(n); return n; }
        if (args.Length > 0 && args[0] == "chains") { int n = Chains.Run(args); Environment.Exit(n); return n; }
        if (args.Length > 0 && args[0] == "hover") { int n = Hover.Run(args); Environment.Exit(n); return n; }
        if (args.Length > 0 && args[0] == "aside") { int n = Aside.Run(args); Environment.Exit(n); return n; }
        if (args.Length > 0 && args[0] == "flicks") { int n = Flicks.Run(args); Environment.Exit(n > 0 ? 1 : 0); return n; }
        if (args.Length > 0 && args[0] == "sideways") { int n = Sideways.Run(args); Environment.Exit(n > 0 ? 1 : 0); return n; }
        if (args.Length > 0 && args[0] == "bows") { int n = Bowed.Run(args); Environment.Exit(n); return n; }
        int seed = args.Length > 0 ? int.Parse(args[0]) : 1; double seconds = args.Length > 1 ? double.Parse(args[1], CultureInfo.InvariantCulture) : 60, rough = args.Length > 2 ? double.Parse(args[2], CultureInfo.InvariantCulture) : 0; string only = args.Length > 3 ? args[3] : null;
        var random = new Random(seed); Func<double> chance = random.NextDouble; var city = Land(rough, seed); double end = UnityEngine.Time.realtimeSinceStartup + seconds; if (Environment.GetEnvironmentVariable("LEFT") != null) city.left = true; if (rough > 0 && chance() < 0.5) { double level = 500 - rough / 3; city.water = v => city.ground(v) < level ? level : (double?)null; } double refuse = double.TryParse(Environment.GetEnvironmentVariable("REFUSE"), NumberStyles.Float, CultureInfo.InvariantCulture, out double rf) ? rf : 0;
        var p = new Player(city); p.takes = d => refuse <= 0 || (uint)(d.key ?? "").GetHashCode() % 1000 >= refuse * 1000; var tool = p.tool; var c = p.Choice; int spot = 0;
        while (UnityEngine.Time.realtimeSinceStartup < end)
        {
            var types = Solver.Recipes.Where(r => !r.drawn && Catalog.Of(r.name) != null && (only == null || r.name.StartsWith(only, StringComparison.Ordinal))).ToList(); var type = types[random.Next(types.Count)]; V at = new V(spot % 5 * 5000, spot / 5 * 5000); spot++; s_Did.Clear();
            try
            {
                if (chance() < 0.7) { lock (city) s_Did.Add(Loose.Roads(city, at, random)); }
                tool.Set("placed", 0); tool.Set("reset", 1); s_Did.Add("picks " + p.Pick(type.name)); if (!p.Place(at)) { Add("not placed"); var bad = p.Trouble(); foreach (var t in bad) Wrong("log", t); continue; }
                Add("placed"); string first = Told(p); int depth = 0, since = Steps(p); var firstShape = Shape(tool.Plan); bool firstGood = p.Good;
                for (int i = 0; i < 14 && UnityEngine.Time.realtimeSinceStartup < end; i++)
                {
                    var before = tool.Plan; bool good = p.Good; string told = Told(p), shape = Shape(before); int steps = Steps(p); double t0 = UnityEngine.Time.realtimeSinceStartup; string did = Act(p, chance, random, out string kind, out Action undoBySetting, out bool pull); if (did == null) continue;
                    s_Did.Add(did); if (s_Say) Console.WriteLine($"  {did}"); bool rested = p.Rest(); double took = UnityEngine.Time.realtimeSinceStartup - t0; if (!s_Waits.TryGetValue(kind, out var w)) s_Waits[kind] = w = new List<double>(); w.Add(took); Add("did " + kind);
                    foreach (var t in p.Trouble()) Wrong("log", t); if (!rested) { string wait = p.Wait; bool later = p.Rest(90); Wrong("no rest", did + ": " + wait + (later ? $"; it rests after {N(UnityEngine.Time.realtimeSinceStartup - t0)} s" : "; never")); break; }
                    if (!tool.Placed) { if (kind != "key") Wrong("not placed any more", did); break; }
                    try { JObject.Parse(p.panel.GetType().GetMethod("State", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(p.panel, null).ToString()); } catch (Exception e) { Wrong("panel", e.ToString()); }
                    if (Steps(p) < since) { since = Steps(p); first = Told(p); firstGood = p.Good; } // the random Undo went back to before this interchange was placed: from here on this is the start
                    s_Did[s_Did.Count - 1] += p.Good ? " (ok)" : tool.Plan == null ? " (none)" : " (red)"; if (!p.Good) Add("red after " + kind); Check(p, did, kind, before, good, pull);
                    int now = Steps(p); if (now > steps + 1) Wrong("steps", $"{did}: {steps} steps before and {now} after"); if (now == steps && Told(p) != told && !kind.StartsWith("slide") && !Steps_(kind)) Wrong("no step", did + ": changed, and Undo doesn't know it\n" + Differ(told, Told(p)));
                    if (good && !p.Good && refuse <= 0)
                    {
                        // Back by hand: the setting gets its old value again. What fitted then has to fit now.
                        if (undoBySetting != null && (s_Back || chance() < 0.5)) { undoBySetting(); s_Did.Add("sets it back"); p.Rest(); if (!p.Good) Wrong("stuck", $"{did}: red, and setting it back stays red: {tool.Refused?.said}\n   was {shape}\n   now {Shape(tool.Plan)}\n   {p.Why}"); else Add("came back by hand"); foreach (var t in p.Trouble()) Wrong("log", t); continue; }
                    }
                    if ((!p.Good || chance() < 0.15) && tool.Undoes == "step" && now == steps + 1)
                    {
                        tool.Set("undo", 1); s_Did.Add("undo"); if (!p.Rest()) Wrong("no rest", "undo: " + p.Wait); if (Told(p) != told) Wrong("undo", did + ": not as before\n" + Differ(told, Told(p))); if (good && !p.Good && refuse <= 0) Wrong("undo red", $"{did}: {tool.Refused?.said} {p.Why}"); else if (good && refuse <= 0 && Shape(tool.Plan) != shape) Wrong("undo shape", $"{did}:\n   was {shape}\n   now {Shape(tool.Plan)}"); foreach (var t in p.Trouble()) Wrong("log", t); Add("undone");
                    }
                }
                while (tool.Placed && tool.Undoes == "step" && Steps(p) > since && depth++ < 40) { tool.Set("undo", 1); p.Run(2); } if (tool.Placed && depth > 0) { p.Rest(); if (Told(p) != first) Wrong("undo all", Differ(first, Told(p))); else if (firstGood && refuse <= 0 && !p.Good) Wrong("undo all red", tool.Refused?.said + " " + p.Why); else Add("undone to the start"); }
            }
            catch (Exception e) { foreach (var t in p.Trouble()) Wrong("log", t); Wrong("fault", e.ToString()); Game.Tools.ToolBaseSystem.s_Tools.activeTool = tool; p.Hold(false); p.Keys(false, false); }
        }
        Console.WriteLine($"seed {seed}, rough {rough}, frames {p.frames}, slowest frame {p.worst * 1000:0} ms, wrong {s_Wrong}"); foreach (var x in s_Count.OrderBy(x => x.Key, StringComparer.Ordinal)) Console.WriteLine($"   {x.Value,5} {x.Key}");
        foreach (var x in s_Waits) Console.WriteLine($"   wait {x.Key}: middle {x.Value.OrderBy(v => v).ElementAt(x.Value.Count / 2):0.00}, longest {x.Value.Max():0.00} s"); Environment.Exit(s_Wrong > 0 ? 1 : 0); return 0;
    }
    /// <summary>One of these again within a moment is still the same change.</summary>
    private static bool Steps_(string kind) => Instachange.Steps.Slides(kind);
    private static string Told(Player p) => p.Choice.Told();
    private static int Steps(Player p) => p.Get<Steps>("m_Steps").Count;
    private static string Differ(string a, string b) { var x = a.Split('\n'); var y = b.Split('\n'); return string.Join("\n", x.Except(y).Select(l => "      - " + l).Concat(y.Except(x).Select(l => "      + " + l))); }

    /// <summary>What holds after every change.</summary>
    private static void Check(Player p, string did, string kind, Drawn before, bool good, bool pull)
    {
        var plan = p.tool.Plan; if (plan == null) { if (p.tool.Last == null && p.tool.Refused == null) Wrong("nothing", did + ": neither a plan nor a reason"); return; } if (pull && good && plan.Broken && Calm.Stays(s_Knob)) Wrong("pull red", $"{did}: {p.tool.Refused?.said}");
        if (plan.Broken) return; var c = p.Choice; foreach (var x in plan.used) if (x.Key != Ends.kArms && c.Locked(x.Key) is double set && Math.Abs(set - x.Value) > 0.11) Wrong("lock", $"{did}: {x.Key} is locked at {N(set)}, and the plan has {N(x.Value)}");
        if (c.type != null && !c.IsMixed && plan.type != c.type.name) Wrong("type", $"{did}: {plan.type} for {c.type.name}"); if (plan.flipped != c.flip) Wrong("flip", did);
        // Only Shift makes one ramp different.
        if (kind == "pull" && before != null && before.type == plan.type) foreach (var g in before.used.Where(x => x.Key.Contains('@')).GroupBy(x => x.Key.Split('@')[0])) { var was = g.ToList(); if (was.Count < 2 || was.Any(x => !plan.used.ContainsKey(x.Key))) continue; double a = was.Max(x => x.Value) - was.Min(x => x.Value), b = was.Max(x => plan.used[x.Key]) - was.Min(x => plan.used[x.Key]); if (Math.Abs(a - b) > 1) Wrong("uneven", $"{did}: {g.Key} spread {N(a)} to {N(b)}"); }
    }
    private static string s_Knob;
    /// <summary>Mostly settings, and each that turns the interchange red is set back by hand.</summary>
    private static readonly bool s_Back = Environment.GetEnvironmentVariable("BACK") != null;

    private static string Act(Player p, Func<double> chance, Random random, out string kind, out Action back, out bool pull)
    {
        var tool = p.tool; var c = p.Choice; back = null; pull = false; double what = s_Back && chance() < 0.7 ? 0.5 + chance() * 0.5 : chance(); kind = "";
        if (what < 0.38)
        {
            p.See(tool.Target.at); p.Run(12); var all = p.Points(); if (all.Count == 0) return null; var h = all[random.Next(all.Count)]; bool shift = chance() < 0.35; double a = chance() * Math.PI * 2, far = 5 + chance() * chance() * 260; V by = V.Along(a) * far; s_Knob = h.knob; double secs = chance() < 0.3 ? 0.05 : chance() * 1.2;
            kind = shift ? "pull with Shift" : "pull"; pull = true; int undone = Steps(p); if (!p.Pull(h, by, secs, shift)) { return null; } return $"{kind} {h.own ?? h.knob} by {N(by.x)} {N(by.z)} in {N(secs)} s";
        }
        if (what < 0.43)
        {
            p.See(tool.Target.at); p.Run(12); var all = p.Points().Where(x => x.track != null && Choice.Becomes(tool.Plan ?? tool.Last, x.track) != null).ToList(); if (all.Count == 0) return null; var h = all[random.Next(all.Count)]; p.Point(p.Stands(h)); p.Run(8); p.Point(p.Stands(h)); p.Run(2); p.Keys(false, true); p.Run(1); string was = c.Told(); p.Click(); p.Keys(false, false); if (c.Told() == was) return null; kind = "switch"; return "Ctrl + click on " + (h.own ?? h.knob);
        }
        if (what < 0.5) { p.See(tool.Target.at); p.Run(12); var all = p.Arrows().Where(x => !x.off).ToList(); if (all.Count == 0) return null; var a = all[random.Next(all.Count)]; kind = "arrow"; return p.Arrow(a) ? $"arrow {a.ramp ?? (a.first ? "first" : "second")} {(a.up ? "up" : "down")}" : null; }
        if (what < 0.72)
        {
            var rows = Sheet.Of(c.Shape).Where(r => r.name != "max_height").ToList(); var r = rows[random.Next(rows.Count)]; double to = Math.Round((r.least + chance() * (r.most - r.least)) / r.step) * r.step; double? was = c.Locked(r.name); double used = tool.Last != null && tool.Last.used.TryGetValue(r.name, out double u) ? u : r.usual; kind = "slider";
            if (was != null && chance() < 0.4) { tool.Set("free:" + r.name, 1); back = () => tool.Set("fix:" + r.name, was.Value); return "frees " + r.name; }
            // A slider reports many values on its way.
            for (int i = 1; i <= 4; i++) { tool.Set("fix:" + r.name, used + (to - used) * i / 4); p.Run(3); } back = () => { if (was != null) tool.Set("fix:" + r.name, was.Value); else tool.Set("free:" + r.name, 1); }; return $"{r.name} from {N(used)} to {N(to)}";
        }
        kind = new[] { "angle", "rotation", "elevation", "bend", "secondBend", "flip", "size", "preset", "auto", "lanes", "gap", "roadLanes", "turn", "undo", "tight", "through", "reset", "others", "compact", "spokes" }[random.Next(20)]; string name = kind;
        switch (kind)
        {
            case "angle": { double was = c.angle, to = Math.Round(c.LeastAngle + chance() * (c.MostAngle - c.LeastAngle)); tool.Set(name, to); back = () => tool.Set(name, was); return "angle " + N(was) + " to " + N(to); }
            case "rotation": { double was = c.rotation, to = Math.Round(chance() * 360); tool.Set(name, to); back = () => tool.Set(name, was); return "rotation " + N(to); }
            case "elevation": { bool up = chance() < 0.5; tool.Set(name, up ? 1 : 0); back = () => tool.Set(name, up ? 0 : 1); return "elevation " + (up ? "up" : "down") + " to " + N(c.elevation); }
            case "bend": case "secondBend": { double was = name == "bend" ? c.bend : c.secondBend, to = Math.Round((chance() * 2 - 1) * c.MostBend, 2); bool split = c.Split(name != "bend"); tool.Set(name, to); if (!split) back = () => tool.Set(name, was); return name + " " + N(to); }
            case "flip": tool.Set(name, 1); back = () => tool.Set(name, 1); return "flip";
            case "size": { var e = c.Ends; double was = c.Across ?? 0, to = e[0] + chance() * (e[1] - e[0]); tool.Set(name, to); back = () => tool.Set(name, was); return "size " + N(to); }
            case "preset": { var l = Preset.Of(c.type?.name); if (l.Count == 0) return null; int i = random.Next(l.Count); tool.Set(name, i); return "preset " + l[i].name; }
            case "auto": tool.Set(name, c.auto ? 0 : 1); return "auto " + c.auto; case "lanes": { int was = c.LanesAt(tool.Target), to = random.Next(1, 6); tool.Set(name, to); back = () => tool.Set(name, was); return "lanes " + to; }
            case "gap": { double was = c.gap ?? 0, to = Math.Round(chance() * 80); tool.Set(name, to); back = () => tool.Set(name, was); return "gap " + to; } case "roadLanes": { int was = c.roadLanes, to = random.Next(1, 5); tool.Set(name, to); back = () => tool.Set(name, was); return "roadLanes " + to; }
            case "turn": { p.Over(tool.Target.at + new V(400, 300)); p.Frame(); tool.secondaryApplyAction.pressed = true; p.Frame(); var m = Game.Input.InputManager.instance.mousePosition; if (chance() < 0.6) for (int i = 0; i < 6; i++) { p.Point(new V(m.x + 20 * i, m.y)); p.Frame(); } tool.secondaryApplyAction.pressed = false; p.Frame(); return "right mouse button to " + N(c.rotation); }
            case "undo": if (tool.Undoes != "step") return null; tool.Set(name, 1); return "undo"; case "tight": Stage.tight = !Stage.tight; p.Run(2); kind = "slide tight"; return "tight " + Stage.tight;
            case "through": { int was = (int)c.through, to = random.Next(3); tool.Set(name, to); back = () => tool.Set(name, was); return "through " + to; } case "reset": tool.Set(name, 1); return "reset"; case "others": tool.Set(name, 1); return "others free"; case "compact": tool.Set(name, c.compact ? 0 : 1); return "compact " + c.compact;
            case "spokes": if (!c.TakesSpokes(tool.Target)) return null; { int to = random.Next(3, 7); tool.Set(name, to); return "spokes " + to; }
        }
        return null;
    }
}
