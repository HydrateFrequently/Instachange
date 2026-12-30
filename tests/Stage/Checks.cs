using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Instachange;
using Game.Prefabs;
using RampSolver;

/// <summary>What the long sessions have found, each as a short story of its own that fails without its fix.</summary>
internal static class Checks
{
    public static int Run()
    {
        int wrong = 0; foreach (var c in new (string name, Func<string> run)[] { ("on a highway that bends through north the third leg keeps its side", KeepsSide), ("two two-way highways side by side are named", Doubled), ("no pillar of a street stands on a highway when its nodes move a little", MiddlePillar), ("Undo tries once more on the old land", UndoOnOldLand), ("a mountain far behind the last ramp lifts nothing", FarMountain), ("the line of how far the roads look at the land can be pulled", LooksOut), ("a two-way highway that is there is built anew only as far as needed", ShortStretch), ("a highway that is there has two points on the ring, and a pull makes no road longer", FourDots), ("a distance of the ring that is set by hand stays the same on both sides at a pull of a ramp", RingStays), ("every type begins small and stays so", Small), ("roads stay low under a power line and clear of its pylons", UnderWires), ("size and legs stay along a highway", LegsStay), ("a locked size holds", SizeHolds), ("a pulled road end moves alone, 1 of 4", () => OnlyOneEnd(0)), ("a pulled road end moves alone, 2 of 4", () => OnlyOneEnd(1)), ("a pulled road end moves alone, 3 of 4", () => OnlyOneEnd(2)), ("a pulled road end moves alone, 4 of 4", () => OnlyOneEnd(3)), ("a locked size follows what needs another one", SizeFollows), ("Undo brings back a size that had no room", SizeBack), ("a number is typed", Typed), ("with the interface hidden all stays, and goes on afterwards", HiddenStays), ("all points to drag are always in sight", PointsStay), ("a typed number that does not fit", TypedNot), ("a red shape says why", RedSays), ("a slider or a pull that does not fit", OthersNot), ("the tab stands in the road menu beside another mod's categories", Tab), ("an end that stops says why", StopsSay), ("red, out and back, the red shape stays", RedBack), ("bends on several sides give no kink", NoKinks), ("a bent Dogbone that is shown as fitting can be built", BentBuilds), ("with Shift only the pulled road end goes", ShiftOneEnd), ("pulled sideways a road end makes one curve, and with Shift an S", CurveAndS), ("an S stays an S when it is pulled again without Shift", StaysS), ("a red shape follows the mouse at its road ends", RedFollows), ("a high road end that can't come down to a road goes back", TooHigh), ("no road runs on to where another one was pulled", NotToOthers), ("the arms of a Y stay apart, however far they are bent", ArmsKeep), ("no ramp of a bent Y crosses itself", NoLoops), ("the arms of a Y never cross", ArmsApart), ("a middle point that is pulled too far keeps the last good shape", MiddleStops), ("out and back right after a change, then another", BackEarly), ("a pulled road end follows the mouse, 1", () => EndsFollow(0)), ("a pulled road end follows the mouse, 2", () => EndsFollow(1)), ("a pulled road end follows the mouse, 3", () => EndsFollow(2)), ("a pulled road end follows the mouse, 4", () => EndsFollow(3)), ("a ramp beside a loop stays where it is while there is room", Room), ("one right turn that was pulled with Shift keeps its difference over more pulls", Lasts), ("Reset all gives a new interchange", Resets), ("no other ramp goes further than the one that is pulled with Shift", StandsOut), ("a pull of another size keeps what one ramp was changed with Shift", Along), ("Size makes a wide Turbine small again", Shrinks), ("a shape that \"Best fit\" found is pulled as well as one that was picked", Best), ("right turns stay alike after plain changes", RightsAlike), ("a right turn beside a flyover that is pulled inward stops where its room ends, and says so", Inward), ("a square gives the shape on its icon, or is grey", Squares), ("nothing else changes while a point is held or the interchange is turned", OneAtATime), ("on a new Turbine a flyover that is pulled with Shift moves", Alone), ("a right turn that has no room with Shift says so", Says), ("a slider keeps what one ramp was changed with Shift", Keeps), ("an interchange that the search only came near to comes back too", Near), ("the end of a road over a two-way highway can be pulled aside", Aside), ("a pull never leaves the map empty", Empty), ("the log tells the truth about a pulled road end", LogOfEnds), ("a pull whose way back is refused too leaves the map as it was drawn", NoWayBack), ("a placed interchange joins only close road ends, and only with the option on", Close), ("a pulled road end joins with the option off", Joins), ("on hills the other road ends stay when one joins", OthersStay), ("no road end reaches for another by itself with the option off", Apart), ("all three ends of a Y join, whatever the space between the two directions there", YJoins), ("a road end gets over gradually to a highway with another space between its directions", Offsets), ("a pulled road end joins a highway in a tunnel", JoinsTunnel), ("the arrows at a pulled road end take it up, down and below the ground", EndArrows), ("between two highway ends each leg joins once it is pulled", Gap), ("a pull with Shift that has no room stays without trace", NoRoom), ("a square keeps its shape while the interchange follows the mouse", Follows), ("each kind of change is kept in a file, and can be read again", Recorded), ("all points of a ramp show before the first drag", Both), ("what the game takes and the mod does not build is red", Barred), ("a pulled road end takes the ramps on its side along, and nothing else", BendsAlong), ("in Straight a road end only gets longer or shorter", StaysStraight), ("a flick far out and back to the start leaves all as it was", BacksOut), ("an ordinary pull of a ramp ends where it did before road ends could bend", AsBefore), ("the middle of a road and the slider bend the ramps along, and all stay alike", MiddleBends), ("a bent side turns along with the slider and the right button", TurnsAlong), ("an answer in the middle of a frame counts like any other", InBetween) })
        {
            string only = Environment.GetEnvironmentVariable("ONLY") ?? Environment.GetEnvironmentVariable("JUST"); if (only != null && !c.name.Contains(only)) continue;
            string said; try { said = c.run(); } catch (Exception e) { said = e.ToString(); } Console.WriteLine((said == null ? "ok    " : "WRONG ") + c.name + (said == null ? "" : ": " + said)); if (said != null) wrong++;
        }
        return wrong;
    }

    /// <summary>
    /// R, 29 December 2026: "the ring will tell us how far the solver looks out and by pulling it it will tell the solver how far to look". Both ends of the road go by as much, with Shift only the one, all others stay, Undo and Reset give back what was.
    /// Then a hill beside the street: looked at, the street climbs, and pulled in again it is level.
    /// </summary>
    private static string LooksOut()
    {
        Func<Drawn, string, double> far = (d, own) => d.sights.First(x => x.own == own).value; string wide = Environment.GetEnvironmentVariable("WIDE"); int pulls = 0;
        foreach (string type in Solver.Recipes.Where(r => !r.drawn && Catalog.Of(r.name) != null && (wide == null ? new[] { "Cloverleaf", "Diamond", "Trumpet", "Narrow Y", "Pinavia" }.Contains(r.name) : r.name.Contains(wide))).Select(r => r.name)) foreach (bool left in wide == null ? new[] { type == "Diamond" } : new[] { false, true })
        {
            var city = Play.Land(6, 5); city.left = left; var p = new Player(city) { away = 3400 }; p.Pick(type); if (!p.Place(new V())) return type + " can't be placed"; p.See(new V()); p.Run(12); string what = type + (left ? ", left" : ""); var names = p.tool.Plan.sights.Where(x => x.own != null).Select(x => x.own).OrderBy(x => x, StringComparer.Ordinal).ToList();
            if (names.Count < 2 || names.Distinct().Count() != names.Count) return $"{what}: only {string.Join(" ", names)}"; var line = p.tool.Plan.Sight(); foreach (var x in p.tool.Plan.sights) if (line.Min(v => (v - x.at.Flat).Length) > 25) return $"{what}: the line passes {line.Min(v => (v - x.at.Flat).Length):0} m from {x.own ?? "a side without one"}";
            if (Aside(p) is string lies) return $"{what}: {lies}";
            foreach (string own in new[] { names.First(), names.Last() }) foreach (bool shift in new[] { false, true })
            {
                var was = p.tool.Plan; var h = p.Points().First(x => x.own == own); double by = h.value > 1200 ? -150 : 150; if (!p.Pull(h, h.way * by, 0.5, shift)) return $"{what}: {own} can't be taken"; p.Rest(); pulls++; string step = $"{what}, {own} by {by}{(shift ? " with Shift" : "")}"; var now = p.tool.Plan; if (!p.Good) return $"{step}: {p.Why}"; string other = names.FirstOrDefault(x => x != own && x.Split('_')[0] == own.Split('_')[0]);
                foreach (string x in names) { double want = x == own || x == other && !shift ? by : 0, got = far(now, x) - far(was, x); if (Math.Abs(got - want) > 25) return $"{step}: {x} went by {got:0} m and not {want:0}"; }
                foreach (var e in now.ends) { double off = (e.at.Flat - was.ends.First(y => y.own == e.own).at.Flat).Length; if (off > 3) return $"{step}: the end {e.own} moved {off:0} m"; }
                p.tool.Set("undo", 1); p.Rest(); if (names.Any(x => Math.Abs(far(p.tool.Plan, x) - far(was, x)) > 1)) return $"{step}: Undo gives {string.Join(" ", names.Select(x => $"{far(p.tool.Plan, x):0}/{far(was, x):0}"))}";
            }
            { var was = p.tool.Plan; var h = p.Points().First(x => x.own == names[0]); p.Pull(h, h.way * (60 - h.value), 0.3); p.Rest(); if (!p.Good || p.tool.Plan.ends.Any(e => (e.at.Flat - was.ends.First(y => y.own == e.own).at.Flat).Length > 3)) return $"{what}, all the way in: {(p.Good ? "a road end moved" : p.Why)}"; p.tool.Set("reset", 1); p.Rest(); if (names.Any(x => Math.Abs(far(p.tool.Plan, x) - far(was, x)) > 1)) return $"{what}: Reset gives {string.Join(" ", names.Select(x => $"{far(p.tool.Plan, x):0}/{far(was, x):0}"))}"; }
        }
        // The one end is pulled out to where the hill is, and only that end may climb: so the names of the ends are those of the right roads, also in left-hand traffic and flipped.
        foreach (var (type, left, flip) in new[] { ("Partial cloverleaf A", false, false), ("Partial cloverleaf A", true, false), ("Partial cloverleaf A", false, true), ("Partial cloverleaf A", true, true), ("Dogbone", false, false), ("Dogbone", false, true), ("Trumpet", false, false), ("Trumpet", false, true) }.Where(x => wide == null || x.Item1.Contains(wide)))
        {
            string what = $"{type}{(left ? ", left" : "")}{(flip ? ", flipped" : "")}"; Func<Func<V, double>, Player> lay = ground => { var c = new FakeCity { left = left }; if (ground != null) c.ground = ground; var p = new Player(c) { away = 3400 }; p.Pick(type); if (!p.Place(new V())) return null; p.See(new V()); p.Run(12); if (flip) { p.tool.Set("flip", 1); p.Rest(); } return p; };
            var flat = lay(null); if (flat == null) return what + " can't be placed"; var sides = flat.tool.Plan.sights.Where(x => x.own != null && !x.own.Contains("@A_")).ToList(); if (sides.Count == 0) return what + ": no street";
            foreach (var side in sides)
            {
                V u = side.way; string own = side.own, name = own.Substring(own.IndexOf('@')); var q = lay(v => 500 + 120 * Math.Max(0, Math.Min(1, (v.Dot(u) - 450) / 500))); if (q == null) return $"{what} can't be placed beside a hill";
                Func<Dictionary<string, double>> high = () => q.tool.Plan.ends.ToDictionary(e => e.own.Substring(e.own.IndexOf('@')), e => e.at.y); var steps = new List<Dictionary<string, double>>();
                foreach (double want in new[] { 320.0, 900, 320 }) { var h = q.Points().First(x => x.own == own); if (!q.Pull(h, h.way * (want - h.value), 0.6, true)) return $"{what}: {own} can't be pulled"; q.Rest(); if (!q.Good) return $"{what}: {own} doesn't fit with {want:0} m: {q.Why}"; steps.Add(high()); }
                Console.WriteLine($"      {what}, {own} at 320, 900 and 320 m: its end at {string.Join(", ", steps.Select(x => $"{x[name]:0.0}"))}"); if (steps[1][name] < steps[0][name] + 4 || Math.Abs(steps[2][name] - steps[0][name]) > 0.5) return $"{what}: {own} doesn't follow";
            }
        }
        return null;
    }

    /// <summary>Its two directions touch all along the road, and that counted as something that needs it: it was built anew for 1,500 m to both sides, also on level land. R, 29 December 2026: "now it auto searches as far as it can along the road".</summary>
    private static string ShortStretch()
    {
        foreach (string road in new[] { "Highway Twoway - 2 lanes", "Medium Road" }) foreach (double rough in new[] { 0.0, 10 })
        {
            var city = Play.Land(rough, 4); city.Road(road, Enumerable.Range(-15, 31).Select(k => new P(new V(0, k * 100), city.Ground(new V(0, k * 100)))).ToArray()); var p = new Player(city); p.Pick("Diamond"); if (!p.Place(new V())) return $"no Diamond on a {road}"; if (!p.Good) return $"{road}: {p.Why}";
            double far = p.tool.Plan.remove.Select(city.Segment).Where(s => s != null).Max(s => Math.Max(Math.Abs(s.curve.At(0).z), Math.Abs(s.curve.At(1).z))); if (far > 600) return $"a {road} is built anew up to {far:0} m";
        }
        return null;
    }

    /// <summary>
    /// R, 29 December 2026: "my circle needs 4 dots", and on 30 December: "i asked for a circle or ellipse that sets a limit for a fucking look ahead for a solver, not to drag a highway out with it". So pulled out, a point on a highway that is there changes no road at all.
    /// Pulled in it stops where the highway is needed, or the solver finds a shape that needs less of it: nothing is built anew past the ring.
    /// </summary>
    private static string FourDots()
    {
        string wide = Environment.GetEnvironmentVariable("WIDE"); int pulls = 0;
        foreach (string type in Solver.Recipes.Where(r => !r.drawn && Catalog.Of(r.name) != null && (wide == null ? new[] { "Diamond", "Trumpet" }.Contains(r.name) : r.name.Contains(wide))).Select(r => r.name)) foreach (string road in new[] { "Highway Twoway - 2 lanes", "Highway Oneway - 2 lanes" }) foreach (var (left, flip) in new[] { (false, false), (true, true) })
        {
            var city = Play.Land(10, 4); city.left = left; bool pair = road.Contains("Oneway"); int side = left ? -1 : 1; Func<double, int, P[]> line = (x, way) => Enumerable.Range(-15, 31).Select(k => new V(x, k * 100 * way)).Select(v => new P(v, city.Ground(v))).ToArray();
            if (pair) { city.Road(road, line(15 * side, 1)); city.Road(road, line(-15 * side, -1)); } else city.Road(road, line(0, 1));
            string what = $"{type}, {road}{(left ? ", left, flipped" : "")}"; var p = new Player(city) { away = 3400 }; p.Pick(type); if (!p.Place(new V())) { Console.WriteLine($"      {what}: no place"); continue; } p.See(new V()); p.Run(12); if (flip) { p.tool.Set("flip", 1); p.Rest(); } if (!p.Good) { Console.WriteLine($"      {what}: {p.Why}"); continue; }
            Func<Drawn, Dictionary<string, double>> far = d => d.sights.Where(x => x.own != null).ToDictionary(x => x.own, x => x.value); Func<Drawn, List<V>> gone = d => d.remove.Select(city.Segment).Where(s => s != null).SelectMany(s => new[] { s.curve.At(0).Flat, s.curve.At(1).Flat }).ToList();
            var first = p.tool.Plan; var mine = first.sights.Where(x => x.there).ToList(); if (mine.Count != 2 || mine.Any(x => x.own == null) || mine[0].way.Dot(mine[1].way) > -0.9) return $"{what}: {mine.Count} points on the highway, {string.Join(" ", first.sights.Select(x => x.own ?? "-"))}";
            if (Aside(p) is string lies) return $"{what}: {lies}";
            foreach (var dot in mine) foreach (bool shift in new[] { false, true })
            {
                var was = p.tool.Plan; var h = p.Points().First(x => x.own == dot.own); string step = $"{what}, {dot.own}{(shift ? " with Shift" : "")}"; if (!p.Pull(h, h.way * 300, 0.5, shift)) return $"{step}: can't be taken"; p.Rest(); pulls++; if (!p.Good) return $"{step}: {p.Why}"; var now = p.tool.Plan;
                foreach (var x in far(was)) { bool there = mine.Any(m => m.own == x.Key); double want = x.Key == dot.own || there && !shift ? 300 : 0, got = far(now)[x.Key] - x.Value; if (Math.Abs(got - want) > 25) return $"{step}: {x.Key} went by {got:0} m and not {want:0}, all {string.Join(" ", far(was).Select(y => $"{y.Key} {y.Value:0}"))}"; }
                { var old = new HashSet<Id>(was.remove); double off = was.roads.Count != now.roads.Count ? 999 : was.roads.Zip(now.roads, (x, y) => x.curve.Zip(y.curve, (u, v) => (u.Flat - v.Flat).Length + Math.Abs(u.y - v.y)).Max()).Max(); if (off > 0.5 || !old.SetEquals(now.remove)) return $"{step}: a road moved by {off:0.0} m, {was.remove.Count} roads replaced before and {now.remove.Count} now"; }
                foreach (var e in now.ends) if ((e.at.Flat - was.ends.First(y => y.own == e.own).at.Flat).Length > 3) return $"{step}: the end {e.own} moved";
                foreach (var x in was.used) if (!now.used.TryGetValue(x.Key, out double u) || Math.Abs(u - x.Value) > 1) return $"{step}: {x.Key} went from {x.Value:0} to {u:0}";
                p.tool.Set("undo", 1); p.Rest(); if (far(p.tool.Plan).Any(x => Math.Abs(x.Value - far(was)[x.Key]) > 1)) return $"{step}: Undo doesn't bring it back";
            }
            { var h = p.Points().First(x => x.own == mine[0].own); p.Pull(h, h.way * 300, 0.4); p.Rest(); h = p.Points().First(x => x.own == mine[0].own); p.Pull(h, h.way * (80 - h.value), 0.4); p.Rest(); if (!p.Good) return $"{what}, all the way in: {p.Why}"; }
            { var h = p.Points().First(x => x.own == mine[0].own); p.Pull(h, h.way * -60, 0.4); p.Rest(); if (!p.Good) return $"{what}, a little in: {p.Why}"; var d = p.tool.Plan; foreach (var m in d.sights.Where(x => x.there)) { double end = gone(d).Max(v => v.Dot(m.way)), past = d.roads.SelectMany(r => new[] { r.curve[0], r.curve[3] }).Where(v => Math.Abs((v.Flat - d.aim.at).Dot(new V(m.way.z, -m.way.x))) < 40).Max(v => (v.Flat - d.aim.at).Dot(m.way)); if (past > m.value + 3) return $"{what}: {m.own} is at {m.value:0} m, and the highway is built anew up to {past:0} m"; } Console.WriteLine($"      {what}: {string.Join(" ", mine.Select(m => $"{m.value:0}/{far(d)[m.own]:0}"))}"); }
            p.tool.Set("reset", 1); p.Rest(); if (!p.Good || far(p.tool.Plan).Any(x => !far(first).ContainsKey(x.Key))) return $"{what}: Reset";
        }
        Console.WriteLine($"      {pulls} pulls"); return pulls == 0 ? "nothing pulled" : null;
    }

    /// <summary>The big fast pulls leave the ring out, as its automatic distances differ from road to road and go with the size. What the player has set has to stay, alike on both sides.</summary>
    private static string RingStays()
    {
        foreach (string type in new[] { "Cloverleaf", "Diamond", "Partial cloverleaf A" }) foreach (bool there in new[] { false, true })
        {
            var city = Play.Land(6, 5); if (there) city.Road("Highway Twoway - 2 lanes", Enumerable.Range(-15, 31).Select(k => new V(0, k * 100)).Select(v => new P(v, city.Ground(v))).ToArray()); string what = type + (there ? " on a highway" : "");
            var p = new Player(city) { away = 3400 }; p.Pick(type); if (!p.Place(new V())) return what + " can't be placed"; p.See(new V()); p.Run(12);
            var pair = new[] { "lookout@A_behind", "lookout@A_ahead" }; Func<string, Drawn.Handle> dot = own => p.Points().First(x => x.own == own); Func<double[]> far = () => pair.Select(x => dot(x).value).ToArray(); var auto = far(); var h = dot(pair[1]); if (!p.Pull(h, h.way * 400, 0.5)) return what + ": no point"; p.Rest(); var set = far(); if (!p.Good) return $"{what}: {p.Why}";
            if (pair.Select((_, i) => set[i] - auto[i]).Any(x => Math.Abs(x - 400) > 25)) return $"{what}: {string.Join(" and ", auto.Select(x => $"{x:0}"))} m went to {string.Join(" and ", set.Select(x => $"{x:0}"))}";
            int pulls = 0; foreach (double by in new[] { 60.0, -40 }) { var ramp = p.Points().First(x => x.own != null && x.knob != Settings.kStub && x.knob != Drawn.kBend && x.knob != Lookout.kSet); V way = ramp.pull ?? ramp.at.Flat * (1 / ramp.at.Flat.Length); var was = p.tool.Plan; if (!p.Pull(ramp, way * by, 0.3)) return $"{what}: {ramp.own} can't be taken"; p.Rest(); if (!p.Good) return $"{what}, {ramp.own}: {p.Why}"; if (was.used.Any(u => p.tool.Plan.used.TryGetValue(u.Key, out double n) && Math.Abs(n - u.Value) > 3)) pulls++; var now = far(); if (now.Select((x, i) => Math.Abs(x - set[i])).Max() > 15) return $"{what}, {ramp.own} by {by}: {string.Join(" and ", set.Select(x => $"{x:0}"))} m went to {string.Join(" and ", now.Select(x => $"{x:0}"))}"; }
            if (pulls == 0) return what + ": no pull changed a size";
        }
        return null;
    }

