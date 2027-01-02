using System;
using System.Collections.Generic;
using System.Linq;
using Line = System.Collections.Generic.KeyValuePair<RampSolver.V, double>;

namespace RampSolver
{
    /// <summary>
    /// A normal road crosses a highway. Each is worked out for one side of the highway, and once more for the other side with everything turned
    /// round: on each side the road comes from outside, meets the ramps, and goes over the highway.
    /// </summary>
    internal static class Roads
    {
        private const double kPi = Math.PI;
        private static readonly Knob
            s_Reach = new Knob("reach", 230, 330, 520, "from the crossing to where the outer ramps leave and join the highway"),
            s_Apart = new Knob("road_distance", 55, 75, 130, "from the crossing to where the ramps meet the road"),
            s_Loop = new Knob("loop_radius", 50, 60, 85, "bend of the loops"),
            s_Out = new Knob("loop_start", 34, 44, 90, "from the crossing to where the loops touch the road"),
            s_Room = new Knob("around", 50, 72, 240, "from the loops to where the outer ramps meet the road") { high = 120, loops = 2 },
            s_Rings = new Knob(kRings, 0, 0, 3, "which sides of the highway have a roundabout where the outer ramps meet the road; 0: none, 1: the first, 2: the second, 3: both") { whole = true, hard = true, preset = true },
            s_Ring = new Knob("ring_radius", 24, 30, 45, "bend of the roundabouts"),
            s_Open = new Knob(kOpen, 0, 0, 4, "0: loops in all four corners, 1 to 4: this corner has none") { whole = true, hard = true, preset = true };
        /// <summary>Which sides have roundabouts: 1 for the first, 2 for the second, 3 for both.</summary>
        internal const string kRings = "roundabouts", kFull = "Road cloverleaf", kOpen = "open_corner";
        /// <summary>The sizes of a type with those of its roundabouts.</summary>
        private static Knob[] Round(params Knob[] sizes) => sizes.Concat(new[] { s_Rings, s_Ring }).ToArray();
        /// <summary>The bend of the roundabout on one side of the highway, or 0.</summary>
        private static double Ringed(Func<string, double> k, int side) => ((int)k(kRings) & side + 1) != 0 ? k(s_Ring.name) : 0;

        public static IEnumerable<Recipe> All()
        {
            yield return New("Diamond", "four ramps to two junctions on the road", 60, 120, Round(s_Reach, s_Apart), (s, k) => Diamond(s, k, i => Ringed(k, i)));
            // One interchange with two presets: kDogbone shapes the one into the other.
            yield return New("Double roundabout", "a diamond with a roundabout at both junctions", 50, 130, Bones(70, 80, 140, 24, 32, 50, 0), Bone);
            yield return new Recipe { name = "Dogbone", about = "one one-way road around both junctions and over the highway, shaped like a bone: gentler bends than two roundabouts, and nobody gives way on the bridge", joins = "road", least = 50, most = 130, layers = new[] { 1, 2, 3, 5, 7, 8 }, build = Bone, knobs = Bones(90, 125, 200, 30, 40, 60, 100) };
            var half = New("Half diamond", "only the ramps on the side the first highway direction comes from", 60, 120, new[] { s_Reach, s_Apart }, (s, k) => Diamond(s, k, i => 0, true)); half.missing = 4; yield return half;
            yield return New("Partial cloverleaf A", "loops onto the highway, before the bridge", 60, 120, Round(s_Reach, s_Loop, s_Out, s_Room), (s, k) => Leaf(s, k, "AA", true));
            yield return New("Partial cloverleaf B", "loops off the highway, after the bridge", 60, 120, Round(s_Reach, s_Loop, s_Out, s_Room), (s, k) => Leaf(s, k, "BB", true));
            yield return New("Partial cloverleaf A, two ramps a side", "as A, without the outer ramps onto the highway", 60, 120, Round(s_Reach, s_Loop, s_Out, s_Room), (s, k) => Leaf(s, k, "AA", false));
            yield return New("Folded diamond", "all ramps on one side of the road, for a river or a railway on the other", 60, 120, Round(s_Reach, s_Loop, s_Out, s_Room), (s, k) => Leaf(s, k, "BA", false));
            yield return New("Folded diamond, other side", "all ramps on the other side of the road", 60, 120, Round(s_Reach, s_Loop, s_Out, s_Room), (s, k) => Leaf(s, k, "AB", false));
            var full = New(kFull, "loops in all four corners, or in three: nobody turns left across the road, but traffic weaves between the loops", 60, 120, new[] { s_Reach, s_Loop, s_Out, s_Room, s_Open }, (s, k) => Mixes(s, k, kFull, Fours[(int)k(kOpen)])); full.weaves = true; yield return full;
            yield return New("Single point (SPUI)", "all left turns meet the road in one junction with traffic lights, right turns have ramps of their own; the most compact for a busy road", 70, 110, new[]
            {
                new Knob("reach", 160, 290, 420, "from the crossing to where the outer ramps leave and join the highway"),
                new Knob("turn_radius", 28, 36, 50, "bend of the left turns into and out of the middle") { street = true, least = 25 },
                new Knob("slip_radius", 25, 60, 70, "bend of the right turns") { street = true },
                new Knob("road_distance", 50, 64, 100, "from the crossing to where the right turns meet the road"),
                new Knob("road_over", 0, 1, 1, "1: the road passes over the highway, 0: under it, with the junction on the ground") { whole = true }
            }, Single);
            yield return Frontage.Make();
            yield return Split.Make();
            var swap = New("Diverging diamond", "the road swaps sides on the bridge, so left turns meet no traffic", 65, 115, new[] { s_Reach, new Knob("road_distance", 85, 105, 160, "from the crossing to where the road swaps sides"), new Knob("cross_angle", 40, 45, 55, "degrees between the two directions where they swap") { least = 30 } }, Diverging); yield return swap;
        }

