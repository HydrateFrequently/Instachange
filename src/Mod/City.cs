using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.Collections;
using Colossal.Mathematics;
using Game.City;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using RampSolver;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Edge = Game.Net.Edge;
using GameNode = Game.Net.Node;

namespace Instachange
{
    /// <summary>The loaded city as plain numbers. Only on the main thread, and only for as long as the read runs.</summary>
    internal sealed class City : ICity
    {
        private readonly MainThreadSystem m_System;
        private readonly EntityManager m_EM;
        private TerrainHeightData m_Ground;
        private WaterSurfaceData<SurfaceWater> m_Water;
        private bool m_HasGround, m_HasWater;
        private List<RoadType> m_Roads;

        public City(MainThreadSystem system) { m_System = system; m_EM = system.EntityManager; }

        private T Sys<T>() where T : ComponentSystemBase => m_System.World.GetOrCreateSystemManaged<T>();

        public int Number => MainThreadSystem.Number;
        public bool Left => Sys<CityConfigurationSystem>().leftHandTraffic;

        // ---- roads and nodes ----

        private static Entity E(Id id) => new Entity { Index = id.index, Version = id.version };
        private static Id I(Entity e) => new Id(e.Index, e.Version);
        private static P At(float3 p) => new P(new V(p.x, p.z), p.y);

        public bool Alive(Id id) { var e = E(id); return e != Entity.Null && m_EM.Exists(e) && !m_EM.HasComponent<Deleted>(e) && !m_EM.HasComponent<Temp>(e); }

        public Segment Segment(Id id) => Alive(id) ? Segment(E(id)) : null;

        private Segment Segment(Entity e)
        {
            if (!m_EM.HasComponent<Edge>(e) || !m_EM.HasComponent<Curve>(e) || !m_EM.HasComponent<PrefabRef>(e)) return null;
            var ends = m_EM.GetComponentData<Edge>(e); var c = m_EM.GetComponentData<Curve>(e).m_Bezier; var prefab = m_EM.GetComponentData<PrefabRef>(e).m_Prefab;
            var s = new Segment { id = I(e), start = I(ends.m_Start), end = I(ends.m_End), curve = new Curved(At(c.a), At(c.b), At(c.c), At(c.d)), owned = m_EM.HasComponent<Owner>(e), type = Type(prefab), track = m_EM.HasComponent<TrackData>(prefab) };
            var lanes = new List<KeyValuePair<double, bool>>();
            if (m_EM.HasComponent<Composition>(e))
            {
                var made = m_EM.GetComponentData<Composition>(e).m_Edge;
                if (made != Entity.Null && m_EM.HasComponent<NetCompositionData>(made)) s.width = m_EM.GetComponentData<NetCompositionData>(made).m_Width;
                if (made != Entity.Null && s.type.road && !s.type.oneway && m_EM.HasBuffer<NetCompositionLane>(made))
                    foreach (var l in m_EM.GetBuffer<NetCompositionLane>(made, true))
                        if ((l.m_Flags & LaneFlags.Road) != 0 && (l.m_Flags & (LaneFlags.Master | LaneFlags.BicyclesOnly)) == 0) lanes.Add(new KeyValuePair<double, bool>(l.m_Position.x, (l.m_Flags & LaneFlags.Invert) != 0));
            }
            s.Lanes(lanes, Left); return s;
        }

        public Node Node(Id id)
        {
            var e = E(id); var n = new Node { id = id, at = At(m_EM.GetComponentData<GameNode>(e).m_Position), border = m_EM.HasComponent<Game.Net.OutsideConnection>(e), roundabout = m_EM.HasComponent<Roundabout>(e) };
            if (m_EM.HasBuffer<ConnectedEdge>(e))
                foreach (var c in m_EM.GetBuffer<ConnectedEdge>(e, true))
                {
                    if (!Alive(I(c.m_Edge))) continue;
                    var ends = m_EM.GetComponentData<Edge>(c.m_Edge); if (ends.m_Start == e || ends.m_End == e) n.ends.Add(I(c.m_Edge)); // the others only touch it
                }
            return n;
        }

        private struct Collector : INativeQuadTreeIterator<Entity, QuadTreeBoundsXZ>, IUnsafeQuadTreeIterator<Entity, QuadTreeBoundsXZ>
        {
            public Bounds2 bounds;
            public NativeList<Entity> found;
            public bool Intersect(QuadTreeBoundsXZ b) => MathUtils.Intersect(b.m_Bounds.xz, bounds);
            public void Iterate(QuadTreeBoundsXZ b, Entity e) { if (MathUtils.Intersect(b.m_Bounds.xz, bounds)) found.Add(e); }
        }

