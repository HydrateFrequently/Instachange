using System; using System.Collections.Generic; using System.Globalization; using System.Linq; using Instachange; using RampSolver;
// The owner, 28 December 2026: "it's often big mousemovements to the extremes that seem to break things the most". Flicks of 500 to 1,500 m in a fraction of a second on every kind of point,
// back across, circles, letting go far out and grabbing again before it has settled. Then: green, near the mouse or stopped with a reason, still alike, and Undo brings the earlier shape back.
internal static class Flicks
{
    static string N(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
    static List<Drawn.Handle> Pts(Player p) { p.See(p.tool.Target.at); p.Run(12); return p.Points().ToList(); }
    static V At(Drawn.Road r, double t) { double u = 1 - t; var k = r.curve; return k[0].Flat * (u * u * u) + k[1].Flat * (3 * u * u * t) + k[2].Flat * (3 * u * t * t) + k[3].Flat * (t * t * t); }
    static List<V> Cloud(Drawn d) => d == null ? new List<V>() : d.roads.SelectMany(r => new[] { At(r, 0), At(r, 0.5), At(r, 1) }).ToList();
    static double Apart(List<V> a, List<V> b) => a.Count == 0 || b.Count == 0 ? (a.Count == b.Count ? 0 : 9999) : Math.Max(a.Max(q => b.Min(o => (o - q).Length)), b.Max(q => a.Min(o => (o - q).Length)));
    // Right turns of Cloverstack and Three flyovers are of two kinds: 1 with 3, and 2 with 4.
    internal static string s_Type;
    static string Kind(Drawn.Handle h) => (s_Type == "Cloverstack" || s_Type == "Three flyovers and a loop") && h.own != null && char.IsDigit(h.own[h.own.Length - 1]) ? h.knob + (h.own[h.own.Length - 1] % 2 == 0 ? " even" : " odd") : h.knob;
    static Dictionary<string, double> Spread(List<Drawn.Handle> hs) => hs.Where(h => h.own != null && h.knob != Settings.kStub && h.knob != Drawn.kBend && h.knob != Lookout.kSet /* the ring finds each distance by itself; one set by hand: Checks, "a pull of a ramp" */ && h.knob != "pull_aside").GroupBy(Kind).Where(g => g.Count() > 1).ToDictionary(g => g.Key, g => g.Max(h => h.value) - g.Min(h => h.value));
    const System.Reflection.BindingFlags kAny = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
    // Why a pull stopped, as the tool would show it: any of its texts for that.
    internal static string Why(Player p) { foreach (string n in new[] { "Unbent", "Short" }) { var pr = typeof(InterchangeTool).GetProperty(n, kAny); object v = pr?.GetValue(p.tool); if (v is string t && t != null) return t; if (v is bool b && b) return n; } return null; }
    static bool Has(string name) => Environment.GetEnvironmentVariable(name) != null;
    // Grabs a point and moves the mouse through places, each leg in so many seconds. Stays held.
    static bool Grab(Player p, Drawn.Handle h, bool shift, out V from) { from = h.at.Flat; p.Point(p.Stands(h)); p.Run(8); p.Point(p.Stands(h)); p.Run(2); p.Keys(shift, false); p.Run(1); p.Hold(true); p.Frame(); if (p.Get<Drawn.Handle?>("m_Dragged") == null) { p.Hold(false); p.Keys(false, false); p.Frame(); return false; } V ray = p.tool.ray ?? h.at.Flat; from = p.Get<V>("m_Pulled"); if (Environment.GetEnvironmentVariable("SHOWFROM") != null) Console.WriteLine($"     grab: point at {h.at.Flat.x:0.0},{h.at.Flat.z:0.0}, mouse ray {ray.x:0.0},{ray.z:0.0}, tool began the pull at {from.x:0.0},{from.z:0.0}"); return true; }
    static void Go(Player p, V a, V b, double seconds) { double t0 = UnityEngine.Time.realtimeSinceStartup; while (true) { double f = seconds <= 0 ? 1 : Math.Min(1, (UnityEngine.Time.realtimeSinceStartup - t0) / seconds); p.Over(a + (b - a) * f); p.Frame(); if (f >= 1) break; } }
    static void Drop(Player p) { p.Hold(false); p.Frame(); p.Keys(false, false); }
    public static int Run(string[] a)
    {
        string type = a[1]; s_Type = type; int seed = int.Parse(a[2]), n = int.Parse(a[3]); double rough = a.Length > 4 ? double.Parse(a[4], CultureInfo.InvariantCulture) : 0;
        var rnd = new Random(seed); var city = Play.Land(rough, seed); if (Has("LEFT")) city.left = true; var p = new Player(city); p.tool.Set("reset", 1); p.Pick(type); if (!p.Place(new V(0, 0))) { Console.WriteLine($"== {type}: not placed"); return 0; }
        if (Has("LANES")) { p.tool.Set("lanes", int.Parse(Environment.GetEnvironmentVariable("LANES"))); p.Rest(); }
        Sideways.Begin(p.tool.Plan); p.away = 4200; V c = p.tool.Target.at; int bad = 0, done = 0; Console.WriteLine($"== {type} seed {seed} rough {rough}{(Has("LEFT") ? " LEFT" : "")}{(Has("LANES") ? " lanes " + Environment.GetEnvironmentVariable("LANES") : "")} extremes: {(p.Good ? "good" : "RED")}");
        for (int i = 0; i < n; i++)
        {
            int had = p.Get<Steps>("m_Steps").Count; var d0 = p.tool.Plan; bool good0 = p.Good && d0 != null && !d0.Broken; var hs = Pts(p); if (hs.Count == 0) { Console.WriteLine("  no points"); break; } var s0 = Spread(hs); var before = Cloud(d0);
            // every kind of point in turn, so that ends and middle points come as often as the many ramp points
            var kinds = hs.GroupBy(h => h.knob).OrderBy(g => g.Key, StringComparer.Ordinal).ToList(); var kind = kinds[rnd.Next(kinds.Count)].ToList(); var h = kind[rnd.Next(kind.Count)]; bool shift = rnd.Next(4) == 0; int pattern = rnd.Next(5);
            V dir = h.knob == Settings.kStub || h.knob == Drawn.kBend ? V.Along(rnd.NextDouble() * 6.283) : (h.pull ?? (h.at.Flat - c) * (1 / Math.Max(1, (h.at.Flat - c).Length))) * (rnd.Next(2) == 0 ? 1 : -1); double far = 500 + rnd.NextDouble() * 1000, secs = 0.05 + rnd.NextDouble() * 0.25; int steps = 1;
            string name = new[] { "flick", "flick and back across", "circle", "flick, let go, grab again at once and flick back", "flick out and back to the start" }[pattern]; string what = $"{(shift ? "Shift + " : "")}{name} on {h.knob} {h.own ?? h.bend ?? ""} {N(far)} m in {secs:0.00} s";
            if (!Grab(p, h, shift, out V from)) { Console.WriteLine($"  -- {i} {what}: not caught"); continue; } V end = from + dir * far; V? want = null;
            if (pattern == 0) { Go(p, from, end, secs); want = end; }
            else if (pattern == 1) { Go(p, from, end, secs); V other = from - dir * far; Go(p, end, other, secs); want = other; }
            else if (pattern == 2) { V last = from; for (int k = 0; k <= 8; k++) { V to = from + V.Along(k * Math.PI / 4) * far * 0.6; Go(p, last, to, secs / 3); last = to; } want = last; }
            else if (pattern == 3) { Go(p, from, end, secs); Drop(p); p.Run(3); var again = p.Points().Where(x => x.knob == h.knob && x.own == h.own).OrderBy(x => (x.at.Flat - h.at.Flat).Length).Cast<Drawn.Handle?>().FirstOrDefault(); if (again != null && Grab(p, again.Value, shift, out V f2)) { V back = f2 - dir * far; Go(p, f2, back, secs); want = back; steps = 2; } else { what += " (second grab not caught)"; p.Hold(false); want = null; } }
            else { Go(p, from, end, secs); Go(p, end, from, secs); want = from; }
            string why = null, stopped = ""; if (p.Get<Drawn.Handle?>("m_Dragged") != null) { p.Run(1.0); why = Why(p); if (false) why = (string)typeof(InterchangeTool).GetProperty("Unbent", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.GetValue(p.tool); if (p.tool.Stopped) stopped = "stopped"; Drop(p); }
            bool rested = p.Rest(); done++; var d1 = p.tool.Plan; bool good = p.Good && d1 != null && !d1.Broken; var now = Pts(p); var s1 = Spread(now); string flags = "", info = "";
            if (!good) flags += d1 == null ? " NOTHING" : " RED"; if (!rested) flags += " NO-REST";
            if (good && want != null && (h.knob == Settings.kStub || pattern == 4 && (h.own != null || h.knob == Drawn.kBend))) { var e = now.Where(x => x.knob == h.knob && x.own == h.own && (h.knob != Drawn.kBend || x.bend == h.bend)).OrderBy(x => (x.at.Flat - h.at.Flat).Length).ToList(); if (e.Count == 0) flags += " POINT-GONE"; else { double miss = ((e[0].at.Flat - h.at.Flat) - (want.Value - from)).Length; /* how far the point moved against how far the mouse moved: a point stands up to 25 m beside the mouse */ info += $" point {N(miss)} m from the mouse{(why != null ? ", shown: " + why : stopped != "" ? ", stopped" : "")}"; if (miss > 40 && why == null && stopped == "" && (pattern == 4 || far < 0)) flags += " MISS"; else if (miss > 40 && why == null && stopped == "" && h.knob == Settings.kStub) flags += " MISS-NO-REASON"; } }
            if (good) flags += Sideways.Kink(d1); if (good && good0 && !shift) foreach (var s in s1) if (s0.TryGetValue(s.Key, out double b) && s.Value > b + 1.5) flags += $" UNEQUAL {s.Key} {N(b)}->{N(s.Value)}";
            if (good && pattern == 4 && good0) { double off = Apart(before, Cloud(d1)); info += $", shape {N(off)} m from before"; if (off > 25) flags += " NOT-BACK"; }
            foreach (string t in p.Trouble()) { flags += " LOG"; info += " | " + (t.Length > 200 ? t.Substring(0, 200) : t); }
            // Undo has to bring back the shape from before, for every second change
            double changed = Apart(before, Cloud(d1)); int made = p.Get<Steps>("m_Steps").Count - had; info += $", undo steps made {made}"; if (made == 0 && changed > 3 && good0) flags += $" CHANGED-WITHOUT-UNDO-STEP {N(changed)} m"; bool tryUndo = rnd.Next(2) == 0 || !good; /* as many times as the tool counted changes: a pull that ends on the settings it began with makes none */ if (tryUndo && made > 0) { for (int u = 0; u < made; u++) { p.tool.Set("undo", 1); p.Rest(); } var d2 = p.tool.Plan; double off = Apart(before, Cloud(d2)); bool g2 = p.Good && d2 != null && !d2.Broken; info += $"; undo: {(g2 ? "good" : "red")}, {N(off)} m from before"; if (good0 && (!g2 || off > 3)) flags += !g2 ? " UNDO-RED" : " UNDO-DIFFERS"; }
            if (flags != "") bad++; Console.WriteLine($"  {(flags == "" ? "ok " : "BAD")} {i} {what}: {(good ? "good" : "red")}{info}{flags}{(!good && p.tool.Refused != null ? " | refused: " + (p.tool.Refused.said ?? p.tool.Refused.title) : "")}");
        }
        Console.WriteLine($"   changes {done}, bad {bad}"); return bad;
    }
}
