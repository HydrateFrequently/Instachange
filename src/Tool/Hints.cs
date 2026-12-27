using System.Collections.Generic;

namespace Instachange
{
    /// <summary>
    /// What can be done with the point or ramp under the pointer: one line for each action, the key first, and always in the same order: drag, to the side, Shift, Ctrl, click.
    /// The lines stay the same while a key is held (owner, 27 December 2026: the hints at a flyover and at an outer ramp told different things). Without the game, so that it can be tested outside of it.
    /// </summary>
    internal static class Hints
    {
        /// <summary>ramp: a ramp itself, not a point on it. bend: a road's bend. end: a road's end. alone: Shift takes only this one. sized: it has a size of its own already. turns: pulled sideways it turns. becomes: the text for its next kind, or null. The texts are in Catalog.</summary>
        public static List<string> Of(bool ramp, bool bend, bool end, bool alone, bool sized, bool turns, string becomes)
        {
            var r = new List<string> { ramp ? "DRAG_RAMP" : bend ? "DRAG_CURVE" : !alone ? "DRAG_THIS" : end ? sized ? "DRAG_STUB" : "DRAG_STUBS" : sized ? "DRAG_ONE" : "DRAG_ALL" };
            if (turns && !ramp && !bend) r.Add("DRAG_SPOKE");
            if (ramp) r.Add("DRAG_MOVE"); else if (alone && !bend) r.Add(end ? "DRAG_STUB_ALONE" : "DRAG_ALONE");
            r.Add("DRAG_FINE"); if (becomes != null) r.Add(becomes); return r;
        }
    }
}