        public List<Segment> Near(V from, V to)
        {
            var r = new List<Segment>(); foreach (var e in Nets(from, to)) { var s = Segment(e); if (s != null && (s.type.road || s.track)) r.Add(s); }
            return r;
        }

        /// <summary>Is there a power line? The game refuses a road through a pylon.</summary>
        public bool PowerLine(V from, V to) => Nets(from, to).Any(e => m_EM.HasComponent<PrefabRef>(e) && m_EM.HasComponent<PowerLineData>(m_EM.GetComponentData<PrefabRef>(e).m_Prefab));

        private static readonly HashSet<string> s_Wires = new HashSet<string>(); // named in the log
        public List<Curved> Wires(V from, V to)
        {
            var r = new List<Curved>();
            foreach (var e in Nets(from, to))
            {
                if (!m_EM.HasComponent<PrefabRef>(e) || !m_EM.HasComponent<PowerLineData>(m_EM.GetComponentData<PrefabRef>(e).m_Prefab)) continue;
                var s = Segment(e); if (s == null || s.owned || s.type.road || s.track) continue;
                bool high = s.type.above > 3; // a cable below the ground reaches no higher than that
                if (s_Wires.Add(s.type.name)) Mod.log.Info(FormattableString.Invariant($"power line {s.type.name}: reaches from {s.type.below:0.0} to {s.type.above:0.0} m, {(high ? "roads go under it" : "taken for a cable")}"));
                if (high) r.Add(s.curve);
            }
            return r;
        }

        private List<Entity> Nets(V from, V to)
        {
            var tree = Sys<Game.Net.SearchSystem>().GetNetSearchTree(true, out var deps); deps.Complete();
            using (var found = new NativeList<Entity>(256, Allocator.Temp))
            {
                var it = new Collector { bounds = new Bounds2(new float2((float)from.x, (float)from.z), new float2((float)to.x, (float)to.z)), found = found };
                tree.Iterate(ref it); return found.AsArray().Where(e => Alive(I(e))).ToList();
            }
        }

        // ---- land ----

        public double Ground(V p)
        {
            if (!m_HasGround) { m_Ground = Sys<TerrainSystem>().GetHeightData(); m_HasGround = true; }
            return TerrainUtils.SampleHeight(ref m_Ground, new float3((float)p.x, 0, (float)p.z));
        }

        public double? Water(V p)
        {
            if (!m_HasWater) { m_Water = Sys<WaterSystem>().GetSurfaceData(out var deps); deps.Complete(); m_HasWater = true; }
            float d = WaterUtils.SampleDepth(ref m_Water, new float3((float)p.x, 0, (float)p.z));
            return d > 0.3f ? Ground(p) + d : (double?)null;
        }

        // ---- road types ----

        private static readonly Dictionary<Entity, RoadType> s_Types = new Dictionary<Entity, RoadType>();

        private string NameOf(Entity prefab) => Sys<PrefabSystem>().GetPrefabName(prefab);
        private bool Locked(Entity prefab) => m_EM.HasComponent<Locked>(prefab) && m_EM.IsComponentEnabled<Locked>(prefab);

        /// <summary>The road types that a player can build, whether unlocked or not.</summary>
        private List<Entity> Buildable()
        {
            var r = new List<Entity>();
            using (var query = m_EM.CreateEntityQuery(ComponentType.ReadOnly<PrefabData>(), ComponentType.ReadOnly<NetData>(), ComponentType.ReadOnly<RoadData>(), ComponentType.ReadOnly<PlaceableNetData>()))
            using (var all = query.ToEntityArray(Allocator.Temp))
                foreach (var e in all)
                {
                    const PlacementFlags kOnly = PlacementFlags.IsUpgrade | PlacementFlags.UpgradeOnly; // changes a road, and is none itself
                    if ((m_EM.GetComponentData<PlaceableNetData>(e).m_PlacementFlags & kOnly) != kOnly) r.Add(e);
                }
            return r;
        }

        public IReadOnlyList<RoadType> Roads => m_Roads ?? (m_Roads = Buildable().Where(e => !Locked(e)).Select(Type).ToList());

        public RoadType Named(string name, out bool locked)
        {
            locked = false; var known = Roads.FirstOrDefault(r => string.Equals(r.name, name, StringComparison.OrdinalIgnoreCase)); if (known != null) return known;
            foreach (var e in Buildable()) if (string.Equals(NameOf(e), name, StringComparison.OrdinalIgnoreCase)) { locked = true; return Type(e); }
            return null;
        }

