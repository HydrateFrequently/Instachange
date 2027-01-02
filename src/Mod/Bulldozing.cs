using System;
using Game.Areas;
using Game.Net;
using Game.Tools;
using RampSolver;
using Unity.Jobs;
using UnityEngine;

namespace Instachange
{
    /// <summary>
    /// The bulldozer inside the builder (owner, 29 December 2026: "our tool wouldn't go out of the interchange builder, it would allow users to bulldoze without losing work").
    /// This tool stays the active one, and the game's own bulldozer works for it: every tool runs in ToolUpdate for as long as it is enabled, whichever is active, and BulldozeToolSystem runs before this one.
    /// The game looks only at the active tool for what the pointer can hit, what is shown and whether the preview is built, so this one passes that on. Nothing else of it runs then: no click reaches a point or an arrow.
    /// The interchange can't stand there as a preview meanwhile, because the game builds all that is shown when something is bulldozed. It is drawn as a light outline.
    /// </summary>
    public partial class InterchangeTool
    {
        private BulldozeToolSystem m_Bulldozer;
        /// <summary>m_Razes: it should be on. m_Razing: the game's bulldozer runs. m_Razed: something has been bulldozed since this tool was taken, m_Cleared: since the bulldozer was switched on. m_Again: a search was not over then. m_Stands: the interchange could be built then.</summary>
        private bool m_Razes, m_Razing, m_Razed, m_Cleared, m_Again, m_Stands;

        internal bool Bulldozing => m_Razes;

        /// <summary>The game shows its cursor, its stripes and "Back" for the tool of this name. Nothing else goes by the name.</summary>
        public override string toolID => m_Razes ? "Bulldoze Tool" : "Instachange Tool";
        public override bool allowUnderground => m_Razes;
        public override void SetUnderground(bool underground) { if (m_Razing) m_Bulldozer.SetUnderground(underground); }
        public override void ElevationUp() { if (m_Razing) m_Bulldozer.ElevationUp(); }
        public override void ElevationDown() { if (m_Razing) m_Bulldozer.ElevationDown(); }
        public override void ElevationScroll() { if (m_Razing) m_Bulldozer.ElevationScroll(); }

        /// <summary>Switches it on or off, from the next frame on. Not while a point is held or something is taken back.</summary>
        internal void Bulldoze(bool on)
        {
            if (on == m_Razes || on && (Holding || m_Taking != null || Hidden)) return;
            m_Razes = on; m_RazesSince = UnityEngine.Time.frameCount; m_ToolSystem.EventPrefabChanged?.Invoke(m_Prefab); m_ToolSystem.RequireFullUpdate(); // that is when the panels ask for the name again
        }

        /// <summary>Whether the bulldozer should be on once somebody has taken the game's own. When the panel has answered the same press already, that counts and nothing turns twice.</summary>
        internal bool RazesNext => UnityEngine.Time.frameCount - m_RazesSince <= 2 ? m_Razes : !m_Razes;
        private int m_RazesSince = -10;

        /// <summary>The left button is down. A press that began with the one must not end with the other: the bulldozer starts, and the interchange takes clicks again, once it is let go.</summary>
        private bool Pressed => hand == null && (UnityEngine.InputSystem.Mouse.current?.leftButton.isPressed == true);
        private bool m_Swallows;

