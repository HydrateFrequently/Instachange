using System;
using System.Collections.Generic;
using System.Linq;
using Instachange;
using Newtonsoft.Json.Linq;
using RampSolver;
using static ApiTest;

/// <summary>Highways of a city that run back over themselves for a few metres, as the owner's did on 27 December 2026: a plan got a small loop there and climbed over itself.</summary>
internal static class FoldTest
{
    private const string kType = "Highway Oneway - 3 lanes";

    /// <summary>A highway along x, from -1600 to 1600. folds: where a carriageway turns back, in metres along its traffic from the middle, and by how much.</summary>
    private static List<Id>[] Highway(FakeCity city, IEnumerable<double> first, IEnumerable<double> second, double back)
    {
        var r = new List<Id>[2]; int side = city.left ? 1 : -1;
        for (int way = 0; way < 2; way++)
        {
            int u = way == 0 ? 1 : -1; var folds = (way == 0 ? first : second).ToList(); var s = new List<double>(); for (int i = -16; i <= 16; i++) if (!folds.Any(f => i * 100 > f - back - 25 && i * 100 < f + 25)) s.Add(i * 100);
            foreach (double f in folds) { int k = s.FindIndex(x => x > f); s.InsertRange(k, new[] { f, f - back }); }
            r[way] = city.Road(kType, s.Select(x => { var v = new V(u * x, side * u * 12); return new P(v, city.ground(v)); }).ToArray());
        }
        return r;
    }

    private static void Look(FakeCity city, JObject r, JObject clean, string what)
    {
        Check((bool)clean["ok"], what + ": nothing fits without a fold either"); Check((bool)r["ok"], $"{what}: no plan. {Said(r)}"); if (!(bool)r["ok"] || !(bool)clean["ok"]) return;
        Func<JToken, IEnumerable<JToken>> main = p => p["roads"].Where(x => ((string)x["prefab"]).StartsWith("Highway Oneway") && !((string)x["prefab"]).Contains(" 1 ")); Func<JToken, int, V> at = (x, i) => new V((double)x["curve"][i][0], (double)x["curve"][i][2]);
        foreach (var p in r["plans"])
        {
            string name = $"{what}, {p["type"]}"; var gone = new HashSet<string>(p["remove"].Select(x => (string)x));
            foreach (var x in main(p)) { V a = at(x, 0), l = at(x, 3) - a; Check((at(x, 1) - a).Dot(l) > 0 && (at(x, 3) - at(x, 2)).Dot(l) > 0, $"{name}: a highway turns round at {a}"); }
            // What is left of the old highway doesn't lie on the new one: each end of the new one goes on from there, and nothing runs back over it.
            foreach (var s in city.Near(new V(-1700, -40), new V(1700, 40)).Where(s => s.type.name == kType && !gone.Contains(s.id.ToString())))
            {
                var m = s.curve.At(0.5).Flat; foreach (var x in main(p)) { V a = at(x, 0), b = at(x, 3); if (Math.Abs(a.z - m.z) > 6 || Math.Abs(b.z - m.z) > 6) continue; Check(m.x < Math.Min(a.x, b.x) + 0.5 || m.x > Math.Max(a.x, b.x) - 0.5, $"{name}: the old road at {m} lies on the new one from {a} to {b}"); }
            }
        }
        double high = (double)r["plans"][0]["highest_road_m"], usual = (double)clean["plans"].Max(p => p["highest_road_m"]); Check(high < usual + 3, $"{what}: {high:0.0} m high, and {usual:0.0} m without a fold");
    }

    public static void Run()
    {
        foreach (bool left in new[] { false, true }) foreach (string kind in new[] { "ends", "crosses", "meet" }) Test($"fold: {kind}{(left ? ", on the left" : "")}", () =>
        {
            Func<double[], double[], double, KeyValuePair<FakeCity, JObject>> ask = (one, two, back) =>
            {
                var city = new FakeCity { left = left }; city.ground = v => 500 + 6 * Math.Sin(v.x / 400); var h = Highway(city, one, two, back);
                if (kind == "meet") { int side = left ? 1 : -1; Func<int, Id> node = w => { var all = h[w].SelectMany(e => new[] { city.Segment(e).start, city.Segment(e).end }); return all.OrderBy(n => city.Node(n).at.Flat.Length).First(); }; var a = node(0); var b = node(1); Func<double, double, Id> put = (x, z) => city.AddNode(new P(new V(x, z), city.ground(new V(x, z)))); city.Road("Medium Road", new[] { left ? b : a, left ? a : b, put(0, 150), put(0, 400), put(0, 700) }); }
                string q = kind == "meet" ? "{'junction':'roads_meet','star':[0,0],'seconds':6}" : $"{{'junction':'highway_{kind}','highway':'{h[0][h[0].Count / 2]}','t':0.5,'second_heading_deg':0,'type':'{(kind == "ends" ? "Trumpet" : "Cloverleaf")}','seconds':6}}"; return new KeyValuePair<FakeCity, JObject>(city, Ask(city, q));
            };
            var none = new double[0]; var clean = ask(none, none, 0).Value;
            // Far away, close by, and wherever the interchange may end, in one carriageway or in both.
            foreach (double at in new[] { -930.0, -520, -450, -380, -310, 330, 400, 470, 540, 1130 }) foreach (int on in new[] { 0, 1, 2 }) { double back = on == 2 ? 28 : 16; var r = ask(on != 1 ? new[] { at } : none, on != 0 ? new[] { -at } : none, back); Look(r.Key, r.Value, clean, $"{kind}, back by {back} m at {at}, {on}"); }
        });
    }
}