        /// <summary>From two roundabouts, 0, to one one-way road with gentle bends, 100.</summary>
        internal const string kDogbone = "dogbone";
        /// <summary>The bend with which the round ends narrow, from the first dogbone after two roundabouts to the full one.</summary>
        private const double kNeckLeast = 30, kNeckMost = 80;
        /// <summary>The sizes of the double roundabout and the dogbone: the same ones, each beginning elsewhere.</summary>
        private static Knob[] Bones(double nearest, double distance, double furthest, double tightest, double ring, double widest, double shape) => new[]
        {
            s_Reach, new Knob("road_distance", nearest, distance, furthest, "from the crossing to the middle of each roundabout or round end") { least = 70 },
            new Knob("ring_radius", tightest, ring, widest, "bend of the roundabouts or round ends") { least = 24 },
            new Knob(kDogbone, 0, shape, 100, "percent: 0 is two roundabouts, above that they open into one one-way road around both, and at 100 its bends are gentlest") { hard = true, preset = true },
            new Knob("neck_width", 20, 24, 34, "between the middles of the two directions of a dogbone where they pass the highway") { least = 18 }
        };
        /// <summary>Built with its sizes as a plan tells them, see Plan.used: rounded only afterwards, one at the very least it can be would not fit when it is asked for again.</summary>
        private static Built Bone(Site site, Func<string, double> exact)
        {
            Func<string, double> k = name => Math.Round(exact(name), 1); return k(kDogbone) > 0 ? Dogbone(site, k) : Diamond(site, k, i => k("ring_radius"), type: "Double roundabout");
        }

        private static Recipe New(string name, string about, double least, double most, Knob[] knobs, Func<Site, Func<string, double>, Built> build) => new Recipe { name = name, about = about, joins = "road", least = least, most = most, knobs = knobs, build = build };

        /// <summary>One side of the highway: its carriageway there, and the road in the direction towards the highway.</summary>
        internal sealed class Half
        {
            public Plan plan; public Track host, road; public int k;
            /// <summary>From the carriageway's direction to the left, to the road's.</summary>
            public double angle;
            /// <summary>How wide the road is, in metres.</summary>
            public double wide;
            public double Heading { get { road.At(0, out double h); return h; } }
            public V Right => V.Right(Heading);
            /// <summary>Where the carriageway is beside a place on the road so far before the crossing.</summary>
            public double Beside(double before) => -before / Math.Tan(angle);
            public double Along(double station) { host.At(station, out double h); return h; }
            public string Name(string what) => what + " " + host.name;
        }

        internal static Plan Begin(Site site, string type, out Half[] halves)
        {
            var plan = site.Begin(type); var H = site.Carriageways(site.a, plan, 0); double t = 2 * kPi - site.Angle; var road = site.road;
            if (t > kPi) { road = Ends.Turned(road); t -= kPi; }
            halves = new[] { new Half { plan = plan, host = H[0], road = road, angle = t, wide = site.roadWidth, k = 0 }, new Half { plan = plan, host = H[1], road = Ends.Turned(road), angle = t, wide = site.roadWidth, k = 1 } };
            foreach (string w in new[] { H[0].name, H[1].name }) { plan.ways.Add(w + " to road"); plan.ways.Add("road to " + w); }
            plan.low = true;
            return plan;
        }

        internal static Track Lay(Plan plan, Site site, Track road, string name, double from, double to)
        {
            var t = road.Part(from, to); t.name = name; t.kind = Kind.Road; t.width = site.roadWidth; t.lanes = Math.Max(1, (int)((site.roadWidth - 4) / 3.5)); t.twoWay = true;
            return plan.Add(t, 2);
        }

        internal static Track Ring(Plan plan, string name, V middle, double radius, double rank)
        {
            int n = Math.Max(24, (int)(2 * kPi * radius / 5));
            var t = Track.Through(name, Kind.Road, Enumerable.Range(0, n + 1).Select(i => middle + V.Along(2 * kPi * i / n) * radius).ToList(), 2 * kPi * radius / n);
            t.heading[0] = kPi / 2; t.heading[n = t.Count - 1] = kPi / 2 + 2 * kPi; // its ends are no ends: a node there would dent the ring
            t.radius = radius; t.width = plan.limits.ringWidth; t.lanes = 2; t.level = true;
            return plan.Add(t, rank);
        }

        private static Line L(V at, double heading) => new Line(at, heading);

        private static Built Diamond(Site site, Func<string, double> k, Func<int, double> ring, bool half = false, string type = null)
        {
            var plan = Begin(site, type ?? (half ? "Half diamond" : "Diamond"), out var halves); double j = k("road_distance"); string why = Lay(plan, site, halves, i => j, ring); if (why != null) return why;
            foreach (var h in halves) { why = Plain(plan, h, k, j, ring(h.k), !half || h.k == 0, !half || h.k == 1); if (why != null) return why; }
            return plan;
        }

