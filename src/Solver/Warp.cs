using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>One leg of a new road that is bent all along: which road (A, B or road), which way (1 ahead, -1 behind), and the middle line of that road with this leg bent. Its distances are those of the road as it is laid.</summary>
    public sealed class Bent
    {
        public string road; public int way; public Track line;
        /// <summary>For one that was pulled: where to, how long all ends were then, and in what shape. See Sides.For.</summary>
        internal V? to; internal double was, shape;
        /// <summary>Its road bends as a whole, also where the interchange is: see Warp.Whole.</summary>
        internal bool whole;
        internal Bent Mirrored() => new Bent { road = road, way = way, line = line.Mirrored(), whole = whole, to = to == null ? (V?)null : new V(-to.Value.x, to.Value.z), was = was, shape = shape };
    }

    /// <summary>
    /// Bends a leg with everything beside it. The recipes lay the interchange beside the road as if that leg was not bent, and then the ground under the leg bends with all that lies on it. So the ramps
    /// follow the road on their own side, every road still passes the same others, and hardly anything has to be searched anew. The other legs stay where they are.
    /// </summary>
    public sealed class Warp
    {
        private struct Leg { public Track from, to; public int way; public bool straight; }
        private readonly List<Leg> m_Legs = new List<Leg>();
        private readonly V m_At;

        /// <summary>From the next leg to this one, as parts of the angle between them: up to the first nothing goes along, and from the second on everything does.</summary>
        private const double kNone = 10 / 90.0, kAll = 70 / 90.0;
        /// <summary>A leg does not reach further than this to a side where the next one is far away.</summary>
        private const double kApart = 110 * Math.PI / 180;
        /// <summary>Up to so many metres beside a leg all turns with it, and from the second on it only moves.</summary>
        private const double kNear = 30, kFar = 400;
        /// <summary>Over so many metres of a ramp what the ground adds to its bends is spread: usually the first, and the others only where nothing fits with that.</summary>
        private static readonly double[] s_Soft = { 80, 50, 120 };
        internal static readonly int kWays = s_Soft.Length + 1;
        private double m_Soft;

        /// <summary>Null when no leg of a place is bent. Each plan needs its own.</summary>
        internal static Warp Of(Site site) => site.bends.Count == 0 || site.Star ? null : new Warp(site);

        private Warp(Site site)
        {
            m_At = Lines(site).First().Value.At(0, out _);
            foreach (var x in Lines(site)) foreach (int way in new[] { 1, -1 }) if (way < 0 || x.Key != "B" || !site.ends) { var line = Of(site, x.Key, way, out int on); m_Legs.Add(new Leg { from = line, way = on, to = Same(line, site.bends.FirstOrDefault(b => b.road == x.Key && b.way == way)?.line), straight = line.radius > 1e6 }); }
        }

        /// <summary>The bent line in the direction of the other one: in a mirror (where traffic keeps left) the arms of a Y are laid the other way round.</summary>
        private static Track Same(Track line, Track bent)
        {
            if (bent == null) return null; line.At(0, out double h); bent.At(0, out double was); if (Math.Abs(Track.Wrap(was - h)) > Math.PI / 2) { bent = Ends.Turned(bent); bent.At(0, out was); }
            double whole = 2 * Math.PI * Math.Round((was - h) / (2 * Math.PI)); if (whole != 0) { bent = bent.Part(bent.first, bent.Last); bent.heading = bent.heading.Select(x => x - whole).ToArray(); } return bent;
        }

        /// <summary>The line of a leg as the recipes lay it, and which way it goes out along that line. The arms of a Y lie closer together than their road.</summary>
        private static Track Of(Site site, string road, int way, out int on) { on = way; return road == "A" && site.arms < 180 ? Ends.OneSide(site, way, out on) : Lines(site).First(x => x.Key == road).Value; }

        private static IEnumerable<KeyValuePair<string, Track>> Lines(Site site) => new[] { new KeyValuePair<string, Track>("A", site.a?.middle), new KeyValuePair<string, Track>("B", site.b?.middle), new KeyValuePair<string, Track>("road", site.road) }.Where(x => x.Value != null);

        /// <summary>The same place with the street bent from the start, or with all roads: what the recipes lay then lies beside the bent road by itself. Without any it is the place itself.</summary>
        internal static Site Laid(Site site, bool all = false)
        {
            if (!site.bends.Any(b => all || b.road == "road")) return site; var r = site.Copy(); r.bends = all ? new List<Bent>() : site.bends.Where(b => b.road != "road").ToList(); Func<string, Track, Track> line = (road, was) => { foreach (var b in site.bends.Where(x => x.road == road)) was = Joined(was, b.line, b.way); return was; };
            r.road = line("road", site.road); if (all) { if (site.arms == 180) r.a = Like(site.a, line("A", site.a?.middle)); r.b = Like(site.b, line("B", site.b?.middle)); } return r;
        }
        private static Highway Like(Highway h, Track middle)
        {
            if (h == null || h.middle == middle) return h; var r = new Highway { middle = middle, lanes = h.lanes, gap = h.gap, ahead = h.ahead, behind = h.behind, keepAhead = h.keepAhead, keepBehind = h.keepBehind, one = h.one, oneAt = h.oneAt, oneBack = h.oneBack, oneBackAt = h.oneBackAt, whole = h.whole, stays = h.stays, loose = h.loose, there = h.there }; r.stumps.AddRange(h.stumps); return r;
        }
        /// <summary>A road with one of its sides from another line. Both have the same steps.</summary>
        private static Track Joined(Track was, Track line, int way)
        {
            int zero = was.Index(0), on = line.Index(0); var p = way > 0 ? was.p.Take(zero).Concat(line.p.Skip(on)) : line.p.Take(on).Concat(was.p.Skip(zero)); var h = way > 0 ? was.heading.Take(zero).Concat(line.heading.Skip(on)) : line.heading.Take(on).Concat(was.heading.Skip(zero));
            return new Track { name = was.name, kind = was.kind, step = was.step, first = way > 0 ? was.first : line.first, lanes = was.lanes, width = was.width, twoWay = was.twoWay, keeps = true, p = p.ToArray(), heading = h.ToArray(), radius = Math.Min(was.radius, line.radius) };
        }

        // ---- where things lie then ----

        private static double Smooth(double x) { x = Math.Max(0, Math.Min(1, x)); return x * x * x * (x * (6 * x - 15) + 10); }

        /// <summary>Where a place lies then.</summary>
        internal V To(V q)
        {
            V v = q - m_At; double far = v.Length; if (far < 1) return q; double here = Math.Atan2(v.z, v.x); V r = q;
            for (int k = 0; k < m_Legs.Count; k++)
            {
                var l = m_Legs[k]; if (l.to == null) continue; double way = Way(l, far), off = Track.Wrap(here - way), next = kApart; if (Math.Abs(off) >= kApart) continue;
                for (int i = 0; i < m_Legs.Count; i++) if (i != k) { double a = Track.Wrap(Way(m_Legs[i], far) - way); if (off < 0) a = -a; if (a < 0) a += 2 * Math.PI; next = Math.Min(next, a); }
                double w = Smooth((1 - Math.Abs(off) / next - kNone) / (kAll - kNone)); if (w <= 0) continue;
                double s = l.straight ? v.Dot(V.Along(l.from.heading[0])) : l.from.Nearest(q); if (s * l.way <= 0) continue;
                V a0 = l.from.At(s, out double h), b0 = l.to.At(s, out double turned); double x = (q - a0).Dot(V.Right(h)), g = Math.Max(0, Math.Min(1, (Math.Abs(x) - kNear) / (kFar - kNear))); turned = (turned - h) * (1 - g * g * (3 - 2 * g));
                r += (b0 - a0 + (V.Right(h + turned) - V.Right(h)) * x) * w;
            }
            return r;
        }
        /// <summary>Where a leg goes then that is laid in this direction from the crossing: see Leg.</summary>
        internal V Way(V way) { V v = To(m_At + way * RampSolver.Leg.kFar) - m_At; return v * (1 / Math.Max(1e-6, v.Length)); }
        /// <summary>The direction in which a leg lies so far from the crossing.</summary>
        private double Way(Leg l, double far) { if (l.straight) return l.from.heading[0] + (l.way < 0 ? Math.PI : 0); V d = l.from.At(l.way * far, out _) - m_At; return Math.Atan2(d.z, d.x); }
        private double Head(V q, double h) { V d = V.Along(h) * 0.5, v = To(q + d) - To(q - d); return h + Track.Wrap(Math.Atan2(v.z, v.x) - h); }

        /// <summary>Bends a road, and gives where its distances are then.</summary>
        private Func<double, double> Bend(Track t)
        {
            int n = t.Count; var p = new V[n]; double most = 0; for (int i = 0; i < n; i++) { p[i] = To(t.p[i]); most = Math.Max(most, (p[i] - t.p[i]).Length); } if (most < 1e-6 || t.floor != null) return s => s;
            var h = new double[n]; var far = new double[n]; for (int i = 0; i < n; i++) { h[i] = Head(t.p[i], t.heading[i]); if (i > 0) { far[i] = far[i - 1] + (p[i] - p[i - 1]).Length; h[i] = h[i - 1] + Track.Wrap(h[i] - h[i - 1]); } }
            if (t.kind == Kind.Ramp) Fair(t, p, h, far);
            double first = t.first, step = t.step; Func<double, double> at = s => { double f = Math.Max(0, Math.Min(n - 1.000001, (s - first) / step)); int i = (int)f; double past = s < first ? s - first : s > first + step * (n - 1) ? s - first - step * (n - 1) : 0; return far[i] + (far[i + 1] - far[i]) * (f - i) + past; };
            double zero = t.kind == Kind.Ramp ? -first : at(0), all = far[n - 1]; int m = Math.Max(4, (int)Math.Round(all / step)); t.step = all / m; var q = new V[m + 1]; var g = new double[m + 1];
            for (int i = 0, k = 0; i <= m; i++) { double s = Math.Min(all, i * t.step); while (k < n - 2 && far[k + 1] < s) k++; double f = Math.Min(1, (s - far[k]) / Math.Max(1e-9, far[k + 1] - far[k])); q[i] = p[k] * (1 - f) + p[k + 1] * f; g[i] = h[k] * (1 - f) + h[k + 1] * f; }
            t.p = q; t.heading = g; t.first = -zero; t.without = null; t.y = null; t.radius = Measured(t); return s => at(s) - zero;
        }
        /// <summary>The tightest bend of a finished line, over some places, as their distance is rounded.</summary>
        private static double Measured(Track t) { double r = 1e9; var g = t.heading; for (int i = 3; i < g.Length - 3; i++) r = Math.Min(r, 4 * t.step / Math.Max(1e-9, Math.Abs(g[i + 2] - g[i - 2]))); return r; }
        /// <summary>A ramp keeps its own bends, and what the land under it adds to them comes gradually: how far it turns and stretches at each place is spread over the places around it. Its ends stay.</summary>
        private void Fair(Track t, V[] p, double[] h, double[] far)
        {
            int n = t.Count, wide = (int)Math.Ceiling(3 * m_Soft / t.step); var dh = new double[n]; var dl = new double[n]; double turns = 2 * Math.PI * Math.Round((h[0] - t.heading[0]) / (2 * Math.PI));
            for (int i = 0; i < n; i++) { dh[i] = h[i] - t.heading[i] - turns; dl[i] = Math.Log((far[Math.Min(n - 1, i + 1)] - far[Math.Max(0, i - 1)]) / (t.step * (Math.Min(n - 1, i + 1) - Math.Max(0, i - 1)))); }
            if (dh.Max(x => Math.Abs(x)) < 1e-4 && dl.Max(x => Math.Abs(x)) < 1e-4) return;
            var sh = new double[n]; var sl = new double[n]; for (int i = 0; i < n; i++)
            {
                double soft = Math.Min(m_Soft, Math.Min(i, n - 1 - i) * t.step / 2.5) / t.step; if (soft < 0.3) { sh[i] = dh[i]; sl[i] = dl[i]; continue; } double a = 0, b = 0, c = 0; for (int j = Math.Max(0, i - wide); j <= Math.Min(n - 1, i + wide); j++) { double x = (j - i) / soft, g = Math.Exp(-x * x / 2); a += g * dh[j]; b += g * dl[j]; c += g; } sh[i] = a / c; sl[i] = b / c;
            }
            var q = new V[n]; q[0] = p[0]; var s = new double[n]; for (int i = 1; i < n; i++) { double l = t.step * Math.Exp((sl[i] + sl[i - 1]) / 2), e = (t.heading[i] + sh[i] + t.heading[i - 1] + sh[i - 1]) / 2; q[i] = q[i - 1] + V.Along(e) * l; s[i] = s[i - 1] + l; }
            V off = p[n - 1] - q[n - 1]; for (int i = 1; i < n; i++) { double u = s[i] / s[n - 1]; q[i] += off * (u * u * u * (u * (6 * u - 15) + 10)); }
            for (int i = 1; i < n; i++) { p[i] = q[i]; far[i] = far[i - 1] + (q[i] - q[i - 1]).Length; } for (int i = 1; i < n - 1; i++) { V d = q[i + 1] - q[i - 1]; h[i] = h[i - 1] + Track.Wrap(Math.Atan2(d.z, d.x) - h[i - 1]); } h[n - 1] = h[n - 2] + Track.Wrap(h[n - 1] - h[n - 2]);
        }

        /// <summary>Bends a plan that is laid, before it has heights. Null, or which ramp gets too tight for traffic.</summary>
        internal string Bend(Plan plan)
        {
            m_Soft = s_Soft[Math.Min(plan.bends, s_Soft.Length - 1)]; var to = new Dictionary<Track, Func<double, double>>(); var least = new Dictionary<Track, double>(); var were = new Dictionary<Track, V[]>(); foreach (var t in plan.tracks) if (t.kind != Kind.Fixed)
            {
                if (t.kind == Kind.Ramp) were[t] = t.p; if (t.kind == Kind.Ramp) { double had = Measured(t), limit = Math.Abs(t.heading[t.Count - 1] - t.heading[0]) > kLoop ? plan.limits.loop : plan.limits.ramp; least[t] = (had < limit * kTight ? Math.Max(Math.Min(had, kTurn), had * kTurned) : Math.Min(had, limit)) * kTight; } to[t] = Bend(t);
            }
            foreach (var m in plan.mouths) if (to.TryGetValue(m.host, out var at)) m.station = at(m.station); foreach (var j in plan.joints) j.at = To(j.at);
            for (int i = 0; i < plan.legs.Count; i++) { var h = plan.legs[i]; var t = h.middle.Part(h.middle.first, h.middle.Last); Bend(t); plan.legs[i] = Like(h, t); }
            for (int i = 0; i < plan.lights.Count; i++) plan.lights[i] = To(plan.lights[i]); foreach (var b in plan.bans) { if (b.heading != null) b.heading = Head(b.at, b.heading.Value); b.at = To(b.at); }
            foreach (var d in plan.pulled.Values) { double h = Math.Atan2(d.ahead.z, d.ahead.x); d.ahead = V.Along(Head(d.place, h)); d.place = To(d.place); d.before = d.before.Select(To).ToArray(); }
            foreach (var x in least) if (x.Key.radius < x.Value && !Longer(plan, x.Key, x.Value)) return FormattableString.Invariant($"{x.Key.name} {kSaid} {x.Key.radius:0} m where the road bends, and needs {x.Value:0.0} m");
            foreach (var x in were) if (Crosses(x.Key.p, x.Key.step) && !Crosses(x.Value, x.Key.step)) return $"{x.Key.name} crosses itself where the road bends"; return null;
        }
        /// <summary>Whether a ramp crosses itself. One arm of a Y that was pulled over the other made a loop of the ramp between them, at one level or nearly.</summary>
        private static bool Crosses(V[] p, double step)
        {
            int by = Math.Max(1, (int)(10 / step)); var q = Enumerable.Range(0, (p.Length - 1) / by + 1).Select(i => p[i * by]).ToArray();
            for (int i = 0; i + 1 < q.Length; i++) for (int j = i + 2; j + 1 < q.Length; j++)
            {
                V a = q[i + 1] - q[i], b = q[j + 1] - q[j], c = q[j] - q[i]; double turn = a.Cross(b); if (Math.Abs(turn) < 1e-9) continue; double u = c.Cross(b) / turn, v = c.Cross(a) / turn; if (u >= 0 && u <= 1 && v >= 0 && v <= 1) return true;
            }
            return false;
        }
        /// <summary>The tightest bend over 20 m that a highway or street may have on its finished line where legs were bent. For a highway it is the least that bend_radius takes; a street may bend to 80 m, and a direction of its own lies 15 m further inside.</summary>
        private const double kSharp = 150, kSharpRoad = 65;
        /// <summary>
        /// Whether a highway or street of a plan with bent legs bends too tightly, measured on its line and not on the sizes asked for. R, 28 December 2026: "If it can't well then the bend can't be made as it would be unsafe to build that way".
        /// Two legs that come round towards each other bend the ground between them within a few metres, and a road there got a hook or a kink (a Diamond with a bent street and highway). What a type bends by itself
        /// comes on top of that, as where the directions of a diverging diamond cross over, and nothing is said of roads that lie there already. built: only as far as it will be built, or else all of the line. Null, or which road.
        /// </summary>
        internal static string Sharp(Plan plan, bool built)
        {
            foreach (var t in plan.tracks) if (Watched(t))
            {
                int from = 0, to = t.Count - 1; if (built) { var part = plan.Stretch(t); if (part == null) continue; from = t.Index(part[0]); to = t.Index(part[1]); }
                double least = t.kind == Kind.Main ? kSharp : kSharpRoad; if (t.name != "road" && plan.unbent.TryGetValue(t.name, out double had)) least = 1 / (1 / least + 1 / had);
                double is1 = Tightest(t, from, to); if (is1 < least) return FormattableString.Invariant($"{t.name} {kSaid} {is1:0} m where the road bends");
            }
            return Over(plan, built);
        }
        /// <summary>
        /// Whether two directions of highways cross where they didn't before the legs were bent. One arm of a Y was pulled over the other: with bridges of 11 to 32 m it could be built, and it was shown as good (29 December 2026).
        /// </summary>
        private static string Over(Plan plan, bool built)
        {
            var main = plan.tracks.Where(t => t.kind == Kind.Main && t.floor == null && t.Count > 2).ToList(); var lines = new Dictionary<Track, V[]>();
            foreach (var t in main) { int from = 0, to = t.Count - 1; if (built) { var part = plan.Stretch(t); if (part == null) continue; from = t.Index(part[0]); to = t.Index(part[1]); } lines[t] = Rough(t, from, to); }
            for (int i = 0; i < main.Count; i++) for (int j = i + 1; j < main.Count; j++)
            {
                Track a = main[i], b = main[j]; if (!lines.TryGetValue(a, out var p) || !lines.TryGetValue(b, out var q)) continue; plan.over.TryGetValue(a.name + " " + b.name, out int had);
                if (Meets(p, q) > had) return $"{a.name} crosses {b.name} {kOver}";
            }
            return null;
        }
        /// <summary>A line in steps of about 20 m, to look for crossings.</summary>
        private static V[] Rough(Track t, int from, int to)
        {
            from = Math.Max(0, from); to = Math.Min(t.Count - 1, to); int by = Math.Max(1, (int)(20 / t.step)); var r = new List<V>(); for (int i = from; i < to; i += by) r.Add(t.p[i]); if (to >= from) r.Add(t.p[to]); return r.ToArray();
        }
        /// <summary>How often two lines cross.</summary>
        private static int Meets(V[] p, V[] q)
        {
            int n = 0; for (int i = 0; i + 1 < p.Length; i++) for (int j = 0; j + 1 < q.Length; j++)
            {
                V a = p[i + 1] - p[i], b = q[j + 1] - q[j], c = q[j] - p[i]; double turn = a.Cross(b); if (Math.Abs(turn) < 1e-9) continue; double u = c.Cross(b) / turn, v = c.Cross(a) / turn; if (u >= 0 && u < 1 && v >= 0 && v < 1) n++;
            }
            return n;
        }
        /// <summary>Keeps how each highway and street of a plan bends before its legs are bent, for Sharp. A street that was laid bent from the start has that bend in it already.</summary>
        internal static void Measure(Plan plan)
        {
            foreach (var t in plan.tracks) if (Watched(t)) plan.unbent[t.name] = Tightest(t, 0, t.Count - 1);
            var main = plan.tracks.Where(t => t.kind == Kind.Main && t.floor == null && t.Count > 2).ToList(); var lines = main.Select(t => Rough(t, 0, t.Count - 1)).ToList();
            for (int i = 0; i < main.Count; i++) for (int j = i + 1; j < main.Count; j++) { int n = Meets(lines[i], lines[j]); if (n > 0) plan.over[main[i].name + " " + main[j].name] = n; }
        }
        private static bool Watched(Track t) => (t.kind == Kind.Main || t.kind == Kind.Road) && t.floor == null && t.Count > 2;
        /// <summary>The tightest bend of a line between two of its points, each measured over 20 m: a corner of a few metres doesn't hide in it, and what is rounded in the points doesn't count.</summary>
        private static double Tightest(Track t, int from, int to)
        {
            int n = Math.Max(1, (int)Math.Round(10 / t.step)); double most = 0;
            for (int i = Math.Max(0, from); i + 2 * n <= Math.Min(to, t.Count - 1); i++) { V a = t.p[i + n] - t.p[i], b = t.p[i + 2 * n] - t.p[i + n]; most = Math.Max(most, Math.Abs(Math.Atan2(a.Cross(b), a.Dot(b)))); }
            return most < 1e-6 ? 1e6 : n * t.step / most;
        }

        /// <summary>What Over says after the names of the two roads.</summary>
        public const string kOver = "because the highway bends";
        /// <summary>What such a reason says after the name of the ramp.</summary>
        public const string kSaid = "gets a bend of";
        /// <summary>The bends of a finished line are measured, so they may miss the limit by this part. A ramp that turns further than this is a loop.</summary>
        private const double kTight = 0.97, kLoop = 3.5;
        /// <summary>A bend below the limit for ramps is a turn at a street, as at a single point, and those may get tighter by this part, but not below so many metres. Held at just what they were, nothing at all could bend beside them.</summary>
        private const double kTurned = 0.75, kTurn = 30;

        // ---- ramps that got too tight ----

        /// <summary>So far the joint of such a ramp goes out along its highway at most, and so far from its line it may lie without that.</summary>
        private const double kOut = 240, kAside = 12;
        /// <summary>The first and last metres of a ramp stay as they are.</summary>
        private const double kJoint = 30;

        /// <summary>
        /// Gives a ramp the bends that it needs: where it is too tight it takes the least one, and what that lacks comes from the rest of it. Where that is not enough its joint goes further out on the highway, so the
        /// ramp gets longer (R, 28 December 2026). False when that does not help either.
        /// </summary>
        private bool Longer(Plan plan, Track t, double least)
        {
            // Where other ramps leave or join it, it stays up to there.
            int head = 0, tail = 0; foreach (var m in plan.mouths) if (m.host == t) { int i = t.Index(m.station), more = (int)Math.Ceiling(kJoint / t.step); if (i < t.Count / 2) head = Math.Max(head, i + more); else tail = Math.Max(tail, t.Count - 1 - i + more); }
            Mouth a = plan.Out(t), b = plan.In(t); if (Safe(Wider(t, least, null, false, 0, head, tail), least) is Track now) { Take(plan, t, now); return true; }
            foreach (var m in new[] { a, b }.Where(m => m != null && (m == a ? head : tail) == 0 && m.host.kind == Kind.Main && m.side != Side.On && m.mate == null).OrderByDescending(m => m_Legs.Any(l => l.to != null && l.from.name == m.host.name.Substring(0, 1)) ? 1 : 0).ThenByDescending(m => Math.Abs(m.station)))
            {
                int way = Math.Sign(m.station), end = m == a ? 0 : t.Count - 1; V p = t.p[end]; double h = t.heading[end]; V on = m.host.At(m.station, out double g); double along = (p - on).Dot(V.Along(g)), side = (p - on).Dot(V.Right(g));
                Func<double, Track> at = d => { V q = m.host.At(m.station + way * d, out double k); return Safe(Wider(t, least, new KeyValuePair<V, double>(q + V.Along(k) * along + V.Right(k) * side, h + Track.Wrap(k - g)), m == a, d, head, tail), least); };
                double lo = 0, hi = 15; Track good = null; for (; hi <= kOut && good == null; hi *= 2) { good = at(hi); if (good != null) break; lo = hi; } if (good == null) continue;
                for (int i = 0; i < 7; i++) { double d = (lo + hi) / 2; var x = at(d); if (x == null) lo = d; else { hi = d; good = x; } } m.station += way * hi; Take(plan, t, good); return true;
            }
            return false;
        }
        /// <summary>The first and last metres of a ramp keep the bend that its joint gives them, so a corner can be left there: 17 m where a bent Dogbone's ramp left the neck. It was shown as fitting, and couldn't be built.</summary>
        private static Track Safe(Track now, double least) => now == null || Measured(now) < Math.Min(least, Limits.kTightest) ? null : now;
        private static void Take(Plan plan, Track t, Track now) { t.p = now.p; t.heading = now.heading; t.step = now.step; t.first = now.first; t.radius = Measured(now); plan.Join(t); }

        /// <summary>The same ramp with no bend tighter than allowed, or null when it would have to leave its line for that. end: where one of its ends goes, the first one or the last.</summary>
        private static Track Wider(Track t, double least, KeyValuePair<V, double>? end, bool first, double gone, int head, int tail)
        {
            int n = t.Count; if (n < 12) return null; V[] line = first ? t.p.Reverse().ToArray() : t.p; double half = first ? Math.PI : 0; V goal = end?.Key ?? line[n - 1]; double last = Math.Atan2(line[n - 1].z - line[n - 2].z, line[n - 1].x - line[n - 2].x); if (end != null) last += end.Value.Value - t.heading[first ? 0 : n - 1];
            var h = new double[n - 1]; for (int i = 0; i < n - 1; i++) { V d = line[i + 1] - line[i]; h[i] = Math.Atan2(d.z, d.x); if (i > 0) h[i] = h[i - 1] + Track.Wrap(h[i] - h[i - 1]); } last = h[n - 2] + Track.Wrap(last - h[n - 2]);
            double step = t.step, begin = h[0]; var bend = new double[n - 1]; for (int i = 1; i < n - 1; i++) bend[i] = (h[i] - h[i - 1]) / step; int keep = Math.Min(n / 5, (int)Math.Ceiling(kJoint / step)), begins = Math.Max(keep, first ? tail : head), ends = n - Math.Max(keep, first ? head : tail); if (ends - begins < 8) return null; double most = 1 / (least * 1.015); var p = new V[n]; var part = new double[n - 1];
            for (int round = 0; round < 80; round++)
            {
                bool over = false; for (int i = begins; i < ends; i++) if (Math.Abs(bend[i]) > most) { over |= Math.Abs(bend[i]) > most * 1.002; bend[i] = Math.Sign(bend[i]) * most; }
                p[0] = line[0]; double a = begin; for (int i = 0; i < n - 1; i++) { a += bend[i] * step; h[i] = a; p[i + 1] = p[i] + V.Along(a) * step; } V miss = goal - p[n - 1]; double turn = last - a;
                if (!over && miss.Length < 0.05 && Math.Abs(turn) < 5e-4)
                {
                    for (int i = 0; i < n; i++) { double far = 1e9; for (int k = 0; k < n; k++) far = Math.Min(far, (p[i] - line[k]).Length); double free = kAside + gone; if (far > free) return null; }
                    var r = new Track { name = t.name, kind = t.kind, step = step, p = p, heading = new double[n], first = t.first }; for (int i = 0; i < n; i++) r.heading[i] = i == 0 ? h[0] : i == n - 1 ? h[n - 2] : (h[i - 1] + h[i]) / 2; if (first) { Array.Reverse(r.p); Array.Reverse(r.heading); } double was = t.heading[first ? n - 1 : 0], on = r.heading[first ? n - 1 : 0] + half, all = 2 * Math.PI * Math.Round((was - on) / (2 * Math.PI));
                    for (int i = 0; i < n; i++) r.heading[i] += half + all; if (first) r.first = t.first; return r;
                }
                // The least change of all bends, and of the length, that brings its end to where it has to be. Where it is as tight as allowed nothing changes.
                double s00 = 0, s01 = 0, s02 = 0, s11 = 0, s12 = 0, s22 = 0; V to = p[n - 1]; for (int i = begins; i < ends; i++) { double w = part[i] = Math.Max(0, 1 - Math.Abs(bend[i]) / most) + 0.01, x = -(to.z - p[i].z), z = to.x - p[i].x; w *= step * step; s00 += w; s01 += w * x; s02 += w * z; s11 += w * x * x; s12 += w * x * z; s22 += w * z * z; }
                V run = to - p[0]; const double kLength = 4; s11 += kLength * run.x * run.x; s12 += kLength * run.x * run.z; s22 += kLength * run.z * run.z;
                double c00 = s11 * s22 - s12 * s12, c01 = s02 * s12 - s01 * s22, c02 = s01 * s12 - s02 * s11, det = s00 * c00 + s01 * c01 + s02 * c02; if (Math.Abs(det) < 1e-12) return null; double c11 = s00 * s22 - s02 * s02, c12 = s01 * s02 - s00 * s12, c22 = s00 * s11 - s01 * s01, much = Math.Min(1, 30 / Math.Max(1, miss.Length));
                turn *= much; miss = miss * much; double l0 = (c00 * turn + c01 * miss.x + c02 * miss.z) / det, l1 = (c01 * turn + c11 * miss.x + c12 * miss.z) / det, l2 = (c02 * turn + c12 * miss.x + c22 * miss.z) / det;
                for (int i = begins; i < ends; i++) bend[i] += part[i] * step * (l0 - l1 * (to.z - p[i].z) + l2 * (to.x - p[i].x)); step *= 1 + Math.Max(-0.1, Math.Min(0.1, kLength * (l1 * run.x + l2 * run.z))); if (step < 0.5 * t.step || step > 2 * t.step) return null;
            }
            return null;
        }

        // ---- the leg itself ----

        /// <summary>A pull is an S up to the first angle, and past the second one it is one curve, seen from the crossing: a road pulled aside by 0.28 and by 0.63 of its length.</summary>
        private const double kS = 0.286, kCurve = 0.80, kMost = 1.2;
        /// <summary>The bends that a highway and a normal road should keep, and the tightest ones.</summary>
        private const double kWide = 300, kWideRoad = 120, kLeast = 250, kLeastRoad = 80;
        private const double kStep = 5, kOn = 700, kPast = 20;

        /// <summary>How far a leg has turned at a part of its length, for an S that ends as it began: it leaves the crossing late, where the loops are over. The most is 1.</summary>
        private static double S(double u) => u * u * u * (1 - u) * (1 - u) / 0.03456;
        /// <summary>The same for one curve that begins gradually. At the end it is 1.</summary>
        private static double Curve(double u) => u < kEase ? u * u / (2 * kEase) / (1 - kEase / 2) : (u - kEase / 2) / (1 - kEase / 2);
        /// <summary>And for one that runs into a road that is there: it ends as gradually as it begins, so that nothing jerks where that road goes on straight.</summary>
        private static double Into(double u, double ease) { double all = 1 - (kEase + ease) / 2; return u > 1 - ease ? 1 - (1 - u) * (1 - u) / (2 * ease) / all : (u < kEase ? u * u / (2 * kEase) : u - kEase / 2) / all; }
        /// <summary>The part of a curve in which it gets from straight to its full bend.</summary>
        private const double kEase = 0.2;
        /// <summary>The same for the end that runs into another road, the most first. A curve that would be too tight with that gets less.</summary>
        private static readonly double[] s_Ease = { kEase, kEase / 2, 0 };

        /// <summary>A leg that turns to the right by s times an S and c times a curve, over so many metres. into: the part in which it gets straight again before a road that is there, or null where it runs into none.</summary>
        private struct Shape { public double s, c, length; public double? into; public double Turn(double u) => s * S(u) + c * (into != null ? Into(u, into.Value) : Curve(u)); }
        private readonly struct Road
        {
            private readonly Track m_Line; private readonly int m_Way;
            public Road(Track line, int way) { m_Line = line; m_Way = way; }
            public double Heading(double s) { m_Line.At(m_Way * s, out double h); return m_Way > 0 ? h : h + Math.PI; }
            public V At(double s) => m_Line.At(m_Way * s, out _);
            private const int kParts = 80;
            public V End(Shape l) { double x = 0, z = 0, d = l.length / kParts; for (int i = 0; i < kParts; i++) { double u = (i + 0.5) / kParts, h = Heading(u * l.length) - l.Turn(u); x += Math.Cos(h) * d; z += Math.Sin(h) * d; } return At(0) + new V(x, z); }
            public double Tightest(Shape l) { double most = 1e-9, was = Heading(0); for (int i = 1; i <= kParts; i++) { double u = (double)i / kParts, h = Heading(u * l.length) - l.Turn(u); most = Math.Max(most, Math.Abs(h - was)); was = h; } return l.length / kParts / most; }
        }

        /// <summary>The leg that ends at a place. on: how it goes on there, or else clean says how much of one curve it is. Null when there is none.</summary>
        private static Shape? Fit(Road r, V to, double clean, double? on, double ease = 0)
        {
            V v = to - r.At(0); double far = v.Length, off = Track.Wrap(r.Heading(0) - Math.Atan2(v.z, v.x)); if (far < 50) return null;
            Func<double, double, Shape> of = (a, l) => on == null ? new Shape { s = a * (1 - clean), c = a * clean, length = l } : new Shape { s = a, c = Track.Wrap(r.Heading(l) - on.Value), length = l, into = ease };
            double x = off * 2, y = far; for (int n = 0; n < 25; n++)
            {
                V miss = r.End(of(x, y)) - to; if (miss.Length < 0.02) return of(x, y); V dx = (r.End(of(x + 1e-4, y)) - to - miss) * 1e4, dy = (r.End(of(x, y + 0.1)) - to - miss) * 10; double det = dx.Cross(dy); if (Math.Abs(det) < 1e-6) return null;
                double a = -miss.Cross(dy) / det, b = -dx.Cross(miss) / det, part = Math.Min(1, Math.Min(0.5 / Math.Max(1e-9, Math.Abs(a)), 0.3 * far / Math.Max(1e-9, Math.Abs(b)))); x += a * part; y += b * part; if (y < 40 || y > 4 * far || Math.Abs(x) > 4) return null;
            }
            return null;
        }

        /// <summary>The leg for a pull. shape: see Settings.kBentShape. As much of an S as it asks for, and less where the road would bend too tightly. Where even one curve would, it goes as near to the place as it can.</summary>
        private static Shape? Pulled(Road r, V to, bool road, double shape)
        {
            V at = r.At(0), v = to - at; double far = v.Length, wide = road ? kWideRoad : kWide, least = road ? kLeastRoad : kLeast; V line = r.At(far) - at; double from = Math.Atan2(line.z, line.x), off = Track.Wrap(Math.Atan2(v.z, v.x) - from); off = Math.Max(-kMost, Math.Min(kMost, off));
            Func<double, Shape?> one = part => Fit(r, at + V.Along(from + off * part) * far, 1, null); var last = one(1);
            if (last == null || r.Tightest(last.Value) < least) { double lo = 0, hi = 1; for (int i = 0; i < 10; i++) { double m = (lo + hi) / 2; var x = one(m); if (x == null || r.Tightest(x.Value) < least) hi = m; else { lo = m; last = x; } } off *= lo; if (lo == 0) return null; }
            double clean = (Math.Abs(off) - kS) / (kCurve - kS); clean = Math.Max(0, Math.Min(1, clean)); clean = shape == Settings.kCurve ? 1 : shape == Settings.kDouble ? 0 : clean * clean * (3 - 2 * clean); to = at + V.Along(from + off) * far; var s = Fit(r, to, clean, null); if (s != null && r.Tightest(s.Value) >= wide) return s;
            double a = clean, b = 1; for (int i = 0; i < 8; i++) { double m = (a + b) / 2; var x = Fit(r, to, m, null); if (x != null && r.Tightest(x.Value) >= wide) { b = m; last = x; } else a = m; } return last;
        }

        /// <summary>By how much a leg may point back at its end before the rest behind it turns away, and how many metres later that begins.</summary>
        private const double kAway = 0.3, kAfter = 25;

        /// <summary>The road with that leg, and straight on behind it.</summary>
        private static Track Line(Track was, int way, Shape l, double on, bool road)
        {
            var r = new Road(was, way); double end = l.length + on, last = r.Heading(l.length) - l.c; int more = (int)Math.Floor(end / was.step + 1e-6), zero = was.Index(0); const int kFine = 5; var p = new V[more + 1]; var h = new double[more + 1]; V q = r.At(0); double d = was.step / kFine;
            // A leg that turned far would come back to the interchange behind its end, and cross what it has no business with. So the rest, which is hardly ever built, turns away from there.
            V tip = r.End(l) - r.At(0); double back = Track.Wrap(last - Math.Atan2(tip.z, tip.x)), wide = road ? kLeastRoad : kLeast, away = Math.Sign(back) * Math.Max(0, Math.Abs(back) - kAway);
            Func<double, double> turn = s => s >= l.length ? last - Math.Sign(away) * Math.Min(Math.Abs(away), Math.Max(0, s - l.length - kAfter) / wide) : r.Heading(s) - l.Turn(s / l.length);
            for (int i = 0; i <= more; i++) { p[i] = q; h[i] = turn(i * was.step); for (int k = 0; k < kFine; k++) q += V.Along(turn(i * was.step + (k + 0.5) * d)) * d; }
            var t = new Track { name = was.name, kind = was.kind, step = was.step, lanes = was.lanes, width = was.width, twoWay = was.twoWay, keeps = true, radius = Math.Min(was.radius, r.Tightest(l)) };
            if (way > 0) { t.first = was.first; t.p = was.p.Take(zero).Concat(p).ToArray(); t.heading = was.heading.Take(zero).Concat(h).ToArray(); }
            else { t.first = -more * was.step; t.p = p.Reverse().Concat(was.p.Skip(zero + 1)).ToArray(); t.heading = h.Reverse().Select(x => x - Math.PI).Concat(was.heading.Skip(zero + 1)).ToArray(); }
            return t;
        }

        /// <summary>The place that a question asks a leg to end at: see Pull.</summary>
        internal static V Asked(Site site, string road, int way, double ahead, double aside)
        {
            var r = new Road(Of(site, road, way, out int on), on); double h = r.Heading(0); if (road == "A" && site.arms < 180) { site.a.middle.At(0, out h); h += way > 0 ? Ends.Half(site) : Math.PI - Ends.Half(site); } return r.At(0) + V.Along(h) * ahead + V.Right(h) * aside;
        }

        /// <summary>Bends a leg so that it ends at a place, seen from the crossing: ahead along the leg as it leaves there, and aside to its right. Gives where it ends, or null when it stays as it is.</summary>
        public static V? Pull(Site site, string road, int way, double ahead, double aside, double shape = 0)
        {
            var line = Of(site, road, way, out int on); var r = new Road(line, on); V to = Asked(site, road, way, ahead, aside); var l = Pulled(r, to, road == "road", shape); if (l == null) return null;
            var bent = Line(line, on, l.Value, kOn, road == "road"); site.bends.Add(new Bent { road = road, way = way, line = bent, to = to, shape = shape }); Lay(site, road, On(Lines(site).First(x => x.Key == road).Value, way, on > 0 ? bent.Last - line.Last : line.first - bent.first)); return r.End(l.Value);
        }

        /// <summary>The recipes lay a road that bends as a whole as if it was straight, and each of its sides bends with everything beside it, as a leg that is pulled does.</summary>
        internal static void Whole(Site site, string road)
        {
            var was = Lines(site).First(x => x.Key == road).Value;
            foreach (int way in new[] { 1, -1 }) if ((way < 0 || road != "B" || !site.ends) && !site.bends.Any(b => b.road == road && b.way == way)) site.bends.Add(new Bent { road = road, way = way, line = Of(site, road, way, out _), whole = true });
            V at = was.At(0, out double h); var line = was.Part(was.first, was.Last); line.radius = 1e9; line.p = line.p.Select((_, i) => at + V.Along(h) * line.Station(i)).ToArray(); line.heading = line.p.Select(_ => h).ToArray(); Lay(site, road, line);
        }

        private static void Lay(Site site, string road, Track line) { if (road == "road") site.road = line; else (road == "A" ? site.a : site.b).middle = line; }
        /// <summary>A road that goes straight on for so many metres more, as a bent leg needs all of its length.</summary>
        private static Track On(Track t, int way, double more)
        {
            int n = (int)Math.Ceiling(more / t.step - 1e-6); if (n <= 0) return t; var r = t.Part(t.first, t.Last); int last = t.Count - 1; double h = t.heading[way > 0 ? last : 0]; V from = t.p[way > 0 ? last : 0];
            var p = Enumerable.Range(1, n).Select(i => from + V.Along(h) * (way * i * t.step)); var g = Enumerable.Repeat(h, n); if (way > 0) { r.p = t.p.Concat(p).ToArray(); r.heading = t.heading.Concat(g).ToArray(); } else { r.p = p.Reverse().Concat(t.p).ToArray(); r.heading = g.Concat(t.heading).ToArray(); r.first = t.first - n * t.step; } return r;
        }

        /// <summary>Whether a leg can bend all along into an open end: at is the crossing, heading the direction of the leg there, curve by how many radians it turns to the right with each metre.</summary>
        public static bool Joins(V at, double heading, double curve, V to, double on, bool road)
        {
            var line = Math.Abs(curve) < 1e-9 ? Track.Arc("", at, heading, 0, 1500) : Track.Arc("", at, heading, 1 / curve, 1500); var r = new Road(line, 1); return Into(r, to, on, road) != null;
        }
        /// <summary>The leg that ends at a place and goes on there in a direction, or null where every one is too tight.</summary>
        private static Shape? Into(Road r, V to, double on, bool road) { foreach (double ease in s_Ease) { var l = Fit(r, to, 0, on, ease); if (l != null && Good(r, l.Value, road)) return l; } return null; }
        private static bool Good(Road r, Shape l, bool road) => r.Tightest(l) >= (road ? kLeastRoad : kLeast) && Math.Abs(l.s) < 1.3 && Math.Abs(l.c) < 2.2;

        /// <summary>Bends a leg all along so that it runs into an open end that is there. False when that would be too tight.</summary>
        internal static bool Join(Site site, string road, int way, Stump to)
        {
            if (road == "A" && site.arms < 180) return JoinArm(site, way, to); var line = Lines(site).First(x => x.Key == road).Value; var r = new Road(line, way); var l = Into(r, to.at, to.heading, road == "road"); if (l == null) return false; var bent = Line(line, way, l.Value, kPast, road == "road"); site.bends.Add(new Bent { road = road, way = way, line = bent });
            // As it is laid it has to end with it, so that both have the same ends.
            line = way > 0 ? line.Part(line.first, bent.Last) : line.Part(bent.first, line.Last); Lay(site, road, line); return true;
        }
        /// <summary>The same for the arm of a Y, which bends from where the arm lies and not from its highway.</summary>
        private static bool JoinArm(Site site, int way, Stump to)
        {
            var line = Of(site, "A", way, out int on); var r = new Road(line, on); var l = Into(r, to.at, to.heading, false); if (l == null) return false; var bent = Line(line, on, l.Value, kPast, false); site.bends.Add(new Bent { road = "A", way = way, line = bent });
            double far = on > 0 ? bent.Last : -bent.first; var m = site.a.middle; m = On(m, way, far - (way > 0 ? m.Last : -m.first)); Lay(site, "A", way > 0 ? m.Part(m.first, far) : m.Part(-far, m.Last)); return true;
        }
        /// <summary>Bends one side of a road from its distance 0 on, to a place or as near to it as it can. far: how long it is up to there. False when it stays straight: see Sides. road: a normal one.</summary>
        internal static bool Bend(Track was, int way, V to, double shape, double on, out Track line, out double far, bool road = true)
        {
            var r = new Road(was, way); V off = to - r.At(0), ahead = V.Along(r.Heading(0)); line = null; far = off.Dot(ahead); if (Math.Abs(off.Dot(new V(ahead.z, -ahead.x))) < 0.5) return false; /* straight on, or not even as far as that place */ far = Math.Max(0, far); var l = Pulled(r, to, road, shape); if (l == null) return false; far = l.Value.length; line = Line(was, way, l.Value, on, road); return true;
        }
        /// <summary>The same into an open end that is there. False when that would be too tight.</summary>
        internal static bool Into(Track was, int way, Stump to, double past, out Track line, bool road = true) { line = null; var l = Into(new Road(was, way), to.at, to.heading, road); if (l == null) return false; line = Line(was, way, l.Value, past, road); return true; }

        /// <summary>The side of a road that a place lies on: ahead of the crossing (1) or behind it (-1). The arms of a Y lie closer together than their road.</summary>
        internal static int SideOf(Site site, string road, V to)
        {
            Func<int, double> along = way => { var line = Of(site, road, way, out int on); V at = line.At(0, out _), u = line.At(on * 400, out _) - at; return (to - at).Dot(u) / u.Length; }; return along(1) > along(-1) ? 1 : -1;
        }
    }
}
