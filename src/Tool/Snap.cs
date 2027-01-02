using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// The end of a road while the player drags it. Close to the open end of another road it joins that one, if both are the same kind of road and a leg can bend into it. It stays there until it is
    /// pulled further away than it had to come, in any direction, so small moves do nothing. See docs/controls.md.
    /// </summary>
    internal sealed class Snap
    {
        /// <summary>So near the end has to come to another one, and so far it has to be pulled to come loose, in metres.</summary>
        public const double kSnap = 40, kLoose = 80;
        /// <summary>Further out no leg reaches: see Place.kMeet. And the most that the two roads may lie at an angle, as its cosine.</summary>
        private const double kFar = 1290, kAngle = 0.76, kAngleAlone = 0.5, kInLine = 0.998;
        /// <summary>A leg that bends alone finds its road only when it does not end further to the side than this, as the cosine: see Site.Leg.</summary>
        private const double kSideways = 0.72;
        /// <summary>The two directions of a highway end so far beside each other at most, and one so much further on. Ends that are closer to each other than the last are the same one.</summary>
        private const double kBeside = Mainline.kNearEnd, kAhead = 25, kSame = 35;
        /// <summary>Where a leg is looked along for open ends: no nearer to the middle than this, every so many metres.</summary>
        private const double kLeast = 150, kStep = 30;

        private readonly Choice m_Choice;
        private readonly Drawn m_Plan;
        private readonly Drawn.Handle m_Handle;
        private readonly Aim m_First;
        private readonly Action m_Back;
        /// <summary>How the two roads lay when it was taken.</summary>
        private readonly double m_Rotation, m_Angle;
        /// <summary>From where the end counts: see Drawn.From.</summary>
        private readonly V m_At;

        /// <summary>The end that it is joined to now, or null.</summary>
        public Aim.Link Link { get; private set; }
        /// <summary>The text that says why it does not join the end that it is close to, or null.</summary>
        public string No { get; private set; }
        /// <summary>Why it can't join the end that it is close to: it stands so far above or below that end that there is no room for the way down or up, or there is no room for another reason.</summary>
        public string Room()
        {
            double y = m_Handle.at.y; foreach (var r in m_Plan.roads) foreach (var p in new[] { r.curve[0], r.curve[3] }) if ((p.Flat - m_Handle.at.Flat).Length < kSame && Math.Abs(p.y - Link.y) > Math.Abs(y - Link.y)) y = p.y;
            double off = y - Link.y, way = (Link.at - m_Handle.at.Flat).Length; return Math.Abs(off) < kLevel || Math.Abs(off) < way * kGentle ? "SNAP_ROOM" : off > 0 ? "SNAP_HIGH" : "SNAP_LOW";
        }
        /// <summary>So many metres of height are never the reason, nor is a way with so little slope.</summary>
        private const double kLevel = 2, kGentle = 0.03;
        /// <summary>This leg bends alone (Shift): the interchange does not turn for it.</summary>
        public readonly bool alone;
        /// <summary>What its road does to reach another one.</summary>
        private readonly Legs m_Legs;
        /// <summary>It was joined when it was taken, and has come loose.</summary>
        public bool Loosened { get; private set; }
        /// <summary>It is joined to something else than when it was taken.</summary>
        public bool Changed => Loosened || Link != null && m_Handle.joins == null;

        /// <summary>plan: what is shown, and aim: the place, both when the end was taken.</summary>
        public Snap(Choice choice, Drawn plan, Drawn.Handle handle, Aim aim, bool alone = false, Legs legs = Legs.Curve)
        {
            // Where nothing fitted with an end joined, the plan before that is shown, and there it is free.
            m_Legs = legs; this.alone = alone && choice.Leads(plan, aim, handle); m_Choice = choice; m_Plan = plan; m_Handle = handle; m_At = handle.from ?? aim.at; m_First = handle.joins == null && aim.links.Any(l => l.end == handle.End) ? aim.Without(handle.End) : aim; m_Back = choice.Keep(); aim.Own(plan, choice); m_Rotation = choice.rotation; m_Angle = choice.angle; m_Back();
            if (handle.joins != null) Link = aim.links.FirstOrDefault(l => l.end == handle.End) ?? new Aim.Link { id = handle.joins.Value, end = handle.End, at = handle.at.Flat, y = handle.at.y };
        }

        /// <summary>Whether this end can join others: only one of a new road at a crossing of two, and the arm of a Y only where everything beside it bends along, or it would become a T.</summary>
        private bool Takes => m_Handle.street != null ? m_Choice.Bends(m_First, m_Handle) : m_First.second == null && (Rounds || m_Choice.Leads(m_Plan, m_First, m_Handle) || Whole);
        /// <summary>The end of a spiral: it goes round the circles until its road leads to the other one.</summary>
        private bool Rounds => m_Handle.phase != null;
        /// <summary>By how many degrees such an end has gone round in this pull, clockwise. It can be more than once.</summary>
        public double round;
        /// <summary>Where such an end is joined, it goes on round to there.</summary>
        public void GoRound() { if (Rounds && Link != null) m_Choice.GoRound(m_Plan, m_Handle, Turn(Link.at)); }
        private double Turn(V to) { m_Plan.Swing(m_Handle, to, out double turn, true); return turn + 360 * Math.Round((round - turn) / 360); }

        /// <summary>The end was pulled to this place.</summary>
        public void To(ICity city, V to)
        {
            No = null; if (Link != null && (to - Link.at).Length < kLoose) return;
            if (Link != null && m_Handle.joins != null) Loosened = true; Link = null; if (!Takes || (to - m_First.at).Length > kFar) return;
            var best = Nearest(city, to, out string no); No = no; if (best == null) return;
            if (Rounds) { double goes = Math.Atan2(m_Handle.goes.z, m_Handle.goes.x) - Turn(best.at) * Math.PI / 180; No = Math.Cos(goes - best.on) < kAngleAlone ? "SNAP_SHARP" : null; if (No == null) Link = best; return; }
            Put(best); double way = Way(), curve = Whole ? Curve : 0; V off = best.at - m_At;
            if (Whole) { No = Warp.Joins(m_At, way, curve, best.at, best.on, best.road || best.avenue && m_Handle.root != null /* see Place.Further */) ? null : "SNAP_SHARP"; if (No == null) Link = best; return; }
            // A road that stays straight only joins one that lies in the same line.
            if (m_Legs == Legs.Straight && (Math.Cos(way - best.on) < kInLine || off.Dot(V.Along(way)) < kInLine * off.Length)) { No = "SNAP_LINE"; return; }
            way -= curve * Around(off.Length, curve); No = Math.Cos(way - best.on) < (alone ? kAngleAlone : kAngle) || alone && off.Dot(V.Along(way)) < kSideways * off.Length || !Stumps.Bends(m_At, Way(), best.at, best.on, best.road, curve) ? "SNAP_SHARP" : null; if (No == null) Link = best;
        }

        /// <summary>Sets the choice to how it was when the end was taken, except for what is joined now, and gives the place for the question. How long the end is and how far it swings while it is free is not set here.</summary>
        public Aim Put() => Put(Link);

        private Aim Put(Aim.Link link)
        {
            m_Back(); if (link == null && !Loosened || link != null && m_Handle.joins != null && !Loosened) return m_First;
            var a = m_First.Own(m_Plan, m_Choice).Without(m_Handle.End); if (!alone) m_Choice.Unlead(m_Handle); if (link == null) return a; if (Rounds) { GoRound(); return a.With(link); }
            if (Whole && (m_Handle.street != null || !Ahead(link) || !m_Choice.Leads(m_Plan, m_First, m_Handle))) { link.leg = m_Handle.leg; link.root = m_Handle.root; link.arms = m_Handle.First && m_Handle.root == null && m_Plan.used.TryGetValue(Ends.kArms, out double arms) && arms < 179.5 ? arms : (double?)null; m_Choice.ArchInto(m_Plan, m_Handle, m_At, link.at); } else { link.leg = null; if (m_Legs == Legs.Straight || Whole) { m_Choice.Unbow(m_Handle); if (m_Handle.Curves) m_Choice.Bend(m_Handle.Second, m_Handle.Behind, 0); } if (alone || !s_Swings) m_Choice.Straight(m_Plan, m_Handle, m_At); else Swing(link.at); } return a.With(link);
        }

        /// <summary>
        /// A plan whose road ends stop close to open ends of other roads, or whose legs lie on them: each of those joins, as if it was pulled there with Shift, so the interchange neither turns nor
        /// moves (owner, 27 December 2026). Gives the place with them, or the same one when nothing is close enough, and sets the choice for the question. Everything else is held as the plan has it.
        /// </summary>
        public static Aim Close(ICity city, Choice choice, Drawn plan, Aim aim)
        {
            foreach (var h in plan.ends)
            {
                // From the end inwards, because a leg that lies on another road goes on beyond its open end.
                var s = new Snap(choice, plan, h, aim, true); V at = plan.From(h), leg = h.at.Flat - at; double far = leg.Length; for (double d = far; d > (h.street != null ? kStep : kLeast) && s.Link == null; d -= kStep) s.To(city, at + leg * (d / far));
                var to = s.Put(); if (s.Link == null) continue; aim = to; choice.Drag(plan, h, false, null);
            }
            return aim;
        }

        /// <summary>The leg bends with everything beside it: see Choice.Arch.</summary>
        public bool Bows => m_Legs == Legs.Curve && !alone && m_Choice.Bends(m_First, m_Handle);
        /// <summary>It joins another road that way too. One that was bent so stays bent when it is pulled alone.</summary>
        internal bool Whole => Bows || m_Handle.street != null || alone && m_Choice.Bowed(m_Handle);
        /// <summary>The open end lies in the line of this leg, so there is nothing to bend.</summary>
        private bool Ahead(Aim.Link to) { double way = Math.Atan2(m_Handle.way.z, m_Handle.way.x); return Math.Abs(Curve) < 1e-9 && Math.Abs((to.at - m_At).Dot(V.Right(way))) < 0.5 && Math.Cos(way - to.on) > 0.99999; }
        /// <summary>Until 28 December 2026 a road turned as a whole when its end was pulled to the side. R wanted it to bend instead, and the slider turns it. Kept until that was played.</summary>
        internal static readonly bool s_Swings = false;
        /// <summary>By how many radians its side turns to the right with each metre, and how long it is then up to a place so far away.</summary>
        private double Curve => m_Handle.street != null ? 0 : (m_Handle.Behind ? -1 : 1) * m_Choice.BendOf(m_Handle.Second, m_Handle.Behind) / 1000;
        private static double Around(double far, double curve) => Math.Abs(curve) < 1e-9 ? far : 2 * Math.Asin(Math.Min(1, far * Math.Abs(curve) / 2)) / Math.Abs(curve);

        /// <summary>The road swings so that its end points at a place, as far as its type allows. Not when its other end is joined.</summary>
        private void Swing(V to)
        {
            if (Still) return; V now = to - m_At; double turn = Math.Atan2(now.x * m_Handle.way.z - now.z * m_Handle.way.x, now.Dot(m_Handle.way)) * 180 / Math.PI;
            // A road that bends does not leave the crossing in the direction of its end, so there it counts from that.
            if (m_Handle.joins == null) m_Plan.Swing(m_Handle, to, out turn, true); m_Choice.Swing(!m_Handle.First, m_Rotation, m_Angle, turn);
        }
        private bool Still => m_Plan.snapped.Any(s => s.End != m_Handle.End && s.End[0] == m_Handle.End[0]);

        /// <summary>The direction in which the leg leaves the crossing with the choice as it is now.</summary>
        private double Way() => Math.Atan2(m_Handle.way.z, m_Handle.way.x) - (m_Choice.rotation - m_Rotation + (m_Handle.First ? 0 : m_Choice.angle - m_Angle)) * Math.PI / 180;

        // ---- the ends that are there ----

        private struct Open { public Segment road; public bool start; public V at, on; public double y; }

        /// <summary>The open end nearest to a place that a road of this kind can join, or null and the text that says why not.</summary>
        private Aim.Link Nearest(ICity city, V p, out string no)
        {
            no = null; bool road = m_Choice.Joins == "road" && !m_Handle.First, avenue = m_Handle.First && m_Choice.OnAvenue(m_First); var far = new V(kSnap + kBeside, kSnap + kBeside); var all = new List<Open>(); var taken = m_First.links.Where(l => l.end != m_Handle.End).Select(l => l.at).Concat(m_Plan.snapped.Where(s => s.End != m_Handle.End).Select(s => s.at.Flat)).ToList();
            foreach (var s in city.Near(p - far, p + far))
            {
                if (s.owned || !s.type.road || m_Handle.old != null && m_Plan.remove.Contains(s.id)) continue; // nor into the road itself that ends there
                foreach (bool start in new[] { true, false }) { var n = city.Node(start ? s.start : s.end); if (n.border || n.ends.Count != 1 || m_Handle.old != null && (n.at.Flat - m_Handle.old.Value).Length < kBeside) continue; all.Add(new Open { road = s, start = start, at = n.at.Flat, y = n.at.y, on = s.curve.Along(start ? 0 : 1) * (start ? 1 : -1) }); }
            }
            Aim.Link best = null; double near = kSnap; string why = null; double other = kSnap;
            foreach (var e in all)
            {
                V at = e.at; string wrong = null; double d = (e.at - p).Length;
                bool single = Sides.Is(m_Handle.End) && !Sides.Whole(m_Handle.End);
                if (!((road ? Street.Goes(e.road) || m_Handle.traffic != 0 && Street.One(e.road) && e.start == m_Handle.traffic > 0 /* its traffic goes on that way */ : avenue && Aim.Avenue(e.road)) || !single && Aim.Fast(e.road))) wrong = "SNAP_KIND";
                else if (Aim.Fast(e.road) && e.road.type.oneway)
                {
                    // The other direction ends beside it.
                    var twin = all.Where(o => o.start != e.start && o.road.type.oneway && Aim.Fast(o.road) && o.on.Dot(e.on) > 0.94 && (o.at - e.at).Length < kBeside && Math.Abs((o.at - e.at).Dot(e.on)) < kAhead && Right(e, o, city.Left)).OrderBy(o => (o.at - e.at).Length).Select(o => (Open?)o).FirstOrDefault();
                    if (twin == null || Aim.Line(city, e.road, 0.5, false, true) == null) wrong = "SNAP_ONE_WAY"; else { at = (e.at + twin.Value.at) * 0.5; d = Math.Min(d, (at - p).Length); }
                }
                if (taken.Any(t => (t - at).Length < kSame)) continue; if (wrong != null) { if (d < other) { other = d; why = wrong; } continue; }
                if (d >= near) continue; near = d; best = new Aim.Link { id = e.road.id, end = m_Handle.End, at = at, on = Math.Atan2(e.on.z, e.on.x), road = road, avenue = avenue, y = e.y };
            }
            if (best == null) no = why; return best;
        }

        /// <summary>Traffic that leaves the interchange, where a road starts, keeps to its side of the other one.</summary>
        private static bool Right(Open a, Open b, bool left) { V away = a.start ? a.at : b.at, back = a.start ? b.at : a.at; return (away - back).Dot(V.Right(Math.Atan2(a.on.z, a.on.x))) > 0 != left; }
    }
}
