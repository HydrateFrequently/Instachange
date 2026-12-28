using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Instachange;
using Newtonsoft.Json.Linq;
using RampSolver;

/// <summary>Solves every square of src/Tool/Presets.cs on made-up flat land and writes its roads down for draw.py. Arguments: the folder to write to, and a part such as 0/4.</summary>
internal static class Pre
{
    private static int Main(string[] args)
    {
        Directory.CreateDirectory(args[0]); var part = (args.Length > 1 ? args[1] : "0/1").Split('/').Select(int.Parse).ToArray(); int missing = 0, n = 0; var land = new FakeCity(); Solving.game = land;
        foreach (var p in Catalog.Tiles.SelectMany(t => Preset.Of(t.type)).Distinct())
        {
            if (n++ % part[1] != part[0]) continue;
            var c = new Choice(); c.Pick(Catalog.Of(p.type).Recipe); c.Take(p); var aim = Aim.At(land, new V(), c); var planner = new Planner(); planner.Start(c.Ask(aim, 4), aim, c.rotation); Drawn plan = null; bool done = false;
            for (var clock = System.Diagnostics.Stopwatch.StartNew(); !done && clock.Elapsed.TotalSeconds < 20; System.Threading.Thread.Sleep(10)) { var news = planner.News(out done); if (news != null && news.Count > 0) plan = news[0]; }
            if (plan == null) { missing++; Console.WriteLine($"{p.type}, {p.name}: {planner.Refused?.said ?? "nothing"}"); continue; }
            var tracks = new JArray(plan.roads.GroupBy(r => r.track).Select(g => new JObject { ["n"] = g.Key, ["prefab"] = g.First().prefab, ["s"] = new JArray(g.Select(r => new JArray(Enumerable.Range(0, 11).Select(i => At(r.curve, i / 10.0))))) }));
            File.WriteAllText(System.IO.Path.Combine(args[0], p.Icon + ".json"), new JObject { ["tracks"] = tracks, ["shape"] = Shape(plan) }.ToString(Newtonsoft.Json.Formatting.None));
        }
        return missing > 0 ? 1 : 0;
    }

    /// <summary>What src/Tool/PresetShapes.cs keeps of it.</summary>
    private static JObject Shape(Drawn plan)
    {
        Func<double, double> round = v => Math.Round(v, 3); var r = new JObject { ["type"] = plan.type, ["settings_used"] = new JObject(plan.used.Select(u => new JProperty(u.Key, round(u.Value)))) };
        if (plan.swapped != null) r["swapped"] = new JArray(plan.swapped); if (plan.turns != null && plan.turns.Count > 0) r["right_turns"] = plan.turns.DeepClone(); return r;
    }

    private static JArray At(P[] c, double t)
    {
        double u = 1 - t; Func<Func<P, double>, double> of = e => Math.Round(u * u * u * e(c[0]) + 3 * u * u * t * e(c[1]) + 3 * u * t * t * e(c[2]) + t * t * t * e(c[3]), 1); return new JArray(of(p => p.x), of(p => p.z), of(p => p.y));
    }
}
