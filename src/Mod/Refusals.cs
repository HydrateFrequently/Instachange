using System.Collections.Generic;
using System.Linq;
using Game.Common;
using Game.Notifications;
using Game.Prefabs;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Instachange
{
    /// <summary>What the game marks in the preview when it refuses it. The panel says it in words: a mark on one of a hundred roads is easily missed (owner, 28 December 2026: "i've never seen this short reason").</summary>
    public partial class InterchangeTool
    {
        private EntityQuery m_Icons;

        /// <summary>The kinds of error, as Game.Tools.ErrorType names them, and where they stand.</summary>
        internal List<KeyValuePair<string, float3>> Marked()
        {
            if (m_Icons == default) m_Icons = GetEntityQuery(ComponentType.ReadOnly<Icon>(), ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<PrefabRef>(), ComponentType.Exclude<Deleted>()); var r = new List<KeyValuePair<string, float3>>();
            using (var all = m_Icons.ToEntityArray(Allocator.Temp)) foreach (var e in all)
            {
                var prefab = EntityManager.GetComponentData<PrefabRef>(e).m_Prefab; if (!EntityManager.HasComponent<ToolErrorData>(prefab)) continue; var icon = EntityManager.GetComponentData<Icon>(e);
                if (icon.m_Priority >= IconPriority.Error) r.Add(new KeyValuePair<string, float3>(EntityManager.GetComponentData<ToolErrorData>(prefab).m_Error.ToString(), icon.m_Location));
            }
            return r;
        }

        partial void Kinds(ref List<string> kinds) => kinds = Marked().Select(x => x.Key).Distinct().ToList();
    }
}
