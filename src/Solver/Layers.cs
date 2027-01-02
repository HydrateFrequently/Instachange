using System;
using System.Collections.Generic;
using System.Linq;

namespace RampSolver
{
    /// <summary>
    /// Which through road lies above the other, when that was asked for (Limits.layers), and how the lower one gets into a tunnel. Without that the ranks
    /// of the type decide, and of this only Bridge counts.
    /// The game makes a tunnel of a road that is more than 12 m deep (NetCompositionHelpers.GetElevationFlags). Between that and the ground it digs an open
    /// cutting, and over one only a bridge can pass. So under a road on the ground the other one has to be a tunnel. Read from the game's code, 1.7.
    /// A ditch is the other way: the mod tells the game that the lower road lies on the ground, which digs the land away there, and that the upper one is
    /// a bridge where it crosses the ditch, although it is no higher than the land beside it. So a ditch has no least depth but the clearance.
    /// Raised land is the same upside down: the upper road runs as high as on a bridge, but the mod tells the game that it lies on the ground, which raises
    /// the land to it, and that it is a bridge only where it crosses another road.
    /// </summary>
    public static class Layers
    {
        /// <summary>1: the second road over the first, which stays on the ground. 2: the first over the second. 3: the first in a tunnel under the second,
        /// which stays on the ground. 4: the second in a tunnel under the first. 5: the first in an open ditch under the second, which stays on the ground.
        /// 6: the second in a ditch under the first. 7: the first on raised land over the second, which stays on the ground. 8: the second on raised land over the first.</summary>
        public const int kSecondOver = 1, kFirstOver = 2, kFirstTunnel = 3, kSecondTunnel = 4, kFirstDitch = 5, kSecondDitch = 6, kFirstRaised = 7, kSecondRaised = 8;
        /// <summary>Where a road lies, from the bottom to the top (see Level).</summary>
        public const int kInTunnel = 1, kInDitch = 2, kOnGround = 3, kOnRaised = 4, kOnBridge = 5;
        /// <summary>From here on a road is a tunnel. A road under one that is on the ground lies at least so deep, and the solver aims a little deeper.</summary>
        internal const double kTunnel = 12;
        private const double kAim = 13, kAimUneven = 14, kLow = 7, kDeepest = 28, kDitch = 8, kSpare = 0.3, kHeap = 4;

        /// <summary>
        /// On sloping land a joint that leaves the ground in one corner only has to become a bridge as a whole (see Levels.OneKind), and then it lifts the
        /// road that was to lie on the ground with it. So with an order that was asked for the land is smoothed less, up to this part of the
        /// steepest slope, and the roads begin a little below it: then a joint can rise and fall with the land by twice as much.
        /// </summary>
        internal const double kFollow = 0.9, kBed = 0.8;

        public static bool Digs(Plan p) => p.limits.layers >= kFirstTunnel && !Heaps(p);
        /// <summary>Whether the lower road is to lie in an open ditch.</summary>
        public static bool Open(Plan p) => p.limits.layers >= kFirstDitch && !Heaps(p);
        /// <summary>Whether the upper roads are to lie on raised land.</summary>
        public static bool Heaps(Plan p) => p.limits.layers >= kFirstRaised;
        /// <summary>Whether the land is shaped for the roads, so that the mod says what is a bridge (Rise), and not the height above the land as it is.</summary>
        internal static bool Shapes(Plan p) => Open(p) || Heaps(p) || Lowered(p);
        /// <summary>Whether the whole interchange lies below the ground, in a ditch of its own: every road under the land is dug free there, and a bridge where it crosses another one.</summary>
        internal static bool Lowered(Plan p) => p.real != null && p.limits.raise < 0;
        public static bool FirstOver(double layers) => layers == kFirstOver || layers == kSecondTunnel || layers == kSecondDitch || layers == kFirstRaised;

        /// <summary>Which order an interchange has that is raised or lowered as a whole. A tunnel would come too near to the ground, or lie deeper than any road can climb, so its road lies in a ditch then.
        /// Below the ground no land can be raised either: those roads are bridges over the lower ones.</summary>
        public static int With(int layers, double raise) => raise == 0 ? layers : layers == kFirstTunnel ? kFirstDitch : layers == kSecondTunnel ? kSecondDitch : raise > 0 ? layers : layers == kFirstRaised ? kFirstOver : layers == kSecondRaised ? kSecondOver : layers;