        /// <summary>
        /// Lays the road with a roundabout on the sides that have one, where the outer ramps meet it. distance: how far from the crossing that is on each side; ring: the bend of the
        /// roundabout there, or 0 for a plain junction. Gives why they do not fit, or null.
        /// </summary>
        private static string Lay(Plan plan, Site site, Half[] halves, Func<int, double> distance, Func<int, double> ring)
        {
            var road = halves[0].road; double from = road.first, to = road.Last;
            foreach (var h in halves)
            {
                double r = ring(h.k), j = distance(h.k); if (r <= 0) continue;
                // The nodes on the ring have posts, and those may not stand on the highway below.
                double clear = (site.a.gap + h.host.width) / 2 + plan.limits.pillar + 2 + 6 * Math.Abs(Math.Cos(h.angle)), least = r + clear / Math.Sin(h.angle);
                if (j < least) return FormattableString.Invariant($"road_distance has to be at least {least:0} m with ring_radius {r:0}, or the roundabouts reach over the highway");
                double most = (h.k == 0 ? -road.first : road.Last) - 40; if (j + r > most) return FormattableString.Invariant($"{plan.type}: the road is {j + r - most:0} m too short for its roundabouts");
                if (h.k == 0) { Lay(plan, site, road, "road in", road.first, -j - r); from = r - j; } else { Lay(plan, site, road, "road out", j + r, road.Last); to = j - r; }
                var at = h.road.At(-j, out _); Ring(plan, h.Name("ring"), at, r, 2); plan.Join(at, r + 25, h.Name("ring"), "road", h.k == 0 ? "road in" : "road out", h.Name("off"), h.Name("on")); plan.Join(h.road.At(-j - r, out _), 20, h.Name("ring"), h.k == 0 ? "road in" : "road out"); // from there on the road is built
            }
            Lay(plan, site, road, "road", from, to); return null;
        }

        /// <summary>The ramps of a diamond on one side of the highway, so far from the crossing. ring: the radius of a roundabout around their junction, or 0. Gives why they do not fit, or null.</summary>
        private static string Plain(Plan plan, Half h, Func<string, double> k, double j, double ring, bool off, bool on)
        {
            var c = h.road.At(-j, out _); double b = h.Beside(j), n = h.Along(b) + (h.angle - kPi / 2) * 0.3, l = plan.limits.ramp; string why;
            if (off && plan.Reach(h.Name("off"), h.host, b - k(Solver.One("reach", h.Name("off"))), true, new[] { L(c - V.Along(n) * ring, n) }, new[] { 220.0 }, l, 0.5, out why) == null) return why;
            if (on && plan.Reach(h.Name("on"), h.host, b + k(Solver.One("reach", h.Name("on"))), false, new[] { L(c + V.Along(n) * ring, n) }, new[] { 220.0 }, l, 0.5, out why) == null) return why;
            if (ring <= 0) plan.Join(c, 40, "road", h.Name("off"), h.Name("on")); return null;
        }

        /// <summary>How far around a round end, counted from its tip, the ramps meet it, and at which angle to its traffic.</summary>
        private const double kNearest = 60 * kPi / 180, kFurthest = 95 * kPi / 180, kLean = 60 * kPi / 180;
        /// <summary>How far the gentlest neck may already bend over the highway and the room beside it that pillars keep free.</summary>
        private const double kBeside = 12;

