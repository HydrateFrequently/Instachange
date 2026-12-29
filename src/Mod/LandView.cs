using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Colossal.Mathematics;
using Game;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Rendering;
using Game.Simulation;
using Game.Tools;
using RampSolver;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Scripting;

namespace Instachange
{
    /// <summary>
    /// Shows the land of the preview as it will be once that is built: out of the way of roads that lie just below it, and with the ditch or the raised land. By itself the game moves the land only for
    /// roads that are built, and until then it covers those of the preview. The game draws the land from four pictures of its heights, coarse to fine (TerrainSystem's cascade).
    /// This draws the new shape into a copy of them and lets the land be drawn from that. The heights themselves, which the game counts with and saves, stay as they are, so there
    /// is nothing to put back. See docs/game.md, "The land in the preview".
    /// </summary>
    public sealed partial class LandViewSystem : GameSystemBase
    {
        private static readonly int s_All = Shader.PropertyToID("colossal_TerrainTextureArray"), s_Own = Shader.PropertyToID("_HeightMapArray");
        private TerrainSystem m_Terrain;
        private ToolSystem m_Tools;
        private InterchangeTool m_Tool;
        private RenderTexture m_Copy;
        private Texture2D m_Land;
        private CommandBuffer m_Commands;
        /// <summary>What is drawn now. The next one is worked out beside the game, and until it is there the last one stays.</summary>
        private Relief m_Relief;
        private Ditch m_NextDitch;
        private double m_NextSides = -1;
        /// <summary>The roads of the preview, and a number that is another one when any of them has changed.</summary>
        private EntityQuery m_Roads;
        private int m_NextRoads;
        private Task<Relief> m_Next;
        private bool m_New, m_On, m_Dug, m_NextDug, m_Broken, m_Told;

        /// <summary>The ditch or the raised land is shown. While something is dragged it can be a moment behind the roads.</summary>
        internal bool Shows => m_On && m_Dug;
        /// <summary>The land is shown in another shape than it has, for a ditch or out of the way of a road. For the test in the game.</summary>
        internal bool Changes => m_On;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate(); m_Terrain = World.GetOrCreateSystemManaged<TerrainSystem>(); m_Tools = World.GetOrCreateSystemManaged<ToolSystem>(); m_Tool = World.GetOrCreateSystemManaged<InterchangeTool>(); m_Commands = new CommandBuffer { name = "Instachange land" };
            m_Roads = GetEntityQuery(ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<Composition>(), ComponentType.ReadOnly<EdgeGeometry>(), ComponentType.ReadOnly<StartNodeGeometry>(), ComponentType.ReadOnly<EndNodeGeometry>(), ComponentType.Exclude<Deleted>());
        }

        [Preserve]
        protected override void OnDestroy() { Off(); Release(); m_Commands.Release(); base.OnDestroy(); }

        [Preserve]
        protected override void OnUpdate()
        {
            bool active = m_Tools.activeTool == m_Tool; if (!active || m_Broken) { Off(); if (!active) Release(); return; }
            try
            {
                var ditch = m_Tool.Ditch; int roads = Number(); if (ditch == null && roads == 0) { Off(); return; }
                if (m_Next != null && m_Next.IsCompleted) { var done = m_Next; m_Next = null; Take(done.Result); }
                if (m_Next == null && (m_NextDitch != ditch || m_NextSides != m_Tool.choice.Sides || m_NextRoads != roads)) { var watch = Stopwatch.StartNew(); Start(ditch, m_Tool.choice.Sides, roads); if (ditch == null && m_Tool.Dragging(out _, out _)) m_Took.Add(watch.Elapsed.TotalMilliseconds); }
                if (m_Took.Count > 0 && !m_Tool.Dragging(out _, out _)) Told();
                if (m_Relief != null) Draw();
            }
            catch (Exception e) { m_Broken = true; Off(); Release(); Mod.log.Warn("The preview can't show the land, so only its edges are painted: " + e); }
        }

        /// <summary>How long each new shape of the land has held up the game during this drag, in milliseconds.</summary>
        private readonly List<double> m_Took = new List<double>();

        /// <summary>After a drag: one line in the log when it was slow.</summary>
        private void Told()
        {
            m_Took.Sort(); double longest = m_Took[m_Took.Count - 1], middle = m_Took[m_Took.Count / 2]; int n = m_Took.Count; m_Took.Clear();
            if (longest > kLong) Mod.log.Info(FormattableString.Invariant($"Land: {n} new shapes while dragging, longest {longest:0.0} ms, middle {middle:0.0} ms"));
        }