        private static bool First(Track t) => t.kind == Kind.Main && t.name[0] == 'A' || t.collector && t.name.StartsWith(Collector.kName + "A", StringComparison.Ordinal);
        /// <summary>A leg of a star that ends at the ring.</summary>
        private static bool Star(Track t) => t.kind == Kind.Main && t.name[0] > 'B';
        private static bool Through(Track t) => t.kind == Kind.Main || t.collector || t.kind == Kind.Road && !t.level;
        /// <summary>A large roundabout between two highways.</summary>
        private static bool Between(Plan p) => p.tracks.Any(t => t.level) && p.tracks.Any(t => t.kind == Kind.Main && !First(t));
        /// <summary>The second highway ends at the first. Its ramps cross the first one in its place, or a part of it does and goes on as a ramp behind it.</summary>
        private static bool Ends(Plan p) => p.mouths.Any(m => m.side == Side.On && m.host.kind == Kind.Main) || !p.tracks.Any(t => t.level || t.kind == Kind.Road) && !p.meetings.Any(m => !m.same && m.a.kind == Kind.Main && m.b.kind == Kind.Main && First(m.a) != First(m.b));

        /// <summary>Changes the ranks so that the first road is the upper one, or the lower one.</summary>
        internal static void Order(Plan p)
        {
            if (p.limits.layers < 1) return; bool first = FirstOver(p.limits.layers), roads = !p.three && p.tracks.Any(t => t.kind == Kind.Road && !t.level), ends = Ends(p), between = Between(p);
            foreach (var t in p.tracks.Where(t => t.kind != Kind.Fixed && p.ranks.ContainsKey(t.name)))
            {
                var was = p.ranks[t.name];
                if (roads || ends) { if (First(t)) p.ranks[t.name] = (x, i) => first ? 9 : -9; }
                else if (between) { if (t.kind == Kind.Main && !Star(t)) { double r = First(t) == first ? 2 : 0; p.ranks[t.name] = (x, i) => r; } }
                // The sweeps of a turbine take their rank from the highway that they are at.
                else if (first && !p.ordered) p.ranks[t.name] = (x, i) => { double r = was(x, i); return r < 0.05 ? r + 1 : r >= 1 && r < 1.05 ? r - 1 : r; };
            }
            p.ordered = true;
        }

        /// <summary>Whether the order of the two in a meeting was asked for, or follows from that.</summary>
        internal static bool Keeps(Plan p, Meeting m)
        {
            if (p.limits.layers < 1 || m.same) return false; if (Digs(p) && Core(p, m)) return true;
            return Through(m.a) && Through(m.b) || (m.a.level || m.b.level) && (Through(m.a) || Through(m.b)) || (First(m.a) || First(m.b)) && Ends(p);
        }

        /// <summary>A road that has to be a tunnel or a ditch, because the one above it stays on the ground.</summary>
        private static bool Core(Plan p, Meeting m) => Digs(p) && Core(p, m.Under, m.Over);
        private static bool Core(Plan p, Track low, Track up)
        {
            if (low.kind == Kind.Fixed || up.kind == Kind.Fixed) return false; bool first = !FirstOver(p.limits.layers);
            if (first) return First(low) && !First(up) && (Between(p) ? up.level : up.kind != Kind.Ramp || up.collector || Ends(p)) || low.kind == Kind.Ramp && Through(up) && !First(up) && !Between(p);
            return First(up) && !First(low) && !Between(p) || Between(p) && up.level && low.kind == Kind.Main && !First(low);
        }

        /// <summary>Why a street can't pass under the highway that is there in a cutting, or null: see Limits.cut.</summary>
        private static string Cuts(Plan p)
        {
            foreach (var t in p.tracks)
            {
                if (t.kind == Kind.Fixed) continue; if (t.floor != null && t.kind == Kind.Main) { for (int i = 0; i < t.Count; i++) if (t.floor[i] - t.y[i] > 0.3) return FormattableString.Invariant($"too steep to fit: {t.name} would have to be lowered by {t.floor[i] - t.y[i]:0.0} m"); else if (t.y[i] - t.floor[i] > Solver.kRaisedFrom) return FormattableString.Invariant($"too steep to fit: {t.name} would have to be raised by {t.y[i] - t.floor[i]:0.0} m"); continue; }
                var land = p.Reals(t); for (int i = 0; i < t.Count; i++) if (land[i] - t.y[i] > p.limits.cut) return FormattableString.Invariant($"too steep to fit: {t.name} would be {land[i] - t.y[i]:0.0} m deep at {t.p[i]}, and {p.limits.cut:0.0} m is the most for a cutting");
                if (p.buried != null) foreach (var o in p.buried) for (int k = 0; k < o.Count; k++) for (int i = 0; i < t.Count; i++)
                {
                    if (land[i] - t.y[i] < kDug || o.y[k] < t.y[i] - kBeside || (o.p[k] - t.p[i]).Length > (t.width + o.width) / 2 + kBeside) continue; return FormattableString.Invariant($"{t.name} would lie {land[i] - t.y[i]:0} m deep at {t.p[i]}, where {o.name} runs in the ground");
                }
            }
            return null;
        }
        /// <summary>From this depth on a road counts as one in a cutting, and so near may a cable or pipe come to it, beside it and below. How near the game lets it come is not known: a careful guess.</summary>
        private const double kDug = 1, kBeside = 3;

