using System.Reflection;
using Colossal.UI.Binding;
using Game;
using Game.Common;
using Game.Prefabs;
using Game.Tools;
using Game.UI.InGame;
using UnityEngine.Scripting;

namespace Instachange
{
    /// <summary>
    /// Keeps the tool running while the interface is hidden (key "Hide UI", § on some keyboards), so that an interchange that is not built yet stays on the
    /// map for a picture and can be shaped on afterwards. PhotoModeUISystem puts the default tool there when that key is pressed, and again in every frame while
    /// its value "overlayHidden" is set. ToolSystem ends a tool only when it compares the two in its own update, right after the phase PreTool. So what is
    /// put back in that phase was never ended. That value is taken back as well, as the game itself does it for the bulldozer: the lines on the map stay
    /// hidden by another one (RenderingSystem.hideOverlay). Not in photo mode: opening that panel ends the tool before anything is hidden.
    /// </summary>
    public partial class StaySystem : GameSystemBase
    {
        private static readonly FieldInfo s_Hidden = typeof(PhotoModeUISystem).GetField("m_OverlayHiddenBinding", BindingFlags.Instance | BindingFlags.NonPublic);
        private ToolSystem m_Tools; private BulldozeToolSystem m_Bulldozer; private ToolbarUISystem m_Toolbar; private PrefabSystem m_Prefabs; private DefaultToolSystem m_Default; private InterchangeTool m_Tool; private ToolRaycastSystem m_Ray; private PhotoModeUISystem m_Photo; private GamePanelUISystem m_Panels;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate(); m_Tools = World.GetOrCreateSystemManaged<ToolSystem>(); m_Bulldozer = World.GetOrCreateSystemManaged<BulldozeToolSystem>(); m_Toolbar = World.GetOrCreateSystemManaged<ToolbarUISystem>(); m_Prefabs = World.GetOrCreateSystemManaged<PrefabSystem>(); m_Default = World.GetOrCreateSystemManaged<DefaultToolSystem>(); m_Tool = World.GetOrCreateSystemManaged<InterchangeTool>();
            m_Ray = World.GetOrCreateSystemManaged<ToolRaycastSystem>(); m_Photo = World.GetOrCreateSystemManaged<PhotoModeUISystem>(); m_Panels = World.GetOrCreateSystemManaged<GamePanelUISystem>();
            if (s_Hidden == null) Mod.log.Warn("An interchange that is not built is lost when the interface is hidden: the game has changed there");
        }

        [Preserve]
        protected override void OnUpdate()
        {
            if (m_Tool.Enabled && m_Tools.activeTool == m_Bulldozer && MainThreadSystem.InCity) { Instead(); return; }
            // Enabled: it ran in the last frame, and nothing but this frame's change has put it away.
            if (!m_Tool.Enabled || m_Tools.activeTool != m_Default || (m_Ray.raycastFlags & RaycastFlags.FreeCameraDisable) == 0 || !MainThreadSystem.InCity || m_Panels.activePanel is PhotoModePanel) return;
            if (!(s_Hidden?.GetValue(m_Photo) is ValueBinding<bool> hidden) || !hidden.value) return;
            hidden.Update(false); m_Tools.activeTool = m_Tool; Mod.log.Info("The interface is hidden, the interchange stays");
        }

        /// <summary>
        /// The game's own bulldozer was taken while the builder is open: the builder stays, and its own is switched on or off instead (owner, 29 December 2026: "it would block the games own bulldoze function so it never gets clicked on accident").
        /// The button, its key and other mods all end up here. The panel has no part in it, because a hook of its own on the game's tiles once kept all of them from being picked.
        /// </summary>
        private void Instead()
        {
            bool on = m_Tool.RazesNext; m_Tools.activeTool = m_Tool; var tile = m_Tool.GetPrefab();
            if (tile != null) try { m_Toolbar.SelectUIObject(m_Prefabs.GetEntity(tile)); } catch (System.Exception e) { Mod.log.Warn("bulldozer, the road menu: " + e.Message); } // it had closed
            m_Tools.activeTool = m_Tool; m_Tool.Bulldoze(on); Mod.log.Info("The game's bulldozer was taken, the builder stays"); // also where the menu can't show the tile
        }
    }
}
