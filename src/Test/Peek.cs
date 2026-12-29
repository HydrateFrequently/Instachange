using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.Mathematics;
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

        /// <summary>The points for sizes, and where a ramp is held. The ones that only offer to bend a ramp are left out: they have no value yet.</summary>
        internal IReadOnlyList<Drawn.Handle> Handles => m_Handles.Where(h => h.knob != RampSolver.Pull.kAside || m_HandlesOf != null && m_HandlesOf.pulls.TryGetValue(h.track, out var u) && System.Math.Abs(u.came) > 0.5).ToList();
        internal bool Opened => m_Placed;
        /// <summary>How many changes Undo can take back.</summary>
        internal int Backs => m_Steps.Count;
        /// <summary>Lines at the mouse show what is pulled, and how far they lie beside the road of the shape. Null while there is nothing to compare, or when nothing can be drawn where the mouse is.</summary>
        internal bool HasLines => m_Outline != null;
        internal double? LinesOff => m_Dragged == null || m_Outline == null || m_Live == null || m_None || m_Snap != null ? (double?)null : Outline.Off(m_Outline, m_Live, Outline.Thing(m_Dragged.Value, m_Dragged.Value.track ?? m_DragTrack));
        /// <summary>The last drag was let go where nothing could be drawn. good: the size it went back to.</summary>
        internal bool WentBack(out double good) { good = m_GoodSize; return m_None; }
        internal Drawn.Handle? Under => m_Under;
        internal Drawn.Handle? Taken => m_Dragged;
        internal IReadOnlyList<Drawn.Arrow> Arrows => m_Arrows.Where(a => !a.off).ToList();
        internal P Spot(Drawn.Arrow a, UnityEngine.Camera eye) { var s = Arrows3D.Middle(a, eye); return new P(new V(s.x, s.z), s.y); }
        internal Rules Ruled => m_Rules;
        internal List<P[]> Lit(string name) => Touched.Place(name) is Func<string, bool> road ? Last == null ? null : Touched.Whole(Last.roads, road) : m_Planner.Touched(name);

        /// <summary>Another solver shapes the same type at the same place. all: also what was held and set for single ramps goes, because 0.1.0 has other sizes.</summary>
        internal void Compare(bool all)
        {
            m_Dragged = null; m_Reached = null; m_Relax = false; choice.Settle(); if (all) { choice.LetGo(); choice.ForgetOwn(); } m_Trials.Clear(); m_Old = null; Change();
        }

        /// <summary>As when the tool was never used.</summary>
        internal void Renew()
        {
            Set("placed", 0); Set("advanced", 0); choice.FreeAll(); choice.rotation = 0; choice.lanes = 3; choice.avenueLanes = 2; choice.roadLanes = 2; choice.through = Through.Highway; choice.auto = false; choice.variant = 1; choice.spokes = Choice.kUsualSpokes;
            choice.compact = choice.flow = choice.low = choice.tidy = choice.realistic = choice.snapRoads = true; choice.snapEnds = false; Legs = Legs.Curve; choice.angle = Math.Max(choice.LeastAngle, Math.Min(choice.MostAngle, 90)); m_Old = null; m_BuiltAt = null; Forget();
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

        /// <summary>The kinds of error, how often each stands there, and where the first of each is, from the middle of the interchange. Never a place in the city.</summary>
        partial void Refusing(ref string marked)
        {
            try
            {
                var all = Marked(); V at = m_Aim?.at ?? new V(); marked = "; " + (all.Count == 0 ? "no mark" : string.Join(", ", all.GroupBy(x => x.Key).Select(g => { var p = g.First().Value; return FormattableString.Invariant($"{g.Count()} {g.Key} at {p.x - at.x:0},{p.z - at.z:0}"); }))) + $", {Red()} roads red"; Keep(m_Preview, marked, all);
            }
            catch (Exception e) { marked = "; marks: " + e.Message; }
        }

        /// <summary>A shape that the game refused, for a file: see Reel.</summary>
        private void Keep(Drawn plan, string marked, List<KeyValuePair<string, float3>> marks)
        {
            if (!m_WaitOn || TestSystem.Running || m_Aim == null || plan == null || m_Kept.Count(x => x.name == kRefused) >= kWait) return;
            var wrong = new List<KeyValuePair<string, float3>>(); using (var all = GetEntityQuery(ComponentType.ReadOnly<Error>()).ToEntityArray(Allocator.Temp)) foreach (var e in all) wrong.Add(new KeyValuePair<string, float3>(What(e), Where(e)));
            Func<KeyValuePair<string, float3>, KeyValuePair<string, P>> flat = x => new KeyValuePair<string, P>(x.Key, new P(new V(x.Value.x, x.Value.z), x.Value.y)); m_Kept.Add(new Kept { reel = new Reel(Now, m_Aim, choice, plan, m_LastAsked, marks.Select(flat), wrong.Select(flat)), line = marked, name = kRefused });
        }

        /// <summary>What the game marked when it last refused the way back.</summary>
        internal List<KeyValuePair<string, float3>> Hindered { get; private set; } = new List<KeyValuePair<string, float3>>();
        partial void NotBack()
        {
            Hindered = Marked(); if (Hindered.Count > 0) return;
            // Without a mark: roads and things that the game holds for wrong, or that have changed under the preview.
            using (var all = GetEntityQuery(ComponentType.ReadOnly<Error>()).ToEntityArray(Allocator.Temp)) foreach (var e in all) Hindered.Add(new KeyValuePair<string, float3>("no mark, error on " + What(e), Where(e)));
            using (var all = GetEntityQuery(ComponentType.ReadOnly<Temp>(), ComponentType.Exclude<Deleted>()).ToEntityArray(Allocator.Temp)) foreach (var e in all)
            {
                var old = EntityManager.GetComponentData<Temp>(e).m_Original; if (old != Entity.Null && !EntityManager.Exists(old)) Hindered.Add(new KeyValuePair<string, float3>("its old one is gone: " + What(e), Where(e)));
            }
        }
        private string What(Entity e) => (EntityManager.HasComponent<PrefabRef>(e) && World.GetOrCreateSystemManaged<PrefabSystem>().TryGetPrefab(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out PrefabBase p) ? p.name : "?") + (EntityManager.HasComponent<Temp>(e) ? ", " + EntityManager.GetComponentData<Temp>(e).m_Flags : ", in the city");
        private float3 Where(Entity e) => EntityManager.HasComponent<Game.Net.Curve>(e) ? MathUtils.Position(EntityManager.GetComponentData<Game.Net.Curve>(e).m_Bezier, 0.5f) : EntityManager.HasComponent<Game.Net.Node>(e) ? EntityManager.GetComponentData<Game.Net.Node>(e).m_Position : EntityManager.HasComponent<Game.Objects.Transform>(e) ? EntityManager.GetComponentData<Game.Objects.Transform>(e).m_Position : default;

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
        private const System.Reflection.BindingFlags kAny = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;

        private static System.Collections.IList Found(World world, Id road) => (System.Collections.IList)Mod_.Type("system").GetMethod("GetSegmentAnchors", kAny).Invoke(world.GetExistingSystemManaged(Mod_.Type("system")), new object[] { Definitions.To(road) });

        /// <summary>Gives the median of a road another surface, as a click with Median Controller does: grass, or else none. Null when that worked, else why that mod would not.</summary>
        internal static string Paint(World world, Id road)
        {
            var type = Mod_.Type("system"); var system = world.GetExistingSystemManaged(type); if (system == null) return "its system is not there";
            var waits = new[] { "m_WaitingForLoadSettle", "m_SuspendedForSave" }.Where(f => type.GetField(f, kAny)?.GetValue(system) is bool b && b).ToList(); if (type.GetField("m_GameReady", kAny)?.GetValue(system) is bool ready && !ready) waits.Add("not m_GameReady");
            var all = Found(world, road); if (all.Count == 0) return "it finds no median" + (waits.Count > 0 ? ", " + string.Join(", ", waits) : ""); var edit = type.GetMethod("TryEditSegmentSurface", kAny); var choice = edit.GetParameters()[1].ParameterType;
            foreach (var median in all) foreach (int surface in new[] { 0, 1 }) if ((bool)edit.Invoke(system, new[] { median, Enum.ToObject(choice, surface) })) return null;
            return $"it finds {all.Count} and takes neither grass nor plain" + (waits.Count > 0 ? ", " + string.Join(", ", waits) : "") + string.Concat(all.Cast<object>().Select(m => FormattableString.Invariant($", {Of<float>(m, "Width"):0.0} m wide at {Of<float>(m, "Center"):0.0}")));
        }

        /// <summary>Writes a surface for each of these roads into that mod's own list and has it read that again, as after loading. It keeps such a row as long as the road is there, also when it can't show it.</summary>
        internal static void Enter(World world, IEnumerable<Id> roads)
        {
            var city = Home(world); var rows = Mod_.Rows(world.EntityManager, "surfaces", city);
            foreach (var id in roads)
            {
                var r = Mod_.New("surfaces", "Edge", Definitions.To(id), "Surface", 1); var all = Found(world, id); if (all.Count > 0) { OtherMod.Set(r, "Median", OtherMod.Get(all[0], "Data")); OtherMod.Set(r, "Median.End", false); } rows.Add(r);
            }
            Mod_.PutRows(world.EntityManager, "surfaces", city, rows); var system = world.GetExistingSystemManaged(Mod_.Type("system")); OtherMod.Set(system, "m_SegmentSurfacesLoaded", false); OtherMod.Set(system, "m_Dirty", true);
        }

        /// <summary>The roads that have a surface of that mod.</summary>
        internal static HashSet<Id> Painted(World world) => new HashSet<Id>(Mod_.Rows(world.EntityManager, "surfaces", world.GetOrCreateSystemManaged<Game.Simulation.CitySystem>().City).Select(r => Road(r, "Edge")));
    }

    public partial class RulesSystem
    {
        internal bool Busy => m_Jobs.Count > 0;

        internal sealed class Seen
        {
            public int nodes, found, junctions, matched, lights, lit, dark, darkLit, connected, priorities, groups, bare, painted, onto, ontoLit;
            /// <summary>The sidewalks along the road of a diverging diamond, and those on which one gets from one end to the other.</summary>
            public int sides, walked;
            /// <summary>Ways that should be there and are not, and the other way round, as "node: arm > arm".</summary>
            public readonly List<string> missing = new List<string>(), extra = new List<string>(), unmatched = new List<string>();
            /// <summary>From how many ends of the interchange to how many others one gets, by the plan's rules and by the lanes in the city.</summary>
            public int ways, driven;
            public readonly List<string> cut = new List<string>();
            /// <summary>Where nothing leads on from a road that was driven, when some way is cut.</summary>
            public readonly List<string> stops = new List<string>();
            /// <summary>The nodes that are not where they were planned, and how far off the nearest one is.</summary>
            public readonly List<string> gone = new List<string>();
            /// <summary>Nodes that the game took out because the same road goes on there in one line (NodeReductionSystem).</summary>
            public int joined;
            /// <summary>Wanted ways that are there only by lanes the game calls unsafe. Cars take them, but no lights or signs are made for them.</summary>
            public readonly List<string> rare = new List<string>();
            /// <summary>All lanes of some junctions where a way is not as planned, for whoever looks for the reason.</summary>
            public readonly List<string> lanes = new List<string>();
        }

        /// <summary>Compares what stands in the city with the plan that was built: its nodes, who may go where at each junction, and whether every end is reached.</summary>
        internal Seen Look(Drawn plan, Rules rules)
        {
            var city = new City(MainThreadSystem.Instance); var r = new Seen { nodes = plan.nodes.Count }; Func<int, Entity> at = i => { var n = Find(city, plan.nodes[i].at); return n == null ? Entity.Null : Definitions.To(n.id); };
            for (int i = 0; i < plan.nodes.Count; i++) if (at(i) != Entity.Null) r.found++; else if (OnRoad(city, plan, i) != null) { r.found++; r.joined++; } else r.gone.Add($"node {i}, " + Nearest(city, plan.nodes[i].at));
            Func<int, bool> lit = i => { var e = at(i); return e != Entity.Null && EntityManager.HasComponent<TrafficLights>(e); };
            r.lights = plan.lights.Count; r.lit = plan.lights.Count(lit); r.dark = plan.dark.Count; r.darkLit = plan.dark.Count(lit);
            var without = Crosswalks.Without(plan, n => city.Named(n, out _)); if (without != null) for (int i = 0; i < plan.nodes.Count; i++)
            {
                var ends = Enumerable.Range(0, plan.roads.Count).Where(k => plan.roads[k].from == i && (without[k] & Crosswalks.Ends.Start) != 0 || plan.roads[k].to == i && (without[k] & Crosswalks.Ends.End) != 0).ToList(); var e = ends.Count == 0 ? Entity.Null : at(i); if (e == Entity.Null) continue; r.bare += ends.Count;
                if (Onto(city, plan, without, i)) { r.onto++; if (lit(i)) r.ontoLit++; }
                bool ramp = plan.roads.Where((x, k) => (x.from == i || x.to == i) && !ends.Contains(k)).Any(); int seen = 0;
                foreach (var c in EntityManager.GetBuffer<ConnectedEdge>(e, true)) { var on = EntityManager.GetComponentData<Game.Net.Edge>(c.m_Edge); if (on.m_Start != e && on.m_End != e) continue; var made = EntityManager.GetComponentData<Composition>(c.m_Edge); if ((EntityManager.GetComponentData<NetCompositionData>(on.m_Start == e ? made.m_StartNode : made.m_EndNode).m_Flags.m_General & CompositionFlags.General.Crosswalk) != 0) seen++; }
                r.painted += Math.Max(0, seen - (ramp ? 1 : 0));
            }
            if (without != null) Walk(city, plan, r);
            if (rules == null) return r;
            foreach (var m in rules.meetings.Where(m => m.arms.Count > 1))
            {
                var node = Find(city, plan.nodes[m.node].at); var there = node == null ? null : Match(city, plan, m, node); string name = $"node {m.node}"; r.junctions++;
                if (node == null && m.arms.Count == 2 && OnRoad(city, plan, m.node) != null) { r.matched++; continue; } // one road now, so every way through is there
                if (there == null) { r.unmatched.Add(name + (node == null ? " is not there" : $" has {node.ends.Count} roads for {m.arms.Count}")); continue; }
                r.matched++; var e = Definitions.To(node.id); if (OtherMod.Traffic.On && OtherMod.Traffic.Has(EntityManager, "has_connections", e)) r.connected++; if (OtherMod.Manager.On && OtherMod.Manager.Has(EntityManager, "member", e)) r.groups++;
                if (OtherMod.Traffic.On && there.Any(t => OtherMod.Traffic.Has(EntityManager, "has_priorities", t.edge))) r.priorities++;
                var open = Ways(e, there); var all = Ways(e, there, true); int wrong = r.missing.Count + r.extra.Count + r.rare.Count;
                for (int i = 0; i < there.Count; i++) for (int k = 0; k < there.Count; k++)
                {
                    int a = there[i].arm, b = there[k].arm; if (i == k || a < 0 || b < 0) continue; bool may = m.may[a, b], can = open.Contains(Tuple.Create(i, k)); if (may == can) continue;
                    (!may ? r.extra : all.Contains(Tuple.Create(i, k)) ? r.rare : r.missing).Add($"{name}: {m.arms[a].track} > {m.arms[b].track}");
                }
                if (r.missing.Count + r.extra.Count + r.rare.Count > wrong && r.lanes.Count < 4) r.lanes.Add(name + ": " + Lanes(e, there, m));
            }
            Drive(city, plan, rules, r); return r;
        }

        /// <summary>Whether a ramp leads from the road of a diverging diamond onto the highway at this node: the only one with a ramp where every crosswalk goes.</summary>
        private static bool Onto(City city, Drawn plan, Crosswalks.Ends[] without, int node)
        {
            var at = Enumerable.Range(0, plan.roads.Count).Where(k => plan.roads[k].from == node || plan.roads[k].to == node).ToList();
            return at.Any(k => city.Named(plan.roads[k].prefab, out _)?.highway == true) && at.All(k => (without[k] & (plan.roads[k].from == node ? Crosswalks.Ends.Start : Crosswalks.Ends.End)) != 0);
        }

        /// <summary>The roads at the ramps onto the highway.</summary>
        internal List<Entity> AtRamps(Drawn plan)
        {
            var r = new List<Entity>();
            var city = new City(MainThreadSystem.Instance); var without = Crosswalks.Without(plan, n => city.Named(n, out _)); if (without == null) return r;
            for (int i = 0; i < plan.nodes.Count; i++) { var node = Onto(city, plan, without, i) ? Find(city, plan.nodes[i].at) : null; if (node != null) r.AddRange(node.ends.Select(Definitions.To)); }
            return r;
        }

        /// <summary>
        /// Follows the sidewalk on each side of the road from one end of a diverging diamond to the other. Crossing a ramp is allowed there, with or without paint, but not crossing the road:
        /// then both sides would be one, and a gap would not show.
        /// </summary>
        private void Walk(City city, Drawn plan, Seen r)
        {
            var ends = Enumerable.Range(0, plan.nodes.Count).Select(i => new { i, roads = plan.roads.Where(x => x.from == i || x.to == i).ToList() }).Where(x => x.roads.Count == 1 && city.Named(x.roads[0].prefab, out _)?.highway == false).ToList(); r.sides = 2; if (ends.Count != 2) return;
            V from = new V(1e9, 1e9), to = new V(-1e9, -1e9); foreach (var n in plan.nodes) { from = new V(Math.Min(from.x, n.at.x), Math.Min(from.z, n.at.z)); to = new V(Math.Max(to.x, n.at.x), Math.Max(to.z, n.at.z)); }
            var roads = city.Near(from, to).Where(s => s.type.road && !s.type.highway).ToList(); var next = new Dictionary<PathNode, List<PathNode>>();
            Action<PathNode, PathNode> join = (a, b) => { a = a.StripCurvePos(); b = b.StripCurvePos(); if (!next.TryGetValue(a, out var x)) next[a] = x = new List<PathNode>(); x.Add(b); if (!next.TryGetValue(b, out var y)) next[b] = y = new List<PathNode>(); y.Add(a); };
            Action<Entity, Func<Entity, bool>> read = (owner, skip) =>
            {
                if (!EntityManager.HasBuffer<SubLane>(owner)) return;
                foreach (var s in EntityManager.GetBuffer<SubLane>(owner, true)) { var e = s.m_SubLane; if (!EntityManager.HasComponent<Game.Net.PedestrianLane>(e) || !EntityManager.HasComponent<Lane>(e) || skip(e)) continue; var l = EntityManager.GetComponentData<Lane>(e); join(l.m_StartNode, l.m_MiddleNode); join(l.m_MiddleNode, l.m_EndNode); }
            };
            Func<Entity, P> middle = e => { var p = MathUtils.Position(EntityManager.GetComponentData<Curve>(e).m_Bezier, 0.5f); return new P(new V(p.x, p.z), p.y); };
            foreach (var s in roads) read(Definitions.To(s.id), e => false);
            foreach (var id in roads.SelectMany(s => new[] { s.start, s.end }).Distinct().Where(city.Alive))
            {
                var at = city.Node(id).ends.Select(city.Segment).Where(s => s != null && s.type.road).ToList();
                read(Definitions.To(id), e => (EntityManager.GetComponentData<Game.Net.PedestrianLane>(e).m_Flags & PedestrianLaneFlags.Crosswalk) != 0 && !at.OrderBy(s => s.curve.Distance(middle(e).Flat, out _)).First().type.highway);
            }
            // At each end the sidewalks of its road, on the left and on the right of whoever looks along the plan's road.
            Func<int, bool, List<PathNode>> sidewalk = (i, left) =>
            {
                var node = Find(city, plan.nodes[i].at); var road = plan.roads.First(x => x.from == i || x.to == i); var s = node == null ? OnRoad(city, plan, i) : node.ends.Select(city.Segment).FirstOrDefault(x => x != null && x.type.name == road.prefab); var found = new List<PathNode>(); if (s == null || !EntityManager.HasBuffer<SubLane>(Definitions.To(s.id))) return found;
                foreach (var l in EntityManager.GetBuffer<SubLane>(Definitions.To(s.id), true))
                {
                    var e = l.m_SubLane; if (!EntityManager.HasComponent<Game.Net.PedestrianLane>(e) || !EntityManager.HasComponent<Lane>(e) || !EntityManager.HasComponent<EdgeLane>(e)) continue; var p = middle(e).Flat; s.curve.Distance(p, out double t); var way = s.curve.Along(t);
                    if (way.Cross(p - s.curve.At(t).Flat) > 0 == left) found.Add(EntityManager.GetComponentData<Lane>(e).m_MiddleNode.StripCurvePos());
                }
                return found;
            };
            var goal = new HashSet<PathNode>(sidewalk(ends[1].i, true).Concat(sidewalk(ends[1].i, false)));
            foreach (bool left in new[] { true, false })
            {
                var had = new HashSet<PathNode>(sidewalk(ends[0].i, left)); var open = new Queue<PathNode>(had); while (open.Count > 0) if (next.TryGetValue(open.Dequeue(), out var on)) foreach (var o in on) if (had.Add(o)) open.Enqueue(o);
                if (goal.Overlaps(had)) r.walked++;
            }
        }

        /// <summary>The road on which this node of the plan lies when the game made one of the two that met there. Null when there is none, or it does not go the plan's way.</summary>
        private static Segment OnRoad(City city, Drawn plan, int node)
        {
            var at = plan.nodes[node].at; var r = new V(4, 4); Drawn.Road road = plan.roads.FirstOrDefault(x => x.from == node || x.to == node); if (road == null) return null; bool starts = road.from == node; var way = new Curved(road.curve[0], road.curve[1], road.curve[2], road.curve[3]).Along(starts ? 0 : 1);
            foreach (var s in city.Near(at.Flat - r, at.Flat + r))
            {
                if (s.type.name != road.prefab || s.curve.Distance(at.Flat, out double t) > 1.5 || t <= 0.001 || t >= 0.999 || Math.Abs(s.curve.At(t).y - at.y) > 2) continue; var along = s.curve.Along(t); double dot = (along.x * way.x + along.z * way.z) / Math.Max(1e-6, along.Length * way.Length);
                if ((s.type.oneway ? dot : Math.Abs(dot)) > 0.98) return s;
            }
            return null;
        }

        /// <summary>The lanes of a junction in words: from which lane of which road to which other, and what the game calls them.</summary>
        private string Lanes(Entity node, List<There> there, Rules.Meeting m)
        {
            var edges = EntityManager.GetBuffer<ConnectedEdge>(node, true); var r = new List<string>(); Func<PathNode, string> name = p => { var e = Owner(edges, p); int i = there.FindIndex(t => t.edge == e); return (i < 0 ? "?" : there[i].arm < 0 ? $"old {i}" : $"{m.arms[there[i].arm].track} [{i}]") + $" {p.GetLaneIndex()}"; };
            if (EntityManager.HasBuffer<SubLane>(node)) foreach (var s in EntityManager.GetBuffer<SubLane>(node, true))
            {
                if ((s.m_PathMethods & Game.Pathfind.PathMethod.Road) == 0 || !EntityManager.HasComponent<Lane>(s.m_SubLane) || !EntityManager.HasComponent<CarLane>(s.m_SubLane)) continue; var lane = EntityManager.GetComponentData<Lane>(s.m_SubLane); var f = EntityManager.GetComponentData<CarLane>(s.m_SubLane).m_Flags;
                r.Add($"{name(lane.m_StartNode)} > {name(lane.m_EndNode)}{(EntityManager.HasComponent<MasterLane>(s.m_SubLane) ? " all" : "")}{((f & CarLaneFlags.Unsafe) != 0 ? " unsafe" : "")}{((f & CarLaneFlags.Forbidden) != 0 ? " forbidden" : "")}");
            }
            if (OtherMod.Traffic.On && OtherMod.Traffic.Has(EntityManager, "has_connections", node)) r.Add("set in Traffic: " + string.Join(", ", OtherMod.Traffic.Rows(EntityManager, "connections", node).Select(o => { int i = there.FindIndex(t => t.edge == (Entity)OtherMod.Get(o, "edgeEntity")); return $"[{i}] {OtherMod.Get(o, "laneIndex")}"; })));
            return string.Join("; ", r);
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
        /// <param name="rare">Also by lanes that the game calls unsafe. Cars take those too: only the ones it calls forbidden cost them much more (PathUtils, m_ForbiddenCost).</param>
        private HashSet<Tuple<int, int>> Ways(Entity node, List<There> there, bool rare = false)
        {
            var kNot = rare ? CarLaneFlags.Forbidden : CarLaneFlags.Forbidden | CarLaneFlags.Unsafe; var r = new HashSet<Tuple<int, int>>(); var ins = new Dictionary<PathNode, HashSet<int>>(); var outs = new Dictionary<PathNode, HashSet<int>>();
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

        /// <summary>A junction of the city that was driven to, with its node in the plan and how many of its roads one gets to.</summary>
        private static string Stop(Drawn plan, Node node, Segment from, int ways)
        {
            int k = Enumerable.Range(0, plan.nodes.Count).OrderBy(i => (plan.nodes[i].at.Flat - node.at.Flat).Length + Math.Abs(plan.nodes[i].at.y - node.at.y)).First(); double off = (plan.nodes[k].at.Flat - node.at.Flat).Length; V at = node.at.Flat - plan.aim.at;
            return FormattableString.Invariant($"{(off < 2 ? "node " + k : "a node that is not planned")} at {at.x:0},{at.z:0}: from {from.type.name} to {ways} of {node.ends.Count - 1}");
        }

        /// <summary>
        /// Follows the lanes from each end where traffic comes in. From there one has to get to all ends that the plan leads to; which those are is read from the plan's own roads,
        /// so a half diamond is no fault. Nor is it one that nobody can turn round, back on the same highway: at a single point the plan forbids it, at a diamond one can.
        /// </summary>
        private void Drive(City city, Drawn plan, Rules rules, Seen r)
        {
            // The plan: from node to node, whoever may go there.
            int n = plan.nodes.Count; var outs = new List<int>[n]; for (int i = 0; i < n; i++) outs[i] = new List<int>(); var known = plan.roads.Select(x => x.prefab).Distinct().ToDictionary(x => x, x => city.Named(x, out _)); var count = new int[n];
            foreach (var x in plan.roads) { count[x.from]++; count[x.to]++; outs[x.from].Add(x.to); if (known[x.prefab]?.oneway == false) outs[x.to].Add(x.from); }
            var ends = Enumerable.Range(0, n).Where(i => count[i] == 1).ToList(); 
            // Where both directions begin at one node of a two-way road that was there, that node is an end too: a trumpet on such a highway had no way from anywhere to anywhere (29 December 2026).
            Func<int, string> leaves = i => (plan.roads.FirstOrDefault(x => x.from == i) ?? plan.roads.First(x => x.to == i)).track, enters = i => (plan.roads.FirstOrDefault(x => x.to == i) ?? plan.roads.First(x => x.from == i)).track;
            if (rules != null) ends = ends.Concat(rules.meetings.Where(m => m.arms.Any(a => a.road < 0) && (ends.Count == 0 || count[m.node] == 2 && Rules.Back(leaves(m.node), enters(m.node)))).Select(m => m.node)).Distinct().ToList();
            var nodes = ends.ToDictionary(i => i, i => Find(city, plan.nodes[i].at)); var isEnd = new Dictionary<Id, int>(); foreach (var x in nodes) if (x.Value != null) isEnd[x.Value.id] = x.Key;
            // Where the end of the interchange lies on a road that the game made one with the old one, that road is the end.
            var roads = ends.Where(i => nodes[i] == null).Select(i => new { i, s = OnRoad(city, plan, i) }).Where(x => x.s != null).ToDictionary(x => x.i, x => x.s); var isRoad = roads.ToLookup(x => x.Value.id, x => x.Key);
            foreach (int from in ends)
            {
                if (outs[from].Count == 0) continue; var meant = new HashSet<int> { from }; var next = new Queue<int>(meant); while (next.Count > 0) foreach (int k in outs[next.Dequeue()]) if (meant.Add(k)) next.Enqueue(k);
                var to = ends.Where(k => k != from && meant.Contains(k) && !Rules.Back(leaves(from), enters(k)) && plan.roads.Any(x => x.to == k || known[x.prefab]?.oneway == false && x.from == k)).ToList(); r.ways += to.Count; if (nodes[from] == null && !roads.ContainsKey(from)) { r.cut.Add($"end {from} is not there"); continue; }
                var had = new HashSet<Tuple<Id, bool>>(); var walk = new Queue<Tuple<Id, bool>>(); var reached = new HashSet<int>(); var stops = new List<string>(); // a road, and whether it is driven to its end
                if (nodes[from] == null)
                {
                    var s = roads[from]; var x = plan.roads.First(y => y.from == from || y.to == from); var way = new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]).Along(x.from == from ? 0 : 1); if (x.to == from) way = way * -1; s.curve.Distance(plan.nodes[from].at.Flat, out double t); var along = s.curve.Along(t); // into the interchange
                    bool ahead = along.x * way.x + along.z * way.z > 0; if ((ahead || !s.type.oneway) && had.Add(Tuple.Create(s.id, ahead))) walk.Enqueue(Tuple.Create(s.id, ahead));
                }
                else foreach (var id in nodes[from].ends) { var s = city.Segment(id); if (s == null || !plan.roads.Any(x => (x.from == from || x.to == from) && x.prefab == s.type.name)) continue; bool ahead = s.start.Equals(nodes[from].id); if ((ahead || !s.type.oneway) && had.Add(Tuple.Create(id, ahead))) walk.Enqueue(Tuple.Create(id, ahead)); }
                while (walk.Count > 0 && had.Count < 4000)
                {
                    var t = walk.Dequeue(); var s = city.Segment(t.Item1); if (s == null) continue; foreach (int on in isRoad[t.Item1]) if (on != from) reached.Add(on); var node = city.Node(t.Item2 ? s.end : s.start); if (isEnd.TryGetValue(node.id, out int end)) { reached.Add(end); continue; }
                    var there = node.ends.Select(id => new There { edge = Definitions.To(id) }).ToList(); int i = there.FindIndex(x => x.edge == Definitions.To(t.Item1));
                    var ways = Ways(Definitions.To(node.id), there, true).Where(w => w.Item1 == i && w.Item2 != i).ToList(); if (ways.Count < node.ends.Count - 1) stops.Add(Stop(plan, node, s, ways.Count));
                    foreach (var w in ways) { var o = city.Segment(node.ends[w.Item2]); if (o == null) continue; var go = Tuple.Create(o.id, o.start.Equals(node.id)); if (had.Add(go)) walk.Enqueue(go); }
                }
                r.driven += to.Count(reached.Contains); if (to.Any(k => !reached.Contains(k))) foreach (string x in stops) if (r.stops.Count < 40 && !r.stops.Contains(x)) r.stops.Add(x); foreach (int k in to) if (!reached.Contains(k)) r.cut.Add($"{plan.roads.First(x => x.from == from || x.to == from).track} > {plan.roads.First(x => x.from == k || x.to == k).track}");
            }
        }
    }

    public partial class CleanSystem
    {
        internal string Name => m_SaveName;
        internal int Found => m_Open.Count;
        /// <summary>While a test runs the question is asked without the game's window.</summary>
        partial void Silent(ref bool silent) => silent = TestSystem.Running;
        /// <summary>The answer in place of the window's button.</summary>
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
