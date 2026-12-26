using System;
using System.Collections.Generic;
using System.Linq;
using Instachange;
using Newtonsoft.Json.Linq;
using RampSolver;
using static ApiTest;

/// <summary>Junctions where three roads or more meet, drawn on one level or given by directions: src/Api/Star.cs.</summary>
internal static class StarTest
{
    /// <summary>A leg of a drawing: a compass direction, a kind of road and a length. Highways with a road for each direction by their lanes, others by name.</summary>
    internal sealed class Leg { public double heading, length = 1000; public string type = "Highway Oneway - 3 lanes"; public double aside; }

    private static readonly double kDeg = Math.PI / 180;

    /// <summary>Legs as a player draws them in the game: every road gets a node where it crosses another one, and one every 100 m.</summary>
    internal static void Draw(FakeCity city, V at, params Leg[] legs)
    {
        var lines = new List<Tuple<string, V, V>>();
        foreach (var l in legs)
        {
            V u = V.Along((90 - l.heading) * kDeg), side = V.Right((90 - l.heading) * kDeg), far = at + u * l.length + side * l.aside, from = at + side * l.aside; var r = side * (city.left ? -12 : 12);
            if (l.type.Contains("Oneway")) { lines.Add(Tuple.Create(l.type, from - u * 40 + r, far + r)); lines.Add(Tuple.Create(l.type, far - r, from - u * 40 - r)); } else lines.Add(Tuple.Create(l.type, from, far));
        }
        // A highway straight through is drawn in one go.
        for (int i = 0; i < lines.Count; i++) for (int k = 0; k < lines.Count; k++)
        {
            if (i == k || lines[i].Item1 != lines[k].Item1 || !lines[i].Item1.Contains("Oneway")) continue; var a = lines[i]; var b = lines[k]; V u = a.Item3 - a.Item2, w = b.Item3 - b.Item2;
            if (u.Dot(w) < 0.99999 * u.Length * w.Length || Math.Abs((b.Item2 - a.Item2).Cross(u)) / u.Length > 1) continue; lines[i] = Tuple.Create(a.Item1, a.Item2.Dot(u) < b.Item2.Dot(u) ? a.Item2 : b.Item2, a.Item3.Dot(u) > b.Item3.Dot(u) ? a.Item3 : b.Item3); lines.RemoveAt(k); if (k < i) i--; k = -1;
        }
        var on = lines.Select(l => new SortedSet<double> { 0, 1 }).ToList();
        for (int i = 0; i < lines.Count; i++) for (int k = 0; k < i; k++)
        {
            V a = lines[i].Item2, u = lines[i].Item3 - a, c = lines[k].Item2, v = lines[k].Item3 - c; double det = u.Cross(v); if (Math.Abs(det) < 1e-6 * u.Length * v.Length) continue; double x = (c - a).Cross(v) / det, y = (c - a).Cross(u) / det; if (x < -1e-6 || x > 1 + 1e-6 || y < -1e-6 || y > 1 + 1e-6) continue; on[i].Add(Math.Max(0, Math.Min(1, x))); on[k].Add(Math.Max(0, Math.Min(1, y)));
        }
        var nodes = new List<KeyValuePair<V, Id>>(); Func<V, Id> node = p => { foreach (var n in nodes) if ((n.Key - p).Length < 6) return n.Value; var id = city.AddNode(new P(p, city.ground(p))); nodes.Add(new KeyValuePair<V, Id>(p, id)); return id; };
        for (int i = 0; i < lines.Count; i++)
        {
            V a = lines[i].Item2, u = lines[i].Item3 - a; var s = on[i].ToList();
            // What reaches over the last crossing goes, as with the game's own snapping.
            if (s.Count > 2 && (a + u * s[0] - at).Length < 200) s.RemoveAt(0); if (s.Count > 2 && (a + u * s[s.Count - 1] - at).Length < 200) s.RemoveAt(s.Count - 1); var all = new List<double>();
            for (int k = 0; k + 1 < s.Count; k++) { int n = Math.Max(1, (int)Math.Round((s[k + 1] - s[k]) * u.Length / 100)); for (int m = 0; m < n; m++) all.Add(s[k] + (s[k + 1] - s[k]) * m / n); } all.Add(s[s.Count - 1]);
            var ids = all.Select(f => node(a + u * f)).ToList(); ids = ids.Where((x, k) => k == 0 || !x.Equals(ids[k - 1])).ToList(); city.Road(lines[i].Item1, ids.ToArray());
        }
    }

    /// <summary>What a plan leaves of the old roads goes on from it: none of them ends where the interchange begins without being joined.</summary>
    private static void Joined(FakeCity city, JObject r, string what, int legs, V at)
    {
        foreach (var p in r["plans"])
        {
            string name = what + ", " + p["type"]; var gone = new HashSet<string>(p["remove"].Select(x => (string)x)); var joins = new HashSet<string>(p["nodes"].Where(n => n["joins"] != null).Select(n => (string)n["joins"])); int cut = 0; V far = new V(5000, 5000);
            foreach (var s in city.Near(at - far, at + far)) if (!gone.Contains(s.id.ToString())) foreach (var n in new[] { s.start, s.end }) if (city.Node(n).ends.Any(e => gone.Contains(e.ToString()))) { cut++; Check(joins.Contains(n.ToString()), $"{name}: the old road {s.id} ends at {city.Node(n).at.Flat} and nothing goes on from it"); }
            Check(cut >= legs, $"{name}: {cut} old roads go on, and there are {legs} legs"); Check(city.Near(at - new V(5, 5), at + new V(5, 5)).All(s => gone.Contains(s.id.ToString()) || s.track), name + ": the old junction stays");
        }
    }

    private static Leg[] Of(string legs, double length = 1000) => legs.Split(' ').Select(w => new Leg { heading = double.Parse(w.Substring(1)), length = length, type = w[0] == 'h' ? "Highway Oneway - 3 lanes" : w[0] == 't' ? "Highway Twoway - 4 lanes" : w[0] == 'm' ? "Medium Road" : w[0] == 's' ? "Small Road" : "Highway Oneway - 2 lanes" }).ToArray();

    public static void Run()
    {
        var kinds = new[] { "h0 h180 m90", "h0 h180 h90", "h0 h180 h60 h120 h270", "h0 h180 m60 m240", "h20 h200 h80 h260 h140 h320", "h0 h180 s60 m120 h270", "h0 h170 h80 h270", "t0 t180 m90 m270", "t0 t180 t90 m235", "h0 h120 h240", "h0 h72 h144 h216 h288", "h0 h60 h120 h180 h240 h300", "h0 h180 l60 l120 m270" };
        foreach (string legs in kinds) foreach (bool left in new[] { false, true }) Test($"star: {legs}" + (left ? ", on the left" : ""), () =>
        {
            var city = new FakeCity { left = left }; var at = new V(300, -200); Draw(city, at, Of(legs)); var r = Ask(city, $"{{'junction':'roads_meet','star':[{at.x + 15},{at.z - 10}],'seconds':12}}"); string what = "star " + legs; int n = legs.Split(' ').Length;
            Whole(city, r, what); Joined(city, r, what, n, at); if (Environment.GetEnvironmentVariable("SAY") != null) Console.WriteLine("  " + string.Join("; ", r["plans"].Select(p => $"{p["type"]} {p["size_m"].ToString(0)}")) + " | " + Said(r));
        });
    }
}
