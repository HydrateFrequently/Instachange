using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Threading.Tasks;
using Colossal.Collections;
using Colossal.Mathematics;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Objects;
using Game.Rendering;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine.Scripting;
using V = RampSolver.V;

namespace Instachange
{
    /// <summary>
    /// Draws no trees and bushes inside the line round the interchange while it is placed and shaped (owner, 30 December 2026: "Just don't render any trees within the look out area while placing and editing, they just obscure your vision.").
    /// Only the marks change by which the game chooses what the camera sees, in its search tree. They aren't saved, and nothing else in the game goes by them, so trees in the way are found and taken away as before.
    /// It is done in the background, a little in each frame, and where the line moves only for the squares it crosses. Then the game is told of just these trees, as when the camera leaves them behind (Seen). See docs/game.md, "Trees inside the line".
    /// </summary>
    public sealed partial class TreesViewSystem : GameSystemBase
    {
        /// <summary>So long it works in one frame, not on the main thread, in milliseconds; and so long the line may be gone before the trees come back, so that they don't blink between two shapes, in seconds.</summary>
        private const double kWork = 1, kGap = 0.5;
        private const int kMost = 512;
        private const BoundsMask kLayers = BoundsMask.AllLayers;

        private ToolSystem m_Tools;
        private InterchangeTool m_Tool;
        private Game.Objects.SearchSystem m_Search;
        private PreCullingSystem m_Culling;
        private EntityQuery m_New;
        private readonly Cells m_Cells = new Cells();
        private readonly List<Cells.Cell> m_Now = new List<Cells.Cell>();
        /// <summary>What the game has just laid, for the next frame.</summary>
        private readonly List<Entity> m_Later = new List<Entity>();
        /// <summary>The marks that were taken from each.</summary>
        private NativeParallelHashMap<Entity, uint> m_Taken;
        private NativeArray<int> m_Said;
        private NativeArray<int3> m_Squares;
        private NativeList<Entity> m_Fresh, m_Hid, m_Back;
        private NativeList<float2> m_At;
        private Seen m_Seer;
        private NativeArray<float2> m_Line;
        private JobHandle m_Work;
        /// <summary>Which squares a move of the line opens is found in the background too: for the largest line that takes some milliseconds.</summary>
        private Task m_Finds;
        private bool m_Works, m_Broken, m_Told;
        private float m_Seen = -1e9f, m_Moved = -1e9f;

        /// <summary>For the test in the game: how many are not drawn, whether all is done, and the longest that one frame took, on the main thread and in the background, in milliseconds.</summary>
        internal int Count { get { Finish(); return m_Taken.Count(); } }
        internal bool Rests => m_Finds == null && !m_Works && m_Cells.Open == 0;
        internal bool Broken => m_Broken;
        internal double longest, longestBehind;
        /// <summary>Hides none meanwhile. For the test in the game, which compares the two.</summary>
        internal bool paused;
        /// <summary>For the test in the game: whether the game draws this one, and whether it should as far as the camera goes.</summary>
        internal Seen Seer => m_Seer;
        internal V[] Line => m_Cells.Line;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate(); m_Tools = World.GetOrCreateSystemManaged<ToolSystem>(); m_Tool = World.GetOrCreateSystemManaged<InterchangeTool>(); m_Search = World.GetOrCreateSystemManaged<Game.Objects.SearchSystem>(); m_Culling = World.GetOrCreateSystemManaged<PreCullingSystem>();
            m_New = GetEntityQuery(ComponentType.ReadOnly<Plant>(), ComponentType.ReadOnly<Updated>(), ComponentType.ReadOnly<Transform>(), ComponentType.Exclude<Temp>(), ComponentType.Exclude<Deleted>());
            m_Taken = new NativeParallelHashMap<Entity, uint>(1024, Allocator.Persistent); m_Said = new NativeArray<int>(2, Allocator.Persistent); m_Squares = new NativeArray<int3>(kMost, Allocator.Persistent); m_Fresh = new NativeList<Entity>(64, Allocator.Persistent); m_At = new NativeList<float2>(64, Allocator.Persistent); m_Hid = new NativeList<Entity>(1024, Allocator.Persistent); m_Back = new NativeList<Entity>(1024, Allocator.Persistent); m_Seer = new Seen(m_Culling);
            IJobExtensions.EarlyJobInit<Work>(); GetComponentLookup<Plant>(true); GetComponentLookup<Transform>(true); // the system counts as one that uses these from its first frame on
        }

