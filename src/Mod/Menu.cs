using System;
using Colossal.Localization;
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

        private static bool s_Done;

        /// <summary>Adds the tab as soon as the game's roads are there. True when there is nothing more to do.</summary>
        public static bool Add(PrefabSystem system)
        {
            if (s_Done) return true;
            if (!system.TryGetPrefab(new PrefabID(nameof(RoadPrefab), kHighway), out var road)) return false;
            s_Done = true;
            var highways = road.TryGet<UIObject>(out var place) ? place.m_Group as UIAssetCategoryPrefab : null;
            if (highways == null || highways.m_Menu == null) { Mod.log.Warn("The road menu was not found, so there is no Instachange tab."); return true; }

            var tab = PrefabBase.Create<UIAssetCategoryPrefab>(Catalog.kCategory); tab.m_Menu = highways.m_Menu;
            var o = tab.AddComponent<UIObject>(); o.m_Priority = After(system, highways); o.m_Icon = kIcons + "tab.svg";
            if (!system.AddPrefab(tab)) { Mod.log.Warn("The game did not take the Instachange tab."); return true; }

            if (!system.TryGetPrefab(new PrefabID(nameof(RoadPrefab), kRamp), out var ramp)) ramp = road; int n = 0, taken = 0;
            foreach (var tile in Catalog.Tiles)
            {
                var p = PrefabBase.Create<InterchangePrefab>(tile.Prefab); p.tile = tile;
                var u = p.AddComponent<UIObject>(); u.m_Group = tab; u.m_Priority = 10 * n++; u.m_Icon = kIcons + tile.icon + ".svg";
                // Interchanges are made of highways, so they unlock together. Without IgnoreDependencies a tile would wait for its tab, and the tab for a tile.
                var l = p.AddComponent<Unlockable>(); l.m_RequireAll = new PrefabBase[] { road, ramp }; l.m_RequireAny = new PrefabBase[0]; l.m_IgnoreDependencies = true;
                if (system.AddPrefab(p)) taken++;
            }
            Mod.log.Info($"Road menu: tab added with {taken} of {n} tiles"); return true;
        }

        /// <summary>The place behind the tab that follows the highways: that is where the game has its intersections.</summary>
        private static int After(PrefabSystem system, UIAssetCategoryPrefab highways)
        {
            int mine = Of(highways), next = int.MaxValue;
            using (var query = system.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<UIAssetCategoryData>()))
            using (var all = query.ToEntityArray(Allocator.Temp))
                foreach (var e in all) if (system.TryGetPrefab(e, out UIAssetCategoryPrefab c) && c.m_Menu == highways.m_Menu && Of(c) > mine) next = Math.Min(next, Of(c));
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
}
