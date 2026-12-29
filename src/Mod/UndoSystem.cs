using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.Collections;
using Colossal.Mathematics;
using Game;
using Game.City;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using Game.Zones;
using RampSolver;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Block = Game.Zones.Block;
using Edge = Game.Net.Edge;
using Elevation = Game.Net.Elevation;
using GameNode = Game.Net.Node;

namespace Instachange
{
    /// <summary>
    /// Remembers what each interchange replaced, so that the whole of it can be taken back: the old roads, the land, the zoning and the money. The tool shows and builds the way
    /// back like any other plan. This notes what is needed before, and puts right some frames after what the game does not take along with a road. Only for the city that is open. See docs/game.md, "Undo".
    /// </summary>
    public partial class UndoSystem : GameSystemBase
    {
        /// <summary>How many interchanges can be taken back, and the frames after building until the game has made everything.</summary>
        private const int kMost = 20, kMade = 6;

        /// <summary>A road that was replaced, with what the game keeps of it besides its place.</summary>
        internal sealed class Old
        {
            public Former road; public Entity prefab; public CompositionFlags flags; public SubReplacement[] plants; public bool native; public int seed;
            public Old Piece(Former piece) { var r = (Old)MemberwiseClone(); r.road = piece; return r; }
        }

        internal struct Zoned { public float2 at, way; public ZoneType zone; }

        /// <summary>One interchange that was built.</summary>
        internal sealed class Entry
        {
            public Drawn plan; public int city, paid, zoned, wait = kMade; public bool ready; public V from, to;
            public List<Old> roads;
            /// <summary>The nodes where it meets roads that stayed, those roads, and what was set there.</summary>
            public List<KeyValuePair<Entity, CompositionFlags>> stayed; public HashSet<Entity> signed;
            public List<P> ends;
            /// <summary>The new roads, and where they ran when they were made.</summary>
            public List<Entity> made; public List<Curved> built;
            public List<Zoned> zones;
            /// <summary>What was set there with the Median Controller mod, or null.</summary>
            public MedianKeeper medians;
            public readonly List<Digging.Place> land = new List<Digging.Place>();
        }

        private readonly List<Entry> m_All = new List<Entry>();
        /// <summary>Those that were just taken back: what the game does not do by itself comes some frames later.</summary>
        private readonly List<Entry> m_After = new List<Entry>();
        private EntityQuery m_Temps, m_Blocks;

        protected override void OnCreate()
        {
            base.OnCreate(); m_Temps = GetEntityQuery(ComponentType.ReadOnly<Temp>());
            m_Blocks = GetEntityQuery(ComponentType.ReadOnly<Block>(), ComponentType.ReadOnly<Cell>(), ComponentType.Exclude<Temp>(), ComponentType.Exclude<Deleted>());
        }

        /// <summary>The one that was built last and can be taken back, or null.</summary>
        internal Entry Last { get { var l = m_All.Count == 0 ? null : m_All[m_All.Count - 1]; return l != null && l.ready && l.city == MainThreadSystem.Number ? l : null; } }
        internal void Forget(Entry e) => m_All.Remove(e);

        protected override void OnUpdate()
        {
            if (m_All.Count == 0 && m_After.Count == 0) return; m_All.RemoveAll(e => e.city != MainThreadSystem.Number); m_After.RemoveAll(e => e.city != MainThreadSystem.Number); if (!MainThreadSystem.InCity) return;
            foreach (var e in m_All.Where(e => !e.ready && --e.wait <= 0).ToList()) try { Settle(e); } catch (Exception x) { m_All.Remove(e); Mod.log.Error(x, "undo, what was built"); }
            foreach (var e in m_After.Where(e => --e.wait <= 0).ToList()) { m_After.Remove(e); try { Mend(e); } catch (Exception x) { Mod.log.Error(x, "undo, afterwards"); } }
        }

        // ---- before it is built ----

