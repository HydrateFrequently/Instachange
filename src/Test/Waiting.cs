using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RampSolver;

namespace Instachange
{
    // One line in the log for each pull and each other change: how long the player waited, see Waits. And both in a file, see Reel. Only in a build with GameTest, like everything in this folder.

    public partial class InterchangeTool
    {
        private readonly Waits m_Waits = new Waits();
        private Drawn m_WaitShown; private bool m_WaitOn = true;
        /// <summary>The search is over, nothing else will be tried, and the game has said what it thinks of what is shown. Where nothing fitted and a pull still goes back to a shape that did, it is not over: the log said "can't be built" of two pulls that ended well.</summary>
        internal bool Rests => m_Aim != null && Fresh && !m_Relax && !choice.Switching && !m_Planner.Waited && (m_Trials.Settled || m_Trials.Plans.Count == 0) && (Plan == null ? Refused != null && m_Reached == null && m_Else == null && !(m_Wait.On && m_Home != null) : Shown && m_Frames >= 8);
        /// <summary>The line that the log got last about a wait, and its seconds after letting go. Only while TestSystem.Clock is on.</summary>
        internal string Waited; internal double WaitedFor; internal int WaitedShapes;
        /// <summary>The size that was pulled, and what the mouse asked for when it was let go.</summary>
        private string m_WaitSize; private double m_WaitFor;
        /// <summary>The same for the end of a road, and where the mouse wanted it. Without that the log kept the distance from the last frame of the pull, before the shape came after it.</summary>
        private string m_WaitEnd; private V m_WaitTo;

        partial void Noted(string what)
        {
            if (!m_WaitOn || TestSystem.Running && !TestSystem.Clock) return;
            try
            {
                if (what == "let go")
                {
                    var h = m_Dragged.Value; string size = h.own != null && m_DragPlan.used.ContainsKey(h.own) ? h.own : h.knob; m_WaitSize = null; if (m_Snap == null && !OverRamp && h.knob != Drawn.kBend && h.knob != Settings.kStub && m_DragPlan.used.ContainsKey(size)) { m_WaitSize = size; m_WaitFor = Dragged(); }
                    m_WaitEnd = h.knob == Settings.kStub ? h.own : null; m_WaitTo = m_Snap?.Link != null ? m_Snap.Link.at : h.at.Flat + (m_Hand - m_Pulled); if (m_WaitEnd != null && m_Snap?.Link == null && Legs == Legs.Straight && m_Snap?.alone != true && !Turns(h)) { V way = Straightened(h).way, at = m_DragPlan.aim.at; m_WaitTo = at + way * (m_WaitTo - at).Dot(way); }
                    m_Waits.LetGo(Now); m_Reel?.LetGo(Now); return;
                }
                 if (what == "click") { m_Waits.Forget(); m_Reel = null; return; }
                bool pull = what == "pull"; string kind = pull ? "pull " + m_Dragged.Value.knob + (m_DragTrack != null ? " of " + m_DragTrack : "") + (m_Alone ? " with Shift" : "") : what.StartsWith("fix:", StringComparison.Ordinal) ? "slider " + what.Substring(4) : what == kSwitch ? "kind of ramp" : what == "arrow" ? "level arrow" : what;
                m_WaitShown = m_Drawn; m_WaitSize = m_WaitEnd = null; string line = $"{(m_Drawn ?? Last)?.type ?? "no type yet"}, {kind}"; bool same = m_Waits.Same(line, pull); Stepped(); string cut = m_Waits.Begin(Now, line, pull, m_Drawn); Tell(cut);
                if (same) { m_Stepped = m_Reel != null; return; }
                // Who goes on before it rests has waited long already, so that one is kept too.
                if (cut != null) Shelve(cut); m_Reel = null; if (!TestSystem.Running) Record(what, pull);
            }
            catch (Exception e) { Off(e); }
        }

