using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>
    /// Interchanges whose ramps are chosen one by one. Two highways have a letter for each left turn, L a loop, F a flyover and S a sweep around the middle; a diamond has
    /// one for each side of its highway (see Roads.kPlain). Their names say it all, as in "Mixed crossing LFSF", so a plan can be asked for again by its type.
    /// </summary>
    public static class Mixed
    {
        private const string kCrossing = "Mixed crossing ", kDiamond = "Mixed diamond ", kLefts = "LFS", kSides = "DabABC";

        internal static Recipe Make(string name)
        {
            if (Letters(name, kCrossing, kLefts, 4, out string l)) return Crossings.Mix(name, l);
            return Letters(name, kDiamond, kSides, 2, out l) ? Roads.Mix(name, l) : null;
        }
        private static bool Letters(string name, string begin, string of, int count, out string letters)
        {
            letters = null; if (name == null || !name.StartsWith(begin, StringComparison.Ordinal)) return false;
            letters = name.Substring(begin.Length); return letters.Length == count && letters.All(c => of.IndexOf(c) >= 0);
        }

        /// <summary>The letters of a plan's type, or null when its ramps can not be chosen. used: its sizes.</summary>
        public static string Of(string type, IDictionary<string, double> used)
        {
            if (Letters(type, kCrossing, kLefts, 4, out string l) || Letters(type, kDiamond, kSides, 2, out l)) return l;
            if (type == null || Solver.Recipes.Count == 0) return null; if (used != null && used.TryGetValue(Collector.kRoads, out double beside) && beside > 0) return null; // a mix has no roads beside its highways
            if (Roads.Sides.TryGetValue(type, out l)) return l; if (type == Roads.kFull) return Roads.Fours[used != null && used.TryGetValue(Roads.kOpen, out double none) ? (int)Math.Max(0, Math.Min(Roads.Fours.Length - 1, none)) : 0];
            return Lefts(type, used);
        }

        /// <summary>The four letters of the left turns of two highways that cross, also with roads beside them, or null for every other type.</summary>
        internal static string Lefts(string type, IDictionary<string, double> used)
        {
            if (Letters(type, kCrossing, kLefts, 4, out string l)) return l; if (type == null || Solver.Recipes.Count == 0 || !Crossings.Lefts.TryGetValue(type, out var all)) return null;
            return all[used != null && used.TryGetValue("corners", out double c) ? (int)Math.Max(0, Math.Min(all.Length - 1, c)) : 0];
        }

        /// <summary>The types that are left when one ramp of a plan gets another kind, the next kind first: a loop, a flyover, a sweep, and a loop again. ramp: the name of its road in the plan. Empty where there is no other kind.</summary>
        public static List<string> Next(string type, IDictionary<string, double> used, string ramp)
        {
            var r = new List<string>(); string now = Of(type, used); if (now == null || ramp == null) return r;
            if (now.Length == 4)
            {
                if (ramp.Length != 5 || !ramp.StartsWith("left", StringComparison.Ordinal)) return r; int i = ramp[4] - '1'; if (i < 0 || i > 3) return r;
                for (int n = 1; n < kLefts.Length; n++)
                {
                    string to = now.Substring(0, i) + kLefts[(kLefts.IndexOf(now[i]) + n) % kLefts.Length] + now.Substring(i + 1);
                    if (Beside(to) <= Beside(now)) r.Add(kCrossing + to); // no new weaving
                }
                return r;
            }
            // The first side of the highway is A+, as in Roads.Begin.
            int side = ramp.EndsWith("A+", StringComparison.Ordinal) ? 0 : ramp.EndsWith("A-", StringComparison.Ordinal) ? 1 : -1; if (side < 0) return r; char was = now[side], next;
            if (was == Roads.kLoops) { if (ramp.StartsWith("loop on", StringComparison.Ordinal)) next = Roads.kLoopOffAll; else if (ramp.StartsWith("loop off", StringComparison.Ordinal)) next = Roads.kLoopOnAll; else return r; }
            else if (ramp.StartsWith("loop", StringComparison.Ordinal)) next = Roads.kPlain; // with both plain ramps
            else if (was != Roads.kPlain)
            {
                // A second loop only where traffic weaves already.
                if (now.IndexOf(Roads.kLoops) < 0 || was != (ramp.StartsWith("off ", StringComparison.Ordinal) ? Roads.kLoopOnAll : Roads.kLoopOffAll)) return r; next = Roads.kLoops;
            }
            else next = ramp.StartsWith("on ", StringComparison.Ordinal) ? Roads.kLoopOn : Roads.kLoopOff;
            r.Add(kDiamond + (side == 0 ? next.ToString() + now[1] : now[0].ToString() + next)); return r;
        }

        /// <summary>What a ramp is, as in the letters of a type, or '\0' when that is not known by its name.</summary>
        public static char Kind(string letters, string ramp) => letters != null && letters.Length == 4 && ramp.Length == 5 && ramp.StartsWith("left", StringComparison.Ordinal) && ramp[4] >= '1' && ramp[4] <= '4' ? letters[ramp[4] - '1'] : '\0';

        /// <summary>How many pairs of loops lie side by side.</summary>
        internal static int Beside(string lefts) => Enumerable.Range(0, 4).Count(i => lefts[i] == 'L' && lefts[(i + 1) % 4] == 'L');
    }
}