        /// <summary>0 when the preview has no roads. While something is dragged the game makes them anew all the time, in any order, so only their shape and kind count, and not which entities they are.</summary>
        private int Number()
        {
            if (m_Roads.IsEmptyIgnoreFilter) return 0; uint r = 1;
            using (var temps = m_Roads.ToComponentDataArray<Temp>(Allocator.Temp)) using (var kinds = m_Roads.ToComponentDataArray<Composition>(Allocator.Temp)) using (var shapes = m_Roads.ToComponentDataArray<EdgeGeometry>(Allocator.Temp))
                for (int i = 0; i < shapes.Length; i++) { var g = shapes[i]; var k = kinds[i]; r += math.hash(new uint4((uint)temps[i].m_Flags, math.hash(new int3(k.m_Edge.Index, k.m_StartNode.Index, k.m_EndNode.Index)), math.hash(new float3x4(g.m_Bounds.min, g.m_Bounds.max, g.m_Start.m_Left.a, g.m_End.m_Right.d)), math.hash(new float3x2(g.m_Start.m_Right.a, g.m_End.m_Left.d)))); }
            return r == 0 ? 1 : (int)r;
        }

        /// <summary>The roads of the preview that the land could cover, as the game draws them. Those in tunnels stay covered.</summary>
        private List<Relief.Strip> Strips()
        {
            var r = new List<Relief.Strip>(); m_Roads.CompleteDependency();
            using (var all = m_Roads.ToEntityArray(Allocator.Temp)) foreach (var e in all)
            {
                if ((EntityManager.GetComponentData<Temp>(e).m_Flags & (TempFlags.Delete | TempFlags.Hidden | TempFlags.Cancel)) != 0) continue; var type = EntityManager.GetComponentData<PrefabRef>(e).m_Prefab;
                if (!EntityManager.HasComponent<NetGeometryData>(type) || (EntityManager.GetComponentData<NetGeometryData>(type).m_Flags & (Game.Net.GeometryFlags.FlattenTerrain | Game.Net.GeometryFlags.ClipTerrain)) == 0) continue;
                var parts = EntityManager.GetComponentData<Composition>(e); var g = EntityManager.GetComponentData<EdgeGeometry>(e); if (Kind(parts.m_Edge, out float up, out bool walls)) { Add(r, g.m_Start.m_Left, g.m_Start.m_Right, up, walls); Add(r, g.m_End.m_Left, g.m_End.m_Right, up, walls); }
                if (Kind(parts.m_StartNode, out up, out walls)) Add(r, EntityManager.GetComponentData<StartNodeGeometry>(e).m_Geometry, up, walls); if (Kind(parts.m_EndNode, out up, out walls)) Add(r, EntityManager.GetComponentData<EndNodeGeometry>(e).m_Geometry, up, walls);
            }
            return r;
        }

        /// <summary>up: how high the lowest part of its surface lies above its curve. False for a tunnel.</summary>
        private bool Kind(Entity composition, out float up, out bool walls)
        {
            up = 0; walls = false; if (!EntityManager.HasComponent<NetCompositionData>(composition)) return false; var c = EntityManager.GetComponentData<NetCompositionData>(composition);
            up = math.clamp(math.min(c.m_SurfaceHeight.min, math.cmin(c.m_EdgeHeights)), -2f, 0f); walls = ((c.m_Flags.m_Left | c.m_Flags.m_Right) & CompositionFlags.Side.Lowered) != 0; return (c.m_Flags.m_General & CompositionFlags.General.Tunnel) == 0;
        }

        private static void Add(List<Relief.Strip> to, EdgeNodeGeometry g, float up, bool walls)
        {
            // As CullRoadsJob takes them: with a middle radius each half is as wide as the road, otherwise they lie side by side.
            if (g.m_MiddleRadius > 0f) { Add(to, g.m_Left.m_Left, g.m_Left.m_Right, up, walls); Add(to, g.m_Right.m_Left, g.m_Right.m_Right, up, walls); } else { Add(to, g.m_Left.m_Left, g.m_Middle, up, walls); Add(to, g.m_Middle, g.m_Right.m_Right, up, walls); }
        }

