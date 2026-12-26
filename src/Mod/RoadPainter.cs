using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Colossal.Mathematics;
using Colossal.Serialization.Entities;
using Game;
using Game.City;
using Game.Common;
using Game.Net;
using Game.Tools;
using RampSolver;
using Unity.Collections;
using Unity.Entities;
using Edge = Game.Net.Edge;
using GameNode = Game.Net.Node;
using SubLane = Game.Net.SubLane;

namespace Instachange
{
    /// <summary>
    /// Keeps the roads of the city painted. The game marks each road and junction that it makes anew, for whatever reason: the player, the ground, another mod. Those are read again, and only when their lanes
    /// have really changed the paint around them is worked out again, on another thread. Has to run at the end of a change (ModificationEnd): the lanes are made then, and the paint layer has done its work.
    /// </summary>
    public partial class RoadPainter : GameSystemBase
    {
        /// <summary>Milliseconds in a frame for reading, and for handing paint to the game. How many roads are worked out at a time, and how many changed ones are looked around at in a frame.</summary>
        private const double kRead = 2, kHand = 1.5;
        private const int kPortion = 40, kAround = 40;

        private IPaintLayer m_Layer; private ILineTypes m_Types; private Func<bool> m_On; private Func<Region> m_Region; private Func<int> m_Number; private bool m_Arrows, m_Ease;
        private EntityQuery m_Changed, m_Roads;
        private LaneReader m_Reader;

        private readonly RoadMap m_Map = new RoadMap();
        private readonly RepaintQueue m_Queue = new RepaintQueue();
        /// <summary>Which entity a number on the map is, and how each road looks now.</summary>
        private readonly Dictionary<int, Entity> m_Entities = new Dictionary<int, Entity>();
        private readonly Dictionary<int, ulong> m_Looks = new Dictionary<int, ulong>();
        /// <summary>What the game has made anew, what is to be read because of that, and the places where lanes have changed.</summary>
        private readonly Queue<Entity> m_Noticed = new Queue<Entity>(), m_Open = new Queue<Entity>();
        private readonly HashSet<Entity> m_IsNoticed = new HashSet<Entity>(), m_IsOpen = new HashSet<Entity>();
        private readonly Queue<Box> m_Places = new Queue<Box>();
        /// <summary>The city was just loaded or the switch turned on. Until all is read, nothing is worked out.</summary>
        private bool m_First, m_Running;
        private int m_City, m_Seen;

        /// <summary>What is being worked out, and whether that is for nothing because all was forgotten since.</summary>
        private Task<List<Painted>> m_Work; private bool m_Void;
        /// <summary>The roads of the portion that is being worked out, and how many portions in a row could not be.</summary>
        private List<int> m_Portion; private int m_Faults;
        private const int kFaults = 3;
        private readonly Queue<Painted> m_Ready = new Queue<Painted>();

        protected override void OnCreate()
        {
            base.OnCreate(); Enabled = false; // see Use
            EntityQueryDesc marked(ComponentType with) => new EntityQueryDesc { All = new[] { with }, Any = new[] { ComponentType.ReadOnly<Edge>(), ComponentType.ReadOnly<GameNode>() }, None = new[] { ComponentType.ReadOnly<Temp>() } };
            m_Changed = GetEntityQuery(marked(ComponentType.ReadOnly<Updated>()), marked(ComponentType.ReadOnly<Deleted>()));
            m_Roads = GetEntityQuery(ComponentType.ReadOnly<Edge>(), ComponentType.ReadOnly<SubLane>(), ComponentType.Exclude<Temp>(), ComponentType.Exclude<Deleted>());
        }

        /// <summary>
        /// Connects the other parts. on, region and number are asked in each frame: number has to change with every change of the player's choice. arrows: also our own arrows and words.
        /// Without a layer or line types nothing ever runs. Lanes are only moved when the layer can say where they were before (ILanePlaces): else each move would lead to the next.
        /// </summary>
        internal void Use(IPaintLayer layer, ILineTypes types, Func<bool> on, Func<Region> region, Func<int> number, bool arrows)
        {
            if (m_Running) Stop(); m_Layer = layer; m_Types = types; m_On = on; m_Region = region; m_Number = number; m_Arrows = arrows; m_Ease = layer is ILanePlaces; m_Reader = new LaneReader(EntityManager, layer as ILanePlaces); Enabled = layer != null && types != null;
        }

        /// <summary>The entities of the city before mean nothing in the next one.</summary>
        protected override void OnGamePreload(Purpose purpose, GameMode mode) { base.OnGamePreload(purpose, mode); if (m_Running) Stop(); }

