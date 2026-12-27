using System;
using System.Collections.Generic;
using System.Linq;
using Line = System.Collections.Generic.KeyValuePair<RampSolver.V, double>;

namespace RampSolver
{
    /// <summary>Interchanges around a ring: a roundabout under, over or between the roads, and the Pinavia.</summary>
    internal static class Rings
    {
        private const double kPi = Math.PI;
        /// <summary>The most legs at a roundabout. Between them its ramps need room as well.</summary>
        private const int kSpokes = 8;
        /// <summary>The least angle between the spokes and the ramps of a roundabout, along its ring, and the metres that are needed there.</summary>
        private const double kLeast = 11 * kPi / 180, kRoom = 26;

        public static IEnumerable<Recipe> All()
        {
            var knobs = new[] { new Knob("ring_radius", 70, 95, 160, "radius of the roundabout"), new Knob("reach", 240, 270, 420, "from the crossing to where the ramps leave and join") };
            yield return new Recipe { name = "Roundabout, two levels", about = "the road ends at a large roundabout over the highway", joins = "road", least = 65, most = 115, knobs = knobs, layers = new[] { 1, 2, 3, 5, 7, 8 }, spokes = kSpokes, build = (s, k) => Ring(s, k, false) };
            yield return new Recipe { name = "Roundabout, three levels", about = "a large roundabout between two highways", joins = "cross", least = 65, most = 115, knobs = knobs, spokes = kSpokes, build = (s, k) => Ring(s, k, true) };
            yield return new Recipe { name = "Pinavia", about = "all traffic runs around a wide ring; each road in climbs over it once, and nobody changes lanes", joins = "cross", least = 70, most = 110, build = Pinavia, layers = new int[0], spokes = 6, grows = true,
                knobs = new[] { new Knob("ring_size", 260, 275, 420, "from the middle to the sides of the ring") { least = 200 }, new Knob("ring_roundness", 0, 40, 100, "percent: 0 is a square ring with rounded corners, 100 a circle") { hard = true }, new Knob("entry_radius", 110, 170, 260, "bend of the roads in and out"), new Knob("outer_radius", 100, 150, 260, "bend of the right turns") } };
        }

        private static Built Ring(Site site, Func<string, double> k, bool three)
        {
            if (site.Star) return Spokes(site, k, three);
            double r = k("ring_radius"); string why; Plan plan; Track[] hosts; V c; Track crossing = null;
            if (three)
            {
                plan = site.Begin("Roundabout, three levels"); hosts = site.Carriageways(site.a, plan, 0).Concat(site.Carriageways(site.b, plan, 2)).ToArray(); c = site.a.middle.At(0, out _);
                foreach (var h in hosts) { plan.ways.Add(h.name + " to ring"); plan.ways.Add("ring to " + h.name); }
            }
            else { plan = Roads.Begin(site, "Roundabout, two levels", out var halves); hosts = halves.Select(h => h.host).ToArray(); c = halves[0].road.At(0, out _); var road = crossing = halves[0].road; Roads.Lay(plan, site, road, "road in", road.first, -r); Roads.Lay(plan, site, road, "road out", r, road.Last); plan.Join(road.At(-r, out _), 25, "ring", "road in"); plan.Join(road.At(r, out _), 25, "ring", "road out"); }
            Roads.Ring(plan, "ring", c, r, 1);
            var names = new List<string> { "ring" }; foreach (var h in hosts) { names.Add("off " + h.name); names.Add("on " + h.name); }
            // As at any roundabout a ramp comes from outside, close to the leg that it belongs to, and reaches the ring at a steep angle. Between two
            // legs there are two of them, so where the legs are closer together the ramps lie closer to their legs.
            double lean = 60 * kPi / 180;
            foreach (var h in hosts)
            {
                h.At(0, out double g); double way = 0; if (three) hosts.First(o => o.name[0] != h.name[0]).At(0, out way); else crossing.At(0, out way);
                double x = Track.Wrap(way - g + kPi / 2); if (Math.Abs(x) > kPi / 2) x = Track.Wrap(x + kPi);
                Func<double, double> apart = between => Math.Min(30 * kPi / 180, between / 2 - 11 * kPi / 180);
                double a = g - kPi + apart(kPi / 2 + x); var p = c + V.Along(a) * r;
                if (plan.Reach("off " + h.name, h, -k(Solver.One("reach", "off " + h.name)), true, new[] { new Line(p, a + kPi / 2 + lean) }, new[] { 95.0 }, 38, 0.5, out why) == null) return why;
                plan.Join(p, 45, names.ToArray());
                a = g - apart(kPi / 2 - x); p = c + V.Along(a) * r;
                if (plan.Reach("on " + h.name, h, k(Solver.One("reach", "on " + h.name)), false, new[] { new Line(p, a + kPi / 2 - lean) }, new[] { 95.0 }, 38, 0.5, out why) == null) return why;
                plan.Join(p, 45, names.ToArray());
            }
            return plan;
        }

