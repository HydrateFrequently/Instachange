using System;
using Colossal.Mathematics;
using Game;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using RampSolver;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Scripting;

namespace Instachange
{
    /// <summary>
    /// Makes an open ditch out of what the game would build with walls or as a tunnel. The game measures how high each road lies above the land
    /// (CourseSplitSystem), and that decides what it becomes. Right after that this tells it that the roads in the ditch lie on the ground, so that it
    /// digs the land away for them, and that those over the ditch are bridges. In the same way it makes raised land out of what would be long bridges. See Layers and docs/game.md.
    /// </summary>
    public sealed partial class DitchSystem : GameSystemBase
    {
        private InterchangeTool m_Tool;
        private ToolSystem m_Tools;
        private EntityQuery m_Courses;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate(); m_Tool = World.GetOrCreateSystemManaged<InterchangeTool>(); m_Tools = World.GetOrCreateSystemManaged<ToolSystem>();
            m_Courses = GetEntityQuery(ComponentType.ReadOnly<CreationDefinition>(), ComponentType.ReadWrite<NetCourse>(), ComponentType.ReadOnly<Updated>()); RequireForUpdate(m_Courses);
        }

        [Preserve]
        protected override void OnUpdate()
        {
            var ditch = m_Tools.activeTool == m_Tool ? m_Tool.Ditch : null; if (ditch == null) return; CompleteDependency();
            using (var all = m_Courses.ToEntityArray(Allocator.Temp)) foreach (var e in all)
            {
                var d = EntityManager.GetComponentData<CreationDefinition>(e); if (d.m_Original != Entity.Null || (d.m_Flags & CreationFlags.Delete) != 0) continue;
                var c = EntityManager.GetComponentData<NetCourse>(e); float2 part = new float2(c.m_StartPosition.m_CourseDelta, c.m_EndPosition.m_CourseDelta); var along = new P[9]; double half = EntityManager.HasComponent<NetGeometryData>(d.m_Prefab) ? EntityManager.GetComponentData<NetGeometryData>(d.m_Prefab).m_DefaultWidth / 2 : 6;
                for (int i = 0; i < along.Length; i++) along[i] = Of(MathUtils.Position(c.m_Curve, math.lerp(part.x, part.y, i / (along.Length - 1f))));
                c.m_StartPosition.m_Elevation = (float)ditch.Node(Of(c.m_StartPosition.m_Position), math.cmin(c.m_StartPosition.m_Elevation), along[1].Flat - along[0].Flat, half); c.m_EndPosition.m_Elevation = (float)ditch.Node(Of(c.m_EndPosition.m_Position), math.cmin(c.m_EndPosition.m_Elevation), along[8].Flat - along[7].Flat, half);
                c.m_Elevation = (float)ditch.Middle(along, math.cmin(c.m_Elevation), half); EntityManager.SetComponentData(e, c);
            }
        }

        private static P Of(float3 p) => new P(new V(p.x, p.z), p.y);
    }

    /// <summary>Lowers or raises the land itself, as the game's own terrain tool does, for sides that are gentler than those that the game makes beside a road.</summary>
    internal static class Digging
    {
        public static void Dig(World world, Ditch ditch, double sides)
        {
            ditch.Area(sides, out var from, out var to); int changed = Change(world, from, to, (p, now) => ditch.Shaped(p, now, sides));
            if (changed > 0) Mod.log.Info($"Land: sides of {sides:0} degrees, {changed} places of the land are {(ditch.raised ? "higher" : "lower")} now"); else if (changed < 0) Mod.log.Warn("Land: the sides stay steep");
        }

        /// <summary>Gives the land in this area new heights, each from its place and its height now. How many places have changed, or -1 when the land can't be reached.</summary>
        public static int Change(World world, V from, V to, Func<V, double, double> height)
        {
            var terrain = world.GetOrCreateSystemManaged<TerrainSystem>(); if (!(terrain.heightmap is RenderTexture map)) { Mod.log.Warn("Land: it is not where it was in the game"); return -1; }
            // One place of the map every 3.5 m. Its first one lies half of that inside the corner.
            float2 per = new float2(map.width, map.height) / terrain.playableArea, off = terrain.playableOffset, range = terrain.heightScaleOffset;
            int2 a = math.max(0, (int2)math.floor((new float2((float)from.x, (float)from.z) - off) * per)), b = math.min(new int2(map.width, map.height), (int2)math.ceil((new float2((float)to.x, (float)to.z) - off) * per)), n = b - a; if (math.any(n < 1)) return 0;
            var read = AsyncGPUReadback.Request(map, 0, a.x, n.x, a.y, n.y, 0, 1); read.WaitForCompletion(); if (read.hasError) { Mod.log.Warn("Land: it could not be read"); return -1; }
            var land = read.GetData<ushort>().ToArray(); int changed = 0; if (land.Length != n.x * n.y) { Mod.log.Warn($"Land: {land.Length} heights for {n.x} x {n.y} places"); return -1; }
            for (int z = 0; z < n.y; z++) for (int x = 0; x < n.x; x++)
            {
                var at = (new float2(a.x + x, a.y + z) + 0.5f) / per + off; int was = land[x + z * n.x]; double now = was / 65535.0 * range.x + range.y, then = height(new V(at.x, at.y), now); if (then == now) continue;
                int h = (int)Math.Round(math.clamp((then - range.y) / range.x, 0, 1) * 65535); if (h != was) { land[x + z * n.x] = (ushort)h; changed++; }
            }
            if (changed == 0) return 0; var part = new Texture2D(n.x, n.y, GraphicsFormat.R16_UNorm, TextureCreationFlags.None);
            try
            {
                part.SetPixelData(land, 0); part.Apply(false); Graphics.CopyTexture(part, 0, 0, 0, 0, n.x, n.y, map, 0, 0, a.x, a.y);
                // A brush that changes nothing: with it the game takes notice of the new heights, as after its own terrain tool.
                float2 min = a / per + off, max = b / per + off; var middle = (min + max) / 2;
                terrain.ApplyBrush(TerraformingType.Shift, new Bounds2(min, max), new Brush { m_Position = new float3(middle.x, 0f, middle.y), m_Size = math.cmax(max - min), m_Strength = 1f, m_Opacity = 1f }, Texture2D.blackTexture);
                return changed;
            }
            finally { UnityEngine.Object.Destroy(part); }
        }
    }
}
