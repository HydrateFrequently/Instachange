using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>
    /// Everything that can be set, by name and in the units people use: metres, degrees, percent. Each is optional; what is left out is worked out
    /// or keeps its usual value. A sizes setting of a type takes one value or a range to look in.
    /// </summary>
    public static class Settings
    {
        private sealed class Rule { public string name, about; public double least, most, scale = 1; public Func<Limits, double> get; public Action<Limits, double> set; }

        private static Rule R(string name, double least, double most, double scale, Func<Limits, double> get, Action<Limits, double> set, string about) => new Rule { name = name, least = least, most = most, scale = scale, get = get, set = set, about = about };
        private const double kDeg = Math.PI / 180;

        private static readonly Rule[] s_Rules =
        {
            R("joint_length", 10, 80, 1, l => l.stub, (l, v) => l.stub = v, "straight piece of a ramp right where it leaves or joins a highway"),
            R("joint_angle", 2, 30, kDeg, l => l.stubAngle, (l, v) => l.stubAngle = v, "degrees between that piece and the highway"),
            R("extra_lane", 40, 400, 1, l => l.extra, (l, v) => l.extra = v, "length of the highway's extra lane before an exit"),
            R("entry_lane", 40, 400, 1, l => l.entry, (l, v) => l.entry = v, "length of the highway's extra lane after an entry"),
            R("ramp_lanes", 1, 2, 1, l => l.rampLanes, (l, v) => l.rampLanes = v, "lanes of the ramps, for heavy traffic; loops keep one"),
            R("lane_drop", 0, 3, 1, l => l.laneDrop, (l, v) => l.laneDrop = v, "highways whose right lane ends as an exit, so that they are a lane narrower from there; 0: none, 1: the first, 2: the second, 3: both"),
            R("lane_back", 0, 1, 1, l => l.laneBack, (l, v) => l.laneBack = v, "1: that lane begins again at the entry, 0: the highway stays narrower, for a new one"),
            R("leg_length", kShortest, 700, 1, l => l.leg, (l, v) => l.leg = v, "how far the highways and the road go on after the last lane, bridge or ramp; below 30 counts as 30, except where an end was shown further out"),
            R("leg_to_ground", 0, 1, 1, l => l.legToGround, (l, v) => l.legToGround = v, "1: new highways and roads come down to the ground before they end, 0: they may end on a bridge, which makes them shorter"),
            R("leg_radius", 150, 3000, 1, l => l.legBend, (l, v) => l.legBend = v, "bend with which the two directions go over to another gap at the end of a leg"),
            R("ramp_slope", 2, 12, 0.01, l => l.rampSlope, (l, v) => l.rampSlope = v, "steepest ramp, percent"),
            R("highway_slope", 1, 10, 0.01, l => l.highwaySlope, (l, v) => l.highwaySlope = v, "steepest highway, percent"),
            R("road_slope", 1, 12, 0.01, l => l.roadSlope, (l, v) => l.roadSlope = v, "steepest other road, percent"),
            R("clearance", 6, 30, 1, l => l.clear, (l, v) => l.clear = v, "from the surface of a road to that of the one above it"),
            R("clearance_existing", 6, 30, 1, l => l.clearFixed, (l, v) => l.clearFixed = v, "the same over railways and roads that pass through"),
            R("max_height", 10, 100, 1, l => l.highest, (l, v) => l.highest = v, "highest road above the ground"),
            R("max_cutting", 0, 11, 1, l => l.dig, (l, v) => l.dig = v, "how deep roads may lie below the ground"),
            R("elevation", Limits.kLowest, Limits.kHighest, 1, l => l.raise, (l, v) => l.raise = v, "how much higher (or, below 0, lower) the whole interchange lies, with the ends of new roads; max_height and max_cutting count from there"),
            R(Lookout.kSet, 0, Lookout.kMost, 1, l => l.lookout, (l, v) => l.lookout = v, "metres from the middle up to which new roads follow the land, with @ and the name of a road's end for that one alone; 0: as far as each road needs it"),
            R("longest_span", 30, 200, 1, l => l.bridge, (l, v) => l.bridge = v, "longest bridge piece between two pillars"),
            R("pillar_gap", 0, 15, 1, l => l.pillar, (l, v) => l.pillar = v, "from a pillar to the edge of a road below"),
            R("least_loop_radius", 25, 150, 1, l => l.loop, (l, v) => l.loop = v, "tightest bend of a loop"),
            R("least_ramp_radius", 25, 300, 1, l => l.ramp, (l, v) => l.ramp = v, "tightest bend of the other ramps"),
            R("layers", 0, 8, 1, l => l.layers, (l, v) => l.layers = v, "which road lies on top; 0: as the type has it, 1: the second road over the first, 2: the first over the second, 3: the first in a tunnel under the second, 4: the second in a tunnel under the first, 5: the first in an open ditch under the second, 6: the second in a ditch under the first, 7: the first on raised land over the second, 8: the second on raised land over the first"),
            R("weave_distance", 0, 1500, 1, l => l.weave, (l, v) => l.weave = v, "least distance between an entry and the next exit"),
        };

        /// <summary>How far the ends of the roads stand out. With "@" and a name of Plan.Stub it is for that end alone.</summary>
        public const string kStub = "leg_length";
        /// <summary>Whether new roads go on until they are down on the ground.</summary>
        public const string kToGround = "leg_to_ground";
        /// <summary>The least that can be asked for it. No end goes on for so long only to be level, so this is as short as it can be.</summary>
        public const double kShortest = -1000;

        /// <summary>
        /// Bend one leg alone, with "@" and the name of its end: the road stays as it is so many metres from the crossing, and from there it goes to a place that lies so far along this leg as it leaves the crossing, and
        /// so far to its right. The last one is the leg_length that all legs had then: when that changes, this leg gets longer or shorter with them. All four belong together. The first one alone keeps a leg straight that runs into a road that is there.
        /// </summary>
        public const string kLedFrom = "leg_from", kLedAhead = "leg_ahead", kLedAside = "leg_aside", kLedWas = "leg_was";
        /// <summary>
        /// Bend one leg all along, and the interchange beside it with it, with "@" and the name of its end: the place where it ends, as above, and the leg_length that all legs had then. All three belong together.
        /// For a leg that runs into a road that is there the place does not count: it bends all along to get there. See Warp.
        /// </summary>
        public const string kBentAhead = "leg_bent_ahead", kBentAside = "leg_bent_aside", kBentWas = "leg_bent_was";
        /// <summary>In what shape such a leg bends: 1 is one curve and 2 an S, which gives way to a curve as far as it would be too tight. Left out it is an S for a small bend and a curve for a large one.</summary>
        public const string kBentShape = "leg_bent_shape"; public const double kCurve = 1, kDouble = 2;
        /// <summary>How far such a place can lie from the crossing.</summary>
        public const double kLedFar = 1290;
        /// <summary>What a question of the tool may say for one road end: a pull and a bend together can lead further than that. The same for a ramp that is pulled.</summary>
        internal static double Within(string own, double v)
        {
            int at = own.IndexOf('@'); string name = at < 0 ? own : own.Substring(0, at); if (at >= 0 && name == kStub) { var r = s_Rules.First(x => x.name == name); return Math.Max(r.least, Math.Min(r.most, v)); }
            if (at >= 0 && Pulls(name)) return name == Pull.kAt ? Math.Max(Pull.kFirst, Math.Min(Pull.kLast, v)) : Math.Max(-Pull.kMost, Math.Min(Pull.kMost, v));
            return !Leads(name) ? v : double.IsNaN(v) ? 0 : Math.Max(name == kLedFrom || name == kLedWas || name == kBentWas || name == kBentShape ? 0 : -kLedFar, Math.Min(kLedFar, v));
        }
        private static bool Leads(string name) => name == kLedFrom || name == kLedAhead || name == kLedAside || name == kLedWas || name == kBentAhead || name == kBentAside || name == kBentWas || name == kBentShape;

        /// <summary>Sets one thing. Null when done, otherwise what is wrong with it.</summary>
        public static string Set(Site site, string name, double[] v)
        {
            if (v == null || v.Length < 1 || v.Length > 3 || v.Any(x => double.IsNaN(x) || double.IsInfinity(x))) return $"{name}: give one number, two for a range, or three for a range with the value to stay near in the middle";
            Array.Sort(v = v.ToArray());
            int at = name.IndexOf('@'); string whole = name; if (at >= 0) name = name.Substring(0, at); // the size of one ramp alone, see Solver.One
            if (at >= 0 && name == kStub)
            {
                var one = s_Rules.First(x => x.name == name); if (v.Length != 1 || whole.Length == at + 1 || v[0] < one.least || v[0] > one.most) return FormattableString.Invariant($"{whole}: one number, {one.least:0} to {one.most:0} metres, for one end of a road");
                site.given[whole] = v; return null;
            }
            if (at >= 0 && name == Lookout.kSet)
            {
                if (v.Length != 1 || whole.Length == at + 1 || v[0] != 0 && v[0] < Lookout.kLeast || v[0] > Lookout.kMost) return FormattableString.Invariant($"{Lookout.kSet}@ and the name of a road's end, such as A_ahead: one number, {Lookout.kLeast:0} to {Lookout.kMost:0} metres from the middle, or 0 for as far as the road needs it");
                site.given[whole] = v; return null;
            }
            if (name == EndHeight.kSet)
            {
                if (v.Length != 1 || at < 0 || whole.Length == at + 1 || v[0] < EndHeight.kLeast || v[0] > EndHeight.kMost) return FormattableString.Invariant($"{EndHeight.kSet}@ and the name of a road's end, such as A_ahead: one number, {EndHeight.kLeast:0} to {EndHeight.kMost:0} metres above the ground");
                site.given[whole] = v; return null;
            }
            if (Leads(name))
            {
                if (name == kBentShape && (v.Length != 1 || v[0] != kCurve && v[0] != kDouble)) return $"{whole}: 1 for one curve, 2 for an S"; double from = name == kLedFrom || name == kLedWas || name == kBentWas || name == kBentShape ? 0 : -kLedFar; if (!(whole.EndsWith("_ahead", StringComparison.Ordinal) || whole.EndsWith("_behind", StringComparison.Ordinal)) || at < 0 || v.Length != 1 || v[0] < from || v[0] > kLedFar) return FormattableString.Invariant($"{name}@ and the name of a road's end, such as A_ahead: one number, {from:0} to {kLedFar:0}"); site.given[whole] = v; return null;
            }
            if (Pulls(name))
            {
                bool aside = name != Pull.kAt; double from = aside ? -Pull.kMost : Pull.kFirst, to = aside ? Pull.kMost : Pull.kLast; if (at < 0 || v.Length != 1 || whole.Length == at + 1 || v[0] < from || v[0] > to) return FormattableString.Invariant($"{name}@ and the name of a ramp: one number, {from:0.##} to {to:0.##}"); site.given[whole] = v; return null;
            }
            if (at >= 0 && name == Stack.kLevel)
            {
                if (v.Length != 1 || whole.Length == at + 1 || v[0] < 0 || v[0] > Stack.kMost || v[0] != Math.Floor(v[0])) return $"{whole}: one whole number, over how many of the roads that it crosses this ramp passes, from 0 for none"; site.given[whole] = v; return null;
            }
            if (at >= 0 && (v.Length != 1 || whole.Length == at + 1 || !Solver.Recipes.Any(x => Has(x, whole)))) return $"{whole}: one number, for a size of a type and the name of one ramp";
            if (name == kSize)
            {
                if (at >= 0 || v.Length != 1 || v[0] != 0 && (v[0] < 100 || v[0] > 5000)) return "size: 100 to 5000 metres, or 0 for what suits best";
                if (v[0] > 0) site.given[name] = v; else site.given.Remove(name); return null;
            }
            if (s_Places.Contains(name)) { if (v.Length != 1 || v[0] < 0 || v[0] > kFarthest) return $"{whole}: one number, 0 to {kFarthest:0}"; site.given[whole] = v; return null; }
            switch (name)
            {
                case "compact": return Weight(name, v, x => site.size = x); case "flow": return Weight(name, v, x => site.flow = x); case "low": return Weight(name, v, x => site.height = x);
                case kTight: if (v.Length != 1 || v[0] != 0 && v[0] != 1 && v[0] != 2) return kTight + ": 0, 1 or 2"; site.tight = v[0] > 0; site.atOnce = v[0] > 1; return null;
                case "tries": if (v[0] < 1 || v[0] > 2000) return "tries: 1 to 2000"; site.tries = (int)v[0]; return null;
                case "variant": site.seed = (int)Math.Max(-1e6, Math.Min(1e6, v[0])); return null;
            }
            var r = s_Rules.FirstOrDefault(x => x.name == name);
            if (r != null)
            {
                if (v.Length != 1) return $"{name}: give one number";
                if (v[0] < r.least || v[0] > r.most) return FormattableString.Invariant($"{name}: {r.least:0.##} to {r.most:0.##}, {r.about}");
                if (name == Lookout.kSet && v[0] != 0 && v[0] < Lookout.kLeast) return FormattableString.Invariant($"{name}: {Lookout.kLeast:0} to {Lookout.kMost:0}, or 0 for as far as each road needs it");
                if (name == "layers" && v[0] != Math.Floor(v[0])) return "layers: a whole number, 0 to 8";
                if (name == "ramp_lanes" && v[0] != Math.Floor(v[0])) return "ramp_lanes: 1 or 2";
                if ((name == "lane_drop" || name == "lane_back") && v[0] != Math.Floor(v[0])) return $"{name}: a whole number";
                if (name == "leg_to_ground" && v[0] != Math.Floor(v[0])) return "leg_to_ground: 0 or 1";
                r.set(site.limits, v[0] * r.scale); site.set.Add(name); if (name.EndsWith("_slope", StringComparison.Ordinal)) site.slopesGiven = true; return null;
            }
            var knobs = Solver.Recipes.SelectMany(x => x.knobs).Concat(Crossings.Extra).Where(k => k.name == name).ToList();
            if (knobs.Count == 0) return $"there is no setting \"{name}\"";
            // Beyond the usual range is allowed, within reason: the checks still hold.
            double least = knobs.Min(k => k.least), most = knobs.Max(k => k.to), wide = most - least; if (knobs.All(k => k.whole || k.hard)) wide = 0;
            if (v[0] < Math.Max(least >= 0 ? 0 : -1e9, least - wide) || v[v.Length - 1] > most + wide * 2) return FormattableString.Invariant($"{name}: {Math.Max(0, least - wide):0} to {most + wide * 2:0}, {knobs[0].about}");
            site.given[whole] = v; return null;
        }

        /// <summary>Settings that are only for one ramp, see Pull.</summary>
        private static bool Pulls(string name) => name == Pull.kAt || name == Pull.kAside || name == Pull.kMoveAside || name == Pull.kMoveAhead;

        /// <summary>
        /// Where outer ramps run, at least: how far out from the middle, and how far along the highways they begin and end. Without them an outer ramp
        /// goes as close around the others as it can, so it moves when one of those changes. For one ramp alone, or without its name for all.
        /// </summary>
        public const string kOuter = "outer_distance", kOuterRun = "outer_run";
        /// <summary>
        /// Only a right turn with ends of its own on both highways, and a loop or sweep in its corner, has this. 0: it runs around the outside of them. 1: inside them, so it passes over or under them twice. 2: it lies beside a sweep from the start,
        /// without crossing it. Given back with a place further in it may go inside, or outside again. Without it, it stays outside.
        /// </summary>
        public const string kInside = "outer_inside";
        /// <summary>An ordinary right turn that is pulled inward may not lie further out than this. Without it, one that has no room there goes out again to where it has, or the whole interchange grows for it. One that folds in is not bound by it, except where it lay beside a sweep: there it may only fold in to a place that is further in.</summary>
        public const string kOuterMost = "outer_most";
        /// <summary>Only with "@around", for a trumpet: how many metres further out than its bend needs the ramp around the loop swings, at least, to get past the loop. Given back, that ramp stays where it is while the loop gets smaller, and goes further out only as much as it has to.</summary>
        public const string kSwings = "swings_out";
        internal const double kFarthest = 3000;
        private static readonly string[] s_Places = { kOuter, kOuterRun, kInside, kOuterMost, kSwings };
        /// <summary>Whether a name says where one right turn runs.</summary>
        public static bool Places(string name) => name.StartsWith(kOuter + "@", StringComparison.Ordinal) || name.StartsWith(kOuterRun + "@", StringComparison.Ordinal) || name.StartsWith(kInside + "@", StringComparison.Ordinal);

        /// <summary>How large the whole interchange should be, in metres: see Plan.Across.</summary>
        public const string kSize = "size";

        /// <summary>1: sizes may go below those of real roads, see Site.Tighter. 2: they do, so that a plan with such roads keeps them while one of its sizes changes.</summary>
        public const string kTight = "tight";

        /// <summary>Whether a type has a setting with this name, also for one ramp alone.</summary>
        public static bool Has(Recipe type, string name)
        {
            int at = name.IndexOf('@'); if (at > 0) name = name.Substring(0, at); if (at > 0 && (name == Stack.kLevel || Pulls(name) || Leads(name))) return true;
            return type.knobs.Any(k => k.name == name && (at < 0 || !k.whole)) || s_Places.Contains(name) && type.knobs.Any(k => k.name == "outer_radius");
        }

        private static string Weight(string name, double[] v, Action<double> set) { if (v[0] < 0 || v[0] > 10) return $"{name}: 0 to 10, 1 is usual"; set(v[0]); return null; }

        /// <summary>A general setting in numbers, in the units people use.</summary>
        public sealed class General { public string name, about; public double least, usual, most; }

        /// <summary>Everything that Set takes for any type, with its limits.</summary>
        public static List<General> Generals()
        {
            var usual = new Limits();
            var r = s_Rules.Select(x => new General { name = x.name, about = x.about, least = x.least, usual = Math.Round(x.get(usual) / x.scale, 6), most = x.most }).ToList();
            r.Add(new General { name = "compact", about = "what matters more, a small interchange", least = 0, usual = 1, most = 10 });
            r.Add(new General { name = "flow", about = "what matters more, gentle bends", least = 0, usual = 1, most = 10 });
            r.Add(new General { name = "low", about = "what matters more, low bridges", least = 0, usual = 1, most = 10 });
            r.Add(new General { name = kSize, about = "metres that the ramps should reach across along the first highway or beside it, whichever is more; the nearest that fits, 0 for what suits best", least = 0, usual = 0, most = 5000 });
            r.Add(new General { name = kTight, about = "1: bends, joints and extra lanes may be smaller than on real roads, and slopes steeper, where the usual ones don't fit or are larger than was asked for; 2: at once, to get a plan with \"tighter\" again", least = 0, usual = 0, most = 2 });
            r.Add(new General { name = "tries", about = "how long to look", least = 1, usual = 120, most = 2000 });
            r.Add(new General { name = "variant", about = "another number gives another solution", least = -1e6, usual = 1, most = 1e6 });
            return r;
        }

        /// <summary>One line for each setting of a type, or for the general ones without a type: name, usual range, meaning.</summary>
        public static IEnumerable<string> List(Recipe type)
        {
            if (type != null) return type.knobs.Select(k => FormattableString.Invariant($"{k.name}: {k.least:0}-{k.to:0}, {k.about}"));
            var usual = new Limits();
            return s_Rules.Select(r => FormattableString.Invariant($"{r.name}: usually {r.get(usual) / r.scale:0.##}, {r.about}")).Concat(new[] { "compact, flow, low: 0-10, usually 1, what matters more: small, gentle bends, low bridges", "tries: usually 120, how long to look", "variant: another number gives another solution" });
        }
    }
}
