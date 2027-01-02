using System;
using System.Collections.Generic;

namespace Instachange
{
    /// <summary>
    /// What the player changed while shaping one interchange, so that it can be taken back one change at a time. A slider that moves is one change, however
    /// often it reports. Knows nothing of the game.
    /// </summary>
    internal sealed class Steps
    {
        /// <summary>One change. before: everything the player had set, as text. back: puts that back.</summary>
        private sealed class Step { public string name, before; public Action back; public double at; }

        private const int kMost = 100;
        /// <summary>The same slider within so many seconds is still the same change.</summary>
        private const double kSame = 1.5;

        private readonly List<Step> m_All = new List<Step>();
        private Step m_Open;

        public bool Any => m_All.Count > 0;
        public int Count => m_All.Count;
        /// <summary>The change that began last has changed no setting so far.</summary>
        public bool Same(string now) => m_Open != null && m_Open.before == now;

        /// <summary>Right before a change, or when a point is taken. Without an End it counts for nothing.</summary>
        public void Begin(string name, string before, Action back) { m_Open = new Step { name = name, before = before, back = back }; }

        /// <summary>Right after it. now: everything the player has set by then. slides: it comes from a slider, which reports many times for one change.</summary>
        public void End(string now, double seconds, bool slides = false)
        {
            var s = m_Open; m_Open = null; if (s == null || s.before == now) return; s.at = seconds; var last = Any ? m_All[m_All.Count - 1] : null;
            if (slides && last != null && last.name == s.name && seconds - last.at < kSame) { last.at = seconds; if (last.before == now) m_All.RemoveAt(m_All.Count - 1); return; }
            m_All.Add(s); if (m_All.Count > kMost) m_All.RemoveAt(0);
        }

        /// <summary>The last change came to nothing, if it was this one.</summary>
        public void Drop(string name) { if (Any && m_All[m_All.Count - 1].name == name) m_All.RemoveAt(m_All.Count - 1); }

        /// <summary>Takes back the last change. False when there is none.</summary>
        public bool Back() { m_Open = null; if (!Any) return false; var s = m_All[m_All.Count - 1]; m_All.RemoveAt(m_All.Count - 1); s.back(); return true; }

        public void Clear() { m_Open = null; m_All.Clear(); }

        /// <summary>Settings that a slider moves, or an arrow that runs on while it is held. The others change with one click.</summary>
        public static bool Slides(string name) => name == "angle" || name == "rotation" || name == "gap" || name == "bend" || name == "secondBend" || name == "size" || name == "highway" || name == "lanes" || name == "roadLanes" || name == "spokes" || name.StartsWith("fix:", StringComparison.Ordinal);
    }
}
