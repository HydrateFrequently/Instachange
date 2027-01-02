using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// The open end of a road that lies far from where it lay in the shape before goes there in a short glide, so that the eye can follow it. Only the drawing glides: the shape that it goes to is worked out already,
    /// and it is the one that counts and can be built. On the way the longer one of the two roads is drawn, cut off where the end is.
    /// </summary>
    internal sealed class Glide
    {
        /// <summary>An end that moves less than kLeast metres just goes there. It goes so many metres a second at most, and slows down over the last kSoft seconds. kEvery: the seconds between two pictures.</summary>
        public const double kLeast = 20, kFast = 900, kSoft = 0.12, kEvery = 0.04;
        /// <summary>No piece of a road gets shorter than this.</summary>
        private const double kShort = 12, kBeside = 15;

        /// <summary>An end that glides: the road's name, whether it is where its traffic comes from, and by how much longer (above 0) or shorter it gets.</summary>
        private sealed class Tail { public string track; public bool first; public double by, left; }

        private Drawn m_From, m_To, m_Shown; private double m_Last; private List<Tail> m_Tails;

        /// <summary>Whether what is drawn is still on its way.</summary>
        public bool On => m_Tails != null;
        public void Stop() { m_From = m_To = m_Shown = null; m_Tails = null; }

        /// <summary>What to draw now for the shape that is to be shown. shown: what is drawn at the moment, or null.</summary>
        public Drawn Now(Drawn to, Drawn shown, double now)
        {
            if (to == null || shown == null || to == shown || to.Broken) { Stop(); return to; }
            if (to != m_To)
            {
                m_From = shown; m_To = to; m_Last = now; m_Tails = to.type == shown.type && to.aim != null && shown.aim != null && to.aim.Same(shown.aim) && to.rotation == shown.rotation ? Tails(shown, to) : new List<Tail>();
                if (m_Tails.Count == 0) { Stop(); return to; } return m_Shown = Part() ?? End();
            }
            if (!On) return to; double since = now - m_Last; if (since < kEvery) return m_Shown; m_Last = now; since = Math.Min(since, 0.1);
            foreach (var t in m_Tails) t.left = Math.Max(0, t.left - Math.Min(Calm.s_Speed.value, t.left / kSoft) * since); return m_Tails.All(t => t.left < kShort) ? End() : m_Shown = Part() ?? End();
        }
        private Drawn End() { var to = m_To; Stop(); return to; }

        /// <summary>The roads of an open end from its tip inwards, as far as nothing else joins them, and the place of the tip.</summary>
        private static List<Drawn.Road> Chain(Drawn d, string track, bool first, out P tip)
        {
            var r = new List<Drawn.Road>(); tip = new P(); var uses = new Dictionary<int, int>(); foreach (var x in d.roads) foreach (int n in new[] { x.from, x.to }) { uses.TryGetValue(n, out int c); uses[n] = c + 1; }
            var at = d.roads.FirstOrDefault(x => x.track == track && uses[first ? x.from : x.to] == 1 && d.nodes[first ? x.from : x.to].joins == null); if (at == null) return r; tip = at.curve[first ? 0 : 3];
            while (at != null) { r.Add(at); int n = first ? at.to : at.from; at = uses[n] != 2 ? null : d.roads.FirstOrDefault(x => x.track == track && (first ? x.from : x.to) == n); } return r;
        }

        private static List<Tail> Tails(Drawn from, Drawn to)
        {
            var r = new List<Tail>(); foreach (string track in to.roads.Select(x => x.track).Distinct()) foreach (bool first in new[] { true, false })
            {
                var a = Chain(from, track, first, out P was); var b = Chain(to, track, first, out P will); if (a.Count == 0 || b.Count == 0) continue; double far = (will.Flat - was.Flat).Length; if (far < kLeast) continue;
                var c = b[0]; V outwards = Line(c).Along(first ? 0 : 1) * (first ? -1 : 1); bool longer = (will.Flat - was.Flat).Dot(outwards) > 0;
                // Only along the same line. A road that turned or bends another way now has no way to glide on.
                if ((longer ? b : a).Min(x => Line(x).Distance((longer ? was : will).Flat, out _)) < kBeside) r.Add(new Tail { track = track, first = first, by = longer ? far : -far, left = far });
            }
            return r;
        }

        /// <summary>The shape with its ends so far on their way, or null where one can't be drawn.</summary>
        private Drawn Part()
        {
            var d = m_To.OnlyRoads(); foreach (var t in m_Tails)
            {
                if (t.by > 0) { if (!Cut(d, Chain(d, t.track, t.first, out _), t.first, t.left)) return null; continue; }
                // It gets shorter: the piece that the road had before goes on from its new end.
                var old = Chain(m_From, t.track, t.first, out _); var tail = Chain(d, t.track, t.first, out P tip); double left = t.left, off = 0; if (left < kShort || tail.Count == 0) continue; int node = t.first ? tail[0].from : tail[0].to;
                var add = new List<Drawn.Road>(); bool there = false; V aside = new V(); double up = 0;
                foreach (var x in Enumerable.Reverse(old))
                {
                    var c = Line(x); double a = 0; if (!there) { double near = c.Distance(tip.Flat, out double at); a = t.first ? 1 - at : at; if (a > 0.9995 || near > 30) { a = 0; continue; } there = true; var p = c.At(at); aside = tip.Flat - p.Flat; up = tip.y - p.y; }
                    double b = 1, length = c.Length; if (off + length * (1 - a) > left) b = a + (left - off) / length; double l = length * (b - a); if (l < kShort) { if (add.Count > 0 || off + l >= left - 0.01) break; else continue; }
                    double begins = off, whole = -t.by; Func<double, P> shift = s => { double part = Math.Max(0, 1 - s / whole); return new P(aside * part, up * part); }; var piece = t.first ? Piece(c, 1 - b, 1 - a) : Piece(c, a, b); var q = new[] { piece.a, piece.b, piece.c, piece.d };
                    for (int i = 0; i < 4; i++) { var by = shift(begins + l * (t.first ? 3 - i : i) / 3); q[i] = new P(q[i].Flat + by.Flat, q[i].y + by.y); }
                    d.nodes.Add(new Drawn.Joint { at = q[t.first ? 0 : 3] }); int end = d.nodes.Count - 1; add.Add(new Drawn.Road { prefab = x.prefab, track = x.track, from = t.first ? end : node, to = t.first ? node : end, curve = q, general = x.general, left = x.left, right = x.right, against = x.against }); node = end; off += l; if (b < 1) break;
                }
                if (t.first) add.Reverse(); d.roads.InsertRange(d.roads.IndexOf(tail[0]) + (t.first ? 0 : 1), add); // in the order in which one drives
            }
            return d;
        }

        /// <summary>Takes so many metres away from an open end. False when there is not that much before something joins.</summary>
        private static bool Cut(Drawn d, List<Drawn.Road> chain, bool first, double by)
        {
            foreach (var x in chain)
            {
                if (by < 1) return true; var c = Line(x); double length = c.Length; if (by >= length - kShort) { if (x == chain.Last()) return false; d.roads.Remove(x); by -= length; continue; }
                var q = first ? Piece(c, by / length, 1) : Piece(c, 0, 1 - by / length); d.nodes.Add(new Drawn.Joint { at = first ? q.a : q.d }); int end = d.nodes.Count - 1;
                d.roads[d.roads.IndexOf(x)] = new Drawn.Road { prefab = x.prefab, track = x.track, from = first ? end : x.from, to = first ? x.to : end, curve = new[] { q.a, q.b, q.c, q.d }, general = x.general, left = x.left, right = x.right, against = x.against }; return true;
            }
            return by < 1;
        }

        /// <summary>The curve between two places on it.</summary>
        private static Curved Piece(Curved c, double from, double to)
        {
            Func<P, P, double, P> mid = (x, y, t) => new P(x.Flat * (1 - t) + y.Flat * t, x.y * (1 - t) + y.y * t); Func<double, double, double, P> at = (u, v, w) => { P a = mid(c.a, c.b, u), b = mid(c.b, c.c, u), d = mid(c.c, c.d, u); return mid(mid(a, b, v), mid(b, d, v), w); };
            return new Curved(at(from, from, from), at(from, from, to), at(from, to, to), at(to, to, to));
        }
        private static Curved Line(Drawn.Road r) => new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]);
    }
}
