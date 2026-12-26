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
using SubLane = Game.Net.SubLane;

namespace Instachange
{
    /// <summary>Says on a road that its lanes are moved, so that a city that is loaded still knows it.</summary>
    public struct Moved : IComponentData, IQueryTypeParameter, ISerializable
    {
        public float by;
        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter => writer.Write(by);
        public void Deserialize<TReader>(TReader reader) where TReader : IReader => reader.Read(out by);
    }

    /// <summary>
    /// A trial for painting roads, only in a test build: lines of our own on a road, its outer lane moved to the side, and the game's lines hidden. It runs after the game has made
    /// a road's lanes and lines and before it draws them, and again each time the game makes them anew. Read from the game's code, 1.7. See docs/testing.md, group "paint".
    /// </summary>
    public partial class PaintSystem : GameSystemBase
    {
        internal struct Stroke { public Entity prefab; public Bezier4x3 curve; }

        /// <summary>How one road looks.</summary>
        internal sealed class Look
        {
            public readonly List<Stroke> strokes = new List<Stroke>();
            public bool hide;
            /// <summary>How far the outer lane is moved to the outside in the middle of the road, metres. Its ends stay, because the game finds the lanes of a junction by their places.</summary>
            public float shift;
            public readonly Dictionary<Entity, Curve> was = new Dictionary<Entity, Curve>(), now = new Dictionary<Entity, Curve>();
        }

        /// <summary>The game counts the pieces of a road from 0. Ours begin here, so they never replace one of the game's, and are known again.</summary>
        private const int kFirst = 40000;
        public const int kMost = (ushort.MaxValue - kFirst) / 3;

        private GameArrowsSystem Arrows => World.GetOrCreateSystemManaged<GameArrowsSystem>();
        internal readonly Dictionary<Entity, Look> looks = new Dictionary<Entity, Look>();
        private EntityQuery m_Lines, m_Pieces;