        /// <summary>Why the lower road is no tunnel or ditch where it has to be one, or null.</summary>
        internal static string Reached(Plan p)
        {
            if (Heaps(p)) foreach (var m in p.meetings)
            {
                // A highway that is there on a bridge stays the bridge that it is.
                if (m.same || !Through(m.Over) || !Through(m.Under) && !m.Under.level || m.Over.floor == null) continue; var l = m.aOver ? m.ia : m.ib; double was = l.Min(i => m.Over.floor[i] - p.Ground(m.Over, i));
                if (was > kHeap && l.Max(i => m.Over.y[i] - m.Over.floor[i]) < 0.3) return FormattableString.Invariant($"{m.Over.name} is on a bridge already at {m.at}, {was:0} m above the ground, and no land is raised under that");
            }
            if (p.limits.cut > 0 && p.limits.raise == 0) { string no = Cuts(p); if (no != null) return no; }
            if (!Digs(p)) return null; foreach (var t in p.tracks) if (t.kind != Kind.Fixed) for (int i = 0; i < t.Count; i++) if (t.y[i] - p.Ground(t, i) < -kDeepest) return FormattableString.Invariant($"too steep to fit: {t.name} would be {p.Ground(t, i) - t.y[i]:0} m deep at {t.p[i]}, and {kDeepest:0} m is the most");
            if (Open(p) || Lowered(p)) foreach (var m in p.meetings) if (!m.same && m.Over.kind == Kind.Fixed)
            {
                // The game can't be told that a road that is there already is a bridge now.
                double low = (m.aOver ? m.ib : m.ia).Min(i => m.Under.y[i] - p.Real(m.Under, i)), up = (m.aOver ? m.ia : m.ib).Min(i => m.Over.y[i] - p.Real(m.Over.p[i])); if (low < -2 && up < kBridge) return FormattableString.Invariant($"too steep to fit: {m.Under.name} would lie in a ditch under {m.Over.name} at {m.at}, and that road is on the ground there");
            }
            foreach (var m in p.meetings)
            {
                if (m.same || !Core(p, m)) continue; if (Through(m.Over)) { double up = (m.aOver ? m.ia : m.ib).Min(i => m.Over.y[i] - p.Ground(m.Over, i)); if (up > kLow && !Between(p)) return FormattableString.Invariant($"too steep to fit: {m.Over.name} would be {up:0} m above the ground at {m.at}, and it was asked to stay on it"); }
                var t = m.Under; if (t.kind == Kind.Ramp && !t.collector && !Ends(p)) continue; // it may pass under a low bridge
                if (Open(p)) { double least = (m.aOver ? m.ib : m.ia).Max(i => t.y[i] - p.Ground(t, i)); if (least > -kDitch) return FormattableString.Invariant($"too steep to fit: {t.name} is {Math.Max(0, -least):0} m deep under {m.Over.name} at {m.at}, and a ditch has to be {kDitch:0} m deep"); continue; }
                // With the nodes that stand in the tunnel beside the upper road.
                // Where the road ends so close behind that no node fits between, its end has to be in the tunnel too.
                int[] r = Reach(m); int from = r[0] * t.step < Pieces.kShortest ? 0 : r[0] - 1, to = (t.Count - 1 - r[1]) * t.step < Pieces.kShortest ? t.Count - 1 : r[1] + 1;
                // A junction just behind leaves no room for a node before it either, so the tunnel has to reach that far.
                foreach (var x in p.joints) if (x.names.Contains(t.name)) { int at = t.Index(t.Nearest(x.at)); if (at < r[0] && (r[0] - at) * t.step < Pieces.kShortest) from = Math.Min(from, at); if (at > r[1] && (at - r[1]) * t.step < Pieces.kShortest) to = Math.Max(to, at); }
                double high = -1e9; for (int i = from; i <= to; i++) high = Math.Max(high, Height(p, t, i)); if (high > -kTunnel - 0.1) return FormattableString.Invariant($"too steep to fit: {t.name} is {Math.Max(0, -high):0} m deep under {m.Over.name} at {m.at}, and a tunnel has to be {kTunnel:0} m deep");
            }
            return null;
        }

