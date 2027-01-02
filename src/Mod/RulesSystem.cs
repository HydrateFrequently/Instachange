using System;
using System.Collections.Generic;
using System.Linq;
using Game;
using Game.Common;
using Game.Net;
using Game.Pathfind;
using Game.Prefabs;
using RampSolver;
using Unity.Entities;
using Unity.Mathematics;
using CarLane = Game.Net.CarLane;
using Edge = Game.Net.Edge;
using SubLane = Game.Net.SubLane;

namespace Instachange
{
    /// <summary>
    /// Gives an interchange that was just built its traffic rules (see Rules): the game's own traffic lights, in the Traffic mod who goes where and first,
    /// and in Traffic Manager the phases and speed limits. It runs for some frames after building, also when the player has put the tool away.
    /// </summary>
    public partial class RulesSystem : GameSystemBase
    {
        /// <summary>Frames after building until the junctions are there, then until the lights have changed them, then between looks for new traffic lights, and how often to look.</summary>
        private const int kBuilt = 3, kSettled = 4, kAgain = 10, kLooks = 12;

        private sealed class Built
        {
            public Drawn plan; public Rules rules; public bool realistic, tidy; public int city, step, wait = kBuilt, looks; public List<int> open;
            /// <summary>For roads that were there before: what somebody set stays, and at the end this hears how many junctions got rules, had some, and could not be read.</summary>
            public Action<int, int, int> told; public int kept, missed; public readonly HashSet<int> done = new HashSet<int>();
        }
        private readonly List<Built> m_Jobs = new List<Built>();

        internal void Add(Drawn plan, Rules rules, bool realistic, bool tidy) => m_Jobs.Add(new Built { plan = plan, rules = rules, realistic = realistic, tidy = tidy, city = MainThreadSystem.Number });

        /// <summary>The interchange is taken back: whatever is still to be set for it comes to nothing.</summary>
        internal void Drop(Drawn plan) => m_Jobs.RemoveAll(j => j.plan == plan);

        /// <summary>Gives rules to an interchange that is in the city already. Junctions where somebody has set any stay as they are.</summary>
        internal void Clean(Drawn plan, Rules rules, bool realistic, bool tidy, Action<int, int, int> told) => m_Jobs.Add(new Built { plan = plan, rules = rules, realistic = realistic, tidy = tidy, told = told, wait = 0, city = MainThreadSystem.Number });

        protected override void OnUpdate()
        {
            if (m_Jobs.Count == 0) return; m_Jobs.RemoveAll(j => j.city != MainThreadSystem.Number); if (!MainThreadSystem.InCity) return;
            foreach (var j in m_Jobs.ToList())
            {
                if (--j.wait > 0) continue;
                bool over; try { over = Step(j); } catch (Exception e) { Mod.log.Error(e, "traffic rules"); over = true; }
                if (over) { m_Jobs.Remove(j); j.told?.Invoke(j.done.Count, j.kept, j.missed); }
            }
        }

        /// <summary>True when nothing is left to do.</summary>
        private bool Step(Built j)
        {
            var city = new City(MainThreadSystem.Instance);
            switch (j.step++)
            {
                case 0: if (j.told != null) Leave(j, city); Lights(j, city); if (j.told != null && j.tidy && !OtherMod.Traffic.On) Ban(j, city); j.wait = kSettled; return !j.realistic && !j.tidy;
                case 1:
                    if (OtherMod.Traffic.On) try { Lanes(j, city); } catch (Exception e) { OtherMod.Traffic.Fail(e); }
                    j.wait = kAgain; j.open = j.rules.meetings.Where(m => m.phases != null).Select(m => m.node).ToList(); return !j.realistic || !OtherMod.Manager.On;
                default:
                    // Traffic Manager's lights need those of the game first, which come some frames later.
                    try { if (j.step == 3) Speeds(j, city); if (j.tidy) Phases(j, city); else j.open.Clear(); } catch (Exception e) { OtherMod.Manager.Fail(e); return true; }
                    j.wait = kAgain; return j.open.Count == 0 || ++j.looks >= kLooks;
            }
        }

        private void Renew(Entity e) => EntityManager.AddComponent<Updated>(e);
        /// <summary>
        /// With the nodes at the other ends of the roads. Where two roads go on in one line the game has no lanes in the node: it joins the roads' own lanes there, and does that only for nodes
        /// that are marked (LaneReferencesSystem, FixSkippedLanesJob). Without the mark a road made anew leads nowhere at its other end.
        /// </summary>
        private void Renew(Entity node, IEnumerable<Entity> edges)
        {
            Renew(node); foreach (var e in edges.ToList()) { Renew(e); if (!EntityManager.HasComponent<Edge>(e)) continue; var ends = EntityManager.GetComponentData<Edge>(e); Renew(ends.m_Start); Renew(ends.m_End); }
        }

        // ---- where the plan's roads are now ----

        /// <summary>A road at a junction of the city, with the arm of the plan that it is. arm: -1 for one that was there before.</summary>
        private sealed class There { public Entity edge; public bool end; public int arm; public Curved curve; }

