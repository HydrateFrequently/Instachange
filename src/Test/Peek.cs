using System;
using System.Collections.Generic;
using System.Linq;
using Game.Common;
using Game.Net;
using Game.Notifications;
using Game.Pathfind;
using Game.Prefabs;
using Game.Tools;
using RampSolver;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using CarLane = Game.Net.CarLane;
using SubLane = Game.Net.SubLane;

namespace Instachange
{
    // What a test has to see of the tools and does not show on the screen. Only in a build with GameTest, like everything in this folder.

    public partial class InterchangeTool
    {
        private EntityQuery m_Icons;

        /// <summary>The search is over, nothing else will be tried, and the game has said what it thinks of what is shown.</summary>
        internal bool Rests => m_Aim != null && Fresh && !m_Relax && !choice.Switching && !m_Planner.Busy && (m_Trials.Settled || m_Trials.Plans.Count == 0) && (Plan == null ? Refused != null : Shown && m_Frames >= 8);
        internal IReadOnlyList<Drawn.Handle> Handles => m_Handles;
        internal bool Opened => m_Placed;
        /// <summary>The last drag was let go where nothing could be drawn. good: the size it went back to.</summary>
        internal bool WentBack(out double good) { good = m_GoodSize; return m_None; }
        internal Drawn.Handle? Under => m_Under;
        internal Drawn.Handle? Taken => m_Dragged;
        internal IReadOnlyList<Drawn.Arrow> Arrows => m_Arrows;
        internal P Spot(Drawn.Arrow a, UnityEngine.Camera eye) { var s = Arrows3D.Middle(a, eye); return new P(new V(s.x, s.z), s.y); }
        internal Rules Ruled => m_Rules;
        internal List<P[]> Lit(string name) => Touched.Place(name) is Func<string, bool> road ? Last == null ? null : Touched.Whole(Last.roads, road) : m_Planner.Touched(name);

        /// <summary>As when the tool was never used.</summary>
        internal void Renew()
        {
            Set("placed", 0); Set("advanced", 0); choice.FreeAll(); choice.rotation = 0; choice.lanes = 3; choice.avenueLanes = 2; choice.roadLanes = 2; choice.through = Through.Highway; choice.auto = false; choice.variant = 1; choice.spokes = Choice.kUsualSpokes;
            choice.compact = choice.flow = choice.low = choice.tidy = choice.realistic = choice.snapRoads = choice.snapEnds = true; choice.angle = Math.Max(choice.LeastAngle, Math.Min(choice.MostAngle, 90)); m_Old = null; Forget();
        }

        /// <summary>What the game marks in the preview: kind of error, and where.</summary>
        internal List<KeyValuePair<string, float3>> Marked()
        {
            if (m_Icons == default) m_Icons = GetEntityQuery(ComponentType.ReadOnly<Icon>(), ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<PrefabRef>(), ComponentType.Exclude<Deleted>()); var r = new List<KeyValuePair<string, float3>>();
            using (var all = m_Icons.ToEntityArray(Allocator.Temp)) foreach (var e in all)
            {
                var prefab = EntityManager.GetComponentData<PrefabRef>(e).m_Prefab; if (!EntityManager.HasComponent<ToolErrorData>(prefab)) continue; var icon = EntityManager.GetComponentData<Icon>(e);
                if (icon.m_Priority >= IconPriority.Error) r.Add(new KeyValuePair<string, float3>(EntityManager.GetComponentData<ToolErrorData>(prefab).m_Error.ToString(), icon.m_Location));
            }
            return r;
        }

        /// <summary>How many roads of the preview the game draws in red.</summary>
        internal int Red() { int n = 0; using (var all = m_Temps.ToEntityArray(Allocator.Temp)) foreach (var e in all) if (EntityManager.HasComponent<Game.Net.Edge>(e) && EntityManager.HasComponent<Error>(e)) n++; return n; }
    }

    public partial class UndoSystem
    {
        /// <summary>A road of the city as Undo notes it.</summary>
        internal Old Look(Id id) => Of(Definitions.To(id));
        internal int Money { get { var e = World.GetOrCreateSystemManaged<Game.Simulation.CitySystem>().City; return EntityManager.HasComponent<Game.City.PlayerMoney>(e) ? EntityManager.GetComponentData<Game.City.PlayerMoney>(e).money : 0; } }
    }

