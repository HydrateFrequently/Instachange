using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.Mathematics;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Net;
using Game.Pathfind;
using Game.Prefabs;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using CarLane = Game.Net.CarLane;
using SecondaryLane = Game.Net.SecondaryLane;

namespace Instachange
{
    /// <summary>
    /// Puts paint into the game: lines of our own on a road, the game's lines and arrows hidden there, and lanes moved a little. A road gets its look when the game makes it anew, right after its lanes and lines are made and before they are drawn
    /// and sorted (Modification5). So a road that is to look different is marked as changed, which also is all it takes to give it back to the game. Read from the game's code, 1.7.
    /// Whatever goes wrong here ends with the game's own lines on all roads, and with a line in the log that says why: see Fail.
    /// </summary>
    public partial class RoadPaintSystem : GameSystemBase, IPaintLayer, ILanePlaces
    {
        /// <summary>The game counts the lanes of a road from 0. Ours begin here, so they never replace one of the game's. Each needs three numbers.</summary>
        private const int kFirst = 40000, kMost = (ushort.MaxValue - kFirst) / 3;
        /// <summary>Pieces in a city. Roads beyond that keep the game's lines, before drawing becomes slow.</summary>
        private const int kCity = 250000;
        /// <summary>Roads made anew in a frame, and how often one may get another look within kSoon frames: more would mean that our own work leads to ever more of it.</summary>
        private const int kRoads = 24, kOften = 12, kSoon = 900;
        /// <summary>After so many roads that lost paint, there is something wrong with all of them.</summary>
        private const int kLost = 5;

        private sealed class Place { public Bezier4x3 was, now; }
        private sealed class Try { public int first, times; }

        private readonly Dictionary<Entity, RoadLook> m_Looks = new Dictionary<Entity, RoadLook>();
        private readonly Dictionary<Entity, List<Entity>> m_Pieces = new Dictionary<Entity, List<Entity>>();
        private readonly Dictionary<Entity, Place> m_Lanes = new Dictionary<Entity, Place>();
        private readonly Dictionary<Entity, Try> m_Tries = new Dictionary<Entity, Try>();
        private readonly Dictionary<Entity, bool> m_Replaced = new Dictionary<Entity, bool>();
        private readonly Queue<Entity> m_Touch = new Queue<Entity>(); private readonly HashSet<Entity> m_IsTouched = new HashSet<Entity>();
        private readonly Queue<KeyValuePair<int, Entity>> m_Checks = new Queue<KeyValuePair<int, Entity>>();
        /// <summary>The lanes that are moved on each road, and those that stand at the game's places for a moment: while the game makes a junction beside them, and while a city is saved.</summary>
        private readonly Dictionary<Entity, List<Entity>> m_Moved = new Dictionary<Entity, List<Entity>>();
        private readonly List<Entity> m_Back = new List<Entity>();
        private readonly List<Entity> m_Out = new List<Entity>();
        private EntityQuery m_Lines, m_Roads, m_Nodes;
        private GameArrowsSystem m_Arrows; private LineTypesSystem m_Types; private PrefabSystem m_Prefabs;
        private int m_Frame, m_Count, m_Checked, m_Lost; private bool m_Full;

        /// <summary>Something went wrong, so nothing is painted until the game is started again.</summary>
        internal bool Failed { get; private set; }
        internal int Pieces => m_Count;
        internal int MovedLanes => m_Lanes.Count(l => Moved(l.Key, l.Value.now));
        internal int Roads => m_Looks.Count;
        /// <summary>How many pieces the last save left out, or -1.</summary>
        internal int LeftOut = -1;

