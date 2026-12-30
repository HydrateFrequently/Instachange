using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>
    /// How far out the solver looks at the land, as a line round the interchange: so far along each leg, and in between a smooth way over from one to the next. With legs at right angles it is an
    /// ellipse, a slanted one at other angles, and with any other number of legs it goes on much like one (R, 29 December 2026: a circle won't do, because a street and a highway need quite different distances).
    /// </summary>
    public sealed class Lookout
    {
        /// <summary>The setting. Alone it counts for all legs, with "@" and the name of a road's end, such as A_ahead, for that one. 0 or left out: as far as that road needs it by itself.</summary>
        public const string kSet = "lookout";
        public const double kLeast = 100, kMost = 1400;
        /// <summary>The line in steps, once round from the first leg on, and the direction of each of its points from the middle, which only grows.</summary>
        public readonly V[] line;
        private readonly double[] m_Way;
        private const int kSteps = 24;

        /// <summary>legs: the direction of each, in radians, and how far to look along it. A side without a leg needs one too, for as far as the interchange itself reaches there.</summary>
        public Lookout(IEnumerable<KeyValuePair<double, double>> legs)
        {
            var l = legs.Select(x => new KeyValuePair<double, double>(Round(x.Key), Math.Max(1, x.Value))).OrderBy(x => x.Key).ToList(); if (l.Count == 0) l.Add(new KeyValuePair<double, double>(0, kMost));
            int n = l.Count; if (n == 1) { l.Add(new KeyValuePair<double, double>(l[0].Key + Math.PI, l[0].Value)); n = 2; }
            Func<int, V> way = i => V.Along(l[i % n].Key), at = i => way(i) * l[i % n].Value; Func<int, double> gap = i => { double g = Round(l[(i + 1) % n].Key - l[i % n].Key); return g < 1e-6 ? 2 * Math.PI : g; };
            // Two straight roads: each quarter is part of an ellipse that leaves one road in the direction of the other, so all of it is smooth at any angle.
            bool crossing = n == 4 && Enumerable.Range(0, 2).All(i => Math.Abs(Round(l[i + 2].Key - l[i].Key) - Math.PI) < 0.02); var points = new List<V>();
            // Otherwise it passes each leg in the direction between its two neighbours, and bends from one to the next about as a circle would.
            Func<int, V> along = i => { V side = V.Along(l[i % n].Key + Math.PI / 2), v = way(i + 1) - way(i + n - 1); return v.Length < 0.1 || v.Dot(side) < 0.3 * v.Length ? side : v * (1 / v.Length); };
            for (int i = 0; i < n; i++)
            {
                V a = at(i), d = at(i + 1); double reach = 4.0 / 3 * Math.Tan(Math.Min(gap(i), Math.PI) / 4); V b = a + along(i) * (reach * Math.Min(d.Length, a.Length * 2)), c = d - along(i + 1) * (reach * Math.Min(a.Length, d.Length * 2));
                for (int k = 0; k < kSteps; k++) { double u = k / (double)kSteps, w = 1 - u; points.Add(crossing ? a * Math.Cos(u * Math.PI / 2) + d * Math.Sin(u * Math.PI / 2) : a * (w * w * w) + b * (3 * w * w * u) + c * (3 * w * u * u) + d * (u * u * u)); }
            }
            line = points.ToArray(); m_Way = new double[line.Length]; double from = l[0].Key, most = 0; for (int i = 0; i < line.Length; i++) { double w = Round(Math.Atan2(line[i].z, line[i].x) - from); if (w > 6.28 && i < kSteps) w = 0; m_Way[i] = most = Math.Max(most, w); }
            m_From = from;
        }
        private readonly double m_From;

        private static double Round(double a) { a %= 2 * Math.PI; return a < 0 ? a + 2 * Math.PI : a; }

        /// <summary>How far out the line lies in a direction.</summary>
        public double At(double way)
        {
            way = Round(way - m_From); int k = Array.BinarySearch(m_Way, way); if (k < 0) k = ~k; int i = Math.Max(0, k - 1), j = k % line.Length; double a = m_Way[i], b = k >= line.Length ? 2 * Math.PI : m_Way[j], part = b - a < 1e-9 ? 0 : (way - a) / (b - a);
            return line[i].Length * (1 - part) + line[j].Length * part;
        }
        /// <summary>The place on the line that lies so many metres beside a leg, to the right of it as seen from the middle, or to the left with a number below 0. Where the line is too narrow for that, it is straight beside the leg.</summary>
        public V Beside(double way, double aside)
        {
            V u = V.Along(way), right = new V(u.z, -u.x); V? best = null;
            for (int i = 0; i < line.Length; i++)
            {
                V a = line[i], b = line[(i + 1) % line.Length]; double p = a.Dot(right) - aside, q = b.Dot(right) - aside; if (p * q > 0 || Math.Abs(p - q) < 1e-9) continue;
                V at = a + (b - a) * (p / (p - q)); if (at.Dot(u) > 0 && (best == null || at.Dot(u) > best.Value.Dot(u))) best = at;
            }
            return best ?? u * At(way) + right * aside;
        }
        public bool Inside(V v) => v.Length <= At(Math.Atan2(v.z, v.x));

        /// <summary>The line that was asked for, or null when none was. A leg without a distance of its own counts with the longest one.</summary>
        internal static Lookout Of(Site site)
        {
            double all = site.limits.lookout; var own = site.given.Where(g => g.Key.StartsWith(kSet + "@", StringComparison.Ordinal) && g.Value[0] > 0).ToDictionary(g => g.Key.Substring(kSet.Length + 1), g => g.Value[0]);
            if (all <= 0 && own.Count == 0) return null; var legs = new List<KeyValuePair<double, double>>(); bool any = all > 0;
            // The recipes lay the second highway so that it runs to the right of the first, and a road so that it runs to its left, however they were given. The names of their ends go by that.
            V first = site.a == null ? new V(0, 1) : site.a.middle.At(300, out _) - site.a.middle.At(0, out _);
            Action<Track, string, int, bool> add = (t, name, side, there) =>
            {
                if (t == null) return; name = name.Replace(' ', '_');
                foreach (int end in new[] { -1, 1 })
                {
                    if (end < 0 ? t.first > -1 : t.Last < 1) continue; V v = t.At(end * 300, out _) - t.At(0, out _); if (v.Length < 1) continue;
                    double right = v.x * first.z - v.z * first.x; bool ahead = side == 0 ? end > 0 : right * side > 0;
                    double far = new[] { "", "_in", "_out" }.Select(part => own.TryGetValue(name + part + (ahead ? "_ahead" : "_behind"), out double x) ? x : 0).Max(); if (there) far = 0; else if (far > 0) any = true; // one that is there lies as it is, whatever the land does; between roundabouts a street has an in and an out part
                    legs.Add(new KeyValuePair<double, double>(Math.Atan2(v.z, v.x), far > 0 ? far : all > 0 ? all : kMost));
                }
            };
            add(site.a?.middle, "A", 0, site.a?.stays == true); add(site.b?.middle, "B", 1, site.b?.stays == true); if (!site.Star) add(site.road, "road", -1, site.road?.floor != null);
            foreach (var x in site.spokes) if (x.half == 0) { var t = x.highway?.middle ?? x.road; add(t, t.name, 0, x.highway?.stays == true || x.road?.floor != null); } // the halves of a road that runs through are ends of A and B
            return any ? new Lookout(legs) : null;
        }
    }
}
