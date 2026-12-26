using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Objects;
using Game.Prefabs;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using SecondaryLane = Game.Prefabs.SecondaryLane;

namespace Instachange
{
    /// <summary>
    /// Hides the arrows that the game paints on lanes, and shows them again. They are no lanes as its lines are, but small objects that lie on the road and belong to it, so a length of 0 does not hide them. The game itself has a mark for objects
    /// that are there and not drawn, Overridden, for bushes where a house stands. It looks at that mark anew whenever something near changes, so here it is put back after that, late in the frame and before anything is drawn. It would be saved, so
    /// it is taken off before saving. Read from the game's code, 1.7.
    /// </summary>
    public partial class GameArrowsSystem : GameSystemBase
    {
        private readonly HashSet<Entity> m_Roads = new HashSet<Entity>(), m_Added = new HashSet<Entity>(), m_Shown = new HashSet<Entity>(), m_Hidden = new HashSet<Entity>();
        private readonly Dictionary<Entity, bool> m_Arrows = new Dictionary<Entity, bool>();
        private EntityQuery m_Drawn;

        protected override void OnCreate()
        {
            base.OnCreate(); m_Drawn = GetEntityQuery(ComponentType.ReadOnly<Game.Objects.Object>(), ComponentType.ReadOnly<Secondary>(), ComponentType.ReadOnly<Owner>(), ComponentType.ReadOnly<Updated>(), ComponentType.Exclude<Overridden>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
        }

        /// <summary>From now on this road or junction has no arrows of the game, also after the game makes it anew. Can be called at any time.</summary>
        internal void Hide(Entity road) { m_Shown.Remove(road); if (m_Roads.Add(road)) m_Added.Add(road); }
        /// <summary>It has them again, from the next frame on.</summary>
        internal void Show(Entity road) { m_Added.Remove(road); if (m_Roads.Remove(road)) m_Shown.Add(road); }
        internal void ShowAll() { foreach (var e in m_Roads.ToList()) Show(e); }

        /// <summary>Another city: nothing of the old one is there any more.</summary>
        protected override void OnGamePreload(Purpose purpose, GameMode mode) { base.OnGamePreload(purpose, mode); m_Roads.Clear(); m_Added.Clear(); m_Shown.Clear(); m_Hidden.Clear(); }

        /// <summary>Before the game sorts its objects by place: it draws none that it has not sorted, and sorts by the mark.</summary>
        internal void Early() { try { ShowAgain(); } catch (Exception e) { Broke("showing the game's arrows", e); } }

        private void ShowAgain()
        {
            if (m_Shown.Count == 0) return; foreach (var e in m_Shown.Where(EntityManager.Exists).SelectMany(On).Where(m_Hidden.Remove).ToList()) { if (EntityManager.HasComponent<Overridden>(e)) EntityManager.RemoveComponent<Overridden>(e); Again(e); } m_Shown.Clear();
        }

        protected override void OnUpdate() { try { HideNew(); } catch (Exception e) { Broke("hiding the game's arrows", e); } }

        /// <summary>An error here ends road paint as any other does (see RoadPaintSystem.Fail). When showing the arrows again fails too, this gives up for good: an error in every frame would cost more than arrows that stay hidden until the road changes.</summary>
        private void Broke(string where, Exception e)
        {
            var paint = World.GetOrCreateSystemManaged<RoadPaintSystem>(); if (!paint.Failed) { paint.Fail(where, e); return; }
            Mod.log.Warn($"Road paint: {where}: {e.Message}"); m_Roads.Clear(); m_Added.Clear(); m_Shown.Clear();
        }

        private void HideNew()
        {
            if (m_Roads.Count == 0) return; if (m_Added.Count > 0) m_Roads.RemoveWhere(e => !EntityManager.Exists(e)); var now = new List<Entity>(); foreach (var road in m_Added) if (EntityManager.Exists(road)) now.AddRange(On(road).Where(e => !EntityManager.HasComponent<Overridden>(e))); m_Added.Clear();
            using (var drawn = m_Drawn.ToEntityArray(Allocator.Temp)) foreach (var e in drawn) if (m_Roads.Contains(EntityManager.GetComponentData<Owner>(e).m_Owner) && IsArrow(e)) now.Add(e);
            if (now.Count == 0) return; m_Hidden.RemoveWhere(e => !EntityManager.Exists(e)); var sorted = World.GetOrCreateSystemManaged<SearchSystem>().GetStaticSearchTree(false, out var before); before.Complete();
            foreach (var e in now.Distinct())
            {
                m_Hidden.Add(e); EntityManager.AddComponent<Overridden>(e); Again(e); if (sorted.TryGet(e, out var at)) { at.m_Mask &= ~(BoundsMask.AllLayers | BoundsMask.NotOverridden); sorted.Update(e, at); } // the sorting has already been done in this frame
            }
        }

        /// <summary>The mark comes off before the game writes the city. Nothing is drawn anew for that, so nothing flickers.</summary>
        internal void BeforeSave() { foreach (var e in m_Hidden) if (EntityManager.Exists(e) && EntityManager.HasComponent<Overridden>(e)) EntityManager.RemoveComponent<Overridden>(e); }
        internal void AfterSave() { foreach (var e in m_Hidden) if (EntityManager.Exists(e) && !EntityManager.HasComponent<Overridden>(e)) EntityManager.AddComponent<Overridden>(e); }

        /// <summary>The arrows on a road or junction, and how many of them are drawn.</summary>
        internal List<Entity> On(Entity road, out int drawn) { var r = On(road); drawn = r.Count(e => !EntityManager.HasComponent<Overridden>(e)); return r; }

        private List<Entity> On(Entity road)
        {
            var r = new List<Entity>(); if (!EntityManager.HasBuffer<Game.Objects.SubObject>(road)) return r;
            using (var all = EntityManager.GetBuffer<Game.Objects.SubObject>(road, true).ToNativeArray(Allocator.Temp)) foreach (var s in all) if (EntityManager.Exists(s.m_SubObject) && EntityManager.HasComponent<Secondary>(s.m_SubObject) && !EntityManager.HasComponent<Deleted>(s.m_SubObject) && IsArrow(s.m_SubObject)) r.Add(s.m_SubObject);
            return r;
        }

        private void Again(Entity e) { if (!EntityManager.HasComponent<Updated>(e)) EntityManager.AddComponent<Updated>(e); }

        /// <summary>An object that the game chooses by where a lane leads, and that is painted. Signs over a road can be chosen in the same way, and they stay.</summary>
        private bool IsArrow(Entity e)
        {
            var prefab = EntityManager.GetComponentData<PrefabRef>(e).m_Prefab; if (m_Arrows.TryGetValue(prefab, out bool known)) return known; bool painted = false;
            if (EntityManager.HasComponent<LaneDirectionData>(prefab) && EntityManager.HasBuffer<SubMesh>(prefab)) foreach (var m in EntityManager.GetBuffer<SubMesh>(prefab, true)) painted |= EntityManager.HasComponent<MeshData>(m.m_SubMesh) && (EntityManager.GetComponentData<MeshData>(m.m_SubMesh).m_State & MeshFlags.Decal) != 0;
            return m_Arrows[prefab] = painted;
        }
    }

