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

        /// <summary>Sees the roads of the preview that stay after Build, and none of the city's.</summary>
        internal bool preview;

        public bool Alive(Id id) { var e = E(id); return e != Entity.Null && m_EM.Exists(e) && !m_EM.HasComponent<Deleted>(e) && (preview ? m_EM.HasComponent<Temp>(e) && (m_EM.GetComponentData<Temp>(e).m_Flags & TempFlags.Delete) == 0 : !m_EM.HasComponent<Temp>(e)); }

        public Segment Segment(Id id)
        {
            if (!preview) return Alive(id) ? Segment(E(id)) : null; if (!m_Known.TryGetValue(id, out var s)) m_Known[id] = s = Alive(id) ? Segment(E(id)) : null; return s;
        }
        /// <summary>Roads of the preview that were read: those between two joints are asked for twice.</summary>
        private readonly Dictionary<Id, Segment> m_Known = new Dictionary<Id, Segment>();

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
                bool high = RoadType.Overhead(s.type.name, s.type.below, s.type.above);
                if (s_Wires.Add(s.type.name)) Mod.log.Info(FormattableString.Invariant($"power line {s.type.name}: reaches from {s.type.below:0.0} to {s.type.above:0.0} m, {(high ? "roads go under it" : "taken for a cable")}"));
                if (high) r.Add(s.curve);
            }
            return r;
        }

        /// <summary>
        /// Where the land has to stay beside a plan: under houses that it leaves standing, at the feet of pylons, and over paths, cables and pipes that lie less than 4 m deep. Roads and railways are not among them (see Near).
        /// Houses that a road of the plan runs through go when it is built.
        /// </summary>
        public Func<V, bool> Closed(Drawn plan)
        {
            const double far = 90; var all = plan.roads.SelectMany(r => r.curve).ToList(); if (all.Count == 0) return v => false; V from = new V(all.Min(p => p.x) - far, all.Min(p => p.z) - far), to = new V(all.Max(p => p.x) + far, all.Max(p => p.z) + far);
            var lines = plan.roads.Select(r => new KeyValuePair<Curved, double>(new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]), (Named(r.prefab, out _)?.width ?? 12) / 2)).ToList(); var closed = new Blocks();
            var tree = Sys<Game.Objects.SearchSystem>().GetStaticSearchTree(true, out var deps); deps.Complete();
            using (var found = new NativeList<Entity>(256, Allocator.Temp))
            {
                var it = new Collector { bounds = new Bounds2(new float2((float)from.x, (float)from.z), new float2((float)to.x, (float)to.z)), found = found }; tree.Iterate(ref it);
                foreach (var e in found.AsArray())
                {
                    if (!Alive(I(e)) || !m_EM.HasComponent<Game.Buildings.Building>(e) || !m_EM.HasComponent<Game.Objects.Transform>(e) || !m_EM.HasComponent<PrefabRef>(e)) continue; var prefab = m_EM.GetComponentData<PrefabRef>(e).m_Prefab; if (!m_EM.HasComponent<BuildingData>(prefab)) continue;
                    var t = m_EM.GetComponentData<Game.Objects.Transform>(e); float2 size = (float2)m_EM.GetComponentData<BuildingData>(prefab).m_LotSize * 8f, way = math.normalizesafe(math.forward(t.m_Rotation).xz, new float2(0f, 1f)); closed.House(new V(t.m_Position.x, t.m_Position.z), new V(way.x, way.y), size.x / 2, size.y / 2, lines);
                }
            }
            foreach (var e in Nets(from, to))
            {
                var s = Segment(e); if (s == null || s.owned || s.type.road || s.track) continue;
                if (RoadType.Overhead(s.type.name, s.type.below, s.type.above)) { closed.Foot(s.curve.a.Flat, 4); closed.Foot(s.curve.d.Flat, 4); } else closed.Line(s.curve, Math.Max(1, s.type.width / 2), v => Ground(v));
            }
            return closed.At;
        }

        /// <summary>A power line that no pylon carries, one that was laid below the land, and any other net that reaches nowhere above its line, as a pipe does (from -2 to 0 m).</summary>
        public List<Curved> Buried(V from, V to)
        {
            var r = new List<Curved>();
            foreach (var e in Nets(from, to))
            {
                var s = Segment(e); if (s == null || s.owned || s.type.road || s.track) continue; var on = s.curve.At(0.5);
                bool wire = m_EM.HasComponent<PowerLineData>(m_EM.GetComponentData<PrefabRef>(e).m_Prefab) && !RoadType.Overhead(s.type.name, s.type.below, s.type.above); if (wire || s.type.above <= 0 && s.type.below < 0 || on.y < Ground(on.Flat) - 1) r.Add(s.curve);
            }
            return r;
        }

        internal List<Entity> Nets(V from, V to)
        {
            var tree = Sys<Game.Net.SearchSystem>().GetNetSearchTree(true, out var deps); deps.Complete();
            using (var found = new NativeList<Entity>(256, Allocator.Temp))
            {
                var it = new Collector { bounds = new Bounds2(new float2((float)from.x, (float)from.z), new float2((float)to.x, (float)to.z)), found = found };
                tree.Iterate(ref it); return found.AsArray().Where(e => Alive(I(e))).ToList();
            }
        }

        // ---- land ----

        /// <summary>The land around a plan without the roads that it replaces, or null as long as the land's own heights aren't there.</summary>
        public Bare Bare(Drawn plan, IEnumerable<KeyValuePair<Curved, double>> stay)
        {
            var gone = plan.remove.Select(id => Segment(id)).Where(s => s != null).Select(s => new KeyValuePair<Curved, double>(s.curve, s.type.width / 2)).ToList(); if (gone.Count == 0 || Natural.Number == 0) return null; Ground(new V()); if (!m_Ground.isCreated) return null;
            var terrain = Sys<TerrainSystem>(); int2 size = m_Ground.resolution.xz; if (m_Ground.heights.Length != size.x * size.y) return null; float2 per = size / terrain.playableArea, off = terrain.playableOffset, range = terrain.heightScaleOffset; const double far = 60; var all = gone.SelectMany(g => new[] { g.Key.a, g.Key.b, g.Key.c, g.Key.d }).ToList();
            int2 a = math.max(0, (int2)math.floor((new float2((float)(all.Min(p => p.x) - far), (float)(all.Min(p => p.z) - far)) - off) * per)), n = math.min(size, (int2)math.ceil((new float2((float)(all.Max(p => p.x) + far), (float)(all.Max(p => p.z) + far)) - off) * per)) - a; if (math.any(n < 2)) return null;
            var own = Natural.Piece(a, n, size); if (own == null) return null; var now = new ushort[n.x * n.y]; for (int z = 0; z < n.y; z++) NativeArray<ushort>.Copy(m_Ground.heights, a.x + (a.y + z) * size.x, now, z * n.x, n.x);
            return new Bare(a.x, a.y, n.x, n.y, now, own, new V(off.x + 0.5 / per.x, off.y + 0.5 / per.y), new V(1 / per.x, 1 / per.y), range.x + range.y, range.y, gone, stay.Select(s => new KeyValuePair<Curved, double>(s.Key, s.Value / 2)), Closed(plan));
        }

        public double Ground(V p)
        {
            if (!m_HasGround) { m_Ground = Sys<TerrainSystem>().GetHeightData(); m_HasGround = true; }
            return TerrainUtils.SampleHeight(ref m_Ground, new float3((float)p.x, 0, (float)p.z));
        }

        /// <summary>The heights of the land and the water round some roads as they are now, copied, so that they can be read beside the game while it goes on. False near the border of the map.</summary>
        public bool Still(V from, V to, out Func<V, double> ground, out Func<V, double?> water)
        {
            ground = null; water = null; Ground(from); Water(from); var land = m_Ground; var sea = m_Water; if (!land.isCreated || !sea.isCreated || land.heights.Length != land.resolution.x * land.resolution.z || sea.depths.Length != sea.resolution.x * sea.resolution.z) return false;
            if (!Part(land.scale.xz, land.offset.xz, land.resolution.xz, from, to, out var a, out var n) || !Part(sea.scale.xz, sea.offset.xz, sea.resolution.xz, from, to, out var b, out var m)) return false;
            var high = new ushort[n.x * n.y]; for (int z = 0; z < n.y; z++) NativeArray<ushort>.Copy(land.heights, a.x + (a.y + z) * land.resolution.x, high, z * n.x, n.x); var deep = new SurfaceWater[m.x * m.y]; for (int z = 0; z < m.y; z++) NativeArray<SurfaceWater>.Copy(sea.depths, b.x + (b.y + z) * sea.resolution.x, deep, z * m.x, m.x);
            float3 ls = land.scale, lo = land.offset, ws = sea.scale, wo = sea.offset; Func<V, double> y = v => Between(new float2((float)v.x, (float)v.z), ls.xz, lo.xz, a, n, k => high[k]) / ls.y - lo.y; ground = y;
            water = v => { double d = Math.Max(0, Between(new float2((float)v.x, (float)v.z), ws.xz, wo.xz, b, m, k => deep[k].m_Depth) / ws.y - wo.y); return d > 0.3 ? y(v) + d : (double?)null; }; return true;
        }
        private static bool Part(float2 scale, float2 offset, int2 size, V from, V to, out int2 at, out int2 n)
        {
            at = (int2)math.floor((new float2((float)from.x, (float)from.z) + offset) * scale); int2 end = (int2)math.floor((new float2((float)to.x, (float)to.z) + offset) * scale) + 2; n = end - at; return math.all(at >= 0) && math.all(end <= size) && math.all(n > 1);
        }
        /// <summary>As TerrainUtils.SampleHeight and WaterUtils.SampleDepth do it.</summary>
        private static double Between(float2 v, float2 scale, float2 offset, int2 at, int2 n, Func<int, float> of)
        {
            float2 p = (v + offset) * scale - at; int2 i = math.clamp((int2)math.floor(p), 0, n - 2); float2 t = math.saturate(p - i); int k = i.x + i.y * n.x; return math.lerp(math.lerp(of(k), of(k + 1), t.x), math.lerp(of(k + n.x), of(k + n.x + 1), t.x), t.y);
        }

        public double? Water(V p)
        {
            if (!m_HasWater) { m_Water = Sys<WaterSystem>().GetSurfaceData(out var deps); deps.Complete(); m_HasWater = true; }
            float d = WaterUtils.SampleDepth(ref m_Water, new float3((float)p.x, 0, (float)p.z));
            return d > 0.3f ? Ground(p) + d : (double?)null;
        }

        // ---- road types ----

        private static readonly Dictionary<Entity, RoadType> s_Types = new Dictionary<Entity, RoadType>();
        private static bool s_TypesLeft;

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
            if (s_TypesLeft != Left) { s_Types.Clear(); s_TypesLeft = Left; } // where traffic keeps left, the lanes of a road can lie the other way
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
            if (k.highway && !k.oneway) k.Split(Across(prefab));
            return s_Types[prefab] = k;
        }

        /// <summary>The places of the lanes for cars across a road that is not built yet, each with whether its traffic runs back, as Segment reads them from one that is. The game works them out in the same way (CompositionSelectSystem, NetInitializeSystem).</summary>
        private List<KeyValuePair<double, bool>> Across(Entity prefab)
        {
            var r = new List<KeyValuePair<double, bool>>(); if (!m_EM.HasBuffer<NetGeometrySection>(prefab) || !m_EM.HasComponent<NetGeometryData>(prefab)) return r; var how = m_EM.GetComponentData<NetGeometryData>(prefab).m_Flags; var flags = default(CompositionFlags);
            if ((how & Game.Net.GeometryFlags.IsLefthanded) != 0 != Left)
            {
                if ((how & Game.Net.GeometryFlags.InvertCompositionHandedness) != 0) flags.m_General |= CompositionFlags.General.Invert;
                if ((how & Game.Net.GeometryFlags.FlipCompositionHandedness) != 0) flags.m_General |= CompositionFlags.General.Flip;
            }
            using (var parts = new NativeList<NetCompositionPiece>(32, Allocator.Temp)) using (var lanes = new NativeList<NetCompositionLane>(32, Allocator.Temp))
            {
                NetCompositionHelpers.GetCompositionPieces(parts, m_EM.GetBuffer<NetGeometrySection>(prefab, true).AsNativeArray(), flags, m_System.GetBufferLookup<NetSubSection>(true), m_System.GetBufferLookup<NetSectionPiece>(true));
                var made = new NetCompositionData { m_Flags = flags }; NetCompositionHelpers.CalculateCompositionData(ref made, parts.AsArray(), m_System.GetComponentLookup<NetPieceData>(true), m_System.GetComponentLookup<NetVertexMatchData>(true));
                NetCompositionHelpers.AddCompositionLanes(Entity.Null, ref made, parts, lanes, default, m_System.GetComponentLookup<NetLaneData>(true), m_System.GetBufferLookup<NetPieceLane>(true));
                foreach (var l in lanes.AsArray()) if ((l.m_Flags & LaneFlags.Road) != 0 && (l.m_Flags & (LaneFlags.Master | LaneFlags.BicyclesOnly)) == 0) r.Add(new KeyValuePair<double, bool>(l.m_Position.x, (l.m_Flags & LaneFlags.Invert) != 0));
            }
            return r;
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
