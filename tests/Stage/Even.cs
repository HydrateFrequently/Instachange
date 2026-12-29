using System; using System.Collections.Generic; using System.Globalization; using System.Linq;
using Instachange; using Newtonsoft.Json.Linq; using RampSolver;

/// <summary>
/// "even [seeds] [first] [type]": changes by chance without Shift, one after the other, and after each one whether the right turns still go alike.
/// A plain change shapes all ramps of a kind (owner, 28 December 2026: "the differing curves and assymetry is what i meant by weird").
/// </summary>
internal static class Even
{
    /// <summary>How each right turn runs: with which exits of its own, and in what kind of shape. Only for a crossing near to a right angle, where all corners are nearly the same.</summary>
    public static string[] Ways(Drawn d) => d?.turns == null ? new string[0] : d.turns.Properties().OrderBy(x => x.Name, StringComparer.Ordinal).Select(x => $"{(int)(double)x.Value[0]}/{(int)(double)x.Value[1]}").ToArray();
    public static bool Is(Drawn d) => Ways(d).Distinct().Count() < 2;

    public static string Say(Drawn d) => string.Join(" ", Ways(d).Zip(new[] { 1, 2, 3, 4 }, (w, i) => w + "@" + (d.ramps.TryGetValue("outer_distance@right" + i, out double v) ? v.ToString("0", CultureInfo.InvariantCulture) : "?")));

    public static int Run(int seeds, int first, string type)
    {
        int all = 0, uneven = 0, began = 0, red = 0; double waits = 0, worst = 0;
        for (int seed = first; seed < first + seeds; seed++)
        {
            var r = new Random(seed); bool wide = Environment.GetEnvironmentVariable("WIDE") != null; var p = new Player(Play.Land(seed % 2 == 0 ? 0 : 5, seed)); p.Pick(type); p.tool.Set("rotation", r.Next(0, 90)); p.tool.Set("angle", 90 - r.Next(0, 8)); if (wide) p.tool.Set("lanes", 3); if (!p.Place(new V(0, 0))) { Console.WriteLine($"{seed} not placed"); continue; } p.See(new V()); p.Run(12);
            bool was = Is(p.tool.Plan); Console.WriteLine($"{seed} {type} begins {(was ? "even  " : "UNEVEN")} {Say(p.tool.Plan)}");
            for (int k = 0; k < 7; k++)
            {
                string did; int n = wide && k < 3 ? 0 : r.Next(0, 10); double t0 = UnityEngine.Time.realtimeSinceStartup;
                if (n < 7)
                {
                    var hs = p.Points().Where(x => x.own != null || x.knob == "sweep_size").Where(x => x.track != null && (x.track.StartsWith("left") || x.track.StartsWith("right"))).ToList(); if (wide && k < 3) hs = hs.Where(x => x.knob == "sweep_size").ToList(); if (hs.Count == 0) break; var h = hs[r.Next(hs.Count)]; double by = r.Next(2) == 0 ? r.Next(40, 160) : -r.Next(40, 160); if (wide && k < 3) by = r.Next(60, 260);
                    did = $"{h.knob} of {h.track} by {by:0}"; if (!p.Pull(h, h.at.Flat * (by / h.at.Flat.Length), 0.7)) did += " (not caught)";
                }
                else if (n == 7) { int v = r.Next(54, 200) * 10; p.tool.Set("size", v); did = "size " + v; }
                else if (n == 8) { int v = r.Next(80, 260); p.tool.Set("fix:outer_radius", v); did = "outer_radius " + v; }
                else { int v = r.Next(75, 100); p.tool.Set("rotation", v); did = "rotation " + v; }
                double t1 = UnityEngine.Time.realtimeSinceStartup; p.Rest(); double wait = UnityEngine.Time.realtimeSinceStartup - t1; waits += wait; worst = Math.Max(worst, wait); all++; if (!p.Good) red++; bool now = Is(p.tool.Plan); if (!now) { uneven++; if (was) began++; }
                Console.WriteLine($"   {(now ? "even  " : was ? "BECAME" : "uneven")} {(p.Good ? "ok " : "RED")} {wait:0.0} s  {did,-38} {Say(p.tool.Plan)}"); if (p.tool.Plan == null) { p.tool.Set("undo", 1); p.Rest(); } was = Is(p.tool.Plan); p.Run(12);
            }
        }
        Console.WriteLine($"TOTAL {all} changes, uneven {uneven}, became uneven {began}, red {red}, waited {waits:0} s, longest {worst:0.0} s"); return 0;
    }
}