        protected override void OnCreate()
        {
            base.OnCreate(); m_Arrows = World.GetOrCreateSystemManaged<GameArrowsSystem>(); m_Types = World.GetOrCreateSystemManaged<LineTypesSystem>(); m_Prefabs = World.GetOrCreateSystemManaged<PrefabSystem>();
            m_Lines = GetEntityQuery(ComponentType.ReadOnly<SecondaryLane>(), ComponentType.ReadOnly<Owner>(), ComponentType.ReadOnly<Updated>(), ComponentType.ReadWrite<Curve>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
            m_Roads = GetEntityQuery(new EntityQueryDesc { All = new[] { ComponentType.ReadOnly<Updated>() }, Any = new[] { ComponentType.ReadOnly<Game.Net.Edge>(), ComponentType.ReadOnly<Game.Net.Node>() }, None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() } });
            m_Nodes = GetEntityQuery(ComponentType.ReadOnly<Game.Net.Node>(), ComponentType.ReadOnly<Updated>(), ComponentType.ReadOnly<ConnectedEdge>(), ComponentType.Exclude<Temp>(), ComponentType.Exclude<Deleted>());
        }

        // ---- what others ask for ----

        void IPaintLayer.Set(Entity road, RoadLook look)
        {
            if (Failed || !EntityManager.Exists(road)) return; if (look.pieces.Count == 0) { Clear(road); return; } // hiding the game's lines without having any of our own would leave the road bare
            if (!m_Tries.TryGetValue(road, out var t) || m_Frame - t.first > kSoon) m_Tries[road] = t = new Try { first = m_Frame }; if (++t.times > kOften) { if (t.times == kOften + 1) Mod.log.Warn($"Road paint: road {road.Index} changes all the time and keeps the game's lines"); Clear(road); return; }
            int more = look.pieces.Count - (m_Looks.TryGetValue(road, out var was) ? was.pieces.Count : 0); if (m_Count + more > kCity) { if (!m_Full) { m_Full = true; Mod.log.Warn($"Road paint: {m_Count} pieces are the most, other roads keep the game's lines"); } Clear(road); return; }
            m_Count += more; m_Looks[road] = look; if (look.hide) m_Arrows.Hide(road, look.arrows, look.signs); else m_Arrows.Show(road); Touch(road);
        }

        public void Clear(Entity road)
        {
            if (m_Looks.TryGetValue(road, out var was)) { m_Count -= was.pieces.Count; m_Looks.Remove(road); m_Arrows.Show(road); }
            if (m_Pieces.ContainsKey(road) || was != null) Touch(road);
        }

        public void ClearAll() { foreach (var road in m_Looks.Keys.ToList()) Clear(road); m_Full = false; }

        public Bezier4x3 Own(Entity lane, Bezier4x3 now) => m_Lanes.TryGetValue(lane, out var p) && Same(p.now, now) ? p.was : now;

        private void Touch(Entity road) { if (m_IsTouched.Add(road)) m_Touch.Enqueue(road); }

        /// <summary>Gives every road back to the game and stays off. Each step by itself, so that one that fails doesn't keep the others from being done.</summary>
        internal void Fail(string where, Exception e)
        {
            if (Failed) return; Failed = true; Mod.log.Error(e, $"Road paint is off until the next start, and all roads have the game's lines again ({where})");
            // The pieces are not taken off here: only the game's own way, early in the next frame, also takes them out of its lists, and it draws from those.
            Each(() => World.GetOrCreateSystemManaged<RoadPainter>().Enabled = false, () => { foreach (var l in m_Lanes) if (Moved(l.Key, l.Value.now)) Put(l.Key, l.Value.was); m_Lanes.Clear(); m_Moved.Clear(); m_Back.Clear(); }, ClearAll, m_Arrows.ShowAll, () => { foreach (var road in m_Pieces.Keys.ToList()) Touch(road); });
        }

        /// <summary>Does all of these, also when one goes wrong. The first error, or null.</summary>
        private static Exception Each(params Action[] steps) { Exception first = null; foreach (var a in steps) try { a(); } catch (Exception e) { first = first ?? e; Mod.log.Warn("Road paint: " + e); } return first; }

