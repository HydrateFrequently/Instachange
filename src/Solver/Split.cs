using System;
using System.Collections.Generic;
using System.Linq;
using Line = System.Collections.Generic.KeyValuePair<RampSolver.V, double>;

namespace RampSolver
{
    /// <summary>
    /// One diamond over two streets that lie close together. Between them either the entry of the one and the exit of the other cross on a bridge, or there are no ramps and one-way streets
    /// beside the highway lead from the one street to the other. Types L-3 and L-5 of California's Highway Design Manual, figure 502.2.
    /// </summary>
    internal static class Split
    {
        internal const string kName = "Split diamond", kBetween = "between_streets", kApart = "street_distance", kSecond = "second street";
        /// <summary>What lies between the two streets.</summary>
        internal const int kLinks = 1, kRamps = 2;
        private const double kPi = Math.PI;
        /// <summary>The entry ramp leaves its street at the outside, goes over to a line close beside the highway at this angle, and runs down there. Its bends, the least before the first one, and the gap between its border and the highway's.</summary>
        private const double kOver = 20 * kPi / 180, kBend = 130, kLead = 12, kGap = 6;
        /// <summary>How far behind the first street the exit begins, and before the second one the entry ends.</summary>
        private const double kClear = 10;

        internal static Recipe Make() => new Recipe
        {
            name = kName, about = "a diamond shared by two streets that lie close together", joins = "road", named = true, least = 65, most = 115, build = Build, knobs = new[]
            {
                new Knob("reach", 230, 300, 620, "from each street to where the outer ramps leave and join the highway"),
                new Knob("road_distance", 55, 65, 160, "from the highway's middle to where the ramps meet the streets"),
                new Knob(kApart, 120, 160, 800, "from the first street to the second, along the highway"),
                new Knob(kBetween, kLinks, kLinks, kRamps, "1: one-way streets lead from one street to the other, 2: each street has all its ramps, and those between the streets cross on bridges") { whole = true, hard = true, preset = true }
            }
        };

        private static Built Build(Site site, Func<string, double> k)
        {
            var plan = Roads.Begin(site, kName, out var halves); double j = k("road_distance"), apart = k(kApart); bool ramps = (int)Math.Round(k(kBetween)) == kRamps; string why;
            var road = halves[0].road; double most = Math.Min(-road.first, road.Last) - 40; if (j > most) return FormattableString.Invariant($"{kName}: the road is {j - most:0} m too short for the ramps");
            Roads.Lay(plan, site, road, "road", road.first, road.Last);
            // The second street crosses the highway at the same angle.
            var middle = site.a.middle; V at = middle.At(apart, out double ahead); middle.At(0, out double here); road.At(0, out double across); V way = V.Along(across + ahead - here);
            double half = Math.Min(-road.first, road.Last); var other = Track.Through(kSecond, Kind.Road, new[] { at - way * half, at + way * half }); other.first = -half;
            Roads.Lay(plan, site, other, kSecond, other.first, other.Last);
            foreach (string w in new[] { halves[0].host.name, halves[1].host.name }) { plan.ways.Add(w + " to " + kSecond); plan.ways.Add(kSecond + " to " + w); }
            foreach (var h in halves)
            {
                // In the order in which the traffic of this side comes to them.
                var second = h.k == 0 ? other : Ends.Turned(other); var streets = new[] { Tuple.Create("road", h.road.At(-j, out _)), Tuple.Create(kSecond, second.At(-j, out _)) }.OrderBy(x => h.host.Nearest(x.Item2)).ToArray();
                V a = streets[0].Item2, b = streets[1].Item2; double sa = h.host.Nearest(a), sb = h.host.Nearest(b), oa = (a - h.host.At(sa, out _)).Length, ob = (b - h.host.At(sb, out _)).Length, lean = (h.angle - kPi / 2) * 0.3;
                string off = h.Name("off"), on = h.Name("on"), first = h.Name("on first"), last = h.Name("off second"), link = h.Name("between");
                if (plan.Reach(off, h.host, sa - k(Solver.One("reach", off)), true, new[] { new Line(a, h.Along(sa) + (ramps ? lean : 0)) }, new[] { 220.0 }, plan.limits.ramp, 0.5, out why) == null) return why;
                if (plan.Reach(on, h.host, sb + k(Solver.One("reach", on)), false, new[] { new Line(b, h.Along(sb) + (ramps ? lean : 0)) }, new[] { 220.0 }, plan.limits.ramp, 0.5, out why) == null) return why;
                if (ramps) { why = Cross(plan, h.host, first, last, sa, oa, sb, ob); if (why != null) return why; }
                else
                {
                    var t = Beside(h.host, link, new[] { new Line(new V(sa, -oa), 0), new Line(new V(sb, -ob), 0) }, null, plan.limits.ramp, out why); if (t == null) return why;
                    t.kind = Kind.Road; t.width = plan.limits.wayWidth; t.lanes = (int)plan.limits.wayLanes; plan.Add(t, 2);
                }
                plan.Join(a, 40, streets[0].Item1, off, ramps ? first : link); plan.Join(b, 40, streets[1].Item1, on, ramps ? last : link); plan.lights.Add(a); plan.lights.Add(b);
            }
            return plan;
        }

