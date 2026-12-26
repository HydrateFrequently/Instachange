using System;
using System.Collections.Generic;
using System.Linq;
using Game;
using Game.Common;
using Game.Net;
using Game.Pathfind;
using Game.Prefabs;
using RampSolver;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Area = Game.Areas.Area;
using AreaFlags = Game.Areas.AreaFlags;
using AreaNode = Game.Areas.Node;
using CarLane = Game.Net.CarLane;
using SubArea = Game.Areas.SubArea;
using SubLane = Game.Net.SubLane;

namespace Instachange
{
    /// <summary>
    /// Paints the wedges between highways and ramps of an interchange that was just built (see Stripes), when the player has the pack with the stripes.
    /// It follows the lanes as the game made them, not the plan. Each piece of paint belongs to its junction, so the game takes it away with that.
    /// </summary>
    public partial class StripesSystem : GameSystemBase
    {
        /// <summary>Frames after building until the junctions and their lanes are there, also with the changes of RulesSystem.</summary>
        private const int kBuilt = 30;
        /// <summary>Paint this far above or below the ground, in metres, keeps its own height. Otherwise it follows the ground.</summary>
        private const double kOff = 0.75;

        private sealed class Built { public Drawn plan; public int city, wait = kBuilt; }
        private readonly List<Built> m_Jobs = new List<Built>();

        internal void Add(Drawn plan) => m_Jobs.Add(new Built { plan = plan, city = MainThreadSystem.Number });

        protected override void OnUpdate()
        {
            if (m_Jobs.Count == 0) return; m_Jobs.RemoveAll(j => j.city != MainThreadSystem.Number); if (!MainThreadSystem.InCity) return;
            foreach (var j in m_Jobs.ToList()) { if (--j.wait > 0) continue; m_Jobs.Remove(j); try { Paint(j.plan); } catch (Exception e) { Mod.log.Error(e, "stripes"); } }
        }

        private void Paint(Drawn plan)
        {
            var paint = Pack(); if (paint[0] == Entity.Null) { Mod.log.Info("Stripes: the pack [G87] Road Markings: Stripes and Chevrons is not there"); return; }
            var city = new City(MainThreadSystem.Instance); int set = 0;
            foreach (var joint in plan.nodes)
            {
                var node = Find(city, joint.at); if (node == null) continue; var at = Definitions.To(node.id); if (EntityManager.HasBuffer<SubArea>(at) && EntityManager.GetBuffer<SubArea>(at, true).Length > 0) continue;
                foreach (var outline in Wedges(city, node)) { Put(city, at, outline, paint[Stripes.Mirrored(Stripes.Way(outline)) ? 1 : 0]); set++; }
            }
            Mod.log.Info($"Stripes: {set} painted");
        }

        /// <summary>The usual stripes and the mirrored ones, which are the same when there are no others.</summary>
        private Entity[] Pack()
        {
            var system = World.GetOrCreateSystemManaged<PrefabSystem>(); var r = new Entity[2];
            using (var query = EntityManager.CreateEntityQuery(ComponentType.ReadOnly<PrefabData>(), ComponentType.ReadOnly<SurfaceData>(), ComponentType.ReadOnly<AreaData>()))
            using (var all = query.ToEntityArray(Allocator.Temp))
                foreach (var e in all) { string name = system.GetPrefabName(e); for (int i = 0; i < 2; i++) if (name == Stripes.Name(i == 1) && EntityManager.GetComponentData<AreaData>(e).m_Archetype.Valid) r[i] = e; }
            if (r[0] == Entity.Null) r[0] = r[1]; if (r[1] == Entity.Null) r[1] = r[0]; return r;
        }

        private static Node Find(City city, P at)
        {
            var r = new V(20, 20); return city.Near(at.Flat - r, at.Flat + r).SelectMany(s => new[] { s.start, s.end }).Distinct().Where(city.Alive).Select(city.Node).Where(n => (n.at.Flat - at.Flat).Length < 2 && Math.Abs(n.at.y - at.y) < 2).OrderBy(n => (n.at.Flat - at.Flat).Length).FirstOrDefault();
        }

        /// <summary>A lane inside a junction, as it runs away from where it parts from others or, for those that come together, back from where it meets them.</summary>
        private sealed class Line { public Curved curve; public double half; public double Straight => curve.Along(0).Dot(curve.Along(1)); }