        /// <summary>In each frame, before anything new is drawn.</summary>
        partial void Timed()
        {
            if (!m_WaitOn) return;
            try
            {
                Stepped(); if (m_Kept.Count > 0 && m_Kept[0].reel.Land(new City(MainThreadSystem.Instance), kRowsAFrame)) { var one = m_Kept[0]; m_Kept.RemoveAt(0); Task.Run(() => Write(one)); }
                if (!m_Waits.Runs) return;
                if (m_Aim == null && m_Dragged == null) { m_Waits.Forget(); return; }
                if (m_Dragged != null) { double far = (m_Hand - m_Pulled).Length; m_Waits.Hand(Now, far); m_Reel?.Mouse(Now, m_Hand); }
                var f = new Waits.Frame { now = Now, shown = m_Drawn ?? m_WaitShown, solves = m_Planner.Waited, behind = Calm.Live.behind }; if (m_Drawn != null && m_Drawn != m_WaitShown) { f.jump = Calm.Jump(m_WaitShown, m_Drawn); m_WaitShown = m_Drawn; m_Reel?.Drew(Now, m_Drawn); }
                if (m_Dragged == null) { if (m_WaitSize != null && m_Drawn != null && m_Drawn.used.TryGetValue(m_WaitSize, out double got)) f.behind = Math.Abs(got - m_WaitFor); if (m_WaitEnd != null && m_Drawn != null) foreach (var end in m_Drawn.ends.Where(x => x.own == m_WaitEnd)) f.behind = (end.at.Flat - m_WaitTo).Length; f.builds = m_Placed && Buildable; f.rests = Rests; if (m_TurnFrom != null) { m_Waits.Goes(Now); f.builds = f.rests = false; } } string said = m_Waits.Step(f); if (said != null) { Calm.Live.after = m_Waits.After; Tell(said); if (TestSystem.Clock) { WaitedFor = m_Waits.After; WaitedShapes = m_Waits.Shapes; Waited = said; } Shelve(said); }
            }
            catch (Exception e) { Off(e); }
        }

        // ---- pulls and other changes in files, to make them again outside the game: see Reel ----

        private sealed class Kept { public Reel reel; public string line, name; }
        /// <summary>The one that goes on now, and those that are over until their land is read. Many can come one after the other, so only so many wait.</summary>
        private Reel m_Reel; private readonly List<Kept> m_Kept = new List<Kept>(); private const int kWait = 5; private JObject m_LastAsked;
        /// <summary>Something was set since the last frame, or the whole is being turned: see Reel.Step.</summary>
        private bool m_Stepped;
        /// <summary>Rows of the land that are read in one frame once it is over, and how many files of each name stay.</summary>
        private const int kRowsAFrame = 4, kReels = 200;
        private void Record(string what, bool pull)
        {
            var plan = m_Drawn ?? Last; if (pull) m_Reel = new Reel(Now, m_Aim, choice, m_DragPlan, m_Dragged.Value, m_Alone, m_Pulled); else if (what != "placed" && m_Aim != null && plan != null) { m_Reel = new Reel(Now, m_Aim, choice, plan, what, what == "arrow" ? m_Over : null, what == kSwitch ? m_DragTrack : null); m_Stepped = true; }
            m_Planner.Asking = q => { m_LastAsked = q; m_Reel?.Asked(Now, q); };
        }

        /// <summary>What was set since the last look at it.</summary>
        private void Stepped() { if (!m_Stepped) return; m_Reel?.Step(Now, choice); if (m_TurnFrom == null) m_Stepped = false; }
        private void Shelve(string line) { if (m_Reel != null && m_Kept.Count(x => x.name != kRefused) < kWait) m_Kept.Add(new Kept { reel = m_Reel, line = line, name = m_Reel.Pulls ? "pull-" : "change-" }); m_Reel = null; m_Stepped = false; }
        private const string kRefused = "refused-";

        /// <summary>Beside the results of the tests, on this computer only. The oldest go.</summary>
        private static void Write(Kept one)
        {
            string name = one.name;
            try
            {
                string to = System.IO.Path.Combine(Colossal.PSI.Environment.EnvPath.kUserDataPath, "ModsData", "Instachange", "pulls"); Directory.CreateDirectory(to); File.WriteAllText(System.IO.Path.Combine(to, name + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".json"), one.reel.Done(one.line).ToString(Formatting.None));
                foreach (string old in Directory.GetFiles(to, name + "*.json").OrderByDescending(x => x, StringComparer.Ordinal).Skip(kReels)) File.Delete(old);
            }
            catch (Exception e) { Mod.log.Warn("a pull, a change or a refused shape in a file: " + e.Message); }
        }

        private static void Tell(string line) { if (line != null) Mod.log.Info("Wait: " + line + "; " + TuneSystem.Values); }
        private void Off(Exception e) { m_WaitOn = false; Mod.log.Warn("waits: " + e); }
    }
}