        /// <summary>
        /// The junction that was planned here. The game puts a node in the middle of what meets there (NodeAlignSystem), so it can lie beside the planned place: 2.1 m where ramps join an XL Road Divided,
        /// seen on 26 December 2026. Planned nodes are farther apart than kAside.
        /// </summary>
        private static Node Find(City city, P at)
        {
            var r = new V(20, 20); var node = city.Near(at.Flat - r, at.Flat + r).SelectMany(s => new[] { s.start, s.end }).Distinct().Where(city.Alive).Select(city.Node).OrderBy(n => (n.at.Flat - at.Flat).Length + Math.Abs(n.at.y - at.y)).FirstOrDefault();
            return node == null || (node.at.Flat - at.Flat).Length > kAside || Math.Abs(node.at.y - at.y) > 2 ? null : node;
        }
        private const double kAside = 4;

        /// <summary>The roads at a node, each with its arm, or null when they are not those of the plan: then the junction is left as the game made it.</summary>
        private static List<There> Match(City city, Drawn plan, Rules.Meeting m, Node node)
        {
            const double kFar = 25, kOff = 6; var r = new List<There>(); var free = new List<Tuple<double, There, int>>();
            foreach (var id in node.ends)
            {
                var s = city.Segment(id); if (s == null) return null; if (!s.type.road && !s.track) continue; bool end = s.end.Equals(node.id); var t = new There { edge = Definitions.To(id), end = end, arm = -1, curve = s.curve }; r.Add(t); double l = s.curve.Length;
                for (int i = 0; i < m.arms.Count; i++)
                {
                    var a = m.arms[i]; if (a.road < 0) continue; var road = plan.roads[a.road]; if (road.prefab != s.type.name || s.type.oneway && a.starts == end) continue;
                    var c = new Curved(road.curve[0], road.curve[1], road.curve[2], road.curve[3]); double k = c.Length, far = Math.Min(kFar, Math.Min(l, k)); if (far < 1) continue;
                    double off = (s.curve.At(end ? 1 - far / l : far / l).Flat - c.At(a.starts ? far / k : 1 - far / k).Flat).Length; if (off < kOff) free.Add(Tuple.Create(off, t, i));
                }
            }
            foreach (var f in free.OrderBy(f => f.Item1)) if (f.Item2.arm < 0 && r.All(t => t.arm != f.Item3)) f.Item2.arm = f.Item3;
            if (Enumerable.Range(0, m.arms.Count).Any(i => m.arms[i].road >= 0 && r.All(t => t.arm != i))) return null; return m.arms.All(a => a.road >= 0) && r.Any(t => t.arm < 0) ? null : r;
        }

        // ---- what is there already ----

        private const CompositionFlags.Side kBans = CompositionFlags.Side.ForbidLeftTurn | CompositionFlags.Side.ForbidRightTurn | CompositionFlags.Side.ForbidStraight;
        private const CompositionFlags.General kLights = CompositionFlags.General.TrafficLights | CompositionFlags.General.RemoveTrafficLights | CompositionFlags.General.AllWayStop;

        /// <summary>Takes the junctions out where somebody has set rules, in the game or in one of the two mods, and those that have changed since they were looked at.</summary>
        private void Leave(Built j, City city)
        {
            j.rules.meetings.RemoveAll(m =>
            {
                var node = Find(city, j.plan.nodes[m.node].at); var there = node == null ? null : Match(city, j.plan, m, node); if (there == null) { j.missed++; return true; }
                if (!Set(Definitions.To(node.id), there, city.Left)) return false; j.kept++; return true;
            });
        }

        private bool Set(Entity node, List<There> there, bool left)
        {
            if (EntityManager.HasComponent<Upgraded>(node) && (EntityManager.GetComponentData<Upgraded>(node).m_Flags.m_General & kLights) != 0) return true;
            foreach (var t in there) if (EntityManager.HasComponent<Upgraded>(t.edge)) { var f = EntityManager.GetComponentData<Upgraded>(t.edge).m_Flags; if (((t.end != left ? f.m_Right : f.m_Left) & kBans) != 0) return true; }
            var mod = OtherMod.Traffic; if (mod.On) try { if (mod.Has(EntityManager, "has_connections", node) || there.Any(t => mod.Rows(EntityManager, "priorities", t.edge).Any(o => (bool)OtherMod.Get(o, "isEnd") == t.end))) return true; } catch (Exception e) { mod.Fail(e); }
            return OtherMod.Manager.On && OtherMod.Manager.Has(EntityManager, "member", node);
        }

        /// <summary>Forbids the turns that are not meant with the game's own signs, where the Traffic mod is not there to do it lane by lane.</summary>
        private void Ban(Built j, City city)
        {
            foreach (var m in j.rules.meetings.Where(m => m.Junction))
            {
                var node = Find(city, j.plan.nodes[m.node].at); var there = node == null ? null : Match(city, j.plan, m, node); if (there == null) continue; bool any = false;
                foreach (var t in there)
                {
                    if (t.arm < 0) continue; var a = m.arms[t.arm]; var not = a.starts ? j.rules.banFrom[a.road] : j.rules.banTo[a.road]; var kind = city.Named(j.plan.roads[a.road].prefab, out _); if (not == Rules.Turn.None || kind == null) continue;
                    var ban = (((not & Rules.Turn.Left) != 0 ? CompositionFlags.Side.ForbidLeftTurn : 0) | ((not & Rules.Turn.Right) != 0 ? CompositionFlags.Side.ForbidRightTurn : 0) | ((not & Rules.Turn.Straight) != 0 ? CompositionFlags.Side.ForbidStraight : 0)) & (CompositionFlags.Side)kind.sides; if (ban == 0) continue;
                    var u = EntityManager.HasComponent<Upgraded>(t.edge) ? EntityManager.GetComponentData<Upgraded>(t.edge) : default; if (t.end != city.Left) u.m_Flags.m_Right |= ban; else u.m_Flags.m_Left |= ban;
                    if (EntityManager.HasComponent<Upgraded>(t.edge)) EntityManager.SetComponentData(t.edge, u); else EntityManager.AddComponentData(t.edge, u); any = true;
                }
                if (any) { Renew(Definitions.To(node.id), there.Select(t => t.edge)); j.done.Add(m.node); }
            }
        }

