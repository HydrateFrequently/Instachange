using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using RampSolver;

/// <summary>
/// The interchange solver, outside the game. Every type has to give a plan over its angles, on straight and on bent highways, and every plan is
/// checked again here by simpler means than the solver's own: gaps, slopes, clearances, and that each direction can be driven.
/// With a file name: answers the case in that file.
/// </summary>
internal static class SolverTest
{
    private static int s_Bad, s_Good, s_Posts, s_OnRoad; private static readonly List<string> s_Where = new List<string>();
    private static readonly List<double> s_Slopes = new List<double>(); private static double s_Steps;
    private static readonly object s_Lock = new object();
    private static void Check(bool ok, string what) { lock (s_Lock) { if (ok) s_Good++; else { s_Bad++; Console.WriteLine("FAIL " + what); } } }

    private static Site Place(Recipe r, double angle, double radius, int tries)
    {
        double turn = angle * Math.PI / 180, n = Math.PI / 2; var s = new Site { a = Highway.Bent("A", new V(), n, radius), tries = tries };
        if (r.joins == "road") { var h = n + turn; var t = Track.Through("road", Kind.Road, new[] { V.Along(h) * -700, V.Along(h) * 700 }); t.first = -700; s.road = t; }
        else s.b = Highway.Bent("B", new V(), n - (r.joins == "end" ? -1 : 1) * turn);
        return s;
    }

    /// <summary>
    /// A star of straight legs in directions counted in degrees from the first: h is a new highway, r a new road. A first highway runs through at 0 and 180,
    /// with three levels the second one at 90 and 270, unless it is a Pinavia.
    /// </summary>
    private static Site Star(Recipe r, string legs, int tries, double turn = 0)
    {
        double deg = Math.PI / 180; var s = new Site { tries = tries }; int n = 0;
        if (r.name != "Pinavia") { s.a = Highway.Bent("A", new V(), turn, 0); s.spokes.AddRange(Spoke.Of(s.a, 1, n)); n += 2; if (r.joins == "cross") { s.b = Highway.Bent("B", new V(), turn + 90 * deg); s.spokes.AddRange(Spoke.Of(s.b, 2, n)); n += 2; } }
        foreach (string w in legs.Split(' ')) s.spokes.Add(Spoke.New(n++, turn + double.Parse(w.Substring(1)) * deg, 0, w[0] == 'r' ? 16 : 0)); return s;
    }

    /// <summary>As the mod asks: when nothing fits, once more with steeper roads.</summary>
    private static Answer Run(Site s, Recipe r) { var q = Solver.Run(s, r); var steep = q.Best == null ? s.Steeper() : null; return steep == null ? q : Solver.Run(steep, r); }

    /// <summary>The general settings that change the shape, from the least to the most that is of use.</summary>
    private static readonly string[] s_Limits = { "joint_length 15 60", "joint_angle 6 25", "extra_lane 60 200", "entry_lane 60 310", "ramp_lanes 1 2", "lane_drop 0 3", "lane_back 0 1", "leg_length 30 700", "leg_to_ground 0 1", "ramp_slope 5 10", "highway_slope 3 6", "clearance 8 14", "longest_span 60 150", "pillar_gap 1 6", "least_loop_radius 40 65", "least_ramp_radius 50 100", "compact 0 5", "flow 0 5", "low 0 5" };

    private const string s_Real = "440 442 442 443 443 443 443 443 442 443 442/438 438 441 442 443 443 443 443 443 443 441/440 440 438 442 442 443 443 443 443 443 438/448 447 442 442 442 443 443 443 443 443 440/467 464 458 448 441 442 442 442 442 442 441/497 493 489 465 445 442 442 442 442 442 441/516 517 506 479 455 444 441 442 441 442 442/523 525 517 494 474 453 446 442 441 442 442/519 530 524 518 486 463 456 454 452 445 444/528 528 531 531 501 480 469 474 469 460 462/527 535 542 557 528 499 498 514 507 494 489";

    private static void Sound(string what, Plan p)
    {
        var l = p.limits;
        foreach (var t in p.tracks)
        {
            double step = 0, slope = 0, bend = 0; double most = t.level ? 0 : t.kind == Kind.Main ? l.highwaySlope : t.kind == Kind.Ramp ? l.rampSlope : l.roadSlope;
            for (int i = 1; i < t.Count; i++) { step = Math.Max(step, Math.Abs((t.p[i] - t.p[i - 1]).Length - t.step)); if (t.kind != Kind.Fixed) slope = Math.Max(slope, Math.Abs(t.y[i] - t.y[i - 1]) / t.step); }
            for (int i = 2; i < t.Count; i++) { V a = t.p[i - 1] - t.p[i - 2], b = t.p[i] - t.p[i - 1]; bend = Math.Max(bend, Math.Abs(Math.Atan2(a.Cross(b), a.Dot(b)))); }
            Check(step < 1, $"{what}: {t.name} has a gap of {step:0.0} m");
            Check(bend < 0.35, $"{what}: {t.name} has a corner of {bend * 57.3:0} degrees");
            Check(slope <= most + 0.016, $"{what}: {t.name} climbs {slope * 100:0.0}%");
            Check(t.p.All(v => !double.IsNaN(v.x + v.z)) && t.y.All(y => !double.IsNaN(y)), $"{what}: {t.name} has no number somewhere");
        }
        // Two roads at one place are either one surface or far enough above each other.
        // The two directions of a highway that is one road are one, for every ramp at it.
        Func<Track, IEnumerable<char>> on = t => (t.beside > 0 ? new[] { t } : p.tracks.Where(h => h.beside > 0 && p.joints.Any(j => j.Has(t, h)))).Select(h => h.name[0]);
        for (int a = 0; a < p.tracks.Count; a++) for (int b = 0; b < a; b++)
        {
            Track s = p.tracks[a], t = p.tracks[b]; if (p.joints.Any(j => j.Has(s, t)) || on(s).Intersect(on(t)).Any() || s.kind == Kind.Fixed && t.kind == Kind.Fixed) continue;
            double near = (s.width + t.width) / 2 - 1, least = 1e9; V at = new V();
            for (int i = 0; i < s.Count; i++) for (int k = 0; k < t.Count; k++) { V d = s.p[i] - t.p[k]; if (d.x > near || d.x < -near || d.z > near || d.z < -near || d.Length > near) continue; double h = Math.Abs(s.y[i] - t.y[k]); if (h < least) { least = h; at = s.p[i]; } }
            Check(least > l.clear - 1, $"{what}: only {least:0.0} m between {s.name} and {t.name} at {at}");
        }
        // The game refuses a joint where a road goes onto a bridge or into a cutting beside it.
        foreach (var m in p.meetings.Where(m => m.same && !m.aside && !m.a.level && !m.b.level && (m.a.kind == Kind.Ramp || m.b.kind == Kind.Ramp) && m.a.kind != Kind.Road && m.b.kind != Kind.Road))
        {
            var kinds = new HashSet<int>(); double lo = 1e9, hi = -1e9; Action<Track, int[]> add = (t, at) => { for (int i = at.Min(); i <= at.Max(); i++) { double y = t.y[i] - p.Real(t, i); lo = Math.Min(lo, y); hi = Math.Max(hi, y); kinds.Add((p.real == null || Layers.Heaps(p) ? new[] { -12.0, -4, -2, 2, 4 } : Layers.Shapes(p) ? new[] { 4.0 } : new[] { -4.0, 4 }).Count(x => y > x)); } }; // raised or lowered it may lie from 2 to 4 m high: that is on the ground too, and only beside a bridge the game cuts it there
            add(m.a, m.ia); add(m.b, m.ib); Check(kinds.Count == 1, $"{what}: {m.a.name} and {m.b.name} join from {lo:0.0} to {hi:0.0} m above the ground at {m.at}");
        }
        // Ramps reach a roundabout from outside and end on it.
        var ring = p.tracks.FirstOrDefault(t => t.level && t.name == "ring");
        if (ring != null)
        {
            V c = new V(ring.p.Take(ring.Count - 1).Average(q => q.x), ring.p.Take(ring.Count - 1).Average(q => q.z)); double r = (ring.p[0] - c).Length;
            foreach (var t in p.Ramps) Check(t.p.Min(q => (q - c).Length) > r - 1.5, $"{what}: {t.name} goes {r - t.p.Min(q => (q - c).Length):0} m into the roundabout");
        }
        // A dogbone is one closed line that turns one way round once, bends no tighter than asked, never touches itself, and has its ramps outside.
        var bone = p.tracks.FirstOrDefault(t => t.name == "dogbone");
        if (bone != null)
        {
            int n = bone.Count - 1; Check(bone.level && (bone.p[0] - bone.p[n]).Length < 0.01, $"{what}: the dogbone is not closed"); double tight = 1e9, all = 0;
            for (int i = 0; i < n; i++) { V a = bone.p[(i + 1) % n] - bone.p[i], b = bone.p[(i + 2) % n] - bone.p[(i + 1) % n]; double turn = Math.Atan2(a.Cross(b), a.Dot(b)); all += turn; tight = Math.Min(tight, bone.step / Math.Max(1e-9, Math.Abs(turn))); }
            Check(Math.Abs(all - 2 * Math.PI) < 0.01, $"{what}: the dogbone turns by {all * 57.3:0} degrees"); double asked = Math.Min(p.used["ring_radius"], 30 + 0.5 * p.used["dogbone"]); Check(tight > asked * 0.9, $"{what}: the dogbone has a bend of {tight:0.0} m, asked for {asked:0}");
            for (int i = 0; i < n; i++) for (int k = i + 1; k < n; k++) if (Math.Min(k - i, n - k + i) * bone.step > 60) Check((bone.p[i] - bone.p[k]).Length > bone.width, $"{what}: the dogbone touches itself at {bone.p[i]}");
            foreach (var t in p.Ramps) for (int i = 0; i < t.Count; i++) if (bone.p.Min(q => (q - t.p[i]).Length) > 1.5) Check(!Solver.Inside(bone.p, t.p[i]), $"{what}: {t.name} runs inside the dogbone at {t.p[i]}");
        }
        // Each ramp begins and ends at a road: at its place on the host, or where another road ends or passes.
        foreach (var m in p.mouths)
        {
            var e = m.leaves ? m.ramp.p[0] : m.ramp.p[m.ramp.Count - 1]; double far = m.host.p.Min(q => (q - e).Length);
            Check(far < m.host.width / 2 + 6, $"{what}: {m.ramp.name} is {far:0} m from {m.host.name}");
            double dy = Math.Abs((m.leaves ? m.ramp.y[0] : m.ramp.y[m.ramp.Count - 1]) - m.host.Height(m.station)); Check(dy < 0.6, $"{what}: {m.ramp.name} meets {m.host.name} with a step of {dy:0.0} m");
        }
    }

    /// <summary>What passes under another road is a tunnel, or that one is a bridge: the game can't lead a road on the ground over an open cutting.</summary>
    private static void Under(string what, Plan p)
    {
        if (Layers.Shapes(p)) return; // there every road that crosses another is made a bridge
        foreach (var m in p.meetings.Where(m => !m.same && m.a.kind != Kind.Fixed && m.b.kind != Kind.Fixed))
        {
            Track low = m.Under, up = m.Over; double lo = (m.aOver ? m.ib : m.ia).Min(i => low.y[i] - p.Real(low, i)), hi = (m.aOver ? m.ib : m.ia).Max(i => low.y[i] - p.Real(low, i)), top = (m.aOver ? m.ia : m.ib).Min(i => up.y[i] - p.Real(up, i));
            Check(lo > -2.2 || hi < -11.9 || top > 8, $"{what}: {low.name} lies {-hi:0.0} to {-lo:0.0} m deep under {up.name}, which is {top:0.0} m above the ground at {m.at}");
        }
    }

    /// <summary>
    /// Whether the game takes the part of a road at t for a bridge (1), a tunnel (-1) or a road on the ground (0). It cuts a road 4 m above and below the
    /// land and 12 m below it, and asks for the heights at the start, the middle and the end of each part: 0 where it was cut. The border of the road that
    /// is nearer to the land counts. Read from the game's code, 1.7.
    /// </summary>
    private static int Lies(Bit b, Plan p, double t)
    {
        const int n = 60;
        Func<int, double> up = i =>
        {
            V at = b.At(i / (double)n), way = b.At(Math.Min(n, i + 1) / (double)n) - b.At(Math.Max(0, i - 1) / (double)n), side = new V(way.z, -way.x) * (b.width / 2 / Math.Max(0.01, way.Length));
            double y = b.Height(i / (double)n), l = y - p.Real(at + side), r = y - p.Real(at - side); return l * r <= 0 ? 0 : Math.Abs(l) < Math.Abs(r) ? l : r;
        };
        Func<int, int> kind = i => up(i) >= 4 ? 1 : up(i) <= -12 ? -2 : up(i) <= -4 ? -1 : 0;
        int from = (int)Math.Round(t * n), to = from, k = kind(from); while (from > 0 && kind(from - 1) == k) from--; while (to < n && kind(to + 1) == k) to++;
        var h = new[] { from == 0 ? up(0) : 0, up((from + to) / 2), to == n ? up(n) : 0 }.Select(x => Math.Abs(x) < 4 ? 0 : x).ToArray();
        return h.Max() >= 8 ? 1 : h.Max() <= -8 && h.Min() <= -12 ? -1 : 0;
    }