        [Preserve]
        protected override void OnDestroy()
        {
            m_Work.Complete(); m_Taken.Dispose(); m_Said.Dispose(); m_Squares.Dispose(); m_Fresh.Dispose(); m_At.Dispose(); m_Hid.Dispose(); m_Back.Dispose(); if (m_Line.IsCreated) m_Line.Dispose(); base.OnDestroy();
        }

        /// <summary>Another city opens. The game takes all of this one away afterwards; should it not come to that, all trees are there.</summary>
        protected override void OnGamePreload(Purpose purpose, GameMode mode) { base.OnGamePreload(purpose, mode); try { Back(); } catch (Exception e) { Mod.log.Warn("Trees before another city opens: " + e); } m_Taken.Clear(); m_Cells.Clear(); m_Later.Clear(); m_Seen = -1e9f; }

        [Preserve]
        protected override void OnUpdate()
        {
            bool mine = m_Tools.activeTool == m_Tool; Pace.Frame(mine, m_Tool.Placed, m_Tool.Dragging(out _, out _)); if (m_Broken) return; if (!mine && m_Finds == null && !m_Works && m_Cells.Empty) { m_Later.Clear(); return; } var watch = Stopwatch.StartNew();
            try { Step(mine); }
            catch (Exception e) { m_Broken = true; Mod.log.Warn("Trees are drawn everywhere again: " + e); try { Back(); } catch (Exception f) { Mod.log.Warn($"{m_Taken.Count()} trees are not drawn until the city is loaded again: {f}"); } m_Culling.ResetCulling(); /* what Seen could not tell the game any more, it finds by itself */ }
            longest = Math.Max(longest, watch.Elapsed.TotalMilliseconds); Pace.Add(Pace.Part.Trees, watch);
        }

        private void Step(bool mine)
        {
            // What the game has just laid gets its marks anew in this frame, after this. So it is the turn of those in the next one.
            int before = m_Later.Count; if (!m_New.IsEmptyIgnoreFilter) using (var all = m_New.ToEntityArray(Allocator.Temp)) foreach (var e in all) m_Later.Add(e); if (m_Finds != null && !m_Finds.IsCompleted) return;
            Found(); Finish(); float now = UnityEngine.Time.realtimeSinceStartup; var line = mine && !paused ? m_Tool.Around : null; if (line != null) m_Seen = now;
            // What the mouse moves goes ten times a second.
            if ((line != null || !mine || paused || now - m_Seen > kGap) && (now - m_Moved > 0.1f || line == null) && !m_Cells.Same(line)) { m_Moved = now; m_Finds = Task.Run(() => { m_Cells.Move(line); }); return; }
            if (m_Cells.Open > 0 || before > 0 && !m_Cells.Empty) Start(before); else if (m_Cells.Empty && m_Taken.Count() > 0) Back(); // those are bulldozed meanwhile
            m_Later.RemoveRange(0, before);
        }

        /// <summary>The next squares, and so many of what is new.</summary>
        private void Start(int fresh)
        {
            m_Fresh.Clear(); for (int i = 0; i < fresh; i++) m_Fresh.Add(m_Later[i]); m_At.Clear(); m_Hid.Clear(); m_Back.Clear();
            m_Cells.Next(m_Now, kMost); for (int i = 0; i < m_Now.Count; i++) m_Squares[i] = new int3(m_Now[i].x, m_Now[i].z, m_Now[i].how); for (int i = 0; i < m_Said.Length; i++) m_Said[i] = 0;
            var tree = m_Search.GetStaticSearchTree(false, out var deps); m_Work = new Work { tree = tree, plants = GetComponentLookup<Plant>(true), places = GetComponentLookup<Transform>(true), fresh = m_Fresh, at = m_At, hid = m_Hid, back = m_Back, squares = m_Squares, count = m_Now.Count, line = m_Line, taken = m_Taken, said = m_Said }.Schedule(JobHandle.CombineDependencies(Dependency, deps));
            m_Search.AddStaticSearchTreeWriter(m_Work); Dependency = m_Work; m_Works = true;
        }

