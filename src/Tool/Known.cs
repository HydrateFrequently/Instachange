using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Instachange
{
    /// <summary>
    /// The shapes that searches found and the game took, by place and by all that the player had set. The same settings at the same place give the same shape again, so a reset only has to ask whether it still fits
    /// (owner's game, 28 December 2026: a reset took 2.7 to 5.2 seconds, because it searched anew for the shape that it had before).
    /// </summary>
    internal sealed class Known
    {
        private struct Shape { public Aim aim; public string told; public Drawn plan; }

        private readonly List<Shape> m_All = new List<Shape>();
        private const int kMost = 30;

        /// <summary>A plan stands, and the game has said whether it takes it. While sizes are held it is only one step on the way from another shape.</summary>
        public void Judged(Choice choice, Aim aim, Drawn plan, bool fits)
        {
            if (aim == null || plan == null) return; if (!fits) { m_All.RemoveAll(x => x.plan.key == plan.key); return; }
            if (choice.Holds || plan.Broken) return; string told = choice.Told(); if (m_All.Exists(x => x.told == told && x.aim.Same(aim))) return; if (m_All.Count >= kMost) m_All.RemoveAt(0); m_All.Add(new Shape { aim = aim, told = told, plan = plan });
        }

        /// <summary>The question for the shape that belongs to what is set now, with every size as it was, or null when there was none yet.</summary>
        public JObject Ask(Choice choice, Aim aim)
        {
            if (choice.Holds || m_All.Count == 0) return null; string told = choice.Told(); int i = m_All.FindLastIndex(x => x.told == told && x.aim.Same(aim)); if (i < 0) return null;
            var q = choice.AskAs(aim, m_All[i].plan); q["nearest"] = false; return q;
        }
    }
}
