using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>
    /// A highway with both directions on one two-way road that stays that road: ramps leave and join its outer lanes as they are. The recipes know highways as
    /// two one-way roads only, so while a plan is worked out each direction is a track of its own, half of the road wide, and Fold makes one road of the two at the end.
    /// </summary>
    public sealed class Whole
    {
        public double width;
        /// <summary>The lanes along its line and against it, how far from the middle of the road the middle of each group lies, and from one lane to the next.</summary>
        public int ahead = 1, back = 1;
        public double aheadAt = 2, backAt = 2, lane = 4;
        /// <summary>It is an avenue, with sidewalks.</summary>
        public bool street;
        /// <summary>For a type that can't be built on it: the lanes of each of the two one-way roads that take its place around the interchange, and from the middle of one to that of the other.</summary>
        public int lanes = 1;
        public double gap = 24;

        internal Whole Turned() { var r = (Whole)MemberwiseClone(); r.ahead = back; r.back = ahead; r.aheadAt = backAt; r.backAt = aheadAt; return r; }

        /// <summary>Lets a highway of two one-way roads end as this one road.</summary>
        internal void Close(Highway h) { h.one = ahead; h.oneAt = aheadAt; h.oneBack = back; h.oneBackAt = backAt; }

        internal Highway Parted(Highway h)
        {
            var r = new Highway { middle = h.middle, lanes = lanes, gap = gap, ahead = h.ahead, behind = h.behind, stays = h.stays, loose = h.loose, there = h.there }; if (!h.stays || h.loose) Close(r); r.stumps.AddRange(h.stumps); return r;
        }

        /// <summary>
        /// From the middle of a direction to where a ramp of one lane goes on. On a highway that is its outer lane, and the two have the same outer edge there. On a street it lies
        /// further out, by the sidewalk, so that their edges are the same too. From the outer lane the ramp's edge came out from under the sidewalk about 10 m on, and there the
        /// game refused all such joints on the ground as InvalidShape (2026-12-26).
        /// </summary>
        internal double Rim(Plan plan, double beside, int n) => street ? Math.Max((n - 1) * lane / 2, width / 2 - beside - plan.limits.Width(1) / 2) : (n - 1) * lane / 2;

        /// <summary>The two directions as tracks of a plan.</summary>
        internal Track[] Lay(Highway h, Plan plan, double rank)
        {
            var r = new[] { h.middle.Beside(h.middle.name + "+", aheadAt, false), h.middle.Beside(h.middle.name + "-", -backAt, true) };
            for (int k = 0; k < 2; k++)
            {
                var t = r[k]; int n = k == 0 ? ahead : back; t.kind = Kind.Main; t.both = true; t.lanes = n; t.beside = k == 0 ? aheadAt : backAt; t.rim = Rim(plan, t.beside, n); t.width = width - 2 * t.beside; t.all = width; t.allLanes = ahead + back; t.street = street;
                if (h.stays && t.y != null) t.floor = t.y.ToArray(); else t.y = null; plan.Add(t, rank);
            }
            plan.Join(h.middle.At(0, out _), 1e9, r[0].name, r[1].name); return r;
        }

        /// <summary>Ramps of the two directions either share a node, or lie so far apart that the game can cut the road between them.</summary>
        internal const double kApart = 48;
        private const double kSame = 1;

        private static Track Other(Plan plan, Track t) => t.beside > 0 ? plan.tracks.FirstOrDefault(o => o != t && o.beside > 0 && o.name.Substring(0, o.name.Length - 1) == t.name.Substring(0, t.name.Length - 1)) : null;

        /// <summary>Whether two roads are at one joint of such a highway, whichever of its directions each of them belongs to. There all of them are as high as the highway.</summary>
        internal static bool Level(Plan plan, Track a, Track b, IEnumerable<V> places)
        {
            var halves = plan.tracks.Where(t => t.beside > 0).ToList(); if (halves.Count == 0) return false; var at = places.ToList();
            Func<Track, V, IEnumerable<string>> on = (t, v) => (t.beside > 0 ? new[] { t } : halves.Where(h => plan.joints.Any(j => j.Has(t, h) && (j.at - v).Length < j.reach))).Select(h => h.name.Substring(0, h.name.Length - 1));
            return at.Any(v => on(a, v).Intersect(on(b, v)).Any());
        }

        /// <summary>A place for a ramp on one direction: the one asked for, or straight across from a ramp of the other direction that is near.</summary>
        internal static double Across(Plan plan, Track host, double s)
        {
            var o = Other(plan, host); if (o == null) return s; double best = s, near = kApart;
            foreach (var m in plan.mouths) if (m.host == o) { double x = host.Nearest(o.At(m.station, out _)); if (Math.Abs(x - s) < near) { near = Math.Abs(x - s); best = x; } }
            return best;
        }

        /// <summary>Why a plan can't have both directions on one road, or null.</summary>
        internal static string Wrong(Plan p)
        {
            foreach (var m in p.mouths) if (m.host.beside > 0 && m.side != Side.Right) return $"{m.ramp.name} needs the two directions of the highway apart, and here they are one road";
            foreach (var t in p.tracks) if (t.beside > 0 && (p.bent.ContainsKey(t.name) || Other(p, t) == null)) return $"{p.type} needs the two directions of the highway apart, and here they are one road";
            return null;
        }

        /// <summary>Ramps on its two sides that lie almost across from each other move along the road, each half the way, until they do.</summary>
        internal static void Meet(Plan p)
        {
            foreach (var m in p.mouths) if (m.host.beside > 0 && m.host.name.EndsWith("+", StringComparison.Ordinal))
            {
                var o = Other(p, m.host); if (o == null) continue;
                foreach (var x in p.mouths) if (x.host == o)
                {
                    double d = m.host.Nearest(o.At(x.station, out _)) - m.station; if (Math.Abs(d) <= kSame / 4 || Math.Abs(d) > kNudge) continue;
                    Move(p, m, m.station + d / 2); Move(p, x, o.Nearest(m.host.At(m.station, out _)));
                }
            }
        }
        private const double kNudge = 10, kBlend = 90;

        /// <summary>Moves the end of a ramp along its highway. The rest follows more and more towards that end, so that it keeps its angle there.</summary>
        private static void Move(Plan p, Mouth m, double to)
        {
            V from = m.host.At(m.station, out _), by = m.host.At(to, out _) - from; var t = m.ramp; int n = t.Count; double over = Math.Min(kBlend, t.Length);
            for (int i = 0; i < n; i++) { double x = 1 - (m.leaves ? i : n - 1 - i) * t.step / over; if (x > 0) t.p[i] += by * (x * x * (3 - 2 * x)); }
            foreach (var j in p.joints) if (j.Has(t, m.host) && (j.at - from).Length < 20) j.at += by; m.station = to;
        }

        /// <summary>Why two ramps on its two sides would be in each other's way, or null.</summary>
        internal static string Near(Plan p)
        {
            foreach (var m in p.mouths) if (m.host.beside > 0 && m.host.name.EndsWith("+", StringComparison.Ordinal))
            {
                var o = Other(p, m.host); if (o == null) continue;
                foreach (var x in p.mouths) if (x.host == o) { double d = Math.Abs(m.host.Nearest(o.At(x.station, out _)) - m.station); if (d > kSame && d < kApart) return FormattableString.Invariant($"{m.ramp.name} and {x.ramp.name} join the highway {d:0} m from each other, on its two sides: that is too close and not the same place"); }
            }
            return null;
        }

        /// <summary>Makes one two-way road of the two directions, with the joints of both.</summary>
        internal static void Fold(Plan plan)
        {
            // A highway that winds passes over itself. What lies nearest on the map can be another turn, 7 m higher or lower.
            Func<Track, V, double, double> on = (road, at, y) => plan.winds ? road.Nearest(at, y) : road.Nearest(at);
            bool any = false;
            foreach (var t in plan.tracks.Where(t => t.beside > 0 && t.name.EndsWith("+", StringComparison.Ordinal)).ToList())
            {
                var o = Other(plan, t); if (o == null) continue; any = true;
                var r = t.Beside(t.name + "-", -t.beside, false); r.kind = Kind.Main; r.both = r.twoWay = true; r.lanes = t.lanes + o.lanes; r.forward = t.lanes; r.width = t.all; r.street = t.street;
                for (int i = 0; i < r.Count; i++) r.y[i] = (r.y[i] + o.Height(on(o, r.p[i], r.y[i]))) / 2; // on a bend the line between the two can have one place more or less than either
                if (t.floor != null) r.floor = r.y.ToArray();
                foreach (var m in plan.mouths) if (m.host == t || m.host == o) { m.station = on(r, m.host.At(m.station, out _), m.host.Height(m.station)); m.against = m.host == o; m.host = r; }
                foreach (var j in plan.joints) if (Array.IndexOf(j.names, t.name) >= 0 || Array.IndexOf(j.names, o.name) >= 0) j.names = j.names.Where(n => n != t.name && n != o.name).Concat(new[] { r.name }).ToArray();
                Func<Tuple<string, string, int>, Tuple<string, string, int>> tip = x => x.Item2 == t.name ? Tuple.Create(x.Item1, r.name, x.Item3) : x.Item2 == o.name ? Tuple.Create(x.Item1, r.name, -x.Item3) : x;
                for (int i = 0; i < plan.tips.Count; i++) plan.tips[i] = tip(plan.tips[i]);
                for (int i = 0; i < plan.spare.Count; i++) plan.spare[i] = tip(plan.spare[i]);
                for (int i = 0; i < plan.snapped.Count; i++) plan.snapped[i] = new KeyValuePair<Tuple<string, string, int>, string>(tip(plan.snapped[i].Key), plan.snapped[i].Value);
                plan.ranks[r.name] = plan.ranks[t.name]; plan.tracks[plan.tracks.IndexOf(t)] = r; plan.tracks.Remove(o);
            }
            if (any) Levels.Again(plan);
        }
    }
}