        /// <summary>
        /// A double roundabout whose two rings are one: traffic goes round one end, over the highway, round the other end and back beside itself. The ends open into the
        /// narrow part between them with a bend the other way.
        /// </summary>
        private static Built Dogbone(Site site, Func<string, double> k)
        {
            if (site.limits.layers == Layers.kSecondTunnel) return "a dogbone takes layers 1, 2, 3, and not 4: put it above the ground, or set dogbone to 0";
            var plan = Begin(site, "Dogbone", out var halves); double j = k("road_distance"), r = k("ring_radius"), l = plan.limits.ramp, neck = kNeckLeast + (kNeckMost - kNeckLeast) * k(kDogbone) / 100; string why; var road = halves[0].road;
            double most = Math.Min(-road.first, road.Last) - 40; if (j + r > most) return FormattableString.Invariant($"Dogbone: the road is {j + r - most:0} m too short for its ends");
            // One bridge piece may have to span a wide highway, and a single curve can't follow the neck where it bends one way and then the other. So it bends beside the highway.
            double straight = Math.Max(0, ((site.a.gap + halves[0].host.width) / 2 + plan.limits.pillar) / Math.Sin(halves[0].angle) - kBeside * Math.Sqrt(neck / kNeckMost)); // a tighter bend leaves the straight line sooner
            var bone = Outline(road, j, r, neck, k("neck_width"), plan.limits.ringWidth, straight, out why); if (bone == null) return why;
            // The search counts the bends of ramps; here the bends of the ends are what the type is for.
            plan.malus += site.flow * 60 * (1 / r - 1 / 45.0);
            bone.width = plan.limits.ringWidth; bone.lanes = 2; bone.level = true; plan.Add(bone, 2);
            Lay(plan, site, road, "road in", road.first, -j - r); Lay(plan, site, road, "road out", j + r, road.Last);
            foreach (var h in halves)
            {
                var c = h.road.At(-j, out double way); double b = h.Beside(j), n = h.Along(b); string off = h.Name("off"), on = h.Name("on"); V tip = h.road.At(-j - r, out _);
                plan.Join(tip, 25, bone.name, h.k == 0 ? "road in" : "road out");
                foreach (bool leaves in new[] { true, false })
                {
                    // Along the highway from the middle of the end, but not where the end already narrows. It comes in with the traffic and leaves with it.
                    double side = leaves ? 1 : -1, turn = Math.Max(kNearest, Math.Min(kFurthest, -side * Track.Wrap(n + (leaves ? kPi : 0) - way - kPi))); V to = V.Along(way + kPi - side * turn);
                    int at = 0; double best = -1; for (int i = 0; i < bone.Count; i++) { V d = bone.p[i] - c; if (d.Length > 2 * r) continue; double x = d.Dot(to) / d.Length; if (x > best) { best = x; at = i; } }
                    // Its node has a post, and that may not stand on the highway below.
                    V p = bone.p[at]; double clear = h.host.width / 2 + plan.limits.pillar + 2, room = (h.host.At(h.host.Nearest(p), out _) - p).Length; bool beyond = (p - h.host.At(h.host.Nearest(p), out double g)).Dot(V.Right(g)) < 0;
                    if (beyond || room < clear) return FormattableString.Invariant($"road_distance has to be at least {j + (clear + (beyond ? room : -room)) / Math.Sin(h.angle):0} m with ring_radius {r:0}, or the ramps meet the dogbone over the highway");
                    var line = new[] { L(p, bone.heading[at] + side * kLean) }; string name = leaves ? off : on;
                    if (plan.Reach(name, h.host, b - side * k(Solver.One("reach", name)), leaves, line, new[] { 220.0 }, l, 0.5, out why) == null) return why;
                    plan.Join(p, 45, bone.name, name);
                }
            }
            return plan;
        }

        /// <summary>The closed line of a dogbone along a road, driven to the left. It begins near the tip that lies before the crossing. least: its neck is straight for so long on each side of the crossing.</summary>
        private static Track Outline(Track road, double distance, double end, double neck, double apart, double width, double least, out string why)
        {
            why = null; if (apart < width + 1) { why = FormattableString.Invariant($"neck_width has to be at least {width + 1:0} m, or the two directions of the dogbone touch"); return null; }
            // The bend out of the neck decides how far the end closes again: so far that both directions are as far apart as asked.
            Func<double, Part[]> round = a => new[] { Part.Bend(-a, neck), Part.Bend(kPi + 2 * a, end), Part.Bend(-a, neck) }; double low = 0.02, high = 1.4;
            if (Path.Reach(round(low), kPi).z < apart || Path.Reach(round(high), kPi).z > apart) { why = FormattableString.Invariant($"neck_width {apart:0} does not go with ring_radius {end:0}: the ends of a dogbone are wider than its neck"); return null; }
            for (int pass = 0; pass < 30; pass++) { double a = (low + high) / 2; if (Path.Reach(round(a), kPi).z > apart) low = a; else high = a; }
            // Half of it: from the middle of the neck round one end and back.
            var parts = round(low); double tip = Path.Lay("", new V(), 0, parts, kPi, 1).p.Max(q => q.x), straight = distance + end - tip;
            if (straight < least) { why = FormattableString.Invariant($"road_distance has to be at least {distance + least - straight:0} m with ring_radius {end:0} and dogbone {(neck - kNeckLeast) / (kNeckMost - kNeckLeast) * 100:0}"); return null; }
            var half = Path.Lay("", new V(0, -apart / 2), 0, new[] { Part.Straight(straight) }.Concat(parts).Concat(new[] { Part.Straight(straight) }).ToArray(), kPi, 2).p;
            var line = half.Concat(half.Skip(1).Select(q => q * -1)).ToArray(); line[line.Length - 1] = line[0];
            var t = Track.Through("dogbone", Kind.Road, line.Select(q => road.Beside(q.x, -q.z, out _)).ToList()); t.p[t.Count - 1] = t.p[0];
            V first = road.At(-distance - end, out _); int near = 0; for (int i = 1; i < t.Count; i++) if ((t.p[i] - first).Length < (t.p[near] - first).Length) near = i;
            return t.Turned(near - 4);
        }

        /// <summary>sides: for each side of the highway A (a loop onto it) or B (a loop off it). all: with both outer ramps on each side.</summary>
        private static Built Leaf(Site site, Func<string, double> k, string sides, bool all) => Mixes(site, k, all ? "Partial cloverleaf " + sides[0] : sides == "AA" ? "Partial cloverleaf A, two ramps a side" : sides == "BA" ? "Folded diamond" : "Folded diamond, other side", all ? sides : sides.ToLowerInvariant());

        /// <summary>From the crossing to where the outer ramps meet the road beside loops.</summary>
        private static double Outside(Func<string, double> k, double ring) => 2 * k("loop_radius") + k("around") + ring;