        /// <summary>left, right: the borders.</summary>
        private static void Add(List<Relief.Strip> to, Bezier4x3 left, Bezier4x3 right, float up, bool walls)
        {
            int n = (int)math.clamp(math.ceil(math.max(math.distance(left.a.xz, left.d.xz), math.distance(right.a.xz, right.d.xz)) / 10f), 2f, 100f); float3 a = left.a, b = right.a;
            for (int i = 1; i <= n; i++)
            {
                float3 c = MathUtils.Position(left, i / (float)n), d = MathUtils.Position(right, i / (float)n), from = (a + b) / 2, end = (c + d) / 2;
                to.Add(new Relief.Strip { from = new V(from.x, from.z), to = new V(end.x, end.z), fromY = math.min(a.y, b.y) + up, toY = math.min(c.y, d.y) + up, fromHalf = math.distance(a.xz, b.xz) / 2, toHalf = math.distance(c.xz, d.xz) / 2, walls = walls }); a = c; b = d;
            }
        }

        /// <summary>Works out the shape from the heights that the game counts with. A ditch takes a while, so that happens on other threads. For roads alone it is quick, and the land has to go along with them. Only when the last one took too long, with very many roads on the ground, the next is made there too and comes a frame later.</summary>
        private void Start(Ditch ditch, double sides, int number)
        {
            m_NextDitch = ditch; m_NextSides = sides; m_NextRoads = number; var data = m_Terrain.GetHeightData(); int2 size = data.resolution.xz; if (!data.isCreated || data.heights.Length != size.x * size.y) return; var roads = Strips();
            float2 per = size / m_Terrain.playableArea, off = m_Terrain.playableOffset, range = m_Terrain.heightScaleOffset; V from = new V(1e9, 1e9), to = new V(-1e9, -1e9); if (ditch != null) ditch.Area(sides, out from, out to);
            foreach (var r in roads) { double far = math.max(r.fromHalf, r.toHalf) + kAround; from = new V(math.min(from.x, math.min(r.from.x, r.to.x) - far), math.min(from.z, math.min(r.from.z, r.to.z) - far)); to = new V(math.max(to.x, math.max(r.from.x, r.to.x) + far), math.max(to.z, math.max(r.from.z, r.to.z) + far)); }
            // In steps of 64 places, so that the picture for it seldom changes its size.
            float2 low = math.clamp((new float2((float)from.x, (float)from.z) - off) * per, -1f, size + 1), high = math.clamp((new float2((float)to.x, (float)to.z) - off) * per, -1f, size + 1);
            int2 a = math.max(0, (int2)math.floor(low / 64f) * 64), n = math.min(size, (int2)math.ceil(high / 64f) * 64) - a; if (math.any(n < 2)) { Nothing(); return; } // outside of the map, or no roads
            // Without a ditch the heights are done with once Take has them, so the same room serves again.
            var now = ditch == null && m_Room?.Length == n.x * n.y ? m_Room : new ushort[n.x * n.y]; if (ditch == null) m_Room = now; for (int z = 0; z < n.y; z++) NativeArray<ushort>.Copy(data.heights, a.x + (a.y + z) * size.x, now, z * n.x, n.x);
            var first = new V(off.x + 0.5 / per.x, off.y + 0.5 / per.y); var step = new V(1 / per.x, 1 / per.y); m_NextDug = ditch != null; Func<Relief> work = () => { var watch = Stopwatch.StartNew(); var relief = new Relief(ditch, sides, a.x, a.y, n.x, n.y, now, first, step, range.x + range.y, range.y, roads); m_Slow = watch.Elapsed.TotalMilliseconds > kLong; return relief; };
            if (ditch != null || m_Slow) m_Next = Task.Run(work); else Take(work());
        }

        private ushort[] m_Room;
        private volatile bool m_Slow;
        /// <summary>Longer than this, in milliseconds, would be felt while dragging.</summary>
        private const double kLong = 4;

        /// <summary>So far beside a road its sides can reach, in metres.</summary>
        private const double kAround = 25;

        /// <summary>The land is shown as it is, until something changes.</summary>
        private void Nothing() { m_Relief = null; Back(); }

        private void Take(Relief relief)
        {
            m_Dug = m_NextDug; if (relief.parts.Count == 0) { Nothing(); return; } if (m_Land != null && (m_Land.width != relief.wide || m_Land.height != relief.deep)) { UnityEngine.Object.Destroy(m_Land); m_Land = null; }
            if (m_Land == null) m_Land = new Texture2D(relief.wide, relief.deep, GraphicsFormat.R16_UNorm, TextureCreationFlags.None) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            m_Land.SetPixelData(relief.heights, 0); m_Land.Apply(false); m_Relief = relief; m_New = true;
            if (!m_Told) { m_Told = true; Mod.log.Info($"Land: the preview shows it, {relief.wide} x {relief.deep} places in {relief.parts.Count} parts"); }
        }

