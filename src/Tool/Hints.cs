using System.Collections.Generic;

namespace Instachange
{
    /// <summary>
    /// What can be done with the point or ramp under the pointer: one line for each action, the key first, and always in the same order: drag, to the side, Shift, Ctrl, click.
    /// The lines stay the same while a key is held (owner, 27 December 2026: the hints at a flyover and at an outer ramp told different things). Without the game, so that it can be tested outside of it.
    /// </summary>
    internal static class Hints
    {
        /// <summary>ramp: a ramp itself, not a point on it. bend: a road's bend. end: a road's end. alone: Shift takes only this one. turns: pulled sideways it turns. curves: pulled sideways its whole side bends. leads: pulled alone it bends beyond the ramps. becomes: the text for its next kind, or null. look: how far a road follows the land, there: or how far one that was there is built anew. The texts are in Catalog.</summary>
        public static List<string> Of(bool ramp, bool bend, bool end, bool alone, bool turns, string becomes, bool curves = false, bool leads = true, bool look = false, bool there = false)
        {
            if (look) return new List<string> { there ? "DRAG_LOOK_OLD" : "DRAG_LOOK", "DRAG_LOOK_ONE", "DRAG_FINE" };
            var r = new List<string> { ramp ? "DRAG_ALL_RAMPS" : bend ? "DRAG_CURVE" : !alone ? "DRAG_THIS" : !end ? "DRAG_ALL" : "DRAG_STUBS" };
            if (turns && !ramp && !bend) r.Add("DRAG_SPOKE"); else if (curves && !ramp && !bend) r.Add("DRAG_SIDE");
            // The end of a road always goes alone, so Shift has its line only where it bends that otherwise.
            if (ramp) r.Add("DRAG_RAMP"); else if (alone && !bend) { if (!end) r.Add("DRAG_ALONE"); else if (curves && !turns) r.Add("DRAG_STUB_S"); else if (leads && !turns) r.Add("DRAG_STUB_ALONE"); }
            r.Add("DRAG_FINE"); if (becomes != null) r.Add(becomes); return r;
        }
    }
}
