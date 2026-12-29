using System.Collections.Generic;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// A double click counts as one click: the same rule for the map, the panels and the key (owner, 26 December 2026). Whoever goes on clicking quickly wants more, so in a longer row one click counts in each kApart.
    /// A click somewhere else always counts. Knows nothing of the game.
    /// </summary>
    internal sealed class Once
    {
        /// <summary>So many seconds have to lie between two clicks. As short as it can be: whoever clicks twice on purpose shall not have to wait (owner: what slows down is bad).</summary>
        public const double kApart = 0.25;
        /// <summary>A click no further than this from the last one is at the same place, on a screen 1080 high: a hand that shakes doesn't hit the same pixel twice.</summary>
        public const double kPlace = 24;

        private struct Press { public V at; public double counted; public int frame; }
        private readonly Dictionary<string, Press> m_Last = new Dictionary<string, Press>();

        /// <summary>
        /// Whether this press counts. Ask once for each press. The time runs from the last one that counted.
        /// what: the button or key. at: where the pointer is, on a screen 1080 high. On a slow computer two quick clicks can come in two frames that are further apart than that time.
        /// So one in the very next frame never counts: the player can't have seen yet what the first one did.
        /// </summary>
        public bool Counts(string what, V at, double seconds, int frame)
        {
            bool again = m_Last.TryGetValue(what, out var last) && (at - last.at).Length <= kPlace && (seconds - last.counted < kApart || frame - last.frame <= 1);
            m_Last[what] = new Press { at = at, counted = again ? last.counted : seconds, frame = frame }; return !again;
        }
    }
}
