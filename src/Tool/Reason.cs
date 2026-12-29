using System.Text.RegularExpressions;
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
        public static string Arrow(Drawn.Arrow a) => a.ramp == null ? Arrow(a.to, a.first) : a.up ? "TO_RAMP_OVER" : a.to > 0 ? "TO_RAMP_UNDER" : "TO_RAMP_DOWN";

        /// <summary>The text for an arrow at one of the two roads. to: the order that it leads to.</summary>
        public static string Arrow(int to, bool first)
        {
            int own = Layers.Level(to, first), other = Layers.Level(to, !first); return own == Layers.kOnBridge ? "TO_BRIDGE" : own == Layers.kInTunnel ? "TO_TUNNEL" : own == Layers.kInDitch ? "TO_DITCH" : own == Layers.kOnRaised ? "TO_RAISED" : other == Layers.kOnRaised ? "TO_GROUND_RAISED" : other == Layers.kOnBridge ? "TO_GROUND_UNDER" : other == Layers.kInDitch ? "TO_GROUND_DITCH" : "TO_GROUND_OVER";
        }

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
            else if (s.Contains("run straight through")) r.advice = "DO_STRAIGHT";
            else if (s.Contains("too close together for the ramps") || s.Contains("the roundabout too close") || s.Contains("degrees apart")) r.advice = "DO_SPOKES";
            else if (s.Contains("a normal road can not end at it")) r.advice = "DO_HIGHWAYS";
            else if (Catalog.HasText("DO_" + code)) r.advice = "DO_" + code;
            return r;
        }
    }
}
