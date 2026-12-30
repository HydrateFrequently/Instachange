using System; using System.Collections.Generic; using System.Globalization; using System.Linq; using Instachange; using RampSolver;
// Tries to break "pulling a road end sideways bends its whole side, and the ramps follow". Changes no code of the mod.
internal static class Sideways
{
    static string N(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
    static List<Drawn.Handle> Pts(Player p) { p.See(p.tool.Target.at); p.Run(12); return p.Points().ToList(); }
    static V At(Drawn.Road r, double t) { double u = 1 - t; var k = r.curve; return k[0].Flat * (u * u * u) + k[1].Flat * (3 * u * u * t) + k[2].Flat * (3 * u * t * t) + k[3].Flat * (t * t * t); }
    static bool Ramp(string t) => t != null && (t.StartsWith("right", StringComparison.Ordinal) || t.StartsWith("left", StringComparison.Ordinal));
    // The tightest bend of each kind of road, in metres, from three places 12.5 % of a piece apart.
    public static Dictionary<string, double> Tight(Drawn d)
    {
        var r = new Dictionary<string, double>(); if (d == null) return r;
        foreach (var road in d.roads) { if (road.track == null) continue; string kind = road.track.StartsWith("right", StringComparison.Ordinal) ? "right" : road.track.StartsWith("left", StringComparison.Ordinal) ? "left" : "main"; if ((road.curve[3].Flat - road.curve[0].Flat).Length < 12) continue;
            for (int i = 0; i + 2 <= 8; i++) { V a = At(road, i / 8.0), b = At(road, (i + 1) / 8.0), c = At(road, (i + 2) / 8.0); double ab = (b - a).Length, bc = (c - b).Length, ca = (a - c).Length, area = Math.Abs((b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x)) / 2; double rad = area < 1e-6 ? 1e9 : ab * bc * ca / (4 * area); if (!r.TryGetValue(kind, out double was) || rad < was) { r[kind] = rad; s_Where[kind] = road.track; } } }
        return r;
    }
    // The second measure: the tightest bend of each highway and street, as the circle through three points 10 m apart along its line (20 m of road), on pieces of 20 m and more.
    // A mark KINK is made when that is below the least radius (highway 150 m as for bend_radius, street 60 m) and also below what the new interchange had.
    public static Dictionary<string, KeyValuePair<double, string>> Line(Drawn d)
    {
        var res = new Dictionary<string, KeyValuePair<double, string>>(); if (d == null) return res;
        foreach (var r in d.roads) { if (r.track == null) continue; string kind = (r.track[0] == 'A' || r.track[0] == 'B') && r.track.Length <= 2 ? "highway" : r.track.StartsWith("road", StringComparison.Ordinal) ? "street" : null; if (kind == null) continue;
            var q = Enumerable.Range(0, 101).Select(i => At(r, i / 100.0)).ToList(); var l = new double[101]; for (int i = 1; i <= 100; i++) l[i] = l[i - 1] + (q[i] - q[i - 1]).Length; if (l[100] < 20) continue;
            for (int i = 0; i <= 100; i++) { int j = i; while (j <= 100 && l[j] - l[i] < 10) j++; if (j > 100) break; int k = j; while (k <= 100 && l[k] - l[j] < 10) k++; if (k > 100) break; V a = q[i], b = q[j], c = q[k]; double area = Math.Abs((b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x)) / 2, rad = area < 1e-6 ? 1e9 : (b - a).Length * (c - b).Length * (a - c).Length / (4 * area); if (!res.TryGetValue(kind, out var was) || rad < was.Key) res[kind] = new KeyValuePair<double, string>(rad, $"{r.track} at {N(b.x)},{N(b.z)}"); } }
        return res;
    }
    public static readonly Dictionary<string, double> s_Least = new Dictionary<string, double>();
    public static void Begin(Drawn d) { s_Least.Clear(); foreach (var x in Line(d)) s_Least[x.Key] = Math.Min(x.Value.Key * 0.97, x.Key == "highway" ? 150 : 60); }
    public static string Kink(Drawn d) { string f = ""; foreach (var x in Line(d)) if (s_Least.TryGetValue(x.Key, out double least) && x.Value.Key < least) f += $" KINK {x.Key} bends at {N(x.Value.Key)} m, {x.Value.Value} (least {N(least)})"; return f; }
    static readonly Dictionary<string, string> s_Where = new Dictionary<string, string>();
    // How often a right turn crosses a highway in the flat. Bridges count too, so only a change counts. In 32 steps for each piece, and up to its ends where a bridge lies between: in 8 a crossing near the end of a piece was seen or not by chance (Narrow Y, seed 1). At one height the ends are left out, because there a ramp meets its highway.
    static double High(Drawn.Road r, int i) => r.curve[0].y + (r.curve[3].y - r.curve[0].y) * i / 32;
    public static int Crossings(Drawn d)
    {
        if (d == null) return 0; Func<Drawn.Road, KeyValuePair<Drawn.Road, List<V>>> line = r => new KeyValuePair<Drawn.Road, List<V>>(r, Enumerable.Range(0, 33).Select(i => At(r, i / 32.0)).ToList()); var rights = d.roads.Where(r => r.track != null && r.track.StartsWith("right", StringComparison.Ordinal)).Select(line).ToList(); var mains = d.roads.Where(r => r.track != null && !Ramp(r.track)).Select(line).ToList(); int n = 0;
        Func<V, V, V, double> side = (a, b, c) => (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x);
        foreach (var x in rights) foreach (var m in mains) for (int i = 0; i < 32; i++) for (int j = 1; j <= 32; j++) if ((i > 0 && j > 1 && i < 31 && j < 32 || High(x.Key, i) - High(m.Key, j) is > 3 or < -3) && side(x.Value[i], x.Value[i + 1], m.Value[j]) * side(x.Value[i], x.Value[i + 1], m.Value[j - 1]) < 0 && side(m.Value[j - 1], m.Value[j], x.Value[i]) * side(m.Value[j - 1], m.Value[j], x.Value[i + 1]) < 0) n++;
        return n;
    }
    static string Kind(Drawn.Handle h) => (Flicks.s_Type == "Cloverstack" || Flicks.s_Type == "Three flyovers and a loop") && h.own != null && char.IsDigit(h.own[h.own.Length - 1]) ? h.knob + (h.own[h.own.Length - 1] % 2 == 0 ? " even" : " odd") : h.knob;
    static Dictionary<string, double> Spread(List<Drawn.Handle> hs) => hs.Where(h => h.own != null && h.knob != Settings.kStub && h.knob != Drawn.kBend && h.knob != Lookout.kSet /* the ring finds each distance by itself; one set by hand: Checks, "a pull of a ramp" */ && h.knob != "pull_aside").GroupBy(Kind).Where(g => g.Count() > 1).ToDictionary(g => g.Key, g => g.Max(h => h.value) - g.Min(h => h.value));
    static List<V> Cloud(Drawn d) => d == null ? new List<V>() : d.roads.SelectMany(r => new[] { At(r, 0), At(r, 0.5), At(r, 1) }).ToList();
    static bool Has(string name) => Environment.GetEnvironmentVariable(name) != null;
    public static int Run(string[] a)
    {
        if (a[1] == "types") { foreach (var r in Solver.Recipes.Where(r => !r.drawn && Catalog.Of(r.name) != null)) Console.WriteLine(r.name); return 0; } string type = a[1]; Flicks.s_Type = type; int seed = int.Parse(a[2]), n = int.Parse(a[3]); double rough = a.Length > 4 ? double.Parse(a[4], CultureInfo.InvariantCulture) : 0; double road = a.Length > 5 ? double.Parse(a[5], CultureInfo.InvariantCulture) : 0;
        var rnd = new Random(seed); var city = Play.Land(rough, seed); if (Has("LEFT")) city.left = true; V? cityEnd = null; if (road != 0) { cityEnd = new V(road, 0); city.Highway(new V(road, 0), new V(road + 1500, road > 0 ? 250 : -250)); }
        if (Has("ON")) city.Highway(new V(-1500, 0), new V(1500, 0)); var p = new Player(city); p.tool.Set("reset", 1); p.Pick(type); if (Has("LEGS")) p.tool.Set("legs", int.Parse(Environment.GetEnvironmentVariable("LEGS"))); if (!p.Place(new V(0, 0))) { Console.WriteLine($"== {type}: not placed"); return 0; }
        if (Has("LANES")) { p.tool.Set("lanes", int.Parse(Environment.GetEnvironmentVariable("LANES"))); p.Rest(); }
        if (Has("LOCK")) { foreach (var x in p.tool.Plan.used.Where(x => Sheet.Find(p.Choice.Shape, x.Key) != null).OrderBy(x => x.Key, StringComparer.Ordinal).Take(int.Parse(Environment.GetEnvironmentVariable("LOCK")))) p.tool.Set("fix:" + x.Key, x.Value); p.Rest(); }
        Begin(p.tool.Plan); V c = p.tool.Target.at; bool mix = Has("MIX"), quick = Has("QUICK"); int bad = 0, done = 0; string lastSide = null; V? midAt = null; bool curve = !Has("LEGS") || Environment.GetEnvironmentVariable("LEGS") != "0"; var shapes = new Stack<List<V>>(); Console.WriteLine($"== {type} seed {seed} rough {rough} road {road}{(Has("LEFT") ? " LEFT" : "")}{(Has("LANES") ? " lanes " + Environment.GetEnvironmentVariable("LANES") : "")}{(Has("LOCK") ? " locked " + Environment.GetEnvironmentVariable("LOCK") : "")}{(mix ? " mixed" : "")}{(quick ? " quick" : "")}: {(p.Good ? "good" : "RED")}, tightest {string.Join(" ", Tight(p.tool.Plan).Select(x => x.Key + " " + N(x.Value)))}, ends that can bend {Pts(p).Count(h => h.Curves)}");
        for (int i = 0; i < n; i++)
        {
            var d0 = p.tool.Plan; bool good0 = p.Good && d0 != null && !d0.Broken; var hs = Pts(p); var t0 = Tight(d0); int x0 = Crossings(d0); var s0 = Spread(hs); string what = null, why = null; Dictionary<string, V> others = null; V? want = null; string own = null; bool shift = false, undo = false; int k = mix ? rnd.Next(14) : 0; bool sides = Has("SIDES"); if (sides) { int r = rnd.Next(10); k = r < 4 ? 0 : r < 7 ? 7 : r == 7 ? 14 : r == 8 ? 8 : 6; } int had = p.Get<Steps>("m_Steps").Count;
            var ends = hs.Where(h => h.knob == Settings.kStub && h.bend != null).ToList(); var mids = hs.Where(h => h.knob == Drawn.kBend).ToList();
            if (k < 6 || k == 6 && ends.Count > 0)
            {
                if (ends.Count == 0) { Console.WriteLine("  no end that can bend"); break; } var h = ends[rnd.Next(ends.Count)]; if (sides && lastSide != null && rnd.Next(3) > 0 && ends.Any(e => e.bend == lastSide)) h = ends.First(e => e.bend == lastSide); lastSide = h.bend; V side = new V(h.way.z, -h.way.x); double far = (rnd.Next(2) == 0 ? 1 : -1) * (30 + rnd.NextDouble() * (Has("FAR") ? 600 : 320)), along = rnd.NextDouble() * 160 - 80; V by = side * far + h.way * along; shift = k == 6;
                if (cityEnd != null && rnd.Next(4) == 0) { by = cityEnd.Value - h.at.Flat; what = $"{(shift ? "Shift + pull" : "pull")} end {h.own} to the city highway's end"; } else what = $"{(shift ? "Shift + pull" : "pull")} end {h.own} sideways {N(far)} along {N(along)}";
                want = h.at.Flat + by; own = h.own; others = hs.Where(o => o.knob == Settings.kStub && o.own != h.own).ToDictionary(o => o.own, o => o.at.Flat); if (!p.Pull(h, by, quick ? 0.04 : 0.3 + rnd.NextDouble() * 0.6, shift, false)) { Console.WriteLine($"  -- {what}: not caught"); continue; } p.Run(quick ? 0.15 : 1.2); why = Flicks.Why(p); p.Hold(false); p.Frame(); p.Keys(false, false);
            }
            else if (k == 7 && mids.Count > 0) { var h = mids[rnd.Next(mids.Count)]; if (sides && lastSide != null && rnd.Next(3) > 0 && mids.Any(e => e.bend == lastSide)) h = mids.First(e => e.bend == lastSide); lastSide = h.bend; midAt = h.at.Flat; V dir = h.pull ?? new V(h.way.z, -h.way.x); double far = (rnd.Next(2) == 0 ? 1 : -1) * (20 + rnd.NextDouble() * 150); what = $"pull middle point {h.own ?? h.bend} by {N(far)}"; if (!p.Pull(h, dir * far, 0.4, false)) continue; }
            else if (k == 14) { string sl = rnd.Next(2) == 0 ? "bend" : "secondBend"; double v = Math.Round(rnd.NextDouble() * 4 - 2, 1); what = $"slider {sl} to {N(v)}"; p.tool.Set(sl, v); }
            else if (k == 8) { what = "undo"; undo = true; p.tool.Set("undo", 1); }
            else if (k == 9) { what = "flip"; p.tool.Set("flip", 1); }
            else if (k == 10) { double ang = 50 + rnd.Next(9) * 10; what = "crossing angle " + N(ang); p.tool.Set("angle", ang); }
            else if (k == 11) { int l = rnd.Next(2); what = l == 0 ? "mode Straight" : "mode Curve"; p.tool.Set("legs", l); curve = l == 1; p.Run(4); }
            else if (k == 12) { var o = hs.Where(h => h.knob != Settings.kStub && h.knob != Drawn.kBend).ToList(); if (o.Count == 0) continue; var h = o[rnd.Next(o.Count)]; V dir = h.pull ?? (h.at.Flat - c) * (1 / Math.Max(1, (h.at.Flat - c).Length)); double far = rnd.NextDouble() * 120 - 60; what = $"plain pull {h.own ?? h.knob} by {N(far)}"; if (!p.Pull(h, dir * far, 0.4, false)) continue; }
            else { int l = 2 + rnd.Next(4); what = "lanes " + l; p.tool.Set("lanes", l); }
            bool rested = p.Rest(); done++; if (!undo && p.Get<Steps>("m_Steps").Count > had) shapes.Push(Cloud(d0)); var d1 = p.tool.Plan; if (Environment.GetEnvironmentVariable("DUMP") is string dump && d1 != null && dump.Split(',').Contains((done - 1).ToString())) System.IO.File.WriteAllText($"dump-{done - 1}.json", "[" + string.Join(",", d1.roads.Select(r => "{\"track\":\"" + r.track + "\",\"prefab\":\"" + r.prefab + "\",\"c\":[" + string.Join(",", r.curve.Select(q => "[" + N(q.Flat.x) + "," + N(q.Flat.z) + "," + N(q.y) + "]")) + "]}")) + "]"); bool good = p.Good && d1 != null && !d1.Broken; var now = Pts(p); var t1 = Tight(d1); var where = new Dictionary<string, string>(s_Where); int x1 = Crossings(d1); var s1 = Spread(now); string flags = "", info = "";
            if (!good) flags += d1 == null ? " NOTHING" : " RED"; if (!rested) flags += " NO-REST";
            if (own != null && good) { var e = now.Where(h => h.own == own).ToList(); if (e.Count == 0) flags += " END-GONE"; else { double miss = (e[0].at.Flat - want.Value).Length; info += $" end {N(miss)} m from the mouse{(e[0].joins != null ? ", joined" : "")}"; if (miss > 40 && why == null && curve) flags += " MISS"; else if (miss > 40) info += why != null ? $" (stopped, shown: {why})" : " (Straight)"; if (!shift && curve && others != null) { double far = now.Where(h => h.knob == Settings.kStub && others.ContainsKey(h.own)).Select(h => (h.at.Flat - others[h.own]).Length).DefaultIfEmpty(0).Max(); if (far > 16.5) /* 16 m is what Choice.kCarried allows: a small one grows for a wide bend */ flags += $" OTHER-END moved {N(far)} m"; } } }
            if (good) flags += Kink(d1); if (good && good0) { double ramp = d1.used.TryGetValue("least_ramp_radius", out double lr) ? lr : 0, loop = d1.used.TryGetValue("least_loop_radius", out double ll) ? ll : 0; foreach (var x in t1) { double lim = x.Key == "right" ? ramp : x.Key == "left" ? Math.Min(ramp > 0 ? ramp : 1e9, loop > 0 ? loop : 1e9) : 0; double was = t0.TryGetValue(x.Key, out double w) ? w : 1e9; if (x.Key == "main") { } else if (lim > 0 && lim < 1e8 && x.Value < lim * 0.85 && x.Value < was - 2) flags += $" TIGHT {where[x.Key]} {N(x.Value)} < least {N(lim)} (was {N(was)})"; }
                if (x1 > x0 && !undo && k < 8) flags += $" CROSSES highways {x0}->{x1}";
                if (!shift && !undo) foreach (var s in s1) if (s0.TryGetValue(s.Key, out double b) && s.Value > b + 1.5) flags += $" UNEQUAL {s.Key} {N(b)}->{N(s.Value)}"; }
            if (undo && good && shapes.Count > 0) { var was = shapes.Pop(); var cl = Cloud(d1); double off = was.Count == 0 || cl.Count == 0 ? 0 : Math.Max(was.Max(q => cl.Min(o => (o - q).Length)), cl.Max(q => was.Min(o => (o - q).Length))); if (off > 3) flags += $" UNDO-DIFFERS by {N(off)} m"; }
            if (flags != "") bad++; Console.WriteLine($"  {(flags == "" ? "ok " : "BAD")} {i} {what}: {(good ? "good" : "red")}{info}{flags}{(flags != "" && p.tool.Refused != null ? " | refused: " + (p.tool.Refused.said ?? p.tool.Refused.title) : "")}");
            foreach (string t in p.Trouble()) Console.WriteLine("     LOG " + (t.Length > 300 ? t.Substring(0, 300) : t));
            if (!good && rnd.Next(3) > 0) { int was = p.Get<Steps>("m_Steps").Count; p.tool.Set("undo", 1); p.Rest(); if (p.Get<Steps>("m_Steps").Count < was && shapes.Count > 0) shapes.Pop(); }
        }
        Console.WriteLine($"   changes {done}, bad {bad}"); return bad;
    }
}
