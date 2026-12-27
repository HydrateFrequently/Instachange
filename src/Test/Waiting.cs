using System;
using RampSolver;

namespace Instachange
{
    // One line in the log for each pull and each other change: how long the player waited, see Waits. Only in a build with GameTest, like everything in this folder.

    public partial class InterchangeTool
    {
        private readonly Waits m_Waits = new Waits();
        private Drawn m_WaitShown; private bool m_WaitOn = true;
        /// <summary>The size that was pulled, and what the mouse asked for when it was let go.</summary>
        private string m_WaitSize; private double m_WaitFor;

        partial void Noted(string what)
        {
            if (!m_WaitOn || TestSystem.Running) return;
            try
            {
                if (what == "let go")
                {
                    var h = m_Dragged.Value; string size = h.own != null && m_DragPlan.used.ContainsKey(h.own) ? h.own : h.knob; m_WaitSize = null; if (m_Snap == null && !OverRamp && h.knob != Drawn.kBend && h.knob != Settings.kStub && m_DragPlan.used.ContainsKey(size)) { m_WaitSize = size; m_WaitFor = Dragged(); }
                    m_Waits.LetGo(Now); return;
                }
                 if (what == "click") { m_Waits.Forget(); return; }
                bool pull = what == "pull"; string kind = pull ? "pull " + m_Dragged.Value.knob + (m_DragTrack != null ? " of " + m_DragTrack : "") + (m_Alone ? " with Shift" : "") : what.StartsWith("fix:", StringComparison.Ordinal) ? "slider " + what.Substring(4) : what == kSwitch ? "kind of ramp" : what == "arrow" ? "level arrow" : what;
                m_WaitShown = m_Drawn; m_WaitSize = null; Tell(m_Waits.Begin(Now, $"{(m_Drawn ?? Last)?.type ?? "no type yet"}, {kind}", pull, m_Drawn));
            }
            catch (Exception e) { Off(e); }
        }

        /// <summary>In each frame, before anything new is drawn.</summary>
        partial void Timed()
        {
            if (!m_WaitOn || !m_Waits.Runs) return;
            try
            {
                if (m_Aim == null && m_Dragged == null) { m_Waits.Forget(); return; }
                if (m_Dragged != null) { double far = (m_Hand - m_Pulled).Length; m_Waits.Hand(Now, far); }
                var f = new Waits.Frame { now = Now, shown = m_Drawn ?? m_WaitShown, solves = m_Planner.Busy, behind = Calm.Live.behind }; if (m_Drawn != null && m_Drawn != m_WaitShown) { f.jump = Calm.Jump(m_WaitShown, m_Drawn); m_WaitShown = m_Drawn; }
                if (m_Dragged == null) { if (m_WaitSize != null && m_Drawn != null && m_Drawn.used.TryGetValue(m_WaitSize, out double got)) f.behind = Math.Abs(got - m_WaitFor); f.builds = m_Placed && Buildable; f.rests = Rests; } string line = m_Waits.Step(f); if (line != null) { Calm.Live.after = m_Waits.After; Tell(line); }
            }
            catch (Exception e) { Off(e); }
        }

        private static void Tell(string line) { if (line != null) Mod.log.Info("Wait: " + line + "; " + TuneSystem.Values); }
        private void Off(Exception e) { m_WaitOn = false; Mod.log.Warn("waits: " + e); }
    }
}