    /// <summary>Two roads that count as roads on the ground may not cross: the game refuses that, whatever their heights.</summary>
    private static void Grounded(string what, Pieces c, Plan p)
    {
        if (!p.Uneven && p.limits.layers < 3 && p.real == null) return; if (Layers.Shapes(p)) { Bridged(what, c, p); return; }
        for (int i = 0; i < c.bits.Count; i++) for (int k = 0; k < i; k++)
        {
            Bit a = c.bits[i], b = c.bits[k]; if (a.from == b.from || a.from == b.to || a.to == b.from || a.to == b.to || (a.At(0.5) - b.At(0.5)).Length > (a.length + b.length) / 2 + 30) continue;
            double best = 1e9, x = 0, y = 0; for (int m = 0; m <= 30; m++) { V q = a.At(m / 30.0); for (int o = 0; o <= 30; o++) { double d = (b.At(o / 30.0) - q).Length; if (d < best) { best = d; x = m / 30.0; y = o / 30.0; } } }
            if (best > (a.width + b.width) / 2 - 0.5 || Math.Abs(a.Height(x) - b.Height(y)) < 5) continue;
            Check(Lies(a, p, x) != 0 || Lies(b, p, y) != 0, $"{what}: {a.track}, {a.Height(x) - p.Ground(a.At(x)):0.0} m above the ground, and {b.track}, {b.Height(y) - p.Ground(b.At(y)):0.0} m, cross as roads on the ground at {a.At(x)}");
        }
    }

    /// <summary>Over a ditch a road is a bridge for the game when a piece is 8 m above the ditch somewhere, and no node of it on the ground stands beside the road below.</summary>
    private static void Bridged(string what, Pieces c, Plan p)
    {
        for (int i = 0; i < c.bits.Count; i++) for (int k = 0; k < c.bits.Count; k++)
        {
            Bit up = c.bits[i], low = c.bits[k]; if (i == k || up.from == low.from || up.from == low.to || up.to == low.from || up.to == low.to || (up.At(0.5) - low.At(0.5)).Length > (up.length + low.length) / 2 + 30) continue;
            // Its middle or a border over the road below.
            double best = 1e9, x = 0, y = 0;
            for (int m = 0; m <= 40; m++) for (int side = -1; side <= 1; side++)
            {
                V way = up.At(Math.Min(40, m + 1) / 40.0) - up.At(Math.Max(0, m - 1) / 40.0), q = up.At(m / 40.0) + new V(way.z, -way.x) * (side * up.width / 2 / Math.Max(0.01, way.Length));
                for (int o = 0; o <= 40; o++) { double d = (low.At(o / 40.0) - q).Length; if (d < best) { best = d; x = m / 40.0; y = o / 40.0; } }
            }
            if (best > low.width / 2 + 0.5 || up.Height(x) - low.Height(y) < 5) continue; double high = Enumerable.Range(0, 21).Max(m => Layers.Rise(p, up, m / 20.0));
            Check(high >= 8, $"{what}: {up.track} is {high:0.0} m above {low.track} at {up.At(x)}, and no bridge there"); Check(up.Height(x) - low.Height(y) > 9, $"{what}: only {up.Height(x) - low.Height(y):0.0} m between {up.track} and {low.track} at {up.At(x)}");
        }
    }

    /// <summary>Where a highway goes on, its two directions end side by side.</summary>
    private static void Level(string what, Plan p)
    {
        foreach (string h in new[] { "A", "B" })
        {
            Track x0 = p.tracks.FirstOrDefault(t => t.name == h + "+"), z0 = p.tracks.FirstOrDefault(t => t.name == h + "-"); if (x0 == null || z0 == null) continue;
            Track x1 = p.tracks.FirstOrDefault(t => t.name == h + "+ on") ?? x0, z1 = p.tracks.FirstOrDefault(t => t.name == h + "- on") ?? z0;
            foreach (bool first in h == "B" && p.ways.All(w => !w.StartsWith("B+ to") && !w.EndsWith("to B+")) ? new bool[0] : new[] { true, false })
            {
                Track x = first ? x0 : x1, z = first ? z1 : z0; V a = first ? x.p[0] : x.p[x.Count - 1], b = first ? z.p[z.Count - 1] : z.p[0]; if (Math.Min(a.Length, b.Length) < 250) continue; // it ends in the interchange
                if (p.mouths.Any(m => m.side == Side.On && (m.host == x || m.host == z) && new[] { a, b }.Any(e => ((m.leaves ? m.ramp.p[0] : m.ramp.p[m.ramp.Count - 1]) - e).Length < 15))) continue; // far out too, where a ramp goes on from it
                double off = Math.Abs((a - b).Dot(V.Along(x.heading[first ? 0 : x.Count - 1]))); Check(off < 12, $"{what}: one direction of {h} ends {off:0} m further on than the other");
            }
        }
    }

    /// <summary>How far the borders of the lanes that arrive at a node lie from those of the lanes that leave it, on the left and on the right: above 0 where it gets wider. Null where there is nothing to compare.</summary>
    private static double[] Borders(Pieces c, int node)
    {
        var all = c.bits.Where(b => b.from == node || b.to == node).ToList(); var comes = all.Where(b => b.to == node).ToList(); var goes = all.Where(b => b.from == node).ToList();
        if (comes.Count == 0 || goes.Count == 0 || all.Any(b => b.twoWay || b.ring || b.kind == Kind.Road)) return null;
        var main = all.OrderByDescending(b => b.lanes).First(); V way = main.to == node ? main.d.Flat - main.c.Flat : main.b.Flat - main.a.Flat, right = V.Right(Math.Atan2(way.z, way.x)), at = c.nodes[node].Flat;
        Func<Bit, double> mid = b => ((b.to == node ? b.d : b.a).Flat - at).Dot(right); Func<IEnumerable<Bit>, int, double> border = (l, side) => l.Max(b => side * mid(b) + b.lanes * 2.0);
        return new[] { border(goes, -1) - border(comes, -1), border(goes, 1) - border(comes, 1) };
    }

    /// <summary>Lanes begin or end on one side of a road only: with both at once, traffic weaves into one lane from the left and the right.</summary>
    private static void OneSided(string what, Pieces c)
    {
        for (int n = 0; n < c.nodes.Count; n++)
        {
            var d = Borders(c, n); if (d == null || c.bits.Any(b => (b.to == n || b.from == n) && b.kind == Kind.Main && b.lanes == 1)) continue; // around a single lane they can only begin on both sides
            Check(!(Math.Min(d[0], d[1]) > 0.5 || Math.Max(d[0], d[1]) < -0.5), $"{what}: lanes begin or end on both sides at {c.nodes[n].Flat}, {d[0]:0.0} m on the left and {d[1]:0.0} m on the right, {string.Join(" ", c.bits.Where(b => b.to == n || b.from == n).Select(b => b.track + ":" + b.lanes))}");
        }
    }

    /// <summary>Cut into roads, it still follows the lines, hangs together, and every direction can be driven.</summary>
    private static void Cut(string what, Recipe r, Plan p)
    {
        if (r.drawn) return; // their crossings on one level are not cut into roads yet
        var c = new Pieces(p); Grounded(what, c, p); OneSided(what, c);
        foreach (var b in c.bits)
        {
            Check(b.length > 12, $"{what}: a piece of {b.track} is {b.length:0} m short"); Check(b.length < 200, $"{what}: a piece of {b.track} is {b.length:0} m long");
            Check(b.off < 1.5, $"{what}: a piece of {b.track} of {b.length:0} m is {b.off:0.0} m beside its line at {b.a.Flat}");
            foreach (var e in new[] { Tuple.Create(b.a, b.from), Tuple.Create(b.d, b.to) }) { var n = c.nodes[e.Item2]; double d = (n.Flat - e.Item1.Flat).Length; Check(d < (p.tracks.Any(t => t.both && t.street) ? 16.1 : 10.1) && Math.Abs(n.y - e.Item1.y) < 1, $"{what}: {b.track} ends {d:0.0} m from its node, {Math.Abs(n.y - e.Item1.y):0.0} m in height, at {n.Flat}"); }
        }
        // An extra lane ends before the leg of a new highway does, unless the interchange reaches the end of what is drawn, 1,500 m out.
        foreach (var t in p.tracks.Where(t => t.kind == Kind.Main && t.floor == null && !p.mouths.Any(m => m.host == t && Math.Abs(m.station) + p.limits.extra > 1450))) foreach (var m in p.mouths.Where(m => m.host == t && m.side != Side.On && m.mate == null))
            if (!m.runs) Check(c.bits.Any(b => b.track == t.name && b.lanes == t.lanes + (p.mouths.Any(z => z.runs && z.host == t && z.leaves == m.leaves) ? 1 : 0) && (m.leaves ? (b.a.Flat - t.p[0]).Length < 12 : (b.d.Flat - t.p[t.Count - 1]).Length < 12)), $"{what}: {t.name} ends with the extra lane of {m.ramp.name}");
        // Where a ramp leaves or joins, both roads meet at one height and with one slope.
        foreach (var j in Looks.Of(p, c))
        {
            Check(j.step < 0.3, $"{what}: {j.ramp} and {j.host} meet with a step of {j.step:0.00} m"); Check(j.slopeOff < 0.6, $"{what}: {j.ramp} meets {j.host} with {j.rampSlope:0.0}% against {j.hostSlope:0.0}%, {j.slopeOff:0.0} apart");
            Check(Math.Abs(j.angle - p.limits.stubAngle * 180 / Math.PI) < 1.5, $"{what}: {j.ramp} meets {j.host} at {j.angle:0.0} degrees");
            lock (s_Lock) { s_Slopes.Add(j.slopeOff); s_Steps = Math.Max(s_Steps, j.step); }
        }
        // No ramp or part of a ring just ends: something goes on from it, and something leads into it.
        foreach (var b in c.bits.Where(b => b.kind == Kind.Ramp && !b.twoWay))
        {
            Check(c.bits.Any(x => x != b && (x.from == b.to || x.twoWay && x.to == b.to)), $"{what}: {b.track} leads nowhere at {b.d.Flat}"); Check(c.bits.Any(x => x != b && (x.to == b.from || x.twoWay && x.from == b.from)), $"{what}: nothing leads into {b.track} at {b.a.Flat}");
        }
        // One junction for all left turns: both arms of the road and four ramps, which keep to their own sides. It has the lights, and nobody turns against a ramp's traffic.
        if (r.name.StartsWith("Single point"))
        {
            Check(c.lights.Count == 1, $"{what}: {c.lights.Count} junctions with lights"); int mid = c.lights.FirstOrDefault(); var all = c.bits.Where(b => b.from == mid || b.to == mid).ToList(); Check(all.Count == 6 && all.Count(b => b.kind == Kind.Road) == 2, $"{what}: {all.Count} roads end in the middle");
            foreach (var b in all.Where(b => b.kind == Kind.Ramp)) { double d = ((b.from == mid ? b.a : b.d).Flat - c.nodes[mid].Flat).Length; Check(d > 9.5, $"{what}: {b.track} ends {d:0.0} m from the middle"); }
            Check(all.All(b => ((b.to == mid ? b.banTo : b.banFrom) & Turning.Right) != 0 == (b.kind == Kind.Road)) && c.bits.Count(b => (b.banTo & Turning.Left) != 0 && b.kind == Kind.Ramp) == 2, $"{what}: turn bans are missing");
            Check(c.bits.Count(b => b.kind == Kind.Road && ((b.banTo | b.banFrom) & Turning.Left) != 0) == 2, $"{what}: turn bans on the road");
        }
        // The posts as the game puts them, also where it cuts a long piece itself: those that stand on a road below, counted for the last line.
        foreach (var post in PostList.Of(c)) { Interlocked.Increment(ref s_Posts); if (post.room < 0) { Interlocked.Increment(ref s_OnRoad); lock (s_Lock) s_Where.Add($"{what}: {post}"); } }
        // The right turns are on the outside: exits before every entry, except between the loops of a cloverleaf.
        foreach (var m in p.mouths) if (m.ramp.name.StartsWith("right") && m.host.kind == Kind.Main) foreach (var o in p.mouths) if (o.host == m.host && o.leaves != m.leaves && o.against == m.against) Check(o.station > m.station == (m.leaves != m.against), $"{what}: {m.ramp.name} lies inside of {o.ramp.name}");
        foreach (string w in p.ways)
        {
            int i = w.IndexOf(" to ", StringComparison.Ordinal); Check(i > 0, $"{what}: \"{w}\" is no direction to check"); if (i < 0) continue; string from = w.Substring(0, i), to = w.Substring(i + 4); if (p.tracks.Any(t => t.kind == Kind.Main && t.both)) { if (r.name != "Half diamond" || (from == "road") != (to == "A+")) Check(Gets(c, from, to), $"{what}: no way from {from} to {to}"); continue; } if (r.name == "Half diamond" && (from == "road") == (to == "A+")) continue;
            foreach (string t in to == "road" ? p.tracks.Where(x => x.kind == Kind.Road && (x.name == "road" || x.name == "road out")).Take(1).Select(x => x.name) : new[] { to }) Check(c.Drives(from == "road" ? p.tracks.First(x => x.name == "road" || x.name == "road in").name : from, t), $"{what}: no way from {from} to {to}");
        }
    }

