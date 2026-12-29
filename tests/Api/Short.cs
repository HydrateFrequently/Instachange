using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Which tests run by default (tests/short.sh). The owner, 29 December 2026: "find out what tests have found real errors and then omit the amount of the other tests". What each group found: docs/testing.md.
/// Left out are tests that never found anything and take long, and most of the types in groups that make one test for each type and never found anything. All of them still run without the word "short".
/// A group that finds something real leaves s_Sample again.
/// </summary>
internal static class Short
{
    /// <summary>Never found anything, and set how long the whole run takes. The way to arrows and points stays for its quickest type.</summary>
    private static readonly string[] s_Out = { "tool: nearly the same view gives nearly the same places", "tool: the way to arrows and points, " };
    private static readonly string[] s_In = { "tool: the way to arrows and points, Dogbone" };

    /// <summary>One test for each type, and none of them ever found anything: only s_Types.</summary>
    private static readonly string[] s_Sample =
    {
        "tool: Shift bends one road end alone, ", "tool: arrows, ", "tool: ramp arrows, ", "tool: arrows stand still, ", "tool: beside the open end of another road, ", "tool: road ends pulled sideways, ", "tool: other sizes give way, ", "tool: dragging, ",
        "tool: the next interchange is near, ", "tool: a drag begins with what is on the map, ", "tool: road lanes, ", "tool: a road that crosses already, ", "tool: flip on roads that are there, ", "tool: road ends, ", "legs into normal roads, ",
        "rules: options, ", "easing: ", "signs: ", "paint: "
    };
    private static readonly string[] s_Types = { "Turbine", "Cloverleaf", "Stack", "Trumpet", "Narrow Y", "Diamond", "Single point (SPUI)", "Diverging diamond", "Roundabout, two levels" };

    /// <summary>They measure time, so beside many others they fail on a good build. They run by name, after the rest.</summary>
    public static readonly string[] kQuiet = { "paint: a whole city", "stop and the time limit" };

    public static bool Runs(string name)
    {
        if (kQuiet.Contains(name) || s_Out.Any(o => name.StartsWith(o, StringComparison.Ordinal)) && !s_In.Any(i => name.StartsWith(i, StringComparison.Ordinal))) return false;
        string group = s_Sample.FirstOrDefault(g => name.StartsWith(g, StringComparison.Ordinal)); if (group == null) return true; string rest = name.Substring(group.Length);
        // The longest name that it begins with: "Cloverleaf with C-D roads" is no Cloverleaf. A test that names no type is none of those.
        string type = RampSolver.Solver.Recipes.Select(r => r.name).Where(n => rest == n || rest.StartsWith(n + ",", StringComparison.Ordinal)).OrderByDescending(n => n.Length).FirstOrDefault(); return type == null || s_Types.Contains(type);
    }
}
