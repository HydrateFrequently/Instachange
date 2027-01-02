using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>What was asked for one end of a road that bends by itself. end: its name, see Plan.Stub.</summary>
    public sealed class SideEnd
    {
        public string end;
        /// <summary>Where it goes, as seen from the place where it may begin to bend (Plan.bases): ahead along the road there, and aside to its right. Or that place itself in to.</summary>
        public double ahead, aside; internal V? to;
        /// <summary>The leg_length that all ends had then, and see Settings.kBentShape.</summary>
        public double was, shape;
        /// <summary>The open end of a road that is there, which it runs into, or null.</summary>
        public Stump into;
        internal SideEnd Mirrored() => new SideEnd { end = end, ahead = ahead, aside = -aside, to = to == null ? (V?)null : new V(-to.Value.x, to.Value.z), was = was, shape = shape, into = into?.Mirrored() };
    }

    /// <summary>
    /// The ends of the streets that a type adds by itself: the second one of a Split diamond, and those beside the highway of a Diamond with frontage roads. Until 31 December 2026 nobody could pull them (R: "lacks nodes to drag out all
    /// legs"). Nothing lies beside them out there, so such an end bends from behind its last junction or ramp on, and nothing else goes along. Where two streets run side by side the first one bends the same way, or the other would go along with it.
    /// </summary>
    public static class Sides
    {
        /// <summary>So far behind the last junction such an end begins to bend, and behind the last ramp, which has a lane there.</summary>
        internal const double kJunction = 40, kRamp = 60;
        private const double kOn = 700, kPast = 20;
        private static readonly string s_Second = Split.kSecond.Replace(' ', '_') + "_", s_Frontage = Frontage.kRoad.Replace(' ', '_');

        /// <summary>Whether it is the name of such an end, as "second_street_ahead".</summary>
        public static bool Is(string end) => end != null && (end.StartsWith(s_Second, StringComparison.Ordinal) || end.StartsWith(s_Frontage, StringComparison.Ordinal));
        /// <summary>Whether it is the end of a street that is like the one that crosses, and not beside the highway.</summary>
        public static bool Whole(string end) => end.StartsWith(s_Second, StringComparison.Ordinal);
        /// <summary>Whether a type has it.</summary>
        public static bool Has(string type, string end) => end != null && (type == Split.kName && end.StartsWith(s_Second, StringComparison.Ordinal) || type == Frontage.kName && end.StartsWith(s_Frontage, StringComparison.Ordinal));

        /// <summary>Whether a street of a type goes on at this end. Those beside the highway have two halves that meet at the crossing.</summary>
        internal static bool Open(Track t, int end) => t.Extra && (t.name == Split.kSecond || (end > 0) == (t.p[t.Count - 1].Length > t.p[0].Length));

        /// <summary>The place as a type with two streets side by side sees it: the first one bends alone too. Not where its middle was bent: that is for both.</summary>
        internal static Site For(Site site, Recipe recipe)
        {
            if (recipe.name != Split.kName || site.road == null || !site.bends.Any(b => b.road == "road") || site.bends.Any(b => b.road == "road" && (b.whole || b.to == null && site.roadEnds.Count == 0))) return site;
            var r = site.Copy(); r.bends = site.bends.Where(b => b.road != "road").ToList(); r.sides = site.sides.ToList(); r.goals = site.goals.ToList(); V at = site.road.At(0, out _);
            foreach (var b in site.bends.Where(b => b.road == "road"))
            {
                V way = site.road.At(b.way * 400, out _) - at; r.goals.RemoveAll(g => g.road == "road" && (g.at - at).Dot(way) > 0);
                r.sides.Add(new SideEnd { end = b.way > 0 ? "road_ahead" : "road_behind", to = b.to, was = b.was, shape = b.shape, into = site.roadEnds.FirstOrDefault(s => (s.at - at).Dot(way) > 0) });
            }
            return r;
        }

        /// <summary>Finds from where on each such end may bend, and bends those that were asked for. After all else lies where it will be, and before anything has a height. Null, or which one can't.</summary>
        internal static string Lay(Site site, Plan p)
        {
            if (p.bases.Count > 0) return null;
            foreach (var t in p.tracks.Where(t => t.kind == Kind.Road && !t.level).ToList()) foreach (int end in new[] { -1, 1 })
            {
                string name = p.Stub(t, end), asked = name; if (t.name == "road" && !t.Extra) { V zero = site.road.At(0, out _), at0 = t.At(0, out _); asked = (site.road.At(400, out _) - zero).Dot(t.At(end * 400, out _) - at0) > 0 ? "road_ahead" : "road_behind"; } // a type can lay the street that is there the other way round, see Roads.Begin
                var side = site.sides.FirstOrDefault(s => s.end == asked); if (!Open(t, end) && (side == null || t.Extra || t.name != "road")) continue;
                double last = t.name.StartsWith(Frontage.kRoad, StringComparison.Ordinal) ? end > 0 ? t.first : t.Last : 0; Action<double, double> needs = (s, room) => { if ((s + end * room - last) * end > 0) last = s + end * room; };
                foreach (var m in p.mouths) if (m.host == t) needs(m.station, kRamp); foreach (var j in p.joints) if (j.names.Contains(t.name)) needs(t.Nearest(j.at), kJunction);
                double from = t.Station(t.Index(last)); V at = t.At(from, out double h); if (end < 0) h += Math.PI; p.bases[name] = new Plan.Root { at = at, way = h, station = from }; if (side == null) continue;
                // Counted from there, so that all in front of it stays as it is.
                var was = t.Part(t.first, t.Last); was.first -= from; Track line; double far;
                if (side.into != null) { if (!Warp.Into(was, end, side.into, kPast, out line)) return $"legs: {name} would bend too tightly to run into {side.into.id}"; }
                else
                {
                    if (!Warp.Bend(was, end, side.to ?? at + V.Along(h) * side.ahead + V.Right(h) * side.aside, side.shape, kOn, out line, out far)) line = null;
                    V tip = (line ?? was).At(end * far, out _); p.goals.Add(new Goal { at = tip, was = side.was, road = "road", only = t.name });
                }
                if (line != null) { t.first = line.first + from; t.p = line.p; t.heading = line.heading; t.radius = line.radius; t.without = null; t.y = null; t.keeps = true; }
            }
            return null;
        }
    }
}