        private void Draw()
        {
            if (!(m_Terrain.GetCascadeTexture() is RenderTexture real)) return;
            bool all = !m_On;
            if (m_Copy == null || m_Copy.width != real.width || m_Copy.height != real.height)
            {
                Release(false); m_Copy = new RenderTexture(real.descriptor) { name = "Instachange land", filterMode = real.filterMode, wrapMode = real.wrapMode, hideFlags = HideFlags.HideAndDontSave }; m_Copy.Create(); all = true;
            }
            // Only what the game has drawn anew in this frame. For a new shape the land as it is comes back first, where the last one was.
            bool shape = m_New; var areas = m_Terrain.heightMapSliceArea; var drawn = m_Terrain.heightMapSliceUpdated; m_New = false; m_Commands.Clear(); bool any = false;
            float2 per = new float2(real.width, real.height) / m_Terrain.playableArea, from = new float2(m_Relief.x, m_Relief.z) / per + m_Terrain.playableOffset, size = new float2(m_Relief.wide, m_Relief.deep) / per;
            for (int i = 0; i < areas.Length; i++)
            {
                bool whole = all || m_Terrain.heightMapRenderRequired && drawn[i]; if (!whole && !shape) continue; any = true; float2 corner = areas[i].xy, wide = areas[i].zw - corner, pixels = new float2(real.width, real.height) / wide; bool set = false;
                if (whole || math.any(wide <= 0f)) m_Commands.CopyTexture(real, i, 0, m_Copy, i, 0);
                else
                {
                    int2 a = (int2)math.clamp(math.floor((m_DrawnFrom - corner) * pixels), 0f, new float2(real.width, real.height)), b = (int2)math.clamp(math.ceil((m_DrawnTo - corner) * pixels), 0f, new float2(real.width, real.height));
                    if (math.all(b > a)) m_Commands.CopyTexture(real, i, 0, a.x, a.y, b.x - a.x, b.y - a.y, m_Copy, i, 0, a.x, a.y);
                }
                if (math.any(wide <= 0f)) continue;
                foreach (var p in m_Relief.parts)
                {
                    float2 a = math.clamp(math.floor((from + new float2(p[0], p[1]) / per - corner) * pixels), 0f, new float2(real.width, real.height)), b = math.clamp(math.ceil((from + new float2(p[0] + p[2], p[1] + p[3]) / per - corner) * pixels), 0f, new float2(real.width, real.height)); if (math.any(b <= a)) continue;
                    if (!set) { set = true; m_Commands.SetRenderTarget(new RenderTargetIdentifier(m_Copy), 0, CubemapFace.Unknown, i); }
                    m_Commands.EnableScissorRect(new Rect(a.x, a.y, b.x - a.x, b.y - a.y)); m_Commands.Blit(m_Land, BuiltinRenderTextureType.CurrentActive, wide / size, (corner - from) / size);
                }
                if (set) m_Commands.DisableScissorRect();
            }
            if (any) Graphics.ExecuteCommandBuffer(m_Commands); m_On = true; m_DrawnFrom = from; m_DrawnTo = from + size; Use(m_Copy);
        }

        /// <summary>The corners of what has been drawn into the copy last.</summary>
        private float2 m_DrawnFrom, m_DrawnTo;

        /// <summary>What the land is drawn from, and what grass and paint are laid on.</summary>
        private static void Use(Texture heights)
        {
            Shader.SetGlobalTexture(s_All, heights); var surface = TerrainSurface.GetValidSurface(); if (surface == null) return; surface.CascadeTexture = heights; if (surface.material != null) surface.material.SetTexture(s_Own, heights);
        }

        private void Off()
        {
            if (m_Next != null) m_Room = null; // it may still be writing there
            m_Relief = null; m_NextDitch = null; m_NextRoads = 0; m_Next = null; Back();
        }

        private void Back()
        {
            m_Dug = false; if (!m_On) return; m_On = false; var real = m_Terrain.GetCascadeTexture(); if (real != null) Use(real);
        }

        /// <summary>The copy is large, so it is only there while the tool is.</summary>
        private void Release(bool land = true)
        {
            if (m_Copy != null) { m_Copy.Release(); UnityEngine.Object.Destroy(m_Copy); m_Copy = null; } if (land) m_Room = null; if (land && m_Land != null) { UnityEngine.Object.Destroy(m_Land); m_Land = null; }
        }
    }
}