        /// <summary>Notes everything right before the game builds what it shows. zoned: how many zoned buildings that takes away.</summary>
        internal Entry Note(Drawn plan, City city, int zoned)
        {
            var gone = new HashSet<Id>(plan.remove); var drawn = Changed(gone, out var also); gone.UnionWith(also.Select(e => new Id(e.Index, e.Version)));
            var roads = plan.remove.Select(Definitions.To).Where(EntityManager.HasComponent<Edge>).Concat(also).Select(Of).ToList(); var points = plan.roads.SelectMany(r => r.curve).Concat(roads.SelectMany(r => new[] { r.road.curve.a, r.road.curve.b, r.road.curve.c, r.road.curve.d })).ToList();
            var n = new Entry { plan = plan, city = MainThreadSystem.Number, zoned = zoned, roads = roads, paid = Cost(), from = new V(points.Min(p => p.x) - 80, points.Min(p => p.z) - 80), to = new V(points.Max(p => p.x) + 80, points.Max(p => p.z) + 80) };
            var nodes = plan.nodes.Where(x => x.joins != null && city.Alive(x.joins.Value)).Select(x => city.Node(x.joins.Value)).ToList(); n.ends = nodes.Select(x => x.at).ToList();
            var there = nodes.SelectMany(x => x.ends.Where(e => !gone.Contains(e)).Concat(new[] { x.id })).Distinct().Select(Definitions.To).ToList(); n.stayed = there.Select(e => new KeyValuePair<Entity, CompositionFlags>(e, Flags(e))).ToList(); n.signed = new HashSet<Entity>(there.Where(Signed));
            n.medians = MedianKeeper.Note(World, gone, nodes.Select(x => x.id), city); n.zones = Zones(n); n.made = drawn;
            m_All.Add(n); if (m_All.Count > kMost) m_All.RemoveAt(0); return n;
        }

        /// <summary>
        /// The new roads that the game is about to make. also: roads that the plan leaves alone and the game changes all the same. Where a new road goes on in one line with an old one of
        /// the same type it joins the two: the new one gets longer and the old one goes, or, when that would be too long, their node moves (NodeReductionSystem). Those have to come back too.
        /// </summary>
        private List<Entity> Changed(HashSet<Id> gone, out List<Entity> also)
        {
            const float kMoved = 0.5f; var made = new List<Entity>(); also = new List<Entity>();
            using (var all = m_Temps.ToEntityArray(Allocator.Temp)) foreach (var e in all)
            {
                if (!EntityManager.HasComponent<Edge>(e) || EntityManager.HasComponent<Owner>(e) || EntityManager.HasComponent<Deleted>(e)) continue; var t = EntityManager.GetComponentData<Temp>(e); if ((t.m_Flags & TempFlags.Cancel) != 0) continue; bool goes = (t.m_Flags & TempFlags.Delete) != 0;
                if ((t.m_Flags & TempFlags.Create) != 0 && !goes) { made.Add(e); continue; }
                var was = t.m_Original; if (!Alive(was) || !EntityManager.HasComponent<Edge>(was) || EntityManager.HasComponent<Owner>(was) || gone.Contains(new Id(was.Index, was.Version)) || also.Contains(was)) continue;
                if (!EntityManager.HasComponent<Curve>(e) || !EntityManager.HasComponent<Road>(was) && !EntityManager.HasComponent<TrainTrack>(was) && !EntityManager.HasComponent<TramTrack>(was) && !EntityManager.HasComponent<SubwayTrack>(was)) continue;
                var a = EntityManager.GetComponentData<Curve>(e).m_Bezier; var b = EntityManager.GetComponentData<Curve>(was).m_Bezier; bool moved = math.distance(a.a, b.a) > kMoved || math.distance(a.d, b.d) > kMoved; if (!goes && !moved) continue;
                also.Add(was); if (!goes) made.Add(was); // it stays, and Settle reads where it runs then
            }
            return made;
        }

        /// <summary>What the game takes from the city's money when it builds what it shows now: see ToolApplySystem. It can be less than nothing.</summary>
        private int Cost()
        {
            int r = 0; using (var all = m_Temps.ToComponentDataArray<Temp>(Allocator.Temp)) foreach (var t in all) if ((t.m_Flags & TempFlags.Cancel) == 0) r += t.m_Cost; return r;
        }

