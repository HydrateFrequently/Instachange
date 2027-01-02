using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// The road that is pulled as thin lines that go along with the mouse at once, without waiting for the solver (owner, 27 December 2026: "Yes, add the outline"). They come from the solver's own
    /// sketch (Solver.Sketch), made anew for each place of the mouse. So at rest they lie on the solved shape: a highway turns about the crossing, a leg alone bends where the interchange no longer
    /// needs it, and a wider flyover goes where it will go. Only where not even a sketch can be drawn the old shape is bent towards the mouse.
    /// They show what is asked for. Where something has to give way the solved shape can lie elsewhere.
    /// </summary>
    internal sealed class Outline
    {
        // ---- the newest sketch ----

        private readonly object m_Lock = new object();
        private int m_Round;
        private bool m_Busy;
        private Dictionary<string, V[]> m_Lines;
        /// <summary>Another sketch can be asked for: there is one at a time.</summary>
        public bool Free { get { lock (m_Lock) return !m_Busy; } }
        /// <summary>Each road by its name, or null when there is none for this pull, or the last one could not be drawn.</summary>
        public Dictionary<string, V[]> Lines { get { lock (m_Lock) return m_Lines; } }
        /// <summary>For the next pull. What is still under way does not count any more.</summary>
        public void Forget() { lock (m_Lock) { m_Round++; m_Busy = false; m_Lines = null; } }

        public async void Ask(string question)
        {
            int round; lock (m_Lock) { m_Busy = true; round = m_Round; } Dictionary<string, V[]> got = null;
            try { got = await Task.Run(() => Solving.Sketch(question)).ConfigureAwait(false); } catch (Refusal) { } catch (Exception e) { Solving.warn("tool, outline: " + e); }
            lock (m_Lock) if (round == m_Round) { m_Lines = got; m_Busy = false; }
        }

        // ---- the lines to draw ----

        /// <summary>Whether a point has an outline. Those of extra lanes move no road.</summary>
        public static bool Has(Drawn.Handle h) => h.knob != Drawn.kLane && h.knob != Drawn.kEntry;

        /// <summary>
        /// What is pulled in a sketch: one ramp, or both directions of a road as far as it will be built. plan: the newest shape. to: where the point is pulled to. alone: only this leg goes along. Null when the sketch does not have it.
        /// </summary>
        public static List<P[]> Of(Dictionary<string, V[]> sketch, Drawn plan, Drawn.Handle h, string track, V to, bool alone)
        {
            var r = new List<P[]>(); if (sketch == null) return null; bool end = h.knob == Settings.kStub; if (!end && h.knob != Drawn.kBend) { if (track == null || !sketch.TryGetValue(track, out var ramp)) return null; r.Add(High(ramp, plan, track)); return r; }
            alone |= h.turns || h.street != null; string thing = Thing(h, track); V at = plan.From(h); var ends = plan.ends.Concat(plan.snapped).Where(e => Thing(e, null) == thing).ToList(); if (ends.Count == 0) return null; Func<V, V, double> beside = (a, b) => a.Dot(b) / Math.Max(1e-6, a.Length * b.Length);
            var mine = end ? ends.Where(e => e.End == h.End).DefaultIfEmpty(h).First() : ends.OrderByDescending(e => beside(e.at.Flat - at, h.at.Flat - at)).First(); V was = mine.at.Flat - at, now = end ? to - at : was; double longer = now.Length - was.Length;
            // The other end turns with it. Each piece of the road goes as far as the end that it leads to.
            double c = beside(was, now), s = (was.x * now.z - was.z * now.x) / Math.Max(1e-6, was.Length * now.Length); var where = ends.Select(e => { V v = e.at.Flat - at; return e.End == mine.End ? now : end && !alone ? new V(v.x * c - v.z * s, v.x * s + v.z * c) : v; }).ToList();
            foreach (var x in sketch.Where(x => Of(x.Key) == thing))
            {
                var l = x.Value; int middle = 0; for (int i = 1; i < l.Length; i++) if ((l[i] - at).Length < (l[middle] - at).Length) middle = i; var whole = new List<V>();
                foreach (var side in new[] { l.Take(middle + 1).Reverse().ToList(), l.Skip(middle).ToList() })
                {
                    if (side.Count < 2) continue; V out1 = side.FirstOrDefault(p => (p - at).Length > Math.Max(kOut, (side[0] - at).Length + 20)) - at; int k = Enumerable.Range(0, ends.Count).OrderByDescending(i => beside(where[i], out1)).First(); bool own = ends[k].End == mine.End && (h.street == null || beside(was, out1) > 0); if (alone && !own) continue;
                    var cut = own && end && alone ? Upto(side, to) : Cut(side, at, own ? now.Length : where[k].Length + (end ? longer : 0)); whole.Reverse(); whole.AddRange(whole.Count > 0 ? cut.Skip(1) : cut);
                }
                if (whole.Count > 1) r.Add(High(whole, plan, x.Key));
            }
            return r.Count == 0 ? null : r;
        }

        /// <summary>So far out from the crossing it is plain which way a leg goes.</summary>
        private const double kOut = 150;
        /// <summary>What is pulled: a ramp, or for an end or a bend a road, with one letter for both directions of a highway.</summary>
        public static string Thing(Drawn.Handle h, string track) => h.street != null ? h.street : h.knob == Settings.kStub ? h.End.StartsWith("road", StringComparison.Ordinal) ? "road" : h.End.Substring(0, 1) : Of(h.track ?? track);
        public static string Of(string track) => track != null && Pointed.Highway(track) ? track.Substring(0, 1) : Pointed.Thing(track);

        /// <summary>A line up to so far from a place.</summary>
        private static List<V> Cut(List<V> line, V at, double far)
        {
            var r = new List<V>(); foreach (V p in line) { double d = (p - at).Length; if (d <= far || r.Count == 0) { r.Add(p); continue; } V last = r[r.Count - 1]; double was = (last - at).Length; if (d - was > 1e-6) r.Add(last + (p - last) * Math.Max(0, (far - was) / (d - was))); break; }
            return r;
        }

        /// <summary>A line up to where it comes nearest to a place. A leg that bends alone can turn back, so how far out it is says nothing there.</summary>
        private static List<V> Upto(List<V> line, V to)
        {
            int last = 0; double best = 1e18, part = 0; for (int i = 0; i + 1 < line.Count; i++) { V u = line[i + 1] - line[i]; double q = u.Dot(u), t = q < 1e-9 ? 0 : Math.Max(0, Math.Min(1, (to - line[i]).Dot(u) / q)), d = (line[i] + u * t - to).Length; if (d < best) { best = d; last = i; part = t; } }
            var r = line.Take(last + 1).ToList(); if (part > 0) r.Add(line[last] + (line[last + 1] - line[last]) * part); return r;
        }

        /// <summary>With the heights of the shape that is shown: a sketch has none.</summary>
        private static P[] High(IEnumerable<V> line, Drawn plan, string track)
        {
            var on = plan.roads.Where(r => r.track == track).SelectMany(r => Enumerable.Range(0, 5).Select(i => Along(r, i / 4.0))).ToList(); if (on.Count == 0) on = plan.roads.Select(r => r.curve[0]).ToList();
            return line.Select(v => { double near = 1e18, y = 0; foreach (var p in on) { double d = (p.Flat - v).Length; if (d < near) { near = d; y = p.y; } } return new P(v, y); }).ToArray();
        }

        /// <summary>The same line without the places that a straight piece passes anyway: a long highway is a few pieces to draw instead of hundreds.</summary>
        public static P[] Thin(P[] line)
        {
            var r = new List<P> { line[0] }; int from = 0; Func<P, V, double, double> off = (p, at, y) => Math.Max((p.Flat - at).Length, Math.Abs(p.y - y));
            for (int to = 2; to < line.Length; to++)
            {
                V a = line[from].Flat, u = line[to].Flat - a; double l = u.Dot(u), most = 0; for (int i = from + 1; i < to; i++) { double t = l < 1e-9 ? 0 : Math.Max(0, Math.Min(1, (line[i].Flat - a).Dot(u) / l)); most = Math.Max(most, off(line[i], a + u * t, line[from].y + (line[to].y - line[from].y) * t)); }
                if (most > 0.4 || to - from > 30) { from = to - 1; r.Add(line[from]); }
            }
            if (line.Length > 1) r.Add(line[line.Length - 1]); return r.ToArray();
        }

        /// <summary>So near the solved shape, in metres, the outline has nothing more to say.</summary>
        public const double kThere = 10;
        /// <summary>How far the lines lie from the roads of a shape at most.</summary>
        public static double Off(List<P[]> lines, Drawn plan, string thing)
        {
            var on = plan.roads.Where(r => Of(r.track) == thing).SelectMany(r => { var c = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); int n = Math.Max(1, (int)(c.Length / 10)); return Enumerable.Range(0, n).Select(i => new[] { c.At(i / (double)n).Flat, c.At((i + 1) / (double)n).Flat }); }).ToList(); double most = 0;
            foreach (var l in lines) for (int i = 0; i < l.Length; i += 4) { double near = 1e9; V p = l[i].Flat; foreach (var x in on) { V u = x[1] - x[0]; double q = u.Dot(u), t = q < 1e-9 ? 0 : Math.Max(0, Math.Min(1, (p - x[0]).Dot(u) / q)); near = Math.Min(near, (p - (x[0] + u * t)).Length); } most = Math.Max(most, near); }
            return most;
        }

        // ---- without a sketch ----

        /// <summary>Pieces of the line, and how long it takes to fade once the solved shape is there, in seconds.</summary>
        private const int kPieces = 32; public const double kFade = 0.25;
        /// <summary>A place taken so near an end, as a part of the length, is that end, and goes along whole.</summary>
        private const double kEnd = 0.03;

        /// <summary>The old shape bent towards the mouse: its ends stay, and the place that was taken goes along. Or null where there is nothing to bend. track: the ramp, or null for the road next to the place. at: the place that was taken. by: how far it goes.</summary>
        public static P[] Bent(Drawn plan, string track, V at, V by)
        {
            var roads = plan.roads.Where(r => track != null && r.track == track).ToList(); if (roads.Count == 0) { string near = plan.roads.OrderBy(r => Enumerable.Range(0, 5).Min(i => (Along(r, i / 4.0).Flat - at).Length)).FirstOrDefault()?.track; roads = plan.roads.Where(r => r.track == near).ToList(); } if (roads.Count == 0) return null;
            var all = new List<P>(); foreach (var r in roads) for (int i = all.Count == 0 ? 0 : 1; i <= 8; i++) all.Add(Along(r, i / 8.0));
            var far = new double[all.Count]; for (int i = 1; i < far.Length; i++) far[i] = far[i - 1] + (all[i].Flat - all[i - 1].Flat).Length; double whole = far[far.Length - 1]; if (whole < 1) return null;
            var line = new P[kPieces + 1]; for (int i = 0, j = 0; i <= kPieces; i++) { double s = whole * i / kPieces; while (j < far.Length - 2 && far[j + 1] < s) j++; double l = far[j + 1] - far[j], t = l < 1e-9 ? 0 : Math.Max(0, Math.Min(1, (s - far[j]) / l)); line[i] = new P(all[j].Flat + (all[j + 1].Flat - all[j].Flat) * t, all[j].y + (all[j + 1].y - all[j].y) * t); }
            // A ring gets larger or smaller all around.
            if ((line[0].Flat - line[kPieces].Flat).Length < 1) { var middle = line.Skip(1).Aggregate(new V(), (a, p) => a + p.Flat) * (1.0 / kPieces); double was = (at - middle).Length, now = (at + by - middle).Length; return was < 1 ? null : line.Select(p => new P(middle + (p.Flat - middle) * (now / was), p.y)).ToArray(); }
            double held = Enumerable.Range(0, kPieces + 1).OrderBy(i => (line[i].Flat - at).Length).First() / (double)kPieces; if (held < kEnd) held = 0; if (held > 1 - kEnd) held = 1;
            return line.Select((p, i) => { double s = i / (double)kPieces, part = s <= held ? held <= 0 ? 1 : s / held : (1 - s) / (1 - held); return new P(p.Flat + by * (part * part * (3 - 2 * part)), p.y); }).ToArray();
        }

        private static P Along(Drawn.Road r, double t) { var c = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); return c.At(t); }

        /// <summary>The two edges of such a line for a road that is so wide.</summary>
        public static P[][] Edges(P[] line, double wide) => new[] { 1, -1 }.Select(side => line.Select((p, i) => { V way = line[Math.Min(i + 1, line.Length - 1)].Flat - line[Math.Max(i - 1, 0)].Flat; double l = way.Length; return new P(p.Flat + (l < 1e-6 ? new V() : new V(-way.z / l, way.x / l) * (side * wide / 2)), p.y); }).ToArray()).ToArray();
    }
}