        /// <summary>
        /// A roundabout with any number of legs. The first highway runs through under it, with three levels the second one over it, and both have ramps to the ring.
        /// All other legs end at the ring: a road at one place, a highway with each of its directions at a place of its own.
        /// </summary>
        private static Built Spokes(Site site, Func<string, double> k, bool three)
        {
            string name = three ? "Roundabout, three levels" : "Roundabout, two levels"; if (site.a == null || three && site.b == null) return name + (three ? ": two highways have to run straight through" : ": a highway has to run straight through");
            var plan = site.Begin(name); plan.low = !three; plan.three = three; double r = k("ring_radius"), lean = 60 * kPi / 180; V c = new V(); string why; var between = site.Between(out var legs); int n = legs.Length;
            var hosts = new List<Track[]> { site.Carriageways(site.a, plan, 0) }; if (three) hosts.Add(site.Carriageways(site.b, plan, 2)); plan.legs.Add(site.a); if (three) plan.legs.Add(site.b);
            var on = new List<KeyValuePair<double, string>>(); var ins = new List<string>(); var outs = new List<string>(); var names = new List<string> { "ring" }; Roads.Ring(plan, "ring", c, r, 1);
            for (int i = 0; i < n; i++)
            {
                var leg = legs[i]; if (leg.half > 0 && leg.half <= (three ? 2 : 1)) continue;
                if (leg.road != null)
                {
                    double s = Leaves(leg.road, c, r, true); if (double.IsNaN(s)) return $"{leg.road.name}: too short to end at the roundabout"; var t = leg.road.Part(s, leg.road.Last); if (t == null) return $"{leg.road.name}: too short to end at the roundabout"; t.kind = Kind.Road; t.width = leg.roadWidth; t.lanes = Math.Max(1, (int)((leg.roadWidth - 4) / 3.5)); t.twoWay = true;
                    plan.Add(t, 2); plan.Join(t.p[0], 25, "ring", t.name); on.Add(At(t.p[0] - c, t.name)); ins.Add(t.name); outs.Add(t.name); continue;
                }
                var h = site.Carriageways(leg.highway, plan, 1); plan.legs.Add(leg.highway); double from = Leaves(h[0], c, r, true), to = Leaves(h[1], c, r, false); if (double.IsNaN(from) || double.IsNaN(to)) return $"{leg.highway.middle.name}: too short to end at the roundabout";
                Track z = plan.Cut(h[0], from, h[0].Last), a = plan.Cut(h[1], h[1].first, to); if (z == null || a == null) return $"{leg.highway.middle.name}: too short to end at the roundabout";
                plan.Join(z.p[0], 25, "ring", z.name); plan.Join(a.p[a.Count - 1], 25, "ring", a.name); on.Add(At(z.p[0] - c, z.name)); on.Add(At(a.p[a.Count - 1] - c, a.name)); outs.Add(z.name); ins.Add(a.name);
            }
            foreach (var pair in hosts) foreach (var h in pair) { names.Add("off " + h.name); names.Add("on " + h.name); }
            for (int x = 0; x < hosts.Count; x++) foreach (var h in hosts[x])
            {
                // The leg that its traffic comes from has the ramp off on its left, seen from the middle, and the one that it goes to has the ramp on on its right.
                h.At(0, out double g); int goes = Enumerable.Range(0, n).Where(i => legs[i].half == x + 1).OrderBy(i => Math.Abs(Track.Wrap(legs[i].Heading - g))).DefaultIfEmpty(-1).First(), comes = Enumerable.Range(0, n).Where(i => legs[i].half == x + 1 && i != goes).DefaultIfEmpty(-1).First();
                if (goes < 0 || comes < 0) return name + ": the highway that runs through needs both of its legs"; outs.Add(h.name); ins.Add(h.name);
                // One ramp between it and a leg that ends at the ring, two between it and one that runs through as well. The ramp passes beside the highway, not over it.
                Func<int, int, double> apart = (gap, other) => Math.Min(30 * kPi / 180, legs[other].half > 0 && legs[other].half <= hosts.Count ? between[gap] / 2 - kLeast : between[gap] - kRoom / r - (legs[other].highway == null ? 0 : legs[other].highway.gap / 2 / r));
                string off = "off " + h.name, back = "on " + h.name; double x1 = apart(comes, (comes + 1) % n), x2 = apart((goes + n - 1) % n, (goes + n - 1) % n), a = legs[comes].Heading + x1, z = legs[goes].Heading - x2, beside = hosts[x][0].width / 2 + (hosts[x][0].p[0] - hosts[x][1].p[hosts[x][1].Count - 1]).Length / 2 + 8;
                if (Math.Min(x1, x2) < 5 * kPi / 180) return name + ": two of its legs lie too close together for the ramps between them";
                if (r * Math.Sin(Math.Min(x1, x2)) < beside) return FormattableString.Invariant($"ring_radius has to be at least {beside / Math.Sin(Math.Min(x1, x2)):0} m, or a ramp meets the roundabout over the highway");
                var p = c + V.Along(a) * r; if (plan.Reach(off, h, -k(Solver.One("reach", off)), true, new[] { new Line(p, a + kPi / 2 + lean) }, new[] { 95.0 }, 38, 0.5, out why) == null) return why; plan.Join(p, 45, names.ToArray()); on.Add(new KeyValuePair<double, string>(a, off));
                p = c + V.Along(z) * r; if (plan.Reach(back, h, k(Solver.One("reach", back)), false, new[] { new Line(p, z + kPi / 2 - lean) }, new[] { 95.0 }, 38, 0.5, out why) == null) return why; plan.Join(p, 45, names.ToArray()); on.Add(new KeyValuePair<double, string>(z, back));
            }
            // Between two places on the ring there has to be a piece of it.
            var round = on.Select(q => new KeyValuePair<double, string>((q.Key % (2 * kPi) + 2 * kPi) % (2 * kPi), q.Value)).OrderBy(q => q.Key).ToList();
            for (int i = 0; i < round.Count; i++)
            {
                var q = round[(i + 1) % round.Count]; double free = (q.Key - round[i].Key + 2 * kPi) % (2 * kPi), need = q.Value.Length == 2 && round[i].Value.Length == 2 && q.Value[0] == round[i].Value[0] ? kRoom * 0.6 : kRoom;
                if (free * r < need) return FormattableString.Invariant($"ring_radius has to be at least {need / Math.Max(0.02, free):0} m, or {round[i].Value} and {q.Value} meet the roundabout too close together");
            }
            foreach (string a in ins) foreach (string z in outs) if (a != z && !(a[0] == z[0] && a.Length == 2 && z.Length == 2)) plan.ways.Add(a + " to " + z);
            return plan;
        }