    /// <summary>A two-way highway that is there or new, which stays one road: 2 and 4 lanes, one with a lane more in one direction, and two avenues.</summary>
    private static readonly Dictionary<string, Whole> s_Whole = new Dictionary<string, Whole>
    {
        { "2 lanes", new Whole { width = 12 } }, { "4 lanes", new Whole { width = 20, ahead = 2, back = 2, aheadAt = 4, backAt = 4, lanes = 2 } }, { "3 lanes", new Whole { width = 16, ahead = 2, back = 1, aheadAt = 2, backAt = 4, lanes = 2 } },
        { "Medium Road", new Whole { width = 16, ahead = 2, back = 2, aheadAt = 3, backAt = 3, lane = 3, street = true, lanes = 2 } }, { "XL Road", new Whole { width = 40, ahead = 4, back = 4, aheadAt = 7, backAt = 7, lane = 3, street = true, lanes = 4, gap = 28 } }
    };
    private static Highway On(Highway h, Whole w) { h.whole = w; h.lanes = w.ahead; h.gap = w.aheadAt + w.backAt; return h; }

    /// <summary>Whether traffic gets from one road to another where a highway is one two-way road: A+ is its traffic along the line, A- against it, and nobody turns round into a ramp of the other direction.</summary>
    private static bool Gets(Pieces c, string from, string to)
    {
        Func<Bit, string, bool, bool> on = (b, name, way) => b.track == name || b.track == name.Substring(0, 1) + "+-" && b.kind == Kind.Main && b.twoWay && name.Length == 2 && way == (name[1] == '+') || name == "road" && b.kind == Kind.Road && (b.track == "road in" || b.track == "road out");
        var seen = new HashSet<Tuple<Bit, bool>>(); var next = new Queue<Tuple<Bit, bool>>(); Action<Bit, bool> go = (b, way) => { var t = Tuple.Create(b, way); if (seen.Add(t)) next.Enqueue(t); };
        Func<Bit, bool, bool> end = (b, start) => { int n = start ? b.from : b.to; return c.bits.Count(o => o.from == n || o.to == n) == 1; };
        foreach (var b in c.bits) foreach (bool way in new[] { true, false }) if ((way || b.twoWay) && on(b, from, way) && (from == "ring" || end(b, way))) go(b, way);
        while (next.Count > 0)
        {
            var t = next.Dequeue(); int n = t.Item2 ? t.Item1.to : t.Item1.from; V drive = t.Item2 ? t.Item1.d.Flat - t.Item1.c.Flat : t.Item1.a.Flat - t.Item1.b.Flat; if (on(t.Item1, to, t.Item2) && (to == "ring" || end(t.Item1, !t.Item2))) return true;
            foreach (var b in c.bits) if (b != t.Item1) foreach (bool way in new[] { true, false })
            {
                if (!way && !b.twoWay || (way ? b.from : b.to) != n) continue; V v = way ? b.b.Flat - b.a.Flat : b.c.Flat - b.d.Flat; bool main = b.kind == Kind.Main && b.twoWay || t.Item1.kind == Kind.Main && t.Item1.twoWay; if (!main || v.Dot(drive) > 0) go(b, way);
            }
        }
        return false;
    }

    private static readonly List<string> s_Raised = new List<string>(), s_Moved = new List<string>();

