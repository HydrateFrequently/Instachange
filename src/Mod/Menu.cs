using System;
using System.Linq;
using Colossal.Localization;
using Game;
using Game.Prefabs;
using Game.SceneFlow;
using Unity.Collections;
using Unity.Entities;

namespace Instachange
{
    /// <summary>A tile of the tab. It is no road: picking it starts the interchange tool.</summary>
    public sealed class InterchangePrefab : PrefabBase { [NonSerialized] internal Catalog.Tile tile; }

    /// <summary>
    /// Puts the tab "Instachange" with its tiles into the game's road menu. Tab and tiles are prefabs as the game's own, so the menu shows, sorts and
    /// locks them by itself.
    /// </summary>
    internal static class Menu
    {
        /// <summary>The tab is found through this road, because the game's own names of tabs are nobody's promise.</summary>
        private const string kHighway = "Highway Oneway - 3 lanes", kRamp = "Highway Oneway - 1 lane", kIcons = "coui://ui-mods/instachange/";

        /// <summary>Adds the tab as soon as the game's roads are there. True when there is nothing more to add; tab is null if there was no place for it.</summary>
        public static bool Add(PrefabSystem system, out UIAssetCategoryPrefab tab)
        {
            tab = null;
            if (!system.TryGetPrefab(new PrefabID(nameof(RoadPrefab), kHighway), out var road)) return false;
            var highways = road.TryGet<UIObject>(out var place) ? place.m_Group as UIAssetCategoryPrefab : null;
            if (highways == null || highways.m_Menu == null) { Mod.log.Warn("The road menu was not found, so there is no Instachange tab."); return true; }

            var made = PrefabBase.Create<UIAssetCategoryPrefab>(Catalog.kCategory); made.m_Menu = highways.m_Menu;
            var o = made.AddComponent<UIObject>(); o.m_Priority = Place(system, highways); o.m_Icon = kIcons + "tab.svg";
            if (!system.AddPrefab(made)) { Mod.log.Warn("The game did not take the Instachange tab."); return true; }

            if (!system.TryGetPrefab(new PrefabID(nameof(RoadPrefab), kRamp), out var ramp)) ramp = road; int n = 0;
            foreach (var tile in Catalog.Tiles.Append(Catalog.Clean))
            {
                var p = PrefabBase.Create<InterchangePrefab>(tile.Prefab); p.tile = tile;
                var u = p.AddComponent<UIObject>(); u.m_Group = made; u.m_Priority = 10 * n++; u.m_Icon = kIcons + tile.icon + ".svg";
                // Interchanges are made of highways, so they unlock together. Without IgnoreDependencies a tile would wait for its tab, and the tab for a tile.
                var l = p.AddComponent<Unlockable>(); l.m_RequireAll = new PrefabBase[] { road, ramp }; l.m_RequireAny = new PrefabBase[0]; l.m_IgnoreDependencies = true;
                system.AddPrefab(p);
            }
            tab = made; return true;
        }

        /// <summary>Says in the log what the game's own lists hold, which is what the menu shows. That a prefab was accepted doesn't mean that it is in them.</summary>
        public static void Check(PrefabSystem system, UIAssetCategoryPrefab tab)
        {
            var entity = system.GetEntity(tab); int tiles = system.EntityManager.GetBuffer<UIGroupElement>(entity, true).Length; bool listed = false;
            foreach (var x in system.EntityManager.GetBuffer<UIGroupElement>(system.GetEntity(tab.m_Menu), true)) listed |= x.m_Prefab == entity;
            string text = $"Road menu: the tab is {(listed ? "" : "not ")}listed, with {tiles} of {Catalog.Tiles.Count + 1} tiles";
            if (listed && tiles == Catalog.Tiles.Count + 1) Mod.log.Info(text); else Mod.log.Warn(text);
        }

        /// <summary>What goes wrong with the tabs of others costs ours only its place in the row.</summary>
        private static int Place(PrefabSystem system, UIAssetCategoryPrefab highways)
        {
            try { return After(system, highways); } catch (Exception e) { Mod.log.Warn($"The tab stands right behind the highways, because the other tabs can't be read: {e}"); return Of(highways) + 1; }
        }

        /// <summary>
        /// The place behind the tab that follows the highways: that is where the game has its intersections. TryGetPrefab answers true with null for a prefab of another type,
        /// and ExtraLib's categories carry the data of the game's without being one: the tab was missing beside that mod in 0.1.0.
        /// </summary>
        private static int After(PrefabSystem system, UIAssetCategoryPrefab highways)
        {
            int mine = Of(highways), next = int.MaxValue;
            using (var query = system.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<UIAssetCategoryData>()))
            using (var all = query.ToEntityArray(Allocator.Temp))
                foreach (var e in all) if (system.TryGetPrefab(e, out UIAssetCategoryPrefab c) && c != null && c.m_Menu == highways.m_Menu && Of(c) > mine) next = Math.Min(next, Of(c));
            return next < int.MaxValue ? next : mine + 1;
        }

        private static int Of(PrefabBase p) => p.TryGet<UIObject>(out var u) ? u.m_Priority : 0;

        /// <summary>The texts, in English for every language until somebody translates them.</summary>
        public static void AddTexts()
        {
            var manager = GameManager.instance.localizationManager; var texts = new MemorySource(Catalog.Texts());
            foreach (string locale in manager.GetSupportedLocales()) manager.AddSource(locale, texts);
        }
    }

    /// <summary>
    /// Adds the tab right before the game sets up new prefabs. The game marks a new prefab for one frame only, and setting it up is what puts it into its menu:
    /// a prefab added later in the frame, such as from the UI, loses the mark first and never shows.
    /// </summary>
    public partial class MenuSystem : GameSystemBase
    {
        private PrefabSystem m_Prefabs;
        private UIAssetCategoryPrefab m_Tab;

        protected override void OnCreate() { base.OnCreate(); m_Prefabs = World.GetOrCreateSystemManaged<PrefabSystem>(); }

        protected override void OnUpdate()
        {
            try
            {
                if (m_Tab != null) { Enabled = false; Menu.Check(m_Prefabs, m_Tab); } // one frame later
                else if (Menu.Add(m_Prefabs, out m_Tab) && m_Tab == null) Enabled = false;
            }
            catch (Exception e) { Enabled = false; Mod.log.Error(e, "road menu"); }
        }
    }
}
