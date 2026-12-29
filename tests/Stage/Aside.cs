using System; using System.Linq; using System.Globalization; using Instachange; using RampSolver;

/// <summary>"aside [rough] [seed] [part such as 0/4] [type]": how far beside the mouse a road end stays that is pulled sideways by 15, 30 and 55 % of its length, plain and with Shift, and how large the interchange gets for it.</summary>
internal static class Aside
{
    public static int Run(string[] a)
    {
        double rough = a.Length > 1 ? double.Parse(a[1], CultureInfo.InvariantCulture) : 0; int seed = a.Length > 2 ? int.Parse(a[2]) : 1; var part = (a.Length > 3 ? a[3] : "0/1").Split('/').Select(int.Parse).ToArray(); string only = a.Length > 4 ? a[4] : null; int k = 0, all = 0, missed = 0, red = 0; double beside = 0;
        foreach (var r in Solver.Recipes.Where(r => !r.drawn && Catalog.Of(r.name) != null && (only == null || r.name == only))) foreach (bool shift in new[] { false, true }) if (k++ % part[1] == part[0]) foreach (int side in new[] { 1, -1 })
        {
            string line = $"{r.name,-40} {(shift ? "Shift" : "plain")} {side,2}:"; foreach (double by in new[] { 0.15, 0.3, 0.55 })
            {
                var p = new Player(Play.Land(rough, seed)); p.Pick(r.name); if (!p.Place(new V()) || !p.Good) { line += " -"; continue; } p.See(new V()); p.Rest(); var h = p.Points().FirstOrDefault(x => x.knob == Settings.kStub && x.leg == "A_ahead"); if (h.own == null) { line += " no point"; continue; }
                double was = p.tool.Plan.across; var sizes = p.tool.Plan.used; V to = h.at.Flat + new V(h.way.z, -h.way.x) * (h.at.Flat.Length * by * side); p.said.Clear(); if (!p.Pull(h, to - h.at.Flat, 1, shift)) { line += " not taken"; continue; } double t0 = UnityEngine.Time.realtimeSinceStartup; p.Rest(); double took = UnityEngine.Time.realtimeSinceStartup - t0; all++;
                double off = (p.tool.Plan.ends.First(x => x.own == h.own).at.Flat - to).Length; beside += off; if (off > 15) missed++; if (!p.Good) red++; line += $"  {(p.Good ? "" : "RED ")}{off:0} m, {was:0} to {p.tool.Plan.across:0}{(took > 2 ? $" ({took:0.0} s)" : "")}"; if (Environment.GetEnvironmentVariable("SAY") != null) line += " [" + string.Join(", ", p.tool.Plan.used.Where(u => sizes.TryGetValue(u.Key, out double v) && Math.Abs(v - u.Value) > 0.05).Select(u => $"{u.Key} {sizes[u.Key]:0.#} to {u.Value:0.#}")) + "] " + string.Join("; ", p.said.Distinct().Take(6));
            }
            Console.WriteLine(line);
        }
        Console.WriteLine($"TOTAL {all} pulls, {missed} more than 15 m beside the mouse, {red} red, {beside:0} m in all"); return 0;
    }
}
