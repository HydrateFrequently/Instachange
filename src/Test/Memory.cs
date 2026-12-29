using System;
using System.Collections;
using System.Diagnostics;
using System.IO;

namespace Instachange
{
    // How much memory the game takes while a test runs. On 28 December 2026 big fast pulls filled many GB outside the game (tests/stage.sh). A pull that does so again ends the test before the computer is out of memory, and says in which case it was.
    public partial class TestSystem
    {
        /// <summary>So many MB more within one case are too much, and so many are too much over the whole test, after unused memory is given back.</summary>
        private const double kMostMore = 3000, kMostLeft = 1000;
        private const float kWeigh = 0.2f;

        private float m_WeighedAt;
        private double m_CaseBegan, m_CaseMost, m_ProcessMost, m_Most, m_StartedWith = -1;

        /// <summary>What the mod and the game hold in C#, where the solver's lists would be. Asking takes no time.</summary>
        private static double Held => GC.GetTotalMemory(false) / 1e6;
        /// <summary>The whole game, or 0 when the system does not say.</summary>
        private static double Process_ { get { try { using (var p = Process.GetCurrentProcess()) return p.WorkingSet64 / 1e6; } catch (Exception) { return 0; } } }

        private void BeginWeighing() { m_CaseBegan = m_CaseMost = Held; m_ProcessMost = 0; m_WeighedAt = 0; }

        /// <summary>In each frame. Null, or why the test has to stop.</summary>
        private string Weigh()
        {
            if (m_CaseDepth < 0 || Now - m_WeighedAt < kWeigh) return null; m_WeighedAt = Now; double now = Held; m_CaseMost = Math.Max(m_CaseMost, now); m_Most = Math.Max(m_Most, now); if (now - m_CaseBegan < kMostMore) return null;
            m_To.Add("the memory", Results.kFail, FormattableString.Invariant($"{m_CaseBegan:0} MB at the start of this case and now {now:0} MB")); m_Tool.Set("placed", 0); return "Stopped, because one case took too much memory";
        }

        /// <summary>One line for each case in a file of its own, written at once.</summary>
        private void EndWeighing()
        {
            m_CaseMost = Math.Max(m_CaseMost, Held); m_ProcessMost = Process_; try { File.AppendAllText(System.IO.Path.Combine(m_To.folder, "memory.txt"), FormattableString.Invariant($"{m_To.group} / {m_To.name}: {m_CaseBegan:0} MB, at most {m_CaseMost:0} MB, at the end {Held:0} MB, the whole game {m_ProcessMost:0} MB\n")); } catch (IOException e) { Mod.log.Warn("Test, memory: " + e.Message); }
        }

        /// <summary>What is still held after unused memory is given back: once after the first group, when all has been used, and at the end.</summary>
        private IEnumerator Left(bool last)
        {
            if (!last && m_StartedWith >= 0 || last && m_StartedWith < 0) yield break; yield return Frames(10); GC.Collect(); yield return Frames(10); GC.Collect(); double now = Held; if (!last) { m_StartedWith = now; m_Most = now; Setup("Memory", FormattableString.Invariant($"{now:0} MB in C# after the first group, the whole game {Process_:0} MB")); yield break; }
            m_To.group = "memory"; m_To.name = "over the whole test"; m_To.Is("it does not grow", now - m_StartedWith < kMostLeft, FormattableString.Invariant($"{m_StartedWith:0} MB at the start, at most {m_Most:0} MB, {now:0} MB at the end, the whole game {Process_:0} MB"));
        }
    }
}
