using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>A post of a pillar as the game is expected to put it.</summary>
    public sealed class Post
    {
        /// <summary>The road that it carries, and the height of that road there.</summary>
        public string track;
        public P at;
        /// <summary>In the middle of a piece that is too long for a bridge, which the game cuts itself.</summary>
        public bool between;
        /// <summary>The game only puts it there when it moves the ends of the piece a little. It counts only where it would stand on a road.</summary>
        internal bool maybe;
        /// <summary>Not a post itself: where the game first puts one. If a low road lies there, the post stays and stands on that road.</summary>
        internal bool first;
        /// <summary>The road below that is nearest to it, how high that is above the land, and how many metres are between its edge and the post: under 0 it stands on the road.</summary>
        public string on;
        public double low, room = 99;
        public override string ToString() => FormattableString.Invariant($"{track} at {at.Flat}{(between ? ", between two nodes" : "")}, {-room:0.0} m on {on}");
    }

    /// <summary>
    /// Where the game will put the posts of the finished pieces: under each node of a bridge, and wherever it cuts a piece itself because that is longer
    /// than a bridge piece may be. On rc7 (2026-12-25) the second kind were the pillars on roads: 125 m of bridge became two pieces of 62 m.
    /// </summary>
    public static class PostList
    {
        /// <summary>What the game lets a piece be longer than its limit.</summary>
        public const double kSlack = 0.1;
        /// <summary>Half of a post.</summary>
        private const double kPost = 1.5;
        /// <summary>A road is so much wider on a bridge.</summary>
        private const double kBridge = 1;
        /// <summary>
        /// The game first puts two posts under the borders of a bridge and moves them in afterwards, but one that lands on a road below stays there and is refused (Game.Objects.AttachSystem and AlignSystem, read on 1 January 2027; so it was with all nine
        /// posts that stood beside their place in 177 spirals). It measures from the post's middle to that of the road, and adds the height of a road that is a bridge itself. kLanded: half a road's width and a little more, from there on a post is free.
        /// </summary>
        private const double kLanded = 0.4, kLow = 11;

        /// <summary>In how many equal pieces the game cuts a bridge of this length.</summary>
        public static int Cuts(double length, double bridge) => Math.Max(1, (int)Math.Ceiling((length - kSlack) / bridge));

        public static List<Post> Of(Pieces cut) => Of(cut, 99);

        /// <summary>The same, looking for roads only up to so far from a post. With 0 only the posts that stand on a road get one, which is much faster. firsts: also where the game puts the posts first, which then counts as less than far if a low road lies there.</summary>
        internal static List<Post> Of(Pieces cut, double far, bool firsts = false)
        {
            var plan = cut.plan; var r = new List<Post>(); var ends = new Dictionary<int, List<Tuple<Bit, bool>>>();
            foreach (var b in cut.bits)
                foreach (bool start in new[] { true, false }) { int n = start ? b.from : b.to; if (!ends.TryGetValue(n, out var l)) ends[n] = l = new List<Tuple<Bit, bool>>(); l.Add(Tuple.Create(b, start)); }
            foreach (var e in ends)
            {
                var node = cut.nodes[e.Key]; if (e.Value.Max(x => Layers.Rise(plan, node.Flat, node.y, x.Item2 ? x.Item1.b.Flat - x.Item1.a.Flat : x.Item1.d.Flat - x.Item1.c.Flat, x.Item1.width / 2)) <= Pieces.kHigh) continue; int first = r.Count;
                // Which of the roads there gives the pillar its shape is the game's choice: the posts of all of them.
                foreach (var x in e.Value.Where(x => !x.Item1.ring))
                {
                    var b = x.Item1; V way = x.Item2 ? b.b.Flat - b.a.Flat : b.d.Flat - b.c.Flat;
                    Add(r, plan, b, node, Math.Atan2(way.z, way.x), false, first, firsts: firsts);
                }
            }
            foreach (var b in cut.bits)
            {
                double run = b.Run(); int n = Cuts(run, plan.limits.bridge); bool maybe = n < 2; if (maybe) n = Cuts(run + (b.kind == Kind.Road && !b.ring && b.twoWay ? Pieces.kMoves * ((ends[b.from].Count > 2 ? 1 : 0) + (ends[b.to].Count > 2 ? 1 : 0)) : 0), plan.limits.bridge); if (n < 2) continue; double gone = 0, high = 0; for (int i = 0; i <= 8; i++) high = Math.Max(high, Layers.Rise(plan, b, i / 8.0));
                if (high <= Pieces.kHigh) continue; V was = b.a.Flat; int next = 1;
                for (int i = 1; i <= 200 && next < n; i++)
                {
                    double t = i / 200.0; V q = b.At(t); gone += (q - was).Length; if (gone < run * next / n) { was = q; continue; }
                    double y = b.Height(t); V way = q - was; was = q; next++;
                    if (Layers.Rise(plan, q, y, way, b.width / 2) > Pieces.kHigh) Add(r, plan, b, new P(q, y), Math.Atan2(way.z, way.x), true, r.Count, maybe, firsts);
                }
            }
            if (r.Count == 0) return r; bool tunnels = Layers.Digs(plan) && !Layers.Open(plan); var lines = new P[cut.bits.Count][]; var box = new double[cut.bits.Count * 5];
            for (int j = 0; j < lines.Length; j++)
            {
                // A curve lies between its four points. With a little more, for rounding.
                var b = cut.bits[j]; int k = j * 5; const double kMore = 1e-3;
                box[k] = Math.Min(Math.Min(b.a.x, b.b.x), Math.Min(b.c.x, b.d.x)) - kMore; box[k + 1] = Math.Max(Math.Max(b.a.x, b.b.x), Math.Max(b.c.x, b.d.x)) + kMore;
                box[k + 2] = Math.Min(Math.Min(b.a.z, b.b.z), Math.Min(b.c.z, b.d.z)) - kMore; box[k + 3] = Math.Max(Math.Max(b.a.z, b.b.z), Math.Max(b.c.z, b.d.z)) + kMore; box[k + 4] = Math.Min(Math.Min(b.a.y, b.b.y), Math.Min(b.c.y, b.d.y)) - kMore;
            }
            foreach (var p in r)
            {
                double x = p.at.x, z = p.at.z, top = p.at.y - 4; p.room = p.first ? kLanded - kPost : far; double top0 = p.room;
                for (int j = 0; j < lines.Length; j++)
                {
                    int k = j * 5; if (box[k + 4] > top) continue; var b = cut.bits[j]; double half = b.width / 2 + kPost, reach = p.room + half; if (reach <= 0) continue;
                    double dx = x < box[k] ? box[k] - x : x > box[k + 1] ? x - box[k + 1] : 0, dz = z < box[k + 2] ? box[k + 2] - z : z > box[k + 3] ? z - box[k + 3] : 0, most = reach * reach * (1 + 1e-9); if (dx * dx + dz * dz > most) continue;
                    foreach (var q in lines[j] ?? (lines[j] = Line(b)))
                    {
                        if (q.y > top) continue; dx = q.x - x; dz = q.z - z; double d = dx * dx + dz * dz; if (p.first) { double e = q.y - plan.Ground(q.Flat); if (e > kLow) d += e * e; } if (d > most) continue;
                        double room = Math.Sqrt(d) - half; if (room >= p.room || tunnels && q.y - plan.Ground(q.Flat) <= -Layers.kTunnel) continue;
                        p.room = room; p.on = b.track; p.low = q.y - plan.Ground(q.Flat); reach = room + half; most = reach * reach * (1 + 1e-9);
                    }
                }
                if (p.first) p.room += far - top0;
            }
            r.RemoveAll(p => p.maybe && p.room >= (p.first ? far : 0)); return r;
        }

        /// <summary>The places of a piece, 3 m from each other.</summary>
        private static P[] Line(Bit b)
        {
            double n = Math.Ceiling(b.length / 3); var r = new P[(int)n + 1]; for (int i = 0; i < r.Length; i++) { double t = i / n; r[i] = new P(b.At(t), b.Height(t)); }
            return r;
        }

        private static void Add(List<Post> to, Plan plan, Bit b, P at, double heading, bool between, int first, bool maybe = false, bool firsts = false)
        {
            double off = plan.limits.Post(b);
            foreach (double x in off == 0 ? new[] { 0.0 } : new[] { -off, off })
            {
                V q = at.Flat + V.Right(heading) * x; if (to.Skip(first).Any(p => !p.first && (p.at.Flat - q).Length < 0.5)) continue;
                to.Add(new Post { track = b.track, at = new P(q, at.y), between = between, maybe = maybe });
            }
            if (!firsts) return; off = (b.width + kBridge) / 2 - kPost;
            foreach (double x in new[] { -off, off }) to.Add(new Post { track = b.track, at = new P(at.Flat + V.Right(heading) * x, at.y), between = between, maybe = maybe, first = true });
        }
    }
}
