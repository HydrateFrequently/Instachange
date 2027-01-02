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

        /// <summary>For the log: the kinds of error, how often each stands there, and what the game holds for wrong where it marks nothing. Never a place: players put their logs on the net.</summary>
        private string Signs()
        {
            try
            {
                var all = Marked(); var wrong = new List<string>(); int roads = 0;
                using (var q = GetEntityQuery(ComponentType.ReadOnly<Error>()).ToEntityArray(Allocator.Temp)) foreach (var e in q)
                {
                    if (EntityManager.HasComponent<Temp>(e) && EntityManager.HasComponent<Game.Net.Edge>(e)) roads++;
                    if (all.Count == 0) wrong.Add(EntityManager.HasComponent<PrefabRef>(e) && World.GetOrCreateSystemManaged<PrefabSystem>().TryGetPrefab(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out PrefabBase p) ? p.name : "?");
                }
                string said = all.Count > 0 ? string.Join(", ", all.GroupBy(x => x.Key).OrderByDescending(g => g.Count()).Select(g => $"{g.Count()} {g.Key}")) : "no mark" + (wrong.Count > 0 ? ", errors on " + string.Join(", ", wrong.GroupBy(n => n).OrderByDescending(g => g.Count()).Take(4).Select(g => $"{g.Count()} {g.Key}")) : "");
                return $"; {said}; {roads} roads red";
            }
            catch (System.Exception e) { return "; marks: " + e.Message; }
        }

        partial void Kinds(ref List<string> kinds) => kinds = Marked().Select(x => x.Key).Distinct().ToList();
        partial void Folded(ref List<RampSolver.V> at) => at = Marked().Where(x => x.Key == "InvalidShape").Select(x => new RampSolver.V(x.Value.x, x.Value.z)).ToList();
    }
}