    internal sealed partial class MedianKeeper
    {
        /// <summary>Gives the median of a road another surface, as a click with Median Controller does. False when it has none, or that surface already.</summary>
        internal static bool Paint(World world, Id road)
        {
            const System.Reflection.BindingFlags kAny = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance; var type = Mod_.Type("system"); var system = world.GetExistingSystemManaged(type);
            var all = (System.Collections.IList)type.GetMethod("GetSegmentAnchors", kAny).Invoke(system, new object[] { Definitions.To(road) }); if (all.Count == 0) return false;
            var edit = type.GetMethod("TryEditSegmentSurface", kAny); var choice = edit.GetParameters()[1].ParameterType; return (bool)edit.Invoke(system, new[] { all[0], Enum.ToObject(choice, 0) });
        }

        /// <summary>The roads that have a surface of that mod.</summary>
        internal static HashSet<Id> Painted(World world) => new HashSet<Id>(Mod_.Rows(world.EntityManager, "surfaces", world.GetOrCreateSystemManaged<Game.Simulation.CitySystem>().City).Select(r => Road(r, "Edge")));
    }

    public partial class RulesSystem
    {
        internal bool Busy => m_Jobs.Count > 0;

        internal sealed class Seen
        {
            public int nodes, found, junctions, matched, lights, lit, dark, darkLit, connected, priorities, groups;
            /// <summary>Ways that should be there and are not, and the other way round, as "node: arm > arm".</summary>
            public readonly List<string> missing = new List<string>(), extra = new List<string>(), unmatched = new List<string>();
            /// <summary>From how many ends of the interchange to how many others one gets, by the plan's rules and by the lanes in the city.</summary>
            public int ways, driven;
            public readonly List<string> cut = new List<string>();
            /// <summary>The nodes that are not where they were planned, and how far off the nearest one is.</summary>
            public readonly List<string> gone = new List<string>();
        }

        /// <summary>Compares what stands in the city with the plan that was built: its nodes, who may go where at each junction, and whether every end is reached.</summary>
        internal Seen Look(Drawn plan, Rules rules)
        {
            var city = new City(MainThreadSystem.Instance); var r = new Seen { nodes = plan.nodes.Count }; Func<int, Entity> at = i => { var n = Find(city, plan.nodes[i].at); return n == null ? Entity.Null : Definitions.To(n.id); };
            for (int i = 0; i < plan.nodes.Count; i++) if (at(i) != Entity.Null) r.found++; else r.gone.Add($"node {i}, " + Nearest(city, plan.nodes[i].at));
            Func<int, bool> lit = i => { var e = at(i); return e != Entity.Null && EntityManager.HasComponent<TrafficLights>(e); };
            r.lights = plan.lights.Count; r.lit = plan.lights.Count(lit); r.dark = plan.dark.Count; r.darkLit = plan.dark.Count(lit); if (rules == null) return r;
            foreach (var m in rules.meetings.Where(m => m.arms.Count > 1))
            {
                var node = Find(city, plan.nodes[m.node].at); var there = node == null ? null : Match(city, plan, m, node); string name = $"node {m.node}"; r.junctions++;
                if (there == null) { r.unmatched.Add(name + (node == null ? " is not there" : $" has {node.ends.Count} roads for {m.arms.Count}")); continue; }
                r.matched++; var e = Definitions.To(node.id); if (OtherMod.Traffic.On && OtherMod.Traffic.Has(EntityManager, "has_connections", e)) r.connected++; if (OtherMod.Manager.On && OtherMod.Manager.Has(EntityManager, "member", e)) r.groups++;
                if (OtherMod.Traffic.On && there.Any(t => OtherMod.Traffic.Has(EntityManager, "has_priorities", t.edge))) r.priorities++;
                var open = Ways(e, there);
                for (int i = 0; i < there.Count; i++) for (int k = 0; k < there.Count; k++)
                {
                    int a = there[i].arm, b = there[k].arm; if (i == k || a < 0 || b < 0) continue; bool may = m.may[a, b], can = open.Contains(Tuple.Create(i, k)); if (may == can) continue;
                    (may ? r.missing : r.extra).Add($"{name}: {m.arms[a].track} > {m.arms[b].track}");
                }
            }
            Drive(city, plan, r); return r;
        }

        private static string Nearest(City city, P at)
        {
            var r = new V(40, 40); var node = city.Near(at.Flat - r, at.Flat + r).SelectMany(s => new[] { s.start, s.end }).Distinct().Where(city.Alive).Select(city.Node).OrderBy(n => (n.at.Flat - at.Flat).Length + Math.Abs(n.at.y - at.y)).FirstOrDefault();
            return node == null ? "none within 40 m" : FormattableString.Invariant($"the nearest is {(node.at.Flat - at.Flat).Length:0.0} m beside it and {node.at.y - at.y:0.0} m higher");
        }

