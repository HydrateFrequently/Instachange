using System;
using System.Collections.Generic;
using System.Diagnostics;
using Colossal.Serialization.Entities;
using Game;
using Game.Buildings;
using Game.Common;
using Game.Effects;
using Game.Net;
using Game.Objects;
using Game.Prefabs;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using UnityEngine.Scripting;
using SubObject = Game.Objects.SubObject;

namespace Instachange
{
    /// <summary>
    /// Shows only what will be there after Build: the roads that the interchange replaces, and the trees and buildings that go for it, are not drawn meanwhile (owner, 30 December 2026:
    /// "If it intends to touch a road, it must hide the existing things and show only the end result before building"). The game itself hides such a road, but draws a marked copy of it in the
    /// same place. This hides the copy with the game's own flag, which its object tool uses too, and trees and buildings with the game's own Hidden, which is never saved.
    /// What Build does stays the same: the flag comes after the game has counted the price, and Hidden is off while the game checks the preview, because it passes over what is hidden.
    /// See docs/game.md, "What the preview hides".
    /// </summary>
    public sealed partial class ResultViewSystem : GameSystemBase
    {
        private ToolSystem m_Tools;
        private InterchangeTool m_Tool;
        /// <summary>What goes in the preview, what is new in this frame, and what the game marks to go: trees and other things in the way, and buildings.</summary>
        private EntityQuery m_Going, m_New, m_Marked;
        /// <summary>What is hidden here, and how it comes back.</summary>
        private Veil<Entity> m_Veil;
        private readonly HashSet<Entity> m_Want = new HashSet<Entity>(), m_Gone = new HashSet<Entity>();
        /// <summary>The paving on the lots of buildings that are hidden, for ResultPavingSystem.</summary>
        internal readonly HashSet<Entity> paving = new HashSet<Entity>();
        private readonly List<Entity> m_Copies = new List<Entity>();
        private bool m_On, m_Off, m_Broken, m_Told;