        private static P At(float3 p) => new P(new V(p.x, p.z), p.y);
        private bool Alive(Entity e) => e != Entity.Null && EntityManager.Exists(e) && !EntityManager.HasComponent<Deleted>(e) && !EntityManager.HasComponent<Temp>(e);
        private CompositionFlags Flags(Entity e) => EntityManager.HasComponent<Upgraded>(e) ? EntityManager.GetComponentData<Upgraded>(e).m_Flags : default;
        private V Up(Entity e) { if (!EntityManager.HasComponent<Elevation>(e)) return new V(0, 0); var u = EntityManager.GetComponentData<Elevation>(e).m_Elevation; return new V(u.x, u.y); }
        private Curved Curve(Entity e) { var c = EntityManager.GetComponentData<Curve>(e).m_Bezier; return new Curved(At(c.a), At(c.b), At(c.c), At(c.d)); }

        private Old Of(Entity e)
        {
            var ends = EntityManager.GetComponentData<Edge>(e);
            return new Old
            {
                road = new Former { id = new Id(e.Index, e.Version), curve = Curve(e), start = At(EntityManager.GetComponentData<GameNode>(ends.m_Start).m_Position), end = At(EntityManager.GetComponentData<GameNode>(ends.m_End).m_Position), startUp = Up(ends.m_Start), endUp = Up(ends.m_End), up = Up(e) },
                prefab = EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, flags = Flags(e), native = EntityManager.HasComponent<Native>(e), seed = EntityManager.HasComponent<PseudoRandomSeed>(e) ? EntityManager.GetComponentData<PseudoRandomSeed>(e).m_Seed : 1,
                plants = EntityManager.HasBuffer<SubReplacement>(e) ? EntityManager.GetBuffer<SubReplacement>(e, true).AsNativeArray().ToArray() : new SubReplacement[0]
            };
        }

        // ---- after it was built ----