        /// <summary>Ramps of their own kind on each side of the highway: a letter for each, see kPlain.</summary>
        private static Built Mixes(Site site, Func<string, double> k, string name, string sides)
        {
            var plan = Begin(site, name, out var halves); Func<int, double> ring = i => Ringed(k, i); if (sides.IndexOf(kLoops) >= 0) { ring = i => 0; plan.weaves = sides.Any(c => c == kLoops); }
            string why = Lay(plan, site, halves, i => sides[i] == kPlain ? k("road_distance") : Outside(k, ring(i)), ring); if (why != null) return why;
            foreach (var h in halves)
            {
                char c = sides[h.k]; double r = ring(h.k);
                why = c == kPlain ? Plain(plan, h, k, k("road_distance"), r, true, true) : Looped(plan, h, k, c == kLoopOn || c == kLoopOnAll || c == kLoops, c == kLoopOff || c == kLoopOffAll || c == kLoops, c != kLoopOn && c != kLoopOff, r); if (why != null) return why;
            }
            return plan;
        }

        /// <summary>
        /// The ramps with loops on one side of the highway. into: a loop leads onto the highway, outof: one leads off it. all: also the plain ramps that go the way of a loop. ring: the
        /// radius of a roundabout where the outer ramps meet the road, or 0. Gives why they do not fit, or null.
        /// </summary>
        private static string Looped(Plan plan, Half h, Func<string, double> k, bool into, bool outof, bool all, double ring)
        {
            double start = k("loop_start"), j = Outside(k, ring), l = plan.limits.ramp; string why; var c = h.road.At(-j, out _); double b = h.Beside(j), g = h.Along(b), n = g + (h.angle - kPi / 2) * 0.3, slant = 38 * kPi / 180;
            string off = h.Name("off"), on = h.Name("on"); double farOff = Math.Max(k(Solver.One("reach", off)), j * 1.2 + 190), farOn = Math.Max(k(Solver.One("reach", on)), j * 1.2 + 190); V before = c - V.Along(n) * ring, after = c + V.Along(n) * ring;
            plan.ramps[Solver.One("reach", off)] = farOff; plan.ramps[Solver.One("reach", on)] = farOn;
            // On a bent highway the slanted line starts further round, so that it does not run back over the highway.
            if (into || all) if (plan.Reach(off, h.host, b - farOff, true, new[] { L(before - V.Along(n) * 150, Math.Min(g - slant, h.Along(b - farOff) - 0.3)), L(before, n) }, new[] { 150.0, 110 }, l, 0.5, out why) == null) return why;
            if (outof || all) if (plan.Reach(on, h.host, b + farOn, false, new[] { L(after, n), L(after + V.Along(n) * 150, Math.Max(g + slant, h.Along(b + farOn) + 0.3)) }, new[] { 110.0, 150 }, l, 0.5, out why) == null) return why;
            if (ring <= 0) plan.Join(c, 40, "road", off, on);
            string one = h.Name(into && outof ? "loop on" : "loop"), two = h.Name(into && outof ? "loop off" : "loop");
            why = into ? Loop(plan, h, k, start, true, one) : null; if (why == null && outof) why = Loop(plan, h, k, start, false, two); if (why != null) return why;
            plan.Join(h.road.At(-start, out _), 38, new[] { "road", one, two }.Distinct().ToArray()); return null;
        }

        /// <summary>From this width on a road is too wide for a loop that meets it at 40 degrees. Six lanes have 32 m, eight have 40.</summary>
        private const double kWide = 36;
        /// <summary>By so many degrees a loop with one corner turns at least.</summary>
        private const double kMostlyRound = 198;

        /// <summary>One loop on a side of the highway, onto it or off it.</summary>
        private static string Loop(Plan plan, Half h, Func<string, double> k, double start, bool a, string loop)
        {
            double bend = k(Solver.One("loop_radius", loop)); string why;
            // The loop: with the road for a bit, then to the right all the way round.
            // It meets the road at an angle that a junction can have.
            // On a bent highway that can leave about half a turn, which only fits with a detour of kilometres: then another angle.
            var p = h.road.At(-start, out double along); double s = h.Beside(start) + (a ? -200 : 200); Track t = null; why = null; plan.later = true;
            // The game refuses an eight-lane road at 40 degrees (30 of 30 in the owner's recordings of 29 December 2026, all 30 at 90 were taken). A six-lane road was taken at 40, and at 70 the joint cuts less off the loop than there.
            // On a slant one of the two loops would turn by hardly more than half a turn for that, and a loop with one corner can't (5,000 tries, 30 December 2026): it takes the next angle that leaves enough, 48 degrees at 20 off square.
            double turn = 180 + (a ? h.angle * 180 / kPi : 180 - h.angle * 180 / kPi);
            foreach (double meet in h.wide > kWide ? new[] { 70.0, 62, 55, 48, 40, 25 } : new[] { 40.0, 55, 25, 70 })
            {
                if (h.wide > kWide && meet > 40 && turn - meet < kMostlyRound) continue;
                double way = along + (a ? -meet : meet) * kPi / 180; string no;
                if (a) t = plan.Reach(loop, h.host, s, false, new[] { L(p, way + kPi) }, new[] { bend }, plan.limits.loop, 0.5, out no, Side.Right, new[] { -1.0 }, 170, false, 1);
                else t = plan.Reach(loop, h.host, s, true, new[] { L(p, way) }, new[] { bend }, plan.limits.loop, 0.5, out no, Side.Right, new[] { -1.0 }, -170, false, 1);
                if (t != null && t.Length > 8 * bend + 500) { no = $"{loop}: a detour of {t.Length:0} m"; Crossings.Drop(plan, t); t = null; }
                if (t != null) break; why = why ?? no;
            }
            plan.later = false; if (t == null) return why; Pull.Apply(plan, t); return null;
        }

