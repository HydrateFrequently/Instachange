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
        private ResultViewSystem m_Result;
        private RenderTexture m_Copy;
        private Texture2D m_Land;
        private CommandBuffer m_Commands;
        /// <summary>What is drawn now. The next one is worked out beside the game, and until it is there the last one stays.</summary>
        private Relief m_Relief;
        private Ditch m_NextDitch;
        private Banks m_NextBanks;
        private Bare m_NextBare;
        private double m_NextSides = -1;
        /// <summary>The roads of the preview, and a number that is another one when any of them has changed.</summary>
        private EntityQuery m_Roads, m_Old;
        private Cuts m_Cuts;
        private int m_NextRoads; private bool m_NextCut;
        private Task<Relief> m_Next;
        private bool m_New, m_On, m_Dug, m_NextDug, m_Broken, m_Told;

        /// <summary>The ditch or the raised land is shown. While something is dragged it can be a moment behind the roads.</summary>
        internal bool Shows => m_On && m_Dug;
        /// <summary>The land is shown in another shape than it has, for a ditch or out of the way of a road. For the test in the game.</summary>
        internal bool Changes => m_On;

        /// <summary>The old roads are hidden, so the land is shown without what they did to it.</summary>
        private bool Without => m_Result.On;

        /// <summary>The roads that the land is laid for. For the test in the game.</summary>
        internal List<Relief.Strip> Roads() => Strips();

        /// <summary>How high the land is shown at a place, or null where it is shown as it is. For the test in the game.</summary>
        internal double? Shown(V v)
        {
            if (!m_On || m_Relief == null) return null; var data = m_Terrain.GetHeightData(); float2 per = data.resolution.xz / m_Terrain.playableArea, at = (new float2((float)v.x, (float)v.z) - m_Terrain.playableOffset) * per - 0.5f, range = m_Terrain.heightScaleOffset; double? h = m_Relief.At(at.x, at.y); return h == null ? h : h / 65535 * range.x + range.y;
        }

        [Preserve]
        protected override void OnCreate()
        {
            m_Result = World.GetOrCreateSystemManaged<ResultViewSystem>();
            base.OnCreate(); m_Terrain = World.GetOrCreateSystemManaged<TerrainSystem>(); m_Tools = World.GetOrCreateSystemManaged<ToolSystem>(); m_Tool = World.GetOrCreateSystemManaged<InterchangeTool>(); m_Commands = new CommandBuffer { name = "Instachange land" };
            m_Roads = GetEntityQuery(ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<Composition>(), ComponentType.ReadOnly<EdgeGeometry>(), ComponentType.ReadOnly<StartNodeGeometry>(), ComponentType.ReadOnly<EndNodeGeometry>(), ComponentType.Exclude<Deleted>());
            m_Old = GetEntityQuery(ComponentType.ReadOnly<Hidden>(), ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<Composition>(), ComponentType.ReadOnly<EdgeGeometry>(), ComponentType.ReadOnly<StartNodeGeometry>(), ComponentType.ReadOnly<EndNodeGeometry>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>()); m_Cuts = new Cuts(World);
        }

        /// <summary>For the test in the game: how the roads are cut out of the land.</summary>
        internal Cuts Cuts => m_Cuts;

        [Preserve]
        protected override void OnDestroy() { m_Cuts.Release(); Off(); Release(); m_Commands.Release(); base.OnDestroy(); }

        [Preserve]
        protected override void OnUpdate()
        {
            bool active = m_Tools.activeTool == m_Tool; if (!active || m_Broken) { Off(); m_Cuts.Off(); if (!active) { Release(); m_Cuts.Release(); Natural.Forget(); } return; }
            var all = Stopwatch.StartNew(); try
            {
                Natural.Update(m_Terrain); var bare = Without && m_Tool.Land != null && m_Tool.Land.Any ? m_Tool.Land : null; var ditch = m_Tool.Ditch; var banks = m_Tool.Banks != null && m_Tool.Banks.Any ? m_Tool.Banks : null; int roads = Number(); Cut(roads); if (ditch == null && banks == null && bare == null && roads == 0) { Off(); return; }
                if (m_Next != null && m_Next.IsCompleted) { var done = m_Next; m_Next = null; Take(done.Result); }
                if (m_Next == null && (m_NextDitch != ditch || m_NextBanks != banks || m_NextBare != bare || m_NextSides != m_Tool.choice.Sides || m_NextRoads != roads || m_NextCut != m_Cuts.On)) { var watch = Stopwatch.StartNew(); Start(ditch, banks, bare, m_Tool.choice.Sides, roads); if (ditch == null && m_Tool.Dragging(out _, out _)) m_Took.Add(watch.Elapsed.TotalMilliseconds); }
                if (m_Took.Count > 0 && !m_Tool.Dragging(out _, out _)) Told();
                if (m_Relief != null) Draw();
            }
            catch (Exception e) { m_Broken = true; Off(); m_Cuts.Release(); Release(); Mod.log.Warn("The preview can't show the land, so only its edges are painted: " + e); }
            finally { Pace.Add(Pace.Part.Land, all); }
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
            // The old ones as well: which are drawn, and which are not.
            r += Without ? 7u : 0u; using (var old = m_Old.ToEntityArray(Allocator.Temp)) using (var shapes = m_Old.ToComponentDataArray<EdgeGeometry>(Allocator.Temp)) for (int i = 0; i < old.Length; i++) r += math.hash(new uint3((uint)old[i].Index, (uint)old[i].Version, math.hash(new float3x2(shapes[i].m_Start.m_Left.a, shapes[i].m_End.m_Right.d))));
            return r == 0 ? 1 : (int)r;
        }

        /// <summary>What the roads of the preview do to the land, and what those do to it that are not drawn. Worked out anew when any of them has changed.</summary>
        private readonly List<TerrainSystem.LaneSection> m_Move = new List<TerrainSystem.LaneSection>(), m_Seen = new List<TerrainSystem.LaneSection>(), m_Unseen = new List<TerrainSystem.LaneSection>();
        private int m_CutFor, m_OutWas;
        /// <summary>The built roads that are not drawn themselves: hidden ones, and those of which the preview has a copy.</summary>
        private readonly HashSet<Entity> m_Out = new HashSet<Entity>();

        private void Cut(int number)
        {
            if (number == 0) { m_CutFor = 0; m_Cuts.Off(); return; } if (number == m_CutFor && (m_Cuts.On || m_Cuts.Broken)) return; m_CutFor = number; m_Move.Clear(); m_Seen.Clear(); int was = m_OutWas; m_Out.Clear(); m_Roads.CompleteDependency(); m_Old.CompleteDependency();
            using (var all = m_Roads.ToEntityArray(Allocator.Temp)) foreach (var e in all) { var t = EntityManager.GetComponentData<Temp>(e); var flags = t.m_Flags; if (t.m_Original != Entity.Null && EntityManager.HasComponent<EdgeGeometry>(t.m_Original) && EntityManager.HasComponent<Composition>(t.m_Original) && EntityManager.HasComponent<StartNodeGeometry>(t.m_Original)) m_Out.Add(t.m_Original); if ((flags & (TempFlags.Hidden | TempFlags.Cancel)) != 0) continue; if ((flags & TempFlags.Delete) != 0) { if (!Without) Sections.Of(EntityManager, e, m_Seen); } else Sections.Of(EntityManager, e, m_Move); }
            using (var all = m_Old.ToEntityArray(Allocator.Temp)) m_Out.UnionWith(all);
            // Along with a drag the old ones mostly stay the same.
            uint sum = 1; foreach (var e in m_Out) { var g = EntityManager.GetComponentData<EdgeGeometry>(e); sum += math.hash(new uint3((uint)e.Index, (uint)e.Version, math.hash(new float3x4(g.m_Bounds.min, g.m_Bounds.max, g.m_Start.m_Left.a, g.m_End.m_Right.d)))); }
            m_OutWas = (int)sum; bool same = m_OutWas == was && m_Cuts.On; if (!same) { m_Unseen.Clear(); foreach (var e in m_Out) Sections.Of(EntityManager, e, m_Unseen); } m_Seen.AddRange(m_Move); m_Cuts.Set(m_Unseen, m_Seen, same);
        }

        /// <summary>How the roads of the preview press the land, as short straight strips.</summary>
        private List<Relief.Strip> Strips()
        {
            var r = new List<Relief.Strip>(); const TerrainSystem.LaneFlags left = TerrainSystem.LaneFlags.MiddleLeft, right = TerrainSystem.LaneFlags.MiddleRight;
            foreach (var s in m_Move)
            {
                // The borders of a half: its inner one is the middle of the road (CullRoadsCascadeJob).
                var inner = s.m_Flags & (left | right); float3 most = s.m_MinOffset, least = s.m_MaxOffset; float middle = s.m_MiddleSize; if ((inner & left) != 0) { most.x = most.y; least.x = least.y; } if ((inner & right) != 0) { most.z = most.y; least.z = least.y; } if (inner != 0) middle = inner == (left | right) ? 1f : (middle - 0.5f) * 2f;
                bool none = math.cmin(most) >= Sections.kNone, walls = math.cmin(most) > 1f, lifts = math.cmax(least) > -Sections.kNone; if (none && !lifts) continue; Bezier4x3 a = Sections.Curve(s.m_Left), b = Sections.Curve(s.m_Right);
                int n = (int)math.clamp(math.ceil(math.max(math.distance(a.a.xz, a.d.xz), math.distance(b.a.xz, b.d.xz)) / 10f), 2f, 100f); float3 p = a.a, q = b.a;
                for (int i = 1; i <= n; i++)
                {
                    float3 c = MathUtils.Position(a, i / (float)n), d = MathUtils.Position(b, i / (float)n), from = (p + q) / 2, end = (c + d) / 2;
                    r.Add(new Relief.Strip { from = new V(from.x, from.z), to = new V(end.x, end.z), fromY = math.min(p.y, q.y), toY = math.min(c.y, d.y), fromHalf = math.distance(p.xz, q.xz) / 2, toHalf = math.distance(c.xz, d.xz) / 2, walls = walls, lifts = lifts, buried = none, lowLeft = most.x, low = most.y, lowRight = most.z, topLeft = least.x, top = least.y, topRight = least.z, middle = math.clamp(middle, 0f, 0.99f), innerLeft = (inner & left) != 0, innerRight = (inner & right) != 0, begins = i == 1, ends = i == n }); p = c; q = d;
                }
            }
            return r;
        }

        /// <summary>Works out the shape from the heights that the game counts with. A ditch takes a while, so that happens on other threads. For roads alone it is quick, and the land has to go along with them. Only one that would take longer than kHere is made there too, and comes a frame later.</summary>
        private void Start(Ditch ditch, Banks banks, Bare bare, double sides, int number)
        {
            m_NextDitch = ditch; m_NextBanks = banks; m_NextBare = bare; m_NextSides = sides; m_NextRoads = number; m_NextCut = m_Cuts.On; var data = m_Terrain.GetHeightData(); int2 size = data.resolution.xz; if (!data.isCreated || data.heights.Length != size.x * size.y) return; var roads = Strips();
            float2 per = size / m_Terrain.playableArea, off = m_Terrain.playableOffset, range = m_Terrain.heightScaleOffset; V from = new V(1e9, 1e9), to = new V(-1e9, -1e9); if (ditch != null) ditch.Area(sides, out from, out to); else if (banks != null) { from = banks.from; to = banks.to; }
            if (bare != null) { from = new V(Math.Min(from.x, bare.from.x), Math.Min(from.z, bare.from.z)); to = new V(Math.Max(to.x, bare.to.x), Math.Max(to.z, bare.to.z)); }
            foreach (var r in roads) { double far = math.max(r.fromHalf, r.toHalf) + kAround; from = new V(math.min(from.x, math.min(r.from.x, r.to.x) - far), math.min(from.z, math.min(r.from.z, r.to.z) - far)); to = new V(math.max(to.x, math.max(r.from.x, r.to.x) + far), math.max(to.z, math.max(r.from.z, r.to.z) + far)); }
            // In steps of 64 places, so that the picture for it seldom changes its size.
            float2 low = math.clamp((new float2((float)from.x, (float)from.z) - off) * per, -1f, size + 1), high = math.clamp((new float2((float)to.x, (float)to.z) - off) * per, -1f, size + 1);
            int2 a = math.max(0, (int2)math.floor(low / 64f) * 64), n = math.min(size, (int2)math.ceil(high / 64f) * 64) - a; if (math.any(n < 2)) { Nothing(); return; } // outside of the map, or no roads
            // Without a ditch the heights are done with once Take has them, so the same room serves again.
            var now = ditch == null && m_Room?.Length == n.x * n.y ? m_Room : new ushort[n.x * n.y]; if (ditch == null) m_Room = now; for (int z = 0; z < n.y; z++) NativeArray<ushort>.Copy(data.heights, a.x + (a.y + z) * size.x, now, z * n.x, n.x);
            var first = new V(off.x + 0.5 / per.x, off.y + 0.5 / per.y); var step = new V(1 / per.x, 1 / per.y); m_NextDug = ditch != null || banks != null; bool cut = m_NextCut; Func<Relief> work = () => { var watch = Stopwatch.StartNew(); var relief = new Relief(ditch, sides, a.x, a.y, n.x, n.y, now, first, step, range.x + range.y, range.y, roads, banks, bare, cut); m_PerPlace = watch.Elapsed.TotalMilliseconds / ((double)n.x * n.y); return relief; };
            if (ditch != null || m_PerPlace * n.x * n.y > kHere) m_Next = Task.Run(work); else Take(work());
        }

        private ushort[] m_Room;
        /// <summary>How long the last one took for each place of it, in milliseconds. At first nothing is known, so the first one is made beside the game.</summary>
        private double m_PerPlace = 1;
        /// <summary>What takes longer than this, going by the last one, is made beside the game.</summary>
        private const double kHere = 1;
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
            m_Relief = null; m_NextDitch = null; m_NextBanks = null; m_NextBare = null; m_NextRoads = 0; m_Next = null; Back();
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