    /// <summary>R, 30 December 2026: the points of the ring "get covered by the highway since they always align there". So each lies clear of all roads, on the line, and clear of the other points.</summary>
    private static string Aside(Player p)
    {
        var d = p.tool.Plan; var line = d.Sight(); var points = p.Points(); var city = (FakeCity)p.city;
        foreach (var h in d.sights.Where(x => x.own != null))
        {
            V at = h.at.Flat; double off = line.Select((a, i) => { V b = line[(i + 1) % line.Length], u = b - a; double t = Math.Max(0, Math.Min(1, (at - a).Dot(u) / Math.Max(1e-9, u.Dot(u)))); return (a + u * t - at).Length; }).Min(); if (off > 8) return $"the point {h.own} lies {off:0} m from the line";
            double road = d.roads.Select(r => { double half = Named(city, r.prefab) / 2; return new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]).Distance(at, out double _) - half; }).Min(), axis = Math.Abs((at - d.aim.at).Dot(new V(h.way.z, -h.way.x))); if (road < 12 || axis < 20 || axis > 90) return $"the point {h.own} lies {road:0} m from the edge of a road and {axis:0} m beside its own";
            double other = points.Where(x => x.own != h.own || x.knob != h.knob).Select(x => (x.at.Flat - at).Length).DefaultIfEmpty(999).Min(); if (other < 16) return $"the point {h.own} lies {other:0} m from another one";
        }
        return null;
    }
    private static double Named(FakeCity city, string prefab) => city.Roads.First(r => r.name == prefab).width;

    /// <summary>A placed one begins as small as it goes, so a check that needs room on both sides asks for a larger one first, and lets go of the size again.</summary>
    private static bool Roomy(Player p, double size) { p.tool.Set("size", size); p.Rest(); p.tool.Set("size", 0); p.Rest(); return p.Good; }

    /// <summary>In a session of 29 December 2026, 82 of 89 shapes turned red at one power line: the game takes no road under it that lies 10 m or more above the ground, and none closer than 7 m to the middle of a pylon.</summary>
    private static string UnderWires()
    {
        const double span = 178.4;
        foreach (string type in new[] { "Stack", "Pinavia", "Three flyovers and a loop", "Cloverstack" }) foreach (double off in new[] { 320.0, 380 })
        {
            var c = new FakeCity { ground = v => 500 }; c.Highway(new V(-2500, 0), new V(2500, 0), 24, 100, "Highway Oneway - 2 lanes"); c.Line(Enumerable.Range(-14, 29).Select(i => new P(new V((i + 0.5) * span, off), 500)).ToArray());
            var p = new Player(c); string bad = null, first = null; p.takes = d => { bad = Under(d, off, span); first = first ?? bad; return bad == null; };
            p.Pick(type); p.See(new V()); p.Over(new V(-120, -4)); p.Run(3); p.Over(new V(0, -4)); p.Rest(20);
            if (!p.Good) return $"{type}, line {off} m aside: {(p.tool.Plan == null ? "nothing" : "red")}, {bad}"; if (first != null) return $"{type}, line {off} m aside: refused first, {first}";
        }
        return null;
    }
    private static string Under(Drawn d, double off, double span)
    {
        foreach (var r in d.roads)
        {
            var c = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); P was = c.At(0);
            for (int i = 1; i <= 32; i++)
            {
                P q = c.At(i / 32.0); if ((was.z - off) * (q.z - off) <= 0 && Math.Max(was.y, q.y) >= 510) return $"{r.track} is {Math.Max(was.y, q.y) - 500:0.0} m high under the line";
                double x = (Math.Round(q.x / span - 0.5) + 0.5) * span; if ((q.Flat - new V(x, off)).Length < 7) return $"{r.track} hits a pylon"; was = q;
            }
        }
        return null;
    }

    /// <summary>Owner, 29 December 2026: "All intersections start at the smallest realistic size as a default", and over level land no place is a reason for another one.</summary>
    private static string Small()
    {
        foreach (var r in Solver.Recipes.Where(r => !r.drawn && Catalog.Of(r.name) != null))
        {
            var p = new Player(Play.Land(0, 1)); p.Pick(r.name); p.See(new V()); p.Over(new V(60, 0)); p.Rest(); if (!p.Good) return r.name + ": red on level land"; double first = p.tool.Plan.across; var icon = Preset.Start(r.name).shape?["settings_used"];
            if (icon != null) foreach (var k in p.tool.Plan.used.Where(k => icon[k.Key] != null && Math.Abs((double)icon[k.Key] - k.Value) > Math.Max(1, k.Value * 0.05))) return $"{r.name}: {k.Key} begins at {k.Value:0.#}, on its icon it is {(double)icon[k.Key]:0.#}"; for (int i = 1; i < 4; i++) { p.Over(new V(60 + 41 * i, -53 * i)); p.Rest(); if (!p.Good || Math.Abs(p.tool.Plan.across - first) > 0.5) return $"{r.name}: {first:0} m at the first place, {p.tool.Plan?.across:0} m at another"; }
            if (Preset.Of(r.name).FirstOrDefault(x => x.Starts && x.type == r.name) is Preset usual && !p.Choice.Is(usual)) return r.name + ": the square that it is isn't marked"; if (p.Trouble().FirstOrDefault() is string t) return r.name + ": " + t;
        }
        return null;
    }

    /// <summary>Owner, 29 December 2026: "large sizes and the fact that the legs tend to just shoot out". Along a highway that is there no road end gets nearer or further, and a mouse a few metres over the middle doesn't turn the interchange around.</summary>
    private static string LegsStay()
    {
        foreach (string type in new[] { "Cloverleaf", "Stack", "Turbine", "Three flyovers and a loop", "Trumpet", "Diamond" })
        {
            var city = Play.Land(0, 1); city.Highway(new V(-1600, 0), new V(1600, 0)); var p = new Player(city); p.Pick(type); p.See(new V()); p.Over(new V(-120, -4)); p.Rest(); if (!p.Good) return type + ": red on a highway"; double size = p.tool.Plan.across;
            Func<Dictionary<string, double>> legs = () => p.tool.Plan.ends.Where(e => e.leg != null).GroupBy(e => e.leg).ToDictionary(g => g.Key, g => (g.First().at.Flat - p.tool.Plan.aim.at).Length); var was = legs();
            for (int i = 1; i < 6; i++)
            {
                p.Over(new V(-120 + 40 * i, i % 2 == 0 ? -4 : 4)); p.Rest(); if (!p.Good) return $"{type}: red after {40 * i} m"; if (Math.Abs(p.tool.Plan.across - size) > 0.5) return $"{type}: {size:0} m, and {p.tool.Plan.across:0} m after {40 * i} m";
                foreach (var e in legs()) if (was.TryGetValue(e.Key, out double far) && Math.Abs(far - e.Value) > 15) return $"{type}: {e.Key} reaches {far:0} m, and {e.Value:0} m after {40 * i} m";
            }
        }
        foreach (var (type, most) in new[] { ("Evenly split Y", 600.0), ("Narrow Y", 760) }) // a T there: 758 and 1020 m, as long as no small shape was looked for
        {
            var city = Play.Land(0, 1); city.Highway(new V(-1600, 0), new V(1600, 0)); var p = new Player(city); p.Pick(type); p.See(new V()); p.Over(new V(-120, -4)); p.Rest(); if (!p.Good) return type + ": red on a highway"; if (p.tool.Plan.across > most) return $"{type}: {p.tool.Plan.across:0} m on a highway";
        }
        return null;
    }

    /// <summary>Owner, 29 December 2026: "A lock on the size really locks it to that size UNLESS the user made input that would require the size to shift."</summary>
    private static string SizeHolds()
    {
        foreach (string type in new[] { "Stack", "Turbine", "Cloverleaf", "Trumpet", "Diamond" }) foreach (bool square in new[] { false, true })
        {
            string of = type + (square ? ", another square" : ""); var p = new Player(Play.Land(9, 3)); p.Pick(type); p.See(new V()); p.Over(new V(60, 0)); p.Rest(); if (!p.Good) return of + ": red before"; if (square) { p.tool.Set("preset", 1); p.Rest(); if (!p.Good) return of + ": the square is red"; }
            string key = p.tool.Plan.key; double size = p.tool.Plan.across; p.tool.Set("size", Math.Round(size)); p.Run(2); if (p.tool.Searching || p.tool.Plan?.key != key) return of + ": closing the lock changes something"; p.Rest();
            Func<string, string> same = what => Math.Abs((p.tool.Plan?.across ?? 0) - size) > 0.5 ? $"{of}, {what}: {size:0} m became {p.tool.Plan?.across:0} m, {(p.Good ? "good" : "red")}. {p.Why}" : !p.Good && (string)Newtonsoft.Json.Linq.JObject.Parse(p.State)["refused"] == null ? of + ", " + what + ": red without a reason" : null;
            for (int i = 1; i < 6; i++) { p.Over(new V(60 + 97 * i, -61 * i)); p.Rest(); if (same("place " + i) is string no) return no; if (!p.Good && !(bool)Newtonsoft.Json.Linq.JObject.Parse(p.State)["sized"]) return of + ": the panel doesn't say that it is the lock"; }
            for (int i = 1; i < 4; i++) { p.tool.Set("rotation", 23 * i); p.Rest(); if (same("turned " + 23 * i) is string no) return no; } p.tool.Set("rotation", 0); p.Over(new V(60, 0)); p.Rest(); p.Click(); p.Rest(); if (!p.tool.Placed) return of + ": not placed"; if (same("placed") is string bad) return bad;
            for (int i = 1; i < 4; i++) { p.tool.Set("rotation", 23 * i); p.Rest(); if (same("placed and turned " + 23 * i) is string no) return no; } p.tool.Set("rotation", 0); p.Rest();
            if (p.Choice.Across == null) return of + ": the lock has opened"; key = p.tool.Plan.key; p.tool.Set("size", 0); p.Run(3); if (p.Choice.Across != null || p.tool.Searching || p.tool.Plan?.key != key) return of + ": opening the lock changes something"; if (p.Trouble().FirstOrDefault() is string t) return of + ": " + t;
        }
        return null;
    }

    /// <summary>A slider that needs another size gets it, and from then on the lock holds that one. A square too. The number that was asked for stays while there is no room for it.</summary>
    private static string SizeFollows()
    {
        var p = new Player(Play.Land(0, 1)); p.Pick("Cloverleaf"); if (!p.Place(new V())) return "not placed"; p.Rest(); double was = p.tool.Plan.across; p.tool.Set("size", Math.Round(was)); p.Rest(); p.tool.Set("fix:loop_radius", 90); p.Rest(); p.Run(5); double now = p.tool.Plan.across;
        if (!p.Good || Math.Abs(p.tool.Plan.used["loop_radius"] - 90) > 0.1 || now < was + 10) return $"larger loops: {was:0} to {now:0} m, loops {p.tool.Plan?.used["loop_radius"]:0}, {(p.Good ? "good" : "red")}"; if (p.Choice.Across is not double held || Math.Abs(held - now) > 0.5) return $"the lock is at {p.Choice.Across} m, the shape at {now:0} m";
        p.tool.Set("rotation", 40); p.Rest(); if (Math.Abs(p.tool.Plan.across - now) > 0.5) return "turned after that, the size changes";
        p.tool.Set("undo", 1); p.Rest(); p.tool.Set("undo", 1); p.Rest(); if (Math.Abs(p.tool.Plan.across - was) > 0.5 || p.Choice.Across is not double back || Math.Abs(back - was) > 1) return $"after Undo {p.tool.Plan.across:0} m, the lock at {p.Choice.Across} m, before {was:0} m";
        p.tool.Set("preset", 1); p.Rest(); p.Run(5); if (p.Choice.Across is not double to || Math.Abs(to - p.tool.Plan.across) > 0.5) return $"after another square the lock is at {p.Choice.Across} m, the shape at {p.tool.Plan?.across:0} m"; if (!p.Choice.Is(Preset.Of("Cloverleaf").ElementAt(1))) return "that square isn't marked";
        // The end of a road is pulled: nothing else gives way for it, so it comes only as far as the locked shape allows. Without the lock it gets there.
        foreach (bool locked in new[] { true, false })
        {
            p = new Player(Play.Land(0, 5)); p.Pick("Cloverleaf"); if (!p.Place(new V())) return "not placed"; p.Rest(); was = p.tool.Plan.across; if (locked) { p.tool.Set("size", Math.Round(was)); p.Rest(); } var ends = p.tool.Plan.ends; var h = ends.First(x => x.own.EndsWith("A_ahead", StringComparison.Ordinal)); V u = h.at.Flat * (1 / h.at.Flat.Length), side = new V(u.z, -u.x);
            foreach (double by in new[] { 60.0, 200, -150 }) { Take(p, h.own, h.at.Flat + side * by); p.Rest(); if (!p.Good) return $"an end pulled by {by}: red"; double off = p.tool.Plan.ends.Where(x => x.own != h.own).Max(e => (e.at.Flat - ends.First(x => x.own == e.own).at.Flat).Length); if (locked && (Math.Abs(p.tool.Plan.across - was) > 4 || off > 6)) return $"locked, an end pulled by {by}: {was:0} m became {p.tool.Plan.across:0} m, another end moved {off:0} m"; if (Environment.GetEnvironmentVariable("SAY") != null) Console.WriteLine($"locked {locked}, by {by}: {p.tool.Plan.across:0} m, another end {off:0} m, itself {(p.tool.Plan.ends.First(x => x.own == h.own).at.Flat - h.at.Flat - side * by).Length:0} m beside the mouse, limit {p.tool.AtLimit}"); }
        }
        return p.Trouble().FirstOrDefault();
    }

    /// <summary>Owner, 28 December 2026: "the shown numbers by the sliders should now be clickable and a user can input a number into it." It is taken as it was typed, locked, and one step for Undo, also right after the same slider was moved.</summary>
    private static string Typed()
    {
        var p = new Player(Play.Land(0, 1)); p.Pick("Cloverleaf"); if (!p.Place(new V())) return "not placed"; p.Rest(); p.tool.Set("fix:loop_radius", 70); p.Rest(); string was = p.Choice.Told(); int steps = p.Get<Steps>("m_Steps").Count;
        p.tool.Set("type:loop_radius", 87.3); p.Rest(); if (!p.Good || Math.Abs(p.tool.Plan.used["loop_radius"] - 87.3) > 0.05 || p.Choice.Locked("loop_radius") != 87.3) return $"asked for 87.3, got {p.tool.Plan?.used["loop_radius"]}"; if (p.tool.Wrong != null) return "red, though it fits"; if (p.Get<Steps>("m_Steps").Count != steps + 1) return "no step of its own for Undo";
        p.tool.Set("undo", 1); p.Rest(); if (p.Choice.Told() != was) return "Undo doesn't bring back how it was";
        foreach (var x in new (string name, double to, Func<double> now)[] { ("angle", 82.5, () => p.Choice.angle), ("gap", 31, () => p.Choice.gap ?? 0), ("lanes", 4, () => p.Choice.LanesAt(p.tool.Target)), ("bend", 0.4, () => p.Choice.bend), ("ramp_slope", 5.3, () => p.Choice.Locked("ramp_slope") ?? 0) }) { p.tool.Set("type:" + x.name, x.to); p.Rest(); if (Math.Abs(x.now() - x.to) > 1e-6 || p.tool.Wrong != null) return $"{x.name}: asked for {x.to}, got {x.now()}, wrong {p.tool.Wrong?.name}"; }
        was = p.Choice.Told(); steps = p.Get<Steps>("m_Steps").Count; string shape = p.tool.Plan.key; foreach (double to in new[] { 5000.0, -3 }) { p.tool.Set("type:loop_radius", to); p.Rest(); var no = p.tool.Wrong; if (no == null || !no.beyond || no.value != to || no.most <= no.least || p.Choice.Told() != was || p.tool.Plan.key != shape || p.Get<Steps>("m_Steps").Count != steps) return $"{to} is taken, or nothing is said"; }
        p.tool.Set("type:loop_radius", double.NaN); p.tool.Set("type:nothing", 5); p.tool.Set("fix:loop_radius", 75); p.Rest(); if (p.tool.Wrong != null) return "still red after another change";
        // The degrees of the rotation: typed, any way round, and an arrow that is held is one step for Undo.
        p.Run(120); steps = p.Get<Steps>("m_Steps").Count; double from = p.Choice.rotation; for (int i = 1; i <= 8; i++) { p.tool.Set("rotation", from + i); p.Run(12); } p.Rest(); if (p.Choice.rotation != Choice.Turn(from + 8) || !p.Good) return $"held, the arrow turns from {from} to {p.Choice.rotation}, {p.Why}"; if (p.Get<Steps>("m_Steps").Count != steps + 1) return "a held arrow is not one step for Undo";
        p.tool.Set("undo", 1); p.Rest(); if (p.Choice.rotation != from) return "Undo doesn't turn it back"; foreach (var x in new[] { (137.0, 137.0), (-10, 350), (400, 40) }) { p.tool.Set("rotation", x.Item1); p.Rest(); if (p.Choice.rotation != x.Item2 || !p.Good) return $"turned to {x.Item1}: {p.Choice.rotation}, {p.Why}"; }
        return p.tool.Wrong != null ? "still red after another change" : p.Trouble().FirstOrDefault();
    }

    private static readonly (string type, (string name, double at)[] locks, string name, double to)[] s_Clash = { ("Stack", new[] { ("clearance", 8.0), ("ramp_slope", 6.0) }, "max_height", 12), ("Turbine", new[] { ("sweep_size", 150.0) }, "ramp_slope", 2), ("Stack", new (string, double)[0], "longest_span", 30) };
    private static void Await(Player p) { double end = UnityEngine.Time.realtimeSinceStartup + 40; for (int calm = 0; calm < 12 && UnityEngine.Time.realtimeSinceStartup < end; calm = p.tool.Blaming || p.tool.Searching || p.tool.Plan != null && !p.tool.Shown || p.Get<bool>("m_Relax") ? 0 : calm + 1) p.Frame(); }

    /// <summary>The last good shape stays, the number is red and the ones in its way are yellow. The nearest number that it names does fit, and so does the asked one once a yellow one is changed.</summary>
    private static string TypedNot()
    {
        int yellow = 0, near = 0; foreach (var x in s_Clash)
        {
            var p = new Player(Play.Land(0, 1)); p.Pick(x.type); if (!p.Place(new V())) return "not placed"; p.Rest(); foreach (var l in x.locks) { p.tool.Set("fix:" + l.name, l.at); p.Rest(); } string of = $"{x.type}, {x.name} {x.to}"; if (!p.Good) return of + ": red before";
            string was = p.Choice.Told(), shape = p.tool.Plan.key; int steps = p.Get<Steps>("m_Steps").Count; p.tool.Set("type:" + x.name, x.to); p.Rest(); Await(p); var no = p.tool.Wrong; if (no == null || no.name != x.name || no.value != x.to || !no.typed || no.why == null) return of + ": nothing says that it doesn't fit";
            if (!p.Good || p.tool.Plan.key != shape || p.Choice.Told() != was || p.Get<Steps>("m_Steps").Count != steps) return of + ": the last shape doesn't stay"; var state = Newtonsoft.Json.Linq.JObject.Parse(p.State); if ((string)state["wrong"]?["name"] != x.name) return of + ": the panel doesn't know"; if (p.Get<Blame>("m_Blame").Roads(x.name)?.Count > 0 != true) return of + ": no stretch on the map";
            var ways = p.tool.InTheWay.ToList(); double? fits = p.tool.Fitting; if (ways.Contains(x.name) || fits == null) return of + ": no number that fits";
            if (fits != no.value) { near++; p.tool.Set("type:" + x.name, fits.Value); p.Rest(); Await(p); if (p.tool.Wrong != null || !p.Good) return $"{of}: {fits} should fit, and doesn't: {p.tool.Wrong?.name} {p.tool.Wrong?.why?.said} {p.Why}"; p.tool.Set("undo", 1); p.Rest(); }
            foreach (string w in ways) { yellow++; var row = Sheet.Find(p.Choice.Shape, w); p.tool.Set("fix:" + w, w == "clearance" || w == "pillar_gap" ? row.least : row.most); p.Rest(); p.tool.Set("type:" + x.name, x.to); p.Rest(); Await(p); if (p.tool.Wrong != null || !p.Good) return $"{of}: {w} is yellow, and changing it doesn't help"; p.tool.Set("undo", 1); p.Rest(); p.tool.Set("undo", 1); p.Rest(); }
            if (p.Trouble().FirstOrDefault() is string t) return of + ": " + t; Console.WriteLine($"      {of}: nearest {fits}, in the way {string.Join(", ", ways)}");
        }
        return yellow == 0 || near == 0 ? $"{yellow} yellow, {near} nearest" : null;
    }

    /// <summary>Owner, 28 December 2026: "the entire interchange got red", "i've never seen this short reason". Whoever refuses it, the solver or the game, at rest or during a pull.</summary>
    private static string RedSays()
    {
        Func<Player, string> says = p => (string)Newtonsoft.Json.Linq.JObject.Parse(p.State)["refused"]; foreach (var x in new[] { ("OverlapExisting", "in_the_way"), ("SteepSlope", "too_steep"), ("Something new", "game_no"), (null, "game_no") }) foreach (bool pull in new[] { false, true })
        {
            InterchangeTool.marks = x.Item1 == null ? new string[0] : new[] { x.Item1 }; string of = $"{x.Item1 ?? "no mark"}{(pull ? ", during a pull" : "")}"; var p = new Player(Play.Land(0, 1)); p.Pick("Cloverleaf"); if (!p.Place(new V())) return "not placed"; p.Rest(); if (says(p) != null) return "a good one says " + says(p);
            if (pull) { p.See(p.tool.Target.at); p.Run(12); var h = p.Points().First(y => y.knob == "loop_radius"); if (!p.Pull(h, h.at.Flat * (12 / h.at.Flat.Length), 0.4, false, false)) return "not caught"; }
            p.tool.takes = () => false; if (!pull) p.tool.Set("fix:loop_radius", 75); if (pull) p.Run(2.5); else { p.Rest(); p.Run(40); } string now = says(p); if (now != x.Item2) return $"{of}: it says {now ?? "nothing"}, not {x.Item2}. {p.Why}"; if (pull) { p.Hold(false); p.Frame(); }
        }
        InterchangeTool.marks = new string[0]; return null;
    }

    /// <summary>The same boxes for a slider, where the red shape stays on the map, and for a pull that stops.</summary>
    private static string OthersNot()
    {
        var p = new Player(Play.Land(0, 1)); p.Pick("Stack"); if (!p.Place(new V())) return "not placed"; p.Rest(); p.tool.Set("fix:clearance", 8); p.Rest(); p.tool.Set("fix:max_height", 12); p.Rest(); Await(p); var no = p.tool.Wrong; if (p.Good || no?.name != "max_height" || no.typed || !p.tool.InTheWay.Contains("clearance")) return $"slider: {p.Good}, {no?.name}, {string.Join(", ", p.tool.InTheWay)}";
        if (!(p.tool.Fitting > 12)) return "slider: no number that fits"; p.tool.Set("fix:max_height", 40); p.Rest(); Await(p); if (p.tool.Wrong != null || p.tool.InTheWay.Count > 0) return "slider: still marked once it fits";
        int met = 0; foreach (string type in new[] { "Turbine", "Cloverleaf", "Stack" }) foreach (double by in new[] { -400.0, 400 })
        {
            p = new Player(Play.Land(0, 1)); p.Pick(type); if (!p.Place(new V())) return "not placed"; foreach (var u in p.tool.Plan.used.ToList()) p.tool.Set("fix:" + u.Key, u.Value); p.Rest(); if (!p.Good) { Console.WriteLine("      red before the pull: " + type); continue; } p.See(p.tool.Target.at); p.Run(12); var h = p.Points().FirstOrDefault(y => y.track != null && y.knob != Pull.kAside && y.knob != RampSolver.Settings.kOuter); if (h.own == null || !p.Pull(h, h.at.Flat * (by / h.at.Flat.Length), 0.4, false, false)) continue;
            p.Run(4.0); Await(p); if (p.tool.Wrong != null) { met++; if (p.tool.Wrong.name != h.knob) return "pull: another number is red"; } Console.WriteLine($"      {type}, {h.knob} {by}: {p.tool.Wrong?.name} {p.tool.Wrong?.value:0}, fits {p.tool.Fitting:0}, in the way {string.Join(", ", p.tool.InTheWay)}, stops {p.tool.Stops}"); p.Hold(false); p.Frame(); p.Rest(); Await(p); if (p.Good && p.tool.Wrong != null) return "pull: still red after letting go";
        }
        return met == 0 ? "no pull came to its end" : p.Trouble().FirstOrDefault();
    }

    /// <summary>The categories of ExtraLib are of a type of their own and carry the data of the game's: the tab was missing in 0.1.0 (28 December 2026). Also where a category of another mod can't be read at all.</summary>
    private static string Tab()
    {
        foreach (string others in new[] { "no other mod", "another mod's category", "a category that can't be read" })
        {
            var system = new PrefabSystem(); PrefabSystem.made.Clear(); var menu = PrefabBase.Create<UIAssetMenuPrefab>("Roads"); system.AddPrefab(menu); Func<string, int, UIAssetCategoryPrefab> tab = (name, at) => { var c = PrefabBase.Create<UIAssetCategoryPrefab>(name); c.m_Menu = menu; c.AddComponent<UIObject>().m_Priority = at; system.AddPrefab(c); return c; };
            if (others != "no other mod") { var c = PrefabBase.Create<OtherCategory>("another mod's"); c.AddComponent<UIObject>().m_Priority = 25; system.AddPrefab(c); }
            var highways = tab("RoadsHighways", 20); tab("RoadsIntersections", 30); tab("RoadsBridges", 40); foreach (string name in new[] { "Highway Oneway - 3 lanes", "Highway Oneway - 1 lane" }) { var road = PrefabBase.Create<RoadPrefab>(name); road.AddComponent<UIObject>().m_Group = highways; system.AddPrefab(road); }
            lock (Stage.log) Stage.log.Clear(); var m = new MenuSystem(); m.Create(); if (others == "a category that can't be read") PrefabSystem.reads = () => throw new InvalidOperationException("not to be read"); try { m.Frame(); m.Frame(); } finally { PrefabSystem.reads = () => { }; }
            var made = PrefabSystem.made.OfType<UIAssetCategoryPrefab>().FirstOrDefault(p => p.name == Catalog.kCategory); string said = string.Join("; ", Stage.log); if (made == null) return $"{others}: no tab: {said}"; int tiles = PrefabSystem.made.OfType<InterchangePrefab>().Count(); if (tiles != Catalog.Tiles.Count + 1) return $"{others}: {tiles} tiles";
            int at = made.TryGet<UIObject>(out var u) ? u.m_Priority : -1; if (at != (others == "a category that can't be read" ? 21 : 30)) return $"{others}: it stands at {at}"; if (said.Contains("WARN") != (others == "a category that can't be read") || !said.Contains("the tab is listed")) return $"{others}: {said}";
        }
        return null;
    }
    private sealed class OtherCategory : UIGroupPrefab { }

    /// <summary>Owner, 28 December 2026: "This was frozen. I pressed low ring preset and got this result.", at 84 degrees with a slope that is set, two long loops and no ring. And "Through the middle" with a middle gap of 80 m was red. Now it fits there, and is grey where no pillar has room.</summary>
    private static string Squares()
    {
        Func<string, string, int> at = (type, name) => Preset.Of(type).ToList().FindIndex(x => x.name == name); Func<Player, string, bool> on = (q, name) => q.tool.Suits(Preset.Of(q.Choice.type.name).First(x => x.name == name));
        Action<Player, bool> wait = (q, fits) => { for (int i = 0; i < 400 && on(q, "Through the middle") != fits; i++) { q.Run(10); System.Threading.Thread.Sleep(50); } }; // they are asked in the background, on the real clock
        var p = new Player(Play.Land(6, 21)); p.tool.Set("advanced", 1); p.Pick("Cloverstack"); p.tool.Set("lanes", 3); p.tool.Set("angle", 83.5); p.tool.Set("highway_slope", 5); if (!p.Place(new V())) return "not placed"; p.Rest(); p.tool.Set("preset", at("Cloverstack", "Low ring")); p.Rest();
        var used = p.tool.Plan.used; if (!p.Good || used["corners"] != 0 || used["flyover_radius"] < 200) return "no ring: " + string.Join(", ", used.Select(x => $"{x.Key} {x.Value:0.#}")); if (!Preset.Of("Cloverstack")[at("Cloverstack", "Low ring")].Fits(p.Choice, p.tool.Target) || !on(p, "Low ring")) return "the ring is grey";
        p = new Player(Play.Land(0, 1)); p.tool.Set("advanced", 1); p.Pick("Stack"); p.tool.Set("lanes", 3); if (!p.Place(new V())) return "not placed"; p.tool.Set("gap", 80); p.Rest(); p.tool.Set("preset", at("Stack", "Through the middle")); p.Rest(); if (!p.Good || p.tool.Plan.used["swing"] != 0) return "red with a gap of 80 m"; p.tool.Set("preset", 0); p.Rest(); p.tool.Set("gap", 30); p.Rest(); wait(p, false); if (on(p, "Through the middle")) return "not grey with a gap of 30 m"; if (!on(p, "Usual") || !on(p, "Wide ring")) return "others are grey as well";
        string was = p.tool.Plan.key; p.tool.Set("preset", at("Stack", "Through the middle")); p.Rest(); if (p.tool.Plan.key != was) return "a click at a grey one does something";
        p.tool.Set("gap", 40); p.Rest(); wait(p, true); if (!on(p, "Through the middle")) return "grey with a gap of 40 m"; p.tool.Set("preset", at("Stack", "Through the middle")); p.Rest(); return p.Good && p.tool.Plan.used["swing"] == 0 ? null : "not through the middle";
    }

    /// <summary>The second point of a loop or flyover came only with the first drag (owner, 27 December 2026). What a ramp shows before it and after it is the same, on every ramp that can be pulled.</summary>
    private static string Both()
    {
        Func<Player, Dictionary<string, string>> points = p => p.tool.Plan.Points().Where(h => h.track != null && p.tool.Plan.can.Contains(h.track)).GroupBy(h => h.track).ToDictionary(g => g.Key, g => string.Join(" ", g.Select(h => h.knob).OrderBy(x => x, StringComparer.Ordinal)));
        int pulled = 0, kind = 0; string near = ""; foreach (string type in Solver.Recipes.Where(r => !r.drawn && Catalog.Of(r.name) != null).Select(r => r.name))
        {
            var p = new Player(Play.Land(0, 1)); p.Pick(type); if (!p.Place(new V(0, 0))) continue; var before = points(p);
            foreach (string ramp in p.tool.Plan.can.Where(t => p.tool.Plan.roads.Where(r => r.track == t).Sum(r => (r.curve[3].Flat - r.curve[0].Flat).Length) > 130)) if (!before.TryGetValue(ramp, out string has) || !has.Contains(Pull.kAside)) return $"{type}, {ramp}: only {has}";
            foreach (var hold in p.Points().Where(x => x.knob == Pull.kAside)) foreach (var o in p.Points().Where(x => x.own != hold.own && x.track == hold.track)) if ((o.at.Flat - hold.at.Flat).Length < 24) near += $"; {type}, {hold.track}: {(o.at.Flat - hold.at.Flat).Length:0} m to {o.knob}";
            if (!p.Points().Any(x => x.knob == Pull.kAside)) continue; string was = p.tool.Plan.key; p.See(p.Points().First(x => x.knob == Pull.kAside).at.Flat); p.Over(p.Points().First(x => x.knob == Pull.kAside).at.Flat); p.Run(12); p.Rest(); if (p.tool.Plan?.key != was) return $"{type}: pointing at a point changes the shape";
            var h = p.Points().FirstOrDefault(x => x.knob == Pull.kAside && !x.track.StartsWith("right", StringComparison.Ordinal)); if (h.own == null) continue; p.See(h.at.Flat); p.Run(12); h = p.Points().First(x => x.own == h.own); V away = h.at.Flat * (1 / Math.Max(1, h.at.Flat.Length));
            bool did = p.Pull(h, away * 25, 0.6); p.Rest(); if (!did) continue; if (!p.Good) continue; pulled++; var after = points(p);
            // Without Shift all of its kind go along, and by as much.
            if (p.tool.Plan.pulls.TryGetValue(h.track, out var mine) && Math.Abs(mine.aside) > 4) foreach (var x in Alike.Of(p.tool.Plan, h.track)) if (!p.tool.Plan.pulls.TryGetValue(x.ramp, out var its) || Math.Abs(Math.Abs(its.aside) - Math.Abs(mine.aside)) > 0.5) return $"{type}: {h.track} is pulled {mine.aside:0.0} m aside, {x.ramp} {(its == null ? 0 : its.aside):0.0} m"; else kind++;
            if (after.TryGetValue(h.track, out string now) && now != before[h.track]) return $"{type}, {h.track}: {before[h.track]} before the drag, {now} after it";
        }
        if (near != "") return "too near" + near; return pulled < 8 || kind < 12 ? $"only {pulled} pulls, {kind} ramps that go along" : null;
    }

    /// <summary>At the open end of a two-way highway nothing fits, and the game draws what came nearest like any other. On the highway itself the same type is built, and nothing is red.</summary>
    private static string Barred()
    {
        int met = 0; foreach (string type in new[] { "Cloverleaf", "Stack", "Diamond" }) foreach (bool open in new[] { true, false })
        {
            var city = Play.Land(0, 1); if (open) city.Road("Highway Twoway - 2 lanes", Enumerable.Range(0, 21).Select(i => new P(new V(i * 100 - 2000, 0), 500)).ToArray()); else city.Highway(new V(-2000, 0), new V(2000, 0), 24, 40); var p = new Player(city); p.tool.takes = () => true; p.Pick(type); p.See(new V()); p.Over(new V(-60, 0)); p.Run(3); p.Over(new V(open ? -4 : 0, 0)); p.Rest(); p.Run(10); if (p.tool.Plan == null) { if (open) continue; return $"{type}: nothing is shown. {p.Why}"; }
            int before = Game.Rendering.OverlayRenderSystem.Buffer.red; p.Run(5); bool red = Game.Rendering.OverlayRenderSystem.Buffer.red > before; if (red == p.tool.Buildable) return $"{type}{(open ? " at the open end" : "")}: {(red ? "red" : "not red")}, and it can{(p.tool.Buildable ? "" : "'t")} be built. {p.Why}"; if (red) met++;
            if (!red) continue; p.tool.takes = () => false; p.Run(5); before = Game.Rendering.OverlayRenderSystem.Buffer.red; p.Run(5); if (Game.Rendering.OverlayRenderSystem.Buffer.red > before) return $"{type}: red twice, the game marks it already";
        }
        return met == 0 ? "never came to it" : null;
    }

    /// <summary>The interface is hidden (§) while one follows the mouse, while one stands, and in the middle of a search. Clicks, keys and the mouse do nothing then, the panel is gone, the preview stays, and all goes on afterwards.</summary>
    private static string HiddenStays()
    {
        const Game.Common.RaycastFlags off = Game.Common.RaycastFlags.FreeCameraDisable; var p = new Player(Play.Land(6, 5)); p.Pick("Cloverleaf"); var at = new V(); p.See(at); p.Over(at + new V(60, 0)); p.Run(3); p.Over(at); if (!p.Rest() || !p.tool.Shown) return "no preview: " + p.Why;
        Func<bool, string> hide = placed =>
        {
            var was = p.tool.Plan; string told = p.Choice.Told(); int steps = p.Get<Steps>("m_Steps").Count; p.tool.m_ToolRaycastSystem.raycastFlags |= off; p.Frame(); p.Over(at + new V(150, 120)); p.Run(20); p.Click(); OptionsPage.FreezePressed = true; p.Frame(); p.tool.secondaryApplyAction.pressed = true; p.Frame(); p.tool.secondaryApplyAction.pressed = false; p.Run(20);
            string state = ((Colossal.UI.Binding.ValueBinding<string>)typeof(PanelSystem).GetField("m_State", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(p.panel)).value; if (state != "{}") return "hidden: the panel still shows";
            if (p.tool.Placed != placed || p.tool.Plan != was || !p.tool.Shown || p.Choice.Told() != told || p.Get<Steps>("m_Steps").Count != steps) return $"hidden: something changed, placed {p.tool.Placed}, shown {p.tool.Shown}"; p.Over(at); p.tool.m_ToolRaycastSystem.raycastFlags &= ~off; p.Rest(); return p.tool.Placed == placed && p.tool.Shown && p.tool.Plan.key == was.key && p.Choice.Told() == told ? null : "back: not as it was";
        };
        string said = hide(false); if (said != null) return "following the mouse, " + said; p.Click(); p.Rest(); if (!p.tool.Placed) return "a click doesn't place it afterwards"; string first = p.Choice.Told(); if ((said = hide(true)) != null) return "placed, " + said;
        p.tool.Set("fix:loop_radius", 90); p.Frame(); p.tool.m_ToolRaycastSystem.raycastFlags |= off; if (!p.Rest() || !p.tool.Shown || Math.Abs(p.tool.Plan.used["loop_radius"] - 90) > 0.05) return "a search doesn't come to its end while hidden: " + p.Why; p.tool.m_ToolRaycastSystem.raycastFlags &= ~off; p.Frame(); if ((said = hide(true)) != null) return "after a slider, " + said;
        p.tool.Set("undo", 1); p.Rest(); return p.tool.Placed && p.Choice.Told() == first ? null : "Undo doesn't take back the step before";
    }

    /// <summary>Owner, 29 December 2026: "the UI has to stop hiding the white parametric nodes". They show wherever the pointer is, also on a panel, and while the next plan is searched for. One that is taken meanwhile is pulled as soon as the plan is there.</summary>
    private static string PointsStay()
    {
        int waits = 0, early = 0; foreach (var x in new[] { ("Cloverleaf", "loop_radius", 75.0), ("Diamond", "gap", 40), ("Turbine", "gap", 40), ("Trumpet", "loop_radius", 70) })
        {
            var p = new Player(Play.Land(0, 1)); p.Pick(x.Item1); if (!p.Place(new V())) return x.Item1 + ": not placed, " + p.Why;
            Func<string> seen = () => { Game.Rendering.OverlayRenderSystem.Buffer.points = 0; p.Frame(); int n = Game.Rendering.OverlayRenderSystem.Buffer.points, all = p.Points().Count; return all < 5 || n != all ? $"{n} of {all} points show" : null; };
            foreach (var at in new V?[] { new V(), new V(900, 700), null, p.Points()[0].at.Flat }) { if (at == null) p.tool.ray = null; else p.Over(at.Value); for (int i = 0; i < 40; i++) if (seen() is string bad) return $"{x.Item1}, pointer {(at == null ? "on a panel" : "on the map")}: {bad}"; }
            foreach (bool panel in new[] { true, false }) foreach (string how in new[] { "fix:" + x.Item2, "undo" })
            {
                if (panel) p.tool.ray = null; else p.Over(new V(20, 20)); p.tool.Set(how, how == "undo" ? 1 : x.Item3); int calm = 0; for (int i = 0; i < 3000 && calm < 12; i++) { bool on = !p.tool.Fresh; if (seen() is string bad) return $"{x.Item1}, {how}, picture {i}: {bad}"; if (on || !p.tool.Fresh || p.tool.Plan == null) waits++; calm = p.Searching ? 0 : calm + 1; }
            }
            // A point that is taken while there is no plan yet.
            p.Rest(); var h = p.Points().First(y => y.knob == Settings.kStub); p.Point(p.Stands(h)); p.Run(12); p.Point(p.Stands(h)); p.tool.Set("fix:" + x.Item2, x.Item3); p.Hold(true); p.Frame(); if (p.Get<Drawn.Handle?>("m_Early") != null) early++;
            for (int i = 0; i < 3000 && p.Get<Drawn.Handle?>("m_Dragged") == null; i++) p.Frame(); var took = p.Get<Drawn.Handle?>("m_Dragged"); if (took == null || took.Value.own != h.own) return $"{x.Item1}: the end taken during a search is not pulled, but {took?.own ?? "nothing"}"; string was = p.tool.Plan?.key; p.Run(20); p.Hold(false); p.Rest(); if (p.Get<Drawn.Handle?>("m_Dragged") != null || p.tool.Plan == null) return x.Item1 + ": still held, or gone, after letting go";
        }
        return waits < 8 || early < 2 ? $"too little was tried: {waits} pictures without a plan, {early} points taken early" : null;
    }

    /// <summary>A right click, Page Up or the freeze key while a point was held took the place of that pull in what Undo knows (review of 0.2.0, findings 5 and 6). So did the freeze key while the right button turned.</summary>
    private static string OneAtATime()
    {
        Action<Player, bool> right = (p, down) => { p.tool.secondaryApplyAction.pressed = down; p.Frame(); };
        Action<Player> freeze = p => { OptionsPage.FreezePressed = true; p.Frame(); };
        var others = new (string name, Action<Player> act)[] { ("a right click", p => { right(p, true); right(p, false); }), ("a turn", p => { right(p, true); var m = Game.Input.InputManager.instance.mousePosition; p.Point(new V(m.x + 60, m.y)); p.Run(3); right(p, false); }), ("Page Up", p => p.tool.Set("elevation", 1)), ("the freeze key", freeze), ("a slider", p => p.tool.Set("fix:entry_lane", 170)) };
        foreach (bool shift in new[] { false, true }) foreach (var o in others)
        {
            var p = new Player(Play.Land(0, 1)); p.Pick("Cloverleaf"); if (!p.Place(new V(0, 0))) return "not placed"; string was = p.Choice.Told(); int steps = p.Get<Steps>("m_Steps").Count; p.See(p.tool.Target.at); p.Run(12); var h = p.Points().First(x => x.knob == "loop_radius"); V away = h.at.Flat * (1 / h.at.Flat.Length);
            if (!p.Pull(h, away * 12, 0.4, shift, false)) return "not caught"; o.act(p); p.Run(3); p.Hold(false); p.Frame(); p.Keys(false, false); p.Rest(); string what = o.name + (shift ? " during a pull with Shift" : " during a pull");
            if (p.Get<Steps>("m_Steps").Count != steps + 1 || !p.tool.Placed) return $"{what}: {p.Get<Steps>("m_Steps").Count - steps} steps"; if (p.Choice.Told() == was) return what + ": the pull is lost"; p.tool.Set("undo", 1); p.Rest(); if (p.Choice.Told() != was) return what + ": Undo doesn't bring back how it was"; if (!p.Good) return what + ": red after Undo";
        }
        foreach (var o in others.Skip(2))
        {
            var p = new Player(Play.Land(0, 1)); p.Pick("Stack"); if (!p.Place(new V(0, 0))) return "not placed"; string was = p.Choice.Told(); double from = p.Choice.rotation; p.Over(p.tool.Target.at + new V(400, 300)); p.Frame(); right(p, true); var m = Game.Input.InputManager.instance.mousePosition; p.Point(new V(m.x + 60, m.y)); p.Run(3); o.act(p); p.Run(3); right(p, false); p.Rest();
            if (!p.tool.Placed || p.Choice.rotation == from) return o.name + " during a turn: the turn is lost"; p.tool.Set("undo", 1); p.Rest(); if (p.Choice.Told() != was) return o.name + " during a turn: Undo doesn't bring back how it was";
        }
        return null;
    }

    /// <summary>Outward the solver answers with the place that the ramp has already, and nothing told the player why it stood still (review of 0.2.0, finding 4).</summary>
    private static string Says()
    {
        foreach (double far in new[] { 30.0, -30, 3 })
        {
            var p = new Player(Play.Land(0, 5)); p.Pick("Turbine"); if (!p.Place(new V(0, 0))) return "not placed"; p.See(p.tool.Target.at); p.Run(12); var h = p.Points().First(x => x.knob == RampSolver.Settings.kOuter); V away = h.pull ?? h.at.Flat * (1 / h.at.Flat.Length);
            if (!p.Pull(h, away * far, 0.4, true, false)) return "not caught"; p.Run(1.5); bool said = p.tool.Stopped; p.Hold(false); p.Frame(); p.Keys(false, false); if (said != Math.Abs(far) > 5) return $"{far} m: {(said ? "says that there is no room" : "says nothing")}"; if (p.tool.Stopped) return "still says so after letting go";
        }
        return null;
    }

    /// <summary>
    /// After "Reset all" a ramp that was pulled with Shift still stood out, and the shape was not the one of a new interchange (third review of 0.2.0). After a change of lanes the panel said 3 again, and the map kept the 4.
    /// Every other round the tool has forgotten the shapes that stood here, so the search has to find it.
    /// </summary>
    private static string Resets()
    {
        foreach (string type in new[] { "Cloverleaf", "Stack" }) foreach (int round in new[] { 0, 1, 2, 3 })
        {
            var p = new Player(Play.Land(0, 5)); p.Pick(type); if (!p.Place(new V(0, 0))) return "not placed"; p.Rest();
            Func<List<Drawn.Handle>> all = () => { p.See(p.tool.Target.at); p.Run(12); return p.Points().Where(h => h.knob == RampSolver.Settings.kOuter).OrderBy(h => h.own, StringComparer.Ordinal).ToList(); };
            Func<string> shape = () => string.Join(", ", p.tool.Plan.used.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => $"{x.Key} {x.Value:0.#}").Concat(all().Select(h => $"{h.own} {h.value:0.#}")).Concat(p.tool.Plan.roads.Select(r => r.prefab).Distinct().OrderBy(x => x, StringComparer.Ordinal)));
            // The mouse holds still until the ramp has followed it, however busy the computer is: a pull that is let go before that stays where it had come to, and then there is no difference to take back. Inward there is room for 15 m on a Stack; on a Cloverleaf the ramp needs to go 40 m, between there and 4 m nothing fits beside the loop.
            string fresh = shape(); if (!Roomy(p, type == "Stack" ? 875 : 937)) return type + ": red once it is larger"; var one = all()[0]; double to = round < 2 ? 30 : type == "Stack" ? -15 : -40, end = UnityEngine.Time.realtimeSinceStartup + 20; Func<double> gone = () => p.Points().Where(h => h.own == one.own && h.knob == one.knob).Select(h => Math.Abs(h.value - one.value)).FirstOrDefault();
            if (!p.Pull(one, (one.pull ?? one.at.Flat * (1 / one.at.Flat.Length)) * to, 0.5, true, false)) return "not caught"; while (gone() < 8 && UnityEngine.Time.realtimeSinceStartup < end) p.Frame();
            p.Hold(false); p.Frame(); p.Keys(false, false); p.Rest(); if (gone() < 8) return $"{type}: {one.own} doesn't follow a pull of {to} m with Shift";
            var other = all()[1]; p.Pull(other, (other.pull ?? other.at.Flat * (1 / other.at.Flat.Length)) * 25, 0.5, false); p.Rest(); if (all().Max(h => h.value) - all().Min(h => h.value) < 5) return type + ": the ramps are alike before the reset";
            if (round > 1) { p.tool.Set("lanes", 4); p.Rest(); if (shape() == fresh) return "no other lanes"; } if (round % 2 == 1) p.Put("m_Known", new Known());
            p.tool.Set("reset", 1); p.Rest(); if (!p.Good || shape() != fresh) return $"{type}, round {round}: new {fresh}\n   reset {shape()}";
        }
        return null;
    }

    /// <summary>A Turbine's right turn that was pulled out by 60 m went 79 to 94 m, and the three that nobody touched went 104 to 112 m (second review of 0.2.0).</summary>
    private static string StandsOut()
    {
        foreach (var x in new[] { ("Turbine", RampSolver.Settings.kOuter, 60.0), ("Turbine", RampSolver.Settings.kOuter, 100), ("Turbine", "sweep_size", 60), ("Turbine", "sweep_size", -60), ("Stack", RampSolver.Settings.kOuter, 60) }) foreach (int which in new[] { 0, 1 })
        {
            var p = new Player(Play.Land(0, 5)); p.Pick(x.Item1); if (!p.Place(new V(0, 0))) return "not placed"; Func<List<Drawn.Handle>> all = () => { p.See(p.tool.Target.at); p.Run(12); return p.Points().Where(h => h.knob == x.Item2).OrderBy(h => h.own, StringComparer.Ordinal).ToList(); };
            var was = all(); var one = was[which]; V away = one.pull ?? one.at.Flat * (1 / one.at.Flat.Length); 
            // A flyover has room to follow, so the mouse holds still until it has: let go before that on a busy computer, it may move nothing. A right turn has hardly any room, and may stay where it is.
            double begun = UnityEngine.Time.realtimeSinceStartup; Func<double> gone = () => p.Points().Where(h => h.own == one.own && h.knob == one.knob).Select(h => Math.Sign(x.Item3) * (h.value - one.value)).FirstOrDefault();
            if (!p.Pull(one, away * x.Item3, 0.5, true, false)) return "not caught"; while (x.Item2 != RampSolver.Settings.kOuter && gone() < 8 && UnityEngine.Time.realtimeSinceStartup < begun + 20) p.Frame(); double held = UnityEngine.Time.realtimeSinceStartup - begun; p.Hold(false); p.Frame(); p.Keys(false, false); p.Rest(); if (!p.Good) return $"{x.Item1}, {one.own} by {x.Item3}: red"; var now = all().ToDictionary(h => h.own, h => h.value); double way = Math.Sign(x.Item3), own = way * (now[one.own] - one.value);
            foreach (var h in was) if (h.own != one.own && way * (now[h.own] - h.value) > Math.Max(1, own)) return $"{x.Item1}, {one.own} by {x.Item3} m: it goes {own:0.0} and {h.own} {way * (now[h.own] - h.value):0.0}"; if (own < -1 || x.Item2 != RampSolver.Settings.kOuter && own < 8) return $"{x.Item1}, {one.own} by {x.Item3} m: it goes {own:0.0}, held for {held:0.0} s";
        }
        return null;
    }

    /// <summary>Larger loops push the outer ramps out, and the one with a size of its own stayed behind (second review of 0.2.0). Also when "Auto change all" is on, and with the slider of the loops. The slider of the pushed size begins at where they lie.</summary>
    /// <summary>A pull with Shift that holds still until the ramp has followed for the most part: on a busy computer it moves nothing otherwise, and then there is no difference to keep.</summary>
    private static bool Held(Player p, Drawn.Handle h, V by, double seconds, double least = 15)
    {
        if (!p.Pull(h, by, seconds, true, false)) return false; double end = UnityEngine.Time.realtimeSinceStartup + 20; Func<double> gone = () => p.Points().Where(x => x.own == h.own && x.knob == h.knob).Select(x => Math.Abs(x.value - h.value)).FirstOrDefault();
        while (gone() < least && UnityEngine.Time.realtimeSinceStartup < end) p.Frame(); p.Hold(false); p.Frame(); p.Keys(false, false); p.Rest(); return true;
    }
    private static string Along()
    {
        foreach (int how in new[] { 0, 1, 2 })
        {
            var p = new Player(Play.Land(0, 5)); p.Pick("Cloverleaf"); if (!p.Place(new V(0, 0))) return "not placed"; Func<string, List<Drawn.Handle>> all = knob => { p.See(p.tool.Target.at); p.Run(12); return p.Points().Where(h => h.knob == knob).OrderBy(h => h.own, StringComparer.Ordinal).ToList(); };
            Func<Drawn.Handle, V> away = h => h.pull ?? h.at.Flat * (1 / h.at.Flat.Length); var outer = all(RampSolver.Settings.kOuter); if (!Held(p, outer[1], away(outer[1]) * 30, 0.4)) return "not caught"; outer = all(RampSolver.Settings.kOuter); double apart = outer[1].value - outer[0].value, before = outer[0].value; if (apart < 10) return "no difference with Shift";
            if (how == 1) { p.tool.Set("auto", 1); p.Rest(); outer = all(RampSolver.Settings.kOuter); apart = outer[1].value - outer[0].value; } /* that alone lays everything anew */ string what = how == 0 ? "a pull" : how == 1 ? "a pull with Auto change all" : "a slider"; if (how == 2) { p.tool.Set("fix:loop_radius", 90); p.Rest(); } else for (int tr = 0; tr < 4; tr++) { /* on a busy computer a whole pull may be refused, and all stays as it was: once more then */ if (tr > 0 && (how == 1 || all(RampSolver.Settings.kOuter)[0].value - before >= 5 || Math.Abs(all(RampSolver.Settings.kOuter)[1].value - all(RampSolver.Settings.kOuter)[0].value - apart) > 2)) break; var loop = all("loop_radius")[0]; 
                // Held still until the loop has followed: on a busy computer it stops short otherwise, and then it pushes nothing.
                double end = UnityEngine.Time.realtimeSinceStartup + 20; Func<double> gone = () => p.Points().Where(h => h.own == loop.own && h.knob == loop.knob).Select(h => h.value - loop.value).FirstOrDefault();
                if (!p.Pull(loop, away(loop) * 40, 0.5, false, false)) return "loop not caught"; while (gone() < 15 && UnityEngine.Time.realtimeSinceStartup < end) p.Frame(); p.Hold(false); p.Frame(); p.Keys(false, false); p.Rest();
            }
            outer = all(RampSolver.Settings.kOuter); if (!p.Good) return what + ": red"; if (how != 1 && outer[0].value - before < 5) return what + ": the loops don't push the outer ramps"; if (Math.Abs(outer[1].value - outer[0].value - apart) > 2) return $"{what}: the difference goes from {apart:0.0} to {outer[1].value - outer[0].value:0.0}"; p.tool.Set("undo", 1); p.Rest(); outer = all(RampSolver.Settings.kOuter); if (Math.Abs(outer[1].value - outer[0].value - apart) > 2) return $"{what}, taken back: the difference is {outer[1].value - outer[0].value:0.0}, not {apart:0.0}";
        }
        {
            var p = new Player(Play.Land(0, 5)); p.Pick("Partial cloverleaf A"); if (!p.Place(new V(0, 0))) return "not placed"; Func<string, List<Drawn.Handle>> all = knob => { p.See(p.tool.Target.at); p.Run(12); return p.Points().Where(h => h.knob == knob).OrderBy(h => h.own, StringComparer.Ordinal).ToList(); };
            Func<Drawn.Handle, V> away = h => h.pull ?? h.at.Flat * (1 / h.at.Flat.Length); var reach = all("reach"); if (!Held(p, reach[1], away(reach[1]) * 25, 0.4)) return "not caught"; var loop = all("loop_radius")[0]; if (!p.Pull(loop, away(loop) * 20, 0.5)) return "loop not caught"; p.Rest();
            reach = all("reach"); double apart = reach[1].value - reach[0].value; if (Math.Abs(apart) < 5) return "no difference with Shift"; p.tool.Set("fix:reach", Math.Round(reach[0].value / 10) * 10 + 30); p.Rest(); reach = all("reach"); if (Math.Abs(reach[1].value - reach[0].value - apart) > 2) return $"the slider after a push: the difference goes from {apart:0.0} to {reach[1].value - reach[0].value:0.0}";
        }
        return null;
    }

    /// <summary>A Cloverleaf's right turn that was pulled inside its loop with Shift jumped outside when another one was pulled, and after a pull of a loop it lay further out than the others (third review of 0.2.0: 196 against 235 m became 279 against 258 m).</summary>
    private static string Lasts()
    {
        foreach (double first in new[] { -60.0, -40, 40 })
        {
            var p = new Player(Play.Land(0, 5)); p.Pick("Cloverleaf"); if (!p.Place(new V(0, 0))) return "not placed"; Func<string, List<Drawn.Handle>> all = knob => { p.See(p.tool.Target.at); p.Run(12); return p.Points().Where(h => h.knob == knob).OrderBy(h => h.own, StringComparer.Ordinal).ToList(); };
            Func<Drawn.Handle, double, bool, bool> pull = (h, by, one) => { bool caught = p.Pull(h, (h.pull ?? h.at.Flat * (1 / h.at.Flat.Length)) * by, 0.5, one); p.Rest(); return caught; }; Func<double> apart = () => { var o = all(RampSolver.Settings.kOuter); return o[0].value - o[1].value; };
            var ramp = all(RampSolver.Settings.kOuter)[0]; double end = UnityEngine.Time.realtimeSinceStartup + 20; Func<double> gone = () => p.Points().Where(h => h.own == ramp.own && h.knob == ramp.knob).Select(h => Math.Abs(h.value - ramp.value)).FirstOrDefault();
            // The mouse holds still until the ramp has followed: let go before that, a pull may move nothing, and then there is no difference to keep.
            if (!p.Pull(ramp, (ramp.pull ?? ramp.at.Flat * (1 / ramp.at.Flat.Length)) * first, 0.5, true, false)) return "not caught"; while (gone() < 8 && UnityEngine.Time.realtimeSinceStartup < end) p.Frame(); p.Hold(false); p.Frame(); p.Keys(false, false); p.Rest();
            double was = apart(); if (was * first <= 0 || Math.Abs(was) < 3) return $"{first}: no difference with Shift"; string so = $"Shift by {first}: apart {was:0.0}";
            foreach (var (knob, which, by) in new[] { (RampSolver.Settings.kOuter, 1, 20.0), ("loop_radius", 0, 25), ("loop_radius", 0, -20), ("loop_radius", 0, 15) })
            {
                if (!pull(all(knob)[which], by, false)) return $"{knob}: not caught"; if (!p.Good) return $"{so}, {knob}: red"; double now = apart(); so += $", {knob} by {by} {now:0.0}"; var o = all(RampSolver.Settings.kOuter); if (Math.Abs(o[1].value - o[2].value) > 1 || Math.Abs(o[1].value - o[3].value) > 1) return so + ": the others are no longer alike";
                // One that runs inside its loop may stay behind where it has no room further out. It never comes closer to the others.
                if (now * was < 0 || Math.Abs(now) < Math.Abs(was) - 2) return so;
            }
        }
        return null;
    }

    /// <summary>The ramp around a Trumpet's loop, and the outer ramps of a partial cloverleaf, went along with every change of the loop, though nothing was in the way (owner, 28 December 2026: "pushing shouldn't occur untill they are about to collide basically").</summary>
    private static string Room()
    {
        foreach (var x in new[] { ("Trumpet", "around"), ("Trumpet, other way round", "around"), ("Partial cloverleaf A", "off A+"), ("Folded diamond", "on A+") }) foreach (bool slider in new[] { false, true })
        {
            var p = new Player(Play.Land(0, 5)); p.Pick(x.Item1); if (!p.Place(new V(0, 0))) return "not placed"; string what = x.Item1 + (slider ? ", slider" : ", pull"); Func<List<V>> lies = () => p.tool.Plan.roads.Where(r => r.track == x.Item2).SelectMany(r => Enumerable.Range(0, 41).Select(i => { double b = i / 40.0, a = 1 - b; return r.curve[0].Flat * (a * a * a) + r.curve[1].Flat * (3 * a * a * b) + r.curve[2].Flat * (3 * a * b * b) + r.curve[3].Flat * (b * b * b); })).ToList();
            Func<double, string> to = by => { if (slider) p.tool.Set("fix:loop_radius", Math.Round(p.tool.Plan.used["loop_radius"] + by * 0.6)); else { p.See(p.tool.Target.at); p.Run(12); var h = p.Points().First(y => y.knob == "loop_radius"); if (!p.Pull(h, (h.pull ?? h.at.Flat * (1 / h.at.Flat.Length)) * by, 0.5)) return "not caught"; } p.Rest(); return p.Good ? null : "red"; };
            if (!Roomy(p, x.Item1.StartsWith("Trumpet") ? 584 : x.Item1 == "Folded diamond" ? 445 : 836)) return what + ": red once it is larger"; var was = lies(); double loop = p.tool.Plan.used["loop_radius"]; foreach (double by in new[] { -25.0, 12 })
            {
                string bad = to(by); if (bad != null) return $"{what} by {by}: {bad}"; double now = p.tool.Plan.used["loop_radius"]; if ((now - loop) * Math.Sign(by) < 2) return $"{what} by {by}: the loop stays"; loop = now; var here = lies(); double far = here.Skip(here.Count / 5).Take(here.Count * 3 / 5).Max(v => was.Min(o => (o - v).Length)); if (far > 4) return $"{what} by {by}: {x.Item2} goes {far:0.0} m though it has room (" + string.Join(" ", p.tool.Plan.used.Concat(p.tool.Plan.ramps).Select(u => $"{u.Key} {u.Value:0.#}")) + ")";
            }
        }
        return null;
    }

    /// <summary>The slider moved all others and left the ramp behind, so the difference faded or turned around (review of 0.2.0, finding 7).</summary>
    private static string Keeps()
    {
        foreach (var x in new[] { ("Cloverleaf", "loop_radius", 12.0, 6.0), ("Turbine", "sweep_size", -30.0, 25.0), ("Stack", "flyover_radius", 20.0, 30.0) })
        {
            var p = new Player(Play.Land(0, 5)); p.Pick(x.Item1); if (!p.Place(new V(0, 0))) return "not placed"; p.See(p.tool.Target.at); p.Run(12); var h = p.Points().First(y => y.knob == x.Item2); V away = h.pull ?? h.at.Flat * (1 / h.at.Flat.Length); if (!Held(p, h, away * x.Item3, 0.4, 8)) return "not caught"; /* this is about the slider, not about a quick pull on a busy computer */
            Func<double[]> now = () => p.Choice.Fixed(h.own, out double own) && p.tool.Plan != null && p.tool.Plan.used.TryGetValue(x.Item2, out double all) ? new[] { all, own - all } : null; var was = now(); if (was == null || Math.Abs(was[1]) < 2) return x.Item1 + ": no difference with Shift"; if (was[0] + was[1] + x.Item4 > Sheet.Find(p.Choice.Shape, x.Item2).most) return $"{x.Item1}: pulled so far, to {was[0] + was[1]:0.0}, that the slider has no room for {x.Item4}";
            foreach (double by in new[] { x.Item4, x.Item4 / 2, 0 }) { p.tool.Set("fix:" + x.Item2, was[0] + by); p.Rest(); var to = now(); if (to == null || !p.Good) return $"{x.Item1}, slider by {by}: nothing fits"; if (p.tool.Ended != null) return $"{x.Item1}, slider by {by}: says that a ramp is at its limit"; if (Math.Abs(to[0] - was[0] - by) > 1) return $"{x.Item1}: the slider stops at {to[0]:0.0}, not {was[0] + by:0.0}"; if (Math.Abs(to[1] - was[1]) > 0.6) return $"{x.Item1}, slider by {by}: the difference is {to[1]:0.0}, not {was[1]:0.0}"; }
            p.tool.Set("fix:" + x.Item2, 1e6); var end = now(); var row = Sheet.Find(p.Choice.Shape, x.Item2); p.Choice.Fixed(x.Item2, out double set); p.Choice.Fixed(h.own, out double one); if (Math.Max(set, one) > row.most + 0.01 || Math.Abs(one - set - was[1]) > 1) return $"{x.Item1}: at the end of the slider {set:0.0} and {one:0.0}";
            // A slider that stands still has to say why (coordinator, 27 December 2026), until the next change.
            if (p.tool.Ended != (one > set + 1 ? "RAMP_LIMIT" : null)) return $"{x.Item1}: at the end of the slider it says {p.tool.Ended ?? "nothing"}"; if (one > set + 1) { p.Run(8); if (!((Colossal.UI.Binding.ValueBinding<string>)typeof(PanelSystem).GetField("m_State", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(p.panel)).value.Contains("\"ended\":\"RAMP_LIMIT\"")) return "the panel doesn't get it"; p.tool.Set("undo", 1); if (p.tool.Ended != null) return "still says so after Undo"; }
        }
        return null;
    }

    /// <summary>With the real tool a Turbine's flyover did not move with Shift at all, in any of these pulls (review of 0.2.0, finding 4), while the test that asks only the solver passed.</summary>
    private static string Alone()
    {
        int moved = 0; string said = ""; foreach (double far in new[] { 30.0, -30, 60, -60 })
        {
            var p = new Player(Play.Land(0, 5)); p.Pick("Turbine"); if (!p.Place(new V(0, 0))) return "not placed"; p.See(p.tool.Target.at); p.Run(12); var h = p.Points().First(x => x.knob == "sweep_size"); V away = h.pull ?? h.at.Flat * (1 / h.at.Flat.Length); if (!Held(p, h, away * far, 0.5, 8)) return "not caught";
            p.See(p.tool.Target.at); p.Run(12); double by = p.Points().First(x => x.own == h.own).value - h.value; said += $" {far} m: {by:0.0}"; if (p.Good && by * far > 0 && Math.Abs(by) > 8) moved++;
        }
        return moved >= 3 ? null : $"{moved} of 4 move:{said}";
    }

    /// <summary>"Best fit" has no type of its own, and the sizes that were pulled there were thrown away: six pulls of a Cloverstack in a row did nothing (owner, 28 December 2026).</summary>
    private static string Best()
    {
        string bad = ""; int all = 0; foreach (bool road in new[] { false, true })
        {
            Func<string, Player> make = type => { var city = Play.Land(4, 5); if (road) foreach (var (kind, way) in new[] { ("Highway Twoway - 4 lanes", new V(1, 0)), ("Medium Road", new V(0, 1)) }) city.Road(kind, Enumerable.Range(0, 25).Select(k => { V v = way * (-1250 + 100 * k); return new P(v, city.Ground(v) + (way.x > 0 ? 0 : 0.01)); }).ToArray()); var p = new Player(city); if (type != null) p.Pick(type); return p.Place(new V(0, 0)) ? p : null; }; // it begins with "Best fit"
            var first = make(null); if (first?.tool.Plan == null) return "it can't be placed"; string found = first.tool.Plan.type;
            foreach (string knob in first.Points().Where(h => h.track != null && h.knob != Pull.kAside).Select(h => h.knob).Distinct().ToList()) foreach (int way in new[] { 1, -1 })
            {
                var moved = new double[2]; var was = new double[2]; string after = null; for (int i = 0; i < 2; i++)
                {
                    var p = make(i == 0 ? null : found); if (p?.tool.Plan == null) { moved[i] = -1; continue; } p.See(new V()); p.Run(12); var h = p.Points().Where(x => x.knob == knob).OrderBy(x => x.track, StringComparer.Ordinal).FirstOrDefault(); if (h.knob == null || !p.Pull(h, h.at.Flat * (30 * way / Math.Max(1, h.at.Flat.Length)), 0.5)) { moved[i] = -1; continue; }
                    was[i] = h.value; p.Rest(); if (p.tool.Plan == null) { moved[i] = -1; continue; } var now = p.Points().Where(x => x.knob == knob && x.track == h.track).ToList(); moved[i] = now.Count == 0 ? -1 : Math.Abs(now[0].value - h.value); if (i == 0) { after = p.tool.Plan.type; if (after != found) return $"{found} became {after}"; }
                }
                if (Environment.GetEnvironmentVariable("SAY") != null) Console.WriteLine($"  {found}, {knob} {way}: best fit {moved[0]:0.0}, picked {moved[1]:0.0}, from {was[0]:0.0} and {was[1]:0.0}"); if (moved[1] < 5 || Math.Abs(was[0] - was[1]) > 5 /* a picked type begins small, so its loop has room where that of "Best fit" is as wide as it can be */) continue; all++; if (moved[0] < moved[1] / 2) bad += $"; {found}, {knob} by {30 * way} m: {moved[0]:0} m, picked {moved[1]:0} m";
            }
        }
        return bad != "" ? bad.Substring(2) : all < 4 ? $"only {all} pulls" : null;
    }

    /// <summary>Highways that cross at 83.5 degrees. After wide pulls of its left turns two right turns of a Turbine ran straight between the highways and the other two in a bend around the corner (owner, 28 December 2026).</summary>
    private static string RightsAlike()
    {
        int all = 0; foreach (var (type, seed, pulls) in new[] { ("Turbine", 6, new[] { 220.0, 157 }), ("Turbine", 4, new[] { 70.0, 209 }), ("Turbine", 12, new[] { 69.0, 199 }) })
        {
            var p = new Player(Play.Land(0, seed)); p.Pick(type); p.tool.Set("lanes", 3); p.tool.Set("rotation", 40 + seed); p.tool.Set("angle", 83.5); if (!p.Place(new V(0, 0))) continue; p.See(new V()); p.Run(12);
            foreach (double by in pulls)
            {
                var h = p.Points().Where(x => x.knob == "sweep_size").OrderBy(x => x.track, StringComparer.Ordinal).FirstOrDefault(); if (h.knob == null || !p.Pull(h, h.at.Flat * (by / h.at.Flat.Length), 0.7)) break; p.Rest(); all++;
                if (Environment.GetEnvironmentVariable("SAY") != null) Console.WriteLine($"  {type} {seed}, {by:0} m: {Even.Say(p.tool.Plan)}"); if (!Even.Is(p.tool.Plan)) return $"{type} {seed}, left turns pulled {by:0} m: {Even.Say(p.tool.Plan)}"; p.Run(12);
            }
        }
        // Beside a highway of the city two of a Stack's four got another kind after sliders and after the Elevation row (review, 28 December 2026).
        var city = Play.Land(0, 2); city.Highway(new V(300, -900), new V(450, 900)); var k = new Player(city); k.Pick("Stack"); if (!k.Place(new V(0, 0))) return "the Stack finds no place"; k.See(new V()); k.Run(12); int beside = 0;
        foreach (var (name, to) in new[] { ("fix:outer_radius", 229.4), ("lanes", 3), ("fix:split", 156.4), ("elevation", 1), ("fix:outer_radius", 110), ("elevation", 1), ("lanes", 2) })
        {
            bool good = k.Good && Even.Is(k.tool.Plan); k.tool.Set(name, to); k.Rest(); k.Run(12); if (!good || !k.Good) continue; beside++; if (!Even.Is(k.tool.Plan)) return $"Stack beside a highway, {name} {to}: {Even.Say(k.tool.Plan)}";
        }
        if (beside < 4) return $"only {beside} changes beside a highway";
        return all < 5 ? $"only {all} pulls" : null;
    }

    /// <summary>After wide pulls the right turns keep their ends far out on the highways. They did so too when Size was set to its least, and the Turbine got larger instead of smaller (owner, 28 December 2026: 540 m asked, 2,803 m came).</summary>
    private static string Shrinks()
    {
        int all = 0; foreach (int seed in new[] { 4, 6 })
        {
            var p = new Player(Play.Land(0, seed)); p.Pick("Turbine"); p.tool.Set("lanes", 3); p.tool.Set("rotation", 40 + seed); p.tool.Set("angle", 83.5); if (!p.Place(new V(0, 0))) continue; p.See(new V()); p.Run(12); double first = p.tool.Plan.across;
            var h = p.Points().Where(x => x.knob == "sweep_size").OrderBy(x => x.track, StringComparer.Ordinal).First(); if (!p.Pull(h, h.at.Flat * (220 / h.at.Flat.Length), 0.7)) continue; p.Rest(); double wide = p.tool.Plan.across; p.tool.Set("free:sweep_size", 1); p.Rest(); p.tool.Set("size", 540); p.Rest(); all++;
            double now = p.tool.Plan?.across ?? 1e9; if (Environment.GetEnvironmentVariable("SAY") != null) Console.WriteLine($"  land {seed}: {first:0} m, pulled to {wide:0} m, with Size 540 m {now:0} m"); if (now > first * 1.25) return $"land {seed}: {first:0} m, pulled to {wide:0} m, with Size 540 m {now:0} m";
        }
        return all < 2 ? $"only {all} pulls" : null;
    }

    /// <summary>A right turn of a Cloverstack lies beside a flyover. Pulled far inward it has no room any more, and then it folded in on another way, 140 m further out than the mouse and further out than it began (owner, 28 December 2026).</summary>
    private static string Inward()
    {
        int all = 0, said = 0; foreach (int seed in new[] { 1, 2 }) foreach (double turned in new[] { 0.0, 36 })
        {
            var p = new Player(Play.Land(seed == 1 ? 0 : 4, seed)); p.Pick("Cloverstack"); p.tool.Set("rotation", turned); if (!p.Place(new V(0, 0))) continue; p.See(new V()); p.Run(12);
            foreach (var to in new[] { 60.0, 110 })
            {
                var at = p.tool.Plan.ramps.Where(x => x.Key.StartsWith(Settings.kInside, StringComparison.Ordinal) && x.Value == 2).Select(x => x.Key.Substring(x.Key.IndexOf('@') + 1)).ToList(); var h = p.Points().Where(x => x.knob == Settings.kOuter && at.Contains(x.track)).OrderBy(x => x.track, StringComparer.Ordinal).FirstOrDefault(); if (h.knob == null) break;
                double was = h.value; if (!p.Pull(h, h.at.Flat * (-to / h.at.Flat.Length), 1.5, false, false)) continue; all++; bool stops = false; for (int i = 0; i < 200; i++) { p.Frame(); stops |= p.tool.Stopped; } if (stops) said++; p.Hold(false); p.Frame(); p.Rest();
                double now = p.tool.Plan == null ? 1e9 : p.tool.Plan.ramps[h.own]; if (Environment.GetEnvironmentVariable("SAY") != null) Console.WriteLine($"  land {seed}, {turned}: {h.track} {was:0} m, pulled {to:0} m inward, now {now:0} m, says {stops}"); if (now > was + 5) return $"{h.track} lay {was:0} m out, was pulled {to:0} m inward and lies {now:0} m out"; p.tool.Set("undo", 1); p.Rest(); p.Run(12);
            }
        }
        return all < 4 ? $"only {all} pulls" : said == 0 ? "it never says that there is no more room" : null;
    }

    /// <summary>A size was asked for that has no room, a smaller one stands, and the panel says so. Undo after the next change put the smaller size in place of the one that was asked for (found by random clicks, 29 December 2026).</summary>
    private static string SizeBack()
    {
        int met = 0; foreach (var (type, size) in new[] { ("Diamond", 1300.0), ("Diamond", 1000.0), ("Cloverleaf", 1200.0), ("Trumpet", 1200.0) })
        {
            var p = new Player(Play.Land(0, 1)); p.Pick(type); if (!p.Place(new V())) return type + " can't be placed"; p.See(new V()); p.Rest();
            if (type == "Diamond") { p.tool.Set("gap", 60); p.Rest(); } p.tool.Set("size", size); p.Rest(); if (!p.Good || !(p.Choice.Across is double asked) || Math.Abs(p.tool.Plan.across - asked) < 5) continue; met++; string told = p.Choice.Told();
            p.tool.Set("fix:ramp_lanes", 2); p.Rest(); p.tool.Set("undo", 1); p.Rest(); if (p.Choice.Told() != told) return $"{type}, ramp lanes: {asked} asked for, {p.Choice.Across} after Undo";
            var h = p.Points().First(x => x.knob != null && x.knob != Settings.kStub); if (!p.Pull(h, h.at.Flat * (20 / h.at.Flat.Length), 0.7)) return type + ": the ramp can't be taken"; p.Rest(); p.tool.Set("undo", 1); p.Rest(); if (p.Choice.Told() != told) return $"{type}, {h.knob}: {asked} asked for, {p.Choice.Across} after Undo";
        }
        return met == 0 ? "never came to it" : null;
    }

    /// <summary>On uneven land the search may find nothing that fits, and the game takes what came nearest. After another change Undo has to bring that back, and the map may not stay empty.</summary>
    private static string Near()
    {
        int met = 0; for (int seed = 21; seed < 25 && met < 2; seed++)
        {
            var p = new Player(Play.Land(12, seed)); p.tool.Set("reset", 1); p.Pick("Evenly split Y"); if (!p.Place(new V(0, 0))) continue;
            p.tool.Set("fix:least_ramp_radius", 300); p.Rest(); if (!p.Good || p.Get<Trials>("m_Trials").Plans.Count > 0) continue; met++; string was = p.tool.Plan.key;
            p.tool.Set("flip", 1); p.Rest(); p.tool.Set("undo", 1); p.Rest(); if (!p.Good) return $"land {seed}: nothing came back"; if (p.tool.Plan.key != was) return $"land {seed}: another shape came back";
        }
        return met == 0 ? "never came to it" : null;
    }

    /// <summary>One end that is pulled aside bends its road, and the line in the middle of a two-way highway can have one place more there than its two sides.</summary>
    private static string Aside()
    {
        int pulled = 0; foreach (var (angle, end, by) in new[] { (87.0, "B_behind", new V(-34, -181)), (66.8, "B_behind", new V(-211, -79)), (121.6, "B_ahead", new V(128, -175)), (87.0, "B_ahead", new V(34, 181)) })
        {
            var city = Play.Land(4, 92); V one = V.Along(angle * Math.PI / 180); city.Road("Highway Twoway - 4 lanes", Enumerable.Range(0, 25).Select(k => { V v = one * (-1200 + 100 * k); return new P(v, city.Ground(v)); }).ToArray()); var p = new Player(city); p.Pick("Cloverleaf"); if (!p.Place(new V(0, 0))) return "it can't be placed: " + p.Why;
            p.See(p.tool.Target.at); p.Run(12); var h = p.Points().FirstOrDefault(x => x.own == "leg_length@" + end); if (h.own == null || !p.Pull(h, by, 0.2, true)) continue; pulled++; p.Rest(); var said = p.Trouble(); if (said.Count > 0) return $"{end} by {by.x} {by.z}: {said[0]}";
        }
        return pulled < 3 ? $"only {pulled} pulls" : null;
    }

    /// <summary>The owner saw legs reach for highways hundreds of metres away (27 December 2026). Off from the start; switched on, ends within 40 m join, the shape stays and does not turn, and Undo loosens them.</summary>
    private static string Close()
    {
        foreach (string type in new[] { "Cloverleaf", "Trumpet", "Diamond", "Evenly split Y", "Narrow Y" })
        {
            var p = new Player(new FakeCity()); p.Pick(type); if (!p.Place(new V(0, 0))) return type + " can't be placed"; var plan = p.tool.Plan; double turned = p.Choice.rotation; Func<double, bool, Player> placed = (ahead, on) => { var q = new Player(Around(plan, ahead)); q.Pick(type); q.tool.Set("snapEnds", on ? 1 : 0); q.Place(new V(0, 0)); return q; };
            int near = type == "Trumpet" ? 2 : plan.ends.Count(h => !High(h)); // with roads around it the Trumpet stops its longest leg earlier, out of reach
            foreach (var (ahead, on, joined) in new[] { (20.0, false, 0), (70.0, false, 0), (-60.0, true, near), (20.0, true, near), (70.0, true, 0), (300.0, true, 0) })
            {
                if (ahead < 0 && type != "Cloverleaf") continue; // the others have no room for a shorter leg
                var q = placed(ahead, on); if (ahead == 20 && !on && type != "Cloverleaf") continue; // their ramps leave so near to the end that they have no room beside a highway that close
                string what = $"{type}, {ahead:0} m further on, option {(on ? "on" : "off")}"; int n = q.tool.Plan?.snapped.Count ?? -1; if (!q.Good) return $"{what}: {q.Why}"; if (n != joined) return $"{what}: {n} joined, not {joined}"; if (q.Choice.rotation != turned) return what + ": it turned";
                if (joined == 0) continue; q.tool.Set("undo", 1); q.Rest(); if (q.tool.Plan == null || q.tool.Plan.snapped.Count != 0) return what + ": Undo leaves them joined"; q.Run(1.0); q.Rest(); if (q.tool.Plan.snapped.Count != 0) return what + ": they join again";
            }
            // Switched on later, it looks once more. Switched off again, what is joined stays.
            var w = placed(20, false); w.tool.Set("snapEnds", 1); w.Rest(); if (!w.Good || w.tool.Plan.snapped.Count != near) return $"{type}: switched on later {w.tool.Plan?.snapped.Count} join, not {near}: {w.Why}"; w.tool.Set("snapEnds", 0); w.Rest(); if (w.tool.Plan.snapped.Count != near) return type + ": switched off they come loose";
            // The game does not take it joined: then it stands as before.
            var r = new Player(Around(plan, 20)); r.takes = x => x.snapped.Count == 0; r.Pick(type); r.tool.Set("snapEnds", 1); r.Place(new V(0, 0)); r.Rest(); if (r.tool.Plan == null || r.tool.Plan.snapped.Count != 0) return type + ", joined it is refused: " + r.Why;
        }
        return null;
    }

    /// <summary>It ends on a bridge. A road on the ground close to it is out of its reach then, because there is no room to come down.</summary>
    private static bool High(Drawn.Handle h) => h.at.y > 501;

    private static FakeCity Around(Drawn plan, double ahead)
    {
        var city = new FakeCity(); bool road = Solver.Find(plan.type).joins == "road"; foreach (var h in plan.ends) { V u = h.at.Flat * (1 / h.at.Flat.Length), at = h.at.Flat + u * (ahead + (High(h) ? 250 : 0)), to = at + u * 600; if (road && !h.First) city.Road("Medium Road", new P(at, 500), new P(to, 500)); else city.Highway(at, to); } return city;
    }

    /// <summary>
    /// The end of an evenly split Y that was swung lay 109 m from the mouse, and that of a semi-directional T 167 m: both directions came to one height only far out, and the end could not get shorter than that (replay of 28 December 2026).
    /// Pulled straight out, also by 550 m, the end of every type comes to lie as far out as the mouse. Where highways end, also when it is swung by 25 and by 50 degrees; further out than the mouse only where it can't be any shorter
    /// ("shortest"), because the ramps need more room then. With Shift the second highway of the T and the full Y as well; other legs bend no tighter than a highway can, and lie further out for that. Types where two highways cross
    /// get another shape when one is swung. ALL=1 prints the numbers for all, also those, TYPE is one type. In four parts, which can run side by side.
    /// </summary>
    private static string EndsFollow(int part)
    {
        var wrong = new List<string>(); bool all = Environment.GetEnvironmentVariable("ALL") != null; string one = Environment.GetEnvironmentVariable("TYPE");
        foreach (string type in Catalog.Tiles.Where(t => t.type != null).Select(t => t.type).Where((t, i) => one == null ? i % 4 == part : t == one && part == 0)) foreach (bool shift in new[] { false, true }) foreach (int rough in type == "Evenly split Y" ? new[] { 0, 12 } : new[] { 0 }) for (int again = 0; again < 3; again++) // a busy computer finds the large ones too late now and then, so three times in a row counts
        {
            var far = new List<string>(); bool bad = false, ends = Solver.Find(type)?.joins == "end"; Player p = null;
            foreach (int side in all || ends ? new[] { 0, 1, -1, 2, -2, 3 } : new[] { 0, 3 }) foreach (bool second in new[] { false, true })
            {
                if (p == null || side != 0) { p = new Player(Play.Land(rough, 5)); p.Pick(type); if (!p.Place(new V())) { far.Add("not placed"); bad = true; break; } } p.See(new V()); p.Run(12); var h = (p.Points() ?? new List<Drawn.Handle>()).FirstOrDefault(x => x.knob == Settings.kStub && (x.bend != null && x.Second) == second); if (h.own == null) continue;
                V at = p.tool.Target.at, out_ = h.at.Flat - at; double by = (side == 3 ? 0 : side * 25) * Math.PI / 180, longer = (side == 0 ? 150 : side == 3 ? 550 : 90) / out_.Length; /* 2: far to the side, 3: far out */ V to = (out_ * Math.Cos(by) + new V(out_.z, -out_.x) * Math.Sin(by)) * (1 + longer);
                if (!p.Pull(h, to - out_, 1.5, shift, false)) { far.Add($"{(second ? 2 : 1)} {side}: not caught"); bad = true; continue; }
                // One arm of a Narrow Y can't swing over the other: there it stops on the way and says that it has no more room.
                bool arms = type == "Narrow Y" && !second && side == 2, told = false; if (arms) for (int k = 0; k < 150 && !told; k++) { p.Run(5); told = p.tool.Unbent != null; } p.Hold(false); p.Frame(); p.Keys(false, false); p.Rest(); var e = p.tool.Plan?.ends.FirstOrDefault(x => x.own == h.own) ?? default(Drawn.Handle); if (e.own == null) { far.Add($"{(second ? 2 : 1)} {side}: gone"); bad |= side == 0; continue; }
                double miss = (e.at.Flat - at).Length - to.Length; far.Add($"{(second ? 2 : 1)} {side}: {miss:0}"); double asked = p.Choice.Fixed(h.own, out double mine) || p.Choice.Fixed(Settings.kStub, out mine) ? mine : e.value; bool shortest = miss > 0 && asked < e.value - 1; far[far.Count - 1] += shortest ? " shortest" : ""; V went = e.at.Flat - at; if (arms && told && Math.Atan2(went.Dot(new V(out_.z, -out_.x)), went.Dot(out_)) > 20 * Math.PI / 180) { far[far.Count - 1] += " stopped"; continue; }
                if (Math.Abs(miss) > (side == 0 || side == 3 ? 15 : 45) && !shortest && (side == 0 || side == 3 || ends && (!shift || second && Math.Abs(side) == 1 && (type == "Semi-directional T" || type == "Full Y")))) bad = true;
            }
            if (all) Console.WriteLine($"  {type}{(shift ? ", Shift" : "")}{(rough > 0 ? ", hills" : "")}: {string.Join("; ", far)}"); if (!bad) break; if (again == 2) wrong.Add($"{type}{(shift ? " with Shift" : "")}{(rough > 0 ? " on hills" : "")} ({string.Join("; ", far)})");
        }
        return wrong.Count == 0 ? null : string.Join(", ", wrong);
    }

    /// <summary>
    /// R, 29 December 2026: "im having issues connecting a Y to existing highways". The two arms could not join, and nothing said so: the highway there was only in the way. Each end is pulled to one, with the arms as wide as R had them too,
    /// and the highways lie 16, 40 and 60 m apart. The arms stay arms and as far apart, also after a Reset and in the other type of Y (at 100 degrees and more the map was empty then), and Undo takes the last one off. With traffic on the left the legs of wide arms have the names of each other's ends.
    /// </summary>
    private static string YJoins()
    {
        foreach (string type in new[] { "Evenly split Y", "Narrow Y" }) foreach (double arms in type == "Narrow Y" ? new[] { 40.0, 100 } : new[] { 120.0, 140 }) foreach (bool left in arms == 140 ? new[] { false, true } : new[] { false })
        {
            Func<Player, bool> begin = x => { x.Pick(type); x.tool.Set("fix:arms", arms); return x.Place(new V()); }; var p = new Player(new FakeCity { left = left }); string what = $"{type}, {arms} degrees{(left ? ", traffic on the left" : "")}"; if (!begin(p)) return what + ": can't be placed"; var ends = p.tool.Plan.ends.ToList(); var city = new FakeCity { left = left }; var to = new Dictionary<string, V>(); double gap = 16;
            foreach (var e in ends) { V u = e.way * (1 / e.way.Length), open = e.at.Flat + u * 260 + new V(u.z, -u.x) * 20; to[e.own] = open; city.Highway(open, open + u * 600, gap); gap = gap == 16 ? 40 : 60; }
            p = new Player(city); if (!begin(p)) return what + ": can't be placed beside highways"; int joined = 0; Func<string> state = () => p.tool.Plan == null ? "nothing" : $"{(p.Good ? "good" : "red")}, {p.tool.Plan.snapped.Count} joined, {(p.tool.Plan.used.TryGetValue("arms", out double a) ? a : 0):0} degrees: {p.Why}";
            foreach (var e in ends)
            {
                joined++; for (int again = 0; again < 3 && (again == 0 || p.Good && p.tool.Plan.snapped.Count < joined); again++) // a busy computer can run out of time now and then
                {
                    p.See(e.at.Flat * 0.5); p.Run(12); var h = p.Points().FirstOrDefault(x => x.own == e.own); if (h.own == null || !p.Pull(h, to[e.own] - h.at.Flat, 0.8, false, false)) return $"{what}: {e.End} can't be taken"; p.Run(1.5); p.Hold(false); p.Frame(); p.Rest();
                }
                if (!p.Good || p.tool.Plan.snapped.Count != joined || Math.Abs(p.tool.Plan.used["arms"] - arms) > 0.1 || (p.tool.Plan.snapped.First(x => x.End == e.End).at.Flat - to[e.own]).Length > 1) return $"{what}, {e.End}: {state()}";
            }
            p.tool.Set("undo", 1); p.Rest(); if (!p.Good || p.tool.Plan.snapped.Count != 2) return $"{what}, Undo: {state()}"; p.tool.Set("reset", 1); p.Rest(); if (!p.Good || p.tool.Plan.snapped.Count != 2 || Math.Abs(p.tool.Plan.used["arms"] - arms) > 0.1) return $"{what}, Reset: {state()}";
            // The other type of Y begins with its arms elsewhere, and the highways that are there hold them.
            string other = type == "Narrow Y" ? "Evenly split Y" : "Narrow Y"; p.Pick(other); p.Rest(); p.Run(1.0); p.Rest(); if (!p.Good || p.tool.Plan.type != other || p.tool.Plan.snapped.Count != 2 || Math.Abs(p.tool.Plan.used["arms"] - arms) > 0.1) return $"{what}, then {other}: {state()}";
        }
        return null;
    }

    /// <summary>On hills a leg that joined another road let all the others be 300 m longer, and they were (28 December 2026, also in 6b64080e).</summary>
    private static string OthersStay()
    {
        foreach (string type in new[] { "Cloverleaf", "Turbine", "Trumpet" }) foreach (string leg in new[] { "A_ahead", "A_behind" })
        {
            if (type == "Trumpet" && leg == "A_ahead") continue; /* finds no plan that joins on this land */ string own = Settings.kStub + "@" + leg; var p = new Player(Play.Land(12, 5)); p.Pick(type); if (!p.Place(new V())) return type + " can't be placed"; var e = p.tool.Plan.ends.First(x => x.own == own); V u = e.way, open = e.at.Flat + u * Math.Max(150, 1165 - (e.at.Flat - p.tool.Target.at).Length); // where its end is high it needs that much to come down
            var city = Play.Land(12, 5); city.Highway(open, open + u * 600, height: city.ground); p = new Player(city); p.Pick(type); if (!p.Place(new V())) return type + " can't be placed beside a highway"; p.See(p.tool.Target.at); p.Run(12); var was = p.tool.Plan; var h = p.Points().First(x => x.own == own);
            if (!p.Pull(h, open - h.at.Flat, 0.8)) return $"{type}, {leg}: can't be taken"; p.Rest(); if (!p.Good || p.tool.Plan.snapped.Count != 1) return $"{type}, {leg}: {p.tool.Plan?.snapped.Count} joined: {p.Why}";
            foreach (var x in p.tool.Plan.ends) { double off = (x.at.Flat - was.ends.First(y => y.own == x.own).at.Flat).Length; if (off > 15) return $"{type}, {leg} joins: {x.own} moved {off:0} m"; }
        }
        return null;
    }

    /// <summary>The end of a highway 13 m below the ground, as the game makes a tunnel of it. R, 29 December 2026: "this would also make it breezy to connect the interchange into a highway tunnel beneath". It ended 3 m above it and was refused.</summary>
    private static string JoinsTunnel()
    {
        foreach (string type in new[] { "Cloverleaf", "Turbine", "Trumpet", "Diamond" })
        {
            string own = Settings.kStub + (type == "Turbine" ? "@B_behind" : "@A_behind"); var p = new Player(new FakeCity()); p.Pick(type); if (!p.Place(new V())) return type + " can't be placed"; var e = p.tool.Plan.ends.First(x => x.own == own); V open = e.at.Flat + e.way * 500; var city = new FakeCity(); city.Highway(open, open + e.way * 600, height: v => city.ground(v) - 13);
            p = new Player(city); p.Pick(type); if (!p.Place(new V())) return type + " can't be placed beside a highway"; p.See(new V()); p.Run(12); var h = p.Points().First(x => x.own == own); if (!p.Pull(h, open - h.at.Flat, 1)) return type + " can't be taken"; p.Rest();
            if (!p.Good || p.tool.Plan.snapped.Count != 1) return $"{type}: {p.tool.Plan?.snapped.Count} joined: {p.Why}"; double low = p.tool.Plan.roads.SelectMany(r => r.curve).Min(q => q.y - city.ground(q.Flat)); if (Math.Abs(low + 13) > 0.7) return FormattableString.Invariant($"{type}: its deepest place is {low:0.0} m");
        }
        return null;
    }

    /// <summary>
    /// R, 29 December 2026: "legs handling connections to roads with a differing offset gracefully and elegantly". Where the two directions of a highway lie closer together or further apart, the new roads get over to them little by little: no corner at the
    /// node or on the way, and no bend that begins or ends at once.
    /// </summary>
    private static string Offsets()
    {
        foreach (string type in new[] { "Cloverleaf", "Evenly split Y" }) foreach (string end in new[] { "@A_ahead", "@A_behind" }) foreach (double gap in new[] { 16.0, 90 }) foreach (double turned in new[] { 0.0, 25 })
        {
            if (gap < 20 && turned > 0) continue;
            string what = $"{type}, {end}, {gap:0} m apart, {turned:0} degrees", own = Settings.kStub + end; var p = new Player(new FakeCity()); p.Pick(type); if (!p.Place(new V())) return type + " can't be placed"; var e = p.tool.Plan.ends.FirstOrDefault(x => x.own == own); if (e.own == null) continue;
            V u = e.way, s = new V(u.z, -u.x), open = e.at.Flat + u * 350 + s * (turned * 3), on = u * Math.Cos(turned * Math.PI / 180) + s * Math.Sin(turned * Math.PI / 180); var city = new FakeCity(); city.Highway(open, open + on * 600, gap); p = new Player(city); p.Pick(type); if (!p.Place(new V())) return what + " can't be placed beside a highway";
            p.See(new V()); p.Run(12); var h = p.Points().First(x => x.own == own); if (!p.Pull(h, open - h.at.Flat, 1)) return what + " can't be taken"; p.Rest(); if (!p.Good || p.tool.Plan.snapped.Count(x => x.own == own) != 1) return $"{what}: {p.tool.Plan?.snapped.Count} joined: {p.Why}"; var d = p.tool.Plan; int met = 0;
            foreach (var r in d.roads) foreach (bool start in new[] { true, false })
            {
                int n = start ? r.from : r.to; if (d.nodes[n].joins == null) continue; met++; Func<P[], bool, V> away = (c, first) => { V v = first ? c[1].Flat - c[0].Flat : c[2].Flat - c[3].Flat; return v * (1 / v.Length); }; Func<V, V, double> corner = (a, b) => Math.Abs(Math.Atan2(a.Cross(b), a.Dot(b))) * 180 / Math.PI;
                double at = corner(away(r.curve, start), on * -1); if (at > 0.5) return FormattableString.Invariant($"{what}: a corner of {at:0.0} degrees at the node");
                // The first 30 m behind the node lie nearly straight.
                var line = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); double t = Math.Min(1, 30 / line.Length), bend = corner(line.Along(start ? t : 1 - t), line.Along(start ? 0 : 1)); if (turned == 0 && bend > 2) return FormattableString.Invariant($"{what}: it turns {bend:0.0} degrees in the first 30 m");
                var next = d.roads.FirstOrDefault(o => o != r && (start ? o.from == r.to : o.to == r.from) && o.track == r.track); if (next == null) continue; double way = corner(away(r.curve, !start), away(next.curve, start) * -1); if (way > 0.5) return FormattableString.Invariant($"{what}: a corner of {way:0.0} degrees on the way");
            }
            if (met != 2) return $"{what}: {met} roads joined";
        }
        return null;
    }

    /// <summary>R, 29 December 2026: "it needs the stack up layering arrows so i can drag it to a place and then lower/raise it", and "able to end underground from the start". Only the height of that end changes.</summary>
    private static string EndArrows()
    {
        foreach (double rough in new[] { 0.0, 5 }) foreach (var c in new[] { ("Turbine", "B_behind"), ("Diamond", "road_ahead"), ("Trumpet", "A_behind"), ("Stack", "A_ahead") })
        {
            string type = c.Item1 + (rough > 0 ? " on hills" : ""), own = Settings.kStub + "@" + c.Item2; var city = Play.Land(rough, 5); var p = new Player(city); p.Pick(c.Item1); if (!p.Place(new V())) return type + " can't be placed"; p.See(new V()); p.Run(12); if (p.Arrows().Any(a => a.AtEnd)) return type + ": arrows at an end that nobody pulled";
            Func<Drawn.Handle> end = () => p.tool.Plan.ends.First(e => e.own == own); Func<double> high = () => end().at.y - city.Ground(end().at.Flat); Func<bool, Drawn.Arrow> arrow = up => { p.See(end().at.Flat); p.Run(60); return p.Arrows().FirstOrDefault(a => a.AtEnd && a.up == up); };
            Func<double, string> pull = by => { p.See(end().at.Flat); p.Run(40); var h = p.Points().FirstOrDefault(x => x.own == own); if (h.own == null || !p.Pull(h, h.way * by, 1)) return "its end can't be taken"; p.Rest(); return p.Good ? null : "red: " + p.Why; };
            Func<bool, string> click = up =>
            {
                var a = arrow(up); if (a.ramp == null || a.off) return $"no arrow {(up ? "up" : "down")} at {high():0.0} m: {a.no} {a.lacks}"; var was = p.tool.Plan; if (!p.Arrow(a)) return $"the arrow {(up ? "up" : "down")} can't be clicked"; p.Rest(); if (!p.Good) return "red: " + p.Why; if (Math.Abs(high() - a.height.Value) > 0.5) return FormattableString.Invariant($"{high():0.0} m high instead of {a.height}");
                double off = p.tool.Plan.ends.Max(e => (e.at.Flat - was.ends.First(x => x.own == e.own).at.Flat).Length); return off > 0.5 ? FormattableString.Invariant($"an end moved {off:0} m") : null;
            };
            string no = pull(250); if (no != null) return $"{type}: {no}";
            // Too short for a tunnel it says by how much, and that far out it goes down.
            for (int i = 0; i < 6; i++) { var a = arrow(false); if (!a.off) { no = click(false); if (no != null) return $"{type}: {no}"; if (high() < -12) break; continue; } if (rough > 0 && a.no == "END_FULL") break; if (a.no != "END_STEEP" || a.lacks < 5 || a.lacks > 500) return $"{type}: grey with {a.no} {a.lacks} at {high():0.0} m, {end().value:0} m long"; double stood = high(); no = pull(a.lacks + 5); if (no != null) return $"{type}, {a.lacks} m further: {no}"; if (rough == 0 && arrow(false).off && high() > stood - 1) return $"{type}: {a.lacks} m further it is still too steep: {arrow(false).lacks}"; }
            if (rough == 0 && high() > -12) return FormattableString.Invariant($"{type}: no tunnel, {high():0.0} m"); if (!arrow(false).off) return type + ": it goes deeper than a tunnel";
            double low = 0; for (int i = 0; i < 5 && high() < 10; i++) { low = high(); no = click(true); if (no != null) return $"{type}: {no}"; } if (high() < 10) return FormattableString.Invariant($"{type}: three times up it is {high():0.0} m high");
            // Pulled back it comes as near to that height as it can, and Undo and Reset take the height away.
            double before = high(); no = pull(-150); if (no != null) return $"{type}, back: {no}"; p.tool.Set("undo", 1); p.Rest(); if (!p.Good || Math.Abs(high() - before) > 0.5) return $"{type}: Undo of the pull gives {high():0.0} m instead of {before:0.0}"; p.tool.Set("undo", 1); p.Rest(); if (!p.Good || Math.Abs(high() - low) > 0.5) return FormattableString.Invariant($"{type}: Undo of the arrow gives {high():0.0} m instead of {low:0.0}");
            p.tool.Set("reset", 1); p.Rest(); if (p.Arrows().Any(a => a.AtEnd)) return type + ": arrows at an end after Reset";
        }
        return null;
    }

    /// <summary>A pull says what the player wants, so it needs no option.</summary>
    private static string Joins()
    {
        foreach (bool shift in new[] { false, true })
        {
            var p = new Player(new FakeCity()); p.Pick("Cloverleaf"); if (!p.Place(new V(0, 0))) return "it can't be placed"; var q = new Player(Around(p.tool.Plan, 150)); q.Pick("Cloverleaf"); if (q.Choice.snapEnds) return "the option is on"; if (!q.Place(new V(0, 0))) return "it can't be placed beside them"; q.See(new V(0, 0)); q.Run(12);
            var h = q.Points().First(x => x.knob == Settings.kStub); if (!q.Pull(h, h.at.Flat * (150 / h.at.Flat.Length), 0.5, shift)) return "the end can't be taken"; q.Rest(); if (q.tool.Plan == null || q.tool.Plan.snapped.Count != 1) return $"{(shift ? "with Shift, " : "")}{q.tool.Plan?.snapped.Count} joined: {q.Why}";
        }
        // A leg that lies on another road is red. Pulled back to the open end it joins that.
        {
            var p = new Player(new FakeCity()); p.Pick("Cloverleaf"); if (!p.Place(new V(0, 0))) return "a Cloverleaf can't be placed"; var e = p.tool.Plan.ends.First(x => x.First); V u = e.at.Flat * (1 / e.at.Flat.Length), at = e.at.Flat - u * 60; var city = new FakeCity(); city.Highway(at, at + u * 700); var q = new Player(city); q.Pick("Cloverleaf"); if (!q.Place(new V(0, 0))) return "it can't be placed on the end of another road"; q.See(new V(0, 0)); q.Run(12); bool red = q.tool.Plan == null || q.tool.Plan.Broken;
            var h = q.Points().FirstOrDefault(x => x.own == e.own); if (h.own == null) return "the red leg has no point"; if (!q.Pull(h, at - h.at.Flat, 0.5)) return "the red end can't be taken"; q.Rest(); if (!q.Good || q.tool.Plan.snapped.Count != 1) return $"{(red ? "red" : "blue")}, pulled back: {q.tool.Plan?.snapped.Count} joined: {q.Why}";
        }
        return null;
    }

    /// <summary>Open highways all around, close to every end. R, 27 December 2026: "i don't want them to reach out for anything, player connects". So whatever is changed, for each type, nothing joins until an end is pulled. ALL=1 takes every type, about 7 minutes.</summary>
    private static string Apart()
    {
        foreach (var r in Solver.Recipes.Where(x => (Environment.GetEnvironmentVariable("ALL") != null || new[] { "Cloverstack", "Cloverleaf", "Diamond" }.Contains(x.name)) && !x.drawn && Catalog.Of(x.name) != null && Catalog.Of(x.name).type == x.name))
        {
            var p = new Player(new FakeCity()); p.Pick(r.name); if (!p.Place(new V(0, 0)) || p.tool.Plan == null) return r.name + " can't be placed"; var plan = p.tool.Plan; double least = plan.ends.Min(h => h.at.Flat.Length);
            var city = new FakeCity(); for (int i = 0; i < 24; i++) { V u = V.Along((i * 15 + 5) * Math.PI / 180), at = u * (least + 15 + i % 3 * 12); city.Highway(at, at + u * 500); } // 15 to 39 m past the nearest end, at every angle
            var q = new Player(city); q.Pick(r.name); if (q.Choice.snapEnds) return "the option is on"; if (Environment.GetEnvironmentVariable("ON") != null) q.tool.Set("snapEnds", 1); string did = "placed"; if (!q.Place(new V(0, 0))) return r.name + " can't be placed between the roads";
            Func<string> joined = () => { q.Rest(); if (Environment.GetEnvironmentVariable("SAY") != null) Console.WriteLine($"{r.name}, {did}: {q.Good} {q.Why}".Split(new[] { " [raw" }, StringSplitOptions.None)[0]); q.Run(6); int n = q.tool.Plan?.snapped.Count ?? 0, links = q.Get<Aim>("m_Aim")?.links.Count ?? 0; return n + links == 0 ? null : $"{r.name}, {did}: {n} joined, {links} asked for"; }; string bad = joined(); if (bad != null) return bad;
            var all = new List<(string what, Action act)> { ("turned", () => q.tool.Set("rotation", 35)), ("turned back", () => q.tool.Set("undo", 1)), ("longer ends", () => q.tool.Set("fix:leg_length", 60)), ("larger", () => q.tool.Set("size", 1.2 * q.tool.Plan?.across ?? 600)), ("undone", () => q.tool.Set("undo", 1)), ("reset", () => q.tool.Set("reset", 1)), ("flipped", () => q.tool.Set("flip", 1)),
                ("a level arrow", () => { q.See(q.tool.Target.at); q.Run(12); var a = q.Arrows().Where(x => !x.off).ToList(); if (a.Count > 0) q.Arrow(a[0]); }), ("all undone", () => { for (int i = 0; i < 6; i++) q.tool.Set("undo", 1); }), ("a preset", () => { int k = Preset.Of(r.name).Count - 1; if (k >= 0) q.tool.Set("preset", k); }), ("moved", () => { q.tool.Set("placed", 0); q.Place(new V(25, 10)); }) };
            foreach (var (what, act) in all) { did = what; act(); bad = joined(); if (bad != null) return bad; }
        }
        return null;
    }

    /// <summary>Two highway ends point at each other, and the interchange is a little too long for the gap. Nothing joins by itself, so it is red, but its ends can be pulled to those that are there.</summary>
    private static string Gap()
    {
        foreach (double half in new[] { 600.0, 560 })
        {
            var city = new FakeCity(); city.Highway(new V(-1500, 0), new V(-half, 0)); city.Highway(new V(half, 0), new V(1500, 0)); var p = new Player(city); p.Pick("Cloverleaf"); p.Choice.rotation = 0; string what = $"{2 * half:0} m between them"; if (!p.Place(new V(0, 0))) return what + ": it can't be placed: " + p.Why;
            Func<string> state = () => $"{(p.tool.Plan == null ? "empty" : p.Good ? "blue" : "red")}, {p.tool.Plan?.snapped.Count} joined"; string was = state();
            for (int i = 0; i < 2; i++)
            {
                p.See(new V(0, 0)); p.Run(12); var h = p.Points().Where(x => x.knob == Settings.kStub && x.joins == null && Math.Abs(x.at.z) < 60).OrderBy(x => x.at.x).FirstOrDefault(); if (h.own == null) return $"{what}: {was}, no point at a leg along the gap"; V to = new V(Math.Sign(h.at.x) * half, 0);
                if (!p.Pull(h, to - h.at.Flat, 0.5)) return $"{what}: {was}, the end can't be taken"; p.Rest(); was += " > " + state();
            }
            if (Environment.GetEnvironmentVariable("SAY") != null) Console.WriteLine($"{what}: {was}"); if (!p.Good || p.tool.Plan.snapped.Count != 2) return $"{what}: {was}: {p.Why}";
        }
        return null;
    }

    /// <summary>R, 28 December 2026: "it took the original perfect shape and bent it, enter and exit ramps followed". The end comes to the mouse, the other ends stay, and nothing gets red.</summary>
    private static string BendsAlong()
    {
        foreach (string type in new[] { "Cloverleaf", "Turbine", "Stack", "Trumpet", "Diamond" }) foreach (int rough in new[] { 0, 12 })
        {
            var p = new Player(Play.Land(rough, 5)); p.Pick(type); if (!p.Place(new V())) return type + " can't be placed"; if (!p.Good) continue; // on this land it has no place at all
            var was = p.tool.Plan; var h = was.ends.First(x => x.own.EndsWith("A_ahead", StringComparison.Ordinal)); V u = h.at.Flat * (1 / h.at.Flat.Length), side = new V(u.z, -u.x); string what = $"{type}{(rough > 0 ? " on hills" : "")}";
            foreach (double by in new[] { 60.0, 200 })
            {
                string no = Take(p, h.own, h.at.Flat + side * by, type == "Turbine" && rough > 0 ? 80 : 25); /* a Turbine on hills would have to grow more for it, and then the other ends move */ if (no != null) return $"{what}, {by}: {no}, {was.across:0} to {p.tool.Plan?.across:0}: {string.Join("; ", p.said)}"; p.said.Clear(); var now = p.tool.Plan; if (!p.Good) return $"{what}, {by}: red: {p.Why}";
                foreach (var e in now.ends.Where(x => x.own != h.own)) { double off = (e.at.Flat - was.ends.First(x => x.own == e.own).at.Flat).Length; if (off > 16) return $"{what}, {by}: {e.own} moved {off:0} m"; /* the smallest grows a little for it */ }
                if (by < 200) continue; Func<Drawn, Dictionary<string, V>> far = d => d.roads.Where(r => r.track != "A+" && r.track != "A-" && r.track[0] != 'B' && !r.track.StartsWith("road", StringComparison.Ordinal)).GroupBy(r => r.track).ToDictionary(g => g.Key, g => g.SelectMany(r => r.curve).Select(x => x.Flat).OrderByDescending(x => x.Dot(u)).First());
                // Where a ramp meets the bent highway it went aside with it, at each ramp that reaches there.
                // A flyover's furthest point can also lie in the middle of its bow, beside the highway: that says nothing.
                var road = was.roads.Where(r => r.track == "A+" || r.track == "A-").SelectMany(r => { var c = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); return Enumerable.Range(0, 11).Select(i => c.At(i / 10.0).Flat); }).ToList(); double half = h.at.Flat.Length / 2;
                var before = far(was); double least = far(now).Where(x => before.TryGetValue(x.Key, out var b) && b.Dot(u) > half && x.Value.Dot(u) > half && road.Min(r => (r - b).Length) < 30).Select(x => (x.Value - before[x.Key]).Dot(side)).DefaultIfEmpty(999).Min(); if (Environment.GetEnvironmentVariable("SAY") != null) Console.WriteLine($"{what}: along {least:0}"); if (least > 900) return what + ": no ramp to look at"; if (least < 5) return $"{what}: a ramp came along by only {least:0} m";
            }
        }
        return null;
    }
    /// <summary>Pulls one road end to a place, as a player does, and says what went wrong.</summary>
    private static string Take(Player p, string own, V to, double beside = 25)
    {
        p.See(p.tool.Target.at); p.Run(12); var h = (p.Points() ?? new List<Drawn.Handle>()).FirstOrDefault(x => x.own == own); if (h.own == null) return "no point at " + own; if (!p.Pull(h, to - h.at.Flat, 1)) return own + " can't be taken"; p.Rest();
        var e = p.tool.Plan?.ends.FirstOrDefault(x => x.own == own) ?? default(Drawn.Handle); if (e.own == null) return own + " is gone"; return !p.Good || p.tool.AtLimit != null || p.tool.Legs == Legs.Straight ? null : (e.at.Flat - to).Length > beside ? $"{own} ends {(e.at.Flat - to).Length:0} m beside the mouse" : null;
    }

    /// <summary>R, 28 December 2026: "straight means straight and it means legs can't be bent."</summary>
    private static string StaysStraight()
    {
        foreach (string type in new[] { "Cloverleaf", "Semi-directional T", "Diamond" })
        {
            var p = new Player(Play.Land(0, 5)); p.Pick(type); if (!p.Place(new V())) return type + " can't be placed"; p.tool.Set("legs", 0); p.Rest(); var was = p.tool.Plan.ends.ToDictionary(e => e.own, e => e.at.Flat); double turned = p.Choice.rotation, angle = p.Choice.angle;
            foreach (string own in was.Keys.ToList())
            {
                V u = was[own] * (1 / was[own].Length), to = was[own] + u * 80 + new V(u.z, -u.x) * 200; string no = Take(p, own, to); if (no != null) return $"{type}: {no}"; if (!p.Good) return $"{type}, {own}: red: {p.Why}";
                foreach (var e in p.tool.Plan.ends) { V v = was[e.own] * (1 / was[e.own].Length); double off = Math.Abs(e.at.Flat.Dot(new V(v.z, -v.x))); if (off > 1) return $"{type}, {own} pulled: {e.own} lies {off:0} m beside its line"; }
                if (p.Choice.rotation != turned || p.Choice.angle != angle) return $"{type}, {own} pulled: a road turned";
            }
        }
        return null;
    }

    /// <summary>R, 28 December 2026: "i can still right click+drag before placing to rotate the whole intersection before freezing right?" "after freezing i can use the rotate slider". What is bent keeps its shape.</summary>
    private static string TurnsAlong()
    {
        Func<V, double, V> turn = (v, a) => new V(v.x * Math.Cos(a) + v.z * Math.Sin(a), v.z * Math.Cos(a) - v.x * Math.Sin(a));
        foreach (string type in new[] { "Cloverleaf", "Turbine", "Semi-directional T", "Diamond" })
        {
            var p = new Player(Play.Land(0, 5)); p.Pick(type); p.See(new V()); p.Over(new V(60, 0)); p.Run(3); p.Over(new V()); p.Rest(); double from = p.Choice.rotation; p.tool.secondaryApplyAction.pressed = true; p.Frame(); var m = Game.Input.InputManager.instance.mousePosition; for (int i = 1; i <= 8; i++) { p.Point(new V(m.x + 20 * i, m.y)); p.Frame(); } p.tool.secondaryApplyAction.pressed = false; p.Frame(); p.Rest();
            if (Math.Abs(p.Choice.rotation - from) < 5) return type + ": the right button does not turn it before it is placed"; p.Click(); p.Rest(); if (!p.tool.Placed) return type + " can't be placed";
            var h = p.tool.Plan.ends.First(x => x.own.EndsWith("A_ahead", StringComparison.Ordinal)); V at = p.tool.Target.at, u = (h.at.Flat - at) * (1 / (h.at.Flat - at).Length); string no = Take(p, h.own, h.at.Flat + new V(u.z, -u.x) * 150); if (no != null || !p.Good) return $"{type}: {no ?? "red"}";
            var was = p.tool.Plan; double r = p.Choice.rotation; foreach (double by in new[] { 40.0, 130, 0 })
            {
                p.tool.Set("rotation", r + by); p.Rest(); if (!p.Good) return $"{type}, turned by {by}: red: {p.Why}"; var now = p.tool.Plan; double a = by * Math.PI / 180;
                foreach (var e in was.ends) { V want = turn(e.at.Flat - at, a), is_ = now.ends.First(x => x.own == e.own).at.Flat - at; if ((want - is_).Length > 6) return $"{type}, turned by {by}: {e.own} lies {(want - is_).Length:0} m beside where it belongs"; }
                // On the lines themselves, and to the nearest place of the other line: where a road is cut into pieces may differ.
                Func<Drawn.Road, double, V> on = (x, t) => { var c = x.curve; double o = 1 - t; return c[0].Flat * (o * o * o) + c[1].Flat * (3 * o * o * t) + c[2].Flat * (3 * o * t * t) + c[3].Flat * (t * t * t); };
                foreach (var road in was.roads) { var other = now.roads.Where(x => x.track == road.track).SelectMany(x => Enumerable.Range(0, 41).Select(i => on(x, i / 40.0))).ToList(); V q = turn(on(road, 0.5) - at, a) + at; double off = other.Count == 0 ? 999 : other.Min(x => (x - q).Length); if (off > 10) return $"{type}, turned by {by}: {road.track} lies {off:0} m beside where it belongs"; }
            }
        }
        return null;
    }

    /// <summary>What stands beside the pointer once an end is pulled further than it goes: out, in past the middle of the interchange, to the side, and nothing while it follows.</summary>
    private static string StopsSay()
    {
        foreach (var mode in new[] { Legs.Curve, Legs.Straight }) foreach (var d in new (double out_, double side, string says)[] { (3000, 0, "LONGEST"), (-250, 0, "SHORTEST"), (-900, 0, "SHORTEST"), (0, 900, mode == Legs.Curve ? "BEND_ROOM" : null), (0, 60, null) })
        {
            var p = new Player(Play.Land(0, 5)); p.Pick("Cloverleaf"); if (!p.Place(new V())) return "can't be placed"; p.See(p.tool.Target.at); p.tool.Set("legs", (int)mode); p.Run(8);
            var h = p.Points().First(x => x.knob == Settings.kStub); V u = h.at.Flat * (1 / h.at.Flat.Length), by = u * d.out_ + new V(u.z, -u.x) * d.side;
            p.Point(p.Stands(h)); p.Run(4); p.Hold(true); p.Frame(); if (p.Get<Drawn.Handle?>("m_Dragged") == null) return "the end can't be taken"; V at = p.Get<V>("m_Pulled"); for (int i = 1; i <= 10; i++) { p.Over(at + by * (i / 10.0)); p.Run(0.1); } for (int k = 0; k < 6; k++) p.Run(0.5);
            string says = p.tool.Unbent ?? p.tool.AtLimit; if (says != d.says) return $"{mode}, {d.out_} out and {d.side} aside: says {says ?? "nothing"} instead of {d.says ?? "nothing"}";
        }
        return null;
    }

    /// <summary>R, 28 December 2026: "it's often big mousemovements to the extremes that seem to break things the most." Each kind of point is flicked far out and back in one pull.</summary>
    private static string BacksOut()
    {
        foreach (string type in new[] { "Cloverleaf", "Cloverstack", "Turbine" })
        {
            var p = new Player(Play.Land(0, 5)); p.Pick(type); if (!p.Place(new V())) return type + " can't be placed"; p.See(p.tool.Target.at); p.Run(12); var was = p.tool.Plan; string told = p.Choice.Told(); int steps = p.Get<Steps>("m_Steps").Count;
            foreach (var h in p.Points().Where(x => x.own != null || x.knob == Drawn.kBend).GroupBy(x => x.knob).Select(g => g.First()).ToList()) foreach (double far in new[] { 900.0, -900 })
            {
                V out1 = h.at.Flat * (1 / h.at.Flat.Length), by = h.knob == Settings.kStub || h.knob == Drawn.kBend ? new V(out1.z, -out1.x) * far : out1 * far; p.Point(p.Stands(h)); p.Run(8); p.Point(p.Stands(h)); p.Run(2); p.Hold(true); p.Frame(); if (p.Get<Drawn.Handle?>("m_Dragged") == null) return $"{type}, {h.knob}: can't be taken"; V at = p.Get<V>("m_Pulled");
                foreach (V to in new[] { by, by * 0.5, new V() }) { p.Over(at + to); p.Run(0.15); } if (!ReferenceEquals(p.tool.Plan, was)) return $"{type}, {h.knob} by {far}: another shape back at the start"; p.Hold(false); p.Frame(); p.Rest();
                if (!ReferenceEquals(p.tool.Plan, was)) return $"{type}, {h.knob} by {far}: another shape after letting go"; if (p.Choice.Told() != told) return $"{type}, {h.knob} by {far}: other settings"; if (p.Get<Steps>("m_Steps").Count != steps) return $"{type}, {h.knob} by {far}: a step for Undo";
            }
        }
        return null;
    }

    /// <summary>Red, pulled out and brought back to where it was: the same red shape stays on the map, with its reason and no step for Undo. It lives only in the last answer, and that was thrown away. Then the next change works as before.</summary>
    private static string RedBack()
    {
        int all = 0; foreach (var c in new (string type, string row, double v, double rough, int seed)[] { ("Stack", "fix:max_height", 10, 0, 5), ("Cloverleaf", "fix:max_height", 6, 0, 5), ("Turbine", "fix:max_height", 10, 0, 5), ("Cloverstack", "fix:max_height", 10, 0, 5), ("Stack", null, 0, 12, 5) })
        {
            var p = new Player(Play.Land(c.rough, c.seed)); p.Pick(c.type); if (!p.Place(new V())) return c.type + " can't be placed"; if (c.row != null) { p.tool.Set(c.row, c.v); p.Rest(); } p.See(p.tool.Target.at); p.Run(12); var was = p.tool.Plan; if (was == null || !was.Broken) return $"{c.type}: not red at the start"; string told = p.Choice.Told(), why = p.tool.Refused?.said; int steps = p.Get<Steps>("m_Steps").Count;
            foreach (var h in p.Points().Where(x => x.own != null || x.knob == Drawn.kBend).GroupBy(x => x.knob).Select(g => g.First()).ToList()) for (int how = 0; how < 3; how++)
            {
                // Slowly near by, quickly far out, and twice out and back in one pull with a change of a setting in between, which doesn't count while a point is held.
                V u = h.at.Flat * (1 / h.at.Flat.Length), by = (h.knob == Settings.kStub || h.knob == Drawn.kBend ? new V(u.z, -u.x) : u) * (how == 1 ? 700 : 40); string where = $"{c.type}, rough {c.rough}, {h.knob}, {how}"; p.Point(p.Stands(h)); p.Run(8); p.Point(p.Stands(h)); p.Run(2); p.Hold(true); p.Frame(); if (p.Get<Drawn.Handle?>("m_Dragged") == null) { p.Hold(false); p.Rest(); continue; }
                all++; V at = p.Get<V>("m_Pulled"); foreach (V to in how == 2 ? new[] { by, new V(), by * -1, new V() } : new[] { by, by * 0.5, new V() }) { p.Over(at + to); p.Run(how == 1 ? 0.12 : 0.5); if (how == 2) { p.tool.Set("undo", 1); p.tool.Set("gap", 30); } }
                if (!ReferenceEquals(p.tool.Plan, was)) return where + ": another shape back at the start"; p.Hold(false); p.Frame(); p.Rest(); if (!ReferenceEquals(p.tool.Plan, was)) return where + ": " + (p.tool.Plan == null ? "gone" : "another shape") + " after letting go";
                if (p.tool.Refused?.said != why) return where + ": another reason: " + p.tool.Refused?.said; if (p.Choice.Told() != told) return where + ": other settings"; if (p.Get<Steps>("m_Steps").Count != steps) return where + ": a step for Undo";
            }
            if (c.row != null) { p.tool.Set("undo", 1); p.Rest(); if (!p.Good) return c.type + ": still red after Undo: " + p.Why; }
        }
        return all < 30 ? $"only {all} pulls" : null;
    }

    /// <summary>A pull that ends where it began, taken a moment after a change: the change counts and all comes to rest. A square, a slider or Undo right after such a pull work as ever.</summary>
    private static string BackEarly()
    {
        foreach (string type in new[] { "Cloverleaf", "Turbine" })
        {
            var p = new Player(Play.Land(0, 5)); p.Pick(type); if (!p.Place(new V())) return type + " can't be placed"; p.See(p.tool.Target.at); p.Run(12);
            foreach (string next in new[] { null, "preset", "gap", "undo", "flip" }) foreach (string knob in new[] { Settings.kStub, Settings.kOuter })
            {
                p.tool.Set("rotation", p.Choice.rotation + 10); p.Run(6); var h = p.Points().FirstOrDefault(x => x.knob == knob); if (h.knob == null) { p.Rest(); continue; } string told = p.Choice.Told(); p.Point(p.Stands(h)); p.Run(2); p.Hold(true); p.Frame();
                if (p.Get<Drawn.Handle?>("m_Dragged") != null) { V at = p.Get<V>("m_Pulled"); p.Over(at + new V(40, 30)); p.Run(0.2); p.Over(at); p.Run(3); } p.Hold(false); p.Frame(); if (next != null) p.tool.Set(next, next == "preset" ? 1 : next == "gap" ? 25 : 1);
                if (!p.Rest()) return $"{type}, {knob}, then {next}: no rest: {p.Wait}"; if (p.tool.Plan == null) return $"{type}, {knob}, then {next}: gone"; if (!p.Good) return $"{type}, {knob}, then {next}: red: {p.Why}"; if (next == null && p.Choice.Told() != told) return $"{type}, {knob}: other settings"; foreach (var t in p.Trouble()) return t;
            }
        }
        return null;
    }

    /// <summary>
    /// The tightest bend of a highway or street over 20 m, measured on the pieces as they are built. After several pulls a Diamond's street had a hook of 10 to 28 m, and its highway a kink of 8 to 25 m, and both were shown as fitting (28 December 2026):
    /// the street had come round to where the highway's leg went. Such a shape isn't made, and the pulls still find one that fits.
    /// </summary>
    private static string NoKinks()
    {
        Func<Drawn, string> kink = d =>
        {
            foreach (var r in d.roads.Where(r => r.track == "road" || r.track != null && r.track.Length == 2 && (r.track[1] == '+' || r.track[1] == '-')))
            {
                var c = r.curve; var l = new List<V> { c[0].Flat }; for (int i = 1; i <= 200; i++) { double t = i / 200.0, u = 1 - t; V q = c[0].Flat * (u * u * u) + c[1].Flat * (3 * u * u * t) + c[2].Flat * (3 * u * t * t) + c[3].Flat * (t * t * t); if ((q - l[l.Count - 1]).Length >= 10) l.Add(q); }
                for (int i = 0; i + 2 < l.Count; i++) { V a = l[i + 1] - l[i], b = l[i + 2] - l[i + 1]; double turn = Math.Abs(Math.Atan2(a.x * b.z - a.z * b.x, a.Dot(b))), least = r.track == "road" ? 65 : 140; if (turn * least > 10) return $"{r.track} bends at {10 / turn:0} m near {l[i + 1].x:0} {l[i + 1].z:0}"; }
            }
            return null;
        };
        foreach (var c in new (string name, double rough, int seed, (string point, bool shift, double aside, double along)[] pulls)[]
        {
            ("street", 12, 34, new[] { ("road", false, -142.3, 0.0), ("undone", false, 47.6, 0), ("leg_length@A_behind", false, 280, -37.7) }),
            ("highway", 0, 33, new[] { ("leg_length@road_behind", true, -222.6, -63.2), ("second_bend_behind_radius", false, 110.6, 0), ("leg_length@road_ahead", false, 234.7, 37.5), ("bend_behind_radius", false, -105.4, 0) })
        })
        {
            var p = new Player(Play.Land(c.rough, c.seed)); p.Pick("Diamond"); if (!p.Place(new V())) return c.name + ": can't be placed"; p.See(p.tool.Target.at); p.Rest(); string first = p.Choice.Told(), had = kink(p.tool.Plan); if (had != null) return $"{c.name}, new: {had}";
            foreach (var x in c.pulls)
            {
                var all = p.Points(); var mids = all.Where(h => h.knob == Drawn.kBend); bool end = x.point.StartsWith(Settings.kStub, StringComparison.Ordinal); var was = p.tool.Plan;
                var on = (end ? all.Where(h => h.own == x.point) : x.point == "road" ? mids.Where(h => h.track == "road").OrderBy(h => h.at.x) : x.point == "undone" ? mids.Where(h => h.track != "road").OrderByDescending(h => h.at.z) : mids.Where(h => h.bend == x.point)).ToList(); if (on.Count == 0) return $"{c.name}: no point {x.point}";
                var h = on[0]; V way = end && c.name == "highway" ? h.way : h.at.Flat * (1 / h.at.Flat.Length), dir = !end && h.pull != null ? h.pull.Value : new V(way.z, -way.x); if (!p.Pull(h, dir * x.aside + way * x.along, 0.4, x.shift)) return $"{c.name}: {x.point} can't be taken"; p.Rest(); if (x.point == "undone") { p.tool.Set("undo", 1); p.Rest(); }
                if (!p.Good) return $"{c.name}, {x.point}: red: {p.Why}"; string now = kink(p.tool.Plan); if (now != null) return $"{c.name}, {x.point}: {now}";
                // Beyond their ends the highway and the street may cross once more. For that the street got 710 m longer, though the highway ends before.
                if (c.name == "street" && x.point == "leg_length@A_behind") foreach (var e in was.ends.Where(e => e.leg[0] != 'A')) { double off = (p.tool.Plan.ends.First(o => o.own == e.own).at.Flat - e.at.Flat).Length; if (off > 60) return $"{c.name}, {x.point}: {e.own} moved {off:0} m"; }
            }
            if (p.Choice.Told() == first) return c.name + ": nothing was bent";
        }
        return null;
    }

    /// <summary>How far the other road ends went, or why it is wrong already. was: before the pull.</summary>
    private static string OthersWent(Player p, Drawn was, string own, double most)
    {
        if (!p.Good) return "red: " + p.Why; var now = p.tool.Plan.ends; if (now.All(e => e.own != own)) return "its end is gone";
        foreach (var e in was.ends.Where(e => e.own != own)) { var at = now.Where(o => o.own == e.own).ToList(); if (at.Count == 0) return e.own + " is gone"; double off = (at[0].at.Flat - e.at.Flat).Length; if (off > most) return $"{e.own} went {off:0} m"; }
        return null;
    }

    /// <summary>
    /// R, 29 December 2026: "Dragging out one road very often causes the other ends to follow as if symetrical editing is applied somehow. Can't have that. makes the whole thing useless." All ends shared one length while the mouse was near the line. So for every type:
    /// each kind of end pulled far out, aside and both, plain and with Shift, also when another one was pulled out before. The others stay where they are; a small interchange may grow by a few metres for a bend. Then another tile is clicked, and that begins with short ends.
    /// Every second type stands on hills. ALL=1 prints how far they went, TYPE is one type. In four parts, which can run side by side.
    /// </summary>
    private static string OnlyOneEnd(int part)
    {
        bool all = Environment.GetEnvironmentVariable("ALL") != null; string one = Environment.GetEnvironmentVariable("TYPE"); int n = -1, late = 0;
        foreach (string type in Catalog.Tiles.Where(t => t.type != null).Select(t => t.type))
        {
            n++; if (one == null ? n % 4 != part : type != one || part != 0) continue; int rough = n % 8 < 4 ? 0 : 5;
            foreach (var (what, ahead, aside, shift, most) in new[] { ("out", 250.0, 0.0, false, 5.0), ("out with Shift", 250, 0, true, 5), ("aside", 0, 120, false, 16), ("aside with Shift", 0, -120, true, 16), ("far", 400, 300, false, 16), ("inward", -150, 0, false, 5) })
            {
                var p = new Player(Play.Land(rough, 5)); p.Pick(type); if (!p.Place(new V())) return type + " can't be placed"; if (!p.Good) break; p.See(p.tool.Target.at); p.Run(12); double general = p.tool.Plan.used.TryGetValue(Settings.kStub, out double l) ? l : 0; var told = new List<string>();
                foreach (string own in p.tool.Plan.ends.GroupBy(e => e.leg[0]).Select(g => g.First().own).ToList()) // one of each road, one after the other, so the second finds the first one long
                {
                    var was = p.tool.Plan; var h = (p.Points() ?? new List<Drawn.Handle>()).FirstOrDefault(x => x.own == own); if (h.own == null) return $"{type}, {what}: no point at {own}"; if (!p.Pull(h, h.way * ahead + new V(h.way.z, -h.way.x) * aside, 0.5, shift)) return $"{type}, {what}: {own} can't be taken"; p.Rest();
                    string no = OthersWent(p, was, own, all ? 9999 : most); if (no != null) return $"{type}{(rough > 0 ? " on hills" : "")}, {what}, {own}: {no}"; double off = was.ends.Where(e => e.own != own).Select(e => (p.tool.Plan.ends.First(o => o.own == e.own).at.Flat - e.at.Flat).Length).DefaultIfEmpty(0).Max(), miss = (p.tool.Plan.ends.First(e => e.own == own).at.Flat - h.at.Flat - h.way * ahead - new V(h.way.z, -h.way.x) * aside).Length;
                    told.Add($"{own.Substring(own.IndexOf('@') + 1)} {off:0}, {miss:0} beside the mouse"); if (!all && aside == 0 && ahead > 0 && miss > 15 && ++late > 2 /* a busy computer runs out of time now and then */) return $"{type}, {what}, {own}: it ends {miss:0} m beside the mouse"; if (p.Choice.Fixed(Settings.kStub, out double now)) return $"{type}, {what}, {own}: the length of all ends is {now:0} now"; p.See(p.tool.Target.at); p.Run(12);
                }
                if (all) Console.WriteLine($"  {type}{(rough > 0 ? " on hills" : "")}, {what}: {string.Join("; ", told)}"); if (what != "out") continue;
                string other = type == "Trumpet" ? "Semi-directional T" : "Trumpet"; p.Pick(other); p.Rest(); if (p.tool.Plan == null) return $"{type}, then {other}: nothing"; var longer = p.tool.Plan.ends.Where(e => e.value > 31).ToList(); if (longer.Count > 0) return $"{type}, then {other}: {longer[0].own} is {longer[0].value:0} m long";
            }
        }
        return null;
    }

    /// <summary>One pull with Shift made another road 300 to 770 m longer: far beyond their ends the two lines crossed, and the other road was built that far to pass over there (also in 6b64080e, before the bend; found on 28 December 2026).</summary>
    private static string ShiftOneEnd()
    {
        int all = 0; foreach (string type in new[] { "Diverging diamond", "Diamond", "Dogbone", "Folded diamond", "Partial cloverleaf B" }) foreach (var by in new[] { (86.0, -48.0), (-300, 0), (150, 60) })
        {
            var p = new Player(Play.Land(0, 1)); p.Pick(type); if (!p.Place(new V())) return type + " can't be placed"; p.See(p.tool.Target.at); p.Rest(); var ends = p.Points().Where(h => h.knob == Settings.kStub && h.own != null).ToList();
            foreach (string own in new[] { ends.First(h => h.leg[0] == 'A').own, ends.First(h => h.leg[0] != 'A').own })
            {
                var was = p.tool.Plan; var h = p.Points().First(x => x.own == own); if (!p.Pull(h, new V(h.way.z, -h.way.x) * by.Item1 + h.way * by.Item2, 0.5, true)) return $"{type}: {own} can't be taken"; p.Rest(); all++;
                string no = OthersWent(p, was, own, 16); if (no != null) return $"{type}, {own} by {by}: {no}"; foreach (var x in was.used) if (x.Key.IndexOf('@') < 0 && p.tool.Plan.used.TryGetValue(x.Key, out double size) && Math.Abs(size - x.Value) > 1) return $"{type}, {own} by {by}: {x.Key} went from {x.Value:0.#} to {size:0.#}"; for (int i = 0; i < 3 && p.tool.Undoes == "step"; i++) { p.tool.Set("undo", 1); p.Rest(); }
            }
        }
        return all < 30 ? $"only {all} pulls" : null;
    }

    /// <summary>Whoever pulls the end of a red interchange mostly wants to give it the room that it lacks. In two recorded pulls it stood still until it was let go, because a red one has all its ends elsewhere after each step, and that counted as other ends that are carried along.</summary>
    private static string RedFollows()
    {
        var set = typeof(Choice).GetField("m_Own", BindingFlags.NonPublic | BindingFlags.Instance);
        foreach (string type in new[] { "Turbine", "Cloverleaf" }) foreach (bool shift in new[] { false, true })
        {
            string what = type + (shift ? ", with Shift" : ""); var p = new Player(new FakeCity()); p.Pick(type); if (!p.Place(new V())) return type + " can't be placed"; p.Rest(); var own = (Dictionary<string, double>)set.GetValue(p.Choice);
            for (int i = 1; i <= 4; i++) { own["outer_distance@right" + i] = 700; own["outer_inside@right" + i] = 0; } p.Call("Change"); p.Run(5); p.Rest(); var was = p.tool.Plan; if (was == null || !was.Broken || was.ends.Count == 0) return what + ": not red at the start";
            var h = was.ends.First(x => x.leg == "A_ahead"); p.See(h.at.Flat); p.Run(40); p.Point(p.Stands(h)); p.Run(8); p.Keys(shift, false); p.Run(1); p.Hold(true); p.Frame(); if (p.Get<Drawn.Handle?>("m_Dragged") == null) return what + ": can't be taken";
            V from = p.Get<V>("m_Pulled"); var seen = new HashSet<Drawn>(); for (int i = 1; i <= 20; i++) { p.Over(from + h.way * (i * 8)); p.Run(0.06); if (p.tool.Plan != null && p.tool.Plan != was) seen.Add(p.tool.Plan); } p.Hold(false); p.Frame(); p.Keys(false, false); p.Rest(); if (seen.Count < 4) return $"{what}: {seen.Count} shapes while the end was pulled out by 160 m";
        }
        return null;
    }

    /// <summary>In a session of the owner a plain pull of 39 m at an end that was an S moved the road 129 m aside at once, because it became one curve. It stays an S, until it is pulled straight or everything is reset.</summary>
    private static string StaysS()
    {
        foreach (string type in new[] { "Cloverleaf", "Stack", "Trumpet", "Diamond" })
        {
            var p = new Player(new FakeCity()); p.Pick(type); if (!p.Place(new V())) return type + " can't be placed"; p.See(new V()); p.Rest(); var h = p.Points().First(x => x.knob == Settings.kStub && x.leg == "A_ahead"); V side = new V(h.way.z, -h.way.x); double far = h.at.Flat.Length + 250; Func<V, V> at = v => h.way * v.x + side * v.z;
            Func<Drawn, List<V>> road = d => d.roads.Where(r => r.track == "A+").SelectMany(r => { var c = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); return Enumerable.Range(0, 11).Select(i => c.At(i / 10.0).Flat); }).ToList();
            Func<double> turned = () => { var d = p.tool.Plan; var e = d.ends.First(x => x.own == h.own); var tip = d.roads.Where(r => r.track == "A+").SelectMany(r => new[] { (r.curve[0], r.curve[1]), (r.curve[3], r.curve[2]) }).OrderBy(x => (x.Item1.Flat - e.at.Flat).Length).First(); V on = tip.Item1.Flat - tip.Item2.Flat; return Math.Atan2(on.Dot(side), on.Dot(h.way)) * 180 / Math.PI; };
            Func<V, bool, string> pull = (to, shift) => { p.See(new V()); p.Run(20); var now = p.Points().First(x => x.own == h.own); if (!p.Pull(now, at(to) - now.at.Flat, 1, shift)) return "can't be taken"; p.Rest(); return p.Good ? null : "red: " + p.Why; };
            string no = pull(new V(far, far * 0.25), true); if (no != null) return $"{type}, with Shift: {no}"; if (Math.Abs(turned()) > 6) return $"{type}: no S, its end has turned by {turned():0} degrees"; var was = road(p.tool.Plan);
            no = pull(new V(far + 30, far * 0.25 + 25), false); if (no != null) return $"{type}, pulled again: {no}"; var then = road(p.tool.Plan); double most = then.Max(x => was.Min(y => (y - x).Length)); if (Math.Abs(turned()) > 6 || most > 60) return $"{type}: pulled again by 39 m its road moves {most:0} m, and its end has turned by {turned():0} degrees";
            no = pull(new V(far, 0), false) ?? pull(new V(far, far * 0.25), false); if (no != null) return $"{type}, straight and aside again: {no}"; if (turned() < 22) return $"{type}: pulled straight and then aside it is no curve, its end has turned by {turned():0} degrees";
        }
        return null;
    }

    /// <summary>Owner, 29 December 2026: "normal curve for bend and shift for the s-type thingy". The end comes to the mouse either way. In one curve it points twice as far aside as it lies, and an S ends in the direction in which it began.</summary>
    private static string CurveAndS()
    {
        foreach (string type in new[] { "Cloverleaf", "Stack", "Trumpet", "Diamond" }) foreach (bool shift in new[] { false, true }) foreach (int side in new[] { 1, -1 })
        {
            var p = new Player(new FakeCity()); p.Pick(type); if (!p.Place(new V())) return type + " can't be placed"; p.See(new V()); p.Rest(); var h = p.Points().First(x => x.knob == Settings.kStub && x.leg == "A_ahead"); double far = h.at.Flat.Length + 250; V to = h.way * far + new V(h.way.z, -h.way.x) * (far * 0.25 * side); var was = p.tool.Plan; string what = $"{type}{(shift ? " with Shift" : "")}, side {side}";
            if (!p.Pull(h, to - h.at.Flat, 1, shift)) return what + ": can't be taken"; p.Rest(); if (!p.Good) return what + ": red: " + p.Why; var d = p.tool.Plan; var e = d.ends.First(x => x.own == h.own); if ((e.at.Flat - to).Length > 15) return $"{what}: {(e.at.Flat - to).Length:0} m beside the mouse"; string no = OthersWent(p, was, h.own, 16); if (no != null) return what + ": " + no;
            var tip = d.roads.Where(r => r.track == "A+").SelectMany(r => new[] { (r.curve[0], r.curve[1]), (r.curve[3], r.curve[2]) }).OrderBy(x => (x.Item1.Flat - e.at.Flat).Length).First(); V on = tip.Item1.Flat - tip.Item2.Flat; double turned = Math.Atan2(on.Dot(new V(h.way.z, -h.way.x)), on.Dot(h.way)) * side * 180 / Math.PI;
            if (shift ? Math.Abs(turned) > 6 : turned < 22) return $"{what}: its end has turned by {turned:0} degrees";
        }
        return null;
    }

    /// <summary>The second highway of a Turbine ends 11 m up. A road on the ground 60 m further on is out of reach: let go there it is as before, and not red. 350 m further on it joins.</summary>
    private static string TooHigh()
    {
        foreach (double ahead in new[] { 60.0, 350 })
        {
            var p = new Player(new FakeCity()); p.Pick("Turbine"); if (!p.Place(new V())) return "a Turbine can't be placed"; var e = p.tool.Plan.ends.First(x => x.own.EndsWith("B_ahead")); V open = e.at.Flat + e.way * ahead; var city = new FakeCity(); city.Highway(open, open + e.way * 600); p = new Player(city); p.Pick("Turbine"); if (!p.Place(new V())) return "it can't be placed beside a highway"; p.See(new V()); p.Rest();
            var h = p.Points().First(x => x.own == e.own); if (!p.Pull(h, open - h.at.Flat, 1)) return "it can't be taken"; p.Rest(); if (!p.Good) return $"{ahead:0} m further on it is red: {p.Why}"; int joined = p.tool.Plan.snapped.Count; if (joined != (ahead < 100 ? 0 : 1)) return $"{ahead:0} m further on {joined} joined";
        }
        return null;
    }

    /// <summary>A bent street that comes close to the place where the highway's end was pulled ended there as well, 260 m further on (28 December 2026).</summary>
    private static string NotToOthers()
    {
        foreach (string type in new[] { "Dogbone", "Double roundabout" })
        {
            var p = new Player(Play.Land(0, 2)); p.Pick(type); if (!p.Place(new V())) return type + " can't be placed"; p.See(p.tool.Target.at); p.Rest(); var ends = p.Points().Where(h => h.knob == Settings.kStub && h.own != null).ToList(); var a = ends.First(h => h.leg == "A_ahead"); int close = 0;
            foreach (var e in ends.Where(h => h.leg[0] != 'A'))
            {
                // The street is bent towards the highway's end, and then that is pulled towards the street, until the street's line passes by.
                V side = a.way; if (!p.Pull(p.Points().First(h => h.own == e.own), side * 190 - e.way * 40, 0.5)) return $"{type}: {e.own} can't be taken"; p.Rest();
                foreach (double far in new[] { 180.0, 100, 100 }) { var was = p.tool.Plan; var h = p.Points().First(x => x.own == a.own); if (!p.Pull(h, e.way * far, 0.5)) return type + ": the highway's end can't be taken"; p.Rest(); string no = OthersWent(p, was, a.own, 45); if (no != null) return $"{type}, {e.own} bent, {far}: {no}"; close++; }
                p.tool.Set("reset", 1); p.Rest();
            }
            if (close < 6) return $"{type}: only {close} pulls";
        }
        return null;
    }

    /// <summary>An arm of a Y that was bent past the crossing was taken for the other one, so a pull of its end bent that (28 December 2026).</summary>
    private static string ArmsKeep()
    {
        int all = 0, bent = 0; foreach (string type in new[] { "Narrow Y", "Evenly split Y", "Full Y" }) foreach (string leg in new[] { "A_behind", "A_ahead" }) foreach (int side in new[] { 1, -1 })
        {
            var p = new Player(Play.Land(0, 1)); p.Pick(type); if (!p.Place(new V())) return type + " can't be placed"; p.See(p.tool.Target.at); p.Rest(); var first = p.tool.Plan.ends.ToDictionary(e => e.own, e => e.leg); string own = first.First(x => x.Value == leg).Key; V start = p.tool.Plan.ends.First(e => e.own == own).at.Flat;
            foreach (double by in new[] { 300.0, 300, 300, -60 })
            {
                var h = p.Points().First(x => x.own == own); if (!p.Pull(h, new V(h.way.z, -h.way.x) * by * side, 0.5)) return $"{type}: {own} can't be taken"; p.Rest(); all++; if (!p.Good) return $"{type}, {own}, {by * side}: red: {p.Why}";
                foreach (var e in p.tool.Plan.ends) if (e.leg != first[e.own]) return $"{type}, {own}, {by * side}: {e.own} counts as {e.leg}"; if ((p.tool.Plan.ends.First(e => e.own == own).at.Flat - start).Length > 150) bent++;
            }
        }
        return bent < all / 2 ? $"only {bent} of {all} are bent" : null;
    }

    /// <summary>One arm of a Narrow Y was pulled on to the other, and the ramp between them crossed itself, 2 to 6 m apart in height (28 December 2026). Another way to lay it gives a turn without that.</summary>
    private static string NoLoops()
    {
        int all = 0; var steps = new (string point, bool shift, double aside, double along)[] { ("bend_radius", false, -59.2, 0), ("second_bend_radius", false, -88.3, 0), ("second_bend_radius", false, 122, 0), ("leg_length@B_behind", false, -513.7, -39.9), ("leg_length@B_behind", true, 616.4, 28.8) };
        foreach (bool bent in new[] { true, false }) foreach (string own in new[] { "leg_length@A_ahead", "leg_length@A_behind" }) foreach (double by in new[] { 300, -300, 491.1, -491.1, 700, -700 })
        {
            var p = new Player(Play.Land(0, 71)); p.Pick("Narrow Y"); if (!p.Place(new V())) return "can't be placed"; p.See(p.tool.Target.at); p.Rest(); string where = $"{(bent ? "bent, " : "")}{own} {by}";
            foreach (var x in (bent ? steps : steps.Take(0)).Concat(new[] { (own, false, by, -10.5) }))
            {
                var h = p.Points().FirstOrDefault(e => e.own == x.Item1 || e.knob == Drawn.kBend && e.bend == x.Item1); if (h.knob == null) return $"{where}: no point {x.Item1}"; V way = h.way, dir = h.knob == Drawn.kBend && h.pull != null ? h.pull.Value : new V(way.z, -way.x);
                if (!p.Pull(h, dir * x.Item3 + way * x.Item4, 0.6, x.Item2, false)) return $"{where}: {x.Item1} can't be taken"; p.Run(1.2); p.Hold(false); p.Frame(); p.Keys(false, false); p.Rest(); if (!p.Good) return $"{where}, {x.Item1}: red: {p.Why}";
            }
            all++;
            foreach (var g in p.tool.Plan.roads.Where(r => r.track != null && r.track.Contains("across")).GroupBy(r => r.track))
            {
                var l = g.SelectMany(r => Enumerable.Range(0, 10).Select(i => { double t = i / 10.0; var c = r.curve; return (from: At(c, t), to: At(c, t + 0.1)); })).ToList();
                for (int i = 0; i < l.Count; i++) for (int j = i + 1; j < l.Count; j++)
                {
                    V a = l[i].to - l[i].from, b = l[j].to - l[j].from, c = l[j].from - l[i].from; double turn = a.Cross(b); if (Math.Abs(turn) < 1e-9) continue; double u = c.Cross(b) / turn, v = c.Cross(a) / turn;
                    if (u > 0.01 && u < 0.99 && v > 0.01 && v < 0.99) return $"{where}: {g.Key} crosses itself near {l[i].from.x:0} {l[i].from.z:0}";
                }
            }
        }
        return all < 24 ? $"only {all} pulls" : null;
        V At(P[] c, double t) { double u = 1 - t; return c[0].Flat * (u * u * u) + c[1].Flat * (3 * u * u * t) + c[2].Flat * (3 * u * t * t) + c[3].Flat * (t * t * t); }
    }

    /// <summary>One arm of a Narrow Y was pulled over the other, with bridges of 11 to 32 m, and that counted as good (29 December 2026). The steps are those of a session with fast pulls, and its last one brought the arms across.</summary>
    private static string ArmsApart()
    {
        int all = 0, bent = 0; string a = "leg_length@A_ahead", b = "leg_length@A_behind", c = "leg_length@B_behind"; var steps = new (string point, bool shift, double aside, double along)[]
        {
            (b, true, 286.7, -8.7), (c, false, 193.2, -18.9), (c, false, 264, 63.4), ("bend_radius", false, -158.8, 0), (b, true, 301.9, 29.9), ("bend_behind_radius", false, 59.5, 0), ("bend_behind_radius", false, 93.3, 0), (b, false, -53.5, 63.3), ("bend_behind_radius", false, 64.5, 0),
            ("bend_behind_radius", false, -32.9, 0), (b, false, 284.4, -53.6), ("bend_behind_radius", false, -50.9, 0), ("bend_behind_radius", false, 118.2, 0)
        };
        foreach (bool first in new[] { true, false }) foreach (bool shift in new[] { false, true }) foreach (string own in new[] { a, b }) foreach (double by in new[] { first ? -263.6 : -600, 600 })
        {
            if (first && (shift || own != a || by > 0)) continue; var start = first ? steps : steps.Take(0).ToArray();
            var p = new Player(Play.Land(0, 2)); p.Pick("Narrow Y"); if (!p.Place(new V())) return "can't be placed"; p.See(p.tool.Target.at); p.Rest(); string where = $"after {start.Length}, {(shift ? "Shift, " : "")}{own} {by}"; V at = new V();
            foreach (var y in start.Concat(new[] { (own, shift, by, -13.8), (own, shift, by, -13.8) }))
            {
                var h = p.Points().FirstOrDefault(e => e.own == y.Item1 || e.knob == Drawn.kBend && e.bend == y.Item1); if (h.knob == null) return $"{where}: no point {y.Item1}"; V way = h.way, dir = h.knob == Drawn.kBend && h.pull != null ? h.pull.Value : new V(way.z, -way.x);
                if (h.own == own) at = h.at.Flat; if (!p.Pull(h, dir * y.Item3 + way * y.Item4, 0.6, y.Item2, false)) return $"{where}: {y.Item1} can't be taken"; p.Run(1.2); p.Hold(false); p.Frame(); p.Keys(false, false); p.Rest(); if (!p.Good) return $"{where}, {y.Item1}: red: {p.Why}";
                string over = Across(p.tool.Plan); if (over != null) return $"{where}, {y.Item1} {y.Item3}: {over}";
            }
            all++; if ((p.Points().First(e => e.own == own).at.Flat - at).Length > 100) bent++;
        }
        return bent < all / 4 ? $"only {bent} of {all} went along" : null;
    }
    /// <summary>Which two directions of a highway cross, by the roads as they will be built. Null where none do.</summary>
    private static string Across(Drawn plan)
    {
        var l = plan.roads.Where(r => r.track != null && System.Text.RegularExpressions.Regex.IsMatch(r.track, @"^[AB][+-]")).SelectMany(r => Enumerable.Range(0, 10).Select(i => (r.track, from: At(r.curve, i / 10.0), to: At(r.curve, i / 10.0 + 0.1)))).ToList();
        for (int i = 0; i < l.Count; i++) for (int j = i + 1; j < l.Count; j++) if (l[i].track != l[j].track)
        {
            V a = l[i].to - l[i].from, b = l[j].to - l[j].from, c = l[j].from - l[i].from; double turn = a.Cross(b); if (Math.Abs(turn) < 1e-9) continue; double u = c.Cross(b) / turn, v = c.Cross(a) / turn;
            if (u > 0.01 && u < 0.99 && v > 0.01 && v < 0.99) return $"{l[i].track} crosses {l[j].track} near {l[i].from.x:0} {l[i].from.z:0}";
        }
        return null;
        V At(P[] c, double t) { double u = 1 - t; return c[0].Flat * (u * u * u) + c[1].Flat * (3 * u * u * t) + c[2].Flat * (3 * u * t * t) + c[3].Flat * (t * t * t); }
    }

    /// <summary>A middle point that is pulled to where nothing fits keeps the last shape that did, as a road end does, and doesn't end red.</summary>
    private static string MiddleStops()
    {
        int all = 0; foreach (string type in new[] { "Turbine", "Single point (SPUI)", "Narrow Y", "Folded diamond" })
        {
            var p = new Player(Play.Land(0, 2)); p.Pick(type); if (!p.Place(new V())) return type + " can't be placed"; p.tool.Set("roadLanes", 5); p.See(p.tool.Target.at); p.Rest(); if (!p.Good) return type + ": red from the start"; int mids = p.Points().Count(h => h.knob == Drawn.kBend);
            for (int i = 0; i < mids; i++) foreach (double by in new[] { 400.0, -700, 120 })
            {
                var l = p.Points().Where(h => h.knob == Drawn.kBend).ToList(); if (i >= l.Count) break; var h = l[i]; V u = h.pull ?? new V(h.way.z, -h.way.x); if (!p.Pull(h, u * by, 0.15)) continue; p.Rest(); all++; if (!p.Good) return $"{type}, {h.bend} by {by}: red: {p.Why}";
            }
        }
        return all < 30 ? $"only {all} pulls" : null;
    }

    /// <summary>What is shown as fitting can be built, also with every leg bent: a Dogbone's ramp had a corner of 17 m where it leaves the neck, so there was no reason on the map and no way to build it (28 December 2026).</summary>
    private static string BentBuilds()
    {
        int all = 0; foreach (double one in new[] { 130.0, -130 }) foreach (double two in new[] { 180.0, -180 })
        {
            var p = new Player(Play.Land(0, 5)); p.Pick("Dogbone"); if (!p.Place(new V())) return "can't be placed"; Func<string> bad = () => p.tool.Plan != null && !p.tool.Plan.Broken && !p.tool.Buildable ? "shown as fitting, and it can't be built: " + p.Why : null;
            foreach (var x in new[] { ("leg_length@A_behind", one), ("leg_length@A_ahead", two), ("leg_length@road_out_ahead", -two), ("leg_length@road_in_behind", -one) })
            {
                p.See(p.tool.Target.at); p.Run(12); var h = p.Points().FirstOrDefault(e => e.own == x.Item1); if (h.own == null) continue; if (!p.Pull(h, new V(h.way.z, -h.way.x) * x.Item2, 0.6)) return x.Item1 + " can't be taken"; p.Rest(); all++; string no = bad(); if (no != null) return $"{one}, {two}, {x.Item1}: {no}";
            }
            foreach (string slider in new[] { "secondBend", "bend" }) foreach (double by in new[] { 1.7, -1.7, 1 }) { p.tool.Set(slider, by); p.Rest(); all++; string no = bad(); if (no != null) return $"{one}, {two}, {slider} {by}: {no}"; }
        }
        return all < 35 ? $"only {all} changes" : null;
    }

    /// <summary>What the way back needs must not hold on the way out: a ramp pulled by 45 m stayed near to the shape from its start, not to the one shown last, and ended up to 135 m from where it does in 6b64080e. Only after more than 60 m a pull is on its way back.</summary>
    private static string AsBefore()
    {
        var p = new Player(Play.Land(0, 1)); p.Pick("Narrow Y"); if (!p.Place(new V())) return "can't be placed"; p.See(p.tool.Target.at); p.Run(12); var h = p.Points().First(x => x.own == "around_radius@left_across"); V u = h.pull ?? h.at.Flat * (1 / h.at.Flat.Length);
        Func<double, bool> fromStart = far => { p.Over(p.Get<V>("m_Pulled") + u * far); p.Run(1.0); object s = typeof(Planner).GetField("m_Now", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(p.Get<Planner>("m_Planner")); return ReferenceEquals(s.GetType().GetField("shown", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(s), p.Get<Drawn>("m_DragPlan")); };
        p.Point(p.Stands(h)); p.Run(8); p.Point(p.Stands(h)); p.Run(2); p.Hold(true); p.Frame(); if (p.Get<Drawn.Handle?>("m_Dragged") == null) return "the ramp can't be taken";
        fromStart(20); if (p.tool.Plan == p.Get<Drawn>("m_DragPlan")) return "nothing follows 20 m out"; if (fromStart(45)) return "45 m out it stays near to the shape from the start"; if (fromStart(120)) return "120 m out it stays near to the shape from the start"; if (!fromStart(45)) return "on the way back it stays near to a shape from far out";
        p.Hold(false); p.Frame(); p.Rest(); return p.Good ? null : "red: " + p.Why;
    }

    /// <summary>The highway bends as a whole and the ramps bend along, so none of a kind lies further out than the others. The other road's ends stay, the slider gives the same shape, and no other type gets red.</summary>
    private static string MiddleBends()
    {
        foreach (string type in new[] { "Cloverleaf", "Turbine", "Stack", "Diamond", "Single point (SPUI)" })
        {
            var p = new Player(Play.Land(0, 5)); p.Pick(type); if (!p.Place(new V())) return type + " can't be placed"; p.See(p.tool.Target.at); p.Run(12); var was = p.tool.Plan; var h = p.Points().First(x => x.knob == Drawn.kBend && !x.Second); V u = h.at.Flat * (1 / h.at.Flat.Length);
            if (!p.Pull(h, new V(u.z, -u.x) * 120, 0.5)) return type + ": the middle can't be taken"; p.Rest(); if (!p.Good) return $"{type}: red: {p.Why}"; var now = p.tool.Plan; double bend = p.Choice.BendOf(false, h.Behind); if (Math.Abs(bend) < 0.2) return type + ": the road is straight";
            foreach (var e in now.ends.Where(x => x.leg[0] != 'A')) { double off = (e.at.Flat - was.ends.First(x => x.own == e.own).at.Flat).Length; if (off > 40 + Math.Max(0, now.across - was.across) / 2) return $"{type}: {e.own} moved {off:0} m"; } // the small start grows for it
            if (now.across > was.across * 1.25) return $"{type}: {was.across:0} m became {now.across:0} m";
            foreach (double by in new[] { bend, 1.4, -1.4, 0 })
            {
                p.tool.Set("bend", by); p.Rest(); if (!p.Good) return $"{type}, bent by {by}: red: {p.Why}"; var l = p.tool.Plan.ramps.Where(x => x.Key.StartsWith(Settings.kOuter + "@", StringComparison.Ordinal)).Select(x => x.Value).ToList(); if (l.Count > 1 && l.Max() - l.Min() > 2) return $"{type}, bent by {by}: right turns lie {l.Min():0} to {l.Max():0} m out";
            }
        }
        return null;
    }

    /// <summary>With little time after letting go the search may not even find a red shape. Then what was grabbed comes back, also for the end of a road and for an interchange that was red already.</summary>
    private static string Empty()
    {
        double usual = Calm.s_Wait.value; try
        {
            Calm.s_Wait.value = Calm.s_Wait.least; int all = 0; foreach (string type in new[] { "Cloverleaf with C-D roads", "Turbine" })
            {
                var p = new Player(Play.Land(12, 12)); p.Pick(type); if (!p.Place(new V(0, 0))) continue; foreach (int layer in new[] { 0, 1 }) foreach (string knob in new[] { "leg_length", "outer_distance", "entry_lane" }) foreach (var by in new[] { new V(-23, 83), new V(-79, -51), new V(140, 60) })
                {
                    p.See(p.tool.Target.at); p.Run(12); if (layer == 1 && !p.Choice.Told().Contains("clearance")) { p.tool.Set("fix:clearance", 24); p.Rest(); } string before = p.Choice.Told(); var h = p.Points().FirstOrDefault(x => x.knob == knob); if (h.knob == null || !p.Pull(h, by, 0.3)) continue; all++; p.Rest(); if (p.tool.Plan == null) return $"{type}: {knob} by {by.x} {by.z}: {p.tool.Refused?.said}"; if (p.Choice.Told() != before) { p.tool.Set("undo", 1); p.Rest(); }
                }
            }
            return all < 12 ? $"only {all} pulls" : null;
        }
        finally { Calm.s_Wait.value = usual; }
    }

    /// <summary>What the log says of a pulled road end is judged by people: how far it stays short of the mouse, and whether it can be built. The end may come after the mouse only once it is let go.</summary>
    private static string LogOfEnds()
    {
        try
        {
            foreach (string type in new[] { "Narrow Y", "Diamond", "Cloverleaf" }) foreach (double far in new[] { 60.0, 150, 1200 })
            {
                TestSystem.Clock = true; string at = $"{type}, {far} m: "; var p = new Player(Play.Land(0, 3)); p.Pick(type); if (!p.Place(new V())) return at + "can't be placed"; p.See(p.tool.Target.at); p.Run(12);
                var h = p.Points().First(x => x.knob == RampSolver.Settings.kStub); V by = h.at.Flat * (far / h.at.Flat.Length), to = h.at.Flat + by; if (!p.Pull(h, by, 0.2, false, false)) return at + "not caught";
                to = h.at.Flat + p.Get<V>("m_Hand") - p.Get<V>("m_Pulled"); p.tool.Waited = null; p.Hold(false); double end = UnityEngine.Time.realtimeSinceStartup + 20; do p.Frame(); while (p.tool.Waited == null && UnityEngine.Time.realtimeSinceStartup < end); string said = p.tool.Waited; if (said == null) return at + "the log says nothing"; p.Rest();
                double off = (p.tool.Plan.ends.First(x => x.own == h.own).at.Flat - to).Length; var told = System.Text.RegularExpressions.Regex.Match(said, @"(\d+) m short"); double says = told.Success ? double.Parse(told.Groups[1].Value) : 0;
                if (Math.Abs(says - off) > 6) return at + $"it is {off:0} m from the mouse, and the log says: {said}"; if (p.Good && said.Contains("can't be built")) return at + "it can be built, and the log says: " + said;
            }
            return null;
        }
        finally { TestSystem.Clock = false; }
    }

    /// <summary>On a fast computer a ramp that was flicked 900 m out went back to the last shape that fitted, the search near that one was refused as well, and the map was empty (found by the fast sessions, 29 December 2026; also in 0.2.0). Here the solver refuses everything from the moment the ramp is let go.</summary>
    private static string NoWayBack()
    {
        try
        {
            foreach (string type in new[] { "Cloverleaf with C-D roads", "Turbine", "Stack" })
            {
                Calm.s_Solver = null; var p = new Player(Play.Land(0, 3)); p.Pick(type); if (!p.Place(new V())) return type + " can't be placed"; p.See(p.tool.Target.at); p.Run(12); string before = p.Choice.Told(); var was = p.tool.Plan.roads.Count;
                var h = p.Points().First(x => x.knob == RampSolver.Settings.kOuter || x.knob == "flyover_radius"); if (!p.Pull(h, (h.pull ?? h.at.Flat * (1 / h.at.Flat.Length)) * 60, 0.5, false, false)) return type + ": not caught"; double end = UnityEngine.Time.realtimeSinceStartup + 20; while (p.Get<Drawn>("m_Reached") == null && UnityEngine.Time.realtimeSinceStartup < end) p.Frame(); if (p.Get<Drawn>("m_Reached") == null) return type + ": the pull shows nothing";
                Calm.s_Solver = (q, better, stop) => System.Threading.Tasks.Task.FromResult("{\"plans\":[],\"rejected\":[]}"); p.Hold(false); p.Frame(); p.Rest(); if (p.tool.Plan == null) return type + ": the map is empty: " + p.tool.Refused?.said; if (p.tool.Refused != null) return type + ": it says that nothing fits: " + p.tool.Refused.said;
                Calm.s_Solver = null; if (p.tool.Undoes == "step") { p.tool.Set("undo", 1); p.Rest(); } if (!p.Good || p.Choice.Told() != before) return type + ": Undo doesn't bring back what was there"; if (p.Trouble().FirstOrDefault() is string t) return type + ": " + t;
            }
            return null;
        }
        finally { Calm.s_Solver = null; }
    }

    /// <summary>A Turbine whose outer radius was set free jumped by 155 m or more in about 1 of 10 runs (a recording of 28 December 2026): the solver was done after the tool had looked for news in that frame, so its good plan was taken for none, and other sizes gave way. Here every answer comes just then, and the same has to be asked and found as with answers between two frames.</summary>
    private static string InBetween()
    {
        try
        {
            foreach (string type in new[] { "Turbine", "Cloverleaf", "Stack" })
            {
                var asked = new List<string>[2]; var found = new string[2];
                for (int k = 0; k < 2; k++)
                {
                    Calm.s_Solver = null; var p = new Player(Play.Land(0, 3)); p.Pick(type); if (!p.Place(new V())) return type + " can't be placed"; p.See(p.tool.Target.at); p.Over(new V(20, 30)); p.Run(12);
                    var all = asked[k] = new List<string>(); var ready = new System.Threading.ManualResetEventSlim(); var go = new System.Threading.SemaphoreSlim(0); var planner = p.Get<Planner>("m_Planner"); double size = p.tool.Plan.used["outer_radius"];
                    Calm.s_Solver = async (q, better, stop) => { var c = Newtonsoft.Json.Linq.JObject.Parse(q); c.Remove("seconds"); lock (all) all.Add(c.ToString(Newtonsoft.Json.Formatting.None)); string text = await Api.Solve(q, better, stop).ConfigureAwait(false); ready.Set(); await go.WaitAsync(stop).ConfigureAwait(false); return text; };
                    Action answer = () => { if (!ready.IsSet) return; ready.Reset(); go.Release(); var clock = System.Diagnostics.Stopwatch.StartNew(); while (planner.Busy && !ready.IsSet && clock.Elapsed.TotalSeconds < 2) System.Threading.Thread.Sleep(1); };
                    if (k == 1) p.tool.applyAction.asked = answer; Action rest = () => { int calm = 0; double end = UnityEngine.Time.realtimeSinceStartup + 25; while (calm < 12 && UnityEngine.Time.realtimeSinceStartup < end) { p.Frame(); if (k == 0) answer(); calm = p.Searching ? 0 : calm + 1; } };
                    p.tool.Set("fix:" + "outer_radius", Math.Round(size) + 6); rest(); p.tool.Set("free:" + "outer_radius", 1); rest(); p.tool.applyAction.asked = null; if (!p.Good) return $"{type}: red: {p.tool.Refused?.said}";
                    found[k] = string.Join(", ", p.tool.Plan.used.Select(x => $"{x.Key} {x.Value:0.0}"));
                }
                if (asked[0].Count == 0) return type + ": nothing was asked"; if (asked[1].Count != asked[0].Count) return $"{type}: {asked[1].Count} questions, not {asked[0].Count}"; if (found[0] != found[1]) return $"{type}: {found[1]}, not {found[0]}";
            }
            return null;
        }
        finally { Calm.s_Solver = null; }
    }

    /// <summary>In the play of 27 December 2026 a Turbine stayed red through 22 changes, because one right turn had been pulled with Shift to where it has no room.</summary>
    private static string NoRoom()
    {
        var p = new Player(Play.Land(0, 1)); p.Pick("Turbine"); if (!p.Place(new V(0, 0))) return "it can't be placed: " + p.Why; int tight = 0;
        foreach (double far in new[] { -150.0, -90, 200, 320 })
        {
            p.See(p.tool.Target.at); p.Run(12); var h = p.Points().FirstOrDefault(x => x.own == "outer_distance@right1"); if (h.own == null) return "no point to pull"; V way = h.at.Flat; string before = p.Choice.Told(); if (!p.Pull(h, way * (far / way.Length), 0.4, true)) continue; p.Rest(); if (!p.Good) return $"by {far}: red: {p.tool.Refused?.said}"; if (p.Choice.Told() == before) tight++;
            p.tool.Set("flip", 1); p.Rest(); if (!p.Good) return $"by {far}: red at the next change: {p.tool.Refused?.said}"; p.tool.Set("flip", 1); p.Rest(); if (p.Choice.Told() != before) { p.tool.Set("undo", 1); p.Run(4); p.tool.Set("undo", 1); p.Run(4); p.tool.Set("undo", 1); p.Rest(); }
        }
        return null;
    }

    /// <summary>Not frozen yet, a square's sizes stay as the icon shows them on every piece of land that it is moved to.</summary>
    private static string Follows()
    {
        foreach (var type in new[] { "Stack", "Turbine", "Trumpet", "Pinavia" })
        {
            var p = new Player(Play.Land(10, 7)); p.Pick(type); V at = new V(0, 0); p.See(at); p.Over(at); p.Rest(); var all = Preset.Of(type); for (int i = 1; i < all.Count; i++)
            {
                if (!all[i].Fits(p.Choice, p.tool.Target)) continue; p.tool.Set("preset", i); p.Rest(); foreach (var to in new[] { new V(90, 40), new V(-120, 150), new V(200, -180) })
                {
                    for (int k = 1; k <= 8; k++) { p.Over(at + (to - at) * (k / 8.0)); p.Frame(); } at = to; p.Rest(); var plan = p.tool.Plan; if (plan == null || plan.Broken) continue; if (!p.Choice.Is(all[i])) return $"{type}, {all[i].name}: no longer that square"; foreach (var x in all[i].sizes) if (plan.used.TryGetValue(x.Key, out double v) && Math.Abs(v - x.Value) > 0.11) return $"{type}, {all[i].name} at {to.x} {to.z}: {x.Key} is {v:0.#}, not {x.Value:0.#}";
                }
            }
        }
        return null;
    }

    /// <summary>A square, a slider in some steps, the turning of the whole with the mouse and a level arrow: one file each. The last step leads to how everything is set at the end.</summary>
    private static string Recorded()
    {
        string folder = System.IO.Path.Combine(Colossal.PSI.Environment.EnvPath.kUserDataPath, "ModsData", "Instachange", "pulls"); Func<List<Newtonsoft.Json.Linq.JObject>> read = () => !System.IO.Directory.Exists(folder) ? new List<Newtonsoft.Json.Linq.JObject>() : System.IO.Directory.GetFiles(folder, "change-*.json").Select(f => Newtonsoft.Json.Linq.JObject.Parse(System.IO.File.ReadAllText(f))).ToList();
        var city = Play.Land(6, 5); city.Road("Double Train Track", new P(new V(-300, 550), 500), new P(new V(300, 550), 500)); city.Line(new P(new V(-300, -560), 500), new P(new V(-120, -560), 500)); var p = new Player(city); p.tool.Set("reset", 1); p.Pick("Stack"); if (!p.Place(new V())) return "not placed"; p.Run(30); var had = new HashSet<string>(read().Select(o => o.ToString()));
        Func<string, Action, int, string> one = (name, change, least) =>
        {
            change(); string now = p.Choice.Told(); p.Rest(); /* sizes of a square may give way in the search after it: the file has what the player set */ p.Run(40); System.Threading.Thread.Sleep(300); var all = read().Where(o => had.Add(o.ToString())).ToList(); if (all.Count != 1 || (string)all[0]["change"] != name) return $"{name}: {all.Count} files, {string.Join(", ", all.Select(o => o["change"]))}, {string.Join("; ", p.Trouble())}";
            var file = all[0]; if (file["steps"].Count() < least) return $"{name}: {file["steps"].Count()} steps"; if (string.Join(", ", file["around"]?.Select(x => (string)x["type"]) ?? new string[0]) != "Double Train Track, power line") return $"{name}: nearby {file["around"]}"; foreach (var s in file["steps"]) foreach (var x in (Newtonsoft.Json.Linq.JObject)s[1]) file["choice"][x.Key] = x.Value; return Reel.Chosen(file).Told() == now ? null : $"{name}: other settings\n{Reel.Chosen(file).Told()}\nnot\n{now}";
        };
        int square = Preset.Of("Stack").ToList().FindIndex(s => s.fits != null && s.Fits(p.Choice, p.tool.Target)); if (square < 0) return "no square that fits only sometimes";
        return one("preset", () => p.tool.Set("preset", square), 1) ?? one("fix:flyover_radius", () => { foreach (double v in new[] { 210.0, 220, 230 }) { p.tool.Set("fix:flyover_radius", v); p.Run(3); } }, 3)
            ?? one("turn", () => { p.Over(p.tool.Target.at + new V(400, 300)); p.Frame(); p.tool.secondaryApplyAction.pressed = true; p.Frame(); var m = Game.Input.InputManager.instance.mousePosition; for (int i = 1; i < 6; i++) { p.Point(new V(m.x + 15 * i, m.y)); p.Run(20); } p.tool.secondaryApplyAction.pressed = false; p.Frame(); }, 5)
            ?? one("arrow", () => { p.See(p.tool.Target.at); p.Run(12); var a = p.Arrows().First(x => !x.off); p.Arrow(a); }, 1);
    }

    /// <summary>The owner's T "kept reverting to becoming mirrored" (30 December 2026): on a highway that bends through north its third leg changed sides, and so it did with a turn by one degree. A right click still turns it round.</summary>
    private static string KeepsSide()
    {
        const double r = 4300; Func<double, V> on = d => new V(r * (1 - Math.Cos(d / r)), r * Math.Sin(d / r)), way = d => new V(Math.Sin(d / r), Math.Cos(d / r)); var bad = new List<string>();
        foreach (string type in Solver.Recipes.Where(x => x.joins == "end" && !x.drawn && Catalog.Of(x.name) != null).Select(x => x.name)) foreach (bool pair in new[] { true, false })
        {
            var city = new FakeCity { ground = v => 400 };
            foreach (int side in pair ? new[] { 1, -1 } : new[] { 0 })
            {
                V p = on(-1200) + V.Right(Math.Atan2(way(-1200).z, way(-1200).x)) * (12 * side), q = on(1200) + V.Right(Math.Atan2(way(1200).z, way(1200).x)) * (12 * side); double l = (q - p).Length / 3; var k = new[] { p, p + way(-1200) * l, q - way(1200) * l, q }; if (side < 0) k = k.Reverse().ToArray();
                city.Lay(pair ? "Highway Oneway - 2 lanes" : "Highway Twoway - 2 lanes", k.Select(v => new P(v, 400)).ToArray());
            }
            var player = new Player(city); player.Pick(type); player.Run(3);
            Func<double, double> leg = d => { var at = on(d) + new V(3, 0); player.See(at); player.Over(at); player.Run(4); var aim = player.tool.Target; return aim?.highway == null ? double.NaN : Aim.Compass(new Cross().At(city, player.tool.choice, aim, 0).Last().way); };
            Func<double, bool> east = a => a > 45 && a < 135, west = a => a > 225 && a < 315; string what = type + (pair ? ", a pair: " : ", two-way: ");
            foreach (double turn in new[] { 0.0, 0.36, 354.96, 0 }) { player.tool.choice.rotation = turn; foreach (double d in new[] { -500.0, -100, 100, 500 }) { double a = leg(d); if (!east(a)) bad.Add($"{what}turned by {turn}, {d} m: {a:0}"); } }
// With the mouse: a right click turns it round, a short pull does nothing and a long one turns it round, also in several steps. The panel has one button there, for the other side.
            var press = player.tool.secondaryApplyAction; Action<double[]> drag = by => { player.See(on(100)); player.Over(on(100) + new V(3, 0)); player.Run(0.8) /* else it is a double click */; press.pressed = true; player.Frame(); var m = Game.Input.InputManager.instance.mousePosition; foreach (double x in by) { player.Point(new V(m.x + x, m.y)); player.Frame(); } press.pressed = false; player.Frame(); player.Run(3); };
            Action<string, bool> all = (did, right) => { foreach (double d in new[] { 500.0, 100, -100, -500, 100 }) { double a = leg(d); if (!(right ? east(a) : west(a))) bad.Add($"{what}{did}, {d} m: {a:0}"); } };
            drag(new double[0]); all("a right click", false); drag(new double[0]); all("a second one", true); drag(new[] { -10.0, -40 }); all("a short pull", true); drag(new[] { 20.0, 80 }); all("a short pull back", true);
            drag(new[] { 100.0, 400 }); all("a long pull", false); drag(new double[0]); all("a right click after it", true); player.tool.Set("rotation", Choice.Turn(player.tool.choice.rotation + 180)); all("the button", false); player.tool.Set("reset", 0); all("Reset", false);
            player.See(on(100)); player.Over(on(100)); player.Rest(); if (!player.tool.CanPlace) { bad.Add(what + "can't be placed"); continue; } player.Click(); player.Rest(); Func<double> ends = () => { var plan = player.tool.Plan; return plan == null ? double.NaN : plan.ends.Where(e => e.End[0] == 'B').Select(e => Aim.Compass(e.at.Flat - plan.aim.at)).DefaultIfEmpty(double.NaN).First(); };
            if (!west(ends())) bad.Add($"{what}placed: {ends():0}"); player.tool.Set("rotation", Choice.Turn(player.tool.choice.rotation + 180)); player.Rest(); if (!east(ends())) bad.Add($"{what}placed, the button: {ends():0}");
        }
        // Coming from free land the side is the same on both carriageways, also of a highway that lies square to the rotation.
        foreach (double turn in new[] { 0.0, 90, 180, 270, 37 }) foreach (double off in new[] { -2.0, 0, 2 })
        {
            V along = V.Along((90 - turn - 90 - off) * Math.PI / 180), beside = new V(-along.z, along.x); var city = new FakeCity { ground = v => 400 }; city.Highway(along * -1500, along * 1500, 24, 60, "Highway Oneway - 2 lanes", v => 400); var c = new Player(city); c.Pick("Trumpet"); c.Run(3); c.tool.choice.rotation = turn;
            var got = new[] { -14.0, 14 }.Select(x => { c.See(beside * 600); c.Over(beside * 600); c.Run(4); bool free = c.tool.Target.Free; c.See(beside * x); c.Over(beside * x); c.Run(4); var aim = c.tool.Target; return !free || aim?.highway == null ? double.NaN : Aim.Compass(new Cross().At(city, c.tool.choice, aim, 0).Last().way); }).ToArray();
            if (!(Math.Cos((got[0] - got[1]) * Math.PI / 180) > 0.99)) bad.Add($"square to {turn}, {off} aside: {got[0]:0} and {got[1]:0}");
        }
        return bad.Count == 0 ? null : string.Join("; ", bad);
    }

    /// <summary>Two two-way highways ran side by side on the owner's map (29 December 2026). The game refused every interchange there, and the panel only said that nothing fits.</summary>
    private static string Doubled()
    {
        Func<double[], FakeCity> lay = at => { var c = new FakeCity { ground = v => 400 }; foreach (double x in at) c.Lay("Highway Twoway - 2 lanes", new[] { new P(new V(x, -1500), 400), new P(new V(x, -500), 400), new P(new V(x, 500), 400), new P(new V(x, 1500), 400) }); return c; };
        Func<double[], string> says = at => { var p = new Player(lay(at)); p.takes = d => false; p.Pick("Folded diamond"); p.Place(new V()); p.Rest(); return p.tool.Why?.title ?? "nothing"; };
        string two = says(new[] { 0.0, 20 }), one = says(new[] { 0.0 }), far = says(new[] { 0.0, 300 });
        return two != "doubled" ? "two of them: " + two : one == "doubled" || far == "doubled" ? $"one: {one}, a second one far away: {far}" : null;
    }

    /// <summary>The game moves the nodes where ramps join a street by some 2 m. On the owner's two-way highway (29 December 2026) a piece of 77 m got longer than 80 m by that, and a pillar in its middle, on the highway.</summary>
    private static string MiddlePillar()
    {
        var bad = new List<string>(); bool all = Environment.GetEnvironmentVariable("WIDE") != null; Func<Drawn.Road, double, P> at = (r, t) => { double m = 1 - t; var k = new[] { m * m * m, 3 * t * m * m, 3 * t * t * m, t * t * t }; return new P(new V(k.Select((w, i) => w * r.curve[i].x).Sum(), k.Select((w, i) => w * r.curve[i].z).Sum()), k.Select((w, i) => w * r.curve[i].y).Sum()); };
        foreach (string type in all ? Solver.Recipes.Where(r => !r.drawn && r.joins == "road" && Catalog.Of(r.name) != null).Select(r => r.name).ToArray() : new[] { "Partial cloverleaf A", "Partial cloverleaf B", "Partial cloverleaf A, two ramps a side", "Folded diamond", "Diamond" }) foreach (string way in new[] { "Highway Twoway - 2 lanes", "Highway Oneway - 2 lanes" })
        {
            var city = new FakeCity { ground = v => 400 }; if (way.Contains("Twoway")) city.Lay(way, new[] { new P(new V(0, -1500), 400), new P(new V(0, -500), 400), new P(new V(0, 500), 400), new P(new V(0, 1500), 400) }); else city.Highway(new V(0, -1500), new V(0, 1500), 24, 60, way, v => 400);
            var p = new Player(city); p.Pick(type); p.Place(new V()); p.Rest(); var d = p.tool.Plan; if (d == null || !p.Good) { bad.Add($"{type}, {way}: {(d == null ? "nothing" : "red")}, {p.tool.Refused?.said}"); continue; }
            foreach (var r in d.roads.Where(r => r.track == "road"))
            {
                double run = 0; P was = at(r, 0); for (int i = 1; i <= 40; i++) { var q = at(r, i / 40.0); run += (q.Flat - was.Flat).Length; was = q; }
                run += 2.1 * new[] { r.from, r.to }.Count(n => d.roads.Count(x => x.from == n || x.to == n) > 2); if (run <= 80.1) continue; var middle = at(r, 0.5); if (middle.y < 404) continue;
                foreach (var h in d.roads.Where(x => x.track.StartsWith("A"))) for (int i = 0; i <= 40; i++) { var q = at(h, i / 40.0); if (q.y > middle.y - 4) continue; double off = (q.Flat - middle.Flat).Length; if (off < (way.Contains("Twoway") ? 8 : 6)) { bad.Add($"{type}, {way}: a piece of {run:0.0} m with its middle {off:0.0} m from the middle of the highway"); i = 41; } }
            }
        }
        return bad.Count == 0 ? null : string.Join("; ", bad.Distinct());
    }

    /// <summary>
    /// Level land around the interchange, and a mountain that begins 700 m out (owner, 29 December 2026: the street of a partial cloverleaf stood 72 m high there). What is built ends before it, so it lies about as low as on level land and every type fits.
    /// Before, new roads followed the land up to 1,400 m out, and climbed all the way from the other side of the highway to be up in time. With a height limit that nothing keeps, the panel and the mouse name the same reason.
    /// </summary>
    private static string FarMountain()
    {
        Func<bool, FakeCity> city = hill => { var c = new FakeCity(); if (hill) c.ground = v => 400 + Math.Max(0, v.x - 700) * 0.8; else c.ground = v => 400; c.Highway(new V(0, -1100), new V(0, 1100), 24); return c; };
        Func<Player, double> top = p => p.tool.Plan.roads.SelectMany(r => new[] { r.curve[0], r.curve[3] }).Max(q => q.y - p.city.Ground(q.Flat));
        foreach (string type in new[] { "Partial cloverleaf A", "Partial cloverleaf B", "Diamond", "Dogbone", "Double roundabout", "Folded diamond", "Cloverleaf", "Stack", "Turbine", "Trumpet", "Pinavia" })
        {
            var tops = new double[2]; for (int i = 0; i < 2; i++) { var p = new Player(city(i == 1)); p.Pick(type); p.Place(new V()); p.Rest(); if (p.tool.Plan == null || !p.Good) return $"{type}, {(i == 1 ? "a mountain" : "level")}: {(p.tool.Plan == null ? "nothing" : "red")}, {p.tool.Refused?.said}"; tops[i] = top(p); }
            if (tops[1] > tops[0] + 6) return $"{type}: {tops[1]:0.0} m high before a mountain, {tops[0]:0.0} m on level land";
        }
        var low = new Player(city(false)); low.Pick("Stack"); low.Place(new V()); low.Rest(); low.tool.Set("fix:max_height", 10); low.Rest(); low.Run(0.5); if (low.tool.Plan == null || low.Good) return "a Stack 10 m high fits";
        return low.tool.Refused != null && low.tool.Over != null ? $"the mouse says {low.tool.Refused.title}, the panel {low.tool.Over}" : null;
    }

    /// <summary>An interchange on raised land that is taken back while the game refuses the old roads on that land (owner, 29 December 2026). It is tried once more on the land as it was. When that is refused too, or another tool or type is picked meanwhile, the land is as the interchange made it.</summary>
    private static string UndoOnOldLand()
    {
        foreach (string how in new[] { "fits then", "never fits", "no land changed", "another tool", "another type" })
        {
            var p = new Player(new FakeCity()); var undo = p.Get<UndoSystem>("m_Undo"); undo.all.Clear(); undo.lands.Clear(); undo.raised = how != "no land changed"; p.Pick("Diamond"); if (!p.Place(new V())) return "not placed"; p.Rest(); p.tool.Set("build", 1); p.Run(1.0); if (undo.all.Count != 1) return $"{how}: not built"; p.Run(0.5);
            p.tool.takes = () => how == "fits then" && undo.lands.Count == 1; p.tool.Set("undo", 1); if (how == "another tool") { p.Run(90); p.tool.End(); } else if (how == "another type") { p.Run(90); p.Pick("Stack"); p.Run(90); } else for (int i = 0; i < 400 && p.tool.Undoes == null; i++) p.Frame(); string did = string.Join(", ", undo.lands); int left = undo.all.Count; p.tool.takes = () => true;
            string want = how == "fits then" ? "before" : how == "no land changed" ? "" : "before, again"; if (did != want || left != (how == "fits then" ? 0 : 1)) return $"{how}: land {did}, {left} left to take back";
        }
        return null;
    }
}
