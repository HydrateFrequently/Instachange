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
            Whole(city, r, what); Joined(city, r, what, n, at); foreach (var p in r["plans"].GroupBy(p => (string)p["type"])) RulesTest.Sound(city, Drawn.Of(p.First(), new Aim { at = at, star = n }, 0), what + ", " + p.Key); if (Environment.GetEnvironmentVariable("SAY") != null) Console.WriteLine("  " + string.Join("; ", r["plans"].Select(p => $"{p["type"]} {p["size_m"].ToString(0)}")) + " | " + Said(r));
        });

        foreach (string legs in new[] { "h0 h180 m90", "h0 h180 h60 h120 h270", "h0 h180 s60 m120 h270" }) foreach (bool left in new[] { false, true }) Test($"star, flipped: {legs}" + (left ? ", on the left" : ""), () =>
        {
            var city = new FakeCity { left = left }; var at = new V(300, -200); Draw(city, at, Of(legs)); var r = Ask(city, $"{{'junction':'roads_meet','star':[{at.x + 15},{at.z - 10}],'seconds':12,'flip':true}}"); string what = "star, flipped, " + legs; int n = legs.Split(' ').Length;
            Whole(city, r, what); Joined(city, r, what, n, at); foreach (var p in r["plans"].GroupBy(p => (string)p["type"])) RulesTest.Sound(city, Drawn.Of(p.First(), new Aim { at = at, star = n }, 0), what + ", " + p.Key);
        });

        // Legs that lie on roads that are there don't turn: not those of a drawn star, and not the highway that spokes were added to, also where it ends loosely.
        Test("spokes: roads that are there do not turn", () =>
        {
            var recipe = Solver.Recipes.First(r => r.name == "Roundabout, two levels"); int seen = 0;
            foreach (int to in new[] { 300, 1500 }) foreach (int n in new[] { 3, 5, 6 })
            {
                var city = new FakeCity(); city.Highway(new V(0, -to), new V(0, to)); var c = new Choice(); c.Pick(recipe); c.spokes = n; string what = $"{n} spokes on a highway of {2 * to} m"; var a = Aim.At(city, new V(10, 10), c); Check(c.Many(a), what + ": not asked for"); c.between = c.Between(a);
                var r = Ask(city, c.Ask(a, 12).ToString()); if (to == 1500) Check((bool)r["ok"], what + ": " + Said(r)); if (!(bool)r["ok"]) continue; seen++; var d = Drawn.Of(r["plans"][0], a, 0);
                foreach (var h in d.ends) Check(h.turns == h.own.Contains("road"), $"{what}: {h.own} turns: {h.turns}"); Check(d.ends.Count(h => h.turns) == n - 2, what + ": the new ones do not turn");
            }
            Check(seen >= 3, "nothing to look at");
            foreach (string legs in new[] { "h0 h180 m90", "h0 h180 l60 l120 m270" })
            {
                var city = new FakeCity(); var at = new V(300, -200); Draw(city, at, Of(legs)); var c = new Choice(); c.Pick(recipe); var a = Aim.At(city, at, c); Check(a.star != null, legs + ": not seen as a star"); var r = Ask(city, c.Ask(a, 12).ToString()); if (!(bool)r["ok"]) { Check(false, legs + ": " + Said(r)); continue; }
                Check(!Drawn.Of(r["plans"][0], a, 0).ends.Any(h => h.turns), legs + ": a leg on a road that is there turns");
            }
        });

        // On free land and beside a highway that is there: as many legs as were chosen, each turned by pulling its end.
        foreach (var recipe in Solver.Recipes.Where(r => r.spokes > 0 && !r.drawn)) foreach (int n in new[] { 3, 4, 5, 6 }) Test($"spokes: {recipe.name}, {n}", () =>
        {
            foreach (int place in new[] { 0, 1, 2 })
            {
                if (place == 2 && recipe.joins != "road") continue; var city = new FakeCity { left = place == 1 }; if (place == 2) city.Highway(new V(0, -1500), new V(0, 1500)); if (place == 0) city.ground = v => 500 + 5 * Math.Sin(v.x / 300);
                var c = new Choice { left = city.left, rotation = place == 0 ? 40 : 0 }; c.Pick(recipe); c.spokes = n; if (c.spokes != n) { Check(recipe.name == "Roundabout, three levels" && n == 3 && c.spokes == 4, "spokes are not taken"); continue; }
                string what = $"{recipe.name}, {n} spokes, {place}"; var a = Aim.At(city, new V(10, 10), c); Check(c.TakesSpokes(a) && c.Many(a) == (n != 4), what + ": not asked for"); c.between = c.Between(a);
                var r = Ask(city, c.Ask(a, 12).ToString()); Whole(city, r, what); if (!(bool)r["ok"]) continue; var d = Drawn.Of(r["plans"][0], a, c.rotation); if (n == 4) continue; RulesTest.Sound(city, d, what);
                int legs = recipe.name == "Roundabout, two levels" && place == 2 ? n - 2 : n; var ends = d.ends.Where(h => h.turns).ToList(); Check(ends.Count == legs && ends.Select(h => h.own).Distinct().Count() == legs, $"{what}: {string.Join(" ", ends.Select(h => h.own))}");
                foreach (var u in d.used) { var row = Sheet.Find(c.Shape, u.Key); if (row != null) Check(u.Value >= row.least - 0.1 && u.Value <= row.most + 0.1, $"{what}: {u.Key} {u.Value} is off its slider from {row.least} to {row.most}"); }
                Check(d.Handles().Any(h => h.knob == "ring_radius" || h.knob == "ring_roundness"), what + ": no point at the ring");
                // The end of a road that ends at the ring swings around the middle, by up to 60 m and 11 degrees, and its leg goes along.
                foreach (var h in ends.Where(h => recipe.name == "Pinavia" || h.own.Contains("road")).Take(2))
                {
                    var v = h.at.Flat - a.at; double by = Math.Min(60 / v.Length, 0.2), heading = Aim.Compass(h.way); int number = c.SpokeAt(heading - a.First(c)); double was = c.Spokes()[number].Key; double longer = d.Swing(h, a.at + v * Math.Cos(by) + new V(v.z, -v.x) * Math.Sin(by), out double turn); Check(turn > 2 && Math.Abs(longer) < 1, $"{what}: pulled by {turn:0.0} degrees, {longer:0.0} m longer");
                    c.TurnSpoke(number, turn); Check(Math.Abs(c.Spokes()[number].Key - was - turn) < 0.2 || n == 6, $"{what}: turned from {was} to {c.Spokes()[number].Key}"); c.between = c.Between(a); var again = Ask(city, c.Ask(a, 12).ToString()); Whole(city, again, what + ", turned"); if (!(bool)again["ok"]) continue;
                    var e = Drawn.Of(again["plans"][0], a, c.rotation).ends.FirstOrDefault(x => x.own == h.own); Check(e.own != null && Math.Abs(Choice.Turn(Aim.Compass(e.way) - Choice.Turn(a.First(c) + c.Spokes()[number].Key) + 180) - 180) < 1.5, $"{what}: {h.own} now lies at {Aim.Compass(e.way):0.0}"); c.TurnSpoke(number, 0);
                }
                // With its own sizes held it fits again, and a size can be changed.
                c.between = c.Between(a); c.Hold(d.type, d.used); r = Ask(city, c.Ask(a, 8).ToString()); Check((bool)r["ok"], $"{what}: not again with its own sizes. {Said(r)}"); c.LetGo();
            }
        });

        Test("star: what the pointer finds", () =>
        {
            foreach (string legs in new[] { "h0 h180 h60 h120 h270", "h0 h120 h240", "h0 h180 m90", "t0 t180 m90 m235" }) foreach (string type in new[] { null, "Roundabout, two levels", "Pinavia", "Turbine" })
            {
                var city = new FakeCity(); Draw(city, new V(), Of(legs)); var c = new Choice(); c.Pick(type == null ? null : Solver.Recipes.First(r => r.name == type)); string what = $"{legs}, {type}"; Aim first = null;
                foreach (var p in new[] { new V(0, 0), new V(40, 20), new V(-15, 50) }) { var a = Aim.At(city, p, c); Check((a.star == legs.Split(' ').Length) == (type != "Turbine"), $"{what}: {a.star} from {p}"); if (first != null && a.star != null) Check(a.Same(first), what + ": another place"); first = first ?? a; }
                if (type == "Turbine") continue; Check(!Aim.At(city, new V(400, 230), c).Same(first), what + ": also from far away"); var r = Ask(city, c.Ask(first, 12).ToString()); if (type == "Roundabout, two levels" && legs == "h0 h120 h240" || type == "Pinavia" && legs.Contains("m")) { Check(!(bool)r["ok"], what + ": it fits"); continue; }
                if (type != "Pinavia" || legs != "h0 h180 h60 h120 h270") Whole(city, r, what); if (!(bool)r["ok"]) continue; var d = Drawn.Of(r["plans"][0], first, 0); Check(d.Handles().Count > 2 && d.remove.Count > 0 && !d.ends.Any(h => h.turns), what + ": points");
            }
            // Two that cross are for all types, and a ramp that leaves a highway is no leg.
            foreach (string legs in new[] { "h0 h180 h90 h270", "h0 h180 m90 m270", "h30 h210 h100 h280" }) { var city = new FakeCity(); Draw(city, new V(), Of(legs)); Check(Aim.At(city, new V(5, 5), new Choice()).star == null, legs + " is taken for a star"); }
            { var city = new FakeCity(); var h = city.Highway(new V(0, -1500), new V(0, 1500)); var s = city.Segment(h[0][15]); city.Road("Highway Oneway - 1 lane", new[] { s.end, city.AddNode(new P(new V(80, 250), 500)), city.AddNode(new P(new V(200, 350), 500)) }); Check(Aim.At(city, new V(12, 100), new Choice()).star == null, "a ramp is taken for a leg"); }
        });

        Test("star: legs as people draw them", () =>
        {
            // Legs that are short and end loosely, that do not quite point at one place, and that end at other roads. On a slope.
            foreach (bool left in new[] { false, true })
            {
                Func<string, double, double, Leg> leg = (type, heading, length) => new Leg { type = type, heading = heading, length = length }; string high = "Highway Oneway - 3 lanes";
                var city = new FakeCity { left = left, ground = v => 500 + v.x / 60 }; Draw(city, new V(), leg(high, 0, 300), leg(high, 180, 300), leg("Medium Road", 70, 150), leg("Medium Road", 115, 250), leg(high, 265, 200)); var r = Ask(city, "{'junction':'roads_meet','star':[0,0],'seconds':12}"); Whole(city, r, "short legs"); Joined(city, r, "short legs", 0, new V());
                city = new FakeCity { left = left }; var l = Of("h0 h180 h75 m130 h270"); l[2].aside = 12; l[4].aside = -10; Draw(city, new V(), l); r = Ask(city, "{'junction':'roads_meet','star':[0,0],'seconds':12}"); Whole(city, r, "legs beside the middle"); Joined(city, r, "legs beside the middle", 5, new V());
                city = new FakeCity { left = left }; Draw(city, new V(), Of("t0 t175 t60 t240 m300", 400)); r = Ask(city, "{'junction':'roads_meet','star':[0,0],'seconds':12}"); Whole(city, r, "short two-way highways");
            }
        });

        Test("star: questions that make no sense", () =>
        {
            var city = new FakeCity(); Draw(city, new V(), Of("m0 m120 m240")); city.Highway(new V(3000, -500), new V(3000, 500));
            foreach (var x in new[] { "'star':[0,0]|highway", "'star':[2000,2000]|no junction", "'star':[0,0],'at':[0,0]|leave out at", "'at':[0,0]|star", "'at':[0,0],'spokes':[{'heading_deg':0},{'heading_deg':90}]|3 to 8", "'at':[0,0],'spokes':[{'heading_deg':0},{'heading_deg':90},{'heading_deg':100}]|degrees apart", "'at':[0,0],'spokes':[{'heading_deg':0},{'heading_deg':90},{}]|heading_deg", "'at':[0,0],'legs':[],'heading_deg':4,'spokes':[{'heading_deg':0},{'heading_deg':90},{'heading_deg':180}]|heading_deg is not" })
            {
                var w = x.Split('|'); var r = Ask(city, "{'junction':'roads_meet','seconds':2," + w[0] + "}"); Check(!(bool)r["ok"] && Said(r).Contains(w[1]), $"{w[0]}: {Said(r)}");
            }
            var other = Ask(city, "{'junction':'road_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'seconds':1,'star':[0,0]}"); Check(Said(other).Contains("only for roads_meet"), "a star at a crossing: " + Said(other));
        });
    }
}