        /// <summary>
        /// From which of these roads a lane leads to which other one. Where two roads go on in one line the game leaves out the lanes of the node, because they would have no length:
        /// there the lanes of the roads themselves end and begin at the same path node (LaneSystem, m_SkipLaneQueue, and LaneReferencesSystem).
        /// </summary>
        private HashSet<Tuple<int, int>> Ways(Entity node, List<There> there)
        {
            const CarLaneFlags kNot = CarLaneFlags.Forbidden | CarLaneFlags.Unsafe; var r = new HashSet<Tuple<int, int>>(); var ins = new Dictionary<PathNode, HashSet<int>>(); var outs = new Dictionary<PathNode, HashSet<int>>();
            Action<Dictionary<PathNode, HashSet<int>>, PathNode, int> put = (to, at, i) => { at = at.StripCurvePos(); if (!to.TryGetValue(at, out var set)) to[at] = set = new HashSet<int>(); set.Add(i); };
            for (int i = 0; i < there.Count; i++)
            {
                var edge = there[i].edge; if (!EntityManager.HasBuffer<SubLane>(edge)) continue; bool last = EntityManager.GetComponentData<Game.Net.Edge>(edge).m_End == node; float side = last ? 1 : 0;
                foreach (var s in EntityManager.GetBuffer<SubLane>(edge, true))
                {
                    if ((s.m_PathMethods & Game.Pathfind.PathMethod.Road) == 0 || !EntityManager.HasComponent<Lane>(s.m_SubLane) || !EntityManager.HasComponent<CarLane>(s.m_SubLane) || !EntityManager.HasComponent<EdgeLane>(s.m_SubLane)) continue;
                    var along = EntityManager.GetComponentData<EdgeLane>(s.m_SubLane).m_EdgeDelta; var lane = EntityManager.GetComponentData<Lane>(s.m_SubLane); bool both = (EntityManager.GetComponentData<CarLane>(s.m_SubLane).m_Flags & CarLaneFlags.Twoway) != 0;
                    if (along.y == side) { put(ins, lane.m_EndNode, i); if (both) put(outs, lane.m_EndNode, i); } if (along.x == side) { put(outs, lane.m_StartNode, i); if (both) put(ins, lane.m_StartNode, i); }
                }
            }
            Action<PathNode, PathNode> join = (a, b) => { if (ins.TryGetValue(a.StripCurvePos(), out var from) && outs.TryGetValue(b.StripCurvePos(), out var to)) foreach (int i in from) foreach (int k in to) r.Add(Tuple.Create(i, k)); };
            foreach (var at in ins.Keys) join(at, at); if (!EntityManager.HasBuffer<SubLane>(node)) return r;
            foreach (var s in EntityManager.GetBuffer<SubLane>(node, true))
            {
                if ((s.m_PathMethods & Game.Pathfind.PathMethod.Road) == 0 || !EntityManager.HasComponent<Lane>(s.m_SubLane) || !EntityManager.HasComponent<CarLane>(s.m_SubLane)) continue;
                if ((EntityManager.GetComponentData<CarLane>(s.m_SubLane).m_Flags & kNot) != 0) continue; var lane = EntityManager.GetComponentData<Lane>(s.m_SubLane); join(lane.m_StartNode, lane.m_EndNode);
            }
            return r;
        }