        private static KeyValuePair<double, string> At(V v, string name) => new KeyValuePair<double, string>(Math.Atan2(v.z, v.x), name);

        /// <summary>The distance along a leg where it crosses the ring: out of it or into it. No number when it does not.</summary>
        private static double Leaves(Track t, V c, double r, bool outward)
        {
            for (int i = 1; i < t.Count; i++)
            {
                int a = outward ? i - 1 : t.Count - i, b = outward ? i : a - 1; double x = (t.p[a] - c).Length - r, y = (t.p[b] - c).Length - r; if (x > 0 || y <= 0) continue;
                double s = t.Station(a) + (t.Station(b) - t.Station(a)) * (-x / (y - x)); return s;
            }
            return double.NaN;
        }

        /// <summary>
        /// Its legs, counted to the left, and a side of the ring between each and the next. Traffic from leg i that does not turn right climbs over the ring,
        /// lands on the inner lanes of side i, and is on the outer ones when its exit comes: every side starts new inner lanes and gives off its outer ones.
        /// With five legs or more a lane more goes round, and who goes far round has to change lanes once.
        /// </summary>
        private static Built Pinavia(Site site, Func<string, double> k)
        {
            var plan = site.Begin("Pinavia"); var l = plan.limits; double t = site.Angle; var b = site.b; string why = null; int n = 4; Track[] outs, ins; V c = new V(); double D = k("ring_size"), re = k("entry_radius");
            if (site.Star)
            {
                site.Between(out var legs); n = legs.Length; if (legs.Any(x => x.highway == null)) return "Pinavia: a normal road can not end at it, only highways"; outs = new Track[n]; ins = new Track[n];
                for (int i = 0; i < n; i++) { var h = site.Carriageways(legs[i].highway, plan, 0); outs[i] = h[0]; ins[i] = h[1]; plan.legs.Add(legs[i].highway); }
            }
            else
            {
                if (t > kPi) b = Ends.Turned(b); Track[] A = site.Carriageways(site.a, plan, 0), B = site.Carriageways(b, plan, 0); c = site.a.middle.At(0, out _);
                // Outward along A, against B, against A, along B.
                outs = new[] { A[0], B[1], A[1], B[0] }; ins = new[] { A[1], B[0], A[0], B[1] };
            }
            // The lanes that stay on the ring where others leave it, and how much wider that makes it to both sides than with one.
            int stay = n > 4 ? 2 : 1; double lane = l.lane, more = (stay - 1) * lane / 2, start = D * 1.6; var f = new double[n];
            // The legs are where the roads really arrive, also on a curve. The bend into the widest side begins furthest out.
            for (int pass = 0; pass < 3; pass++)
            {
                for (int i = 0; i < n; i++) { V q = outs[i].At(start, out _) - c; f[i] = Math.Atan2(q.z, q.x); }
                double far = 0;
                for (int i = 0; i < n; i++) { double half = (((f[(i + 1) % n] - f[i]) % (2 * kPi) + 2 * kPi) % (2 * kPi)) / 2; if (half > 1.4) return "Pinavia: two of the roads lie too far apart"; far = Math.Max(far, (D + 5 * lane + more) / Math.Cos(half) + Math.Max(re, k("outer_radius")) * Math.Abs(Path.Tangent(kPi / 2 - half))); }
                start = far + 40;
            }
            // The roads out go on from there: a leg that ends before has no room for the way in and out.
            for (int i = 0; i < n; i++)
            {
                double most = outs[i].Last - 20; if (start <= most) continue; string no = FormattableString.Invariant($"Pinavia: a road is {start - most:0} m too short for the ring and its bends"); if (!site.lenient) return no;
                Nearest.Lengthen(outs[i], start + 100); Nearest.Lengthen(ins[i], -start - 100); plan.Note(no, 2 + (start - most) / 100);
            }
            Func<int, double> dir = i => { double x = f[i % n], y = f[(i + 1) % n]; double w = ((y - x) % (2 * kPi) + 2 * kPi) % (2 * kPi); return x + w / 2; };
            Func<int, double, Line> side = (i, off) => new Line(c + V.Along(dir(i)) * (D + off), dir(i) + kPi / 2);
            double land = l.clear / l.rampSlope + 60; const double beside = 8;
            var towards = new double[n]; for (int i = 0; i < n; i++) towards[i] = i == 0 ? dir(0) : towards[i - 1] + (Track.Wrap(dir(i) - dir(i - 1)) + 2 * kPi) % (2 * kPi);
            var loop = new Loop(c, towards, D, k("ring_roundness") / 100, Math.Max(115, l.ramp + lane + more));
            var into = new Track[n]; var ring = new Track[n]; var core = new Track[n]; var outof = new Track[n]; var rest = new Track[n]; double[] part = new double[n], join = new double[n];
            Func<int, double, double, V> spot = (i, off, along) => loop.At(loop.mid[i] + along, off, out _);
            for (int i = 0; i < n; i++)
            {
                // The road in climbs over the corner of the ring and comes down on its inner side. Where it is down, the two become one; a little before
                // that the way out parts from the ring, so that those who leave and those who enter never cross.
                V from = ins[i].At(-start, out double hi); into[i] = Into(loop, i, new Line(from, hi), re, -1.5 * lane - more - beside, -1.5 * lane - more, land + 85, 80, l, out join[i], out why); if (into[i] == null) return why;
                part[i] = join[i] - Math.Max(110, 2 * l.Beside(2, stay) - 20); // as late as can be: then the way out is short
                into[i].width = 2 * lane + 4; into[i].lanes = 2;
            }
            for (int i = 0; i < n; i++)
            {
                // Three lanes round each corner. Two leave, one stays, and two come in beside it: the ring moves in by a lane's width on each side.
                int j = (i + 1) % n, last = (i + n - 1) % n; V to = outs[j].At(start, out double ho); loop.At(loop.mid[i] + part[i], 0, out double along);
                double begin = loop.mid[last] + join[last] - (i == 0 ? loop.Length : 0), end = loop.mid[i] + part[i];
                if (end - begin < 100) return FormattableString.Invariant($"ring {i + 1}: {100 - (end - begin):0} m too little room between a way in and the next way out");
                // It is out at its place on this side before the way in comes down beside it.
                double corner = loop.mid[last] + loop.half[last] - (i == 0 ? loop.Length : 0), leaves = Math.Max(begin, corner - 160), there = Math.Min(end, Math.Max(corner + 20, leaves + 140));
                ring[i] = loop.Lay("ring " + (i + 1), begin, end, s => -lane * Math.Cos(kPi * Math.Max(0, Math.Min(1, (s - leaves) / (there - leaves)))));
                core[i] = loop.Lay("core " + (i + 1), loop.mid[i] + part[i], loop.mid[i] + join[i], s => 0); core[i].first = 0;
                // Straight for its leg where there is room for that bend; otherwise along the ring for a while.
                foreach (double off in new[] { 0, 6 * lane, 5 * lane, 4 * lane })
                {
                    var by = new List<Line> { new Line(spot(i, 1.5 * lane + more, part[i]), along - l.stubAngle), new Line(to, ho) }; if (off > 0) by.Insert(1, side(i, off + more));
                    outof[i] = Path.Corners("out " + (i + 1), by, off > 0 ? new[] { re, re } : new[] { re }, l.ramp, out why); if (outof[i] != null) break;
                }
                if (outof[i] == null) return why;
                ring[i].width = (stay + 2) * lane + 4; ring[i].lanes = stay + 2; core[i].width = stay * lane + 4; core[i].lanes = stay; outof[i].width = 2 * lane + 4; outof[i].lanes = 2;
            }
            for (int i = 0; i < n; i++)
            {
                // The right turn parts from the road in and joins the road out like any ramp, and stays outside of everything between.
                double sr = k(Solver.One("outer_radius", "right " + (i + 1))); V from = ins[i].At(-start, out double hi), to = outs[(i + 1) % n].At(start, out double ho); V r0 = from + V.Right(hi) * (1.5 * lane), r1 = to + V.Right(ho) * (1.5 * lane); bool clear = false; why = null;
                for (double off = 4.5 * lane + more; off < 4.5 * lane + more + 160 && !clear; off += lane)
                {
                    rest[i] = Path.Corners("right " + (i + 1), new[] { new Line(r0, hi - l.stubAngle), side(i, off), new Line(r1, ho + l.stubAngle) }, new[] { sr, sr }, l.ramp, out why); if (rest[i] == null) continue;
                    clear = true; int skip = (int)(90 / rest[i].step);
                    foreach (var o in new[] { into[i], outof[i], ring[i], ring[(i + 1) % n], core[i] }) if (clear && Near(rest[i], o == into[i] ? skip : 0, rest[i].Count - (o == outof[i] ? skip : 0), o, (o.width + lane + 4) / 2 + 3)) clear = false;
                }
                if (rest[i] == null) return why; if (!clear) return $"right {i + 1}: no room outside the ring";
            }
            for (int i = 0; i < n; i++) { plan.Add(into[i], 2); plan.Add(ring[i], 1); plan.Add(core[i], 1); plan.Add(outof[i], 0.5); plan.Add(rest[i], 0.4); }
            for (int i = 0; i < n; i++)
            {
                int next = (i + 1) % n; string a = "in " + (i + 1), z = "out " + (i + 1), r = "right " + (i + 1), one = "core " + (i + 1);
                plan.Join(spot(i, 0, part[i]), 45, "ring " + (i + 1), one, z); plan.Join(spot(i, 0, join[i]), 45, a, one, "ring " + (next + 1));
                plan.Join(outof[i].p[outof[i].Count - 1], 60, z, r, outs[next].name); plan.Join(into[i].p[0], 60, a, r, ins[i].name);
                plan.mouths.Add(new Mouth { ramp = outof[i], host = core[i], station = core[i].first, leaves = true, side = Side.Right });
                plan.mouths.Add(new Mouth { ramp = into[i], host = core[i], station = core[i].Last, side = Side.Left });
                plan.mouths.Add(new Mouth { ramp = rest[i], host = into[i], station = into[i].first, leaves = true, side = Side.Right });
                plan.mouths.Add(new Mouth { ramp = rest[i], host = outof[i], station = outof[i].Last, side = Side.Right });
            }
            foreach (var x in ins) plan.Cut(x, x.first, -start);
            if (site.Star) { foreach (var x in outs) plan.Cut(x, start, x.Last); for (int i = 0; i < n; i++) for (int j = 1; j < n; j++) plan.ways.Add($"{ins[i].name} to {outs[(i + j) % n].name}"); return plan; }
            foreach (var whole in outs) { var tail = whole.Part(start, whole.Last); tail.name = whole.name + " on"; plan.Add(tail, 0); foreach (var g in plan.joints.ToArray()) if (g.names.Contains(whole.name) && g.names[0].StartsWith("out")) plan.Join(g.at, g.reach, g.names[0], g.names[1], tail.name); }
            for (int i = 0; i < n; i++) for (int j = 1; j < n; j++) plan.ways.Add($"{ins[i].name} to {outs[(i + j) % n].name} on");
            return plan;
        }