    private static int Main(string[] args)
    {
        var watch = Stopwatch.StartNew();
        Solver.broke = (name, e) => Check(false, $"{name}: {e}");
        if (args.Length > 0 && System.IO.File.Exists(args[0]))
        {
            var site = Case.Read(System.IO.File.ReadAllText(args[0]), out string type);
            foreach (var r in Solver.Recipes.Where(r => type == "" ? r.joins == (site.road != null ? "road" : site.ends ? "end" : "cross") && !r.drawn : r.name == type)) { var q = Run(site, r); Console.WriteLine(r.name + ": " + (q.Best == null ? q.Why : $"fits, {q.Best.Size.x:0} x {q.Best.Size.z:0} m")); }
            return 0;
        }
        // type=Turbine: only the cases that are the same for each type, for one of them.
        string only = args.Where(a => a.StartsWith("type=")).Select(a => a.Substring(5)).FirstOrDefault(); var kinds = Solver.Recipes.Where(r => only == null || r.name.IndexOf(only, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        var work = new List<Action>(); var slow = new List<string>(); var none = new List<string>(); var hills = new List<string>(); var buried = new List<string>(); var apart = new List<string>(); var small = new List<string>();
        foreach (var r in kinds)
        {
            foreach (double angle in new[] { r.least, (r.least + 90) / 2, 90, (r.most + 90) / 2, r.most }) foreach (double radius in r.name == "Pinavia" ? new[] { 0.0, 2500 } : r.named ? new[] { 0.0, 1700, -1700 } : new[] { 0.0, 900, -1500 })
            {
                var x = r; double g = angle, c = radius; work.Add(() =>
                {
                    string what = $"{x.name}, {g:0.#} degrees, " + (c == 0 ? "straight" : $"bend of {c:0} m"); var w = Stopwatch.StartNew(); Plan first = null;
                    var q = Solver.Run(Place(x, g, c, 24), x, p => first = first ?? p);
                    if (q.Best == null) q = Run(Place(x, g, c, 80), x);
                    if (x.named && c > 0 && q.Best == null) { Check(!string.IsNullOrEmpty(q.Why), what + ": no reason"); return; } // arms that bend towards each other can come too close
                    Check(q.Best != null, $"{what}: {q.Why}"); if (q.Best != null) { Sound(what, q.Best); Cut(what, x, q.Best); }
                    if (w.ElapsedMilliseconds > 8000) lock (s_Lock) slow.Add($"{what}: {w.ElapsedMilliseconds / 1000.0:0.0} s");
                });
            }
        }
        // Tight bends: with a size below what real roads can be, a type gets smaller than without, and the plan is as sound as any. Without a size it is the same plan as ever.
        foreach (var r in only == null || only == "tight" ? Solver.Recipes.Where(r => !r.drawn) : kinds.Where(r => !r.drawn)) foreach (double angle in new[] { r.least, 90, r.most }) foreach (double fraction in new[] { 0, 0.75, 0.01 })
        {
            var x = r; double g = angle, share = fraction; work.Add(() =>
            {
                string what = $"{x.name}, {g:0.#} degrees, tight, {(share == 0 ? "no size" : share < 0.1 ? "as small as can be" : "a quarter smaller")}"; Func<double, bool, Answer> ask = (size, tight) => { var s = Place(x, g, 0, 60); if (size > 0) Settings.Set(s, "size", new[] { Math.Max(100, size) }); Settings.Set(s, "tight", new[] { tight ? 1.0 : 0 }); return Solver.Choose(s, x.joins, "=" + x.name).First().Value; };
                var usual = ask(share < 0.1 && share > 0 ? 100 : 0, false).Best; if (usual == null) return; if (share == 0) { var twin = ask(0, true).Best; Check(twin != null && twin.used.All(u => u.Value == usual.used[u.Key]), what + ": another plan"); return; }
                var q = ask(usual.across * share, true); Check(q.Best != null, $"{what}: {q.Why}"); if (q.Best == null) return; Sound(what, q.Best); Cut(what, x, q.Best); double bend = q.Best.Ramps.Min(t => t.radius); Check(bend > 24, $"{what}: a bend of {bend:0.0} m");
                Check(q.Best.across < usual.across * (g != 90 ? 1.001 : share < 0.1 ? 1 : 0.96), $"{what}: {q.Best.across:0} m and {usual.across:0} without"); lock (s_Lock) small.Add($"{what}: {usual.across:0} m to {q.Best.across:0} m, bend {bend:0} m");
            });
        }
        // Highways that are one two-way road and stay it: nothing of them becomes a one-way road. Where a type can't be built on one, each direction gets a road with the lanes that it has.
        foreach (var r in only == null || only == "whole" ? Solver.Recipes.Where(r => !r.drawn) : kinds.Where(r => !r.drawn)) foreach (var both in s_Whole) foreach (double angle in new[] { r.least, (r.least + 90) / 2, 90, r.most }) foreach (double radius in new[] { 0.0, 1500 })
        {
            var x = r; var kind = both; double g = angle, c = radius; if (both.Value.street && r.joins != "road" || both.Key != "2 lanes" && (radius != 0 || angle != 90 && angle != r.least)) continue;
            foreach (string second in r.joins == "cross" ? new[] { "", "2 lanes" } : new[] { "" }) { string other = second; work.Add(() =>
            {
                string what = $"{x.name} on one road, {kind.Key}{(other == "" ? "" : " and " + other)}, {g:0.#} degrees, " + (c == 0 ? "straight" : $"bend of {c:0} m"); Func<int, Site> make = tries => { var s = Place(x, g, c, tries); On(s.a, kind.Value); if (other != "") On(s.b, s_Whole[other]); return s; };
                Answer q = null; foreach (int tries in new[] { 24, 80 }) if (q?.Best == null) q = Run(make(tries), x); bool parted = q.Best == null; if (parted) { lock (s_Lock) apart.Add($"{what}: {q.Why}"); q = Run(make(80).Parted(), x); if (q.Best == null) { lock (s_Lock) apart.Add($"{what}, PARTED: {q.Why}"); return; } }
                Sound(what, q.Best); Cut(what, x, q.Best); if (parted) return; var p = q.Best; var road = p.tracks.Where(t => t.kind == Kind.Main && t.name[0] == 'A').ToList(); Check(road.Count == 1 && road[0].twoWay && road[0].width == kind.Value.width && road[0].lanes == kind.Value.ahead + kind.Value.back, $"{what}: the highway is no longer one road");
                foreach (var m in p.mouths.Where(m => m.host.both)) { var at = m.leaves ? m.ramp.p[0] : m.ramp.p[m.ramp.Count - 1]; double off = (m.host.At(m.station, out _) - at).Length, outer = m.host.name[0] != 'A' ? 2 : (m.against ? kind.Value.backAt + Math.Max(0, (kind.Value.back - 1) * kind.Value.lane / 2 - (m.ramp.lanes - 1) * 2) : kind.Value.aheadAt + Math.Max(0, (kind.Value.ahead - 1) * kind.Value.lane / 2 - (m.ramp.lanes - 1) * 2)); /* two lanes leave from the middle between the two outer ones */ if (m.host.street) outer = Math.Max(outer, kind.Value.width / 2 - 4); /* at a street the ramp of 8 m begins at the edge of the sidewalk, where that is further out than the lane */ Check(Math.Abs(off - outer) < 1.1, $"{what}: {m.ramp.name} begins {off:0.0} m from the middle, and its lane is {outer:0.0} m from it"); }
            }); }
        }
        // Each setting at its least and its most, one at a time, the others free: it is kept, and the plan is sound.
        foreach (var r in kinds)
        {
            var all = r.knobs.Where(k => k.to > k.from).SelectMany(k => new[] { Tuple.Create(k.name, k.from), Tuple.Create(k.name, k.to) }).ToList();
            foreach (string t in s_Limits) { var w = t.Split(' '); all.Add(Tuple.Create(w[0], double.Parse(w[1]))); all.Add(Tuple.Create(w[0], double.Parse(w[2]))); }
            foreach (var k in all)
            {
                var x = r; var set = k; work.Add(() =>
                {
                    string what = $"{x.name}, {set.Item1} {set.Item2:0.##}"; Answer q = null; string no = null;
                    foreach (int tries in new[] { 16, 120 }) { if (q?.Best != null) break; var s = Place(x, 90, 0, tries); no = Settings.Set(s, set.Item1, new[] { set.Item2 }); if (no != null) break; q = Solver.Run(s, x); }
                    // At the end of a range nothing may fit, but then it says why, and that is rare.
                    Check(no == null && (q.Best != null || !string.IsNullOrEmpty(q.Why)), $"{what}: {no ?? "no reason"}"); if (q?.Best == null) { lock (s_Lock) none.Add($"{what}: {q?.Why}"); return; }
                    if (q.Best.used.TryGetValue(set.Item1, out double got)) Check(Math.Abs(got - set.Item2) < 0.06, $"{what}: used {got}");
                    Sound(what, q.Best); Cut(what, x, q.Best);
                });
            }
        }
        // The ring of a Pinavia from square to round, over its angles. The usual size takes every shape at a right angle, so that the slider can be moved with the other sizes kept.
        foreach (var r in kinds.Where(k => k.name == "Pinavia")) foreach (double angle in new[] { 70.0, 90, 110 }) foreach (double round in new[] { 0.0, 20, 40, 60, 80, 99, 100 }) foreach (double size in angle == 90 ? new[] { 0, 240.0, 260, 420 } : new[] { 0.0 })
        {
            var x = r; double g = angle, v = round, d = size; work.Add(() =>
            {
                string what = $"Pinavia, {g:0} degrees, {v:0} percent round, " + (d == 0 ? "any size" : $"size {d:0}"); var s = Place(x, g, 0, 40); Settings.Set(s, "ring_roundness", new[] { v }); if (d > 0) Settings.Set(s, "ring_size", new[] { d });
                var q = Run(s, x); Check(q.Best != null, $"{what}: {q.Why}"); if (q.Best == null) return; Sound(what, q.Best);
                var ring = q.Best.tracks.Where(t => t.name.StartsWith("ring") || t.name.StartsWith("core")).SelectMany(t => t.p).Select(p => p.Length).ToList(); double side = q.Best.used["ring_size"], far = ring.Max() - side, near = ring.Min() - side;
                Check(near > -5, $"{what}: the ring comes {-near:0} m nearer than its sides"); if (v == 100) Check(far < 5, $"{what}: a circle reaches out by {far:0} m"); if (v == 0) Check(far > 0.25 * (side - 115), $"{what}: a square reaches out by only {far:0} m at its corners");
                Cut(what, x, q.Best);
            });
        }
        // The left turns of a Turbine from oval to round. Every shape fits at every angle.
        foreach (var r in kinds.Where(k => k.name == "Turbine")) foreach (double angle in new[] { 60.0, 75, 90, 105, 120 }) foreach (double round in new[] { 0.0, 20, 40, 60, 80, 100 })
        {
            var x = r; double g = angle, v = round; work.Add(() =>
            {
                string what = $"Turbine, {g:0} degrees, {v:0} percent round"; var s = Place(x, g, 0, 60);
                Settings.Set(s, "sweep_roundness", new[] { v }); var q = Run(s, x); Check(q.Best != null, $"{what}: {q.Why}"); if (q.Best == null) return; Sound(what, q.Best); double size = q.Best.used["sweep_size"];
                foreach (var t in q.Best.tracks.Where(t => t.name.StartsWith("left")))
                {
                    // At a right angle a sweep crosses both highways at that distance, and reaches further out between them the more oval it is.
                    double far = t.p[t.Count / 2].Length / size, broad = 0.31 + 0.53 * v / 100; Check(g != 90 || Math.Abs(t.radius - broad * far * size) < 3, $"{what}: {t.name} bends with {t.radius:0} m and reaches out {far * size:0} m"); if (g != 90) continue;
                    foreach (var h in q.Best.tracks.Where(h => h.name == "A+" || h.name == "B+")) for (int i = 1; i < t.Count; i++) { V a = V.Right(h.heading[0]), b = V.Along(h.heading[0]); double one = t.p[i - 1].Dot(a), two = t.p[i].Dot(a); if (one * two >= 0) continue; double at = Math.Abs(t.p[i].Dot(b)); Check(Math.Abs(at - size) < 6, $"{what}: {t.name} crosses {h.name} {at:0} m out, and {size:0} were asked for"); }
                    Check(v > 0 || far > 1.3, $"{what}: an oval that reaches out only {far:0.00} times as far"); Check(v < 100 || far < 1.12, $"{what}: a circle that reaches out {far:0.00} times as far");
                }
                Cut(what, x, q.Best);
            });
        }
        // Two roundabouts opened into a dogbone and back, from either preset and over its angles: the same setting gives the same kind of roads in both.
        foreach (var r in kinds.Where(k => k.knobs.Any(x => x.name == "dogbone"))) foreach (double angle in new[] { r.least, 70.0, 90, 110, r.most }) foreach (double open in new[] { 0.0, 1, 25, 50, 75, 100 }) foreach (int bent in new[] { 0, 1500 })
        {
            var x = r; double g = angle, v = open; int radius = bent; work.Add(() =>
            {
                string what = $"{x.name}, {g:0} degrees, radius {radius}, dogbone {v:0}"; var s = Place(x, g, radius, 40); Settings.Set(s, "dogbone", new[] { v });
                var q = Run(s, x); Check(q.Best != null, $"{what}: {q.Why}"); if (q.Best == null) return; Sound(what, q.Best);
                Check(q.Best.tracks.Any(t => t.name == "dogbone") == v > 0 && q.Best.tracks.Count(t => t.name.StartsWith("ring ")) == (v > 0 ? 0 : 2), $"{what}: other roads than asked for"); Cut(what, x, q.Best);
                var t0 = Place(x, g, radius, 40); Settings.Set(t0, "dogbone", new[] { v }); Settings.Set(t0, "layers", new[] { 4.0 }); if (v > 0) { var no = Solver.Run(t0, x); Check(no.Best == null && no.Why.Contains("layers"), $"{what}: taken with layers 4"); }
            });
        }
        // Roads beside the highways of a cloverleaf, along each of them, along both and along none, from either preset: with them the highway has one exit and one entry, and the rest happens beside it.
        foreach (var r in kinds.Where(k => k.knobs.Any(x => x.name == "cd_roads"))) foreach (double angle in new[] { r.least, 75, 90, r.most }) foreach (int roads in new[] { 0, 1, 2, 3 }) foreach (int lanes in roads == 0 ? new[] { 2 } : new[] { 1, 2 }) foreach (int bent in new[] { 0, 1500 })
        {
            var x = r; double g = angle; int v = roads, sideLanes = lanes, radius = bent; work.Add(() =>
            {
                string what = $"{x.name}, {g:0} degrees, radius {radius}, roads {v}, {sideLanes} lanes"; var s = Place(x, g, radius, 40); Settings.Set(s, "cd_roads", new[] { (double)v }); Settings.Set(s, "cd_lanes", new[] { (double)sideLanes }); Settings.Set(s, "cd_lead", new[] { 150.0 });
                var q = Run(s, x); Check(q.Best != null, $"{what}: {q.Why}"); if (q.Best == null) return; var p = q.Best; Sound(what, p); Cut(what, x, p);
                foreach (var t in p.tracks.Where(t => t.kind == Kind.Main))
                {
                    bool has = (v & (t.name[0] == 'A' ? 1 : 2)) != 0; var side = p.tracks.FirstOrDefault(o => o.name == "side " + t.name); Check(side != null == has, $"{what}: the road beside {t.name}"); var on = p.mouths.Where(m => m.host == t).ToList(); Check(on.Count == (has ? 2 : 4), $"{what}: {t.name} has {on.Count} exits and entries"); if (side == null) continue;
                    Check(side.lanes == sideLanes && p.mouths.Count(m => m.host == side) == 4, $"{what}: {side.name} has {side.lanes} lanes and {p.mouths.Count(m => m.host == side)} ramps");
                    foreach (var m in p.mouths.Where(m => m.host == side)) { var at = m.leaves ? m.ramp.p[0] : m.ramp.p[m.ramp.Count - 1]; double off = (side.At(m.station, out _) - at).Length - p.Aside(side); Check(Math.Abs(off) < 0.5, $"{what}: {m.ramp.name} is {off:0.0} m beside its place on {side.name}"); }
                    for (int i = 0; i < side.Count; i++) { double s0 = t.Nearest(side.p[i]), up = Math.Abs(side.y[i] - t.Height(s0)), off = (t.At(s0, out _) - side.p[i]).Length, gap = off - (t.width + side.width) / 2; Check(up < 0.4, $"{what}: {side.name} lies {up:0.0} m above or below {t.name} at {side.p[i]}"); if (Math.Abs(side.Station(i)) < 100) Check(Math.Abs(gap - p.used["cd_gap"]) < 0.6, $"{what}: {side.name} is {gap:0.0} m from {t.name}"); }
                }
            });
        }
        // From a T to a narrow Y, from each of the three presets and with the third highway turned: always whole, and every ramp leaves and joins on the right.
        foreach (var r in kinds.Where(k => k.knobs.Any(x => x.name == Ends.kArms))) foreach (double turn in new[] { r.least, 0.5 * (r.least + 90), 90, r.most }) foreach (double between in new[] { 180.0, 135, 134, 120, 100, 90, 89, 70, 50, 35, 25 }) foreach (int both in between < Ends.kNarrow ? new[] { 0, 1 } : new[] { 0 })
        {
            var x = r; double g = turn, v = between; int out2 = both; work.Add(() =>
            {
                string what = $"{x.name}, {g:0} degrees, arms {v:0}" + (out2 > 0 ? ", both outside" : ""); var s = Place(x, g, 0, 24); Settings.Set(s, Ends.kArms, new[] { v }); Settings.Set(s, "outside", new[] { (double)out2 });
                // Where the third highway comes in close beside one of the arms there is no room, and it says so.
                double side = Math.Min(g, 180 - g) - (180 - v) / 2; var q = Run(s, x); if (q.Best == null) { Check(side < 60 && !string.IsNullOrEmpty(q.Why), $"{what}: {q.Why}"); return; }
                Sound(what, q.Best); Cut(what, x, q.Best); Check(Math.Abs(q.Best.used[Ends.kArms] - v) < 0.1, $"{what}: made with {q.Best.used[Ends.kArms]}"); Check(Layers.Of(q.Best) == 0 == v < Ends.kThrough, $"{what}: layers {Layers.Of(q.Best)}");
                foreach (var m in q.Best.mouths) Check(m.side != Side.Left, $"{what}: {m.ramp.name} is on the left of {m.host.name}");
                Check(q.Best.Ramps.Count() == (v < Ends.kThrough ? 6 : 4) && q.Best.ways.Count >= (v < Ends.kThrough ? 6 : 4), $"{what}: {q.Best.Ramps.Count()} ramps, {q.Best.ways.Count} ways");
                if (v < Ends.kNarrow) foreach (string name in out2 > 0 ? new[] { "left across", "right across" } : new[] { "left across" }) { var t = q.Best.tracks.First(z => z.name == name); Check(t.p.Max(p => p.Length) > 60, $"{what}: {name} does not go around"); }
            });
        }
        // Sizes that are dragged, in steps of 0.5 m with all else held: a road end follows, and does not jump. Where a ramp itself is laid elsewhere, or a joint goes from the ground onto a bridge, it may.
        foreach (var r in kinds)
        {
            var x = r; work.Add(() =>
            {
                double angle = x.least <= 90 && x.most >= 90 ? 90 : (x.least + x.most) / 2; var first = Run(Place(x, angle, 0, 40), x).Best; Check(first != null, x.name + ": nothing to drag"); if (first == null) return; double most = 0, other = 0; string at = "", otherAt = "";
                foreach (var k in x.knobs.Where(k => !k.whole && k.name != Ends.kArms && k.name != "dogbone").Take(4))
                {
                    Dictionary<string, double> was = null, wasFar = null; string wasUp = null; double from = first.used[k.name], to = Math.Min(k.to, from + 15);
                    for (double v = from; v <= to; v += 0.5)
                    {
                        var s = Place(x, angle, 0, 1); foreach (var u in first.used) Settings.Set(s, u.Key, new[] { u.Key == k.name ? v : u.Value }); s.swapped = first.swapped.ToArray(); var p = Solver.Run(s, x).Best; if (p == null) { was = null; continue; }
                        p.Trim(); var now = new Dictionary<string, double>(); foreach (var e in p.tips) { var t = p.tracks.First(o => o.name == e.Item2); now[e.Item1 + "/" + t.name] = (e.Item3 < 0 ? t.p[0] : t.p[t.Count - 1]).Length; }
                        var far = p.mouths.GroupBy(m => m.ramp.name + "/" + m.host.name + m.leaves).ToDictionary(g => g.Key, g => g.First().station); string up = string.Join(" ", p.swapped);
                        if (was != null) foreach (var e in now) if (was.TryGetValue(e.Key, out double before))
                        {
                            double by = Math.Abs(e.Value - before); bool elsewhere = up != wasUp || far.Any(m => !wasFar.TryGetValue(m.Key, out double b) || Math.Abs(b - m.Value) > 4); string where = $"{k.name} at {v:0.0}, {e.Key}";
                            if (elsewhere) { if (by > other) { other = by; otherAt = where; } } else if (by > most) { most = by; at = where; }
                        }
                        was = now; wasFar = far; wasUp = up;
                    }
                }
                Console.WriteLine($"dragged: {x.name}: a road end moves by {most:0} m at most ({at}), by {other:0} m where a ramp or a bridge changes ({otherAt})"); Check(most <= 25, $"{x.name}: a step of 0.5 m moves a road end by {most:0} m: {at}");
            });
        }
        // Every ramp that can be pulled goes through the place that it is pulled to, as far as it comes, with its ends on their roads and no bend tighter than allowed.
        foreach (string name in new[] { "Cloverleaf", "Stack", "Turbine", "Cloverstack", "Semi-directional T", "Trumpet", "Diamond", "Partial cloverleaf A", "Single point (SPUI)", "Cloverleaf with C-D roads", "Roundabout, two levels", "Trumpet, other way round", "Dogbone" }.Where(z => kinds.Any(k => k.name == z)))
        {
            string kind = name; work.Add(() =>
            {
                var x = Solver.Recipes.First(k => k.name == kind); var first = Run(Place(x, 90, 0, 24), x).Best; Check(first != null && first.can.Count > 0, kind + ": nothing to pull"); if (first == null) return; int took = 0, all = 0, full = 0;
                // How much room there is to change lanes between each entry and an exit soon after it.
                Func<Plan, Dictionary<string, double>> weaving = p => { var r = new Dictionary<string, double>(); foreach (var g in p.mouths.Where(m => m.side != Side.On).GroupBy(m => m.host.name + m.side)) { var l = g.OrderBy(m => m.station).ToList(); for (int i = 1; i < l.Count; i++) if (l[i].leaves && !l[i - 1].leaves) r[l[i - 1].ramp.name + " to " + l[i].ramp.name] = l[i].station - l[i - 1].station; } return r; };
                var rooms = weaving(first); Action<string, Plan> roomy = (what, p) => { var now = weaving(p); foreach (var e in rooms) Check(now.TryGetValue(e.Key, out double d) && d > Math.Min(e.Value, p.limits.weave) - 1, $"{what}: only {d:0} m from {e.Key} on the highway, not {e.Value:0} m"); };
                foreach (string ramp in first.can.OrderBy(z => z, StringComparer.Ordinal)) foreach (double aside in new[] { -25.0, 5, 40 })
                {
                    string what = FormattableString.Invariant($"{kind}, {ramp} pulled by {aside} m"); var s = Place(x, 90, 0, 24); s.tries = 1; foreach (var u in first.used.Concat(first.ramps)) if (Settings.Has(x, u.Key)) Settings.Set(s, u.Key, new[] { u.Value });
                    foreach (var set in new[] { Tuple.Create("pull_at", 0.4), Tuple.Create("pull_aside", aside) }) Check(Settings.Set(s, $"{set.Item1}@{ramp.Replace(' ', '_')}", new[] { set.Item2 }) == null, what + ": not taken");
                    var q = Run(s, x); all++; if (q.Best == null) { Check(!string.IsNullOrEmpty(q.Why), what + ": no reason"); continue; } took++; Sound(what, q.Best); Cut(what, x, q.Best); roomy(what, q.Best);
                    Check(q.Best.pulled.TryGetValue(ramp, out var done), what + ": not pulled"); if (done == null) continue; var t = q.Best.tracks.First(z => z.name == ramp); double off = (t.At(t.Nearest(done.place), out _) - done.place).Length;
                    Check(off < 1, $"{what}: runs {off:0.0} m beside the place"); Check(Math.Abs(done.came) <= Math.Abs(aside) + 0.01 && done.came * aside >= 0, $"{what}: came {done.came:0.0} m"); Check(t.radius >= Math.Min(first.tracks.First(z => z.name == ramp).radius * 0.7, 164) - 3, $"{what}: a bend of {t.radius:0} m");
                }
                // As a whole, it moves as far as it was asked to, and its bends hardly change.
                foreach (string ramp in first.can.OrderBy(z => z, StringComparer.Ordinal)) foreach (var by in new[] { new V(-20, 0), new V(25, 0), new V(0, 20) })
                {
                    string what = FormattableString.Invariant($"{kind}, {ramp} moved by {by.x} and {by.z} m"); var s = Place(x, 90, 0, 24); s.tries = 1; foreach (var u in first.used.Concat(first.ramps)) if (Settings.Has(x, u.Key)) Settings.Set(s, u.Key, new[] { u.Value });
                    foreach (var set in new[] { Tuple.Create("move_aside", by.x), Tuple.Create("move_ahead", by.z) }) Check(Settings.Set(s, $"{set.Item1}@{ramp.Replace(' ', '_')}", new[] { set.Item2 }) == null, what + ": not taken");
                    var q = Run(s, x); all++; if (q.Best == null) { Check(!string.IsNullOrEmpty(q.Why), what + ": no reason"); continue; } took++; Sound(what, q.Best); Cut(what, x, q.Best); roomy(what, q.Best);
                    Check(q.Best.pulled.TryGetValue(ramp, out var done), what + ": not moved"); if (done == null) continue; var t = q.Best.tracks.First(z => z.name == ramp); var was = first.tracks.First(z => z.name == ramp); Check(done.moved.Length <= by.Length + 0.01, $"{what}: went {done.moved.Length:0.0} m"); if (done.moved.Length > by.Length - 0.1) full++; else continue;
                    V to = was.At(was.first + was.Length / 2, out _) + V.Right(Math.Atan2(done.ahead.z, done.ahead.x)) * done.moved.x + done.ahead * done.moved.z; double off = (t.At(t.Nearest(to), out _) - to).Length; Check(off < 11, $"{what}: its middle runs {off:0.0} m beside where it should");
                }
                Console.WriteLine($"moved: {kind}: {full} of {first.can.Count * 3} all the way");
                Check(took >= all * 0.5, $"{kind}: only {took} of {all} pulls fit"); Console.WriteLine($"pulled: {kind}: {took} of {all}");
            });
        }
        // One ramp on every level that the plan says it can have: there it goes, its ends stay down, and it is highest about halfway.
        foreach (string name in new[] { "Semi-directional T", "Evenly split Y", "Narrow Y", "Trumpet", "Turbine", "Cloverstack" }.Where(z => kinds.Any(k => k.name == z)))
        {
            string kind = name; work.Add(() =>
            {
                var x = Solver.Recipes.First(k => k.name == kind); var first = Run(Place(x, 90, 0, 24), x).Best; Check(first != null, kind + ": nothing to set levels on"); if (first == null) return; int took = 0, levels = 0;
                foreach (var l in Stack.Of(first)) for (int to = l.least; to <= l.most; to++)
                {
                    string what = $"{kind}, {l.ramp} on level {to}"; var s = Place(x, 90, 0, 24); Check(Settings.Set(s, $"{Stack.kLevel}@{l.ramp}", new[] { (double)to }) == null, what + ": not taken"); var q = Run(s, x); levels++; if (q.Best == null) { Check(!string.IsNullOrEmpty(q.Why), what + ": no reason"); continue; }
                    took++; Sound(what, q.Best); Cut(what, x, q.Best); var now = Stack.Of(q.Best).Where(z => z.ramp == l.ramp).ToList(); Check(now.Count == 1 && now[0].now == to, $"{what}: is on {(now.Count == 1 ? now[0].now : -1)}");
                }
                Check(took >= levels * 0.7, $"{kind}: only {took} of {levels} levels fit"); Console.WriteLine($"levels: {kind}: {took} of {levels}");
                var no = Place(x, 90, 0, 24); Settings.Set(no, Stack.kLevel + "@nothing", new[] { 1.0 }); var w = Solver.Run(no, x); Check(w.Best == null && w.refused.Keys.Any(z => z.Contains("no ramp with this name")), kind + ": took a ramp that is not there");
            });
        }
        // Ramps chosen one by one (see Mixed). A diamond takes every pair of sides. Of two highways these are the ones that fit at a right angle; any other says why it does not.
        var mixes = new List<string>(); var unfit = new List<string>(); var fitting = new HashSet<string>("LFFF FLFF FFLF FFFL LFLF FLFL SFFF FSFF FFSF FFFS FSFS SFSF FLSL SLFL LFLS LSLF LSLS SLSL LSSF SFLS SLSS SSSL SSFS SFSS".Split(' '));
        if (only == null || only.Equals("mixed", StringComparison.OrdinalIgnoreCase))
        {
            foreach (char a in "DabAB") foreach (char b in "DabAB") mixes.Add("Mixed diamond " + a + b);
            foreach (char a in "LFS") foreach (char b in "LFS") foreach (char c in "LFS") foreach (char d in "LFS") { string l = "" + a + b + c + d; if (!(l + a).Contains("LL")) mixes.Add("Mixed crossing " + l); }
        }
        foreach (string m in mixes) foreach (double angle in new[] { 60.0, 75, 90, 105, 120 }) foreach (int bent in new[] { 0, 1200 })
        {
            string name = m; double g = angle; int radius = bent; bool road = name.StartsWith("Mixed diamond"); if (bent != 0 && !road && angle != 90) continue; work.Add(() =>
            {
                string what = $"{name}, {g:0} degrees, radius {radius}"; var x = Solver.Find(name); var q = Solver.Run(Place(x, g, radius, 24), x); string kinds1 = name.Substring(name.LastIndexOf(' ') + 1);
                if (q.Best == null && (road || g == 90 && radius == 0 && fitting.Contains(kinds1))) q = Run(Place(x, g, radius, 80), x);
                if (q.Best == null) { Check(!road && (g != 90 || radius != 0 || !fitting.Contains(kinds1)) && !string.IsNullOrEmpty(q.Why), $"{what}: {q.Why}"); lock (s_Lock) unfit.Add($"{what}: {q.Why}"); return; }
                Sound(what, q.Best); Cut(what, x, q.Best); Check(q.Best.type == name && Mixed.Of(name, q.Best.used) == kinds1, $"{what}: is a {q.Best.type}");
                // Each ramp is of the kind that its letter says, and choosing another leads to a type that there is.
                foreach (var t in q.Best.tracks)
                {
                    foreach (string next in Mixed.Next(name, q.Best.used, t.name)) Check(Solver.Find(next) != null && next != name, $"{what}: {t.name} becomes {next}");
                    if (road) { if (t.name.StartsWith("loop")) { char c = kinds1[t.name.EndsWith("A+") ? 0 : 1]; string side = t.name.Substring(5); Check(c != 'D' && q.Best.tracks.Any(o => o.name == "on " + side) == (c != 'a') && q.Best.tracks.Any(o => o.name == "off " + side) == (c != 'b'), $"{what}: {t.name} is on the wrong side"); } continue; }
                    if (!t.name.StartsWith("left")) continue; double turned = 0; for (int i = 1; i < t.Count; i++) turned += Math.IEEERemainder(t.heading[i] - t.heading[i - 1], 2 * Math.PI); Check(turned < 0 == (kinds1[t.name[4] - '1'] == 'L'), $"{what}: {t.name} turns by {turned * 57.3:0} degrees");
                }
            });
        }
        // Too short by a little and by much: the reason tells the nearest miss, once for all its tries.
        if (kinds.Any(k => k.name == "Pinavia")) work.Add(() =>
        {
            var x = Solver.Recipes.First(k => k.name == "Pinavia"); var s = Place(x, 90, 0, 60); s.a.middle = s.a.middle.Part(-350, 350); var q = Solver.Run(s, x);
            foreach (var g in q.refused.Keys.Where(w => Solver.Miss(w) > 0).GroupBy(w => System.Text.RegularExpressions.Regex.Replace(w, @"\d+", "#"))) Check(g.Count() == 1, $"told more than once: {string.Join(", ", g)}");
            Check(q.refused.Values.Sum() == q.tried, $"{q.refused.Values.Sum()} reasons for {q.tried} tries");
        });
        // On highways that end soon a type may not fit, but it says so.
        foreach (var r in kinds.Where(k => !k.drawn)) foreach (double reach in new[] { 200.0, 350, 500, 700 })
        {
            var x = r; double far = reach; work.Add(() =>
            {
                var s = Place(x, 90, 0, 24); s.a.middle = s.a.middle.Part(-far, far); if (s.b != null) s.b.middle = s.b.middle.Part(-far, far); if (s.road != null) s.road = s.road.Part(-far, far);
                var q = Solver.Run(s, x); Check(q.Best != null || !string.IsNullOrEmpty(q.Why), $"{x.name}, highways of {far:0} m: no reason");
            });
        }
        // What the batch asks in the game has an answer here, on level land.
        foreach (var one in CityMcp.BenchCase.All())
        {
            var c = one; if (c.group == "Sizes" || kinds.All(k => k.name != c.type)) continue; work.Add(() =>
            {
                string what = "batch, " + c.name; double turn = Math.PI / 180; var s = new Site { tries = c.Tries, a = Highway.Bent("A", new V(), Math.PI / 2, c.bend, 1500, c.lanes, c.gap > 0 ? c.gap : 24) };
                bool ends = c.junction == "highway_ends"; var b = Highway.Bent("B", new V(), (90 - c.Second) * turn + (ends ? Math.PI : 0), ends ? -c.secondBend : c.secondBend, 1500, c.lanes, c.gap > 0 ? c.gap : 24);
                if (c.junction == "road_crosses") { b.middle.name = "road"; b.middle.kind = Kind.Road; s.road = b.middle; } else s.b = b; s.ends = ends;
                foreach (var g in c.settings) { string no = Settings.Set(s, g.Key, new[] { g.Value }); Check(no == null, what + ": " + no); }
                foreach (var g in c.legs) Check(s.Leg((90 - g.heading) * turn, g.gap) != null, what + ": a leg is not found");
                var r = Solver.Recipes.First(x => x.name == c.type); var q = Run(s, r); Check(q.Best != null, $"{what}: {q.Why}"); if (q.Best == null) return;
                Sound(what, q.Best); Under(what, q.Best); var p = q.Best; p.Trim(); Level(what, p); Cut(what, r, p);
                foreach (var g in c.legs)
                {
                    // The two ends of that leg lie as far apart as it asked, side by side.
                    var d = V.Along((90 - g.heading) * turn); var e = p.tracks.Where(t => t.kind == Kind.Main).SelectMany(t => new[] { t.p[0], t.p[t.Count - 1] }).OrderByDescending(v => v.Dot(d) - 2 * Math.Abs(v.Cross(d))).Take(2).ToList();
                    Check(Math.Abs((e[0] - e[1]).Length - g.gap) < 3, $"{what}: the leg towards {g.heading:0} ends {(e[0] - e[1]).Length:0.0} m apart");
                }
            });
        }
        int same = work.Count;
        // Legs that run into highways that are there, off the straight line, turned, with another gap and height: they end at their nodes.
        foreach (string name in new[] { "Trumpet", "Semi-directional T", "Cloverstack", "Turbine", "Partial cloverleaf A", "Diamond", "Full Y", "Roundabout, three levels" }) for (int at = 0; at < 4; at++)
        {
            var r = Solver.Recipes.FirstOrDefault(x => x.name == name) ?? throw new Exception("no type " + name); int kind = at;
            work.Add(() =>
            {
                string what = $"{name} between highways, {kind}"; var s = Place(r, 90, 0, 80); if (kind == 3) s.land = v => 6 * Math.Sin(v.x / 400) + 0.004 * v.z;
                var ends = new List<Stump>();
                foreach (var h in new[] { s.a, s.b }) if (h != null)
                {
                    var mine = new List<Stump>();
                    foreach (int way in new[] { 1, -1 })
                    {
                        if (h == s.b && r.joins == "end" && way > 0 || kind == 1 && way < 0 && h == s.a) continue;
                        double far = 1000 + 60 * ends.Count, off = new[] { 0.0, 60, -90, 120 }[kind] * way, turn = new[] { 0.0, 0.3, -0.35, 0.1 }[kind], gap = new[] { 24.0, 44, 20, 30 }[(kind + ends.Count) % 4];
                        var q = h.middle.At(way * far, out double g); if (way < 0) g += Math.PI; q = q + V.Right(g) * off; g += turn; double y = (s.land == null ? 0 : s.land(q)) + new[] { 0.0, 6, 0, 2 }[kind];
                        mine.Add(new Stump { id = "stump" + ends.Count, at = q, heading = g, grade = kind == 1 ? 0.02 : 0, right = q + V.Right(g) * (gap / 2) + V.Along(g) * 4, left = q - V.Right(g) * (gap / 2) - V.Along(g) * 4, rightY = y, leftY = y + 0.4 }); ends.Add(mine.Last());
                    }
                    string no = Stumps.Join(h, mine); Check(no == null, what + ": " + no); if (no != null) return;
                }
                if (kind == 2) s = Case.Read(Case.Write(s.Mirrored(), ""), out _).Mirrored();
                s.ends = r.joins == "end"; var a = Run(s, r); Check(a.Best != null, $"{what}: {a.Why}"); if (a.Best == null) return;
                Sound(what, a.Best); var p = a.Best; p.Trim(); Level(what, p); Cut(what, r, p); var c = new Pieces(p);
                foreach (var e in ends) foreach (bool away in new[] { true, false })
                {
                    V node = away ? e.right : e.left; double y = away ? e.rightY : e.leftY, near = p.tracks.Where(t => t.kind == Kind.Main).Min(t => ((away ? t.p[t.Count - 1] : t.p[0]) - node).Length);
                    var b = c.bits.Where(x => x.kind == Kind.Main).OrderBy(x => ((away ? x.d : x.a).Flat - node).Length).First(); var z = away ? b.d : b.a; double turn = Math.Abs(away ? Track.Wrap(Math.Atan2(b.d.z - b.c.z, b.d.x - b.c.x) - e.heading) : Track.Wrap(Math.Atan2(b.b.z - b.a.z, b.b.x - b.a.x) - e.heading - Math.PI));
                    Check((z.Flat - node).Length < 4 && Math.Abs(z.y - y) < 0.4 && turn < 0.06, $"{what}: at {e.id} it ends {(z.Flat - node).Length:0.0} m beside the node ({near:0.0} before the cut), {z.y - y:0.0} m too high, turned by {turn * 57.3:0.0} degrees");
                }
            });
        }
        // Where a highway ends, its left lane goes on as the ramp, and where it begins the ramp becomes its right lane. With traffic on the left it is the other way round. A Y goes on with two lanes.
        foreach (var r in kinds.Where(k => k.joins == "end")) foreach (int lanes in new[] { 1, 2, 3, 5 }) foreach (bool left in new[] { false, true })
        {
            var x = r; int each = lanes; bool l = left; work.Add(() =>
            {
                string what = $"{x.name}, {each} lanes, traffic on the {(l ? "left" : "right")}"; var s = Place(x, 90, 0, 60); foreach (var h in new[] { s.a, s.b }) h.lanes = each; if (l) s = s.Mirrored();
                var q = Run(s, x); Check(q.Best != null, $"{what}: {q.Why}"); if (q.Best == null) return; var p = q.Best; p.Trim(); var c = new Pieces(p); if (l) c.Mirror(); OneSided(what, c); int found = 0;
                foreach (var b in c.bits.Where(b => b.kind == Kind.Main && b.track[0] == 'B')) foreach (var o in c.bits.Where(o => o.kind == Kind.Ramp && (o.from == b.to && c.bits.Count(z => z.from == b.to) == 1 || o.to == b.from && c.bits.Count(z => z.to == b.from) == 1)))
                {
                    bool ends = o.from == b.to; var d = Borders(c, ends ? b.to : b.from); found++; double kept = d[ends != l ? 0 : 1], moved = d[ends != l ? 1 : 0], want = (each - o.lanes) * 4 * (ends ? -1 : 1);
                    Check(Math.Abs(kept) < 0.3 && Math.Abs(moved - want) < 0.3, $"{what}: the stem {(ends ? "ends" : "begins")} with {d[0]:0.0} m on the left and {d[1]:0.0} m on the right");
                }
                Check(found == 2, $"{what}: {found} places where the stem goes on as a ramp, not 2");
            });
        }
        // Too close, or on the wrong side: it says why.
        work.Add(() =>
        {
            var r = Solver.Recipes.First(x => x.name == "Trumpet"); var s = Place(r, 90, 0, 40); var q = s.a.middle.At(300, out double g); var near = new Stump { id = "near", at = q, heading = g, right = q + V.Right(g) * 12, left = q - V.Right(g) * 12 };
            Check(Stumps.Join(s.a, new[] { near }) == null, "a near highway"); var a = Run(s, r); Check(a.Best == null && !string.IsNullOrEmpty(a.Why), "a highway 300 m away is too near, yet it fits"); Console.WriteLine("near: " + a.Why);
            var t = Place(r, 90, 0, 1); near.heading += 2.5; string no = Stumps.Join(t.a, new[] { near }); Check(no != null && no.Contains("near"), "a highway that points elsewhere is taken");
        });
        int hilly = work.Count;
        // The place of the first run in the game (2026-12-25), where a hill begins at the crossing and nearly nothing fitted.
        var real = s_Real.Split('/').Reverse().Select(l => l.Split(' ').Select(double.Parse).ToArray()).ToArray(); // from the south
        Func<V, double> place = v => { double x = Math.Max(0, Math.Min(9.999, v.x / 200 + 5)), z = Math.Max(0, Math.Min(9.999, v.z / 200 + 5)); int i = (int)x, k = (int)z; x -= i; z -= k; return (real[k][i] * (1 - x) + real[k][i + 1] * x) * (1 - z) + (real[k + 1][i] * (1 - x) + real[k + 1][i + 1] * x) * z; };
        foreach (var x in kinds.Where(x => !x.drawn))
        {
            var r = x; work.Add(() => { string what = r.name + " at the place of the first run"; var s = Place(r, 90, 0, 120); s.land = place; var q = Run(s, r); Check(q.Best != null, $"{what}: {q.Why}"); if (q.Best == null) return; Sound(what, q.Best); Under(what, q.Best); q.Best.Trim(); Level(what, q.Best); Cut(what, r, q.Best); });
        }
        // Hilly land: hills of so many metres from top to valley, the slopes far steeper than any road.
        foreach (var x in kinds.Where(x => !x.drawn)) foreach (double high in new[] { 30.0, 70, 130 }) foreach (int at in new[] { 1, 2, 3 })
        {
            var r = x; double h = high / 4; int kind = at; work.Add(() =>
            {
                string what = $"{r.name}, hills of {h * 4:0} m, {kind}"; var s = Place(r, 90, 0, 60); s.land = v => h * (Math.Sin(v.x / 210 + kind * 1.7) * Math.Cos(v.z / 260 + kind) + Math.Sin((v.x + v.z) / 330 + kind * 2.3));
                var q = Solver.Run(s, r); if (q.Best == null) { lock (s_Lock) hills.Add($"{what}: {q.Why}"); return; }
                Sound(what, q.Best); Under(what, q.Best); var p = q.Best; p.Trim(); Level(what, p); Cut(what, r, p);
                double deep = p.tracks.Max(t => Enumerable.Range(0, t.Count).Max(i => p.Ground(t, i) - t.y[i])); Check(deep < 11.9, $"{what}: {deep:0.0} m below the ground");
            });
        }
        int alike = work.Count;
        // On a slope of 8 %, as in the first long batch, where the two directions of a trumpet ended 265 m apart.
        foreach (string name in new[] { "Trumpet", "Trumpet, other way round", "Cloverstack", "Diamond", "Turbine", "Partial cloverleaf A", "Single point (SPUI)" }) foreach (double way in new[] { 0.0, 1, 2.5 })
        {
            var r = Solver.Recipes.First(x => x.name == name); double g = way; work.Add(() => { string what = $"{name} on a slope towards {g:0.0}"; var s = Place(r, 90, 0, 60); s.land = v => 100 + 0.08 * v.Dot(V.Along(g)); var q = Run(s, r); if (q.Best == null) { lock (s_Lock) hills.Add($"{what}: {q.Why}"); return; } Sound(what, q.Best); Under(what, q.Best); q.Best.Trim(); Level(what, q.Best); Cut(what, r, q.Best); });
        }
        // A steep hill far out, past the end of what is built, asks nothing of the interchange.
        foreach (string name in new[] { "Diamond", "Cloverstack", "Trumpet" })
        {
            var r = Solver.Recipes.First(x => x.name == name); work.Add(() => { var s = Place(r, 90, 0, 40); s.land = v => Math.Max(0, v.Length - 1000) * 0.2; var q = Solver.Run(s, r); Check(q.Best != null, $"{name}, a hill 1000 m away: {q.Why}"); if (q.Best != null) Check(q.Best.Top < 32, $"{name}, a hill 1000 m away: {q.Best.Top:0} m high"); });
        }
        // A railway that passes through beside the crossing: everything has to go over it.
        foreach (string name in new[] { "Cloverstack", "Trumpet", "Diamond", "Partial cloverleaf A", "Semi-directional T", "Single point (SPUI)" })
        {
            var r = Solver.Recipes.First(x => x.name == name); work.Add(() =>
            {
                var s = Place(r, 90, 0, 40); var rail = Track.Through("railway", Kind.Fixed, new[] { new V(-140, -1500), new V(-140, 1500) }, 5, new[] { 0.0, 0 }); rail.width = 10; s.through.Add(rail);
                var q = Solver.Run(s, r); Check(q.Best != null, $"{name} with a railway: {q.Why}"); if (q.Best != null) { q.Best.Trim(); Sound(name + " with a railway", q.Best); Check(q.Best.Top >= 9.5, name + " goes over the railway"); }
            });
        }
        // A case written down and read again gives the same answer, also with land and an outline.
        work.Add(() =>
        {
            var r = Solver.Recipes.First(x => x.name == "Trumpet"); var s = Place(r, 80, 1200, 12); s.land = v => 4 * Math.Sin(v.x / 300) + 0.005 * v.z; s.inside = new[] { new V(-500, -500), new V(500, -500), new V(500, 500), new V(-500, 500) }; s.given["loop_radius"] = new[] { 55.0, 70 };
            string text = Case.Write(s, r.name); var one = Solver.Run(Case.Read(text, out string type), r); var two = Solver.Run(Case.Read(Case.Write(Case.Read(text, out _), type), out _), r);
            Check(type == r.name && one.tried == two.tried && one.plans.Count == two.plans.Count && (one.Best == null ? one.Why == two.Why : one.Best.score == two.Best.score), "a case read again gives another answer");
            Check(one.Best != null && one.Best.used["loop_radius"] >= 55 && one.Best.used["loop_radius"] <= 70, "a given range is kept: " + one.Why);
        });
        // Traffic on the left: solved in a mirror, and right again after it. The roads end soon after the last ramp.
        work.Add(() =>
        {
            var r = Solver.Recipes.First(x => x.name == "Trumpet"); var s = Place(r, 80, 1500, 24); var q = Solver.Run(s.Mirrored().Mirrored(), r); var one = Solver.Run(s, r); Check(Math.Abs(q.Best.score - one.Best.score) < 1e-6, "twice mirrored is the same");
            var left = Solver.Choose(s.Mirrored(), "end", null).First().Value.Best; Check(left != null, "a trumpet with traffic on the left");
            double before = left.tracks.First(t => t.name == "A+").Length; left.Trim(); double after = left.tracks.First(t => t.name == "A+").Length; Check(after < before - 500 && after > 300, $"roads are trimmed: {before:0} to {after:0} m");
            { Track x = left.tracks.First(t => t.name == "A+"), z = left.tracks.First(t => t.name == "A-"); Check((x.p[0] - z.p[z.Count - 1]).Length < 40 && (z.p[0] - x.p[x.Count - 1]).Length < 40, "both directions end side by side"); }
            var c = new Pieces(left); foreach (string w in left.ways) { var x = w.Split(new[] { " to " }, StringSplitOptions.None); Check(c.Drives(x[0], x[1]), "trimmed, no way " + w); }
            double most = c.nodes.Max(k => Math.Abs(k.x)); c.Mirror(); Check(Math.Abs(c.nodes.Max(k => Math.Abs(k.x)) - most) < 1e-9, "mirrored roads keep their place");
        });
        work.Add(() =>
        {
            var s = Place(Solver.Recipes.First(x => x.name == "Trumpet"), 90, 0, 30);
            Check(Settings.Set(s, "loop_radius", new[] { 80.0 }) == null && Settings.Set(s, "joint_angle", new[] { 8.0 }) == null && Math.Abs(s.limits.stubAngle - 8 * Math.PI / 180) < 1e-9, "settings are taken");
            Check(Settings.Set(s, "loop_radius", new[] { 8000.0 }) != null && Settings.Set(s, "nonsense", new[] { 1.0 }) != null && Settings.Set(s, "ramp_slope", new[] { 50.0 }) != null, "wrong settings are refused"); Check(Settings.Set(s, "ring_roundness", new[] { 101.0 }) != null && Settings.Set(s, "ring_roundness", new[] { 100.0 }) == null, "more than a circle is taken"); s.given.Remove("ring_roundness");
            int shown = 0; var l = Solver.Choose(s, "end", "trumpet", p => Interlocked.Increment(ref shown)); Check(l.Count == 2 && l[0].Value.Best != null && shown > 0, "both trumpets are tried: " + l.Count);
            Check(Settings.List(null).Count() > 10 && Settings.List(l[0].Key).Count() >= 5, "settings are listed");
        });
        // The legs are as long as asked for, and shorter where they may end on a bridge.
        foreach (var x in Solver.Recipes.Where(x => !x.drawn && x.joins == "cross"))
            work.Add(() =>
            {
                Func<double, double, Plan> legs = (leg, down) => { var s = Place(x, 90, 0, 40); Settings.Set(s, "leg_length", new[] { leg }); Settings.Set(s, "leg_to_ground", new[] { down }); var best = Run(s, x).Best; best?.Trim(); return best; };
                Func<Plan, double> all = q => q.tracks.Where(t => t.kind == Kind.Main).Sum(t => t.Length); Plan one = legs(30, 1), far = legs(90, 1), high = legs(30, 0);
                Check(one != null && far != null && high != null, x.name + ": legs of another length do not fit"); if (one == null || far == null || high == null) return;
                Check(all(far) > all(one) + 100 && all(high) <= all(one) + 1, $"{x.name}: highways of {all(one):0} m, {all(far):0} m with longer legs, {all(high):0} m when they may end on a bridge");
            });
        int tail = work.Count;
        // New roads stop right after the last thing that needs them, also on a bridge and with one direction higher than the other, and longer ones come down to the ground. With level ends, as in 0.2.0, both directions end at one height.
        foreach (var x in Solver.Recipes.Where(x => !x.drawn && (x.joins == "cross" || x.joins == "road"))) foreach (bool level in new[] { false, true })
            work.Add(() =>
            {
                Func<double, Plan> legs = leg => { var s = Place(x, 90, 0, 40); s.limits.levelEnds = level ? 1 : 0; Settings.Set(s, "leg_length", new[] { leg }); var best = Run(s, x).Best; best?.Trim(); return best; }; Plan p = legs(30), far = legs(600); Check(p != null && far != null, x.name + ": does not fit"); if (p == null || far == null) return;
                foreach (var end in p.tips.GroupBy(t => t.Item1)) { double past = end.Max(t => { var r = p.tracks.First(o => o.name == t.Item2); return t.Item3 > 0 ? r.Last : -r.first; }) - end.Max(t => t.Item3 > 0 ? p.rests[t.Item2][3] : -p.rests[t.Item2][2]); Func<Tuple<string, string, int>, double[]> ending = t => { var r = p.tracks.First(o => o.name == t.Item2); int i = t.Item3 > 0 ? r.Count - 1 : 0; return new[] { r.y[i], r.y[i] - p.Ground(r.p[i]) }; }; var at = end.Select(ending).ToList(); double uneven = at.Max(v => v[0]) - at.Min(v => v[0]);
                    if (level) Check(uneven < 0.8, $"{x.name}, {end.Key}: its two directions end {uneven:0.0} m apart in height"); else Check(past < 35 /* the usual stub of 30 m and a step */, $"{x.name}, {end.Key}: with short ends it goes on for {past:0} m after the last ramp"); Check(past < 40 || at.Count > 1 && at.Min(v => v[1]) < 1, $"{x.name}, {end.Key}: goes on for {past:0} m after the last ramp"); }
                foreach (var t in far.tips) { var r = far.tracks.First(o => o.name == t.Item2); int tip = t.Item3 > 0 ? r.Count - 1 : 0; Check(Math.Abs(r.y[tip] - far.Ground(r.p[tip])) < 1, $"{x.name}, {t.Item1}: 600 m long it still ends {r.y[tip] - far.Ground(r.p[tip]):0.0} m up"); }
            });
        int guide = work.Count;
        // A roundabout on one side or on both, for each type that takes them, and a cloverleaf without one of its loops.
        foreach (var x in kinds.Where(x => !x.drawn && x.knobs.Any(k => k.name == "roundabouts" || k.name == "open_corner"))) foreach (double slant in new[] { x.least, 90.0, x.most }) foreach (int v in new[] { 1, 2, 3, 4 })
            if (v < 4 || x.name == "Road cloverleaf") work.Add(() =>
            {
                bool leaf = x.name == "Road cloverleaf"; string what = $"{x.name}, {(leaf ? "without corner" : "roundabouts")} {v}, {slant:0} degrees"; var s = Place(x, slant, 0, 40); Settings.Set(s, leaf ? "open_corner" : "roundabouts", new[] { (double)v }); var p = Run(s, x).Best; Check(p != null, what + ": does not fit"); if (p == null) return; p.Trim(); Sound(what, p); Cut(what, x, p);
                Check(leaf ? p.tracks.Count(t => t.name.StartsWith("loop")) == 3 : p.tracks.Count(t => t.name.StartsWith("ring")) == (v == 3 ? 2 : 1), what + ": other roads than asked for"); if (!leaf) Check(p.tracks.Any(t => t.name == (v == 2 ? "ring A-" : "ring A+")), what + ": on the other side");
            });
        // Two lanes on every ramp but the loops, and no lane that is lost where one forks.
        foreach (var x in kinds.Where(x => !x.drawn && x.name != "Pinavia")) foreach (double slant in new[] { 90.0, 75 }) if (slant >= x.least)
            work.Add(() =>
            {
                var s = Place(x, slant, 0, 40); Settings.Set(s, "ramp_lanes", new[] { 2.0 }); var p = Run(s, x).Best; Check(p != null, x.name + ": no room for two lanes"); if (p == null) return; p.Trim(); string what = $"{x.name}, two lanes, {slant:0} degrees"; Sound(what, p); var c = new Pieces(p);
                bool leaf = x.name.StartsWith("Clover") || x.name.StartsWith("Three"); foreach (var b in c.bits.Where(b => b.kind == Kind.Ramp)) Check(b.track.StartsWith("loop") ? b.lanes == 1 : leaf && b.track.StartsWith("left") ? b.lanes > 0 : b.lanes >= 2, $"{what}: {b.lanes} lanes on {b.track}");
                foreach (var m in p.mouths.Where(m => m.leaves && m.side == Side.Right && !m.host.Carries)) { int before = p.Lanes(m.host, m.station - 1, out _, 5), after = m.host.lanes + m.ramp.lanes; Check(before == after - 1 || before == after, $"{what}: {before} lanes on {m.host.name} fork into {after}"); }
            });
        // The right lane of a highway ends as its first exit, and begins again as the last entry or never.
        foreach (var x in kinds.Where(x => !x.drawn && !x.name.EndsWith(" Y"))) foreach (double slant in new[] { x.least, 90.0, x.most }) foreach (int back in new[] { 0, 1 }) foreach (int which in x.joins == "cross" ? new[] { 1, 2, 3 } : new[] { 1 })
            work.Add(() =>
            {
                string what = $"{x.name}, lane drop {which}, back {back}, {slant:0} degrees"; var s = Place(x, slant, 0, 40); Settings.Set(s, "lane_drop", new[] { (double)which }); Settings.Set(s, "lane_back", new[] { (double)back }); var p = Run(s, x).Best; Check(p != null, what + ": does not fit"); if (p == null) return; p.Trim(); Sound(what, p); Cut(what, x, p); var c = new Pieces(p);
                foreach (var t in p.tracks.Where(t => t.kind == Kind.Main && t.floor == null && !t.name.StartsWith("side") && (t.name[0] == 'A' ? (which & 1) != 0 : x.joins == "cross" && (which & 2) != 0)))
                {
                    var on = p.mouths.Where(m => m.host == t && m.side == Side.Right).ToList(); double exit = on.Where(m => m.leaves).Select(m => m.station).DefaultIfEmpty(1e9).Min(), entry = on.Where(m => !m.leaves).Select(m => m.station).DefaultIfEmpty(-1e9).Max(); bool plus = t.name.EndsWith("+");
                    int first = p.Lanes(t, t.first + 1, out _, 5), last = p.Lanes(t, t.Last - 1, out _, 5); Check(t.lanes == 2, $"{what}: {t.name} has {t.lanes} lanes");
                    if (exit < 1e8) { bool full = back == 1 || plus; Check(full ? first >= 3 : first >= 2, $"{what}: {t.name} begins with {first} lanes"); if (full) for (double q = t.first + 1; q < exit - 1; q += 10) if (p.Lanes(t, q, out _, 5) < 3) { Check(false, $"{what}: {t.name} has a gap in its lane before the exit"); break; } }
                    if (entry > -1e8) { bool full = back == 1 || !plus; Check(full ? last >= 3 : last >= 2, $"{what}: {t.name} ends with {last} lanes"); if (full) for (double q = entry + 1; q < t.Last - 1; q += 10) if (p.Lanes(t, q, out _, 5) < 3) { Check(false, $"{what}: {t.name} has a gap in its lane behind the entry"); break; } }
                }
            });
        int guideTo = work.Count;
        // What cannot be built says why.
        work.Add(() => { var r = Solver.Recipes.First(x => x.name == "Cloverleaf"); var s = Place(r, 90, 0, 12); s.inside = new[] { new V(-100, -100), new V(100, -100), new V(100, 100), new V(-100, 100) }; s.mustStayInside = true; var q = Solver.Run(s, r); Check(q.Best == null && q.Why.Contains("outside"), "too little land: " + q.Why); });
        if (only != null) work = work.Take(same).Concat(work.Skip(hilly).Take(alike - hilly)).ToList();
        int ordered = work.Count;
        // Which road lies on top was asked for: every type in every order that it takes. The lower one is a tunnel in half of them.
        foreach (var x in kinds.Where(x => !x.drawn)) foreach (int at in new[] { 0, 1, 2, 3, 4 }) foreach (int order in new[] { 1, 2, 3, 4, 5, 6, 7, 8 })
        {
            var r = x; int layers = order, kind = at; work.Add(() =>
            {
                double angle = kind == 1 ? r.least : kind == 2 ? r.most : 90; string what = $"{r.name}, layers {layers}, " + (kind == 3 ? "hills" : kind == 4 ? "bent" : $"{angle:0} degrees"); var s = Place(r, angle, kind == 4 ? 1500 : 0, 24); s.ends = r.joins == "end";
                if (kind == 3) s.land = v => 7 * (Math.Sin(v.x / 310) * Math.Cos(v.z / 360 + 1) + Math.Sin((v.x + v.z) / 430 + 2)); string no = Settings.Set(s, "layers", new[] { (double)layers }); Check(no == null, $"{what}: {no}");
                var q = Run(s, r); if (!r.layers.Contains(layers)) { Check(q.Best == null && q.Why.Contains("layers"), $"{what}: taken"); return; }
                if (q.Best == null && q.Why.Contains("no road that runs through")) return; // a Y between its presets has nothing to put in order
                if (q.Best == null) { s.tries = 100; q = Run(s, r); } if (q.Best == null) { lock (s_Lock) buried.Add($"{what}: {q.Why}"); Check(!string.IsNullOrEmpty(q.Why), what + ": no reason"); return; }
                var p = q.Best; Check(Layers.Of(p) == layers, $"{what}: it has {Layers.Of(p)}"); Sound(what, p); Under(what, p); p.Trim(); Level(what, p); Cut(what, r, p); Under(what + ", cut", p);
                // Where a road ends, it lies on the land again.
                foreach (var t in p.tracks.Where(t => t.kind == Kind.Main || t.kind == Kind.Road && !t.level)) foreach (int i in new[] { 0, t.Count - 1 }) if (t.p[i].Length > 300 && !p.joints.Any(j => j.names.Length > 1 && j.names.Contains(t.name) && (j.at - t.p[i]).Length < 5)) Check(kind == 3 || t.y[i] > -1, $"{what}: {t.name} ends {t.y[i]:0.0} m high");
            });
        }
        int wide = work.Count;
        // The road that crosses the highway in all widths that the game has, from two lanes to eight, also below the highway and next to one with five lanes.
        foreach (var x in kinds.Where(x => !x.drawn && x.joins == "road")) foreach (double width in new[] { 16.0, 24, 32, 40 }) foreach (int at in new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 })
        {
            var r = x; double w = width; int kind = at; work.Add(() =>
            {
                double angle = kind == 1 ? r.least : kind == 2 ? r.most : kind == 7 ? r.least + 5 : kind == 8 ? r.most - 5 : 90; string what = $"{r.name}, road of {w:0} m, " + (kind == 3 ? "hills" : kind == 4 ? "bent" : kind == 5 ? "under the highway" : kind == 6 ? "five lanes" : $"{angle:0} degrees"); var s = Place(r, angle, kind == 4 ? 1500 : 0, 60); s.roadWidth = w;
                if (kind == 3) s.land = v => 7 * (Math.Sin(v.x / 310) * Math.Cos(v.z / 360 + 1) + Math.Sin((v.x + v.z) / 430 + 2)); if (kind == 5 && r.layers.Contains(Layers.kFirstOver)) Settings.Set(s, "layers", new[] { (double)Layers.kFirstOver }); if (kind == 6) { s.a.lanes = 5; s.a.gap = 30; }
                // Six lanes and more on a slant find no place for their posts between the lanes of the highway: only at the ends of the range, and it says so.
                var q = Run(s, r); if (q.Best == null && w > 30 && (kind == 1 || kind == 2) && q.Why.Contains("pillar")) { lock (s_Lock) hills.Add($"{what}: {q.Why}"); return; }
                Check(q.Best != null, $"{what}: {q.Why}"); if (q.Best == null) return; var p = q.Best; Sound(what, p); p.Trim(); Level(what, p); Cut(what, r, p);
            });
        }
        // On a gentle slope, about 3 %, the road that an arrow puts on the ground lies there. In the game it stood 6 m high, because all its joints had become bridges (2026-12-26).
        foreach (string name in new[] { "Single point (SPUI)", "Diamond", "Partial cloverleaf A", "Double roundabout" }.Where(q => kinds.Any(k => k.name == q))) foreach (int order in new[] { 2, 3 }) foreach (int side in new[] { 1, -1 })
        {
            var r = kinds.FirstOrDefault(x => x.name == name); if (r == null) continue; int layers = order, way = side; work.Add(() =>
            {
                string what = $"{r.name}, layers {layers}, a slope {way}"; var s = Place(r, 90, 0, 40); s.limits.layers = layers; s.land = v => way * 0.025 * (v.z + 0.6 * v.x) + Math.Sin(v.x / 170) * Math.Cos(v.z / 210); var p = Run(s, r).Best; Check(p != null, what + ": nothing fits"); if (p == null) return;
                double up = p.tracks.Where(t => t.name.StartsWith("road")).Max(t => Enumerable.Range(0, t.Count).Where(i => t.p[i].Length < 300).Max(i => t.y[i] - p.Ground(t, i))); Check(up < 2, $"{what}: the road is {up:0.0} m high"); Sound(what, p);
            });
        }
        var stars = new List<Action>();
        foreach (var x in kinds.Where(x => x.spokes > 0)) foreach (string legs in x.name == "Pinavia" ? new[] { "h0 h120 h240", "h0 h90 h180 h270", "h0 h72 h144 h216 h288", "h0 h60 h120 h180 h240 h300", "h0 h100 h190 h280", "h0 h80 h150 h210 h290" }
            : x.joins == "road" ? new[] { "r90", "h90", "r60", "r90 r270", "r70 r250", "h90 h270", "r60 r120 r270", "h60 r120 h270", "r60 r120 r240 r300", "h60 h120 h240 h300", "r45 r90 r135 r270" } : new[] { "r45", "h45", "r45 r225", "h45 h225", "r45 r135 r225 r315" }) foreach (int at in new[] { 0, 1, 2 })
        {
            var r = x; string star = legs; int kind = at; stars.Add(() =>
            {
                string what = $"{r.name}, spokes {star}, {kind}"; var s = Star(r, star, 40, kind * 0.4); if (kind == 1) s.land = v => 7 * (Math.Sin(v.x / 310) * Math.Cos(v.z / 360 + 1) + Math.Sin((v.x + v.z) / 430 + 2)); if (kind == 2) s = Case.Read(Case.Write(s.Mirrored(), ""), out _);
                var q = Run(s, r); Check(q.Best != null, $"{what}: {q.Why}"); if (q.Best == null) return; var p = q.Best; Sound(what, p); Under(what, p); p.Trim(); Cut(what, r, p); int ends = s.spokes.Count, m = p.ways.Count; Check(m == ends * (ends - 1) - (r.name == "Pinavia" ? 0 : r.joins == "cross" ? 4 : 2), $"{what}: {m} directions for {ends} legs");
            });
        }
        // Which road lies on top, with more legs than four.
        foreach (var x in kinds.Where(x => x.spokes > 0 && x.layers.Length > 0)) foreach (string legs in x.joins == "road" ? new[] { "r90", "r60 r120 r270", "h60 r120 h240 r300" } : new[] { "r45", "h45 r225" }) foreach (int order in x.layers) foreach (int at in new[] { 0, 1 })
        {
            var r = x; string star = legs; int layers = order, kind = at; stars.Add(() =>
            {
                string what = $"{r.name}, spokes {star}, layers {layers}, {kind}"; var s = Star(r, star, 60); s.limits.layers = layers; if (kind == 1) s.land = v => 5 * (Math.Sin(v.x / 310) * Math.Cos(v.z / 360 + 1) + Math.Sin((v.x + v.z) / 430 + 2));
                var q = Run(s, r); if (q.Best == null) { lock (s_Lock) buried.Add($"{what}: {q.Why}"); return; } var p = q.Best; Check(Layers.Of(p) == layers, $"{what}: it has {Layers.Of(p)}"); Sound(what, p); Under(what, p); p.Trim(); Cut(what, r, p);
            });
        }
        // Raised and lowered as a whole: every type, by the steps of the game, on level land and on hills, and with each order that it takes.
        var raised = new List<Action>(); double[] lifts = { 1.25, 2.5, 3.75, 5, 7.5, 10, 30, 50, -1.25, -3.75, -5, -10, -20 };
        foreach (var x in kinds.Where(x => !x.drawn)) foreach (double up in lifts) foreach (int at in new[] { 0, 1, 2, 3 })
        {
            var r = x; double lift = up; int kind = at; if (kind == 3 && r.layers.Length == 0) continue; raised.Add(() =>
            {
                int order = kind < 3 ? 0 : r.layers[Array.IndexOf(lifts, lift) % r.layers.Length]; string what = FormattableString.Invariant($"{r.name}, raised by {lift}, {(kind == 0 ? "level" : kind == 1 ? "hills" : kind == 2 ? "a road below" : "layers " + order)}");
                Func<double, Site> raise = to => { var s = Place(r, 90, 0, 24); s.ends = r.joins == "end"; s.limits.layers = order; if (kind == 1) s.land = v => 7 * (Math.Sin(v.x / 310) * Math.Cos(v.z / 360 + 1) + Math.Sin((v.x + v.z) / 430 + 2)); if (kind == 2) s.through.Add(Track.Through("street", Kind.Fixed, new[] { new V(260, -900), new V(260, 900) }, 5, new[] { 0.0, 0 })); Check(Settings.Set(s, "elevation", new[] { to }) == null, what); s.Raise(); return s; };
                var q = Run(raise(lift), r); var usual = Run(raise(0), r); if (usual.Best == null) return; if (q.Best == null) { lock (s_Lock) s_Raised.Add($"{what}: {q.Why}"); return; }
                var p = q.Best; Sound(what, p); Under(what, p); p.Trim(); Level(what, p); Cut(what, r, p); Under(what + ", cut", p); if (kind != 0) return;
                foreach (var t in p.tracks.Where(t => t.kind == Kind.Main || t.kind == Kind.Road && !t.level)) foreach (int i in new[] { 0, t.Count - 1 }) if (t.p[i].Length > 300 && !p.joints.Any(j => j.names.Length > 1 && j.names.Contains(t.name) && (j.at - t.p[i]).Length < 5)) Check(t.y[i] - lift > -1, $"{what}: {t.name} ends {t.y[i]:0.0} m high");
                // It keeps its shape: the same sizes, and every road just so much higher.
                var was = usual.Best; was.Trim(); double off = was.used.Max(u => Math.Abs(u.Value - p.used[u.Key]) / Math.Max(1, Math.Abs(u.Value))), apart2 = p.tracks.Zip(was.tracks, (a, b) => a.Count != b.Count ? 99 : a.y.Zip(b.y, (y, z) => Math.Abs(y - z - lift)).Max()).Max(); if (off > 0.001 || apart2 > 0.1) lock (s_Lock) s_Moved.Add($"{what}: sizes {off:P0}, heights {apart2:0.0} m");
            });
        }
        if (args.Contains("raised")) work = raised; else if (args.Contains("stars")) work = stars; else if (args.Contains("roads")) work = work.Skip(wide).ToList(); else if (args.Contains("layers")) work = work.Skip(ordered).Take(wide - ordered).ToList();
        if (args.Contains("stumps")) work = work.Skip(hilly - 33).Take(33).ToList();
        if (args.Contains("slopes")) work = work.Skip(hilly).Skip(Solver.Recipes.Count(x => !x.drawn) * 10).Take(21).ToList();
        if (args.Contains("hills")) work = work.Skip(hilly).Take(ordered - hilly).ToList(); if (args.Contains("ends")) work = work.Skip(tail).Take(guide - tail).ToList(); if (args.Contains("guide")) work = work.Skip(guide).Take(guideTo - guide).ToList(); if (args.Contains("place")) work = work.Skip(hilly).Take(Solver.Recipes.Count(x => !x.drawn)).ToList();
        if (args.All(a => a.StartsWith("type=") || a.Contains("/"))) work.AddRange(stars);
        int n = 0; string part = args.FirstOrDefault(a => a.Contains("/")); if (part != null) { var f = part.Split('/'); int of = int.Parse(f[1]), which = int.Parse(f[0]); work = work.Where((x, i) => i % of == which).ToList(); }
        Parallel.ForEach(work, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, w => { try { w(); } catch (Exception e) { Check(false, e.ToString()); } Interlocked.Increment(ref n); });
        // On several processors a search finds just what it finds on one. Not beside the others, because the number of processors holds for all.
        if (part == null || part.StartsWith("0/")) foreach (var r in kinds.Where(x => !x.drawn)) foreach (string set in new[] { "", "ramp_lanes 2", "lane_drop 3", "entry_lane 310" })
        {
            Func<int, string> found = most =>
            {
                int usual = Processors.most; Processors.most = most; try { var s = Place(r, 90, 0, set == "" ? 60 : 24); if (set != "") { var w = set.Split(' '); Settings.Set(s, w[0], new[] { double.Parse(w[1]) }); } var q = Solver.Run(s, r); return q.tried + "; " + string.Join("; ", q.refused.Select(x => x.Key + " " + x.Value)) + string.Concat(q.plans.Select(p => $"; {p.score:R} " + string.Join(" ", p.used.Select(u => u.Value.ToString("R"))) + string.Join(" ", p.swapped) + p.tracks.Sum(t => t.y?.Sum() ?? 0).ToString("R"))); }
                finally { Processors.most = usual; }
            };
            string one = found(1), more = found(4); Check(one == more, $"{r.name}, {set}: {one} on one processor, and {more} on four"); n++;
        }
        foreach (string x in s_Raised.OrderBy(x => x)) Console.WriteLine("raised, nothing fits: " + x); foreach (string x in s_Moved.OrderBy(x => x)) Console.WriteLine("raised, another shape: " + x);
        foreach (string x in slow) Console.WriteLine("slow: " + x);
        foreach (string x in hills) Console.WriteLine("hills, nothing fits: " + x);
        foreach (string x in buried) Console.WriteLine("layers, nothing fits: " + x); Check(buried.Count < 35, buried.Count + " orders give nothing");
        if (mixes.Count > 0 && unfit.Count > 0) Console.WriteLine($"mixed, no plan for {unfit.Count}, at a right angle: " + string.Join(", ", unfit.Where(x => x.Contains(" 90 degrees, radius 0:")).Select(x => x.Split(' ')[2].TrimEnd(',')).OrderBy(x => x)));
        foreach (string x in apart.OrderBy(x => x)) Console.WriteLine("not on one road: " + x);
        small.Sort(); foreach (string x in small) Console.WriteLine("tight: " + x);
        foreach (string x in none) Console.WriteLine("nothing fits: " + x); Check(none.Count < 15, none.Count + " settings give nothing");
        s_Slopes.Sort(); if (s_Slopes.Count > 0) Console.WriteLine($"joints: {s_Slopes.Count}, slopes apart by {s_Slopes[s_Slopes.Count / 2]:0.00}% in the middle, {s_Slopes[s_Slopes.Count * 99 / 100]:0.00}% at 99 of 100, {s_Slopes.Last():0.00}% at most; steps up to {s_Steps:0.00} m");
        // Settings that cannot be get an answer with the value to change, and what may be asked for counts.
        Func<string, string, double, Answer> asked = (type, name, v) =>
        {
            var x = new Site { tries = 6, a = Highway.Bent("A", new V(), Math.PI / 2), b = Highway.Bent("B", new V(), 0) }; string wrong = Settings.Set(x, name, new[] { v }); Check(wrong == null, $"{name} {v} is refused: {wrong}");
            if (name == "least_loop_radius") Settings.Set(x, "loop_radius", new[] { v - 15 }); return Solver.Run(x, Solver.Recipes.First(q => q.name == type));
        };
        Check(asked("Cloverstack", "corners", 2).Why?.Contains("corners from 0 to 1") == true, "corners 2 of a Cloverstack gets no clear answer"); Check(asked("Three flyovers and a loop", "corners", 2).tried > 0, "corners 2 of three flyovers is not tried");
        Check(asked("Cloverstack", "shared_exits", 0).tried > 0, "shared_exits 0 is not tried"); Check(asked("Cloverleaf", "least_loop_radius", 70).Why?.Contains("least_loop_radius") == true, "a loop under least_loop_radius is taken");
        Check(s_OnRoad <= 0.001 * s_Posts, $"{s_OnRoad} of {s_Posts} pillars stand on a road below: " + string.Join("; ", s_Where.Take(8))); Console.WriteLine($"pillars on a road below: {s_OnRoad} of {s_Posts}");
        Console.WriteLine($"{(s_Bad == 0 ? "ok" : "BAD")}: {s_Good} checks passed, {s_Bad} failed, {n} cases, {watch.Elapsed.TotalSeconds:0} s");
        return s_Bad == 0 ? 0 : 1;
    }
}
