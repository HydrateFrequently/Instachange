using System;
using System.Collections.Generic;
using System.Linq;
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

        private string m_Wrong;

        /// <summary>Whatever goes wrong here, the game builds the roads as it would without this: with walls, or as a tunnel or a bridge.</summary>
        [Preserve]
        protected override void OnUpdate() { try { Level(); } catch (Exception e) { if (m_Wrong != e.Message) { m_Wrong = e.Message; Mod.log.Error(e, "ditch"); } } }

        private void Level()
        {
            if (m_Tools.activeTool == m_Tool && m_Tool.Laid != null) { CompleteDependency(); Again(m_Tool.Laid); return; }
            var ditch = m_Tools.activeTool == m_Tool ? m_Tool.Ditch : null; var banks = m_Tools.activeTool == m_Tool ? m_Tool.Banks : null; if (ditch == null && banks == null) return; CompleteDependency();
            using (var all = m_Courses.ToEntityArray(Allocator.Temp)) foreach (var e in all)
            {
                var d = EntityManager.GetComponentData<CreationDefinition>(e); if (d.m_Original != Entity.Null || (d.m_Flags & CreationFlags.Delete) != 0) continue;
                var c = EntityManager.GetComponentData<NetCourse>(e); float2 part = new float2(c.m_StartPosition.m_CourseDelta, c.m_EndPosition.m_CourseDelta); var along = new P[9]; double half = EntityManager.HasComponent<NetGeometryData>(d.m_Prefab) ? EntityManager.GetComponentData<NetGeometryData>(d.m_Prefab).m_DefaultWidth / 2 : 6;
                for (int i = 0; i < along.Length; i++) along[i] = Of(MathUtils.Position(c.m_Curve, math.lerp(part.x, part.y, i / (along.Length - 1f))));
                if (banks != null)
                {
                    double from = math.cmin(c.m_StartPosition.m_Elevation), to = math.cmin(c.m_EndPosition.m_Elevation), own = math.cmin(c.m_Elevation), a = banks.Node(Of(c.m_StartPosition.m_Position), from, along[1].Flat - along[0].Flat, half), b = banks.Node(Of(c.m_EndPosition.m_Position), to, along[8].Flat - along[7].Flat, half), m = banks.Middle(along, own, from, to, half);
                    // What the game has measured stays, unless something else is said: the two sides of a road can differ.
                    if (a != from) c.m_StartPosition.m_Elevation = (float)a; if (b != to) c.m_EndPosition.m_Elevation = (float)b; if (m != own) c.m_Elevation = (float)m; EntityManager.SetComponentData(e, c); continue;
                }
                c.m_StartPosition.m_Elevation = (float)ditch.Node(Of(c.m_StartPosition.m_Position), math.cmin(c.m_StartPosition.m_Elevation), along[1].Flat - along[0].Flat, half); c.m_EndPosition.m_Elevation = (float)ditch.Node(Of(c.m_EndPosition.m_Position), math.cmin(c.m_EndPosition.m_Elevation), along[8].Flat - along[7].Flat, half);
                c.m_Elevation = (float)ditch.Middle(along, math.cmin(c.m_Elevation), half); EntityManager.SetComponentData(e, c);
            }
        }

        /// <summary>Old roads that come back lie as high above the land as before, whatever the land is like now.</summary>
        private void Again(List<UndoSystem.Old> old)
        {
            using (var all = m_Courses.ToEntityArray(Allocator.Temp)) foreach (var e in all)
            {
                var d = EntityManager.GetComponentData<CreationDefinition>(e); if (d.m_Original != Entity.Null || (d.m_Flags & CreationFlags.Delete) != 0) continue; var c = EntityManager.GetComponentData<NetCourse>(e);
                P from = Of(c.m_StartPosition.m_Position), to = Of(c.m_EndPosition.m_Position), middle = Of(MathUtils.Position(c.m_Curve, math.lerp(c.m_StartPosition.m_CourseDelta, c.m_EndPosition.m_CourseDelta, 0.5f))); var o = old.FirstOrDefault(x => x.prefab == d.m_Prefab && x.road.Has(from, middle, to)); if (o == null) continue;
                V a = o.road.Up(from), b = o.road.Up(to), m = o.road.up; c.m_StartPosition.m_Elevation = new float2((float)a.x, (float)a.z); c.m_EndPosition.m_Elevation = new float2((float)b.x, (float)b.z); c.m_Elevation = new float2((float)m.x, (float)m.z); EntityManager.SetComponentData(e, c);
            }
        }

        private static P Of(float3 p) => new P(new V(p.x, p.z), p.y);
    }

    /// <summary>Lowers or raises the land itself, as the game's own terrain tool does, for sides that are gentler than those that the game makes beside a road.</summary>
    internal static class Digging
    {
        /// <summary>One place of the land's map that has changed, and its height before and after, as the map has them.</summary>
        public struct Place { public int x, z; public ushort was, now; }

        /// <summary>note: gets every place that changes, for Back.</summary>
        public static void Dig(World world, Ditch ditch, double sides, List<Place> note = null)
        {
            ditch.Area(sides, out var from, out var to); int changed = Change(world, from, to, (p, now) => ditch.Shaped(p, now, sides), note);
            if (changed > 0) Mod.log.Info($"Land: sides of {sides:0} degrees, {changed} places of the land are {(ditch.raised ? "higher" : "lower")} now"); else if (changed < 0) Mod.log.Warn("Land: the sides stay steep");
        }

        /// <summary>The same for the banks and cuts beside an interchange, by the calculation that the preview shows.</summary>
        public static void Dig(World world, Banks banks, List<Place> note = null)
        {
            int changed = Change(world, banks.from, banks.to, (land, n, first, step, high, low, set) => banks.Shape(land, n.x, n.y, first, step, high, low, set), note);
            if (changed > 0) Mod.log.Info($"Land: banks and cuts of {banks.sides:0} degrees, {changed} places, {banks.Set.Count(s => s)} of {banks.Set.Count} roads"); else if (changed < 0) Mod.log.Warn("Land: no banks");
        }

        /// <summary>Changes a piece of the land's map: heights, how many places each way, where the first one lies, the step from place to place, the heights at 65535 and at 0, and what gets each place with its new height before that is written.</summary>
        public delegate void Shaping(ushort[] land, int2 n, V first, V step, double high, double low, Action<int, int, ushort> set);

        /// <summary>Gives the land in this area new heights, each from its place and its height now. How many places have changed, or -1 when the land can't be reached.</summary>
        public static int Change(World world, V from, V to, Func<V, double, double> height, List<Place> note = null) => Change(world, from, to, (land, n, first, step, high, low, set) =>
        {
            for (int z = 0; z < n.y; z++) for (int x = 0; x < n.x; x++)
            {
                int was = land[x + z * n.x]; double now = was / 65535.0 * (high - low) + low, then = height(new V(first.x + x * step.x, first.z + z * step.z), now); if (then == now) continue;
                int h = (int)Math.Round(Math.Max(0, Math.Min(1, (then - low) / (high - low))) * 65535); if (h != was) { set(x, z, (ushort)h); land[x + z * n.x] = (ushort)h; }
            }
        }, note);

        private static int Change(World world, V from, V to, Shaping shape, List<Place> note)
        {
            var terrain = world.GetOrCreateSystemManaged<TerrainSystem>(); if (!(terrain.heightmap is RenderTexture map)) { Mod.log.Warn("Land: it is not where it was in the game"); return -1; }
            // One place of the map every 3.5 m. Its first one lies half of that inside the corner.
            float2 per = new float2(map.width, map.height) / terrain.playableArea, off = terrain.playableOffset, range = terrain.heightScaleOffset;
            int2 a = math.max(0, (int2)math.floor((new float2((float)from.x, (float)from.z) - off) * per)), b = math.min(new int2(map.width, map.height), (int2)math.ceil((new float2((float)to.x, (float)to.z) - off) * per)), n = b - a; if (math.any(n < 1)) return 0;
            var read = AsyncGPUReadback.Request(map, 0, a.x, n.x, a.y, n.y, 0, 1); read.WaitForCompletion(); if (read.hasError) { Mod.log.Warn("Land: it could not be read"); return -1; }
            var land = read.GetData<ushort>().ToArray(); int changed = 0; if (land.Length != n.x * n.y) { Mod.log.Warn($"Land: {land.Length} heights for {n.x} x {n.y} places"); return -1; }
            var first = (new float2(a) + 0.5f) / per + off; shape(land, n, new V(first.x, first.y), new V(1 / per.x, 1 / per.y), range.x + range.y, range.y, (x, z, h) => { changed++; note?.Add(new Place { x = a.x + x, z = a.y + z, was = land[x + z * n.x], now = h }); });
            if (changed == 0) return 0; Put(terrain, map, land, a, n, per, off); return changed;
        }

        /// <summary>Gives the land back the heights that it had before Dig, or, again, those from after it. Places that somebody has changed since stay as they are.</summary>
        public static void Back(World world, List<Place> places, bool again = false)
        {
            var terrain = world.GetOrCreateSystemManaged<TerrainSystem>(); if (places.Count == 0 || !(terrain.heightmap is RenderTexture map)) return;
            float2 per = new float2(map.width, map.height) / terrain.playableArea, off = terrain.playableOffset; int2 a = new int2(places.Min(p => p.x), places.Min(p => p.z)), n = new int2(places.Max(p => p.x), places.Max(p => p.z)) + 1 - a;
            var read = AsyncGPUReadback.Request(map, 0, a.x, n.x, a.y, n.y, 0, 1); read.WaitForCompletion(); if (read.hasError) { Mod.log.Warn("Land: it could not be read, so it stays"); return; }
            var land = read.GetData<ushort>().ToArray(); if (land.Length != n.x * n.y) return; int back = 0;
            foreach (var p in places) { int i = p.x - a.x + (p.z - a.y) * n.x; if (Math.Abs(land[i] - (again ? p.was : p.now)) > 1) continue; land[i] = again ? p.now : p.was; back++; }
            if (back > 0) Put(terrain, map, land, a, n, per, off); Mod.log.Info($"Land: {back} of {places.Count} places are as high as {(again ? "the interchange made them" : "before")}");
        }

        /// <summary>How often this has changed the land.</summary>
        public static int Changes { get; private set; }

        /// <summary>Writes heights into the land's map. a, n: the first place and how many each way.</summary>
        private static void Put(TerrainSystem terrain, RenderTexture map, ushort[] land, int2 a, int2 n, float2 per, float2 off)
        {
            Changes++; int2 b = a + n; var part = new Texture2D(n.x, n.y, GraphicsFormat.R16_UNorm, TextureCreationFlags.None);
            try
            {
                part.SetPixelData(land, 0); part.Apply(false); Graphics.CopyTexture(part, 0, 0, 0, 0, n.x, n.y, map, 0, 0, a.x, a.y);
                // A brush that changes nothing: with it the game takes notice of the new heights, as after its own terrain tool.
                float2 min = a / per + off, max = b / per + off; var middle = (min + max) / 2;
                terrain.ApplyBrush(TerraformingType.Shift, new Bounds2(min, max), new Brush { m_Position = new float3(middle.x, 0f, middle.y), m_Size = math.cmax(max - min), m_Strength = 1f, m_Opacity = 1f }, Texture2D.blackTexture);
            }
            finally { UnityEngine.Object.Destroy(part); }
        }
    }
}
