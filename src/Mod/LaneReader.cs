using System.Collections.Generic;
using System.Linq;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Pathfind;
using Game.Prefabs;
using Game.Tools;
using RampSolver;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using CarLane = Game.Net.CarLane;
using CarLaneFlags = Game.Net.CarLaneFlags;
using Edge = Game.Net.Edge;
using GameNode = Game.Net.Node;
using SecondaryLane = Game.Net.SecondaryLane;
using SubLane = Game.Net.SubLane;

namespace Instachange
{
    /// <summary>Says where the game itself put a lane that the paint layer has moved. now: where the lane is at the moment, which is the answer for all lanes that are not moved.</summary>
    internal interface ILanePlaces { Bezier4x3 Own(Entity lane, Bezier4x3 now); }

    /// <summary>
    /// Reads the car lanes of roads and junctions. Only on the main thread. All curves already run the way the traffic goes, also those of lanes against the direction of the road.
    /// Read from the game's code, 1.7: a lane begins and ends at a point of the network, and lanes that follow each other have that point in common.
    /// </summary>
    internal sealed class LaneReader
    {
        /// <summary>From the game's number for a speed to km/h on its signs, as in RulesSystem.</summary>
        private const double kShown = 1.8;
        /// <summary>Ways that nobody shall take, ways in and out of buildings beside the road, and runways: none of them has paint of its own. Nor has a way through a junction that only turns round.</summary>
        private const CarLaneFlags kNone = CarLaneFlags.Forbidden | CarLaneFlags.SideConnection | CarLaneFlags.Runway, kRound = CarLaneFlags.UTurnLeft | CarLaneFlags.UTurnRight;

        private readonly EntityManager m_EM;
        private readonly ILanePlaces m_Places;

        public LaneReader(EntityManager em, ILanePlaces places) { m_EM = em; m_Places = places; }

        public static long Name(Entity e) => (long)e.Index << 32 | (uint)e.Version;

        // ---- roads and junctions ----

        public bool There(Entity e) => m_EM.Exists(e) && !m_EM.HasComponent<Deleted>(e) && !m_EM.HasComponent<Temp>(e);
        private bool Road(Entity edge, out bool highway)
        {
            highway = false; if (!There(edge) || !m_EM.HasComponent<PrefabRef>(edge)) return false; var prefab = m_EM.GetComponentData<PrefabRef>(edge).m_Prefab; if (!m_EM.HasComponent<RoadData>(prefab)) return false;
            highway = (m_EM.GetComponentData<RoadData>(prefab).m_Flags & Game.Prefabs.RoadFlags.UseHighwayRules) != 0; return true;
        }
        public bool Highway(Entity edge) => Road(edge, out bool highway) && highway;
        public IEnumerable<Entity> Nodes(Entity edge) { if (!m_EM.HasComponent<Edge>(edge)) return new Entity[0]; var ends = m_EM.GetComponentData<Edge>(edge); return new[] { ends.m_Start, ends.m_End }; }

        /// <summary>The roads that end at a junction. Others only touch it with their side.</summary>
        public List<Entity> Roads(Entity node)
        {
            var r = new List<Entity>(); if (!There(node) || !m_EM.HasBuffer<ConnectedEdge>(node)) return r; var all = m_EM.GetBuffer<ConnectedEdge>(node, true);
            for (int i = 0; i < all.Length; i++) if (Road(all[i].m_Edge, out _)) { var ends = m_EM.GetComponentData<Edge>(all[i].m_Edge); if (ends.m_Start == node || ends.m_End == node) r.Add(all[i].m_Edge); }
            return r;
        }

        private bool AtHighway(Entity node) => Roads(node).Any(Highway);