        /// <summary>What a diamond has on one side of the highway when each side is chosen for itself: plain ramps, a loop onto or off the highway in place of one, such a loop beside both, or both loops beside both.</summary>
        internal const char kPlain = 'D', kLoopOn = 'a', kLoopOff = 'b', kLoopOnAll = 'A', kLoopOffAll = 'B', kLoops = 'C';
        /// <summary>The two sides of a cloverleaf at a road: with all loops, and without the one in each corner.</summary>
        internal static readonly string[] Fours = { "CC", "BC", "AC", "CB", "CA" };
        /// <summary>The kinds on the two sides of each type that is made of them.</summary>
        internal static readonly Dictionary<string, string> Sides = new Dictionary<string, string>
        {
            { "Diamond", "DD" }, { "Partial cloverleaf A", "AA" }, { "Partial cloverleaf B", "BB" }, { "Partial cloverleaf A, two ramps a side", "aa" }, { "Folded diamond", "ba" }, { "Folded diamond, other side", "ab" }
        };
        /// <summary>A diamond with these kinds on its sides, see Mixed.</summary>
        internal static Recipe Mix(string name, string sides)
        {
            bool plain = sides.IndexOf(kPlain) >= 0, loops = sides.Any(c => c != kPlain); var knobs = new List<Knob> { s_Reach }; if (plain) knobs.Add(s_Apart); if (loops) knobs.AddRange(new[] { s_Loop, s_Out, s_Room });
            if (sides.IndexOf(kLoops) < 0) knobs.AddRange(new[] { s_Rings, s_Ring }); var r = New(name, "a diamond whose two sides have ramps of their own kind", 60, 120, knobs.ToArray(), (site, k) => Mixes(site, k, name, sides)); r.weaves = sides.IndexOf(kLoops) >= 0; return r;
        }

        /// <summary>How far beside the middle of the road the left turns end their bend, and the angle at which the right turns meet the road.</summary>
        private const double kAside = 10, kMeet = 40 * kPi / 180;

        /// <summary>
        /// Each exit ramp climbs beside the highway to a fork at its corner. The left turn ends alongside the road in the one node in the middle, the right
        /// turn goes on to the road further out. Ramps onto the highway are the same backwards.
        /// </summary>
        internal const string kPosts = "the pillars in the middle would stand on the highway";
        private static Built Single(Site site, Func<string, double> k)
        {
            var plan = Begin(site, "Single point (SPUI)", out var halves); double j = k("road_distance"); string why; bool over = k("road_over") > 0.5;
            var road = Lay(plan, site, halves[0].road, "road", halves[0].road.first, halves[0].road.Last); double rank = over ? 0.5 : -0.5; plan.low = over; if (!over) { plan.ranks["road"] = (t, i) => -1; plan.malus = 6; }
            var all = new List<string> { "road" }; var centre = halves[0].road.At(0, out double course);
            // The node in the middle can't move, so a wide road that crosses on a slant would put its posts there on the highway.
            double post = plan.limits.Post(road, road.lanes);
            if (over) foreach (var h in halves) foreach (double x in new[] { -post, post })
            {
                V q = centre + V.Right(course) * x; if ((h.host.At(h.host.Nearest(q), out _) - q).Length - h.host.width / 2 < 1.8) return kPosts + ", because the road is wide and crosses on a slant: widen the gap between the directions of the highway, or put the road below it";
            }
            foreach (var h in halves)
            {
                double way = h.Heading, g = h.Along(0), back = way + kPi, turn = Track.Wrap(way - g); V u = V.Along(way), right = h.Right, meet = h.road.At(-j, out double along);
                string off = h.Name("off"), on = h.Name("on"), offLeft = h.Name("off left"), onLeft = h.Name("on left"), offRight = h.Name("off right"), onRight = h.Name("on right");
                double farOff = k(Solver.One("reach", off)), farOn = k(Solver.One("reach", on)), slipOff = k(Solver.One("slip_radius", offRight)), slipOn = k(Solver.One("slip_radius", onRight));
                if (!Quarter(plan, h.host, centre - right * kAside, u, g, turn, k(Solver.One("turn_radius", offLeft)), false, out V fork, out double r0) || !Quarter(plan, h.host, centre + right * kAside, u, g, kPi - turn, k(Solver.One("turn_radius", onLeft)), true, out V join, out double r1)) return "the left turns find no room beside the highway";
                var a = plan.Reach(off, h.host, h.host.Nearest(fork) - (farOff - (fork - centre).Length), true, new[] { L(fork, g) }, new[] { 220.0 }, plan.limits.ramp, rank, out why, slide: 60); if (a == null) return why;
                var b = plan.Reach(on, h.host, h.host.Nearest(join) + (farOn - (join - centre).Length), false, new[] { L(join, g) }, new[] { 220.0 }, plan.limits.ramp, rank, out why, slide: 60); if (b == null) return why;
                int lanes = plan.limits.RampLanes; On(plan, a, plan.Add(plan.Wide(Path.Lay(offLeft, fork, g, new[] { Turn(turn, r0) }, turn), lanes), rank), true); On(plan, b, plan.Add(plan.Wide(Path.Lay(onLeft, centre + right * kAside, back, new[] { Turn(kPi - turn, r1) }, kPi - turn), lanes), rank), false);
                var c = Path.Corners(offRight, new[] { L(fork, g), L(meet, along + kPi + kMeet) }, new[] { slipOff }, Math.Min(slipOff, 25), out why, plain: true); if (c == null) return why;
                var d = Path.Corners(onRight, new[] { L(meet, along - kMeet), L(join, g) }, new[] { slipOn }, Math.Min(slipOn, 25), out why, plain: true); if (d == null) return why; c.loose = d.loose = 1.2;
                // Where there is less room than the bend wants it comes out tighter. Then the smaller size is the honest one, and moving its slider does something.
                plan.malus += 5 * (Math.Max(0, 1 - c.radius / slipOff) + Math.Max(0, 1 - d.radius / slipOn));
                On(plan, a, plan.Add(plan.Wide(c, lanes), rank), true); On(plan, b, plan.Add(plan.Wide(d, lanes), rank), false);
                plan.Join(fork, 30, off, offLeft, offRight); plan.Join(join, 30, on, onLeft, onRight); plan.Join(meet, 40, "road", offRight, onRight); all.Add(offLeft); all.Add(onLeft);
                // Where the right turns meet the road nobody turns left, and in the middle nobody turns right from the road: that would be against the traffic of a ramp.
                // The ramps in the middle keep their right turns: they end 10 m to the left of the lanes they lead to, which can be a right turn for the game.
                plan.bans.Add(new Ban { track = offRight, at = meet, turns = Turning.Left }); plan.bans.Add(new Ban { track = "road", at = meet, turns = Turning.Left, heading = back });
            }
            plan.bans.Add(new Ban { track = "road", at = centre, turns = Turning.Right }); plan.lights.Add(centre);
            plan.joints.Add(new Joint { at = centre, reach = 30, beside = true, names = all.ToArray() });
            return plan;
        }