        private void Stop() { m_Running = false; m_Void = m_Work != null; Forget(); m_Layer.ClearAll(); }
        private void Forget()
        {
            m_Map.Clear(); m_Queue.Clear(); m_Entities.Clear(); m_Looks.Clear(); m_Noticed.Clear(); m_IsNoticed.Clear(); m_Open.Clear(); m_IsOpen.Clear(); m_Places.Clear(); m_Ready.Clear(); m_First = false; m_Faults = 0;
        }

        protected override void OnUpdate() { try { Step(); } catch (Exception e) { Enabled = false; if (m_Layer is RoadPaintSystem layer) layer.Fail("working out the paint", e); else throw; } }

        /// <summary>All that is known of the roads, for the test: with it the paint can be worked out again outside the game.</summary>
        internal IEnumerable<ReadRoad> Known_ => m_Map.All;

        /// <summary>Everything that was asked for has been painted.</summary>
        internal bool Idle => m_Running && !m_First && m_Noticed.Count + m_Open.Count + m_Places.Count + m_Ready.Count + m_Queue.Count == 0 && m_Work == null;

        private void Step()
        {
            if (!m_On()) { if (m_Running) Stop(); return; } if (!MainThreadSystem.InCity) return;
            if (m_Running && m_City != MainThreadSystem.Number) Stop();
            if (!m_Running) Begin(); else if (m_Seen != m_Number()) { m_Seen = m_Number(); Again(); }
            if (!m_Changed.IsEmptyIgnoreFilter) using (var all = m_Changed.ToEntityArray(Allocator.Temp)) foreach (var e in all) Notice(e);
            if (m_Noticed.Count > 0 || m_Open.Count > 0) Read(); if (m_Noticed.Count > 0 || m_Open.Count > 0) return;
            if (m_First) { m_First = false; m_Places.Clear(); Again(); Mod.log.Info($"Paint: {m_Map.Count} roads and junctions read"); }
            if (m_Places.Count > 0) Around(); if (m_Places.Count > 0) return;
            if (m_Ready.Count > 0) Hand(); else if (m_Work != null) Finish(); else if (m_Queue.Count > 0) Work();
        }

        private void Begin()
        {
            m_Running = m_First = true; m_City = MainThreadSystem.Number; m_Seen = m_Number(); using (var all = m_Roads.ToEntityArray(Allocator.Temp)) foreach (var e in all) Notice(e);
        }

        /// <summary>Everything is worked out anew, and stays as it is until then.</summary>
        private void Again() { foreach (var r in m_Map.All) if (r.role == Role.Painted) m_Queue.Add(r.road); }

        // ---- what has changed ----

        private void Notice(Entity e) { if (m_IsNoticed.Add(e)) m_Noticed.Enqueue(e); }
        private void Open(Entity e) { if (m_IsOpen.Add(e)) m_Open.Enqueue(e); }
        private bool Known(Entity e) => m_Entities.TryGetValue(e.Index, out var known) && known == e;

        private void Read()
        {
            var watch = Stopwatch.StartNew(); while (watch.Elapsed.TotalMilliseconds < kRead) { if (m_Noticed.Count > 0) { var e = m_Noticed.Dequeue(); m_IsNoticed.Remove(e); Look(e); } else if (m_Open.Count > 0) { var e = m_Open.Dequeue(); m_IsOpen.Remove(e); Update(e); } else return; }
        }

        /// <summary>What a road is for the paint depends on the highways at its ends, so a change is looked at with the roads around it. Most changes in a city are nowhere near a highway and end here.</summary>
        private void Look(Entity e)
        {
            if (Known(e)) Open(e); if (!m_Reader.There(e)) return;
            bool road = EntityManager.HasComponent<Edge>(e); if (m_First && road && !m_Reader.Highway(e)) return; // at first the highways are enough, because they lead to all others
            var nodes = road ? m_Reader.Nodes(e).ToList() : new List<Entity> { e }; var roads = nodes.SelectMany(m_Reader.Roads).Distinct().ToList(); if (!nodes.Any(Known) && !roads.Any(r => Known(r) || m_Reader.Highway(r))) return;
            Open(e); foreach (var x in nodes) Open(x); foreach (var r in roads) { Open(r); foreach (var n in m_Reader.Nodes(r)) Open(n); }
        }