        /// <summary>The outlines of all wedges at a junction: between the highways and ramps next to each other that leave it, and between those that come.</summary>
        private List<List<P>> Wedges(City city, Node node)
        {
            var r = new List<List<P>>(); var at = Definitions.To(node.id); if (!EntityManager.HasBuffer<SubLane>(at)) return r;
            var edges = node.ends.Where(e => { var s = city.Segment(e); return s != null && s.type.highway; }).Select(Definitions.To).ToList(); if (edges.Count < 3) return r;
            var leave = new Dictionary<Entity, List<Line>>(); var come = new Dictionary<Entity, List<Line>>();
            foreach (var s in EntityManager.GetBuffer<SubLane>(at, true))
            {
                var e = s.m_SubLane; if ((s.m_PathMethods & PathMethod.Road) == 0 || !EntityManager.HasComponent<CarLane>(e) || EntityManager.HasComponent<MasterLane>(e) || !EntityManager.HasComponent<Lane>(e) || !EntityManager.HasComponent<Curve>(e)) continue;
                if ((EntityManager.GetComponentData<CarLane>(e).m_Flags & Game.Net.CarLaneFlags.Forbidden) != 0) continue; var lane = EntityManager.GetComponentData<Lane>(e); Entity from = Owner(edges, lane.m_StartNode), to = Owner(edges, lane.m_EndNode); if (from == Entity.Null || to == Entity.Null || from == to) continue;
                var prefab = EntityManager.GetComponentData<PrefabRef>(e).m_Prefab; if (!EntityManager.HasComponent<NetLaneData>(prefab)) continue; double half = EntityManager.GetComponentData<NetLaneData>(prefab).m_Width / 2;
                var c = EntityManager.GetComponentData<Curve>(e).m_Bezier; P a = At(c.a), b = At(c.b), f = At(c.c), g = At(c.d);
                Add(leave, to, new Line { curve = new Curved(a, b, f, g), half = half }); Add(come, from, new Line { curve = new Curved(g, f, b, a), half = half });
            }
            Between(leave.Values.ToList(), r); Between(come.Values.ToList(), r); return r;
        }

        private static void Add(Dictionary<Entity, List<Line>> to, Entity edge, Line line) { if (!to.TryGetValue(edge, out var l)) to[edge] = l = new List<Line>(); l.Add(line); }
        private static Entity Owner(List<Entity> edges, PathNode end) { foreach (var e in edges) if (end.OwnerEquals(new PathNode(e, 0))) return e; return Entity.Null; }
        private static P At(float3 p) => new P(new V(p.x, p.z), p.y);

        private static void Between(List<List<Line>> roads, List<List<P>> r)
        {
            if (roads.Count < 2) return; var way = new V(0, 0); foreach (var road in roads) way = way + road[0].curve.Along(1); if (way.Length < 1e-3) return;
            var right = new V(way.z, -way.x) * (1 / way.Length); Func<Line, double> aside = l => l.curve.d.Flat.Dot(right); var sorted = roads.OrderBy(l => l.Average(aside)).ToList();
            for (int i = 1; i < sorted.Count; i++)
            {
                List<Line> a = sorted[i - 1], b = sorted[i]; if (a[0].curve.Along(1).Dot(b[0].curve.Along(1)) < Stripes.kBeside) continue;
                // The lanes that face each other. Several ways can lead to one lane: the straightest shows how the road runs.
                double inner = a.Max(aside), outer = b.Min(aside); var left = a.Where(l => aside(l) > inner - 0.5).OrderByDescending(l => l.Straight).First(); var other = b.Where(l => aside(l) < outer + 0.5).OrderByDescending(l => l.Straight).First();
                var outline = Stripes.Between(Stripes.Beside(left.curve, left.half), Stripes.Beside(other.curve, -other.half)); if (outline != null) r.Add(outline);
            }
        }

        /// <summary>One surface, as the game's own surface tool makes it, but with the junction as its owner.</summary>
        private void Put(City city, Entity owner, List<P> outline, Entity prefab)
        {
            var e = EntityManager.CreateEntity(); EntityManager.SetArchetype(e, EntityManager.GetComponentData<AreaData>(prefab).m_Archetype); EntityManager.SetComponentData(e, new PrefabRef(prefab)); EntityManager.SetComponentData(e, new Area(AreaFlags.Complete)); EntityManager.AddComponentData(e, new Owner(owner));
            var places = EntityManager.GetBuffer<AreaNode>(e); places.Clear();
            foreach (var p in outline) { double ground = city.Ground(p.Flat), up = p.y - ground; bool off = Math.Abs(up) > kOff; places.Add(new AreaNode(new float3((float)p.x, (float)(off ? p.y : ground), (float)p.z), off ? (float)up : float.MinValue)); }
            if (!EntityManager.HasBuffer<SubArea>(owner)) EntityManager.AddBuffer<SubArea>(owner); // by this list the game deletes what belongs to it, and fills it again after loading
        }
    }
}
