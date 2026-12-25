using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Instachange
{
    /// <summary>
    /// Looks for plans beside the game, one question at a time. The tool starts it and asks each frame what is new; a new question ends the one before.
    /// It goes through Api, as other mods do, so both get the same answers.
    /// </summary>
    internal sealed class Planner
    {
        private sealed class Search { public Aim aim; public double rotation; public readonly CancellationTokenSource stop = new CancellationTokenSource(); }

        private readonly object m_Lock = new object();
        private Search m_Now;
        private List<Drawn> m_New;
        private bool m_Done;
        private string m_Code, m_Text; private int m_Missing;

        public bool Busy { get { lock (m_Lock) return m_Now != null && !m_Done; } }

        public void Start(JObject question, Aim aim, double rotation)
        {
            var s = new Search { aim = aim, rotation = rotation };
            lock (m_Lock) { m_Now?.stop.Cancel(); m_Now = s; m_New = null; m_Done = false; m_Code = m_Text = null; m_Missing = 0; }
            Run(s, question.ToString(Formatting.None));
        }

        public void Stop() { lock (m_Lock) { m_Now?.stop.Cancel(); m_Now = null; m_New = null; m_Done = false; m_Code = null; } }

        private async void Run(Search s, string question)
        {
            string text;
            try { text = await Api.Solve(question, better => Take(s, better, false), s.stop.Token).ConfigureAwait(false); Take(s, text, true); }
            catch (Exception e) { Solving.warn("tool: " + e); lock (m_Lock) if (m_Now == s) { m_Code = "fault"; m_Done = true; } }
        }

        private void Take(Search s, string text, bool done)
        {
            if (s.stop.IsCancellationRequested) return;
            var o = JObject.Parse(text); var plans = o["plans"].Select(p => Drawn.Of(p, s.aim, s.rotation)).ToList(); string code = null, why = null; int missing = 0;
            if (done && plans.Count == 0)
            {
                // The reason that is nearest to a solution: what lacks only some metres comes first.
                var r = (o["problems"] ?? new JArray()).Concat(o["refused"] ?? new JArray()).OrderBy(x => (int?)x["missing_m"] ?? int.MaxValue).FirstOrDefault();
                code = (string)r?["code"] ?? "no_fit"; missing = (int?)r?["missing_m"] ?? 0;
                if (r != null) why = (r["type"] == null ? "" : r["type"] + ": ") + r["text"];
            }
            lock (m_Lock) { if (m_Now != s) return; if (plans.Count > 0) m_New = plans; m_Done = done; m_Code = code; m_Text = why; m_Missing = missing; }
        }

        /// <summary>Plans that came since the last call, best first, or null.</summary>
        public List<Drawn> News() { lock (m_Lock) { var r = m_New; m_New = null; return r; } }

        /// <summary>Why there is no plan, as a code of docs/interface.md, or null. text: the solver's own sentence.</summary>
        public string Refused(out int missing, out string text) { lock (m_Lock) { missing = m_Missing; text = m_Text; return m_Done ? m_Code : null; } }
    }
}