        private static Part Turn(double turn, double radius) => new Part { turn = turn, radius = radius, plain = true };

        /// <summary>
        /// Between the middle of a single point interchange and a ramp beside the highway: one round bend, as tight as asked or wider where the ramp would
        /// come too close to the highway. end: where it meets the road, u: along the road towards the highway. corner: its end beside the highway.
        /// </summary>
        private static bool Quarter(Plan plan, Track host, V end, V u, double heading, double turn, double radius, bool on, out V corner, out double r)
        {
            // Clear of the highway with its pillars, and with room for the short straight with which a ramp leaves the highway and a bend after it.
            double need = Math.Max((host.width + 8) / 2 + plan.limits.pillar, plan.Aside(host) + (plan.limits.stub + 22) * Math.Sin(plan.limits.stubAngle)), t = radius * Math.Tan(turn / 2); corner = end; r = radius;
            for (double most = t + 80; t < most; t += 1)
            {
                V at = end - u * t; corner = at + V.Along(heading) * (on ? t : -t); r = t / Math.Tan(turn / 2); bool free = true;
                foreach (var q in new[] { at, corner }) if ((host.At(host.Nearest(q), out _) - q).Length < need) free = false;
                if (free) return true;
            }
            return false;
        }

        /// <summary>A ramp goes on as another one, or as two.</summary>
        private static void On(Plan plan, Track from, Track to, bool leaves) => plan.mouths.Add(new Mouth { ramp = to, host = from, station = leaves ? from.Last : from.first, leaves = leaves, side = Side.On });

        /// <summary>How far along a track it comes nearest to a place.</summary>
        private static double Near(Track t, V at) { int n = 0; for (int i = 1; i < t.Count; i++) if ((t.p[i] - at).Length < (t.p[n] - at).Length) n = i; return t.Station(n); }

        /// <summary>How far behind the junction where the streets cross they leave the two-way road, and the bend of the ramps that lead over the highway.</summary>
        private const double kPart = 150, kTurn = 66;
        /// <summary>The angle at which ramps meet the streets, at least about, and what bends add to the length that two junctions take from the piece between them. See Corners.</summary>
        private const double kMeets = 40 * kPi / 180, kSpared = 1.45;