        // ---- the game's traffic lights ----

        /// <summary>Gives traffic lights to the junctions that need them, and takes them from those where the game puts them for nothing.</summary>
        private void Lights(Built j, City city)
        {
            Rules.Lamps(j.plan, j.rules, j.realistic, j.tidy, OtherMod.Traffic.On, out var lit, out var dark); int set = 0;
            foreach (int i in lit.Concat(dark).Distinct())
            {
                var node = Find(city, j.plan.nodes[i].at); if (node == null) continue; var e = Definitions.To(node.id);
                var u = EntityManager.HasComponent<Upgraded>(e) ? EntityManager.GetComponentData<Upgraded>(e) : default; u.m_Flags.m_General |= dark.Contains(i) ? CompositionFlags.General.RemoveTrafficLights : CompositionFlags.General.TrafficLights;
                if (EntityManager.HasComponent<Upgraded>(e)) EntityManager.SetComponentData(e, u); else EntityManager.AddComponentData(e, u);
                Renew(e, node.ends.Select(Definitions.To)); set++; j.done.Add(i);
            }
            int all = lit.Concat(dark).Distinct().Count(); if (set < all) Mod.log.Warn($"Traffic lights: {set} of {all} junctions set");
        }

        // ---- the Traffic mod ----

        private sealed class Ends { public List<int> comes = new List<int>(), goes = new List<int>(); public NetCompositionLane[] lanes; }

        /// <summary>The lanes for cars of a road at a node, from the left as the driver sees them, as numbers of its own lanes. Null when one lane serves both directions.</summary>
        private Ends Read(There t)
        {
            var r = new Ends(); var made = EntityManager.GetComponentData<Composition>(t.edge).m_Edge; r.lanes = EntityManager.GetBuffer<NetCompositionLane>(made, true).AsNativeArray().ToArray();
            for (int i = 0; i < r.lanes.Length; i++)
            {
                var f = r.lanes[i].m_Flags; if ((f & LaneFlags.Road) == 0 || (f & (LaneFlags.Master | LaneFlags.BicyclesOnly)) != 0) continue; if ((f & LaneFlags.Twoway) != 0) return null;
                bool along = (f & LaneFlags.Invert) == 0; (along == t.end ? r.comes : r.goes).Add(i);
            }
            // Places across a road are counted to the right of its line. Whoever drives against the line sees them the other way round.
            Func<int, float> x = i => r.lanes[i].m_Position.x; r.comes = r.comes.OrderBy(i => t.end ? x(i) : -x(i)).ToList(); r.goes = r.goes.OrderBy(i => t.end ? -x(i) : x(i)).ToList(); return r;
        }

        private void Lanes(Built j, City city)
        {
            int tidied = 0, signed = 0, skipped = 0;
            foreach (var m in j.rules.meetings)
            {
                bool tidy = j.tidy && m.Junction, sign = j.realistic && m.gives.Any(g => g != Rules.Way.None); if (!tidy && !sign) continue;
                var node = Find(city, j.plan.nodes[m.node].at); var there = node == null ? null : Match(city, j.plan, m, node); var ends = there?.Select(Read).ToList(); if (ends == null || ends.Any(e => e == null)) { skipped++; if (node != null && j.told == null) Renew(Definitions.To(node.id), node.ends.Select(Definitions.To)); continue; } // the preview may have marked its lanes
                var at = Definitions.To(node.id); bool done = false;
                if (tidy && Connect(at, j.rules.flow, m, there, ends)) { tidied++; done = true; Unban(there, city.Left); }
                if (sign && !EntityManager.HasComponent<TrafficLights>(at)) { Sign(m, there, ends); signed++; done = true; }
                if (done) { Renew(at, there.Select(t => t.edge)); j.done.Add(m.node); }
            }
            Mod.log.Info($"Traffic: lanes at {tidied} junctions, right of way at {signed}{(skipped > 0 ? $", {skipped} are not as planned and stay as the game made them" : "")}{(tidied + signed + skipped == 0 && !j.rules.meetings.Any(m => m.Needs) ? ", none needed: no two-way road meets a ramp here, and no lane ends where ramps join" : "")}");
        }

        /// <summary>The road that one end of a lane in a junction lies on.</summary>
        private static Entity Owner(DynamicBuffer<ConnectedEdge> edges, PathNode end) { foreach (var e in edges) if (end.OwnerEquals(new PathNode(e.m_Edge, 0))) return e.m_Edge; return Entity.Null; }