        protected override void OnCreate()
        {
            base.OnCreate(); Enabled = false; // see On
            m_Lines = GetEntityQuery(ComponentType.ReadOnly<SecondaryLane>(), ComponentType.ReadOnly<Owner>(), ComponentType.ReadOnly<Updated>(), ComponentType.ReadWrite<Curve>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
            m_Pieces = GetEntityQuery(ComponentType.ReadOnly<SecondaryLane>(), ComponentType.ReadOnly<Owner>(), ComponentType.ReadOnly<Lane>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
        }

        /// <summary>These systems only run while a trial does. Otherwise a test build paints nothing, touches nothing and leaves saving alone.</summary>
        internal void On(bool on)
        {
            if (!on) { looks.Clear(); Arrows.ShowAll(); } Enabled = on; World.GetOrCreateSystemManaged<TouchSystem>().Enabled = on; World.GetOrCreateSystemManaged<BeforeSaveSystem>().Enabled = on; World.GetOrCreateSystemManaged<AfterSaveSystem>().Enabled = on;
        }

        internal static bool Ours(Lane lane) => lane.m_StartNode.IsSecondary() && lane.m_StartNode.GetLaneIndex() >= kFirst;

        protected override void OnUpdate()
        {
            if (looks.Count == 0) return;
            foreach (var gone in looks.Keys.Where(e => !EntityManager.Exists(e) || EntityManager.HasComponent<Deleted>(e)).ToList()) looks.Remove(gone);
            var renewed = looks.Where(l => EntityManager.HasComponent<Updated>(l.Key)).ToList(); if (renewed.Count == 0) return;
            foreach (var l in renewed) Shift(l.Key, l.Value);
            if (renewed.Any(l => l.Value.hide))
                using (var lines = m_Lines.ToEntityArray(Allocator.Temp)) foreach (var line in lines)
                    if (looks.TryGetValue(EntityManager.GetComponentData<Owner>(line).m_Owner, out var look) && look.hide) { var c = EntityManager.GetComponentData<Curve>(line); c.m_Length = 0; EntityManager.SetComponentData(line, c); } // the game draws none that is shorter than 0.1 m, and does not save the length
            // The game has just taken our pieces off these roads, with its own that are no longer needed.
            foreach (var l in renewed) Paint(l.Key, l.Value);
        }

        private void Paint(Entity owner, Look look)
        {
            for (int i = 0; i < look.strokes.Count && i < kMost; i++)
            {
                var s = look.strokes[i]; int n = kFirst + 3 * i; Entity e; using (var made = EntityManager.CreateEntity(EntityManager.GetComponentData<NetLaneArchetypeData>(s.prefab).m_LaneArchetype, 1, Allocator.Temp)) e = made[0];
                EntityManager.SetComponentData(e, new PrefabRef(s.prefab)); EntityManager.SetComponentData(e, new Lane { m_StartNode = Node(owner, n), m_MiddleNode = Node(owner, n + 1), m_EndNode = Node(owner, n + 2) });
                EntityManager.SetComponentData(e, new Curve { m_Bezier = s.curve, m_Length = MathUtils.Length(s.curve) }); EntityManager.AddComponentData(e, new Owner(owner)); EntityManager.AddComponentData(e, default(Elevation)); World.GetOrCreateSystemManaged<LineTypesSystem>().types.Fit(e, s.prefab);
            }
        }

        private static PathNode Node(Entity owner, int index) => new PathNode(new PathNode(owner, (ushort)index), secondaryNode: true);

        // ---- lanes ----

        /// <summary>How far to the right of the road's line a place lies.</summary>
        internal static float Side(Bezier4x3 road, float3 p)
        {
            MathUtils.Distance(road.xz, p.xz, out float t); var along = math.normalizesafe(MathUtils.Tangent(road, t).xz); return math.dot(p.xz - MathUtils.Position(road, t).xz, new float2(along.y, -along.x));
        }

        /// <summary>The car lanes of a road. The master of a group stands for all of its lanes when the game looks for a way.</summary>
        internal List<Entity> Lanes(Entity road, bool masters)
        {
            var r = new List<Entity>(); if (!EntityManager.HasComponent<SubLane>(road)) return r;
            using (var all = EntityManager.GetBuffer<SubLane>(road, true).ToNativeArray(Allocator.Temp)) foreach (var s in all)
                if (EntityManager.HasComponent<CarLane>(s.m_SubLane) && EntityManager.HasComponent<EdgeLane>(s.m_SubLane) && !EntityManager.HasComponent<SecondaryLane>(s.m_SubLane) && !EntityManager.HasComponent<Deleted>(s.m_SubLane) && EntityManager.HasComponent<MasterLane>(s.m_SubLane) == masters) r.Add(s.m_SubLane);
            return r;
        }

        private void Shift(Entity road, Look look)
        {
            look.was.Clear(); look.now.Clear();
            if (look.shift == 0) { if (EntityManager.HasComponent<Moved>(road)) EntityManager.RemoveComponent<Moved>(road); return; }
            if (!EntityManager.HasComponent<Moved>(road)) EntityManager.AddComponent<Moved>(road); EntityManager.SetComponentData(road, new Moved { by = look.shift });
            var line = EntityManager.GetComponentData<Curve>(road).m_Bezier; var lanes = Lanes(road, false); if (lanes.Count == 0) return;
            var sides = lanes.ToDictionary(l => l, l => Side(line, MathUtils.Position(EntityManager.GetComponentData<Curve>(l).m_Bezier, 0.5f))); float outer = sides.Values.Max(); int beside = math.max(1, sides.Values.Select(s => (int)math.round(s)).Distinct().Count());
            foreach (var l in lanes.Where(l => sides[l] > outer - 0.5f)) Move(l, look, look.shift);
            foreach (var l in Lanes(road, true)) Move(l, look, look.shift / beside);
        }

        private void Move(Entity lane, Look look, float by)
        {
            var was = EntityManager.GetComponentData<Curve>(lane); var on = EntityManager.GetComponentData<EdgeLane>(lane).m_EdgeDelta; var b = was.m_Bezier; float third = (on.y - on.x) / 3, way = on.y < on.x ? -1 : 1;
            float2 right(float3 along) { var u = math.normalizesafe(along.xz) * way; return new float2(u.y, -u.x); }
            float far(float s) { float x = math.sin(math.PI * s); return by * x * x; } float steeper(float s) => by * math.PI * math.sin(2 * math.PI * s);
            float2 r0 = right(MathUtils.StartTangent(b)), r1 = right(MathUtils.EndTangent(b)); b.a.xz += r0 * far(on.x); b.b.xz += r0 * (far(on.x) + steeper(on.x) * third); b.c.xz += r1 * (far(on.y) - steeper(on.y) * third); b.d.xz += r1 * far(on.y);
            var now = new Curve { m_Bezier = b, m_Length = MathUtils.Length(b) }; look.was[lane] = was; look.now[lane] = now; Set(lane, now);
        }

        private void Set(Entity lane, Curve curve)
        {
            EntityManager.SetComponentData(lane, curve); var car = EntityManager.GetComponentData<CarLane>(lane);
            car.m_Curviness = NetUtils.CalculateCurviness(curve, EntityManager.GetComponentData<NetLaneData>(EntityManager.GetComponentData<PrefabRef>(lane).m_Prefab).m_Width); EntityManager.SetComponentData(lane, car);
        }

        // ---- saving ----

        private NativeArray<Entity> Pieces() { using (var all = m_Pieces.ToEntityArray(Allocator.Temp)) { var ours = new NativeList<Entity>(all.Length, Allocator.Temp); foreach (var e in all) if (Ours(EntityManager.GetComponentData<Lane>(e))) ours.Add(e); return ours.AsArray(); } }
        private readonly List<Entity> m_Out = new List<Entity>();
        /// <summary>How many pieces the last save left out, or -1.</summary>
        internal int LeftOut = -1;

        /// <summary>Takes out what would stay in a city that is opened without the mod: our pieces, which the game does not save while they count as deleted, and the lanes' new places.</summary>
        internal void BeforeSave()
        {
            Arrows.BeforeSave(); m_Out.Clear(); foreach (var e in Pieces()) m_Out.Add(e); foreach (var e in m_Out) EntityManager.AddComponent<Deleted>(e); LeftOut = m_Out.Count;
            foreach (var look in looks.Values) foreach (var l in look.was) if (EntityManager.Exists(l.Key)) Set(l.Key, l.Value);
        }

        internal void AfterSave()
        {
            Arrows.AfterSave(); foreach (var e in m_Out) if (EntityManager.Exists(e)) EntityManager.RemoveComponent<Deleted>(e); m_Out.Clear();
            foreach (var look in looks.Values) foreach (var l in look.now) if (EntityManager.Exists(l.Key)) Set(l.Key, l.Value);
        }

        // ---- for the test ----

        internal int Count() => Pieces().Length;

        /// <summary>The game's lines on a road, and how many of them are drawn.</summary>
        internal List<Entity> Lines(Entity road, out int drawn)
        {
            var r = new List<Entity>(); drawn = 0; if (!EntityManager.HasComponent<SubLane>(road)) return r;
            using (var all = EntityManager.GetBuffer<SubLane>(road, true).ToNativeArray(Allocator.Temp)) foreach (var s in all)
                if (EntityManager.HasComponent<SecondaryLane>(s.m_SubLane) && !Ours(EntityManager.GetComponentData<Lane>(s.m_SubLane))) { r.Add(s.m_SubLane); if (EntityManager.GetComponentData<Curve>(s.m_SubLane).m_Length > 0.1f) drawn++; }
            return r;
        }
    }

    /// <summary>Has the game make roads anew, as when a player changes something there. Early in a frame, so that everything after it sees that.</summary>
    public partial class TouchSystem : GameSystemBase
    {
        internal readonly HashSet<Entity> roads = new HashSet<Entity>();

        protected override void OnCreate() { base.OnCreate(); Enabled = false; }

        protected override void OnUpdate()
        {
            if (roads.Count == 0) return;
            foreach (var e in roads.Where(EntityManager.Exists).ToList()) { EntityManager.AddComponent<Updated>(e); if (!EntityManager.HasComponent<Game.Net.Edge>(e)) continue; var ends = EntityManager.GetComponentData<Game.Net.Edge>(e); EntityManager.AddComponent<Updated>(ends.m_Start); EntityManager.AddComponent<Updated>(ends.m_End); }
            roads.Clear();
        }
    }

    public partial class BeforeSaveSystem : GameSystemBase { protected override void OnCreate() { base.OnCreate(); Enabled = false; } protected override void OnUpdate() => World.GetOrCreateSystemManaged<PaintSystem>().BeforeSave(); }
    public partial class AfterSaveSystem : GameSystemBase { protected override void OnCreate() { base.OnCreate(); Enabled = false; } protected override void OnUpdate() => World.GetOrCreateSystemManaged<PaintSystem>().AfterSave(); }
}
