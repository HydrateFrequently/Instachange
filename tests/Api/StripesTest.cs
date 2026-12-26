using System;
using System.Collections.Generic;
using System.Linq;
using Instachange;
using RampSolver;
using static ApiTest;

/// <summary>Tests the painted wedges (src/Tool/Stripes.cs): on simple curves, and where the ramps of every type leave and join.</summary>
internal static class StripesTest
{
    /// <summary>Half a lane, and what a road has beside its lanes, in metres. About as in the game.</summary>
    private const double kHalf = 2, kShoulder = 2;

    private static Curved Line(double x, double z, double heading, double length) { V a = new V(x, z), w = V.Along(heading) * length; Func<double, P> p = t => new P(a + w * t, 5); return new Curved(p(0), p(1 / 3.0), p(2 / 3.0), p(1)); }
    private static double Area(List<P> o) { double r = 0; for (int i = 0; i < o.Count; i++) r += o[i].Flat.Cross(o[(i + 1) % o.Count].Flat) / 2; return Math.Abs(r); }

    private static bool Crosses(List<P> o)
    {
        int n = o.Count; Func<V, V, V, double> side = (a, b, c) => (b - a).Cross(c - a);
        for (int i = 0; i < n; i++) for (int j = i + 2; j < n; j++) { if (i == 0 && j == n - 1) continue; V a = o[i].Flat, b = o[(i + 1) % n].Flat, c = o[j].Flat, d = o[(j + 1) % n].Flat; if (side(a, b, c) * side(a, b, d) < 0 && side(c, d, a) * side(c, d, b) < 0) return true; }
        return false;
    }

    /// <summary>The two roads of a plan as seen from where they part: how far each runs until their borders are apart, which is where the game ends a junction.</summary>
    private static List<P> Wedge(Curved a, double halfA, Curved b, double halfB)
    {
        double l = Math.Min(a.Length, b.Length), s = 1; while (s < l && (a.At(s / a.Length).Flat - b.At(s / b.Length).Flat).Length < halfA + halfB + 2 * kShoulder) s += 0.5; if (s >= l) return null;
        Func<Curved, double, List<P>> cut = (c, by) => { double t = s / c.Length; var line = Stripes.Beside(c, by); int n = Math.Max(2, (int)Math.Ceiling(line.Count * t)); return line.Take(n).ToList(); };
        return Stripes.Between(cut(a, halfA), cut(b, -halfB));
    }

    private static int Sound(FakeCity city, Drawn d, string what)
    {
        int found = 0; var r = Rules.Of(d, city.Type, city.left); Func<Rules.Arm, Curved> outward = a => { var c = d.roads[a.road].curve; return a.starts ? new Curved(c[0], c[1], c[2], c[3]) : new Curved(c[3], c[2], c[1], c[0]); };
        foreach (var m in r.meetings) foreach (bool leave in new[] { true, false })
        {
            var arms = m.arms.Where(a => a.road >= 0 && !a.Two && a.starts == leave && city.Type(d.roads[a.road].prefab).highway).ToList(); if (arms.Count != 2 || m.arms.Count < 3) continue; if (arms[0].lean.Dot(arms[1].lean) < Stripes.kBeside) continue;
            if (arms[0].lean.Cross(arms[1].lean) > 0) arms.Reverse(); Curved a = outward(arms[0]), b = outward(arms[1]); string at = $"{what}, node {m.node}, {arms[0].track} and {arms[1].track}"; // now the first is on the left
            var o = Wedge(a, arms[0].lanes * kHalf, b, arms[1].lanes * kHalf); if (o == null) continue; found++;
            Check(!Crosses(o), at + ": the outline crosses itself"); double area = Area(o); Check(area > 3 && area < 400, $"{at}: {area:0} m2");
            // Never on a lane of either road.
            foreach (var p in o) { Check(a.Distance(p.Flat, out _) > arms[0].lanes * kHalf + 0.15 && b.Distance(p.Flat, out _) > arms[1].lanes * kHalf + 0.15, at + ": paint on a lane"); Check(Math.Abs(p.y - a.At(0).y) < 6, at + ": at another height"); }
        }
        return found;
    }

    public static void Run()
    {
        Test("stripes: a wedge", () =>
        {
            Curved road = Line(0, 0, Math.PI / 2, 60), ramp = Line(4, 0, Math.PI / 2 - 15 * Math.PI / 180, 60); var o = Stripes.Between(Stripes.Beside(road, 2), Stripes.Beside(ramp, -2)); Check(o != null, "none"); if (o == null) return; // both start side by side, the ramp to the right
            Check(o.All(p => p.x > 2.2 && Math.Abs(p.y - 5) < 1e-6) && !Crosses(o), "outline"); Check(Math.Abs(Stripes.Way(o).Cross(new V(0, 1))) < 0.2 && Stripes.Way(o).z > 0, "direction"); int n = o.Count; Check(Math.Abs((o[0].Flat - o[n - 1].Flat).Length - (Stripes.kLeast - 2 * Stripes.kLine)) < 0.15, "the point"); Check((o[n / 2 - 1].Flat - o[n / 2].Flat).Length <= Stripes.kMost, "too wide");
            Check(Stripes.Between(Stripes.Beside(ramp, 2), Stripes.Beside(road, -2)) == null, "the wrong way round"); Check(Stripes.Between(Stripes.Beside(road, 2), Stripes.Beside(Line(4, 0, Math.PI / 2, 60), -2)) == null, "side by side"); Check(Stripes.Between(Stripes.Beside(road, 2), Stripes.Beside(Line(4, 0, Math.PI / 2 - 0.26, 5), -2)) == null, "too short");
        });

        Test("stripes: the pattern that crosses the road", () =>
        {
            for (int i = 0; i < 360; i += 5) { var way = V.Along(i * Math.PI / 180); double w = Math.Sqrt(0.5); var line = Stripes.Mirrored(way) ? new V(w, -w) : new V(w, w); Check(Math.Abs(way.Cross(line)) > w - 1e-6, i + " degrees"); }
        });

        foreach (var t in Solver.Recipes.Where(r => !r.drawn)) Test("stripes: " + t.name, () =>
        {
            foreach (bool left in new[] { false, true }) foreach (double angle in new[] { 90.0, 60 })
            {
                var city = new FakeCity { left = left }; var d = RulesTest.Plan(city, t, angle); if (d == null) continue; string what = $"{t.name}{(left ? ", on the left" : "")}, {angle} degrees"; int n = Sound(city, d, what); Check(n > 0, what + ": no wedge anywhere"); Console.WriteLine($"       {what}: {n}");
            }
        });
    }
}