        private void Update(Entity e)
        {
            var role = m_Reader.RoleOf(e); if (role == Role.None) { if (Known(e)) Drop(e.Index); return; }
            if (m_Entities.TryGetValue(e.Index, out var was) && was != e) Drop(e.Index); // the game gives the numbers of roads that are gone to new ones
            var before = m_Map[e.Index]; var now = m_Reader.Read(e, role).Like(before); if (before != null && before.shape == now.shape) { if (before.names != now.names) { m_Map.Put(now); if (role == Role.Painted) m_Queue.Add(e.Index); } return; }
            if (now.lanes.Length == 0) { if (Known(e)) Drop(e.Index); return; }
            if (!m_First) { if (before != null) m_Places.Enqueue(before.box); m_Places.Enqueue(now.box); }
            m_Map.Put(now); m_Entities[e.Index] = e; if (role == Role.Painted) m_Queue.Add(e.Index); else { m_Queue.Forget(e.Index); if (m_Looks.Remove(e.Index)) m_Layer.Clear(e); }
        }

        private void Drop(int road)
        {
            var was = m_Map[road]; if (was != null && !m_First) m_Places.Enqueue(was.box); m_Map.Remove(road); m_Queue.Forget(road); var e = m_Entities[road]; m_Entities.Remove(road); if (m_Looks.Remove(road)) m_Layer.Clear(e);
        }

        /// <summary>The paint of the roads around those that have changed can change with them.</summary>
        private void Around() { var from = new List<Box>(); while (m_Places.Count > 0 && from.Count < kAround) from.Add(m_Places.Dequeue()); foreach (var r in m_Map.Near(from).OrderByDescending(r => from.Min(f => f.Far(r.box)))) if (r.role == Role.Painted) m_Queue.Add(r.road); }

        // ---- working it out ----

        private void Work()
        {
            var wanted = m_Queue.Take(m_Map, kPortion); var known = m_Map.Near(wanted.Keys.Select(i => m_Map[i]).Where(r => r != null).Select(r => r.box).ToList()); if (known.Count == 0) return;
            var region = m_Region(); bool left = World.GetOrCreateSystemManaged<CityConfigurationSystem>().leftHandTraffic, arrows = m_Arrows, ease = m_Ease;
            m_Portion = wanted.Keys.ToList(); m_Work = Task.Run(() => Repaint.Of(known, wanted, left, ease, lanes => PaintWork.Of(lanes, region, left, arrows)));
        }

        private void Finish()
        {
            if (!m_Work.IsCompleted) return; var done = m_Work; m_Work = null; bool old = m_Void; m_Void = false; var asked = m_Portion; m_Portion = null;
            if (done.IsFaulted)
            {
                // Paint from before would no longer fit the lanes as they are now, so these roads get the game's lines back. When it happens again and again, something is wrong with all of it.
                if (old) return; if (++m_Faults >= kFaults) throw new InvalidOperationException("the paint could not be worked out", done.Exception);
                Mod.log.Warn($"Road paint: {asked.Count} roads keep the game's lines: {done.Exception.GetBaseException()}"); foreach (int road in asked) if (m_Looks.Remove(road) && m_Entities.TryGetValue(road, out var e)) m_Layer.Clear(e); return;
            }
            m_Faults = 0; if (!old) foreach (var p in done.Result) m_Ready.Enqueue(p);
        }

        /// <summary>Hands over what is still wanted and looks different from before.</summary>
        private void Hand()
        {
            var watch = Stopwatch.StartNew();
            while (m_Ready.Count > 0 && watch.Elapsed.TotalMilliseconds < kHand)
            {
                var p = m_Ready.Dequeue(); if (!m_Queue.Fresh(p.road, p.asked)) continue; ulong same = p.Same; if (m_Looks.TryGetValue(p.road, out ulong was) && was == same) continue; var look = new RoadLook { hide = true, arrows = !p.street || p.lines.Any(l => l.rule == Rule.Arrow) };
                foreach (var l in p.lines) { var type = m_Types.For(l.wide, l.yellow, l.rule); if (type != Entity.Null) look.pieces.Add(new Piece { prefab = type, curve = Curve(l.curve) }); if (l.rule == Rule.Arrow || l.rule == Rule.Word) look.signs.Add(Definitions.To(l.curve[0])); }
                foreach (var m in p.moved) look.lanes.Add(new KeyValuePair<Bezier4x3, Bezier4x3>(Curve(m.Key), Curve(m.Value)));
                m_Layer.Set(m_Entities[p.road], look); m_Looks[p.road] = same;
            }
        }

        private static Bezier4x3 Curve(P[] c) => new Bezier4x3(Definitions.To(c[0]), Definitions.To(c[1]), Definitions.To(c[2]), Definitions.To(c[3]));
    }
}