        private sealed class Raw { public int from, fromLane, to, toLane; public PathMethod method; public bool rare; public Game.Net.CarLaneFlags turn; public Entity lane; }

        private const uint kMostLane = 0xff;

        /// <summary>Where each lane should lead: the game's own connections, without those that are not meant. Null when they are right already. raw: those of the game, kept: what stays in any case, both for Connect. The preview goes by this too.</summary>
        private List<Rules.Link> Meant(Entity node, Flow flow, Rules.Meeting m, List<There> there, List<Ends> ends, out List<Raw> raw, out List<Raw> kept)
        {
            const PathMethod kBoth = PathMethod.Road | PathMethod.Track; var edges = EntityManager.GetBuffer<ConnectedEdge>(node, true); raw = new List<Raw>(); kept = new List<Raw>(); var banned = new List<Raw>(); var all = raw;
            foreach (var s in EntityManager.GetBuffer<SubLane>(node, true))
            {
                if ((s.m_PathMethods & kBoth) == 0 || EntityManager.HasComponent<MasterLane>(s.m_SubLane) || !EntityManager.HasComponent<Lane>(s.m_SubLane)) continue; var lane = EntityManager.GetComponentData<Lane>(s.m_SubLane);
                Entity a = Owner(edges, lane.m_StartNode), b = lane.m_StartNode.OwnerEquals(lane.m_EndNode) ? a : Owner(edges, lane.m_EndNode); int i = there.FindIndex(t => t.edge == a), k = there.FindIndex(t => t.edge == b); if (i < 0 || k < 0) continue;
                var car = EntityManager.HasComponent<CarLane>(s.m_SubLane) ? EntityManager.GetComponentData<CarLane>(s.m_SubLane).m_Flags : default;
                bool shut = (car & Game.Net.CarLaneFlags.Forbidden) != 0; (shut ? banned : raw).Add(new Raw { from = i, fromLane = (int)(lane.m_StartNode.GetLaneIndex() & kMostLane), to = k, toLane = (int)(lane.m_EndNode.GetLaneIndex() & kMostLane), method = s.m_PathMethods, rare = !shut && (car & Game.Net.CarLaneFlags.Unsafe) != 0, turn = car & kTurns, lane = s.m_SubLane });
            }
            var arms = there.Select((t, i) => t.arm >= 0 ? m.arms[t.arm] : new Rules.Arm { road = -1, starts = !t.end, way = t.curve.Along(t.end ? 1 : 0) * (t.end ? -1 : 1), lean = Rules.Lean(t.curve, !t.end), comes = ends[i].comes.Count > 0, goes = ends[i].goes.Count > 0 }).ToList();
            int old = m.arms.FindIndex(a => a.road < 0); Func<int, int, bool> may = (a, b) => a != b && (there[a].arm < 0 && there[b].arm < 0 || m.may[there[a].arm < 0 ? old : there[a].arm, there[b].arm < 0 ? old : there[b].arm]);
            // A sign shuts a whole side of a road. A way that is meant and has no other lane is opened here, and Unban takes the sign away.
            var opened = banned.Where(r => may(r.from, r.to) && !all.Any(o => o.from == r.from && o.to == r.to)).ToList(); raw.AddRange(opened);
            var links = new List<Rules.Link>();
            foreach (var r in raw)
            {
                int a = ends[r.from].comes.IndexOf(r.fromLane), b = ends[r.to].goes.IndexOf(r.toLane);
                if ((r.method & PathMethod.Road) != 0 && a >= 0 && b >= 0) links.Add(new Rules.Link(r.from, a, r.to, b, r.rare));
                if ((r.method & PathMethod.Road) == 0 || a < 0 || b < 0) kept.Add(r); else if ((r.method & PathMethod.Track) != 0) kept.Add(new Raw { from = r.from, fromLane = r.fromLane, to = r.to, toLane = r.toLane, method = PathMethod.Track }); // trams go where they went
            }
            var tidy = Rules.Tidy(links, arms, may, ends.Select(e => e.comes.Count).ToArray(), ends.Select(e => e.goes.Count).ToArray());
            Func<int, bool> known = i => there[i].arm >= 0; var sorted = Flow.Sort(tidy ?? links, arms, ends.Select(e => e.comes.Count).ToArray(), ends.Select(e => e.goes.Count).ToArray(), there.Select((t, i) => known(i) && flow.Apart(m, t.arm)).ToArray(), there.Select((t, i) => known(i) ? flow.Kept(m, t.arm) : 0).ToArray(), m.left);
            tidy = sorted ?? tidy; return tidy ?? (opened.Count == 0 ? null : links);
        }

