using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>One of the roads that leave an interchange: the direction in which it goes, seen from the crossing. The player sees these as a cross before there is a plan, so they come from the same lines as the plan.</summary>
    public sealed class Leg
    {
        /// <summary>A road that bends goes where it is this far out, which is about where an interchange ends.</summary>
        public const double kFar = 400;

        public V way;
        /// <summary>A normal road, not a highway.</summary>
        public bool road;

        /// <summary>The direction from the crossing to the place that lies so far along a line, or so far back.</summary>
        internal static V Way(Track t, bool ahead) { var v = t.At(ahead ? kFar : -kFar, out _) - t.At(0, out _); return v * (1 / Math.Max(1e-6, v.Length)); }

        /// <summary>The legs of an interchange at this place. recipe: its type, or null when the best is still looked for.</summary>
        public static List<Leg> Of(Site site, Recipe recipe)
        {
            if (site.Star) return site.spokes.Select(s => new Leg { way = Way(s.highway?.middle ?? s.road, true), road = s.highway == null }).ToList();
            // A mirror image is laid in the mirror, so that is where a type says how its highway lies.
            var s1 = site.flipped ? site.Turned() : site; Func<string, double> size = name => s1.given.TryGetValue(name, out var g) ? g[g.Length / 2] : recipe.knobs.First(k => k.name == name).usual;
            var first = recipe?.arms != null ? recipe.arms(s1, size) : new[] { Way(s1.a.middle, true), Way(s1.a.middle, false) }; if (site.flipped) first = first.Select(v => new V(-v.x, v.z)).ToArray();
            var r = first.Select(v => new Leg { way = v }).ToList(); var other = site.road ?? site.b?.middle; if (other == null) return r;
            // The line of a highway that ends runs towards the crossing.
            foreach (bool ahead in site.ends ? new[] { false } : new[] { true, false }) r.Add(new Leg { way = Way(other, ahead), road = site.road != null });
            // Where a leg bends with everything beside it, it is laid straight first.
            var warp = Warp.Of(site); if (warp != null) foreach (var l in r) l.way = warp.Way(l.way); return r;
        }
    }
}
