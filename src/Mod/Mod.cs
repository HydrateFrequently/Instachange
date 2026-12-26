using System;
using System.IO;
using System.Linq;
using Colossal.Logging;
using Game;
using Game.Modding;
using Game.Prefabs;
using Game.SceneFlow;

namespace Instachange
{
    /// <summary>What the game loads. It answers other mods through Api, and gives the player a tab in the road menu.</summary>
    public sealed class Mod : IMod
    {
        internal static readonly ILog log = LogManager.GetLogger("Instachange").SetShowsErrorsInUI(false);

        public void OnLoad(UpdateSystem updateSystem)
        {
            Solving.warn = m => log.Warn(m);
            Solving.game = new MainThread();
            updateSystem.UpdateAt<MainThreadSystem>(SystemUpdatePhase.UIUpdate); // runs while the game is paused too
            updateSystem.UpdateBefore<MenuSystem, PrefabInitializeSystem>(SystemUpdatePhase.PrefabUpdate);
            updateSystem.UpdateAt<InterchangeTool>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateAt<CleanTool>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateAt<RulesSystem>(SystemUpdatePhase.ToolUpdate); // after the tool, and on when it is put away
            updateSystem.UpdateAt<UndoSystem>(SystemUpdatePhase.ToolUpdate); // the same
            updateSystem.UpdateBefore<DitchSystem, Game.Tools.GenerateNodesSystem>(SystemUpdatePhase.Modification1); // the game has measured the heights by then, and builds nothing yet
            updateSystem.UpdateAfter<LandViewSystem, Game.Rendering.TerrainRenderSystem>(SystemUpdatePhase.Rendering); // the game has drawn the heights of the land by then, and not yet the land
            updateSystem.UpdateAt<CleanSystem>(SystemUpdatePhase.UIUpdate);
            updateSystem.UpdateAt<PanelSystem>(SystemUpdatePhase.UIUpdate);
            updateSystem.UpdateAt<InterchangeTooltips>(SystemUpdatePhase.UITooltip);
            PaintChoice.Register(updateSystem);
#if GAMETEST
            updateSystem.UpdateAt<LayTool>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateAt<TestSystem>(SystemUpdatePhase.UIUpdate);
            updateSystem.UpdateAt<TouchSystem>(SystemUpdatePhase.Modification1);
            updateSystem.UpdateBefore<PaintSystem, Game.Net.UpdateCollectSystem>(SystemUpdatePhase.Modification5); // the lanes and lines are made, and neither drawn nor sorted yet
            updateSystem.UpdateBefore<LineTypesSystem, PrefabInitializeSystem>(SystemUpdatePhase.PrefabUpdate);
            updateSystem.UpdateBefore<GameArrowsEarlySystem, Game.Objects.SearchSystem>(SystemUpdatePhase.Modification5);
            updateSystem.UpdateAt<GameArrowsSystem>(SystemUpdatePhase.ModificationEnd); // the game has hidden and shown its own objects by then
            updateSystem.UpdateBefore<BeforeSaveSystem, Game.Serialization.BeginPrefabSerializationSystem>(SystemUpdatePhase.Serialize);
            updateSystem.UpdateAfter<AfterSaveSystem, Game.Serialization.WriteSystem>(SystemUpdatePhase.Serialize);
#endif
            try { Menu.AddTexts(); } catch (Exception e) { log.Error(e, "texts"); }
            OptionsPage.Add(this);
            log.Info($"Instachange {typeof(Mod).Assembly.GetName().Version.ToString(3)} loaded, interface {Api.Version}");
            try
            {
                // The game loads every folder whose name starts with "Mods", also a backup, and the first copy wins. Say which file runs.
                if (GameManager.instance.modManager.TryGetExecutableAsset(this, out var asset) && !string.IsNullOrEmpty(asset.path))
                {
                    var file = new FileInfo(asset.path); // the folder names only, not the whole path
                    log.Info($"Running {file.Directory?.Parent?.Name}/{file.Directory?.Name}/{file.Name}, built {file.LastWriteTime:yyyy-MM-dd HH:mm:ss}");
                }
                int copies = AppDomain.CurrentDomain.GetAssemblies().Count(x => x.GetName().Name == typeof(Mod).Assembly.GetName().Name);
                if (copies > 1) log.Warn($"{copies} copies of this mod are loaded, and only one runs. Move old copies out of the folders whose names start with Mods.");
            }
            catch (Exception e) { log.Warn("Which copy runs: " + e.Message); }
        }

        public void OnDispose() { Solving.game = null; OptionsPage.Remove(); }
    }
}