        /// <summary>Sets where each lane leads. False when they are right already.</summary>
        private bool Connect(Entity node, Flow flow, Rules.Meeting m, List<There> there, List<Ends> ends)
        {
            var tidy = Meant(node, flow, m, there, ends, out var raw, out var kept); if (tidy == null) return false;
            foreach (var l in tidy)
            {
                int a = ends[l.from].comes[l.lane], b = ends[l.to].goes[l.into]; var same = kept.FirstOrDefault(r => r.from == l.from && r.fromLane == a && r.to == l.to && r.toLane == b); var was = raw.FirstOrDefault(r => r.from == l.from && r.fromLane == a && r.to == l.to && r.toLane == b && (r.method & PathMethod.Road) != 0);
                if (same != null) { same.method = was?.method ?? same.method | PathMethod.Road; same.rare = l.rare; } else kept.Add(new Raw { from = l.from, fromLane = a, to = l.to, toLane = b, method = was?.method ?? PathMethod.Road, rare = l.rare });
            }
            // As that mod keeps them itself: one entity for each lane that comes, with all its ways on.
            var mod = OtherMod.Traffic; foreach (object o in mod.Rows(EntityManager, "connections", node)) { var e = (Entity)OtherMod.Get(o, "modifiedConnections"); if (e != Entity.Null && EntityManager.Exists(e)) EntityManager.AddComponent<Deleted>(e); }
            Func<int, int, float3> place = (i, l) => { var p = ends[i].lanes[l].m_Position; return there[i].end ? p : new float3(-p.x, p.y, p.z); }; Func<int, int, int2> group = (i, l) => new int2(ends[i].lanes[l].m_Carriageway, ends[i].lanes[l].m_Group);
            var fake = new PrefabRef((Entity)mod.Static("defaults", "FakePrefabRef")); var rows = new List<object>();
            foreach (var g in kept.GroupBy(r => Tuple.Create(r.from, r.fromLane)).OrderBy(g => there[g.Key.Item1].edge).ThenBy(g => g.Key.Item2))
            {
                int i = g.Key.Item1, l = g.Key.Item2; var e = EntityManager.CreateEntity(); mod.Put(EntityManager, "owner", e, mod.New("owner", "entity", node)); EntityManager.AddComponentData(e, fake);
                mod.PutRows(EntityManager, "generated", e, g.OrderBy(r => there[r.to].edge).ThenBy(r => r.toLane).Select(r => mod.New("generated", "sourceEntity", there[i].edge, "targetEntity", there[r.to].edge, "laneIndexMap", new int2(l, r.toLane), "carriagewayAndGroupIndexMap", new int4(group(i, l), group(r.to, r.toLane)), "lanePositionMap", new float3x2(place(i, l), place(r.to, r.toLane)), "method", r.method, "isUnsafe", r.rare)).ToList());
                rows.Add(mod.New("connections", "laneIndex", l, "carriagewayAndGroup", group(i, l), "lanePosition", place(i, l), "edgeEntity", there[i].edge, "modifiedConnections", e));
            }
            mod.PutRows(EntityManager, "connections", node, rows); mod.Mark(EntityManager, "has_connections", node); return true;
        }

        private const Game.Net.CarLaneFlags kBends = Game.Net.CarLaneFlags.UTurnLeft | Game.Net.CarLaneFlags.TurnLeft | Game.Net.CarLaneFlags.GentleTurnLeft | Game.Net.CarLaneFlags.UTurnRight | Game.Net.CarLaneFlags.TurnRight | Game.Net.CarLaneFlags.GentleTurnRight;
        private const Game.Net.CarLaneFlags kTurns = kBends | Game.Net.CarLaneFlags.Forward, kGives = Game.Net.CarLaneFlags.Yield | Game.Net.CarLaneFlags.Stop | Game.Net.CarLaneFlags.RightOfWay;