        /// <summary>The old things are hidden now. For the test in the game.</summary>
        internal bool On => m_On;
        internal int Count => m_Veil.Flags + m_Veil.Things;
        internal bool Broken => m_Broken;
        /// <summary>The longest that a new shape has held up the game since this was set to 0, in milliseconds.</summary>
        internal double longest;
        /// <summary>Hides nothing meanwhile. For the test in the game, which compares the two.</summary>
        internal bool paused;
        /// <summary>For the test in the game: throws after what is hidden was hidden. Reset takes the fault back.</summary>
        internal bool fails;
        internal void Reset() { fails = m_Broken = false; }

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate(); m_Tools = World.GetOrCreateSystemManaged<ToolSystem>(); m_Tool = World.GetOrCreateSystemManaged<InterchangeTool>(); m_Veil = new Veil<Entity>(new Things { in_ = this });
            m_Going = GetEntityQuery(ComponentType.ReadWrite<Temp>(), ComponentType.Exclude<Deleted>()); m_New = GetEntityQuery(ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Updated>(), ComponentType.Exclude<Deleted>());
            m_Marked = GetEntityQuery(new EntityQueryDesc { All = new[] { ComponentType.ReadOnly<Game.Objects.Object>() }, Any = new[] { ComponentType.ReadOnly<Warning>(), ComponentType.ReadOnly<Override>() }, None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() } });
        }

        /// <summary>Another city opens. The game takes all of this one away afterwards; should it not come to that, nothing is left hidden.</summary>
        protected override void OnGamePreload(Purpose purpose, GameMode mode) { base.OnGamePreload(purpose, mode); if (!m_Veil.Empty && !m_Veil.Back()) m_Veil = new Veil<Entity>(new Things { in_ = this }); m_On = m_Off = false; m_Took.Clear(); }

        /// <summary>Before the game counts the price of what is new: it gives less back for a road that is hidden.</summary>
        internal void BeforePrice() { if (m_Veil.Flags > 0 && !m_New.IsEmptyIgnoreFilter) Safely(() => m_Veil.Unflag(e => EntityManager.HasComponent<Updated>(e))); }

        /// <summary>Before the game checks the preview: a tree that is hidden would not be marked, and would stay when it is built.</summary>
        internal void BeforeCheck() { if (m_Veil.Things > 0 && !m_New.IsEmptyIgnoreFilter) Safely(() => { m_Off = true; m_Veil.Lift(); }); }

        /// <summary>After the check, and before anything is drawn.</summary>
        [Preserve]
        protected override void OnUpdate()
        {
            if (m_Broken) { if (!m_Veil.Empty) m_Veil.Back(); return; } bool mine = m_Tools.activeTool == m_Tool; if (!mine && !m_On && m_Veil.Empty) return;
            Safely(() =>
            {
                var all = Stopwatch.StartNew(); bool on = mine && !paused && m_Tool.ShowsResult; if (!on) { if (m_On || !m_Veil.Empty) Back(); return; }
                bool fresh = !m_On || m_Off || !m_New.IsEmptyIgnoreFilter; var watch = Stopwatch.StartNew(); m_On = true; if (fresh) Hide(); else m_Veil.Keep(); m_Off = false; if (fails) throw new InvalidOperationException("the test wants a fault");
                double took = watch.Elapsed.TotalMilliseconds; longest = Math.Max(longest, took); bool drags = m_Tool.Dragging(out _, out _); if (fresh && drags) m_Took.Add(took); else if (!drags && m_Took.Count > 0) Told(); Pace.Add(Pace.Part.Hiding, all);
            });
        }

        /// <summary>After a fault nothing is hidden any more until the game starts again, and what could not be brought back is tried again in each frame.</summary>
        private void Safely(Action what)
        {
            try { what(); }
            catch (Exception e) { m_Broken = true; Back(); Mod.log.Warn("The preview can't hide what goes, so it shows it" + (m_Veil.Empty ? "" : $" ({Count} still hidden)") + ": " + e); }
        }

        private void Back() { paving.Clear(); m_Veil.Back(); m_On = m_Off = false; m_Took.Clear(); }

        private void Hide()
        {
            // The copies: roads and their joints, lanes, lines, lamps, signs and pillars.
            m_Copies.Clear(); m_Want.Clear(); m_Gone.Clear(); paving.Clear(); m_Going.CompleteDependency();
            using (var all = m_Going.ToEntityArray(Allocator.Temp)) using (var temps = m_Going.ToComponentDataArray<Temp>(Allocator.Temp))
                for (int i = 0; i < all.Length; i++)
                {
                    var e = all[i]; if ((temps[i].m_Flags & TempFlags.Cancel) != 0) continue; if (EntityManager.HasComponent<Plant>(e)) { m_Copies.Add(e); continue; } /* no trees while one shapes, see TreesView.cs, so none along the new roads either */ if ((temps[i].m_Flags & TempFlags.Delete) == 0) continue; m_Copies.Add(e); if (temps[i].m_Original != Entity.Null && EntityManager.HasComponent<Aggregated>(temps[i].m_Original)) m_Gone.Add(temps[i].m_Original);
                    // Its light goes out only with this one. Never for roads and joints: the game takes those for roads that are not there.
                    if (EntityManager.HasBuffer<EnabledEffect>(e) && EntityManager.HasComponent<Game.Objects.Object>(e)) m_Want.Add(e);
                }
            m_Veil.Flag(m_Copies); using (var all = m_Marked.ToEntityArray(Allocator.Temp)) foreach (var e in all) With(e, 0); Names(); m_Veil.Hide(m_Want);
            if (!m_Told && Count > 0) { m_Told = true; Mod.log.Info($"Preview: hides what goes, {m_Veil.Flags} parts of roads and {m_Veil.Things} other things"); }
        }

        /// <summary>The name of a street goes when it is written over a piece that goes. The game writes it anew after Build, where the rest of the street is.</summary>
        private void Names()
        {
            foreach (var street in new HashSet<Entity>(System.Linq.Enumerable.Select(m_Gone, e => EntityManager.GetComponentData<Aggregated>(e).m_Aggregate)))
            {
                if (street == Entity.Null || !EntityManager.Exists(street) || !EntityManager.HasBuffer<LabelPosition>(street) || !EntityManager.HasBuffer<AggregateElement>(street)) continue; var parts = EntityManager.GetBuffer<AggregateElement>(street, true);
                foreach (var l in EntityManager.GetBuffer<LabelPosition>(street, true)) if (l.m_ElementIndex >= 0 && l.m_ElementIndex < parts.Length && m_Gone.Contains(parts[l.m_ElementIndex].m_Edge)) { m_Want.Add(street); break; }
            }
        }

        /// <summary>A building goes with all that stands on its lot.</summary>
        private void With(Entity e, int deep)
        {
            if (!m_Want.Add(e) || deep > 5) return; if (EntityManager.HasBuffer<Game.Areas.SubArea>(e)) foreach (var a in EntityManager.GetBuffer<Game.Areas.SubArea>(e, true)) paving.Add(a.m_Area); if (!EntityManager.HasBuffer<SubObject>(e)) return; var parts = new List<Entity>(); foreach (var s in EntityManager.GetBuffer<SubObject>(e, true)) parts.Add(s.m_SubObject);
            foreach (var p in parts) if (EntityManager.Exists(p) && !EntityManager.HasComponent<Temp>(p) && !EntityManager.HasComponent<Deleted>(p) && EntityManager.HasComponent<Owner>(p) && EntityManager.GetComponentData<Owner>(p).m_Owner == e) With(p, deep + 1);
        }

        /// <summary>The city as Veil sees it.</summary>
        private sealed class Things : IVeiled<Entity>
        {
            internal ResultViewSystem in_;
            private EntityManager All => in_.EntityManager;
            public bool There(Entity e) => All.Exists(e);
            public bool Hidden(Entity e) => All.HasComponent<Hidden>(e);
            public bool Flagged(Entity e) => (All.GetComponentData<Temp>(e).m_Flags & TempFlags.Hidden) != 0;
            public void Flag(Entity e, bool on)
            {
                if (!All.HasComponent<Temp>(e)) return; var t = All.GetComponentData<Temp>(e); if (!on && (t.m_Flags & TempFlags.Cancel) != 0) return; // one that is cancelled the game has hidden
                t.m_Flags = on ? t.m_Flags | TempFlags.Hidden : t.m_Flags & ~TempFlags.Hidden; All.SetComponentData(e, t);
            }
            public void Hide(List<Entity> which, bool on) => Each(which, a => { if (on) All.AddComponent<Hidden>(a); else All.RemoveComponent<Hidden>(a); });
            /// <summary>Their lights too. What is new the game looks at anyway.</summary>
            public void Again(List<Entity> which) => Each(which.FindAll(e => !All.HasComponent<Updated>(e)), a => { All.AddComponent<BatchesUpdated>(a); All.AddComponent<EffectsUpdated>(a); });
            private static void Each(List<Entity> which, Action<NativeArray<Entity>> what)
            {
                if (which.Count == 0) return; using (var a = new NativeArray<Entity>(which.Count, Allocator.Temp)) { var to = a; for (int i = 0; i < which.Count; i++) to[i] = which[i]; what(a); }
            }
        }

        /// <summary>How long each new shape has held up the game during this drag, in milliseconds.</summary>
        private readonly List<double> m_Took = new List<double>();
        private const double kLong = 1;

        private void Told()
        {
            m_Took.Sort(); double longest = m_Took[m_Took.Count - 1], middle = m_Took[m_Took.Count / 2]; int n = m_Took.Count; m_Took.Clear();
            if (longest > kLong) Mod.log.Info(FormattableString.Invariant($"Hiding what goes: {n} new shapes while dragging, longest {longest:0.0} ms, middle {middle:0.0} ms"));
        }
    }

    /// <summary>
    /// Gives the joints of the preview the traffic lights that they have after Build, and takes away those that the game puts there and Build removes. RulesSystem sets the same ones once more
    /// after Build, so nothing depends on this: when it fails, the lights change after Build as they did before.
    /// </summary>
    public sealed partial class ResultLightsSystem : GameSystemBase
    {
        private const CompositionFlags.General kLights = CompositionFlags.General.TrafficLights | CompositionFlags.General.RemoveTrafficLights;
        private InterchangeTool m_Tool; private ToolSystem m_Tools; private EntityQuery m_Joints; private bool m_Broken;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate(); m_Tool = World.GetOrCreateSystemManaged<InterchangeTool>(); m_Tools = World.GetOrCreateSystemManaged<ToolSystem>();
            m_Joints = GetEntityQuery(ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Game.Net.Node>(), ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<Updated>(), ComponentType.Exclude<Deleted>()); RequireForUpdate(m_Joints);
        }

        [Preserve]
        protected override void OnUpdate()
        {
            if (m_Broken || m_Tools.activeTool != m_Tool || m_Tool.Laid != null || m_Tool.Lamps == null || m_Tool.Lamps.Count == 0) return;
            try { Set(); } catch (Exception e) { m_Broken = true; Mod.log.Error(e, "traffic lights in the preview"); }
        }

        private void Set()
        {
            using (var all = m_Joints.ToEntityArray(Allocator.Temp)) using (var at = m_Joints.ToComponentDataArray<Game.Net.Node>(Allocator.Temp)) foreach (var lamp in m_Tool.Lamps)
            {
                // As near as RulesSystem looks for a joint after Build.
                Entity best = Entity.Null; double near = 4; for (int i = 0; i < all.Length; i++)
                {
                    var p = at[i].m_Position; double x = p.x - lamp.at.x, z = p.z - lamp.at.z, far = Math.Sqrt(x * x + z * z); if (far >= near || Math.Abs(p.y - lamp.at.y) > 2) continue;
                    if ((EntityManager.GetComponentData<Temp>(all[i]).m_Flags & TempFlags.Delete) != 0 || !EntityManager.HasComponent<RoadData>(EntityManager.GetComponentData<PrefabRef>(all[i]).m_Prefab)) continue; best = all[i]; near = far;
                }
                if (best == Entity.Null) continue; bool has = EntityManager.HasComponent<Upgraded>(best); var u = has ? EntityManager.GetComponentData<Upgraded>(best) : default; var was = u.m_Flags.m_General;
                u.m_Flags.m_General = was & ~kLights | (lamp.dark ? CompositionFlags.General.RemoveTrafficLights : CompositionFlags.General.TrafficLights); if (u.m_Flags.m_General == was) continue; if (has) EntityManager.SetComponentData(best, u); else EntityManager.AddComponentData(best, u);
            }
        }
    }

    /// <summary>
    /// With the Traffic mod: the arrows, signs and lines on the road that come once its connections are set, some frames after Build. RulesSystem works them out, and works them out again after Build, so nothing depends on this.
    /// While something is pulled it stays out, to keep the pull fast, and the shape is laid once more afterwards.
    /// </summary>
    public sealed partial class ResultArrowsSystem : GameSystemBase
    {
        private InterchangeTool m_Tool; private ToolSystem m_Tools; private RulesSystem m_Rules; private EntityQuery m_Joints; private bool m_Broken; private double m_Longest;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate(); m_Tool = World.GetOrCreateSystemManaged<InterchangeTool>(); m_Tools = World.GetOrCreateSystemManaged<ToolSystem>(); m_Rules = World.GetOrCreateSystemManaged<RulesSystem>();
            m_Joints = GetEntityQuery(ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Game.Net.Node>(), ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<Updated>(), ComponentType.Exclude<Deleted>()); RequireForUpdate(m_Joints);
        }

        [Preserve]
        protected override void OnUpdate()
        {
            if (m_Broken || m_Tools.activeTool != m_Tool || m_Tool.Laid != null || !OtherMod.Traffic.On && !OtherMod.Manager.On) return; m_Tool.Ruling(out var plan, out var rules, out bool realistic, out bool tidy); if (rules == null || plan.Broken) return; bool speeds = realistic && OtherMod.Manager.On; if (!speeds && !OtherMod.Traffic.On) return; if (m_Tool.Dragging(out _, out _)) { m_Tool.unmarked = true; return; }
            try
            {
                var watch = Stopwatch.StartNew(); CompleteDependency(); var joints = new List<KeyValuePair<Id, RampSolver.P>>();
                using (var all = m_Joints.ToEntityArray(Allocator.Temp)) using (var at = m_Joints.ToComponentDataArray<Game.Net.Node>(Allocator.Temp)) for (int i = 0; i < all.Length; i++) { var p = at[i].m_Position; joints.Add(new KeyValuePair<Id, RampSolver.P>(new Id(all[i].Index, all[i].Version), new RampSolver.P(new RampSolver.V(p.x, p.z), p.y))); }
                var city = new City(MainThreadSystem.Instance) { preview = true }; if (OtherMod.Traffic.On) m_Rules.Mark(plan, rules, realistic, tidy, city, joints); if (speeds) m_Rules.MarkSpeeds(plan, rules, city, joints); double took = watch.Elapsed.TotalMilliseconds; if (took > m_Longest + 1) { m_Longest = took; Mod.log.Info(FormattableString.Invariant($"Arrows in the preview: {took:0.0} ms")); }
            }
            catch (Exception e) { m_Broken = true; Mod.log.Error(e, "arrows in the preview"); }
        }
    }

    /// <summary>Right after SecondaryObjectSystem: the joints that ResultArrowsSystem gave fewer lanes for it have all of them again.</summary>
    public sealed partial class ResultLanesSystem : GameSystemBase
    {
        private RulesSystem m_Rules;
        [Preserve] protected override void OnCreate() { base.OnCreate(); m_Rules = World.GetOrCreateSystemManaged<RulesSystem>(); }
        [Preserve] protected override void OnUpdate() => m_Rules.Whole();
    }

    /// <summary>
    /// Paving is all drawn as one, and the game leaves out only what is Deleted. So the paving of a hidden building has that mark while AreaBatchSystem runs, right after this, and ResultPavedSystem takes it away again before
    /// anything else sees it. It is drawn again when the view reaches it anew, and then this happens once more. To bring it back it gets Updated in the same way.
    /// </summary>
    public sealed partial class ResultPavingSystem : GameSystemBase
    {
        private ResultViewSystem m_View; private bool m_Broken;
        private readonly HashSet<Entity> m_Hidden = new HashSet<Entity>(); private readonly List<Entity> m_Some = new List<Entity>();
        /// <summary>What has a mark now that has to go again right away. Noted before it gets it.</summary>
        internal readonly List<Entity> out_ = new List<Entity>(), back = new List<Entity>();

        [Preserve] protected override void OnCreate() { base.OnCreate(); m_View = World.GetOrCreateSystemManaged<ResultViewSystem>(); }
        protected override void OnGamePreload(Purpose purpose, GameMode mode) { base.OnGamePreload(purpose, mode); m_Hidden.Clear(); }
        /// <summary>For the test in the game: how much paving is left out, and how much of it is drawn all the same.</summary>
        internal void Count(out int hidden, out int drawn) { hidden = drawn = 0; foreach (var e in m_Hidden) if (EntityManager.Exists(e)) { hidden++; if (Drawn(e)) drawn++; } }

        private bool Drawn(Entity e) => EntityManager.HasComponent<Game.Areas.Batch>(e) && EntityManager.GetComponentData<Game.Areas.Batch>(e).m_AllocatedSize != 0;
        private bool Free(Entity e) => EntityManager.Exists(e) && !EntityManager.HasComponent<Deleted>(e) && !EntityManager.HasComponent<Temp>(e) && EntityManager.HasComponent<Game.Areas.Batch>(e);

        [Preserve]
        protected override void OnUpdate()
        {
            if (m_Hidden.Count == 0 && (m_Broken || m_View.paving.Count == 0)) return; var want = m_Broken ? new HashSet<Entity>() : m_View.paving;
            try
            {
                m_Some.Clear(); foreach (var e in m_Hidden) if (!want.Contains(e)) { m_Some.Add(e); if (Free(e) && !EntityManager.HasComponent<Updated>(e)) back.Add(e); }
                foreach (var e in want) if (Free(e)) { m_Hidden.Add(e); if (Drawn(e)) out_.Add(e); }
                Each(back, a => EntityManager.AddComponent<Updated>(a)); Each(out_, a => EntityManager.AddComponent<Deleted>(a)); foreach (var e in m_Some) m_Hidden.Remove(e);
            }
            catch (Exception e) { m_Broken = true; Mod.log.Error(e, "paving in the preview"); Off(); }
        }

        /// <summary>Takes the marks away again.</summary>
        internal void Off()
        {
            Each(out_, a => EntityManager.RemoveComponent<Deleted>(a)); out_.Clear(); Each(back, a => EntityManager.RemoveComponent<Updated>(a)); back.Clear();
        }

        private void Each(List<Entity> which, Action<NativeArray<Entity>> what)
        {
            if (which.Count == 0) return; which.RemoveAll(e => !EntityManager.Exists(e)); using (var a = new NativeArray<Entity>(which.ToArray(), Allocator.Temp)) what(a);
        }
    }

    /// <summary>Right after AreaBatchSystem.</summary>
    public sealed partial class ResultPavedSystem : GameSystemBase
    {
        private ResultPavingSystem m_Paving;
        [Preserve] protected override void OnCreate() { base.OnCreate(); m_Paving = World.GetOrCreateSystemManaged<ResultPavingSystem>(); }
        [Preserve] protected override void OnUpdate() { if (m_Paving.out_.Count + m_Paving.back.Count > 0) m_Paving.Off(); }
    }

    public sealed partial class ResultPriceSystem : GameSystemBase
    {
        private ResultViewSystem m_View;
        [Preserve] protected override void OnCreate() { base.OnCreate(); m_View = World.GetOrCreateSystemManaged<ResultViewSystem>(); }
        [Preserve] protected override void OnUpdate() => m_View.BeforePrice();
    }

    public sealed partial class ResultCheckSystem : GameSystemBase
    {
        private ResultViewSystem m_View;
        [Preserve] protected override void OnCreate() { base.OnCreate(); m_View = World.GetOrCreateSystemManaged<ResultViewSystem>(); }
        [Preserve] protected override void OnUpdate() => m_View.BeforeCheck();
    }
}