        /// <summary>One frame of the bulldozer. False when it is off and the interchange is shaped as always.</summary>
        private bool Raze(ref JobHandle deps)
        {
            if (m_Razes && Hidden) Bulldoze(false); if (!m_Razes && !m_Razing) return false;
            if (!m_Razing)
            {
                m_Razing = true; m_UnderWas = m_Bulldozer.underground; m_Cleared = false; m_Stands = Buildable; m_Again = m_Relax || !Fresh || m_Planner.Waited; if (m_Planner.Busy) m_Planner.Stop();
                m_Under = m_Early = m_Soon = null; m_Over = null; m_BuildNow = false; if (!m_Placed) { m_Aim = null; m_Pointer = null; }
                applyAction.shouldBeEnabled = secondaryApplyAction.shouldBeEnabled = false; OptionsPage.Listening = false; m_Joiner.Enabled = true; m_Bulldozer.Enabled = !Pressed; deps = Clear(deps); return true;
            }
            if (m_Razes && !m_Bulldozer.Enabled) { m_Bulldozer.Enabled = !Pressed; deps = Clear(deps); Faintly(); return true; }
            var mode = m_Bulldozer.Enabled ? m_Bulldozer.applyMode : ApplyMode.Clear; if (mode == ApplyMode.Apply) m_Razed = m_Cleared = true;
            // What it has just torn down is still carried out before it goes.
            if (m_Razes || mode == ApplyMode.Apply)
            {
                applyMode = mode; requireUnderground = m_Bulldozer.requireUnderground; requireStopIcons = m_Bulldozer.requireStopIcons; requireAreas = m_Bulldozer.requireAreas; requireNet = m_Bulldozer.requireNet; Faintly(); return true;
            }
            Rest(); m_Swallows = Pressed; applyAction.shouldBeEnabled = secondaryApplyAction.shouldBeEnabled = true; OptionsPage.Listening = true; deps = Clear(deps); if (!m_Placed) return true;
            // It comes back just as it was, unless a road that it needs is gone, or it was red and may fit now. Then the rest gives way as after any other change, with the sizes held.
            bool same = !m_Again && !(m_Cleared && !(m_Stands && Fresh && Plan != null && Alive(Plan) && m_Aim.Stands(new City(MainThreadSystem.Instance)))); if (same) return true;
            if (Fresh) Hold(); m_Relax = choice.Holds; m_Planner.ForgetMarks(); m_Marked = null; Change(); m_MovedAt -= kRest; m_Span.Begin(Now); if (m_Wait.On) m_Wait.Begin(Now); return true;
        }

        /// <summary>Whether the game's bulldozer was set to look under the ground before it worked for this tool. It gets that back.</summary>
        private bool m_UnderWas;

        /// <summary>Puts the game's bulldozer away, as the game does it with a tool that was changed.</summary>
        private void Rest()
        {
            if (!m_Razing) return; m_Razing = false; m_Bulldozer.Enabled = false; m_Bulldozer.Update(); m_Bulldozer.underground = m_UnderWas; requireUnderground = requireStopIcons = false; requireAreas = AreaTypeMask.None; requireNet = Layer.None;
        }

        /// <summary>Before a question: roads of this place that were bulldozed. The interchange stays where it is and as it is turned, now on what is left there.</summary>
        private void Found()
        {
            if (!m_Razed) return; var city = new City(MainThreadSystem.Instance); if (m_Aim.Stands(city)) return;
            var was = m_Aim; m_Aim = Look(was.at); if (was.own) m_Aim = m_Aim.Keep(was.Left(city), choice); if (m_Aim.Same(was)) return;
            if (m_Placed) { was.Give(choice, m_Aim); m_Aim = Look(was.at); if (was.own) m_Aim = m_Aim.Keep(was.Left(city), choice); m_Asked = null; } /* looked at once more, now with the lanes that it gave */ m_Planner.ForgetMarks(); m_Marked = null; // it is no other place, so its sizes stay
        }

        private static readonly Color s_Faintly = new Color(0.45f, 0.75f, 0.95f, 0.12f), s_FaintlyRoad = new Color(1f, 0.62f, 0.2f, 0.12f);
        /// <summary>Where the interchange will stand, as an outline through which one sees what is there.</summary>
        private void Faintly()
        {
            var plan = m_Placed ? Last : null; if (plan == null) return; var b = m_Overlay.GetBuffer(out var before); before.Complete();
            foreach (var r in plan.roads) { bool road = r.track.StartsWith("road", StringComparison.Ordinal); b.DrawCurve(road ? s_Road : s_Line, road ? s_FaintlyRoad : s_Faintly, 1f, 0, Definitions.To(r.curve, p => new P(p.Flat, p.y + 0.5)), Wide(r.prefab)); }
        }
    }
}