        /// <summary>
        /// The arrows, signs and lines on the roads of the preview, as they are once the Traffic mod has its connections after Build. Only marks on lanes of the preview: which lane leads where isn't touched, and Build works
        /// it all out again. joints: the nodes of the preview. Between LaneOverlapSystem, which gives lanes these marks, and SecondaryObjectSystem, which draws by them.
        /// </summary>
        internal void Mark(Drawn plan, Rules rules, bool realistic, bool tidy, City city, List<KeyValuePair<Id, P>> joints)
        {
            foreach (var m in rules.meetings)
            {
                bool turns = tidy && m.Junction, sign = realistic && m.gives.Any(g => g != Rules.Way.None); if (!turns && !sign) continue; P at = plan.nodes[m.node].at;
                var near = Near(joints, city, at); if (near == null) continue; var there = Match(city, plan, m, city.Node(near.Value)); var ends = there?.Select(Read).ToList(); if (ends == null || ends.Any(e => e == null)) continue; var node = Definitions.To(near.Value); sign &= !EntityManager.HasComponent<TrafficLights>(node);
                List<Raw> raw = null; var links = turns ? Meant(node, rules.flow, m, there, ends, out raw, out _) : null; if (links == null && !sign) continue;
                for (int i = 0; i < there.Count; i++)
                {
                    var gives = !sign || there[i].arm < 0 ? Rules.Way.None : m.gives[there[i].arm]; if (links == null && gives == Rules.Way.None) continue; int from = i; var go = new Dictionary<int, Game.Net.CarLaneFlags>();
                    // Ways that traffic takes only when it has to get no arrow from the game either.
                    if (links != null) for (int a = 0; a < ends[i].comes.Count; a++) { int lane = a; go[ends[i].comes[a]] = links.Where(l => l.from == from && l.lane == lane && !l.rare).Aggregate(default(Game.Net.CarLaneFlags), (f, l) => f | raw.Where(r => r.from == from && r.to == l.to).OrderBy(r => r.rare).Select(r => r.turn).FirstOrDefault()); }
                    // Where no lane turns there are no arrows.
                    bool bends = go.Values.Any(f => (f & kBends) != 0); var subs = EntityManager.GetBuffer<SubLane>(there[i].edge, true).AsNativeArray().ToArray();
                    foreach (var s in subs)
                    {
                        var e = s.m_SubLane; if (!EntityManager.HasComponent<CarLane>(e) || !EntityManager.HasComponent<EdgeLane>(e) || !EntityManager.HasComponent<Lane>(e) || EntityManager.HasComponent<MasterLane>(e) || EntityManager.HasComponent<Game.Net.SecondaryLane>(e)) continue;
                        if (EntityManager.GetComponentData<EdgeLane>(e).m_EdgeDelta.y != (there[i].end ? 1f : 0f)) continue; int index = (int)(EntityManager.GetComponentData<Lane>(e).m_EndNode.GetLaneIndex() & kMostLane); if (!ends[i].comes.Contains(index)) continue;
                        var c = EntityManager.GetComponentData<CarLane>(e); var was = c.m_Flags; if (links != null) c.m_Flags = c.m_Flags & ~kTurns | (bends ? go[index] : default); c.m_Flags = Given(c.m_Flags, gives); if (c.m_Flags != was) EntityManager.SetComponentData(e, c);
                    }
                    if (gives == Rules.Way.None) continue; var edges = EntityManager.GetBuffer<ConnectedEdge>(node, true); var over = new List<Entity>();
                    foreach (var s in EntityManager.GetBuffer<SubLane>(node, true)) if (EntityManager.HasComponent<CarLane>(s.m_SubLane) && EntityManager.HasComponent<Lane>(s.m_SubLane) && Owner(edges, EntityManager.GetComponentData<Lane>(s.m_SubLane).m_StartNode) == there[i].edge) over.Add(s.m_SubLane);
                    foreach (var e in over) { var c = EntityManager.GetComponentData<CarLane>(e); if ((c.m_Flags & Game.Net.CarLaneFlags.Unsafe) != 0) continue; c.m_Flags = Given(c.m_Flags, gives); EntityManager.SetComponentData(e, c); }
                }
                if (links != null) Without(node, raw.Where(r => { int a = ends[r.from].comes.IndexOf(r.fromLane), b = ends[r.to].goes.IndexOf(r.toLane); return (r.method & PathMethod.Road) != 0 && (r.method & PathMethod.Track) == 0 && a >= 0 && b >= 0 && !links.Any(l => l.from == r.from && l.lane == a && l.to == r.to && l.into == b); }).Select(r => r.lane)); // last, so that these lanes have their marks when the lines on the road are made by them
            }
        }

        /// <summary>The lanes of joints of the preview as they were, until Whole.</summary>
        private readonly List<KeyValuePair<Entity, SubLane[]>> m_Short = new List<KeyValuePair<Entity, SubLane[]>>();
        /// <summary>
        /// Signs and lights stand by the lanes in a joint too: a street sign where one turns into the street, for one. The ways that the Traffic mod takes out after Build have none then, so they are out of the list of the joint while
        /// SecondaryObjectSystem makes them, and back in it right afterwards. The lanes themselves are not touched. Each leaves an empty place: a lane of a group knows its main lane by the place in this list (SlaveLane.m_MasterIndex), so none may move up.
        /// </summary>
        private void Without(Entity node, IEnumerable<Entity> which)
        {
            var gone = new HashSet<Entity>(which); if (gone.Count == 0) return; var lanes = EntityManager.GetBuffer<SubLane>(node); m_Short.Add(new KeyValuePair<Entity, SubLane[]>(node, lanes.AsNativeArray().ToArray()));
            for (int i = 0; i < lanes.Length; i++) if (gone.Contains(lanes[i].m_SubLane)) lanes[i] = default;
        }
        /// <summary>All joints have all their lanes again.</summary>
        internal void Whole()
        {
            if (m_Short.Count == 0) return;
            try { foreach (var x in m_Short) if (EntityManager.Exists(x.Key) && EntityManager.HasBuffer<SubLane>(x.Key)) { var lanes = EntityManager.GetBuffer<SubLane>(x.Key); lanes.Clear(); foreach (var l in x.Value) lanes.Add(l); } } finally { m_Short.Clear(); }
        }

        private static Game.Net.CarLaneFlags Given(Game.Net.CarLaneFlags f, Rules.Way way) => way == Rules.Way.None ? f : f & ~kGives | (way == Rules.Way.Yield ? Game.Net.CarLaneFlags.Yield : way == Rules.Way.Stop ? Game.Net.CarLaneFlags.Stop : Game.Net.CarLaneFlags.RightOfWay);

        /// <summary>That mod does not go with the game's forbidden turns, and its connections say the same and more.</summary>
        private void Unban(List<There> there, bool left)
        {
            foreach (var t in there)
            {
                if (!EntityManager.HasComponent<Upgraded>(t.edge)) continue; var u = EntityManager.GetComponentData<Upgraded>(t.edge); if (t.end != left) u.m_Flags.m_Right &= ~kBans; else u.m_Flags.m_Left &= ~kBans;
                if (u.m_Flags == default) EntityManager.RemoveComponent<Upgraded>(t.edge); else EntityManager.SetComponentData(t.edge, u);
            }
        }