        private void Found()
        {
            if (m_Finds == null) return; var found = m_Finds; m_Finds = null; found.Wait(); if (m_Line.IsCreated) m_Line.Dispose(); m_Line = new NativeArray<float2>(m_Cells.Line.Length, Allocator.Persistent); for (int i = 0; i < m_Line.Length; i++) m_Line[i] = new float2((float)m_Cells.Line[i].x, (float)m_Cells.Line[i].z);
        }

        /// <summary>What the last frame began is over by now: the game has waited for it to draw. The game hears which ones changed.</summary>
        private void Finish()
        {
            if (!m_Works) return; m_Work.Complete(); m_Works = false; m_Cells.Done(m_Now, m_Said[0]); foreach (var v in m_At) m_Cells.Again(new V(v.x, v.y)); if (m_Hid.Length + m_Back.Length > 0) { m_Seer.Tell(EntityManager, m_Search, m_Hid, m_Back); m_Hid.Clear(); m_Back.Clear(); } longestBehind = Math.Max(longestBehind, m_Said[1] / 1000.0); Pace.Trees(m_Taken.Count(), longestBehind);
            if (!m_Told && m_Cells.Open == 0 && m_Taken.Count() > 0) { m_Told = true; Mod.log.Info(FormattableString.Invariant($"Preview: {m_Taken.Count()} trees inside the line are not drawn, at most {longest:0.0} ms per frame and {longestBehind:0.0} in the background")); }
        }

        /// <summary>All of them at once.</summary>
        private void Back()
        {
            if (m_Finds != null) { try { m_Finds.Wait(); } catch (Exception) { } m_Finds = null; } Finish(); if (m_Taken.Count() > 0) { var tree = m_Search.GetStaticSearchTree(false, out var deps); deps.Complete(); m_Back.Clear(); using (var all = m_Taken.GetKeyArray(Allocator.Temp)) foreach (var e in all) { if (Work.Show(e, ref tree, m_Taken)) m_Back.Add(e); m_Taken.Remove(e); } m_Hid.Clear(); m_Seer.Tell(EntityManager, m_Search, m_Hid, m_Back); m_Back.Clear(); }
            m_Cells.Clear();
        }

        private struct Work : IJob
        {
            public NativeQuadTree<Entity, QuadTreeBoundsXZ> tree;
            [ReadOnly] public ComponentLookup<Plant> plants;
            [ReadOnly] public ComponentLookup<Transform> places;
            [ReadOnly] public NativeArray<int3> squares;
            [ReadOnly] public NativeArray<float2> line;
            public int count;
            /// <summary>What the game has laid anew, wherever it stands.</summary>
            [ReadOnly] public NativeList<Entity> fresh;
            /// <summary>Where that is: its squares are looked at once more. Asking for it on the main thread would make the game wait for all that drives.</summary>
            public NativeList<float2> at;
            public NativeParallelHashMap<Entity, uint> taken;
            /// <summary>Those that changed.</summary>
            public NativeList<Entity> hid, back;
            /// <summary>How many squares are done, and how long it took in microseconds.</summary>
            public NativeArray<int> said;

            private struct Collector : INativeQuadTreeIterator<Entity, QuadTreeBoundsXZ>, IUnsafeQuadTreeIterator<Entity, QuadTreeBoundsXZ>
            {
                public Bounds2 bounds; public NativeList<Entity> found;
                public bool Intersect(QuadTreeBoundsXZ b) => MathUtils.Intersect(b.m_Bounds.xz, bounds);
                public void Iterate(QuadTreeBoundsXZ b, Entity e) { if (MathUtils.Intersect(b.m_Bounds.xz, bounds)) found.Add(e); }
            }

