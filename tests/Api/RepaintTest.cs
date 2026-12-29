using System;
using System.Collections.Generic;
using System.Linq;
using Instachange;
using RampSolver;
using static ApiTest;

/// <summary>Tests what decides when which road is painted anew, with roads made up here.</summary>
internal static class RepaintTest
{
    private static ReadLane Lane(ulong from, ulong to, double x0, double z0, double x1, double z1, double y = 0, bool node = false)
    {
        P a = new P(new V(x0, z0), y), b = new P(new V(x1, z1), y); Func<double, P> on = t => new P(a.Flat + (b.Flat - a.Flat) * t, y); return new ReadLane { lane = (long)(from * 1000 + to), curve = new[] { a, on(1 / 3.0), on(2 / 3.0), b }, width = 4, from = from, to = to, node = node, highway = true };
    }

    /// <summary>A highway to the north from pieces of 100 m, numbers from first on.</summary>
    private static List<ReadRoad> Highway(int first, int n, double x = 0, double y = 0) => Enumerable.Range(0, n).Select(i => new ReadRoad(first + i, Role.Painted, new[] { Lane((ulong)(first + i), (ulong)(first + i + 1), x, i * 100, x, i * 100 + 100, y) })).ToList();
    private static RoadMap Map(params IEnumerable<ReadRoad>[] roads) { var m = new RoadMap(); foreach (var r in roads.SelectMany(r => r)) m.Put(r); return m; }
    private static string Names(IEnumerable<ReadRoad> r) => string.Join(" ", r.Select(x => x.road).OrderBy(x => x));