        private void Sign(Rules.Meeting m, List<There> there, List<Ends> ends)
        {
            var mod = OtherMod.Traffic;
            for (int i = 0; i < there.Count; i++)
            {
                var t = there[i]; var gives = t.arm < 0 ? Rules.Way.None : m.gives[t.arm]; if (gives == Rules.Way.None || ends[i].comes.Count == 0) continue;
                var rows = mod.Rows(EntityManager, "priorities", t.edge).Where(o => (bool)OtherMod.Get(o, "isEnd") != t.end).ToList(); // those of its other end stay
                foreach (int l in ends[i].comes) { var c = ends[i].lanes[l]; rows.Add(mod.New("priorities", "laneIndex", new int3(c.m_Index, c.m_Group, c.m_Carriageway), "priority", (int)gives, "isEnd", t.end)); }
                mod.PutRows(EntityManager, "priorities", t.edge, rows); mod.Mark(EntityManager, "has_priorities", t.edge);
            }
        }

        // ---- Traffic Manager ----

        /// <summary>From the game's own number for a speed to the one on its signs: cars are twice as fast as those say.</summary>
        private const float kShown = 1.8f;

        /// <summary>The roads with bends that need a lower speed than their type has, each with that speed.</summary>
        private static Dictionary<Entity, int> Slow(Drawn plan, Rules rules, City city, Func<P, Node> find)
        {
            var slow = new Dictionary<Entity, int>();
            foreach (var m in rules.meetings)
            {
                if (!m.arms.Any(a => a.road >= 0 && rules.speeds[a.road] > 0)) continue; var node = find(plan.nodes[m.node].at); var there = node == null ? null : Match(city, plan, m, node); if (there == null) continue;
                foreach (var t in there) { int v = t.arm < 0 || m.arms[t.arm].road < 0 ? 0 : rules.speeds[m.arms[t.arm].road]; if (v > 0) slow[t.edge] = slow.TryGetValue(t.edge, out int was) ? Math.Min(was, v) : v; }
            }
            return slow;
        }

        /// <summary>The game's own number for the speed on this type of road, whatever its lanes have now. -1 when it can't be read.</summary>
        private float Usual(Entity edge)
        {
            if (!EntityManager.HasComponent<Composition>(edge)) return -1; var c = EntityManager.GetComponentData<Composition>(edge).m_Edge; return c != Entity.Null && EntityManager.HasComponent<RoadComposition>(c) ? EntityManager.GetComponentData<RoadComposition>(c).m_SpeedLimit : -1;
        }

        private void Limit(Entity lane, int speed) { var c = EntityManager.GetComponentData<CarLane>(lane); c.m_DefaultSpeedLimit = speed / kShown; EntityManager.SetComponentData(lane, c); }

        /// <summary>
        /// The lower speeds on the lanes of the preview, so that the signs and the numbers painted on the road are those that Speeds makes after Build. joints as in Mark, and at the same moment.
        /// </summary>
        internal void MarkSpeeds(Drawn plan, Rules rules, City city, List<KeyValuePair<Id, P>> joints)
        {
            foreach (var x in Slow(plan, rules, city, at => { var id = Near(joints, city, at); return id == null ? null : city.Node(id.Value); }))
            {
                float usual = Usual(x.Key); if (!EntityManager.HasBuffer<SubLane>(x.Key) || !Rules.Slower(x.Value, usual * kShown)) continue;
                foreach (var s in EntityManager.GetBuffer<SubLane>(x.Key, true).AsNativeArray().ToArray()) if (EntityManager.HasComponent<CarLane>(s.m_SubLane)) Limit(s.m_SubLane, x.Value);
            }
        }

        /// <summary>The joint of the preview at this place of the plan.</summary>
        private static Id? Near(List<KeyValuePair<Id, P>> joints, City city, P at)
        {
            var near = joints.Where(n => (n.Value.Flat - at.Flat).Length <= kAside && Math.Abs(n.Value.y - at.y) <= 2 && city.Alive(n.Key)).OrderBy(n => (n.Value.Flat - at.Flat).Length).Select(n => n.Key).ToList(); return near.Count == 0 ? (Id?)null : near[0];
        }

        private void Speeds(Built j, City city)
        {
            var slow = Slow(j.plan, j.rules, city, at => Find(city, at)); int set = 0; var signs = new HashSet<Entity>();
            foreach (var x in slow)
            {
                float usual = Usual(x.Key);
                if (!EntityManager.HasBuffer<SubLane>(x.Key)) continue; bool any = false; var lanes = EntityManager.GetBuffer<SubLane>(x.Key, true).AsNativeArray().ToArray();
                foreach (var s in lanes)
                {
                    var e = s.m_SubLane; if (!EntityManager.HasComponent<CarLane>(e)) continue; bool has = OtherMod.Manager.Has(EntityManager, "speed", e);
                    // A lane can still have the lower speed from the preview. So it is measured by the road's type, unless somebody has set a speed.
                    float limit = has || usual < 0 ? EntityManager.GetComponentData<CarLane>(e).m_DefaultSpeedLimit : usual; if (j.told != null && has || !Rules.Slower(x.Value, limit * kShown)) continue;
                    OtherMod.Manager.Put(EntityManager, "speed", e, OtherMod.Manager.New("speed", "m_SpeedLimit", x.Value / kShown)); Limit(e, x.Value);
                    // Only for those who look for a way. Updated on a lane alone took its turns, give way and traffic lights from it: LaneOverlapSystem works them out from the lanes of the joint, and sees only those that are Updated too.
                    if (!EntityManager.HasComponent<PathfindUpdated>(e)) EntityManager.AddComponent<PathfindUpdated>(e); any = true;
                }
                if (!any) continue; set++; signs.Add(x.Key); if (EntityManager.HasComponent<Edge>(x.Key)) { var ends = EntityManager.GetComponentData<Edge>(x.Key); signs.Add(ends.m_Start); signs.Add(ends.m_End); }
            }
            // The game makes the signs of what has this mark anew and takes the mark away (SecondaryObjectSystem). That mod marks only roads, and signs at the joints would keep the old speed, other than in the preview.
            foreach (var e in signs) if (EntityManager.HasBuffer<Game.Objects.SubObject>(e)) EntityManager.AddComponent<Game.Areas.ChangedDistrict>(e);
            Mod.log.Info($"Traffic Manager: speed limits on {set} pieces of ramps");
        }