            public void Execute()
            {
                long from = Stopwatch.GetTimestamp(); var found = new NativeList<Entity>(256, Allocator.Temp); var near = new NativeList<float4>(16, Allocator.Temp); int done = 0;
                for (; done < count && (done == 0 || (Stopwatch.GetTimestamp() - from) * 1000.0 / Stopwatch.Frequency < kWork); done++)
                {
                    var s = squares[done]; float2 low = (float2)s.xy * (float)Cells.kCell; found.Clear(); var it = new Collector { bounds = new Bounds2(low, low + (float)Cells.kCell), found = found }; tree.Iterate(ref it); found = it.found;
                    // Only few pieces of the line are as far up as this square.
                    near.Clear(); if (s.z == Cells.kEdge) for (int i = 0, j = line.Length - 1; i < line.Length; j = i++) if (math.max(line[i].y, line[j].y) >= low.y && math.min(line[i].y, line[j].y) <= low.y + (float)Cells.kCell) near.Add(new float4(line[i], line[j]));
                    for (int i = 0; i < found.Length; i++)
                    {
                        var e = found[i]; if (!plants.HasComponent(e) || !places.TryGetComponent(e, out var place)) continue; var here = place.m_Position.xz; if (Cells.Of(here.x) != s.x || Cells.Of(here.y) != s.y) continue; // each belongs to one square
                        if (s.z == Cells.kIn || s.z == Cells.kEdge && Inside(here, near)) Hide(e); else if (Show(e, ref tree, taken)) { taken.Remove(e); back.Add(e); }
                    }
                }
                if (fresh.Length > 0)
                {
                    near.Clear(); for (int i = 0, j = line.Length - 1; i < line.Length; j = i++) near.Add(new float4(line[i], line[j]));
                    foreach (var e in fresh) if (plants.HasComponent(e) && places.TryGetComponent(e, out var place)) { at.Add(place.m_Position.xz); if (Inside(place.m_Position.xz, near)) Hide(e); }
                }
                near.Dispose(); found.Dispose(); said[0] = done; said[1] = (int)((Stopwatch.GetTimestamp() - from) * 1000000.0 / Stopwatch.Frequency);
            }

            private static bool Inside(float2 v, NativeList<float4> line)
            {
                bool inside = false; for (int i = 0; i < line.Length; i++) { float2 a = line[i].xy, b = line[i].zw; if (a.y > v.y != b.y > v.y && v.x < (b.x - a.x) * (v.y - a.y) / (b.y - a.y) + a.x) inside = !inside; } return inside;
            }

            private void Hide(Entity e)
            {
                if (!tree.TryGet(e, out var b)) return; uint had = (uint)(b.m_Mask & kLayers); if (had == 0) return; // it is away already, or the game has put it away itself
                taken.TryGetValue(e, out uint was); taken[e] = was | had; b.m_Mask &= ~kLayers; tree.Update(e, b); hid.Add(e); // noted first, so that it comes back whatever happens
            }