        /// <summary>The entry of the first street and the exit to the second, the one over the other. The entry changes over first, close behind its street, so that both have the rest of the way to climb and to come down.</summary>
        private static string Cross(Plan plan, Track host, string on, string off, double sa, double oa, double sb, double ob)
        {
            var l = plan.limits; int lanes = l.RampLanes; double beside = plan.Aside(host, lanes), inner = host.width / 2 + l.Width(lanes) / 2 + kGap, tan = Math.Tan(l.stubAngle), end = sb - kClear, from = sa + kClear;
            double corner = kBend * Path.Tangent(kOver), x1 = sa + kLead + corner, x2 = x1 + (oa - inner) / Math.Tan(kOver), x3 = end - (inner - beside) / tan, need = x2 + corner + kBend * Path.Tangent(l.stubAngle) - x3;
            if (oa - inner < 8) return FormattableString.Invariant($"{on}: road_distance has to be {inner + 8 - oa:0} m larger, or there is no room beside the highway");
            if (need > 0) return FormattableString.Invariant($"{on}: the streets have to be at least {need:0} m further apart, or there is no room for the ramps between them");
            var t = Beside(host, on, new[] { new Line(new V(sa, -oa), 0), new Line(new V(x1, -oa), kOver), new Line(new V(x2, -inner), 0), new Line(new V(end, -beside), l.stubAngle) }, new[] { kBend, kBend, kBend }, l.ramp, out string why); if (t == null) return why;
            bool high = plan.limits.layers > 0 && Layers.FirstOver(plan.limits.layers); // where the highway lies above the streets the exit is still up there as the entry leaves its street: then that goes under it, and both begin so near to a street that they are over it like the highway
            plan.Lay(plan.Wide(t, lanes), null, 0, host, end, high ? 5 : 0.8, Side.Right, Side.Right);
            t = Beside(host, off, new[] { new Line(new V(from, -beside), -l.stubAngle), new Line(new V(sb, -ob), 0) }, new[] { 220.0 }, l.ramp, out why); if (t == null) return why;
            plan.Lay(plan.Wide(t, lanes), host, from, null, 0, high ? 6 : 0.5, Side.Right, Side.Right); return null;
        }

        /// <summary>A line that is drawn beside a straight highway, x along it and z to its left, laid beside this one, also where it bends.</summary>
        private static Track Beside(Track host, string name, Line[] by, double[] radius, double least, out string why)
        {
            why = null; Track flat = by.Length > 2 || Math.Abs(by[0].Key.z - by[1].Key.z) > 0.01 && radius != null ? Path.Corners(name, by, radius, least, out why) : Track.Through(name, Kind.Ramp, new[] { by[0].Key, by[1].Key }); if (flat == null) return null;
            var t = Track.Through(name, Kind.Ramp, flat.p.Select(v => host.Beside(v.x, -v.z, out _)).ToList()); t.radius = flat.radius; t.rough = flat.rough; t.turned = flat.turned;
            // Its ends point just where the drawn ones do.
            foreach (int i in new[] { 0, t.Count - 1 }) { host.At(i == 0 ? flat.p[0].x : flat.p[flat.Count - 1].x, out double h); double g = h + flat.heading[i == 0 ? 0 : flat.Count - 1]; t.heading[i] = t.heading[i] + Track.Wrap(g - t.heading[i]); }
            return t;
        }
    }
}