        /// <summary>Junctions that share a round of lights are set in one go. When one of them can't be, the others go on their own.</summary>
        private void Phases(Built j, City city)
        {
            var mod = OtherMod.Manager; bool last = j.looks + 1 >= kLooks;
            foreach (var g in j.rules.flow.groups.Where(g => g.members.Any(m => j.open.Contains(m.node))).ToList())
            {
                var ready = new List<Tuple<Rules.Meeting, Entity, List<There>>>(); bool wait = false, whole = true;
                foreach (var m in g.members)
                {
                    if (!j.rules.meetings.Contains(m)) { whole = false; continue; } // left as it is
                    var node = Find(city, j.plan.nodes[m.node].at); var there = node == null ? null : Match(city, j.plan, m, node); if (there == null) { whole = false; continue; }
                    var at = Definitions.To(node.id); if (!EntityManager.HasComponent<TrafficLights>(at)) { wait = true; continue; } if (mod.Has(EntityManager, "member", at)) { whole = false; continue; } // set by the player
                    ready.Add(Tuple.Create(m, at, there));
                }
                if (wait && !last) continue; foreach (var m in g.members) j.open.Remove(m.node); if (ready.Count == 0) continue; j.done.UnionWith(ready.Select(r => r.Item1.node));
                if (whole && !wait) Round(g, ready); else foreach (var r in ready) Round(Flow.Alone(r.Item1), new List<Tuple<Rules.Meeting, Entity, List<There>>> { r });
            }
        }

        /// <summary>One round of lights for one junction or for some that work together.</summary>
        private void Round(Flow.Group g, List<Tuple<Rules.Meeting, Entity, List<There>>> at)
        {
            const int kLinked = 1; var mod = OtherMod.Manager; var group = EntityManager.CreateEntity(); mod.Put(EntityManager, "group", group, mod.New("group"));
            mod.PutRows(EntityManager, "members", group, at.Select(x => mod.New("members", "m_TrafficLightMember", x.Item2)).ToList());
            mod.PutRows(EntityManager, "phases", group, g.stages.Select(s =>
            {
                object o = mod.NewPhase(); OtherMod.Set(o, "m_MinimumDuration", s.least); OtherMod.Set(o, "m_MaximumDuration", s.most); OtherMod.Set(o, "m_TargetDurationMultiplier", s.stretch);
                OtherMod.Set(o, "m_CarLaneOccupiedMultiplier", s.cars); OtherMod.Set(o, "m_PedestrianLaneOccupiedMultiplier", s.walks); if (s.linked) OtherMod.Set(o, "m_Options", kLinked); return o;
            }).ToList());
            for (int k = 0; k < at.Count; k++)
            {
                var phases = g.stages.Select(s => at[k].Item1.phases[s.phase[k]]).ToList(); Func<Func<Rules.Phase, bool>, int> when = f => { int bits = 0; for (int i = 0; i < phases.Count; i++) if (f(phases[i])) bits |= 1 << i; return bits; };
                var rows = at[k].Item3.Select(t =>
                {
                    object o = mod.New("edges", "m_Edge", t.edge); Func<Rules.Turn, int> go = turn => when(p => (p.go[t.arm] & turn) == turn); int all = go(Rules.Turn.Left | Rules.Turn.Right | Rules.Turn.Straight);
                    foreach (string turn in OtherMod.Turns) { int bits = turn == "Straight" ? go(Rules.Turn.Straight) : turn == "Left" ? go(Rules.Turn.Left) : turn == "Right" ? go(Rules.Turn.Right) : all; OtherMod.Set(o, "m_GroupMasks.m_Car.m_" + turn + ".m_GroupMask", bits); OtherMod.Set(o, "m_GroupMasks.m_Track.m_" + turn + ".m_GroupMask", bits); }
                    OtherMod.Set(o, "m_GroupMasks.m_Pedestrian.m_GroupMask", when(p => p.walk[t.arm])); return o;
                }).ToList();
                var node = at[k].Item2; mod.PutRows(EntityManager, "edges", node, rows); mod.PutRows(EntityManager, "lanes", node, new List<object>()); mod.Put(EntityManager, "member", node, mod.New("member", "m_TrafficLightGroup", group)); Renew(node);
            }
            Mod.log.Info($"Traffic Manager: {g.stages.Count} phases for {(at.Count > 1 ? at.Count + " junctions together" : "a junction")}");
        }
    }
}