        /// <summary>
        /// The road parts into two one-way streets that cross each other before the highway and again behind it, so that between the two crossings each runs on the left. Left turns
        /// then meet no traffic. Each street is three roads, which end where they cross: there all four ends are one junction with traffic lights.
        /// </summary>
        private static Built Diverging(Site site, Func<string, double> k)
        {
            var plan = Begin(site, "Diverging diamond", out var halves); var l = plan.limits; double j = k("road_distance"), q = k("cross_angle") * kPi / 360, apart = Math.Max(9, l.wayWidth / 2 + 1), far = j + kPart, room = (l.wayWidth / Math.Sin(2 * q) + (l.wayWidth + l.Width(l.RampLanes)) / 2 / Math.Sin(kMeets)) * kSpared; string why; var road = halves[0].road;
            double most = Math.Min(-road.first, road.Last) - 40; if (far > most) return FormattableString.Invariant($"Diverging diamond: the road is {far - most:0} m too short for its two crossings");
            double clear = ((site.a.gap + halves[0].host.width) / 2 + l.pillar + 6) / Math.Sin(halves[0].angle); if (j - room < clear) return FormattableString.Invariant($"road_distance has to be at least {clear + room:0} m, or the ramps meet the road over the highway");
            Lay(plan, site, road, "road in", road.first, -far); Lay(plan, site, road, "road out", far, road.Last);
            var streets = new Dictionary<int, Track[]>(); var names = new List<string>();
            foreach (var h in halves)
            {
                // From beside the middle of the two-way road, where its lanes are, a little outwards, and then across. Behind the highway the same backwards.
                Func<double, double, double, Line> at = (s, right, turn) => { var p = h.road.Beside(s, right, out double g); return L(p, g + turn); }; double lean = l.stubAngle / 2;
                var t = Path.Corners("road " + (h.k + 1), new[] { at(-far, l.wayAside, -lean), at(-j, 0, q), at(0, -apart, 0), at(j, 0, -q), at(far, l.wayAside, lean) }, new[] { 90.0, 70, 70, 90 }, 30, out why); if (t == null) return why;
                double one = Near(t, h.road.At(-j, out _)), two = Near(t, h.road.At(j, out _)); var parts = new[] { t.Part(t.first, one), t.Part(one, two), t.Part(two, t.Last) };
                for (int i = 0; i < 3; i++) { var x = parts[i]; x.name = t.name + new[] { " in", "", " out" }[i]; x.kind = Kind.Road; x.width = l.wayWidth; x.lanes = (int)l.wayLanes; x.loose = 2; names.Add(x.name); plan.Add(x, 2); }
                streets[h.k] = parts;
            }
            foreach (var h in halves)
            {
                int o = 1 - h.k; double bend = site.tighter ? Math.Max(l.ramp, 35) : kTurn; V cross = h.road.At(-j, out _); plan.Join(cross, 45, streets[h.k][0].name, streets[h.k][1].name, streets[o][1].name, streets[o][2].name); plan.lights.Add(cross);
                plan.Join(h.road.At(-far, out _), 60, h.k == 0 ? "road in" : "road out", streets[h.k][0].name, streets[o][2].name);
                foreach (var t in new[] { streets[h.k][0], streets[o][1] }) plan.bans.Add(new Ban { track = t.name, at = cross, turns = Turning.Left | Turning.Right });
                foreach (bool leaves in new[] { true, false })
                {
                    // Off the highway: to the left onto the street that leads over it, to the right onto the one that leads away. Onto it the same backwards.
                    double side = leaves ? 1 : -1; string name = h.Name(leaves ? "off" : "on"), turn = h.Name(leaves ? "off right" : "on right");
                    Track inner = leaves ? streets[h.k][1] : streets[o][1], outer = leaves ? streets[o][2] : streets[h.k][0]; double b = h.Beside(j), g = h.Along(b);
                    V c = Out(inner, leaves, room, out double hi), d = Out(outer, !leaves, room, out double ho);
                    // The angle at the highway's side decides how the ramp comes in, as steeply as a junction can have it and as gently as there is room for.
                    double left = Meets(hi, g, side, 1), right = Meets(ho, g, side, -1);
                    // It runs beside the highway, further out than its end, and bends back towards the street that leads over it.
                    double lean = Math.Abs(Track.Wrap(left - g)); V beside = c + V.Right(g) * (Math.Sin(lean) * (bend * Path.Tangent(lean) + 6)); double reach = k(Solver.One("reach", name));
                    var lines = leaves ? new[] { L(beside, g), L(c, left) } : new[] { L(c, left), L(beside, g) }; var ramp = plan.Reach(name, h.host, b - side * reach, leaves, lines, leaves ? new[] { 220.0, bend } : new[] { bend, 220.0 }, site.tighter ? l.ramp : 45, 0.5, out why); if (ramp == null) return why;
                    double fork = leaves ? 60 : ramp.Last - 60; var slip = plan.Reach(turn, ramp, fork, leaves, new[] { L(d, right) }, new[] { 180.0 }, 40, 0.5, out why, slide: leaves ? 140 : -140, both: false); if (slip == null) return why;
                    plan.Join(c, 45, inner.name, name); plan.Join(d, 45, outer.name, turn);
                }
            }
            return plan;
        }

        /// <summary>The place on a street so many metres from its beginning or its end.</summary>
        private static V Out(Track t, bool begin, double metres, out double heading) => t.At(begin ? t.first + metres : t.Last - metres, out heading);
        /// <summary>The heading of a ramp where it meets a street. turn: 1 when it lies to the left of the highway's heading for an exit, -1 to the right.</summary>
        private static double Meets(double street, double highway, double side, int turn)
        {
            // The street's own direction, seen from the highway's, is about a right angle away; the ramp is nearer to the highway's by the angle of the junction.
            double off = Track.Wrap(street - highway), way = Math.Sign(off), lean = Math.Abs(off) - 55 * kPi / 180; lean = Math.Max(lean, 22 * kPi / 180); lean = Math.Min(lean, Math.Abs(off) - 38 * kPi / 180); return highway + way * lean;
        }
    }
}
