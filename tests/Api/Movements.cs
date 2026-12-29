using System;
using System.Collections.Generic;
using System.Linq;
using Instachange;
using RampSolver;

/// <summary>The rules of every junction of a plan as text: what docs/movements.md shows, and what one looks at when a type is new.</summary>
internal static class Movements
{
    /// <summary>A place on the compass, for an arm.</summary>
    private static string To(V v) => new[] { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" }[(int)Math.Round((Math.Atan2(v.x, v.z) * 180 / Math.PI + 360) / 45) % 8];

    private static string Name(Rules.Meeting m, Rules.Arm a) => a.track == null ? "the road that was there" : m.arms.Count(b => b.track == a.track) > 1 && (a.Two || a.track.StartsWith("road")) ? "road " + To(a.way) : a.track;

    public static IEnumerable<string> Of(Drawn d, Rules r)
    {
        foreach (var m in r.meetings.Where(m => m.arms.Count > 2))
        {
            var p = d.nodes[m.node].at.Flat; yield return FormattableString.Invariant($"at {p.x:0}, {p.z:0}{(m.Junction ? " (junction)" : "")}{(d.lights.Contains(m.node) ? " with lights" : m.calm ? " without lights" : "")}");
            for (int i = 0; i < m.arms.Count; i++)
            {
                var a = m.arms[i]; if (!a.comes) continue; string to = string.Join(", ", Enumerable.Range(0, m.arms.Count).Where(j => m.may[i, j]).Select(j => Name(m, m.arms[j]) + Turn(Rules.Angle(a, m.arms[j]))));
                var ban = a.road < 0 ? Rules.Turn.None : a.starts ? r.banFrom[a.road] : r.banTo[a.road]; yield return $"  from {Name(m, a)}: {to}{(m.gives[i] == Rules.Way.None ? "" : "; " + m.gives[i].ToString().ToLowerInvariant())}{(ban == Rules.Turn.None ? "" : "; bans " + ban)}";
            }
            if (m.phases != null) foreach (var f in m.phases) yield return "  green: " + string.Join(", ", Enumerable.Range(0, m.arms.Count).Where(i => f.go[i] != Rules.Turn.None).Select(i => Name(m, m.arms[i]) + (f.go[i] == (Rules.Turn)7 ? "" : " " + f.go[i]))) + "; walk: " + string.Join(", ", Enumerable.Range(0, m.arms.Count).Where(i => f.walk[i]).Select(i => Name(m, m.arms[i])));
        }
        foreach (var g in r.flow.groups)
        {
            Func<Rules.Meeting, string> at = m => { var p = d.nodes[m.node].at.Flat; return FormattableString.Invariant($"{p.x:0}, {p.z:0}"); }; yield return $"round of lights at {string.Join(" and at ", g.members.Select(at))}";
            foreach (var s in g.stages) yield return FormattableString.Invariant($"  phases {string.Join(" and ", s.phase.Select(k => k + 1))}: {s.least} to {s.most} s, {s.stretch:0.#} s for each car a second{(s.linked ? "; the next one follows" : "")}");
        }
        foreach (var m in r.meetings.Where(m => m.arms.Count > 2)) for (int i = 0; i < m.arms.Count; i++)
        {
            var p = d.nodes[m.node].at.Flat; if (r.flow.Apart(m, i) && m.arms[i].lanes > 1) yield return FormattableString.Invariant($"lanes only for the turn at {p.x:0}, {p.z:0} from {Name(m, m.arms[i])}");
            if (r.flow.Kept(m, i) > 0) for (int k = 0; k < m.arms.Count; k++) if (m.may[k, i] && !m.arms[k].Two && Rules.Across(m.arms[k], m.arms[i], m.left)) yield return FormattableString.Invariant($"beside the turning lanes at {p.x:0}, {p.z:0} from {Name(m, m.arms[k])} to {Name(m, m.arms[i])}");
        }
    }

    private static string Turn(double angle) => Math.Abs(angle) < 21 ? " (straight)" : angle > 0 ? $" ({angle:0} left)" : $" ({-angle:0} right)";
}
