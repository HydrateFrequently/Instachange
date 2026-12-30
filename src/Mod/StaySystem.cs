using System.Reflection;
using Colossal.UI.Binding;
using Game;
using Game.Common;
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
        private ToolSystem m_Tools; private DefaultToolSystem m_Default; private InterchangeTool m_Tool; private ToolRaycastSystem m_Ray; private PhotoModeUISystem m_Photo; private GamePanelUISystem m_Panels;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate(); m_Tools = World.GetOrCreateSystemManaged<ToolSystem>(); m_Default = World.GetOrCreateSystemManaged<DefaultToolSystem>(); m_Tool = World.GetOrCreateSystemManaged<InterchangeTool>();
            m_Ray = World.GetOrCreateSystemManaged<ToolRaycastSystem>(); m_Photo = World.GetOrCreateSystemManaged<PhotoModeUISystem>(); m_Panels = World.GetOrCreateSystemManaged<GamePanelUISystem>();
            if (s_Hidden == null) Mod.log.Warn("An interchange that is not built is lost when the interface is hidden: the game has changed there");
        }

        [Preserve]
        protected override void OnUpdate()
        {
            // Enabled: it ran in the last frame, and nothing but this frame's change has put it away.
            if (!m_Tool.Enabled || m_Tools.activeTool != m_Default || (m_Ray.raycastFlags & RaycastFlags.FreeCameraDisable) == 0 || !MainThreadSystem.InCity || m_Panels.activePanel is PhotoModePanel) return;
            if (!(s_Hidden?.GetValue(m_Photo) is ValueBinding<bool> hidden) || !hidden.value) return;
            hidden.Update(false); m_Tools.activeTool = m_Tool; Mod.log.Info("The interface is hidden, the interchange stays");
        }
    }
}
