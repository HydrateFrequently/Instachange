using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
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
            if (!m_WaitOn || TestSystem.Running && !TestSystem.Clock) return;
            try
            {
                if (what == "let go")
                {
                    var h = m_Dragged.Value; string size = h.own != null && m_DragPlan.used.ContainsKey(h.own) ? h.own : h.knob; m_WaitSize = null; if (m_Snap == null && !OverRamp && h.knob != Drawn.kBend && h.knob != Settings.kStub && m_DragPlan.used.ContainsKey(size)) { m_WaitSize = size; m_WaitFor = Dragged(); }
                    m_Waits.LetGo(Now); m_Reel?.LetGo(Now); return;
                }
                 if (what == "click") { m_Waits.Forget(); m_Reel = null; return; }
                bool pull = what == "pull"; string kind = pull ? "pull " + m_Dragged.Value.knob + (m_DragTrack != null ? " of " + m_DragTrack : "") + (m_Alone ? " with Shift" : "") : what.StartsWith("fix:", StringComparison.Ordinal) ? "slider " + what.Substring(4) : what == kSwitch ? "kind of ramp" : what == "arrow" ? "level arrow" : what;
                m_WaitShown = m_Drawn; m_WaitSize = null; if (m_Reeled == null && !TestSystem.Running) Record(pull); Tell(m_Waits.Begin(Now, $"{(m_Drawn ?? Last)?.type ?? "no type yet"}, {kind}", pull, m_Drawn));
            }
            catch (Exception e) { Off(e); }
        }

        /// <summary>In each frame, before anything new is drawn.</summary>
        partial void Timed()
        {
            if (!m_WaitOn) return;
            try
            {
                if (m_Reeled != null && m_Reeled.Land(new City(MainThreadSystem.Instance), kRowsAFrame)) { var reel = m_Reeled; string line = m_ReelLine; m_Reeled = null; Task.Run(() => Write(reel, line)); }
                if (!m_Waits.Runs) return;
                if (m_Aim == null && m_Dragged == null) { m_Waits.Forget(); return; }
                if (m_Dragged != null) { double far = (m_Hand - m_Pulled).Length; m_Waits.Hand(Now, far); m_Reel?.Mouse(Now, m_Hand); }
                var f = new Waits.Frame { now = Now, shown = m_Drawn ?? m_WaitShown, solves = m_Planner.Busy, behind = Calm.Live.behind }; if (m_Drawn != null && m_Drawn != m_WaitShown) { f.jump = Calm.Jump(m_WaitShown, m_Drawn); m_WaitShown = m_Drawn; m_Reel?.Drew(Now, m_Drawn); }
                if (m_Dragged == null) { if (m_WaitSize != null && m_Drawn != null && m_Drawn.used.TryGetValue(m_WaitSize, out double got)) f.behind = Math.Abs(got - m_WaitFor); f.builds = m_Placed && Buildable; f.rests = Rests; } string said = m_Waits.Step(f); if (said != null) { Calm.Live.after = m_Waits.After; Tell(said); if (TestSystem.Clock) { WaitedFor = m_Waits.After; WaitedShapes = m_Waits.Shapes; Waited = said; } if (m_Reel != null) { m_Reeled = m_Reel; m_ReelLine = said; m_Reel = null; } }
            }
            catch (Exception e) { Off(e); }
        }

        // ---- the pull in a file, to pull it again outside the game: see Reel ----

        private Reel m_Reel, m_Reeled; private string m_ReelLine;
        /// <summary>Rows of the land that are read in one frame once the pull is over, and how many files stay.</summary>
        private const int kRowsAFrame = 4, kReels = 200;
        private void Record(bool pull)
        {
            m_Reel = pull ? new Reel(Now, m_Aim, choice, m_DragPlan, m_Dragged.Value, m_Alone, m_Pulled) : null; m_Planner.Asking = q => m_Reel?.Asked(Now, q);
        }

        /// <summary>Beside the results of the tests, on this computer only. The oldest go.</summary>
        private static void Write(Reel reel, string line)
        {
            try
            {
                string to = System.IO.Path.Combine(Colossal.PSI.Environment.EnvPath.kUserDataPath, "ModsData", "Instachange", "pulls"); Directory.CreateDirectory(to); File.WriteAllText(System.IO.Path.Combine(to, "pull-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".json"), reel.Done(line).ToString(Formatting.None));
                foreach (string old in Directory.GetFiles(to, "pull-*.json").OrderByDescending(x => x, StringComparer.Ordinal).Skip(kReels)) File.Delete(old);
            }
            catch (Exception e) { Mod.log.Warn("a pull in a file: " + e.Message); }
        }

        private static void Tell(string line) { if (line != null) Mod.log.Info("Wait: " + line + "; " + TuneSystem.Values); }
        private void Off(Exception e) { m_WaitOn = false; Mod.log.Warn("waits: " + e); }
    }
}
