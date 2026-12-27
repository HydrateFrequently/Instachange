using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Instachange
{
    /// <summary>
    /// How long a player waits: one line for each pull and for each other change, for the log (owner, 27 December 2026: "we need more in game data"). Only in a build with GameTest. Knows nothing of the game, and no line says where on the map something was.
    /// </summary>
    internal sealed class Waits
    {
        /// <summary>What is known in one frame. shown: the shape that is drawn. behind: how many metres it lies behind the mouse. jump: how far a road has moved in it since the frame before.</summary>
        public struct Frame { public double now, behind, jump; public object shown; public bool solves, rests, builds; }

        private string m_What; private bool m_Pull; private int m_Changes, m_Frames; private double m_From, m_Last, m_LetGo = -1, m_First = -1, m_Changed, m_Still, m_Solver, m_Slowest, m_Jump, m_Behind, m_Metres, m_Hand; private object m_Shown;
        /// <summary>So many metres behind the mouse a shape that doesn't change stands still, and after so many seconds without an end a wait is given up.</summary>
        private const double kBehind = 3, kLong = 30;

        /// <summary>A line that tells of nothing else follows no later than this.</summary>
        public bool Runs => m_What != null;

        /// <summary>This would only be the next step of the change that is waited for.</summary>
        public bool Same(string what, bool pull) => Runs && !pull && !m_Pull && m_What == what;

        /// <summary>Something is taken in the hand (pull) or changed at once. The same slider moved on is still one change. Gives the line of what had not come to rest yet, or null.</summary>
        public string Begin(double now, string what, bool pull, object shown)
        {
            if (Same(what, pull)) { m_Changes++; Shapes = 0; m_LetGo = now; m_Solver = 0; return null; }
            string cut = Runs && (m_Pull ? m_LetGo >= 0 : true) ? Line(m_Last, "not at rest before the next change") : null;
            m_What = what; m_Pull = pull; m_Changes = 1; Shapes = 0; m_Frames = 0; m_From = m_Last = m_Changed = now; m_LetGo = pull ? -1 : now; m_First = -1; m_Still = m_Solver = m_Slowest = m_Jump = m_Behind = m_Metres = m_Hand = 0; m_Shown = shown; return cut;
        }

        /// <summary>The mouse has gone so many metres from where it took hold.</summary>
        public void Hand(double now, double metres) { if (Math.Abs(metres - m_Metres) > 0.5) { m_Metres = metres; m_Hand = now; } }
        public void LetGo(double now) { if (m_Pull && Runs) m_LetGo = now; }
        /// <summary>The change still goes on, because the mouse button is held.</summary>
        public void Goes(double now) { if (!Runs || m_Pull) return; m_LetGo = now; m_Solver = 0; Shapes = 0; }
        /// <summary>It was only a click.</summary>
        public void Forget() { m_What = null; }

        /// <summary>The line once everything rests, otherwise null.</summary>
        public string Step(Frame f)
        {
            if (!Runs) return null; double step = f.now - m_Last; m_Last = f.now; m_Frames++; m_Slowest = Math.Max(m_Slowest, step); m_Behind = f.behind;
            if (m_LetGo >= 0 && f.solves) m_Solver += step;
            if (f.shown != m_Shown) { m_Shown = f.shown; Shapes++; m_Jump = Math.Max(m_Jump, f.jump); if (m_First < 0) m_First = f.now - m_From; m_Changed = f.now; }
            else if (m_Pull && m_LetGo < 0) { if (f.behind < kBehind) m_Changed = f.now; m_Still = Math.Max(m_Still, f.now - m_Changed); }
            if (m_LetGo < 0) return null; if (f.builds) return Line(f.now, "can be built"); if (f.rests) return Line(f.now, "can't be built"); return f.now - m_LetGo > kLong ? Line(f.now, "given up") : null;
        }

        /// <summary>The seconds that the last wait took after letting go, or that this one has taken so far.</summary>
        public double After { get; private set; }
        /// <summary>How many shapes were drawn, one after the other, since the last change. With one, the first that came is the one that stays.</summary>
        public int Shapes { get; private set; }

        private string Line(double now, string end)
        {
            Func<double, string, string> n = (v, form) => v.ToString(form, CultureInfo.InvariantCulture); double after = After = Math.Max(0, now - m_LetGo), solver = Math.Min(after, m_Solver); var r = new List<string> { m_What };
            if (m_Pull) { r.Add($"mouse {n(m_Metres, "0")} m in {n(Math.Max(0, m_Hand - m_From), "0.00")} s, held {n(m_LetGo - m_From, "0.00")} s"); r.Add($"first change {(m_First < 0 ? "none" : n(m_First, "0.00") + " s")}"); r.Add($"longest standstill {n(m_Still, "0.00")} s"); } else if (m_Changes > 1) r.Add($"{m_Changes} steps in {n(m_LetGo - m_From, "0.00")} s");
            r.Add($"{(m_Pull ? "after letting go" : "wait")} {n(after, "0.00")} s (solver {n(solver, "0.00")}, game {n(after - solver, "0.00")})"); if (m_Pull) r.Add($"{n(m_Behind, "0")} m short");
            r.Add($"largest jump {n(m_Jump, "0")} m"); if (!m_Pull && Shapes > 1) r.Add($"{Shapes} shapes, one after the other"); r.Add(end); r.Add($"{n(m_Last > m_From ? m_Frames / (m_Last - m_From) : 0, "0")} frames a second, slowest {n(m_Slowest * 1000, "0")} ms"); m_What = null; return string.Join("; ", r);
        }
    }
}
