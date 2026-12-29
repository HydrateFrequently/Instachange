using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Unity.Entities;

namespace Instachange
{
    /// <summary>
    /// What Instachange sets in the Traffic, Traffic Manager and Median Controller mods, when the player has them. They have no interface for other mods, so their own types
    /// are found by name. All of it is checked before the first use: after an update that changes one of these, that mod is left alone.
    /// </summary>
    internal sealed class OtherMod
    {
        private const BindingFlags kField = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, kStatic = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

        /// <summary>Lane connections and the right of way.</summary>
        public static readonly OtherMod Traffic = new OtherMod("Traffic", "Traffic", new Dictionary<string, string[]>
        {
            ["connections"] = new[] { "Traffic.Components.LaneConnections.ModifiedLaneConnections", "laneIndex", "carriagewayAndGroup", "lanePosition", "edgeEntity", "modifiedConnections" },
            ["generated"] = new[] { "Traffic.Components.LaneConnections.GeneratedConnection", "sourceEntity", "targetEntity", "laneIndexMap", "carriagewayAndGroupIndexMap", "lanePositionMap", "method", "isUnsafe" },
            ["owner"] = new[] { "Traffic.Components.DataOwner", "entity" },
            ["has_connections"] = new[] { "Traffic.Components.ModifiedConnections" },
            ["priorities"] = new[] { "Traffic.Components.PrioritySigns.LanePriority", "laneIndex", "priority", "isEnd" },
            ["has_priorities"] = new[] { "Traffic.Components.ModifiedPriorities" },
            ["defaults"] = new[] { "Traffic.Systems.ModDefaultsSystem", "static FakePrefabRef" }
        });

        public static readonly string[] Turns = { "Straight", "Left", "Right", "UTurnLeft", "UTurnRight" };
        private static readonly string[] s_Phase = { "m_MinimumDuration", "m_MaximumDuration", "m_TargetDurationMultiplier", "m_TurnsSinceLastRunExponent", "m_CarLaneOccupiedMultiplier", "m_TrackLaneOccupiedMultiplier", "m_PedestrianLaneOccupiedMultiplier", "m_WeightedWaitingMultiplier" };

        /// <summary>Phases of traffic lights, and speed limits.</summary>
        public static readonly OtherMod Manager = new OtherMod("TrafficManager", "Traffic Manager", new Dictionary<string, string[]>
        {
            ["group"] = new[] { "TrafficManager.Components.TrafficLightGroup" },
            ["member"] = new[] { "TrafficManager.Components.TrafficLightMember", "m_TrafficLightGroup" },
            ["members"] = new[] { "TrafficManager.Components.TrafficLightMemberRef", "m_TrafficLightMember" },
            ["phases"] = new[] { "TrafficManager.Components.CustomPhase", "m_Options" }.Concat(s_Phase).ToArray(),
            ["edges"] = new[] { "TrafficManager.Components.NodeEdgeGroupMasks", "m_Edge", "m_GroupMasks.m_Pedestrian.m_GroupMask" }.Concat(Turns.SelectMany(t => new[] { "m_GroupMasks.m_Car.m_" + t + ".m_GroupMask", "m_GroupMasks.m_Track.m_" + t + ".m_GroupMask" })).ToArray(),
            ["lanes"] = new[] { "TrafficManager.Components.NodeSubLaneGroupMasks" },
            ["speed"] = new[] { "TrafficManager.Components.LaneRules", "m_SpeedLimit" },
            ["template"] = new[] { "TrafficManager.Models.CustomPhaseTemplate", "static Default" }.Concat(s_Phase).ToArray()
        });

        /// <summary>The looks of medians: see MedianKeeper. Its lists lie on the city.</summary>
        public static readonly OtherMod Medians = new OtherMod("RoadGrass", "Median Controller", new Dictionary<string, string[]>
        {
            ["system"] = new[] { "RoadGrass.RoadGrassJoinCompositionSystem", "m_SegmentSurfacesLoaded", "m_StylesLoaded", "m_Dirty", "run ResetManualRuntime" },
            ["surfaces"] = new[] { "RoadGrass.RoadGrassSavedSegmentSurface", "Edge", "Median.Ordinal", "Median.NormalizedCenter" },
            ["caps"] = new[] { "RoadGrass.RoadGrassSavedEndpointStyle", "Edge", "Node", "Anchor.End", "Anchor.Ordinal", "ExtendIntoIntersection" },
            ["pairs"] = new[] { "RoadGrass.RoadGrassSavedMedianPair", "PairId", "EdgeA", "AnchorA.End", "AnchorA.Ordinal", "EdgeB", "AnchorB.End", "AnchorB.Ordinal" },
            ["drawn"] = new[] { "RoadGrass.RoadGrassSavedManualMedian", "Id", "Node", "Edge", "Anchor.End", "Anchor.Ordinal" },
            ["corners"] = new[] { "RoadGrass.RoadGrassSavedManualMedianVertex", "Id", "Offset", "Kind", "RefA", "RefB" }
        });

        private readonly string m_Assembly, m_Title;
        private readonly Dictionary<string, string[]> m_Want;
        private Dictionary<string, Type> m_Types;
        /// <summary>The city in which it was looked for last. A mod that the player switches on while the game runs is found in the next one.</summary>
        private int m_Looked = -1;
        private bool m_Found;
        private OtherMod(string assembly, string title, Dictionary<string, string[]> want) { m_Assembly = assembly; m_Title = title; m_Want = want; }

        /// <summary>The mod runs and is as expected.</summary>
        public bool On { get { Look(); return m_Types != null; } }