            /// <summary>Not for one that a road has pushed away meanwhile: the game has taken its marks itself.</summary>
            internal static bool Show(Entity e, ref NativeQuadTree<Entity, QuadTreeBoundsXZ> tree, NativeParallelHashMap<Entity, uint> taken)
            {
                if (!taken.TryGetValue(e, out uint had)) return false; if (!tree.TryGet(e, out var b) || (b.m_Mask & BoundsMask.NotOverridden) == 0) return true;
                var all = (BoundsMask)had; if ((b.m_Mask & all) != all) { b.m_Mask |= all; tree.Update(e, b); } return true;
            }
        }
    }

    /// <summary>
    /// Tells the game which things the camera sees now and which it doesn't, as its own PreCullingSystem does for what comes into view or is left behind (CullingActionJob). PreCullingSystem.ResetCulling would do it too, but then the game
    /// goes through everything that the camera sees, and in a large city that takes longer than a frame. CullingInfo keeps its marks: without them the game fades each thing out, and that takes long for many at once.
    /// </summary>
    internal sealed class Seen
    {
        private const BindingFlags kOwn = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly PreCullingSystem m_Culling;
        /// <summary>From where the game has looked last: it only goes through what differs from then.</summary>
        private readonly FieldInfo m_Eye = Of("m_PrevCameraPosition"), m_Way = Of("m_PrevCameraDirection"), m_Lod = Of("m_PrevLodParameters"), m_Layers = Of("m_PrevVisibleMask");
        private static FieldInfo Of(string name) => typeof(PreCullingSystem).GetField(name, kOwn);

        internal bool Quick => m_Eye != null && m_Way != null && m_Lod != null && m_Layers != null;
        internal Seen(PreCullingSystem culling) { m_Culling = culling; if (!Quick) Mod.log.Warn("Preview: the game chooses what the camera sees in another way than it did, so hiding trees is slow"); }

        /// <summary>Near enough to be drawn, from where the game has looked last.</summary>
        internal Func<QuadTreeBoundsXZ, bool> Near()
        {
            var eye = (float3)m_Eye.GetValue(m_Culling); var way = (float3)m_Way.GetValue(m_Culling); var lod = (float4)m_Lod.GetValue(m_Culling); var layers = (BoundsMask)m_Layers.GetValue(m_Culling);
            return b => { if ((b.m_Mask & layers) == 0) return false; float far = RenderingUtils.CalculateMinDistance(b.m_Bounds, eye, way, lod); return RenderingUtils.CalculateLod(far * far, lod) >= b.m_MinLod; };
        }

        /// <summary>Before PreCullingSystem in the same frame. gone: these aren't drawn any more. back: these are again, as far as the camera sees them.</summary>
        internal void Tell(EntityManager all, Game.Objects.SearchSystem search, NativeList<Entity> gone, NativeList<Entity> back)
        {
            if (!Quick) { m_Culling.ResetCulling(); return; }
            var data = m_Culling.GetCullingData(false, out var before); before.Complete(); all.CompleteDependencyBeforeRW<CullingInfo>();
            foreach (var e in gone)
            {
                if (!all.HasComponent<CullingInfo>(e)) continue; var c = all.GetComponentData<CullingInfo>(e); c.m_PassedCulling = 0; all.SetComponentData(e, c); if (c.m_CullingIndex <= 0 || c.m_CullingIndex >= data.Length) continue;
                ref var d = ref data.ElementAt(c.m_CullingIndex); if (d.m_Entity != e) continue; d.m_Flags &= ~PreCullingFlags.PassedCulling; d.m_Timer = byte.MaxValue;
            }
            if (back.Length == 0) return; var tree = search.GetStaticSearchTree(true, out var deps); deps.Complete(); var near = Near();
            foreach (var e in back)
            {
                if (!all.HasComponent<CullingInfo>(e) || all.HasComponent<Deleted>(e) || !tree.TryGet(e, out var b) || !near(b)) continue; var c = all.GetComponentData<CullingInfo>(e); c.m_PassedCulling = 1;
                if (c.m_CullingIndex == 0) { c.m_CullingIndex = data.Length; data.Add(new PreCullingData { m_Entity = e, m_UpdateFrame = -1, m_Flags = PreCullingFlags.PassedCulling | PreCullingFlags.NearCamera | PreCullingFlags.NearCameraUpdated }); }
                else if (c.m_CullingIndex < data.Length)
                {
                    ref var d = ref data.ElementAt(c.m_CullingIndex); if (d.m_Entity != e) continue; d.m_Flags |= PreCullingFlags.PassedCulling; d.m_Timer = 0; if ((d.m_Flags & PreCullingFlags.NearCamera) == 0) d.m_Flags |= PreCullingFlags.NearCamera | PreCullingFlags.NearCameraUpdated;
                }
                all.SetComponentData(e, c);
            }
        }
    }
}