        /// <summary>Whether every second place of a track, from one to before another, lies nearer than so many metres to one of every second place of the other track.</summary>
        private static bool Near(Track t, int from, int to, Track other, double least)
        {
            V[] a = t.p, b = other.p; double step = other.step;
            for (int i = from; i < to; i += 2)
            {
                double x = a[i].x, z = a[i].z;
                for (int j = 0; j < b.Length;)
                {
                    double u = x - b[j].x, w = z - b[j].z, d = Math.Sqrt(u * u + w * w); if (d < least) return true;
                    // From one place to the next it comes nearer by a step at most, so those before that can be left out.
                    double spare = (d - least - 0.01) / step; j += spare > 0 && spare < 1e6 ? ((int)spare | 1) + 1 : 2;
                }
            }
            return false;
        }

        /// <summary>
        /// A road into the ring: from its leg over the corner, beside the inner edge, and at the angle of a joint onto the inner lanes. room: the metres that it needs from where
        /// it crosses the ring to there. It joins at the end of the even part of the side, or further round where it takes longer to come down, and may lack so many spare metres for that: whether the slope is enough is worked out later. join: how far behind the middle of the side.
        /// </summary>
        private static Track Into(Loop loop, int i, Line leg, double radius, double beside, double joined, double room, double spare, Limits l, out double join, out string why)
        {
            string name = "in " + (i + 1); why = null; int n = loop.mid.Length; double mid = loop.mid[i], corner = mid - loop.half[(i + n - 1) % n], late = loop.half[i] - 30; join = loop.even[i] - 10; V u = V.Along(leg.Value);
            // The last piece as if the ring were straight, x along it and z to its left: from beside it to the joint.
            var end = Path.Corners(name, new[] { new Line(new V(-150, -beside), 0), new Line(new V(0, -joined), -l.stubAngle) }, new[] { radius }, l.ramp, out why); if (end == null) return null;
            int first = 0; while (first < end.Count - 1 && end.p[first + 1].z > -beside - 0.01) first++; double lead = -end.p[first].x;
            // The first place beside the ring that a bend of this radius reaches from the leg.
            Func<double, double> over = s =>
            {
                V q = loop.At(s, beside, out double h), v = V.Along(h); double x = u.Cross(v), turn = Track.Wrap(h - leg.Value); if (Math.Abs(x) < 0.01 || turn > -0.02) return -1e9; V at = leg.Key + u * ((q - leg.Key).Cross(v) / x);
                return (q - at).Dot(v) - radius * Path.Tangent(turn);
            };
            double on = corner; while (on < mid + late && over(on) < 0) on += 5; if (on >= mid + late) { why = name + ": no room for its bend beside the ring"; return null; }
            if (on > corner) { double low = on - 5; for (int pass = 0; pass < 20; pass++) { double m = (low + on) / 2; if (over(m) < 0) low = m; else on = m; } }
            var place = loop.At(on, beside, out double heading); var bend = Path.Corners(name, new[] { leg, new Line(place, heading) }, new[] { radius }, l.ramp, out why); if (bend == null) return null;
            // Down from where it is over the ring.
            int cross = 0; double least = 1e18; var line = new List<V>(); for (double s = corner - 60; s < corner + 100; s += 4) line.Add(loop.At(s, 0, out _)); var corners = line.ToArray();
            for (int x = 0; x < bend.Count; x++) { V q = bend.p[x]; for (int m = 0; m < corners.Length; m++) { double dx = q.x - corners[m].x, dz = q.z - corners[m].z, d = dx * dx + dz * dz; if (d < least && Math.Sqrt(d) < Math.Sqrt(least)) { least = d; cross = x; } } }
            double free = room - (bend.Count - 1 - cross) * bend.step, need = on; V here = loop.At(need, beside, out _); for (double done = 0; done < free; need += 5) { V next = loop.At(need + 5, beside, out _); done += (next - here).Length; here = next; }
            join = Math.Max(join, Math.Max(need, on + lead + 5) - mid); if (join > late && join <= late + spare) join = late; if (join > late) { why = FormattableString.Invariant($"{name}: {join - late:0} m too little room to come down beside the ring"); return null; }
            var all = bend.p.ToList(); double last = mid + join; for (double s = on + 4; s < last - lead - 2; s += 4) all.Add(loop.At(s, beside, out _));
            for (int x = first; x < end.Count; x++) all.Add(loop.At(last + end.p[x].x, -end.p[x].z, out _));
            loop.At(last, 0, out double onto); var r = Track.Through(name, Kind.Ramp, all); Loop.Finish(r, leg.Value, onto - l.stubAngle); r.rough = bend.rough + end.rough + loop.Rough(on, last); return r;
        }
    }
}