        public Role RoleOf(Entity e)
        {
            if (!There(e)) return Role.None;
            if (m_EM.HasComponent<Edge>(e)) return Road(e, out bool highway) ? Which.Of(false, highway, !highway && Nodes(e).Any(AtHighway)) : Role.None;
            if (!m_EM.HasComponent<GameNode>(e)) return Role.None; var roads = Roads(e); return roads.Any(Highway) ? Which.Of(true, true, false) : Which.Of(true, false, roads.Any(r => Nodes(r).Any(n => n != e && AtHighway(n))));
        }

        // ---- lanes ----

        public ReadRoad Read(Entity e, Role role)
        {
            var r = new List<ReadLane>();
            if (m_EM.HasBuffer<SubLane>(e))
                using (var all = m_EM.GetBuffer<SubLane>(e, true).ToNativeArray(Allocator.Temp))
                    foreach (var s in all) { var l = Lane(s.m_SubLane); if (l != null) r.Add(l); }
            return new ReadRoad(e.Index, role, r);
        }

        /// <summary>Null for all that is no lane for cars, and for the master that stands for a group of lanes when the game looks for a way.</summary>
        private ReadLane Lane(Entity e)
        {
            if (!There(e) || !m_EM.HasComponent<CarLane>(e) || m_EM.HasComponent<SecondaryLane>(e) || m_EM.HasComponent<MasterLane>(e)) return null; bool node = m_EM.HasComponent<NodeLane>(e); if (!node && !m_EM.HasComponent<EdgeLane>(e)) return null;
            var car = m_EM.GetComponentData<CarLane>(e); if ((car.m_Flags & (node ? kNone | kRound : kNone)) != 0) return null; /* the game also marks the lane of a road that leads to such a way (LaneOverlapSystem), as at every end of a two-way road, and that one is a lane like others */ var prefab = m_EM.GetComponentData<PrefabRef>(e).m_Prefab;
            if (!m_EM.HasComponent<CarLaneData>(prefab) || (m_EM.GetComponentData<CarLaneData>(prefab).m_RoadTypes & Game.Net.RoadTypes.Car) == 0) return null;
            var c = m_EM.GetComponentData<Curve>(e).m_Bezier; if (m_Places != null) c = m_Places.Own(e, c); float width = m_EM.GetComponentData<NetLaneData>(prefab).m_Width; if (node) width += math.csum(m_EM.GetComponentData<NodeLane>(e).m_WidthOffset) / 2;
            var ends = m_EM.GetComponentData<Lane>(e);
            return new ReadLane
            {
                lane = Name(e), curve = new[] { At(c.a), At(c.b), At(c.c), At(c.d) }, width = width, speed = car.m_DefaultSpeedLimit * kShown, from = Point(ends.m_StartNode), to = Point(ends.m_EndNode), node = node, highway = (car.m_Flags & CarLaneFlags.Highway) != 0,
                rare = (car.m_Flags & CarLaneFlags.Unsafe) != 0, stops = node && (car.m_Flags & (CarLaneFlags.TrafficLights | CarLaneFlags.Stop | CarLaneFlags.LevelCrossing)) != 0, yields = node && (car.m_Flags & CarLaneFlags.Yield) != 0 && Crossed(e)
            };
        }

        /// <summary>The game too shows a way that gives way only where it meets another one.</summary>
        private bool Crossed(Entity lane)
        {
            if (!m_EM.HasBuffer<LaneOverlap>(lane)) return false; var all = m_EM.GetBuffer<LaneOverlap>(lane, true); for (int i = 0; i < all.Length; i++) if ((all[i].m_Flags & (OverlapFlags.Unsafe | OverlapFlags.Road)) == OverlapFlags.Road) return true; return false;
        }

        private static P At(float3 p) => new P(new V(p.x, p.z), p.y);

        /// <summary>A point of the network as one number: whose it is, which lane and part of it, and how far along.</summary>
        private static ulong Point(PathNode p) => (ulong)(uint)p.GetOwnerIndex() << 32 | (p.IsSecondary() ? 1UL << 31 : 0) | (ulong)(uint)math.round(p.GetCurvePos() * 32767f) << 16 | p.GetLaneIndex();
    }
}