        /// <summary>How deep the deepest road lies below the land.</summary>
        internal static double Depth(Plan p) => p.tracks.Where(t => t.kind != Kind.Fixed).Max(t => Enumerable.Range(0, t.Count).Max(i => p.Ground(t, i) - t.y[i]));

        /// <summary>How far the road that was to lie on the ground is lifted off it, by its ramps or by the land beside them.</summary>
        internal static double Raised(Plan p)
        {
            if (p.limits.layers < 1) return 0; double r = 0;
            foreach (var t in p.tracks) if (Through(t) && Level((int)p.limits.layers, First(t)) == kOnGround) for (int i = 0; i < t.Count; i++) if (p.Counts(t, i)) r = Math.Max(r, t.y[i] - Math.Max(p.Low(t, i), p.Ground(t, i)));
            return r;
        }

        /// <summary>Which of the orders a finished plan has, or 0 when its through roads don't cross.</summary>
        public static int Of(Plan p)
        {
            if (p.winds || p.tracks.Any(t => t.kind == Kind.Main && t.name.EndsWith(" on", StringComparison.Ordinal))) return 0; // no highway runs through, or there is only one
            double least = Open(p) ? kDitch : kTunnel;
            foreach (var m in p.meetings)
            {
                if (m.same || !First(m.a) && !First(m.b)) continue; var o = First(m.a) ? m.b : m.a; if (First(o) || o.kind == Kind.Fixed || o.kind == Kind.Ramp && !Ends(p)) continue;
                var low = m.Under; bool deep = (m.aOver ? m.ib : m.ia).Max(i => low.y[i] - p.Ground(low, i)) <= -least; if (Between(p) && !o.level) continue;
                bool first = First(m.Over); if (Between(p) && !deep) { var second = p.tracks.First(t => t.kind == Kind.Main && !First(t)); var mid = p.meetings.FirstOrDefault(x => !x.same && (x.a == second || x.b == second) && (x.a.level || x.b.level)); if (mid != null) { var l = mid.Under; if (!l.level && (mid.aOver ? mid.ib : mid.ia).Max(i => l.y[i] - p.Ground(l, i)) <= -least) deep = true; } }
                if (Heaps(p)) return first ? kFirstRaised : kSecondRaised; return first ? deep ? Open(p) ? kSecondDitch : kSecondTunnel : kFirstOver : deep ? Open(p) ? kFirstDitch : kFirstTunnel : kSecondOver;
            }
            return 0;
        }

        /// <summary>Which of the orders comes next when one road goes up or down by one, or 0 when it can't: tunnel, ditch, ground, raised land, bridge. The other road makes way.</summary>
        public static int Step(int now, bool first, bool up, int[] can)
        {
            // For the first road from the bottom to the top. On the ground it lies under the other one, over its ditch or over its tunnel.
            var l = first ? new[] { kFirstTunnel, kFirstDitch, kSecondOver, kSecondRaised, kSecondDitch, kSecondTunnel, kFirstRaised, kFirstOver } : new[] { kSecondTunnel, kSecondDitch, kFirstOver, kFirstRaised, kFirstDitch, kFirstTunnel, kSecondRaised, kSecondOver };
            int at = Level(now, first); if (at == 0 || can == null) return 0; int to = at + (up ? 1 : -1);
            // Up from the ditch the other one comes over it, down from the bridge the other one goes under it.
            foreach (int next in up ? l : Enumerable.Reverse(l)) if (can.Contains(next) && (up ? Level(next, first) >= to : Level(next, first) <= to)) return next;
            return 0;
        }

        /// <summary>Where a road lies in one of the orders: kInTunnel to kOnBridge, or 0.</summary>
        public static int Level(int layers, bool first)
        {
            switch (layers)
            {
                case kSecondOver: return first ? kOnGround : kOnBridge; case kFirstOver: return first ? kOnBridge : kOnGround; case kFirstTunnel: return first ? kInTunnel : kOnGround;
                case kSecondTunnel: return first ? kOnGround : kInTunnel; case kFirstDitch: return first ? kInDitch : kOnGround; case kSecondDitch: return first ? kOnGround : kInDitch;
                case kFirstRaised: return first ? kOnRaised : kOnGround; case kSecondRaised: return first ? kOnGround : kOnRaised; default: return 0;
            }
        }

        // ---- down into the tunnel, and up again ----

