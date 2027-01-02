using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// Why nothing fits, as the player can use it: what is wrong, and what to do about it. The solver's own sentences are for the log and for other mods. They
    /// name its roads and places, which nobody sees in the game.
    /// </summary>
    internal sealed class Reason
    {
        /// <summary>Ids of texts (see Catalog): in a few words, and the advice.</summary>
        public string title, advice;
        /// <summary>What stands in the advice for {A} and {B}: a number, or the name of a setting.</summary>
        public string a, b;
        public int missing;
        public string said;

        /// <summary>The same after the player put the roads in another order: that is what does not fit. Advice about a number stays.</summary>
        public Reason Ordered() => new Reason { title = "order", advice = a != null ? advice : "DO_order", a = a, b = b, said = said };

        /// <summary>The same after the player put one ramp on another level.</summary>
        public Reason Lifted() => new Reason { title = "level", advice = a != null ? advice : "DO_level", a = a, b = b, said = said };

        /// <summary>The text for an arrow.</summary>
        public static string Arrow(Drawn.Arrow a) => a.AtEnd ? a.off ? a.no : a.height > 1 ? "END_BRIDGE" : a.height > -1 ? "END_GROUND" : a.height > -12 ? "END_DITCH" : "END_TUNNEL" : a.ramp == null ? Arrow(a.to, a.first) : a.up ? "TO_RAMP_OVER" : a.to > 0 ? "TO_RAMP_UNDER" : "TO_RAMP_DOWN";

        /// <summary>The text for an arrow at one of the two roads. to: the order that it leads to.</summary>
        public static string Arrow(int to, bool first)
        {
            int own = Layers.Level(to, first), other = Layers.Level(to, !first); return own == Layers.kOnBridge ? "TO_BRIDGE" : own == Layers.kInTunnel ? "TO_TUNNEL" : own == Layers.kInDitch ? "TO_DITCH" : own == Layers.kOnRaised ? "TO_RAISED" : other == Layers.kOnRaised ? "TO_GROUND_RAISED" : other == Layers.kOnBridge ? "TO_GROUND_UNDER" : other == Layers.kInDitch ? "TO_GROUND_DITCH" : "TO_GROUND_OVER";
        }

        /// <summary>The code for a shape that is shown without the roads that it is joined to, because nothing fits with them.</summary>
        public const string kApart = "apart";

        /// <summary>The settings that the advice speaks of, so that the simple view shows them too.</summary>
        public string[] Settings()
        {
            switch (advice)
            {
                case "DO_HIGH": return new[] { "max_height", "clearance" };
                case "DO_TIGHT": return new[] { a, b };
                case "DO_BEND": return new[] { "least_ramp_radius", "least_loop_radius" };
                case "DO_PILLAR": return new[] { "longest_span", "pillar_gap" };
                case "DO_WEAVE": return new[] { "weave_distance" };
                case "DO_too_steep": case "DO_order": case "DO_level": return new[] { "ramp_slope" };
                default: return new string[0];
            }
        }

        /// <summary>What is wrong with a plan that breaks rules, from its worst fault as the answer has it, see Drawn.worst. Null without one.</summary>
        public static Reason Of(JToken worst) => worst == null ? null : Of((string)worst["code"] ?? "no_fit", (worst["type"] == null ? "" : worst["type"] + ": ") + worst["text"], (int?)worst["missing_m"] ?? 0);

        /// <summary>
        /// Why the game takes none of the plans. kinds: names of the game's own errors (Game.Tools.ErrorType) that it marks on the map. What a player can do about comes first, and without a mark that we know it only
        /// says that the game doesn't take it.
        /// </summary>
        public static Reason Game(IEnumerable<string> kinds)
        {
            var all = new HashSet<string>(kinds); foreach (var x in s_Game) if (x.kinds.Any(all.Contains)) return new Reason { title = x.title, advice = x.advice, said = "the game: " + string.Join(", ", all) };
            return new Reason { title = "game_no", advice = "DO_place", said = "the game: " + (all.Count == 0 ? "no mark" : string.Join(", ", all)) };
        }

        private static readonly (string title, string advice, string[] kinds)[] s_Game =
        {
            ("no_money", "DO_no_money", new[] { "NotEnoughMoney" }), ("not_owned", "DO_not_owned", new[] { "ExceedsCityLimits" }), ("in_water", "DO_in_water", new[] { "InWater", "NotOnShoreline" }),
            ("in_the_way", "DO_in_the_way", new[] { "OverlapExisting", "AlreadyExists", "AlreadyUpgraded", "BlocksConnection", "ExceedsLotLimits" }), ("too_close", "DO_too_close", new[] { "NotEnoughClearance", "LowElevation" }),
            ("too_steep", "DO_game_steep", new[] { "SteepSlope" }), ("too_tight", "DO_game_tight", new[] { "TightCurve" }), ("game_shape", "DO_game_shape", new[] { "InvalidShape", "ShortDistance", "LongDistance", "SmallArea" }),
        };

        /// <summary>The game refuses a joint because the highway goes onto a bridge just there.</summary>
        public static Reason Bridge(Reason r) => new Reason { title = "bridge_at_ramp", advice = "DO_bridge_at_ramp", said = r.said + ", a bridge begins at a ramp" };

        /// <summary>A road should join one that is there and doesn't. The game takes that, and we don't build it.</summary>
        public static readonly Reason Loose = new Reason { title = "not_joined", advice = "DO_not_joined", said = "a road end does not join" };

        /// <summary>Another two-way highway runs right beside this one: the interchange takes the place of one, and the other is in its way. Most likely each was meant to be one direction (owner, 29 December 2026).</summary>
        public static Reason Doubled(Reason r) => new Reason { title = "doubled", advice = "DO_doubled", said = r.said, missing = r.missing };

        /// <summary>code: one of docs/interface.md. said: the solver's sentence.</summary>
        public static Reason Of(string code, string said, int missing)
        {
            var r = new Reason { title = code, said = said, missing = missing }; string s = said ?? ""; Match m;
            if ((m = Regex.Match(s, @"is ([\d.]+) m above the ground at .*, and ([\d.]+) m is the most")).Success)
            {
                r.title = "too_high"; r.a = m.Groups[1].Value; r.b = m.Groups[2].Value; r.advice = "DO_HIGH";
            }
            else if ((m = Regex.Match(s, @"(\w+) [\d.]+ is less than (\w+) [\d.]+: raise")).Success) { r.a = m.Groups[1].Value; r.b = m.Groups[2].Value; r.advice = "DO_TIGHT"; }
            else if ((m = Regex.Match(s, @"no place for a pillar over ([\d.]+) m")).Success) { r.a = m.Groups[1].Value; r.advice = "DO_PILLAR"; }
            else if ((m = Regex.Match(s, @"a bend of ([\d.]+) m, and ([\d.]+) m is the least")).Success) { r.a = m.Groups[1].Value; r.b = m.Groups[2].Value; r.advice = "DO_BEND"; }
            else if (s.Contains("traffic weaves") || s.Contains("too close together on the highway")) r.advice = "DO_WEAVE";
            else if (s.Contains("fits when the second road lies") || s.Contains("takes angles from")) r.advice = "DO_ANGLE";
            else if (s.Contains(Spiral.kVacant)) { r.title = "road_there"; r.advice = "DO_road_there"; }
            else if (s.Contains(Warp.kOver)) r.advice = "DO_BEND_LESS";
            else if (s.Contains("run straight through")) r.advice = "DO_STRAIGHT";
            else if (s.Contains("too close together for the ramps") || s.Contains("the roundabout too close") || s.Contains("degrees apart")) r.advice = "DO_SPOKES";
            else if (s.Contains("a normal road can not end at it")) r.advice = "DO_HIGHWAYS";
            else if (Catalog.HasText("DO_" + code)) r.advice = "DO_" + code;
            return r;
        }
    }
}