        /// <summary>Of the city before nothing is there any more.</summary>
        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode); m_Looks.Clear(); m_Pieces.Clear(); m_Lanes.Clear(); m_Moved.Clear(); m_Back.Clear(); m_Tries.Clear(); m_Touch.Clear(); m_IsTouched.Clear(); m_Checks.Clear(); m_Out.Clear(); m_Count = m_Checked = m_Lost = 0; m_Full = false;
        }

        // ---- in the frame ----

        /// <summary>Has the game make some roads anew, as when a player changes something there. Early in a frame, so that everything after it sees that. The junctions at their ends come along, because lanes meet there.</summary>
        internal void Early()
        {
            m_Frame++; for (int n = 0; n < kRoads && m_Touch.Count > 0; n++)
            {
                var road = m_Touch.Dequeue(); m_IsTouched.Remove(road); if (!EntityManager.Exists(road) || EntityManager.HasComponent<Deleted>(road)) { n--; continue; }
                Mark(road); if (!EntityManager.HasComponent<Game.Net.Edge>(road)) continue; var ends = EntityManager.GetComponentData<Game.Net.Edge>(road); Mark(ends.m_Start); Mark(ends.m_End);
            }
        }

        /// <summary>
        /// Right before the game makes lanes anew. Where only a junction is made anew, the game bends its ways to fit the roads' lanes as they lie at that moment. So those stand at the game's own places meanwhile: else each time
        /// the ways would come out a little different, and all around would be worked out again.
        /// </summary>
        internal void Before()
        {
            if (m_Moved.Count == 0 || m_Nodes.IsEmptyIgnoreFilter) return; var roads = new HashSet<Entity>(); using (var all = m_Nodes.ToEntityArray(Allocator.Temp)) foreach (var node in all) { var ends = EntityManager.GetBuffer<ConnectedEdge>(node, true); for (int i = 0; i < ends.Length; i++) if (m_Moved.ContainsKey(ends[i].m_Edge)) roads.Add(ends[i].m_Edge); }
            foreach (var road in roads) foreach (var lane in m_Moved[road]) Back(lane);
        }
        private void Back(Entity lane) { if (m_Lanes.TryGetValue(lane, out var p) && Moved(lane, p.now)) { Put(lane, p.was); m_Back.Add(lane); } }
        private void Again() { foreach (var lane in m_Back) if (m_Lanes.TryGetValue(lane, out var p) && Moved(lane, p.was)) Put(lane, p.now); m_Back.Clear(); }

        private void Mark(Entity e) { if (EntityManager.Exists(e) && !EntityManager.HasComponent<Updated>(e)) EntityManager.AddComponent<Updated>(e); }

        protected override void OnUpdate()
        {
            try
            {
                if (m_Back.Count > 0) Again(); if (m_Looks.Count == 0 && m_Pieces.Count == 0 && m_Moved.Count == 0) return; if (!m_Roads.IsEmptyIgnoreFilter) Renew(); if (m_Checks.Count > 0 && m_Frame - m_Checks.Peek().Key > 10) Check(m_Checks.Dequeue().Value); if (m_Frame % 600 == 0) Tidy();
            }
            catch (Exception e) { Fail("painting", e); }
        }

        private void Renew()
        {
            var roads = new List<Entity>(); using (var all = m_Roads.ToEntityArray(Allocator.Temp)) foreach (var e in all) if (m_Looks.ContainsKey(e) || m_Pieces.ContainsKey(e) || m_Moved.ContainsKey(e)) roads.Add(e); if (roads.Count == 0) return;
            // The game takes our pieces off by itself when it makes a road anew. If it ever does not, none may stay below the new ones.
            foreach (var road in roads) { TakeOff(road); LetGo(road); }
            using (var lines = m_Lines.ToEntityArray(Allocator.Temp)) foreach (var line in lines)
                if (m_Looks.TryGetValue(EntityManager.GetComponentData<Owner>(line).m_Owner, out var look) && look.hide && Replaced(EntityManager.GetComponentData<PrefabRef>(line).m_Prefab)) { var c = EntityManager.GetComponentData<Curve>(line); c.m_Length = 0; EntityManager.SetComponentData(line, c); } // the game draws none that is shorter than 0.1 m, and does not save the length
            foreach (var road in roads) if (m_Looks.TryGetValue(road, out var look)) { if (look.lanes.Count > 0) MoveAll(road, look); Paint(road, look); m_Checks.Enqueue(new KeyValuePair<int, Entity>(m_Frame, road)); }
        }

        private bool Replaced(Entity prefab) { if (!m_Replaced.TryGetValue(prefab, out bool r)) m_Replaced[prefab] = r = GameLines.Replaced(GameLines.Of(m_Prefabs, prefab)); return r; }

        private void TakeOff(Entity road)
        {
            if (!m_Pieces.TryGetValue(road, out var had)) return; foreach (var e in had) if (EntityManager.Exists(e) && !EntityManager.HasComponent<Deleted>(e)) EntityManager.AddComponent<Deleted>(e); m_Pieces.Remove(road);
        }

        private void Paint(Entity road, RoadLook look)
        {
            var made = new List<Entity>(look.pieces.Count); int n = 0; m_Pieces[road] = made; if (look.pieces.Count > kMost) Mod.log.Warn($"Road paint: road {road.Index} has {look.pieces.Count} pieces, {kMost} are the most");
            foreach (var kind in look.pieces.Take(kMost).GroupBy(p => p.prefab))
            {
                var all = kind.ToList(); using (var es = EntityManager.CreateEntity(EntityManager.GetComponentData<NetLaneArchetypeData>(kind.Key).m_LaneArchetype, all.Count, Allocator.Temp)) {
                    for (int i = 0; i < all.Count; i++) made.Add(es[i]); // first of all, so that none is forgotten
                    for (int i = 0; i < all.Count; i++, n++)
                    {
                    var e = es[i]; int at = kFirst + 3 * n; EntityManager.SetComponentData(e, new PrefabRef(kind.Key)); EntityManager.SetComponentData(e, new Lane { m_StartNode = Node(road, at), m_MiddleNode = Node(road, at + 1), m_EndNode = Node(road, at + 2) });
                    EntityManager.SetComponentData(e, new Curve { m_Bezier = all[i].curve, m_Length = MathUtils.Length(all[i].curve) }); EntityManager.AddComponentData(e, new Owner(road)); EntityManager.AddComponentData(e, default(Elevation)); m_Types.types.Fit(e, kind.Key);
                    }
                }
            }
        }

        private static PathNode Node(Entity road, int index) => new PathNode(new PathNode(road, (ushort)index), secondaryNode: true);

        /// <summary>Whether the pieces are still there a little later. When the game takes them off by itself, the roads would be bare.</summary>
        private void Check(Entity road)
        {
            if (Failed || !m_Pieces.TryGetValue(road, out var all) || all.Count == 0 || !EntityManager.Exists(road) || EntityManager.HasComponent<Deleted>(road)) return; int there = all.Count(e => EntityManager.Exists(e) && !EntityManager.HasComponent<Deleted>(e)); m_Checked++;
            if (there < all.Count)
            {
                string text = $"only {there} of {all.Count} pieces stayed on road {road.Index}"; if (++m_Lost > kLost || m_Checked == 1) throw new InvalidOperationException(text); Mod.log.Warn("Road paint: " + text + ", so it keeps the game's lines"); Clear(road);
            }
            else if (m_Checked == 1) Mod.log.Info($"Road paint: the first road has its {there} pieces");
        }

        /// <summary>Forgets what is gone.</summary>
        private void Tidy()
        {
            foreach (var road in m_Looks.Keys.Concat(m_Pieces.Keys).Concat(m_Tries.Keys).Where(e => !EntityManager.Exists(e)).Distinct().ToList()) { if (m_Looks.TryGetValue(road, out var look)) m_Count -= look.pieces.Count; m_Looks.Remove(road); m_Pieces.Remove(road); m_Moved.Remove(road); m_Tries.Remove(road); }
            foreach (var lane in m_Lanes.Keys.Where(e => !EntityManager.Exists(e)).ToList()) m_Lanes.Remove(lane);
        }

        // ---- lanes ----

        /// <summary>The game has just made this road anew and put its lanes back. Where it has not, that is done here.</summary>
        private void LetGo(Entity road)
        {
            if (!m_Moved.TryGetValue(road, out var all)) return; m_Moved.Remove(road); foreach (var lane in all) if (m_Lanes.TryGetValue(lane, out var p)) { if (Moved(lane, p.now)) Put(lane, p.was); m_Lanes.Remove(lane); }
        }

        /// <summary>
        /// Finds each lane by the place that the game gives it. Not by its entity: where two roads go on in one line the game numbers the points of a junction by the order in which it reads the roads, and that is another one when
        /// only some of them are made anew. Then it makes new lanes there, and a look for the old ones would never fit.
        /// </summary>
        private void MoveAll(Entity road, RoadLook look)
        {
            if (!EntityManager.HasBuffer<Game.Net.SubLane>(road)) return; var there = new List<Entity>(); using (var all = EntityManager.GetBuffer<Game.Net.SubLane>(road, true).ToNativeArray(Allocator.Temp)) foreach (var s in all) if (EntityManager.Exists(s.m_SubLane) && EntityManager.HasComponent<CarLane>(s.m_SubLane) && !EntityManager.HasComponent<MasterLane>(s.m_SubLane) && !EntityManager.HasComponent<Deleted>(s.m_SubLane)) there.Add(s.m_SubLane);
            var moved = new List<Entity>(); foreach (var l in look.lanes) { int i = there.FindIndex(e => Same(EntityManager.GetComponentData<Curve>(e).m_Bezier, l.Key, 0.1f)); if (i < 0) continue; var lane = there[i]; there.RemoveAt(i); moved.Add(lane); Move(lane, l.Value); }
            if (moved.Count > 0) m_Moved[road] = moved;
        }

        private void Move(Entity lane, Bezier4x3 to)
        {
            if (!EntityManager.Exists(lane) || EntityManager.HasComponent<Deleted>(lane) || !EntityManager.HasComponent<CarLane>(lane)) return; var is_ = EntityManager.GetComponentData<Curve>(lane).m_Bezier;
            // Where the game did not put it back, the place it had before is still the one we know.
            var was = m_Lanes.TryGetValue(lane, out var p) && Same(p.now, is_) ? p.was : is_; if (math.any(math.abs(was.a - to.a) > 1.5f) || math.any(math.abs(was.d - to.d) > 1.5f)) { m_Lanes.Remove(lane); return; } // the road is another one by now, and will get a new look
            m_Lanes[lane] = new Place { was = was, now = to }; Put(lane, to);
        }

        private void Put(Entity lane, Bezier4x3 to)
        {
            var c = new Curve { m_Bezier = to, m_Length = MathUtils.Length(to) }; EntityManager.SetComponentData(lane, c); var car = EntityManager.GetComponentData<CarLane>(lane); var prefab = EntityManager.GetComponentData<PrefabRef>(lane).m_Prefab;
            car.m_Curviness = NetUtils.CalculateCurviness(c, EntityManager.GetComponentData<NetLaneData>(prefab).m_Width); EntityManager.SetComponentData(lane, car);
        }

        private static bool Same(Bezier4x3 a, Bezier4x3 b, float off = 0.001f) => math.all(math.abs(a.a - b.a) < off) && math.all(math.abs(a.b - b.b) < off) && math.all(math.abs(a.c - b.c) < off) && math.all(math.abs(a.d - b.d) < off);

        // ---- saving ----

        /// <summary>Takes out what would stay in a city that is opened without the mod: our pieces, which the game does not save while they count as deleted, the lanes' new places, and the mark on the game's arrows.</summary>
        internal Exception BeforeSave() => Each(m_Arrows.BeforeSave, () => { foreach (var lane in m_Lanes.Keys.ToList()) Back(lane); }, () =>
        {
            m_Out.Clear(); foreach (var all in m_Pieces.Values) foreach (var e in all) if (EntityManager.Exists(e) && !EntityManager.HasComponent<Deleted>(e)) m_Out.Add(e);
            using (var es = new NativeArray<Entity>(m_Out.ToArray(), Allocator.Temp)) EntityManager.AddComponent<Deleted>(es); LeftOut = m_Out.Count;
        });

        /// <summary>Also when something went wrong before: what counts as deleted at the end of this frame would be gone, and the game would still try to draw it.</summary>
        internal Exception AfterSave() => Each(() => { using (var es = new NativeArray<Entity>(m_Out.Where(EntityManager.Exists).ToArray(), Allocator.Temp)) EntityManager.RemoveComponent<Deleted>(es); m_Out.Clear(); }, Again, m_Arrows.AfterSave);

        private bool Moved(Entity lane, Bezier4x3 to) => EntityManager.Exists(lane) && EntityManager.HasComponent<CarLane>(lane) && Same(EntityManager.GetComponentData<Curve>(lane).m_Bezier, to);

        // ---- the systems ----

        /// <summary>Everything that road paint needs in the game. When a part can't be set up, there is none of it.</summary>
        internal static void Register(UpdateSystem updateSystem)
        {
            if (!PaintChoice.Ready) return;
            try
            {
                updateSystem.UpdateBefore<LineTypesSystem, PrefabInitializeSystem>(SystemUpdatePhase.PrefabUpdate);
                updateSystem.UpdateAt<RoadPaintEarlySystem>(SystemUpdatePhase.Modification1);
                updateSystem.UpdateBefore<RoadPaintBeforeSystem, LaneSystem>(SystemUpdatePhase.Modification4);
                updateSystem.UpdateBefore<RoadPaintSystem, UpdateCollectSystem>(SystemUpdatePhase.Modification5); // the lanes and lines are made, and neither drawn nor sorted yet
                updateSystem.UpdateBefore<GameArrowsEarlySystem, Game.Objects.SearchSystem>(SystemUpdatePhase.Modification5);
                updateSystem.UpdateAt<GameArrowsSystem>(SystemUpdatePhase.ModificationEnd); // the game has hidden and shown its own objects by then
                updateSystem.UpdateAt<RoadPainter>(SystemUpdatePhase.ModificationEnd);
                updateSystem.UpdateBefore<RoadPaintOutSystem, Game.Serialization.BeginPrefabSerializationSystem>(SystemUpdatePhase.Serialize);
                updateSystem.UpdateAfter<RoadPaintBackSystem, Game.Serialization.WriteSystem>(SystemUpdatePhase.Serialize);
                var world = updateSystem.World; var layer = world.GetOrCreateSystemManaged<RoadPaintSystem>(); world.GetOrCreateSystemManaged<RoadPainter>().Use(layer, world.GetOrCreateSystemManaged<LineTypesSystem>().types, () => PaintChoice.On && !Rest && !layer.Failed, () => PaintChoice.Region, () => PaintChoice.Changes, true);
            }
            catch (Exception e) { Mod.log.Error(e, "Road paint is off"); try { updateSystem.World.GetOrCreateSystemManaged<RoadPainter>().Enabled = false; } catch (Exception) { } }
        }

        /// <summary>The trials in the test paint by themselves. Meanwhile nothing else does.</summary>
        internal static bool Rest;
    }

    public partial class RoadPaintEarlySystem : GameSystemBase
    {
        private RoadPaintSystem m_Paint;
        protected override void OnCreate() { base.OnCreate(); m_Paint = World.GetOrCreateSystemManaged<RoadPaintSystem>(); }
        protected override void OnUpdate() { try { m_Paint.Early(); } catch (Exception e) { m_Paint.Fail("marking roads", e); } }
    }

    public partial class RoadPaintBeforeSystem : GameSystemBase
    {
        private RoadPaintSystem m_Paint;
        protected override void OnCreate() { base.OnCreate(); m_Paint = World.GetOrCreateSystemManaged<RoadPaintSystem>(); }
        protected override void OnUpdate() { try { m_Paint.Before(); } catch (Exception e) { m_Paint.Fail("before the lanes are made", e); } }
    }

    /// <summary>Runs while the city is written. The game goes on with saving whatever happens here, so nothing may be thrown, and giving up waits until the city is written.</summary>
    public partial class RoadPaintOutSystem : GameSystemBase
    {
        internal Exception wrong;
        protected override void OnUpdate() => wrong = World.GetOrCreateSystemManaged<RoadPaintSystem>().BeforeSave();
    }

    public partial class RoadPaintBackSystem : GameSystemBase
    {
        protected override void OnUpdate()
        {
            var paint = World.GetOrCreateSystemManaged<RoadPaintSystem>(); var before = World.GetOrCreateSystemManaged<RoadPaintOutSystem>().wrong; var after = paint.AfterSave(); if (before != null || after != null) paint.Fail("saving", before ?? after);
        }
    }
}
