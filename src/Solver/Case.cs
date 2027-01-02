using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace RampSolver
{
    /// <summary>
    /// One question to the solver as text, with everything it depends on: a failure in the game becomes a file that gives the same answer outside it.
    /// One thing on each line, a word and then its values.
    /// </summary>
    public static class Case
    {
        private const string kHead = "interchange case 1";
        /// <summary>The limits of a place, without the constants.</summary>
        private const BindingFlags kLimits = BindingFlags.Public | BindingFlags.Instance;

        /// <summary>type: the recipe that was asked for, or empty for all. The heights of the land are taken every cell metres around the crossing.</summary>
        public static string Write(Site site, string type, double cell = 25, double reach = 1000)
        {
            var b = new StringBuilder(kHead + "\n");
            Action<string> Line = s => b.Append(s).Append('\n');
            Line("type " + type);
            Line($"search {site.tries} {site.seed} {N(site.flow)} {N(site.size)} {N(site.height)}");
            foreach (var f in typeof(Limits).GetFields(kLimits).OrderBy(f => f.Name)) Line($"limit {f.Name} {N(f.GetValue(site.limits) is bool on ? on ? 1 : 0 : (double)f.GetValue(site.limits))}");
            if (site.tight) Line($"tight {(site.atOnce ? 2 : 1)} {string.Join(" ", site.set.OrderBy(x => x, StringComparer.Ordinal))}".TrimEnd());
            if (site.flipped) Line("flipped"); if (site.swapped != null) Line("swapped " + string.Join("|", site.swapped));
            foreach (var g in site.given) Line($"given {g.Key} {string.Join(" ", g.Value.Select(N))}");
            foreach (var h in new[] { site.a, site.b }) if (h != null) { Line($"highway {h.lanes} {N(h.gap)} {(h.loose ? 2 : h.stays ? 1 : 0)} {N(h.ahead)} {N(h.behind)}{(h.one > 0 ? $" {h.one} {N(h.oneAt)}{(h.oneBack != h.one ? $" {h.oneBack} {N(h.oneBackAt)}" : "")}" : "")}"); Put(h.middle, Line); if (h.whole != null) { var w = h.whole; Line($"whole {N(w.width)} {w.ahead} {w.back} {N(w.aheadAt)} {N(w.backAt)} {N(w.lane)} {(w.street ? 1 : 0)} {w.lanes} {N(w.gap)}"); } foreach (var s in h.stumps) { Line("stump " + string.Join(" ", new[] { s.at.x, s.at.z, s.heading, s.grade, s.right.x, s.right.z, s.rightY, s.left.x, s.left.z, s.leftY }.Select(N)) + " " + s.id + (s.One ? $" one {s.rightLanes} {s.leftLanes}" : s.rightInto > 0 ? $" two {s.rightInto} {s.leftInto}" : "")); if (s.leg != null) Line("stumpleg " + s.leg); } }
            if (site.road != null) { Line("road " + N(site.roadWidth) + (site.road.floor != null ? $" {N(site.road.begin)} {N(site.road.end)}" : "")); Put(site.road, Line); }
            foreach (var s in site.roadEnds) Line("roadend " + string.Join(" ", new[] { s.at.x, s.at.z, s.heading, s.grade, s.rightY }.Select(N)) + " " + s.id);
            foreach (var o in site.oldEnds) Line($"oldend {N(o.at.x)} {N(o.at.z)} {o.road}");
            foreach (var g in site.goals) Line($"goal {N(g.at.x)} {N(g.at.z)} {N(g.was)} {g.road}".TrimEnd());
            if (site.arms < 180) Line(FormattableString.Invariant($"arms {site.arms}")); foreach (var x in site.bends) { Line($"bent {x.road} {x.way}"); Put(x.line, Line); }
            foreach (var s in site.spokes) { var h = s.highway; Line(h == null ? $"spoke {s.half} road {N(s.roadWidth)}" : $"spoke {s.half} highway {h.lanes} {N(h.gap)} {(h.stays ? 1 : 0)}"); Put(h?.middle ?? s.road, Line); }
            foreach (var t in site.through) { Line("through"); Put(t, Line); }
            if (site.inside != null) Line($"inside {(site.mustStayInside ? 1 : 0)} {string.Join(" ", site.inside.Select(v => N(v.x) + " " + N(v.z)))}");
            var ground = site.real ?? site.land;
            if (ground != null)
            {
                int n = (int)(reach / cell); Line($"land {N(cell)} {n}");
                for (int z = -n; z <= n; z++) Line("row " + string.Join(" ", Enumerable.Range(-n, 2 * n + 1).Select(x => ground(new V(x * cell, z * cell)).ToString("0.0", CultureInfo.InvariantCulture))));
            }
            return b.ToString();
        }

        public static Site Read(string text, out string type)
        {
            var site = new Site(); type = ""; var r = new StringReader(text); string line; Action<Track> goes = null; double[][] rows = null; int row = 0;
            if (r.ReadLine() != kHead) throw new FormatException("not an interchange case");
            while ((line = r.ReadLine()) != null)
            {
                int cut = line.IndexOf(' '); string word = cut < 0 ? line : line.Substring(0, cut), rest = cut < 0 ? "" : line.Substring(cut + 1); var w = rest.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                switch (word)
                {
                    case "type": type = rest; break;
                    case "search": site.tries = int.Parse(w[0]); site.seed = int.Parse(w[1]); site.flow = D(w[2]); site.size = D(w[3]); site.height = D(w[4]); break;
                    case "limit": var f = typeof(Limits).GetField(w[0], kLimits); f?.SetValue(site.limits, f.FieldType == typeof(bool) ? D(w[1]) != 0 : (object)D(w[1])); break;
                    case "tight": site.tight = true; site.atOnce = w[0] == "2"; site.set = new HashSet<string>(w.Skip(1)); break;
                    case "flipped": site.flipped = true; break;
                    case "swapped": site.swapped = rest.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries); break;
                    case "given": site.given[w[0]] = w.Skip(1).Select(D).ToArray(); break;
                    case "highway": var h = new Highway { lanes = int.Parse(w[0]), gap = D(w[1]), stays = w[2] != "0", loose = w[2] == "2", ahead = w.Length > 3 ? D(w[3]) : 0, behind = w.Length > 4 ? D(w[4]) : 0, one = w.Length > 6 ? int.Parse(w[5]) : 0, oneAt = w.Length > 6 ? D(w[6]) : 0 }; h.oneBack = w.Length > 8 ? int.Parse(w[7]) : h.one; h.oneBackAt = w.Length > 8 ? D(w[8]) : h.oneAt; if (site.a == null) site.a = h; else site.b = h; goes = t => h.middle = t; break;
                    case "whole": (site.b ?? site.a).whole = new Whole { width = D(w[0]), ahead = int.Parse(w[1]), back = int.Parse(w[2]), aheadAt = D(w[3]), backAt = D(w[4]), lane = D(w[5]), street = w[6] == "1", lanes = int.Parse(w[7]), gap = D(w[8]) }; break;
                    case "stumpleg": site.a.stumps.Last().leg = rest; break;
                    case "stump": var v10 = w.Take(10).Select(D).ToArray(); (site.b ?? site.a).stumps.Add(new Stump { at = new V(v10[0], v10[1]), heading = v10[2], grade = v10[3], right = new V(v10[4], v10[5]), rightY = v10[6], left = new V(v10[7], v10[8]), leftY = v10[9], id = w.Length > 10 ? w[10] : "", rightLanes = w.Length > 13 && w[w.Length - 3] == "one" ? int.Parse(w[w.Length - 2]) : 0, leftLanes = w.Length > 13 && w[w.Length - 3] == "one" ? int.Parse(w[w.Length - 1]) : 0, rightInto = w.Length > 13 && w[w.Length - 3] == "two" ? int.Parse(w[w.Length - 2]) : 0, leftInto = w.Length > 13 && w[w.Length - 3] == "two" ? int.Parse(w[w.Length - 1]) : 0 }); break;
                    case "road": site.roadWidth = D(w[0]); goes = t => { site.road = t; if (w.Length < 3) return; t.floor = t.y.ToArray(); t.begin = D(w[1]); t.end = D(w[2]); }; break;
                    case "roadend": var v5 = w.Take(5).Select(D).ToArray(); V place = new V(v5[0], v5[1]); site.roadEnds.Add(new Stump { at = place, right = place, left = place, heading = v5[2], grade = v5[3], rightY = v5[4], leftY = v5[4], id = w.Length > 5 ? w[5] : "" }); break;
                    case "oldend": site.oldEnds.Add(new OldEnd { at = new V(D(w[0]), D(w[1])), road = w[2] }); break;
                    case "goal": site.goals.Add(new Goal { at = new V(D(w[0]), D(w[1])), was = D(w[2]), road = w.Length > 3 ? w[3] : null }); break;
                    case "arms": site.arms = D(w[0]); break;
                    case "bent": var side = new Bent { road = w[0], way = int.Parse(w[1]) }; site.bends.Add(side); goes = t => side.line = t; break;
                    case "spoke": var leg = new Spoke { half = int.Parse(w[0]) }; site.spokes.Add(leg); if (w[1] == "road") { leg.roadWidth = D(w[2]); goes = t => leg.road = t; } else { leg.highway = new Highway { lanes = int.Parse(w[2]), gap = D(w[3]), stays = w[4] == "1" }; goes = t => leg.highway.middle = t; } break;
                    case "through": goes = t => site.through.Add(t); break;
                    case "track": goes(Get(w, r.ReadLine(), r.ReadLine(), r.ReadLine())); break;
                    case "inside": site.mustStayInside = w[0] == "1"; site.inside = Enumerable.Range(0, (w.Length - 1) / 2).Select(i => new V(D(w[1 + 2 * i]), D(w[2 + 2 * i]))).ToArray(); break;
                    case "land": double cell = D(w[0]); int n = int.Parse(w[1]); rows = new double[2 * n + 1][]; var all = rows; site.land = v => Height(all, cell, n, v); break;
                    case "row": rows[row++] = w.Select(D).ToArray(); break;
                }
            }
            site.Raise(); return site;
        }

        private static double Height(double[][] rows, double cell, int n, V v)
        {
            double x = Math.Max(0, Math.Min(2 * n - 1e-6, v.x / cell + n)), z = Math.Max(0, Math.Min(2 * n - 1e-6, v.z / cell + n)); int i = (int)x, k = (int)z; x -= i; z -= k;
            return (rows[k][i] * (1 - x) + rows[k][i + 1] * x) * (1 - z) + (rows[k + 1][i] * (1 - x) + rows[k + 1][i + 1] * x) * z;
        }

        // A track is four lines: what it is, its places, its headings, and its heights or a dash.
        private static void Put(Track t, Action<string> line)
        {
            line($"track {t.kind} {N(t.width)} {t.lanes} {(t.twoWay ? 1 : 0)} {N(t.first)} {N(t.step)} {N(t.radius)} {(t.name ?? "").Replace(' ', '_')}{(t.keeps ? " keeps" : "")}");
            line(string.Join(" ", t.p.Select(v => N(v.x) + " " + N(v.z)))); line(string.Join(" ", t.heading.Select(N))); line(t.y == null ? "-" : string.Join(" ", t.y.Select(N)));
        }

        private static Track Get(string[] w, string places, string headings, string heights)
        {
            var p = places.Split(' ').Select(D).ToArray();
            return new Track { kind = (Kind)Enum.Parse(typeof(Kind), w[0]), width = D(w[1]), lanes = int.Parse(w[2]), twoWay = w[3] == "1", first = D(w[4]), step = D(w[5]), radius = D(w[6]), name = w[7].Replace('_', ' '), keeps = w.Length > 8,
                p = Enumerable.Range(0, p.Length / 2).Select(i => new V(p[2 * i], p[2 * i + 1])).ToArray(), heading = headings.Split(' ').Select(D).ToArray(), y = heights == "-" ? null : heights.Split(' ').Select(D).ToArray() };
        }

        private static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);
        private static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);
    }
}