        /// <summary>The prefab of a road type. By this name and not by the game's PrefabID, because roads of other mods can have a class of their own.</summary>
        public Entity Prefab(string name) => Buildable().FirstOrDefault(e => NameOf(e) == name);

        private RoadType Type(Entity prefab)
        {
            string name = NameOf(prefab); if (s_Types.TryGetValue(prefab, out var known) && known.name == name) return known;
            var k = new RoadType { name = name, road = m_EM.HasComponent<RoadData>(prefab) };
            if (k.road)
            {
                var f = m_EM.GetComponentData<RoadData>(prefab).m_Flags;
                k.highway = (f & Game.Prefabs.RoadFlags.UseHighwayRules) != 0;
                k.oneway = (f & (Game.Prefabs.RoadFlags.DefaultIsForward | Game.Prefabs.RoadFlags.DefaultIsBackward)) != 0;
            }
            if (m_EM.HasComponent<NetGeometryData>(prefab))
            {
                var g = m_EM.GetComponentData<NetGeometryData>(prefab);
                k.width = g.m_DefaultWidth; k.bridge = g.m_ElevatedLength;
                k.above = math.max(g.m_DefaultHeightRange.max, g.m_ElevatedHeightRange.max); k.below = math.min(g.m_DefaultHeightRange.min, g.m_ElevatedHeightRange.min);
            }
            if (m_EM.HasComponent<PlaceableNetData>(prefab)) k.cost = m_EM.GetComponentData<PlaceableNetData>(prefab).m_DefaultConstructionCost;
            if (m_EM.HasComponent<NetData>(prefab)) k.sides = (uint)m_EM.GetComponentData<NetData>(prefab).m_SideFlagMask;
            float pillar = Pillar(prefab, 0); if (pillar > 0f) k.pillar = pillar;
            // Roads have no DefaultNetLane (it read as 0 lanes for every road in the game), so the lanes are counted in their parts.
            if (m_EM.HasBuffer<NetGeometrySection>(prefab))
                using (var parts = new NativeList<NetCompositionPiece>(32, Allocator.Temp))
                {
                    NetCompositionHelpers.GetCompositionPieces(parts, m_EM.GetBuffer<NetGeometrySection>(prefab, true).AsNativeArray(), default, m_System.GetBufferLookup<NetSubSection>(true), m_System.GetBufferLookup<NetSectionPiece>(true));
                    foreach (var p in parts.AsArray())
                        if (m_EM.HasBuffer<NetPieceLane>(p.m_Piece))
                            foreach (var l in m_EM.GetBuffer<NetPieceLane>(p.m_Piece, true))
                            {
                                var f = l.m_ExtraFlags | (m_EM.HasComponent<NetLaneData>(l.m_Lane) ? m_EM.GetComponentData<NetLaneData>(l.m_Lane).m_Flags : 0);
                                if ((f & LaneFlags.Road) != 0 && (f & (LaneFlags.Master | LaneFlags.BicyclesOnly)) == 0) k.lanes++;
                            }
                }
            if (k.lanes == 0 && k.highway) { var m = System.Text.RegularExpressions.Regex.Match(name ?? "", @"(\d+) lane"); if (m.Success) k.lanes = int.Parse(m.Groups[1].Value); }
            return s_Types[prefab] = k;
        }

        /// <summary>Half the widest upright pillar among the objects of a prefab, through placeholders, or 0. The frame kinds are as wide as the
        /// road above, so counting them would leave no room anywhere.</summary>
        private float Pillar(Entity prefab, int depth)
        {
            float r = 0f; if (depth > 2) return r;
            if (m_EM.HasComponent<PillarData>(prefab) && m_EM.HasComponent<ObjectGeometryData>(prefab) && m_EM.GetComponentData<PillarData>(prefab).m_Type != PillarType.Horizontal) { var size = m_EM.GetComponentData<ObjectGeometryData>(prefab).m_Size; r = math.max(size.x, size.z) / 2f; }
            if (m_EM.HasBuffer<SubObject>(prefab)) foreach (var o in m_EM.GetBuffer<SubObject>(prefab, true)) r = math.max(r, Pillar(o.m_Prefab, depth + 1));
            if (m_EM.HasBuffer<PlaceholderObjectElement>(prefab)) foreach (var o in m_EM.GetBuffer<PlaceholderObjectElement>(prefab, true)) r = math.max(r, Pillar(o.m_Object, depth + 1));
            return r;
        }

        public TurnFlags Turns => new TurnFlags { left = (uint)CompositionFlags.Side.ForbidLeftTurn, right = (uint)CompositionFlags.Side.ForbidRightTurn, straight = (uint)CompositionFlags.Side.ForbidStraight };
    }
}