        /// <summary>
        /// Follows the lanes from each end where traffic comes in. From there one has to get to all ends that the plan leads to; which those are is read from the plan's own roads,
        /// so a half diamond is no fault.
        /// </summary>
        private void Drive(City city, Drawn plan, Seen r)
        {
            // The plan: from node to node, whoever may go there.
            int n = plan.nodes.Count; var outs = new List<int>[n]; for (int i = 0; i < n; i++) outs[i] = new List<int>(); var known = plan.roads.Select(x => x.prefab).Distinct().ToDictionary(x => x, x => city.Named(x, out _)); var count = new int[n];
            foreach (var x in plan.roads) { count[x.from]++; count[x.to]++; outs[x.from].Add(x.to); if (known[x.prefab]?.oneway == false) outs[x.to].Add(x.from); }
            var ends = Enumerable.Range(0, n).Where(i => count[i] == 1).ToList(); var nodes = ends.ToDictionary(i => i, i => Find(city, plan.nodes[i].at)); var isEnd = new Dictionary<Id, int>(); foreach (var x in nodes) if (x.Value != null) isEnd[x.Value.id] = x.Key;
            foreach (int from in ends)
            {
                if (outs[from].Count == 0) continue; var meant = new HashSet<int> { from }; var next = new Queue<int>(meant); while (next.Count > 0) foreach (int k in outs[next.Dequeue()]) if (meant.Add(k)) next.Enqueue(k);
                var to = ends.Where(k => k != from && meant.Contains(k) && plan.roads.Any(x => x.to == k || known[x.prefab]?.oneway == false && x.from == k)).ToList(); r.ways += to.Count; if (nodes[from] == null) { r.cut.Add($"end {from} is not there"); continue; }
                var had = new HashSet<Tuple<Id, bool>>(); var walk = new Queue<Tuple<Id, bool>>(); var reached = new HashSet<int>(); // a road, and whether it is driven to its end
                foreach (var id in nodes[from].ends) { var s = city.Segment(id); if (s == null || !plan.roads.Any(x => (x.from == from || x.to == from) && x.prefab == s.type.name)) continue; bool ahead = s.start.Equals(nodes[from].id); if ((ahead || !s.type.oneway) && had.Add(Tuple.Create(id, ahead))) walk.Enqueue(Tuple.Create(id, ahead)); }
                while (walk.Count > 0 && had.Count < 4000)
                {
                    var t = walk.Dequeue(); var s = city.Segment(t.Item1); if (s == null) continue; var node = city.Node(t.Item2 ? s.end : s.start); if (isEnd.TryGetValue(node.id, out int end)) { reached.Add(end); continue; }
                    var there = node.ends.Select(id => new There { edge = Definitions.To(id) }).ToList(); int i = there.FindIndex(x => x.edge == Definitions.To(t.Item1));
                    foreach (var w in Ways(Definitions.To(node.id), there)) if (w.Item1 == i && w.Item2 != i) { var o = city.Segment(node.ends[w.Item2]); if (o == null) continue; var go = Tuple.Create(o.id, o.start.Equals(node.id)); if (had.Add(go)) walk.Enqueue(go); }
                }
                r.driven += to.Count(reached.Contains); foreach (int k in to) if (!reached.Contains(k)) r.cut.Add($"{plan.roads.First(x => x.from == from || x.to == from).track} > {plan.roads.First(x => x.from == k || x.to == k).track}");
            }
        }
    }

    public partial class CleanSystem
    {
        internal string Name => m_SaveName;
        internal int Found => m_Open.Count;
        /// <summary>For when the button of the question can't be pressed by a script.</summary>
        internal void Yes() { if (Now == Stage.Asking) m_Answer = 0; }
        internal System.Threading.Tasks.Task<bool> Keep(string name) => Save(name);
        /// <summary>Saves the open city under a name that no other save has.</summary>
        internal System.Threading.Tasks.Task<bool> KeepBeforeTest() => Save(SaveName("test"));
    }

    /// <summary>Puts roads into the test city, or takes them away, as the game's own tools do.</summary>
    public partial class LayTool : ToolBaseSystem
    {
        private ToolOutputBarrier m_Barrier;
        private EntityQuery m_Definitions;
        private Drawn m_What;
        private int m_Frames;
        private uint m_Seed = 7;

        public override string toolID => "Instachange Test Roads";
        public override PrefabBase GetPrefab() => null;
        public override bool TrySetPrefab(PrefabBase prefab) => false;

        internal bool Busy => m_What != null;
        /// <summary>Whether the last roads were taken.</summary>
        internal bool Built { get; private set; }

        protected override void OnCreate() { base.OnCreate(); m_Barrier = World.GetOrCreateSystemManaged<ToolOutputBarrier>(); m_Definitions = GetDefinitionQuery(); }

        internal void Lay(Drawn what) { m_What = what; m_Frames = 0; Built = false; m_ToolSystem.activeTool = this; }
        internal void Drop() => m_What = null;

        protected override JobHandle OnUpdate(JobHandle deps)
        {
            applyMode = ApplyMode.None; if (m_What == null) return deps; m_Frames++;
            if (m_Frames == 1) { applyMode = ApplyMode.Clear; deps = DestroyDefinitions(m_Definitions, m_Barrier, deps); Definitions.Write(EntityManager, m_Barrier.CreateCommandBuffer(), new City(MainThreadSystem.Instance), m_What, m_Seed++, p => p); return deps; }
            if (m_Frames < 8) return deps; bool good = GetAllowApply(); if (!good && m_Frames < 30) return deps;
            Built = good; applyMode = good ? ApplyMode.Apply : ApplyMode.Clear; m_What = null; return DestroyDefinitions(m_Definitions, m_Barrier, deps);
        }
    }
}
