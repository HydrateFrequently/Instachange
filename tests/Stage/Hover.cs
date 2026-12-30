using System; using System.Collections.Generic; using System.Globalization; using System.Linq;
using Instachange; using RampSolver;

/// <summary>
/// "hover [plain|lock|turn|to|along] [rough] [seed] [part such as 0/4] [type]": the pointer goes over the map in small steps, as somebody does who lines an interchange up with a road, and how large it is at each place.
/// to: up to an existing highway and onto it; along: on that highway, from side to side.
/// With lock, Size is locked at the first place, and with turn it is placed and turned instead (owner, 29 December 2026: "size jumping while trying to line it up with an existing road close by").
/// </summary>
internal static class Hover
{
    public static int Run(string[] a)
    {
        string how = a.Length > 1 ? a[1] : "plain"; double rough = a.Length > 2 ? double.Parse(a[2], CultureInfo.InvariantCulture) : 0; int seed = a.Length > 3 ? int.Parse(a[3]) : 1; var part = (a.Length > 4 ? a[4] : "0/1").Split('/').Select(int.Parse).ToArray(); string only = a.Length > 5 ? a[5] : null;
        var types = Solver.Recipes.Where(r => !r.drawn && Catalog.Of(r.name) != null).Select(r => r.name).ToList(); types.Add(null); int k = 0, all = 0, red = 0; double jumps = 0, worst = 0, wait = 0, legs = 0, longest = 0, out1 = 0;
        foreach (string type in types.Where(t => only == null || t == only || only == "best" && t == null)) if (k++ % part[1] == part[0])
        {
            var city = Play.Land(rough, seed); if (how == "to" || how == "along") city.Highway(new V(-1600, 0), new V(1600, 0)); else city.Road("Highway Oneway - 3 lanes", Enumerable.Range(0, 9).Select(i => { var v = new V(-1600 + 400 * i, 620); return new P(v, city.Ground(v)); }).ToArray()); // a highway goes by
            var p = new Player(city); p.Pick(type ?? "Turbine"); if (type == null) p.tool.TrySetPrefab(Game.Prefabs.PrefabSystem.all[Catalog.Tiles.First(t => t.type == null).Prefab]); p.See(new V()); p.Over(new V(60, 0)); p.Run(3); var sizes = new List<string>(); var ends = new Dictionary<string, double>(); string shot = ""; var shown = new HashSet<string>(); double was = 0, before = UnityEngine.Time.realtimeSinceStartup; string kind = null;
            for (int i = 0; i < 9; i++)
            {
                double t0 = UnityEngine.Time.realtimeSinceStartup; if (how == "turn" && i > 0) p.tool.Set("rotation", i * 7); else p.Over(how == "to" ? new V(20, -360 + 45 * i) : how == "along" ? new V(-160 + 40 * i, 5 * (i % 3)) : new V(13 * i, -31 * i)); p.Run(3); p.Rest(20); double took = UnityEngine.Time.realtimeSinceStartup - t0; wait += took; var plan = p.tool.Plan; all++;
                bool good = plan != null && !plan.Broken; if (!good) red++; double now = plan?.across ?? 0; if (was > 0 && good && (type != null || plan.type == kind)) { jumps += Math.Abs(now - was); worst = Math.Max(worst, Math.Abs(now - was)); } sizes.Add((good ? "" : "RED") + now.ToString("0") + (took > 2 ? "(" + took.ToString("0.0") + "s)" : "")); if (good && plan.type != kind) ends.Clear();
                if (good) foreach (var e in plan.ends) if (e.leg != null) { double far = (e.at.Flat - plan.aim.at).Length; out1 = Math.Max(out1, far); if (ends.TryGetValue(e.leg, out double had)) { double by = Math.Abs(far - had); legs += by; longest = Math.Max(longest, by); if (by > 60) shot += $" {i}:{e.leg} {had:0}>{far:0}"; } ends[e.leg] = far; }
                if (Environment.GetEnvironmentVariable("SAY") != null && plan != null) Console.WriteLine($"  {i}: {(good ? "" : "red ")}{now:0} m, {took:0.0} s: {string.Join(", ", plan.used.Select(u => $"{u.Key} {u.Value:0.#}"))}; legs {string.Join(", ", plan.ends.Where(e => e.leg != null).Select(e => $"{e.leg} {(e.at.Flat - plan.aim.at).Length:0}"))}{(good ? "" : ": " + string.Join("; ", p.said))}"); p.said.Clear();
                if (good) { was = now; kind = plan.type; } else if (shown.Add(p.Why)) shot += "\n      red: " + p.Why.Substring(0, Math.Min(150, p.Why.Length));
                if (i == 0) { if ((how == "lock" || how == "turn") && plan != null) { if (how == "turn") p.Click(); p.tool.Set("size", Math.Round(plan.across)); p.Rest(); } }
            }
            Console.WriteLine($"{type ?? "Best fit",-40} {string.Join(" ", sizes)}   {(UnityEngine.Time.realtimeSinceStartup - before) / 9:0.0} s each{(shot == "" ? "" : "\n      legs:" + shot)}"); foreach (string t in p.Trouble()) Console.WriteLine("  log " + t);
        }
        Console.WriteLine($"TOTAL {all} places, red {red}, jumps {jumps:0} m, largest {worst:0} m, legs {legs:0} m, largest {longest:0} m, longest leg {out1:0} m, {wait / Math.Max(1, all):0.00} s each"); return 0;
    }
}
