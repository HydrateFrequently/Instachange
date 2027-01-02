using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// Which stretches of a plan a setting changes: found by comparing it with the same plan where only that setting is a little different. So a new type or
    /// setting needs nothing here. Knows nothing of the game.
    /// </summary>
    internal static class Touched
    {
        /// <summary>
        /// Between two looks along a road, metres. How far a road has to move, and which part of the largest move: what only makes way a little is left out.
        /// When more than this part of all roads moves, a line would say nothing. And how far a highway goes aside at most for a lane more.
        /// </summary>
        private const double kStep = 6, kLeast = 0.5, kPart = 0.1, kAll = 0.9, kLane = 5;

        /// <summary>From this height above the ground on a road is taken for a bridge.</summary>
        private const double kBridge = 5;

        /// <summary>A piece of a road and what the setting does to it: how far it moves over the ground, up or down, and by how much the road ends before it.</summary>
        private struct Look { public int road; public double from, to, aside, up, cut; public P at; }

        /// <summary>
        /// The curves to draw, none when the setting changes nothing here or nearly everything. shown: the plan on the map. now: the same one as it is worked out
        /// with all its sizes given, where some roads may pass over each other the other way. changed: with the setting a little different.
        /// </summary>
        public static List<P[]> By(IReadOnlyList<Drawn.Road> shown, IReadOnlyList<Drawn.Road> now, IReadOnlyList<IReadOnlyList<Drawn.Road>> changed)
        {
            var r = new List<P[]>(); if (now.Count == 0 || changed.Count == 0) return r; var looks = Looks(now);
            foreach (var other in changed.Select(c => c.GroupBy(x => x.track).ToDictionary(g => g.Key, g => g.Select(Line).ToList())))
                for (int i = 0; i < looks.Count; i++)
                {
                    var l = looks[i]; if (!other.TryGetValue(now[l.road].track, out var line)) { l.aside = 1e3; looks[i] = l; continue; }
                    double far = Off(l.at, line, out double up, out bool past); if (past) l.cut = Math.Max(l.cut, far); else { l.aside = Math.Max(l.aside, far); l.up = Math.Max(l.up, up); } looks[i] = l;
                }
            // What moves over the ground counts most. Heights show only when nothing does, and then the ends, for what makes roads longer or shorter.
            Func<Look, double> by = l => l.aside; if (looks.Max(by) < kLeast) by = l => l.up; if (looks.Max(by) < kLeast) { Ends(now, looks, changed); by = l => l.cut; }
            // Where ramps move, the extra lanes of the highway go along with them. That is no change of the highway.
            Func<Look, bool> main = l => Pointed.Highway(now[l.road].track); if (looks.Any(l => !main(l) && l.aside >= kLeast)) for (int i = 0; i < looks.Count; i++) if (main(looks[i]) && looks[i].aside < kLane) { var l = looks[i]; l.aside = 0; looks[i] = l; }
            double least = Math.Max(kLeast, kPart * looks.Max(by)), all = 0, on = 0; var known = looks.GroupBy(l => now[l.road].track).ToDictionary(g => g.Key, g => g.ToList()); var lit = new List<KeyValuePair<Look, bool>>();
            foreach (var l in Looks(shown))
            {
                bool moves = known.TryGetValue(shown[l.road].track, out var same) && by(same.OrderBy(x => (x.at.Flat - l.at.Flat).Length).First()) >= least; double length = Curve(shown[l.road].curve).Length * (l.to - l.from);
                all += length; if (moves) on += length; lit.Add(new KeyValuePair<Look, bool>(l, moves));
            }
            if (on > kAll * all) return r;
            for (int i = 0; i < lit.Count; i++)
            {
                if (!lit[i].Value) continue; int j = i; while (j + 1 < lit.Count && lit[j + 1].Key.road == lit[i].Key.road && lit[j + 1].Value) j++;
                r.Add(Cut(shown[lit[i].Key.road].curve, lit[i].Key.from, lit[j].Key.to)); i = j;
            }
            return r;
        }

        private static List<Look> Looks(IReadOnlyList<Drawn.Road> roads)
        {
            var r = new List<Look>();
            for (int i = 0; i < roads.Count; i++) { var c = Curve(roads[i].curve); int n = Math.Max(1, (int)Math.Round(c.Length / kStep)); for (int k = 0; k < n; k++) r.Add(new Look { road = i, from = k / (double)n, to = (k + 1) / (double)n, at = c.At((k + 0.5) / n) }); }
            return r;
        }

        /// <summary>For what sets a road itself: all of it. which: whether a road, by the name of its track, belongs to it.</summary>
        public static List<P[]> Whole(IEnumerable<Drawn.Road> roads, Func<string, bool> which) => roads.Where(r => which(r.track)).Select(r => r.curve).ToList();

        /// <summary>The roads that the settings of the place are about, or null for a setting of the solver.</summary>
        public static Func<string, bool> Place(string name)
        {
            Func<string, bool> first = t => Pointed.Highway(t) && t[0] == 'A', second = t => Pointed.Highway(t) && t[0] == 'B', road = t => t.StartsWith("road", StringComparison.Ordinal);
            switch (name)
            {
                case "highway": case "lanes": case "gap": return t => first(t) || second(t);
                case "roadLanes": return road;
                case "bend": return first;
                case "secondBend": case "angle": return t => second(t) || road(t);
                case "spokes": return t => Pointed.Highway(t) || road(t) || t.StartsWith("in ", StringComparison.Ordinal) || t.StartsWith("out ", StringComparison.Ordinal); // its legs
                default: return null;
            }
        }

        /// <summary>Limits that only choose where pillars stand: what they are about says more than the few pieces that move.</summary>
        public static bool Only(string name) => name == "longest_span" || name == "pillar_gap";

        /// <summary>
        /// Some settings change nothing here, most often limits that the plan is within. Then this is what they are about: the highest stretch, all loops, the bridges. None for the
        /// few that are about nothing one can point at. ground: the height of the land at the middle.
        /// </summary>
        public static List<P[]> About(string name, IReadOnlyList<Drawn.Road> roads, double ground)
        {
            Func<string, bool> main = Place("gap"), road = Place("roadLanes"), ramp = t => !main(t) && !road(t) && !t.StartsWith("stub", StringComparison.Ordinal); var turned = roads.GroupBy(r => r.track).ToDictionary(g => g.Key, g => Math.Abs(Drawn.Turned(g.ToList())));
            Func<double, List<P[]>> at = y => roads.Where(r => r.curve.Any(p => Math.Abs(p.y - y) < 1)).Select(r => r.curve).ToList();
            switch (name)
            {
                case "max_height": return at(roads.Max(r => r.curve.Max(p => p.y)));
                case "max_cutting": { double low = roads.Min(r => r.curve.Min(p => p.y)); return low < ground - 1 ? at(low) : new List<P[]>(); }
                case "least_loop_radius": case "loop_stretch": return Whole(roads, t => ramp(t) && turned[t] > Drawn.kLoop);
                case "least_ramp_radius": return Whole(roads, t => ramp(t) && turned[t] <= Drawn.kLoop);
                case "ramp_slope": return Whole(roads, ramp);
                case "highway_slope": case "weave_distance": return Whole(roads, main);
                case "road_slope": case "neck_width": return Whole(roads, road);
                case "longest_span": case "pillar_gap": return roads.Where(r => r.curve.Average(p => p.y) > ground + kBridge).Select(r => r.curve).ToList();
                default: return Whole(roads, t => Drawn.Shows(name, t, turned[t]));
            }
        }

        /// <summary>How near two roads are where they cross, metres, how far a crossing is marked each way, and how much more than the clearance still counts as no more than it.</summary>
        private const double kCross = 8, kBeside = 24, kSpare = 1.5;

        /// <summary>The crossings where one road is no higher above the other than it has to be: there the clearance is what is in the way. Both roads, some metres each way.</summary>
        public static List<P[]> Crossings(IReadOnlyList<Drawn.Road> roads, double clearance)
        {
            var r = new List<P[]>(); var looks = Looks(roads); var by = looks.GroupBy(l => l.road).ToDictionary(g => g.Key, g => g.ToList());
            foreach (var pair in by)
            {
                var spots = pair.Value.Where(l => looks.Any(o => { double up = Math.Abs(o.at.y - l.at.y); return roads[o.road].track != roads[l.road].track && up > clearance / 2 && up < clearance + kSpare && (o.at.Flat - l.at.Flat).Length < kCross; })).ToList();
                if (spots.Count == 0) continue; double length = Curve(roads[pair.Key].curve).Length, from = Math.Max(0, spots[0].from - kBeside / length), to = Math.Min(1, spots[0].to + kBeside / length);
                foreach (var s in spots.Skip(1)) { double a = Math.Max(0, s.from - kBeside / length), b = Math.Min(1, s.to + kBeside / length); if (a > to) { r.Add(Cut(roads[pair.Key].curve, from, to)); from = a; } to = b; }
                r.Add(Cut(roads[pair.Key].curve, from, to));
            }
            return r;
        }

        /// <summary>Where the other plan's road goes on beyond the end of this one, the last piece here counts as changed.</summary>
        private static void Ends(IReadOnlyList<Drawn.Road> now, List<Look> looks, IEnumerable<IReadOnlyList<Drawn.Road>> changed)
        {
            var by = now.GroupBy(r => r.track).ToDictionary(g => g.Key, g => g.Select(Line).ToList());
            foreach (var roads in changed) foreach (var r in roads)
            {
                if (!by.TryGetValue(r.track, out var line)) continue;
                foreach (var p in Line(r))
                {
                    double far = Off(p, line, out _, out bool past); if (!past || far < kLeast) continue; int near = -1; double best = 1e9;
                    for (int i = 0; i < looks.Count; i++) { var o = now[looks[i].road]; if (o.track != r.track) continue; double d = (looks[i].at.Flat - p.Flat).Length; if (d < best) { best = d; near = i; } }
                    // Some metres of the end, so that it can be seen.
                    for (int i = Math.Max(0, near - 3); near >= 0 && i <= Math.Min(looks.Count - 1, near + 3); i++) if (looks[i].road == looks[near].road) { var l = looks[i]; l.cut = Math.Max(l.cut, far); looks[i] = l; }
                }
            }
        }

        private static Curved Curve(P[] c) => new Curved(c[0], c[1], c[2], c[3]);
        private static P[] Line(Drawn.Road r) { var c = Curve(r.curve); int n = Math.Max(2, (int)(c.Length / kStep) + 1); return Enumerable.Range(0, n + 1).Select(i => c.At(i / (double)n)).ToArray(); }

        /// <summary>How far a point is from a road, over the ground. up: in height. past: beside no part of it, only beyond an end.</summary>
        private static double Off(P p, List<P[]> road, out double up, out bool past)
        {
            double best = 1e9; up = 0; past = false; V firstEnd = default, lastEnd = default;
            if (road.Count > 0) { firstEnd = road[0][0].Flat; lastEnd = road[road.Count - 1][road[road.Count - 1].Length - 1].Flat; }
            foreach (var line in road) for (int i = 1; i < line.Length; i++)
            {
                V a = line[i - 1].Flat, u = line[i].Flat - a; double l = u.Dot(u), t = l > 0 ? Math.Max(0, Math.Min(1, (p.Flat - a).Dot(u) / l)) : 0; var at = a + u * t; double d = (p.Flat - at).Length; if (d >= best) continue;
                best = d; up = Math.Abs(line[i - 1].y + (line[i].y - line[i - 1].y) * t - p.y); past = d > 0.01 && ((at - firstEnd).Length < 0.01 || (at - lastEnd).Length < 0.01);
            }
            return best;
        }

        /// <summary>The piece of a curve between two of its places, by halving it as de Casteljau does.</summary>
        internal static P[] Cut(P[] c, double from, double to)
        {
            if (from <= 0 && to >= 1) return c; Func<double, double, double, P> at = (x, y, z) =>
            {
                P a = Mix(c[0], c[1], x), b = Mix(c[1], c[2], x), d = Mix(c[2], c[3], x); return Mix(Mix(a, b, y), Mix(b, d, y), z);
            };
            return new[] { at(from, from, from), at(from, from, to), at(from, to, to), at(to, to, to) };
        }
        private static P Mix(P a, P b, double t) => new P(a.Flat + (b.Flat - a.Flat) * t, a.y + (b.y - a.y) * t);
    }
}
