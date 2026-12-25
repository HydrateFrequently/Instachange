using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using RampSolver;
using Unity.Entities;
using Unity.Mathematics;
using Edge = Game.Net.Edge;

namespace Instachange
{
    /// <summary>Turns a plan into what the game's road tools make: definitions, from which the game builds the preview and then the roads.</summary>
    internal static class Definitions
    {
        public static float3 To(P p) => new float3((float)p.x, (float)p.y, (float)p.z);
        public static Bezier4x3 To(P[] c, Func<P, P> move) => new Bezier4x3(To(move(c[0])), To(move(c[1])), To(move(c[2])), To(move(c[3])));
        public static Entity To(Id id) => new Entity { Index = id.index, Version = id.version };

        /// <summary>move: where the plan's places are now, for a preview that goes along with the pointer.</summary>
        public static void Write(EntityManager em, EntityCommandBuffer cb, City city, Drawn plan, uint seed, Func<P, P> move)
        {
            foreach (var id in plan.remove) Remove(em, cb, To(id));
            var random = new Unity.Mathematics.Random(seed | 1u); var types = new Dictionary<string, Entity>();
            foreach (var r in plan.roads)
            {
                if (!types.TryGetValue(r.prefab, out var prefab)) types[r.prefab] = prefab = city.Prefab(r.prefab);
                if (prefab == Entity.Null) throw new Refusal("place", $"The road type {r.prefab} is gone.");
                float limit = em.HasComponent<NetGeometryData>(prefab) ? em.GetComponentData<NetGeometryData>(prefab).m_ElevationLimit : 4f;
                var c = To(r.curve, move); Drawn.Joint a = plan.nodes[r.from], b = plan.nodes[r.to]; var d = cb.CreateEntity();
                // SubElevation is what the game's road tool sets. Without it new roads cost nothing.
                cb.AddComponent(d, new CreationDefinition { m_Prefab = prefab, m_RandomSeed = random.NextInt(), m_Flags = CreationFlags.SubElevation });
                cb.AddComponent(d, default(Updated));
                // A start at the elevation limit makes the line between the ends the lowest that the road may go, an end at minus the limit the
                // highest: together they keep it on that line instead of the ground.
                cb.AddComponent(d, new NetCourse
                {
                    m_Curve = c, m_Length = MathUtils.Length(c), m_FixedIndex = -1,
                    m_StartPosition = new CoursePos { m_Entity = a.joins == null ? Entity.Null : To(a.joins.Value), m_Position = To(move(a.at)), m_Rotation = NetUtils.GetNodeRotation(MathUtils.StartTangent(c)), m_Elevation = limit, m_CourseDelta = 0f, m_ParentMesh = -1, m_Flags = CoursePosFlags.IsFirst },
                    m_EndPosition = new CoursePos { m_Entity = b.joins == null ? Entity.Null : To(b.joins.Value), m_Position = To(move(b.at)), m_Rotation = NetUtils.GetNodeRotation(MathUtils.EndTangent(c)), m_Elevation = -limit, m_CourseDelta = 1f, m_ParentMesh = -1, m_Flags = CoursePosFlags.IsLast }
                });
                if ((r.general | r.left | r.right) != 0) cb.AddComponent(d, new Upgraded { m_Flags = new CompositionFlags { m_General = (CompositionFlags.General)r.general, m_Left = (CompositionFlags.Side)r.left, m_Right = (CompositionFlags.Side)r.right } });
            }
        }

        /// <summary>A road that the plan replaces goes away in the same step, with what belongs to it.</summary>
        private static void Remove(EntityManager em, EntityCommandBuffer cb, Entity e)
        {
            var c = Course(em, e); Remove(cb, e, default, c); if (!em.HasBuffer<Game.Net.SubNet>(e)) return;
            var owner = new OwnerDefinition { m_Prefab = em.GetComponentData<PrefabRef>(e).m_Prefab, m_Position = c.m_Curve.a, m_Rotation = new quaternion(new float4(c.m_Curve.d, 0f)) };
            foreach (var n in em.GetBuffer<Game.Net.SubNet>(e, true)) if (em.HasComponent<Edge>(n.m_SubNet)) Remove(cb, n.m_SubNet, owner, Course(em, n.m_SubNet));
        }

        private static void Remove(EntityCommandBuffer cb, Entity e, OwnerDefinition owner, NetCourse course)
        {
            var d = cb.CreateEntity(); cb.AddComponent(d, new CreationDefinition { m_Original = e, m_Flags = CreationFlags.Delete }); cb.AddComponent(d, default(Updated)); cb.AddComponent(d, course);
            if (owner.m_Prefab != Entity.Null) cb.AddComponent(d, owner);
        }

        private static NetCourse Course(EntityManager em, Entity e)
        {
            var ends = em.GetComponentData<Edge>(e); var b = em.GetComponentData<Curve>(e).m_Bezier;
            return new NetCourse
            {
                m_Curve = b, m_Length = MathUtils.Length(b), m_FixedIndex = em.HasComponent<Fixed>(e) ? em.GetComponentData<Fixed>(e).m_Index : -1,
                m_StartPosition = new CoursePos { m_Entity = ends.m_Start, m_Position = b.a, m_Rotation = NetUtils.GetNodeRotation(MathUtils.StartTangent(b)) },
                m_EndPosition = new CoursePos { m_Entity = ends.m_End, m_Position = b.d, m_Rotation = NetUtils.GetNodeRotation(MathUtils.EndTangent(b)), m_CourseDelta = 1f }
            };
        }
    }
}