        /// <summary>
        /// Lowers what the heights begin with (Plan.Low): each tunnel, and from there every road up again as fast as it may climb, over the joints to the
        /// roads that leave it there. A joint keeps one kind, as the game wants it: all of it in the open cutting, or all of it in the tunnel.
        /// </summary>
        internal static void Dig(Plan p)
        {
            p.sunk.Clear(); Lift(p); if (p.limits.layers < 1) return; if (p.limits.cut == 0) Land(p); // over a street in a cutting the highway stays as it is, on a bank or bridge of its own too
            if (!Digs(p)) return;
            var deep = p.tracks.Where(t => t.kind != Kind.Fixed).ToDictionary(t => t, t => Enumerable.Repeat(1e9, t.Count).ToArray()); double aim = Open(p) ? p.limits.clear + kSpare + (p.Uneven && p.limits.cut == 0 ? kAimUneven - kAim : 0) : Math.Max(p.Uneven ? kAimUneven : kAim, p.limits.clear);
            Func<Track, int, double> at = (t, i) => Math.Min(p.Base(t, i), deep[t][i]) - p.Ground(t, i);
            // Where a ramp joins the upper road it passes under nothing: dug there too, every right turn of a cloverleaf dived beside the highway that stays on the ground (owner's recording, 27 December 2026).
            foreach (var m in p.meetings) if (!m.same && Core(p, m)) Seed(p, deep, m, aim);
            var sides = p.tracks.Where(t => t.kind == Kind.Main).SelectMany(t => p.tracks.Where(o => o.kind == Kind.Main && o != t && o.name[0] == t.name[0]).Select(o => Tuple.Create(t, o))).ToList();
            // The trench is dug again for every order of the levels, and the highways stay where they are meanwhile.
            var beside = sides.ToDictionary(x => x, x =>
            {
                var lines = Tuple.Create(x.Item1.p, x.Item2.p); if (p.beside.TryGetValue(lines, out var known)) return known;
                return p.beside[lines] = Enumerable.Range(0, x.Item1.Count).Select(i => { int k = x.Item2.Index(x.Item2.Nearest(x.Item1.p[i])); return (x.Item2.p[k] - x.Item1.p[i]).Length < 45 ? k : -1; }).ToArray();
            });
            for (int turn = 0; turn < 60; turn++)
            {
                double moved = 0;
                foreach (var t in deep.Keys)
                {
                    var y = deep[t]; if (t.level) { double least = y.Min(); for (int i = 0; i < y.Length; i++) moved = Math.Max(moved, Down(y, i, least)); continue; }
                    for (int i = 1; i < y.Length; i++) moved = Math.Max(moved, Down(y, i, y[i - 1] + p.Rise(t, i))); for (int i = y.Length - 2; i >= 0; i--) moved = Math.Max(moved, Down(y, i, y[i + 1] + p.Rise(t, i + 1)));
                }
                foreach (var x in sides) { double[] a = deep[x.Item1], b = deep[x.Item2]; var k = beside[x]; for (int i = 0; i < a.Length; i++) if (k[i] >= 0) { moved = Math.Max(moved, Down(b, k[i], a[i])); } }
                foreach (var m in p.meetings)
                {
                    if (!m.same)
                    {
                        // A road that is there and lies on the ground: the trench has to be a tunnel under it. Further out it still passes above.
                        var f = m.a.kind == Kind.Fixed ? m.a : m.b.kind == Kind.Fixed ? m.b : null;
                        if (f == null)
                        {
                            // Two ramps in tunnels one above the other.
                            Track low = m.Under, up = m.Over; if (low.kind != Kind.Ramp || up.kind != Kind.Ramp) continue; int[] il = m.aOver ? m.ib : m.ia, iu = m.aOver ? m.ia : m.ib; double top = iu.Min(i => Math.Min(p.Base(up, i), deep[up][i])); if (iu.Min(i => at(up, i)) > -kTunnel) continue;
                            int wide = (int)Math.Ceiling(20 / low.step); for (int i = Math.Max(0, il.Min() - wide), e = Math.Min(low.Count - 1, il.Max() + wide); i <= e; i++) moved = Math.Max(moved, Down(deep[low], i, top - p.limits.clear - 0.5)); continue;
                        }
                        var t = f == m.a ? m.b : m.a; var it = f == m.a ? m.ib : m.ia;
                        if (m.aOver == (f == m.a) || it.Min(i => at(t, i)) > -2) continue; m.aOver = f == m.a; if (Math.Abs(f.y[(f == m.a ? m.ia : m.ib)[0]] - p.Ground(f.p[(f == m.a ? m.ia : m.ib)[0]])) < 5) { Seed(p, deep, m, aim); moved = 1; }
                        continue;
                    }
                    if (m.a.kind == Kind.Fixed || m.b.kind == Kind.Fixed || Stays(p, m.a) || Stays(p, m.b)) continue; double[] ya = deep[m.a], yb = deep[m.b];
                    for (int k = 0; k < m.ia.Length; k++) { double h = Math.Min(ya[m.ia[k]], yb[m.ib[k]]); moved = Math.Max(moved, Math.Max(Down(ya, m.ia[k], h), Down(yb, m.ib[k], h))); }
                    if (m.aside) continue;
                    int[] ra = Levels.Stretch(p, m, m.a, m.b, m.ia), rb = Levels.Stretch(p, m, m.b, m.a, m.ib); double lo = 1e9, hi = -1e9;
                    foreach (var r in new[] { Tuple.Create(m.a, ra), Tuple.Create(m.b, rb) }) for (int i = r.Item2[0]; i <= r.Item2[1]; i++) { double v = at(r.Item1, i); lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
                    double cutting = p.Uneven ? 5.8 : 5.3, tunnel = p.Uneven ? 13.3 : 12.6; bool cut = p.limits.cut > 0; if (lo > -1 || hi <= -cutting + 0.25 && (cut || lo > -11.3) || hi <= -tunnel + 0.1) continue;
                    double to = cut || lo > -11.3 ? cutting : tunnel;
                    foreach (var r in new[] { Tuple.Create(m.a, ra), Tuple.Create(m.b, rb) }) for (int i = r.Item2[0]; i <= r.Item2[1]; i++) moved = Math.Max(moved, Down(deep[r.Item1], i, p.Ground(r.Item1, i) - to));
                }
                if (moved < 0.01) break;
            }
            foreach (var x in deep) if (!Stays(p, x.Key) && x.Value.Min() < 1e8) p.sunk[x.Key] = Enumerable.Range(0, x.Key.Count).Select(i => Math.Min(p.Base(x.Key, i), x.Value[i])).ToArray();
        }

        /// <summary>From here down a road counts as one that lies in the ditch. In a raised interchange that is the land that it was worked out for, although the bottom of the ditch can lie above the real one.</summary>
        private static double Bed(Plan p, Track t, int i) => Math.Max(p.Ground(t, i), p.Real(t, i));

        /// <summary>
        /// Raises or lowers the highways and roads that are there with the rest: as far as ramps, extra lanes and other roads of the interchange need them, and from there back to where they run now, as steep as they may be.
        /// How far they go on until then, and whether they are too short for it, Plan.Built, Short and Lacks say as for any other bridge.
        /// </summary>
        private static void Lift(Plan p)
        {
            p.lifted.Clear(); if (p.real == null) return; double by = p.limits.raise; var there = p.tracks.Where(t => t.floor != null && (t.kind == Kind.Main || t.kind == Kind.Road && !t.level)).ToList(); var span = new Dictionary<Track, double[]>();
            foreach (var t in there)
            {
                p.Needs(t, false, out double lo, out double hi);
                foreach (var m in p.meetings) if (m.a.kind != Kind.Fixed && m.b.kind != Kind.Fixed && (m.a == t || m.b == t)) { var l = m.a == t ? m.ia : m.ib; lo = Math.Min(lo, t.Station(l.Min())); hi = Math.Max(hi, t.Station(l.Max())); }
                if (lo <= hi) span[t] = new[] { lo, hi };
            }
            foreach (var x in span)
            {
                // Both directions of a highway side by side.
                var t = x.Key; int a = t.Index(x.Value[0]), b = t.Index(x.Value[1]); foreach (var o in span) if (Plan.Opposite(t, o.Key)) foreach (double s in o.Value) { var at = o.Key.At(s, out _); double k = t.Nearest(at); if ((t.At(k, out _) - at).Length > 120) continue; a = Math.Min(a, t.Index(k)); b = Math.Max(b, t.Index(k)); }
                var y = t.floor.ToArray(); for (int i = a; i <= b; i++) y[i] += by;
                for (int i = b + 1; i < y.Length; i++) y[i] = by > 0 ? Math.Max(y[i], y[i - 1] - p.Rise(t, i)) : Math.Min(y[i], y[i - 1] + p.Rise(t, i)); for (int i = a - 1; i >= 0; i--) y[i] = by > 0 ? Math.Max(y[i], y[i + 1] - p.Rise(t, i + 1)) : Math.Min(y[i], y[i + 1] + p.Rise(t, i + 1));
                p.lifted[t] = y;
            }
        }

        /// <summary>A highway that is there on a bridge, and is to lie on the ground: down where the others cross it, and from there back to where it runs now.</summary>
        private static void Land(Plan p)
        {
            foreach (var t in p.tracks.Where(t => t.kind == Kind.Main && t.floor != null && Level((int)p.limits.layers, First(t)) == kOnGround))
            {
                var y = Enumerable.Repeat(1e9, t.Count).ToArray(); int more = (int)Math.Ceiling(25 / t.step); bool high = false;
                foreach (var m in p.meetings.Where(m => !m.same && (m.a == t || m.b == t) && m.a.kind != Kind.Fixed && m.b.kind != Kind.Fixed))
                {
                    var l = m.a == t ? m.ia : m.ib; for (int i = Math.Max(0, l.Min() - more), e = Math.Min(t.Count - 1, l.Max() + more); i <= e; i++) if (t.floor[i] - p.Ground(t, i) > 1) { Down(y, i, p.Ground(t, i)); high = true; }
                }
                if (!high) continue; for (int i = 1; i < y.Length; i++) Down(y, i, y[i - 1] + p.Rise(t, i)); for (int i = y.Length - 2; i >= 0; i--) Down(y, i, y[i + 1] + p.Rise(t, i + 1));
                p.sunk[t] = Enumerable.Range(0, t.Count).Select(i => Math.Min(t.floor[i], Math.Max(y[i], p.Ground(t, i)))).ToArray();
            }
        }

        /// <summary>The through road that stays on the ground.</summary>
        private static bool Stays(Plan p, Track t) => Through(t) && First(t) == FirstOver(p.limits.layers);

        private static void Seed(Plan p, Dictionary<Track, double[]> deep, Meeting m, double aim)
        {
            var t = m.Under; var l = m.aOver ? m.ib : m.ia; int[] r = Reach(m); int more = (int)Math.Ceiling(25 / t.step), room = (int)Math.Ceiling(kRoom / t.step);
            for (int i = Math.Max(0, Math.Min(l.Min() - more, r[0] - room)), e = Math.Min(t.Count - 1, Math.Max(l.Max() + more, r[1] + room)); i <= e; i++) Down(deep[t], i, Math.Min(p.Base(t, i), p.Ground(t, i)) - aim);
        }

        /// <summary>So much further than the road above a tunnel goes on, for the node that has to be in it on both sides (Pieces.Tunnels).</summary>
        private const double kRoom = 9;

        /// <summary>The first and the last place of the lower road that touch the upper one, also where that has two lanes more.</summary>
        internal static int[] Reach(Meeting m)
        {
            Track t = m.Under, o = m.Over; int[] l = m.aOver ? m.ib : m.ia, u = m.aOver ? m.ia : m.ib; double near = (t.width + o.width) / 2 + 10; int more = (int)Math.Ceiling(40 / o.step);
            int from = Math.Max(0, u.Min() - more), to = Math.Min(o.Count - 1, u.Max() + more); Func<int, bool> touches = i => { for (int k = from; k <= to; k++) if ((o.p[k] - t.p[i]).Length < near) return true; return false; };
            int lo = l.Min(), hi = l.Max(); while (lo > 0 && touches(lo - 1)) lo--; while (hi < t.Count - 1 && touches(hi + 1)) hi++; return new[] { lo, hi };
        }

        /// <summary>How high a road lies above the land at its lower border.</summary>
        private static double Height(Plan p, Track t, int i) { V side = V.Along(t.heading[i] + Math.PI / 2) * (t.width / 2); return t.y[i] - Math.Min(p.Ground(t.p[i] + side), p.Ground(t.p[i] - side)); }

        /// <summary>Whether a road is a tunnel at a place, over its whole width.</summary>
        internal static bool Deep(Plan p, Track t, int i) => Height(p, t, i) <= -kTunnel - 0.1;

        private static double Down(double[] y, int i, double h) { double d = y[i] - h; if (d <= 0) return 0; y[i] = h; return Math.Min(d, 100); }

        /// <summary>
        /// From this height above the land a road is sure to be a bridge for the game. It takes a piece for one when its start, middle or end is 8 m up
        /// (NetCompositionHelpers.GetElevationFlags). A lower one counts as a road on the ground, and that overlaps every road below that is no tunnel, however deep.
        /// </summary>
        private const double kBridge = 9;
        /// <summary>So much more on land that is not even: there the finished pieces and their borders differ a little from the line that the heights were worked out for.</summary>
        private const double kRough = 0.3;

        /// <summary>How high above the land the upper road has to be, because the lower one lies in an open cutting there: the game can't lead a road on the ground over that. Null when it need not.</summary>
        internal static double? Bridge(Plan p, Track low, int from, int to)
        {
            if (low.kind == Kind.Fixed || Shapes(p)) return null; double lo = 1e9, hi = -1e9; var g = p.Reals(low); for (int i = from; i <= to; i++) { double v = low.y[i] - g[i]; if (v < lo) lo = v; if (v > hi) hi = v; }
            return lo < -2 && hi > -kTunnel ? kBridge + (p.Uneven ? kRough : 0) : (double?)null;
        }

        /// <summary>A pillar above a tunnel stands on the ground: the road below is not in its way. With half a metre to spare, because the finished pieces differ a little.</summary>
        internal static bool Covered(Plan p, Track t, int i) => Digs(p) && !Open(p) && t.kind != Kind.Fixed && t.y[i] - p.Ground(t, i) <= -kTunnel - 0.5;

        /// <summary>The land beside a ditch as the game leaves it: level so far from the road, and from there up by so much per metre.</summary>
        internal const double kFlat = 2, kBank = 1.4;

        /// <summary>
        /// How high a road stands above what is below it, for its pillars and for the pieces that are bridges: the land, or the ditch of a road that it crosses.
        /// On raised land it is the road that it crosses, with the banks beside that, and nothing elsewhere.
        /// </summary>
        internal static double[] Rise(Plan p, Track t)
        {
            var r = new double[t.Count]; for (int i = 0; i < r.Length; i++) r[i] = t.y[i] - p.Real(t, i); if (!Shapes(p)) return r; bool heaps = Heaps(p); if (heaps) for (int i = 0; i < r.Length; i++) r[i] = Math.Min(0, r[i]);
            foreach (var m in p.meetings)
            {
                if (m.same || m.Over != t || m.Under.kind == Kind.Fixed && !heaps) continue; var low = m.Under; int[] u = m.aOver ? m.ia : m.ib, l = m.aOver ? m.ib : m.ia; int more = (int)Math.Ceiling(25 / t.step), beyond = (int)Math.Ceiling(40 / low.step);
                for (int i = Math.Max(0, u.Min() - more), e = Math.Min(t.Count - 1, u.Max() + more); i <= e; i++) for (int k = Math.Max(0, l.Min() - beyond), n = Math.Min(low.Count - 1, l.Max() + beyond); k <= n; k++)
                {
                    if (low.y[k] > t.y[i] - 4 || !heaps && low.y[k] > Bed(p, low, k) - 1) continue;
                    r[i] = Math.Max(r[i], t.y[i] - low.y[k] - kBank * Math.Max(0, (heaps ? Away(low.p[k] - t.p[i], V.Along(t.heading[i]), t.width / 2) : (low.p[k] - t.p[i]).Length) - low.width / 2 - kFlat));
                }
            }
            return r;
        }

        /// <summary>How far a place is from a road across its whole width: on a slant its border is over the other road long before its middle. by: from the middle of the road to the place.</summary>
        internal static double Away(V by, V way, double half)
        {
            double l = way.Length; if (l < 1e-6) return Math.Max(0, by.Length - half); double along = by.Dot(way) / l, side = Math.Max(0, Math.Abs(by.x * way.z - by.z * way.x) / l - half); return Math.Sqrt(along * along + side * side);
        }

        internal static double Rise(Plan p, Bit b, double t) => Rise(p, b.At(t), b.Height(t), b.At(Math.Min(1, t + 0.01)) - b.At(Math.Max(0, t - 0.01)), b.width / 2);

        /// <summary>The same for a place on a finished piece. way and half: its direction there and half its width, which count on raised land and where the whole interchange is lowered.</summary>
        internal static double Rise(Plan p, V at, double y, V way, double half)
        {
            double r = y - p.Real(at); if (!Shapes(p)) return r; bool heaps = Heaps(p), wide = heaps || Lowered(p); if (heaps) r = Math.Min(0, r);
            foreach (var low in p.tracks) if (low.kind != Kind.Fixed || heaps) for (int k = 0; k < low.Count; k++) if (low.y[k] <= y - 4 && (heaps || low.y[k] <= Bed(p, low, k) - 1)) r = Math.Max(r, y - low.y[k] - kBank * Math.Max(0, (wide ? Away(low.p[k] - at, way, half) : (low.p[k] - at).Length) - low.width / 2 - kFlat));
            return r;
        }
    }
}