        /// <summary>The game has made it: notes where its roads run, and which zones it took away.</summary>
        private void Settle(Entry n)
        {
            n.built = n.plan.roads.Select(r => new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3])).Concat(n.made.Where(Alive).Where(EntityManager.HasComponent<Curve>).Select(Curve)).ToList(); n.made = null;
            var now = Table(Zones(n)); n.zones.RemoveAll(z => Same(now, z.at, z.way) != null); n.ready = true; n.medians?.Put(new City(MainThreadSystem.Instance));
        }

        // ---- the way back ----

        /// <summary>Asks the game for the city without the interchange and with the old roads. What it returns are those roads, for the heights (see DitchSystem), or null when nothing is left of the interchange.</summary>
        internal List<Old> Lay(Entry n, EntityCommandBuffer cb, City city)
        {
            var near = city.Near(n.from, n.to); var gone = Traces.Find(near, n.built, n.ends, out var kept); if (gone.Count == 0) return null; var ids = new HashSet<Id>(gone.Select(s => s.id));
            foreach (var s in gone) Definitions.Remove(EntityManager, cb, Definitions.To(s.id));
            var all = new List<Old>(n.roads);
            foreach (var k in kept)
            {
                var was = Of(Definitions.To(k.Item1.id)); var piece = was.road.Piece(k.Item2, k.Item3); if (k.Item2 > 0) piece.start = Snap(piece.start, n.ends); if (k.Item3 < 1) piece.end = Snap(piece.end, n.ends); all.Add(was.Piece(piece));
            }
            // An end joins the node that is there, when a road stays at it. Where all go the game makes a new one.
            var stay = near.Where(s => !ids.Contains(s.id)).SelectMany(s => new[] { s.start, s.end }).Distinct().Where(city.Alive).Select(city.Node).ToList();
            Func<P, Entity> node = p => { var best = stay.OrderBy(x => (x.at.Flat - p.Flat).Length).FirstOrDefault(x => Math.Abs(x.at.y - p.y) < 2); return best == null || (best.at.Flat - p.Flat).Length > 2 ? Entity.Null : Definitions.To(best.id); };
            foreach (var o in all) if (Alive(o.prefab)) Definitions.Again(EntityManager, cb, o, node(o.road.start), node(o.road.end));
            Mod.log.Info($"Undo: {n.plan.type}, {gone.Count} roads go, {n.roads.Count} come back{(kept.Count > 0 ? $", {kept.Count} were joined with others" : "")}"); return all;
        }

        private static P Snap(P p, List<P> ends) { foreach (var e in ends) if ((e.Flat - p.Flat).Length < 2 && Math.Abs(e.y - p.y) < 3) return e; return p; }

        /// <summary>The land as it was before the interchange, or, again, as the interchange made it. False when it changed no land.</summary>
        internal bool Land(Entry n, bool again)
        {
            if (n.land.Count == 0) return false; try { Digging.Back(World, n.land, again); return true; } catch (Exception e) { Mod.log.Warn("undo, land: " + e); return false; }
        }

        /// <summary>The game takes the way back in this frame. The rest of what was there comes back with it, as far as that can be done now.</summary>
        internal void Taken(Entry n, List<Old> laid)
        {
            m_All.Remove(n); World.GetOrCreateSystemManaged<RulesSystem>().Drop(n.plan); int back = n.paid + Cost(); var purse = World.GetOrCreateSystemManaged<CitySystem>().City;
            // The game gives some of the money back for new roads. Together with this it is just what they cost.
            if (back != 0 && EntityManager.HasComponent<PlayerMoney>(purse)) { var m = EntityManager.GetComponentData<PlayerMoney>(purse); m.Add(back); EntityManager.SetComponentData(purse, m); }
            Land(n, false);
            n.roads = laid; n.wait = kMade; m_After.Add(n); Mod.log.Info($"Undone: {n.plan.type}, money back {n.paid}");
        }

        /// <summary>Some frames later: what is set at the nodes that stayed, trees along the roads, and the zones.</summary>
        private void Mend(Entry n)
        {
            foreach (var x in n.stayed) if (Alive(x.Key)) { if (!Flags(x.Key).Equals(x.Value)) { Set(x.Key, x.Value); Renew(x.Key); } if (!n.signed.Contains(x.Key)) Unsign(x.Key); }
            var city = new City(MainThreadSystem.Instance); List<Segment> near = null; int lost = 0;
            foreach (var o in n.roads)
            {
                near = near ?? city.Near(n.from, n.to); var now = near.Where(s => !s.owned && EntityManager.GetComponentData<PrefabRef>(Definitions.To(s.id)).m_Prefab == o.prefab && o.road.Has(s.curve.a, s.curve.At(0.5), s.curve.d)).Select(s => Definitions.To(s.id)).ToList(); if (now.Count == 0) lost++;
                foreach (var e in now)
                {
                    if (o.native && !EntityManager.HasComponent<Native>(e)) EntityManager.AddComponent<Native>(e);
                    if (o.plants.Length == 0 || EntityManager.HasBuffer<SubReplacement>(e)) continue; var b = EntityManager.AddBuffer<SubReplacement>(e); foreach (var p in o.plants) b.Add(p); Renew(e);
                }
            }
            n.medians?.Put(city); int zones = Rezone(n); Mod.log.Info($"Undo: {n.roads.Count - lost} of {n.roads.Count} roads are there again, {zones} of {n.zones.Count} zoned cells{(n.zoned > 0 ? $", {n.zoned} zoned buildings stay gone" : "")}");
        }

        private void Renew(Entity e)
        {
            EntityManager.AddComponent<Updated>(e); if (!EntityManager.HasComponent<Edge>(e)) { if (EntityManager.HasBuffer<ConnectedEdge>(e)) foreach (var c in EntityManager.GetBuffer<ConnectedEdge>(e, true).AsNativeArray().ToArray()) if (Alive(c.m_Edge) && EntityManager.HasComponent<Edge>(c.m_Edge)) Renew(c.m_Edge); return; } // their other ends too, see RulesSystem.Renew
            var ends = EntityManager.GetComponentData<Edge>(e); EntityManager.AddComponent<Updated>(ends.m_Start); EntityManager.AddComponent<Updated>(ends.m_End);
        }

        private void Set(Entity e, CompositionFlags to)
        {
            if (to == default) EntityManager.RemoveComponent<Upgraded>(e); else if (EntityManager.HasComponent<Upgraded>(e)) EntityManager.SetComponentData(e, new Upgraded { m_Flags = to }); else EntityManager.AddComponentData(e, new Upgraded { m_Flags = to });
        }

        // ---- the traffic mods ----

        private static readonly string[] s_Traffic = { "has_connections", "connections", "has_priorities", "priorities" }, s_Manager = { "member", "edges", "lanes" };

        /// <summary>Whether somebody had set rules there with one of the two mods before.</summary>
        private bool Signed(Entity e) { try { return OtherMod.Traffic.On && s_Traffic.Any(w => OtherMod.Traffic.Has(EntityManager, w, e)) || OtherMod.Manager.On && s_Manager.Any(w => OtherMod.Manager.Has(EntityManager, w, e)); } catch (Exception x) { Mod.log.Warn("undo, traffic mods: " + x.Message); return true; } }

        /// <summary>Takes the rules away that the interchange brought to a node or a road that stays.</summary>
        private void Unsign(Entity e)
        {
            if (!Signed(e)) return; try { if (OtherMod.Traffic.On) foreach (string w in s_Traffic) OtherMod.Traffic.Drop(EntityManager, w, e); if (OtherMod.Manager.On) foreach (string w in s_Manager) OtherMod.Manager.Drop(EntityManager, w, e); Renew(e); } catch (Exception x) { Mod.log.Warn("undo, traffic mods: " + x.Message); }
        }

        // ---- zones ----

        private IEnumerable<Entity> Near(Entry n)
        {
            using (var all = m_Blocks.ToEntityArray(Allocator.Temp)) foreach (var e in all.ToArray()) { var p = EntityManager.GetComponentData<Block>(e).m_Position; if (p.x > n.from.x - 40 && p.x < n.to.x + 40 && p.z > n.from.z - 40 && p.z < n.to.z + 40) yield return e; }
        }

        private List<Zoned> Zones(Entry n)
        {
            var r = new List<Zoned>();
            foreach (var e in Near(n))
            {
                var b = EntityManager.GetComponentData<Block>(e); var cells = EntityManager.GetBuffer<Cell>(e, true);
                for (int i = 0; i < cells.Length; i++) if (!cells[i].m_Zone.Equals(ZoneType.None)) r.Add(new Zoned { at = ZoneUtils.GetCellPosition(b, new int2(i % b.m_Size.x, i / b.m_Size.x)).xz, way = b.m_Direction, zone = cells[i].m_Zone });
            }
            return r;
        }

        private static int2 Key(float2 at) => (int2)math.floor(at / 4f);
        private static Dictionary<int2, List<Zoned>> Table(List<Zoned> l) => l.GroupBy(z => Key(z.at)).ToDictionary(g => g.Key, g => g.ToList());

        /// <summary>The zoned cell at this place that lies the same way, or null.</summary>
        private static Zoned? Same(Dictionary<int2, List<Zoned>> table, float2 at, float2 way)
        {
            var key = Key(at); for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) if (table.TryGetValue(key + new int2(x, z), out var l)) foreach (var o in l) if (math.distance(o.at, at) < 1f && math.abs(math.dot(o.way, way)) > 0.99f) return o;
            return null;
        }

        /// <summary>Zones the land again where the interchange took the zone away. What the player has zoned since stays.</summary>
        private int Rezone(Entry n)
        {
            if (n.zones.Count == 0) return 0; var table = Table(n.zones); int r = 0;
            foreach (var e in Near(n).ToList())
            {
                var b = EntityManager.GetComponentData<Block>(e); var cells = EntityManager.GetBuffer<Cell>(e); bool any = false;
                for (int i = 0; i < cells.Length; i++)
                {
                    var c = cells[i]; if (!c.m_Zone.Equals(ZoneType.None)) continue; var was = Same(table, ZoneUtils.GetCellPosition(b, new int2(i % b.m_Size.x, i / b.m_Size.x)).xz, b.m_Direction); if (was == null) continue;
                    c.m_Zone = was.Value.zone; cells[i] = c; any = true; r++;
                }
                if (any) EntityManager.AddComponent<Updated>(e);
            }
            return r;
        }
    }
}