    public static void Run()
    {
        Test("paint: which roads are painted", () =>
        {
            Check(Which.Of(false, true, false) == Role.Painted && Which.Of(true, true, false) == Role.Painted, "a highway and its junctions"); Check(Which.Of(false, false, true) == Role.Painted, "a street that joins one"); Check(Which.Of(true, false, true) == Role.Around, "the other end of that street"); Check(Which.Of(false, false, false) == Role.None && Which.Of(true, false, false) == Role.None, "all others");
        });
        Test("paint: which roads a change reaches", () =>
        {
            // Beside it a road that touches, one 40 m away, and one that runs above.
            var map = Map(Highway(0, 30), Highway(100, 30, 4), Highway(200, 30, 40), Highway(300, 30, 0, 8)); var near = map.Near(new[] { map[10].box }, 300);
            Check(Names(near) == Names(Enumerable.Range(6, 9).Concat(Enumerable.Range(106, 9)).Select(i => map[i])), "reached: " + Names(near)); var was = map[10].box; map.Remove(10); Check(map.Near(new[] { was }, 300).Count == 17, "a road that is gone changes others: " + Names(map.Near(new[] { was }, 300)));
            Check(map.Near(new[] { map[0].box }, 1e9).Count == 59, "the road beside it leads on past the gap"); foreach (int i in Enumerable.Range(0, 400)) map.Remove(i); Check(map.Count == 0 && map.Near(new[] { was }, 1e9).Count == 0, "removed roads are still found");
        });
        Test("paint: the same lanes again", () =>
        {
            Func<double, long, ulong, ReadRoad> make = (x, name, to) => { var a = Lane(1, to, x, 0, x, 100); a.lane = name; return new ReadRoad(1, Role.Painted, new[] { Lane(3, 4, 9, 0, 9, 100), a }); }; var one = make(0, 7, 2);
            Check(make(0, 7, 2).shape == one.shape && make(0.0001, 7, 2).shape == one.shape, "the same is not the same"); Check(new ReadRoad(1, Role.Painted, one.lanes.Reverse()).shape == one.shape, "the order counts"); Check(make(0.1, 7, 2).shape != one.shape, "a moved lane"); Check(make(0, 7, 5).shape == one.shape && make(0, 7, 5).names != one.names, "another number for the point where it ends"); Check(new ReadRoad(1, Role.Around, one.lanes).shape != one.shape, "a road that is no longer painted");
            Check(make(0, 8, 2).shape == one.shape && make(0, 8, 2).names != one.names, "other entities in the same places");
            var near = make(0.03, 8, 5).Like(one); Check(near.shape == one.shape && near.names != one.names && near.lanes.Any(l => l.lane == 8 && l.to == 5 && l.curve[0].x == 0), "a lane 3 cm aside"); Check(make(0.08, 7, 2).Like(one).shape != one.shape, "a lane 8 cm aside is the same");
            Check(make(0.03, 7, 2).Like(null) != null && new ReadRoad(1, Role.Painted, one.lanes.Take(1)).Like(one).lanes.Length == 1, "a lane less");
        });
        Test("paint: the queue", () =>
        {
            var map = Map(Highway(0, 30), Highway(100, 30, 1000)); var q = new RepaintQueue(); foreach (var r in map.All) q.Add(r.road); q.Add(15); var first = q.Take(map, 5);
            Check(first.Count == 5 && first.Keys.All(i => i >= 13 && i <= 17), "first: " + string.Join(" ", first.Keys)); Check(q.Count == 55 && first.All(f => q.Fresh(f.Key, f.Value)), "taken but not known"); q.Add(14); Check(!q.Fresh(14, first[14]) && q.Fresh(15, first[15]), "an old result counts"); Check(q.Take(map, 1).Single().Key == 14, "the newest does not come first");
            q.Forget(16); Check(!q.Fresh(16, first[16]), "the result of a road that is gone counts"); var seen = new HashSet<int>(first.Keys); while (q.Count > 0) { var next = q.Take(map, 7); Check(next.Count > 0 && next.Count <= 7, $"a portion of {next.Count}"); seen.UnionWith(next.Keys); } Check(seen.Count == 60, $"{seen.Count} of 60 were worked on");
            q.Add(15); q.Clear(); q.Add(15); Check(!q.Fresh(15, first[15]) && q.Take(map, 5).Count == 1, "something is left after clearing"); q.Add(999); Check(q.Take(map, 5).Single().Key == 999 && q.Count == 0, "a road that is not on the map stays in the queue");
        });
        Test("paint: lanes know where they lead", () =>
        {
            // A road of two lanes, a junction, and a road beyond. The third way through the junction is one for want of a better one, and so is the only way of the right lane.
            var stop = Lane(2, 5, 0, 100, 0, 120, 0, true); stop.stops = true; var give = Lane(4, 5, 4, 100, 0, 120, 0, true); give.yields = give.rare = true; var worse = Lane(2, 9, 0, 100, 8, 120, 0, true); worse.rare = true; var right = Lane(3, 4, 4, 0, 4, 100);
            var roads = new[] { new ReadRoad(1, Role.Painted, new[] { Lane(1, 2, 0, 0, 0, 100), right }), new ReadRoad(2, Role.Painted, new[] { stop, give, worse }), new ReadRoad(3, Role.Painted, new[] { Lane(5, 6, 0, 120, 0, 220) }) }; var p = Repaint.Pieces(roads, out var of);
            Check(p.Count == 5 && of.Count == 5 && !of.Contains(worse), $"{p.Count} lanes"); Func<ReadLane, LanePiece> piece = l => p[of.IndexOf(l)]; var left = piece(roads[0].lanes[0]); Check(left.to.Single() == of.IndexOf(stop) && left.stops && !left.yields, "the left lane"); Check(piece(right).to.Single() == of.IndexOf(give) && piece(right).yields && !piece(right).stops, "the right lane");
            Check(piece(stop).to.Single() == piece(give).to.Single() && !piece(stop).stops && piece(stop).node && piece(stop).road == 2, "the ways through the junction"); Check(p.Last().to.Length == 0 && p.Last().at.Length == 51 && Math.Abs(p.Last().at[1].z - 122) < 0.01, "places are not 2 m apart");
        });
        Test("paint: what is worked out", () =>
        {
            var map = Map(Highway(0, 9), new[] { new ReadRoad(50, Role.Around, new[] { Lane(9, 10, 0, 900, 0, 1000) }) }); var wanted = new Dictionary<int, long> { [3] = 1, [4] = 2, [50] = 3, [77] = 4 };
            Func<IList<LanePiece>, List<Stroke>> paint = lanes => lanes.Select(l => new Stroke { at = l.at, wide = 0.15, road = l.road }).ToList(); var r = Repaint.Of(map.All, wanted, false, true, paint);
            Check(string.Join(" ", r.Select(x => x.road + ":" + x.asked)) == "4:2 3:1", "not those that were wanted, or the newest is not first"); Check(r.All(x => x.lines.Count == 1 && x.moved.Count == 0), "a straight line of 100 m is not one piece"); var again = Repaint.Of(map.All.Reverse(), wanted, false, true, paint); Check(again.Zip(r, (a, b) => a.Same == b.Same).All(x => x) && r[0].Same != r[1].Same, "the same roads look different the next time");
            Check(new Painted().Same != r[0].Same && new Painted().Same == new Painted().Same, "nothing is the same as something");
        });
        Test("paint: a whole portion", () =>
        {
            // Two highways of three lanes side by side, 30 km long: a portion must not take the whole of them.
            var all = Enumerable.Range(0, 2).SelectMany(h => Enumerable.Range(0, 300).Select(i => new ReadRoad(h * 1000 + i, Role.Painted, Enumerable.Range(0, 3).Select(k => Lane((ulong)(h * 10000 + k * 1000 + i), (ulong)(h * 10000 + k * 1000 + i + 1), h * 14 + k * 4, i * 100, h * 14 + k * 4, i * 100 + 100))))).ToList(); var map = Map(all); var q = new RepaintQueue(); foreach (var r in all) q.Add(r.road);
            var wanted = q.Take(map, 40); var known = map.Near(wanted.Keys.Select(i => map[i].box).ToList()); Check(wanted.Count > 12 && known.Count <= wanted.Count + 10, $"{wanted.Count} at a time, {known.Count} read for them"); var clock = System.Diagnostics.Stopwatch.StartNew(); var done = Repaint.Of(known, wanted, false, true, lanes => PaintWork.Of(lanes, Region.All[0], false, false)); Console.WriteLine($"  {wanted.Count} roads with {known.Count} around, {clock.Elapsed.TotalMilliseconds:0} ms"); Check(done.Count == wanted.Count, $"{done.Count} of {wanted.Count}");
        });
        Test("paint: a lane that is moved", () =>
        {
            var was = new[] { new P(new V(0, 0), 5), new P(new V(0, 30), 5), new P(new V(5, 60), 6), new P(new V(20, 90), 7) }; var t = Repaint.Places(was); var at = t.Select(x => Repaint.At(was, x)).ToArray(); var same = Repaint.Aside(was, at, new double[at.Length]); Check(same.Zip(was, (a, b) => (a.Flat - b.Flat).Length + Math.Abs(a.y - b.y)).All(d => d < 1e-9), "a lane that is not moved changes");
            Func<double, double> by = x => 1.5 * x * x * (3 - 2 * x); var now = Repaint.Aside(was, at, t.Select(by).ToArray()); Check((now[0].Flat - was[0].Flat).Length < 1e-9 && Math.Abs((now[3].Flat - was[3].Flat).Length - 1.5) < 1e-6, "its ends are not where they should be"); double off = Enumerable.Range(0, t.Length).Max(i => Math.Abs((Repaint.At(now, t[i]).Flat - at[i].Flat).Length - by(t[i]))); Check(off < 0.05, $"{off:0.000} m off");
            Check(now[3].x > was[3].x, "to the left");
        });
        Test("paint: lines become curves", () =>
        {
            // A ramp that bends gradually and climbs, and an arrow with corners.
            Func<double, P> ramp = s => new P(new V(s * s * s / 60000, s), s * s / 2000); var at = Enumerable.Range(0, 101).Select(i => ramp(i * 2)).ToArray(); var c = Repaint.Curves(at); Check(c.Count <= 8, $"{c.Count} curves for 200 m"); Check(c.Zip(c.Skip(1), (a, b) => (a[3].Flat - b[0].Flat).Length).All(d => d < 1e-9), "a gap between two");
            double off = at.Max(p => c.SelectMany(k => Enumerable.Range(0, 1001).Select(i => Repaint.At(k, i / 1000.0))).Min(q => (q.Flat - p.Flat).Length + Math.Abs(q.y - p.y))); Check(off < 0.08, $"{off:0.000} m beside the line");
            var arc = Enumerable.Range(0, 32).Select(i => new P(V.Along(i * 0.05) * 40, 0)).ToArray(); c = Repaint.Curves(arc); Check(c.Count <= 3 && c.All(k => Enumerable.Range(0, 11).All(i => Math.Abs(Repaint.At(k, i / 10.0).Flat.Length - 40) < 0.04)), $"a tight bend: {c.Count}");
            var corner = new[] { new P(new V(0, 0), 0), new P(new V(0, 2), 0), new P(new V(1, 1), 0) }; c = Repaint.Curves(corner); Check(c.Count == 2 && Math.Abs(Repaint.At(c[0], 0.5).x) < 1e-9, "a corner is rounded off");
        });
    }
}
