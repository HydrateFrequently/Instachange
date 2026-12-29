using RampSolver;

namespace Instachange
{
    /// <summary>The pointer of a test: where it is and what it presses. See InterchangeTool.hand and docs/testing.md.</summary>
    internal sealed class Hand
    {
        /// <summary>The place on the ground, or null beside the map.</summary>
        public P? at;
        /// <summary>What it is over on the screen, when that is above the ground.</summary>
        public P? over;
        /// <summary>The button is down, the key is held that takes one ramp alone (Shift), or the one that gives a ramp another kind (Ctrl).</summary>
        public bool held, alone, other;
        /// <summary>The right button is down, and by how many pixels to the side the mouse went since.</summary>
        public bool turning; public double turned;
        private bool m_Press, m_Turns;

        public P? On => over ?? at;
        public void Click() => m_Press = true;
        /// <summary>Whether it was pressed since the last time. A press counts once.</summary>
        internal bool Press() { bool r = m_Press; m_Press = false; return r; }
        /// <summary>The same for the right button.</summary>
        internal bool Turns() { bool r = turning && !m_Turns; m_Turns = turning; return r; }
    }
}
