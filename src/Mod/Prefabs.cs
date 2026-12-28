using Game.Prefabs;
using Unity.Entities;

namespace Instachange
{
    internal static class Prefabs
    {
        /// <summary>
        /// The prefab of an entity, if it is a T. The game's own TryGetPrefab with a type answers true with null when the prefab is of another type. Other mods have kinds of their own with the same data: ExtraLib's
        /// categories carry UIAssetCategoryData and are no UIAssetCategoryPrefab, so the tab was missing beside that mod in 0.1.0. Ask only through this one.
        /// </summary>
        public static bool Is<T>(this PrefabSystem system, Entity e, out T prefab) where T : PrefabBase => system.TryGetPrefab(e, out prefab) && prefab != null;
    }
}