    /// <summary>The part that has to run before the game's Game.Objects.SearchSystem in Modification5. GameArrowsSystem itself runs in ModificationEnd.</summary>
    public partial class GameArrowsEarlySystem : GameSystemBase { protected override void OnUpdate() => World.GetOrCreateSystemManaged<GameArrowsSystem>().Early(); }

    /// <summary>What a line of the game is for. Wire: no paint at all, such as wires over a track. Beside: the lines along a crossing for people.</summary>
    internal enum GameLine { Line, Stop, Yield, Beside, Parking, Track, Wire, Other }

    /// <summary>
    /// Tells the game's lines apart by the lanes they are made for, and not by name. The stripes of a zebra crossing are none of them: they are the picture of the way for people itself, a lane without Game.Net.SecondaryLane, so they stay when the
    /// lines of a road are hidden. Stop and give way lines belong to the road that ends there, and not to the junction.
    /// </summary>
    internal static class GameLines
    {
        /// <summary>lane: a prefab with SecondaryLaneData.</summary>
        public static GameLine Of(PrefabSystem prefabs, Entity lane)
        {
            if (!prefabs.TryGetPrefab<NetLanePrefab>(lane, out var p) || !p.TryGet<SecondaryLane>(out var s)) return GameLine.Other; if (p.Has<UtilityLane>()) return GameLine.Wire;
            var across = s.m_CrossingLanes ?? new SecondaryLaneInfo2[0]; if (s.m_FitToParkingSpaces) return GameLine.Parking; if (across.Any(c => c.m_RequireStop)) return GameLine.Stop; if (across.Any(c => c.m_RequireYield)) return GameLine.Yield;
            var beside = (s.m_LeftLanes ?? new SecondaryLaneInfo[0]).Concat(s.m_RightLanes ?? new SecondaryLaneInfo[0]).Select(l => l.m_Lane).Where(l => l != null).ToList(); Func<Func<NetLanePrefab, bool>, bool> all = f => beside.Count > 0 && beside.All(f);
            if (beside.Any(l => l.Has<UtilityLane>())) return GameLine.Wire; if (all(l => l.Has<PedestrianLane>() && !l.Has<CarLane>())) return GameLine.Beside; if (beside.Any(l => l.Has<ParkingLane>())) return GameLine.Parking; if (all(l => l.Has<TrackLane>() && !l.Has<CarLane>())) return GameLine.Track;
            return beside.Any(l => l.Has<CarLane>()) ? GameLine.Line : GameLine.Other;
        }

        /// <summary>What goes when we paint the lines of a road ourselves.</summary>
        public static bool Replaced(GameLine line) => line == GameLine.Line || line == GameLine.Stop || line == GameLine.Yield;
    }
}
