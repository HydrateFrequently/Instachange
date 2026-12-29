using System.Collections.Generic;
using System.Linq;

namespace Instachange
{
    /// <summary>
    /// Which plan of a search is shown. The solver does not know everything that the game refuses, so a plan with a better score can be one that cannot be
    /// built. The game's own word on each plan is kept here: after one that it refuses, the last one that it took comes back. Knows nothing of the game.
    /// </summary>
    internal sealed class Trials
    {
        /// <summary>How many plans of the finished search are tried while there is one that the game took. Each one it refuses is seen for some frames.</summary>
        private const int kTries = 2;

        private List<Drawn> m_Plans = new List<Drawn>();
        private readonly HashSet<string> m_Refused = new HashSet<string>();
        /// <summary>Those that the game took, the last one at the end.</summary>
        private readonly List<Drawn> m_Took = new List<Drawn>();
        private Drawn Good => m_Took.LastOrDefault();
        private Drawn m_Picked;
        /// <summary>While the search goes on the good one stays, because a better one was refused already.</summary>
        private bool m_Wait;
        private int m_Tried;

        /// <summary>The best first. The one that the game took is among them once the search is over.</summary>
        public IReadOnlyList<Drawn> Plans => m_Plans;
        /// <summary>The plan to show, or null.</summary>
        public Drawn Now { get; private set; }
        /// <summary>The search is over.</summary>
        public bool Done { get; private set; }
        /// <summary>The search is over and the game took none of its plans.</summary>
        public bool Stuck { get; private set; }
        /// <summary>The search is over and nothing else will be tried.</summary>
        public bool Settled { get; private set; }

        /// <summary>For a new question.</summary>
        public void Clear() { m_Plans = new List<Drawn>(); m_Refused.Clear(); m_Took.Clear(); m_Picked = null; Done = m_Wait = false; m_Tried = 0; Choose(); }

        /// <summary>The search goes on for the same question, because nothing was good enough.</summary>
        public void Again() { Done = m_Wait = false; m_Tried = 0; Choose(); }

        /// <summary>What the search has found: null for nothing new. done: it is over.</summary>
        public void Take(List<Drawn> plans, bool done)
        {
            // A plan that came before stays the same object, so that it is not drawn again.
            if (plans != null) { var known = m_Plans.Concat(new[] { Good, Now }).Where(p => p != null).ToList(); m_Plans = plans.Select(p => known.FirstOrDefault(k => k.key == p.key) ?? p).ToList(); m_Picked = null; }
            if (done && Good != null && !m_Plans.Contains(Good)) { if (m_Plans.Count >= Solving.kPlans) m_Plans.RemoveAt(m_Plans.Count - 1); m_Plans.Add(Good); }
            Done = done; Choose();
        }

        /// <summary>What the game says of a plan that it was shown. True when that is new.</summary>
        public bool Judge(Drawn plan, bool fits)
        {
            if (fits) { if (Good == plan) return false; m_Refused.Remove(plan.key); m_Took.Remove(plan); m_Took.Add(plan); Choose(); return true; }
            if (!m_Refused.Add(plan.key)) return false;
            if (!m_Took.Remove(plan) && Good != null) { m_Wait = true; if (Done) m_Tried++; }
            Choose(); return true;
        }

        /// <summary>The player goes to another plan of the same answer, which stays whatever the game says. False when there is none.</summary>
        public bool Step(int by)
        {
            int to = Which + by; if (to < 0 || to >= m_Plans.Count) return false; m_Picked = m_Plans[to]; Choose(); return true;
        }

        /// <summary>The place of the plan that is shown among all.</summary>
        public int Which => Now == null ? 0 : System.Math.Max(0, m_Plans.IndexOf(Now));

        private void Choose()
        {
            Stuck = false; Settled = Done; if (m_Picked != null) { Now = m_Picked; return; }
            if (m_Plans.Count == 0) { Now = Good; return; }
            if (Good != null && (Done ? m_Tried >= kTries : m_Wait)) { Now = Good; return; }
            var next = m_Plans.FirstOrDefault(p => !m_Refused.Contains(p.key)) ?? Good;
            Stuck = Done && next == null; Settled = Done && (next == null || next == Good); Now = next ?? m_Plans[0];
        }
    }
}