        /// <summary>The mod is loaded, as expected or not. Can be asked at any time.</summary>
        public bool There => AppDomain.CurrentDomain.GetAssemblies().Any(x => x.GetName().Name == m_Assembly);

        /// <summary>Only to be asked once a city is loaded: then all mods are there.</summary>
        private void Look()
        {
            if (m_Found || m_Looked == MainThreadSystem.Number) return; m_Looked = MainThreadSystem.Number; var a = AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(x => x.GetName().Name == m_Assembly); if (a == null) return; m_Found = true;
            try { m_Types = m_Want.ToDictionary(w => w.Key, w => Checked(a, w.Value)); Mod.log.Info($"{m_Title} {a.GetName().Version} found: it is used too"); }
            catch (Exception e) { Fail(e); }
        }

        private static Type Checked(Assembly a, string[] want)
        {
            var t = a.GetType(want[0]) ?? throw new MissingMemberException("no type " + want[0]);
            foreach (string path in want.Skip(1))
            {
                if (path.StartsWith("static ", StringComparison.Ordinal)) { if (t.GetField(path.Substring(7), kStatic) == null) throw new MissingMemberException($"no {path} in {want[0]}"); continue; }
                if (path.StartsWith("run ", StringComparison.Ordinal)) { if (t.GetMethod(path.Substring(4), kField, null, System.Type.EmptyTypes, null) == null) throw new MissingMemberException($"no {path} in {want[0]}"); continue; }
                var at = t; foreach (string f in path.Split('.')) at = (at.GetField(f, kField) ?? throw new MissingMemberException($"no field {path} in {want[0]}")).FieldType;
            }
            return t;
        }

        public void Fail(Exception e) { m_Types = null; Mod.log.Warn($"{m_Title} is not as expected and is left alone: {(e as TargetInvocationException)?.InnerException?.Message ?? e.Message}"); }

        // ---- values of its types ----

        public object New(string what, params object[] fields)
        {
            object o = Activator.CreateInstance(m_Types[what]); for (int i = 0; i < fields.Length; i += 2) Set(o, (string)fields[i], fields[i + 1]); return o;
        }

        public Type Type(string what) => m_Types[what];

        /// <summary>Calls a method without parameters.</summary>
        public void Run(string what, string method, object on) => m_Types[what].GetMethod(method, kField, null, System.Type.EmptyTypes, null).Invoke(on, null);

        public object Static(string what, string name) => m_Types[what].GetField(name, kStatic).GetValue(null);

        /// <summary>One time of a traffic light, as long and as heavy as that mod makes a new one.</summary>
        public object NewPhase() { object from = Static("template", "Default"), to = New("phases"); foreach (string f in s_Phase) Set(to, f, from.GetType().GetField(f, kField).GetValue(from)); return to; }

        /// <summary>A field, or a field of a field.</summary>
        public static object Get(object o, string path) { foreach (string f in path.Split('.')) o = o.GetType().GetField(f, kField).GetValue(o); return o; }

        /// <summary>Sets a field, or a field of a field. Numbers become what the field holds.</summary>
        public static void Set(object o, string path, object value)
        {
            int dot = path.IndexOf('.'); var f = o.GetType().GetField(dot < 0 ? path : path.Substring(0, dot), kField);
            if (dot > 0) { object inner = f.GetValue(o); Set(inner, path.Substring(dot + 1), value); f.SetValue(o, inner); return; }
            f.SetValue(o, f.FieldType.IsEnum && value is int ? Enum.ToObject(f.FieldType, value) : value is IConvertible && f.FieldType.IsPrimitive ? Convert.ChangeType(value, f.FieldType) : value);
        }

        // ---- on the game's entities ----

        private static void Write<T>(EntityManager em, Entity e, object v) where T : unmanaged, IComponentData { if (em.HasComponent<T>(e)) em.SetComponentData(e, (T)v); else em.AddComponentData(e, (T)v); }
        private static void WriteRows<T>(EntityManager em, Entity e, List<object> rows) where T : unmanaged, IBufferElementData { var b = em.HasBuffer<T>(e) ? em.GetBuffer<T>(e) : em.AddBuffer<T>(e); b.Clear(); foreach (object r in rows) b.Add((T)r); }
        private static List<object> ReadRows<T>(EntityManager em, Entity e) where T : unmanaged, IBufferElementData { var l = new List<object>(); if (em.HasBuffer<T>(e)) foreach (var r in em.GetBuffer<T>(e, true)) l.Add(r); return l; }
        private object Call(string method, string what, params object[] with) => typeof(OtherMod).GetMethod(method, kStatic).MakeGenericMethod(m_Types[what]).Invoke(null, with);

        public bool Has(EntityManager em, string what, Entity e) => em.HasComponent(e, ComponentType.ReadOnly(m_Types[what]));
        public void Drop(EntityManager em, string what, Entity e) { if (Has(em, what, e)) em.RemoveComponent(e, ComponentType.ReadWrite(m_Types[what])); }
        public void Mark(EntityManager em, string what, Entity e) => em.AddComponent(e, ComponentType.ReadWrite(m_Types[what]));
        public void Put(EntityManager em, string what, Entity e, object v) => Call(nameof(Write), what, em, e, v);
        public void PutRows(EntityManager em, string what, Entity e, List<object> rows) => Call(nameof(WriteRows), what, em, e, rows);
        public List<object> Rows(EntityManager em, string what, Entity e) => (List<object>)Call(nameof(ReadRows), what, em, e);
    }
}
