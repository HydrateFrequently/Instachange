using System;
using System.IO;
using Game.Prefabs;
using Unity.Collections;
using Unity.Entities;

namespace Instachange
{
    /// <summary>
    /// A mod in the local folder loads some seconds before those from Paradox Mods, so its tab is in the menu before other mods add theirs, and it never meets them (see Prefabs.Is). With a file late-tab.txt beside
    /// the DLL the tab waits for the first category of another mod with a type of its own, such as ExtraLib's, or for a minute. So a local build shows what players get.
    /// </summary>
    public partial class MenuSystem
    {
        private const float kMost = 60;
        private bool? m_Late;
        private float m_Since;

        partial void Waits(ref bool wait)
        {
            if (m_Late == null) { m_Since = UnityEngine.Time.realtimeSinceStartup; string beside = TestSystem.Beside(); m_Late = beside != null && File.Exists(Path.Combine(beside, "late-tab.txt")); if (m_Late.Value) Mod.log.Info("Road menu: the tab waits for the categories of other mods, because late-tab.txt is there"); }
            if (!m_Late.Value) return; int others = 0;
            using (var query = EntityManager.CreateEntityQuery(ComponentType.ReadOnly<UIAssetCategoryData>())) using (var all = query.ToEntityArray(Allocator.Temp)) foreach (var e in all) if (!m_Prefabs.Is(e, out UIAssetCategoryPrefab _)) others++;
            float waited = UnityEngine.Time.realtimeSinceStartup - m_Since; if (others == 0 && waited < kMost) { wait = true; return; }
            m_Late = false; Mod.log.Info(FormattableString.Invariant($"Road menu: the tab comes after {waited:0.0} s, with {others} categories of other types there"));
        }
    }
}
