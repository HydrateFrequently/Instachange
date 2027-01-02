using System;
using System.Collections.Generic;
using System.Linq;
using Game.Buildings;
using Game.City;
using Game.Common;
using Game.Input;
using Game.Net;
using Game.Notifications;
using Game.Prefabs;
using Game.Rendering;
using Game.Tools;
using RampSolver;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Instachange
{
    /// <summary>
    /// The tool behind the tiles. Where the pointer rests it asks for a plan and shows it as the game's own preview, with its price and its errors;
    /// a click places it. Then it stays there, its sizes can be dragged on the map, and the Build button builds it.
    /// </summary>
    public partial class InterchangeTool : ToolBaseSystem
    {
        /// <summary>How long the pointer has to rest, how often the preview follows it, how long to look, how far it has to go after building, how near it has to be to a handle, on the screen.</summary>
        private const float kRest = 0.2f, kStep = 0.05f, kAway = 40f;
        private const double kSeconds = 8;

        private InterchangePrefab m_Prefab;
        private ToolOutputBarrier m_Barrier;
        private OverlayRenderSystem m_Overlay;
        private EntityQuery m_Definitions, m_Temps, m_Warned;
        private readonly Planner m_Planner = new Planner();
        private uint m_Seed = 1;
        private int m_City;

        internal readonly Choice choice = new Choice();
        private readonly Trials m_Trials = new Trials();
        private readonly Known m_Known = new Known();
        /// <summary>The last shape that fitted while the interchange follows the mouse, and for which settings. Where the smallest has no room this one is tried first, so that the size doesn't jump from step to step
        /// (owner, 29 December 2026: "we need it to calm the heck down").</summary>
        private Drawn m_Stood;
        private string m_StoodFor;
        /// <summary>How often it has looked again since the question, because the game refused every plan.</summary>
        private int m_Round;
        private const int kRounds = 2;
        /// <summary>Where the pointer is, where a plan was asked for, and with which rotation.</summary>
        private Aim m_Aim, m_Asked;
        private bool m_Changed = true, m_Placed, m_BuildNow, m_OnPanel, m_Cut;
        private float m_MovedAt;
        private V? m_Pointer, m_BuiltAt;
        /// <summary>The pointer was not on the map in the last frame.</summary>
        private bool m_Off;

        private Drawn m_Preview; private readonly Glide m_Glide = new Glide(); private readonly Calm.Patience m_Patience = new Calm.Patience(); private Drawn m_Drawn;
        /// <summary>The ditch of what is shown, or null. DitchSystem asks for it while the game makes the preview.</summary>
        internal Ditch Ditch { get; private set; }
        private Ditch DitchOf(Drawn plan, City city) => Banks.For(plan) ? null : Ditch.Of(plan, city.Ground, n => city.Named(n, out _)?.width ?? 12, plan != null && plan.layers >= Layers.kFirstRaised ? Others(plan, city) : null);
        /// <summary>The land around what is shown without the roads that it replaces, or null when it replaces none. LandViewSystem shows it, and banks and cuts begin from it, as they do when they are built.</summary>
        internal Bare Land { get; private set; }
        private int m_LandOf;
        private Bare LandOf(Drawn plan, City city)
        {
            m_LandOf = Natural.Number; if (plan == null || plan.remove.Count == 0) return null;
            try { return city.Bare(plan, Others(plan, city)); } catch (Exception e) { Mod.log.Warn("land without the old roads: " + e); return null; }
        }
        /// <summary>The banks and cuts beside what is shown, or null: see Banks. Only one of the two is there.</summary>
        internal Banks Banks { get; private set; }
        /// <summary>For the log: how often banks were worked out since the last build, and how long that took.</summary>
        private int m_BanksMade; private double m_BanksSum, m_BanksMost;
        /// <summary>The slopes of the next shape are worked out beside the game, and the last shape stays until they are there: a frame or two. In the game's own time they would hold up each frame, as there are many roads and each side is followed until it ends. There is only ever one on its way, so none can come after a newer one, and it is dropped as soon as the shape or the slopes that are shown are the ones asked for.</summary>
        private sealed class Making { public Drawn plan; public Bare land; public int landOf; public System.Threading.Tasks.Task<Banks> task; public System.Diagnostics.Stopwatch since; }
        private Making m_Making;
        /// <summary>Begins that. False when it can't be done there.</summary>
        private bool Make(Drawn plan)
        {
            const double far = 110; var all = plan.roads.SelectMany(r => r.curve).ToList(); if (all.Count == 0) return false; var city = new City(MainThreadSystem.Instance); V from = new V(all.Min(p => p.x) - far, all.Min(p => p.z) - far), to = new V(all.Max(p => p.x) + far, all.Max(p => p.z) + far);
            if (!plan.remove.All(city.Alive) || !city.Still(from, to, out var ground, out var water)) return false; var land = LandOf(plan, city); if (land != null) ground = land.Over(ground); /* the copy, not the game's own heights */ var wide = plan.roads.Select(r => r.prefab).Distinct().ToDictionary(n => n, n => city.Named(n, out _)?.width ?? 12); var others = Others(plan, city); var closed = city.Closed(plan); double sides = choice.Sides;
            m_Making = new Making { plan = plan, land = land, landOf = m_LandOf, since = System.Diagnostics.Stopwatch.StartNew(), task = System.Threading.Tasks.Task.Run(() => Banks.Of(plan, ground, n => wide[n], others, closed, water, sides)) }; return true;
        }

        private Banks BanksOf(Drawn plan, City city)
        {
            if (!Banks.For(plan)) return null;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try { city.Ground(new V()); /* fetched here, as Banks asks on several threads */ var r = Banks.Of(plan, Land == null ? (Func<V, double>)city.Ground : Land.Over(city.Ground), n => city.Named(n, out _)?.width ?? 12, Others(plan, city), city.Closed(plan), city.Water, choice.Sides); double ms = watch.Elapsed.TotalMilliseconds; m_BanksMade++; m_BanksSum += ms; m_BanksMost = Math.Max(m_BanksMost, ms); return r; } catch (Exception e) { Mod.log.Warn("banks, the game builds walls instead: " + e); return null; }
        }
        /// <summary>The roads around a plan that are there already and stay.</summary>
        private static List<KeyValuePair<Curved, double>> Others(Drawn plan, City city)
        {
            var all = plan.roads.SelectMany(r => r.curve).ToList(); if (all.Count == 0) return null; var gone = new HashSet<Id>(plan.remove);
            return city.Near(new V(all.Min(p => p.x) - 60, all.Min(p => p.z) - 60), new V(all.Max(p => p.x) + 60, all.Max(p => p.z) + 60)).Where(s => !gone.Contains(s.id)).Select(s => new KeyValuePair<Curved, double>(s.curve, s.width > 0 ? s.width : s.type.width)).ToList();
        }
        private List<P[]> m_Edges;
        private Ditch m_EdgesOf;
        private double m_EdgesAt;

        /// <summary>Until LandViewSystem shows the land in its new shape it hides a road in a ditch. So the surface of that is painted on the land, with the edges that the ditch will have. Of raised land the preview shows the road, and only the feet are painted.</summary>
        private void PaintDitch(OverlayRenderSystem.Buffer b)
        {
            if (Ditch == null || World.GetOrCreateSystemManaged<LandViewSystem>().Shows) return;
            if (m_EdgesOf != Ditch || m_EdgesAt != choice.Sides) { var city = new City(MainThreadSystem.Instance); m_EdgesOf = Ditch; m_EdgesAt = choice.Sides; m_Edges = Ditch.Edges(m_EdgesAt, city.Ground, n => city.Named(n, out _)?.width ?? 12); }
            if (!Ditch.raised) foreach (var r in Ditch.roads) { float wide = m_Widths.TryGetValue(r.prefab, out float w) ? w : m_Widths[r.prefab] = (float)(new City(MainThreadSystem.Instance).Named(r.prefab, out _)?.width ?? 12); b.DrawCurve(s_DitchRoad, s_DitchRoad, 0f, OverlayRenderSystem.StyleFlags.Projected, Definitions.To(r.curve, p => p), wide); }
            foreach (var e in m_Edges) b.DrawLine(s_DitchEdge, s_DitchEdge, 0f, OverlayRenderSystem.StyleFlags.Projected, new Colossal.Mathematics.Line3.Segment(Definitions.To(e[0]), Definitions.To(e[1])), 2f, new float2(1f, 1f));
        }
        private static readonly Color s_DitchRoad = new Color(0.25f, 0.27f, 0.29f, 0.6f), s_DitchEdge = new Color(0.82f, 0.57f, 0.29f, 0.95f);
        /// <summary>Whether the ditch lies in water, looked up once a second and not in each frame: it reads the water at thousands of places.</summary>
        private bool m_Wet; private Ditch m_WetOf; private double m_WetSides; private int m_WetNext;
        private int m_Frames, m_Price, m_Zoned;
        /// <summary>The plan that goes along with the pointer, and where and when it was shown last.</summary>
        private Drawn m_Ghost;
        private V m_GhostAt;
        private double m_GhostTurn;
        private float m_GhostSince;
        /// <summary>The traffic rules of the plan that is shown.</summary>
        private Rules m_Rules;

        private float2? m_TurnFrom;
        private double m_TurnedFrom;
        private bool m_Turned;

        private List<Drawn.Handle> m_Handles = new List<Drawn.Handle>();
        private Drawn m_HandlesOf;
        private Drawn.Handle? m_Dragged, m_Under;
        private double m_DragFrom;
        /// <summary>While a point is dragged: the plan that it belongs to, the newest one for where it is now, the size that this was asked for, and when.</summary>
        private Drawn m_DragPlan, m_Live;
        private string m_LiveFor;
        /// <summary>Size and bend of the last question of a drag, and of the last one that gave something to draw. none: the last one did not.</summary>
        private double m_AskedSize, m_AskedBend, m_GoodSize, m_GoodBend;
        private V m_AskedBy, m_GoodBy;
        private bool m_None;
        private float m_LiveAt;
        /// <summary>Where the pointer has pulled it to. With Ctrl that goes ten times as slowly as the pointer.</summary>
        private V m_Hand, m_HandAt;
        /// <summary>The bend of the side of the road whose end is dragged, before and now, and whether it was pulled to the side.</summary>
        private double m_BendFrom, m_BendNow;
        private bool m_Bending;
        /// <summary>The leg of a place where many meet whose end is dragged, and by how much it was turned before. How much it is turned now is in m_BendNow.</summary>
        private int m_Spoke;
        private double m_SpokeFrom;
        /// <summary>How the two roads lay when the end of one was taken.</summary>
        private double m_RotationWas, m_AngleWas;
        /// <summary>The size itself has changed in this drag, and not only the bend.</summary>
        private bool m_Longer;
        /// <summary>When a slider moved last. For performance rendering a slider counts as moving until it has rested for a moment.</summary>
        private float m_SetAt = -1;
        private const float kSettled = 0.6f;
        /// <summary>Whether the interchange is drawn as lines now: see OptionsPage.</summary>
        private bool Lines => OptionsPage.Lines && m_Placed && (m_Dragged != null || Now - m_SetAt < kSettled);
        private readonly Dictionary<string, float> m_Widths = new Dictionary<string, float>();
        private const float kSlow = 0.1f;
        private const double kLiveSeconds = 2;
        private List<Drawn.Arrow> m_Arrows = new List<Drawn.Arrow>();
        private Drawn m_ArrowsOf;
        private int m_ArrowsNow;
        /// <summary>The newest plan that had arrows. They stay on the map while the next one is searched for, so that the same one can be clicked again.</summary>
        private Drawn m_ArrowsFrom;
        private string m_ArrowsHeld;
        private readonly Steady m_Steady = new Steady();
        private Drawn.Arrow? m_Over;
        /// <summary>An arrow was clicked or a bend set, and the sizes are held. When nothing fits so, or only with steep roads, they give way (see Choice.Again).</summary>
        private bool m_Relax;
        /// <summary>Shift is held, or was when the handle was taken: only this one ramp.</summary>
        private bool m_Alone;

        /// <summary>For tests: a pointer that a script moves. While it is there the mouse and the keys count for nothing on the map. Null for players.</summary>
        internal Hand hand;

        public override PrefabBase GetPrefab() => m_Prefab;

        public override bool TrySetPrefab(PrefabBase prefab)
        {
            if (!(prefab is InterchangePrefab p) || p.tile == null || p.tile == Catalog.Clean) return false; Bulldoze(false);
            if (p == m_Prefab) return true; Release();
            string joined = choice.Joins, one = choice.one; m_Prefab = p; m_BuiltAt = null; choice.Pick(p.tile.Recipe, p.tile.rural); if (m_Aim != null && m_Aim.own) { if (choice.Joins == joined) Repoint(); else m_Aim = Look(m_Aim.at); } else if (m_Aim != null && (choice.Joins == Spiral.kJoins) != (joined == Spiral.kJoins)) m_Aim = Look(m_Placed ? m_Aim.at : m_Pointer ?? m_Aim.at); /* a spiral joins no highway that runs through */ else if (choice.one != one) Repoint(); /* to or from a tile of the countryside */ Forget(); m_ToolSystem.EventPrefabChanged?.Invoke(p); return true;
        }

        protected override void OnCreate()
        {
            base.OnCreate(); m_Planner.Starting = m_Blame.Stop;
            m_Barrier = World.GetOrCreateSystemManaged<ToolOutputBarrier>(); m_Overlay = World.GetOrCreateSystemManaged<OverlayRenderSystem>(); m_Strips = new Strips(m_Overlay); m_Undo = World.GetOrCreateSystemManaged<UndoSystem>(); m_Bulldozer = World.GetOrCreateSystemManaged<BulldozeToolSystem>(); m_Joiner = World.GetOrCreateSystemManaged<NodeReductionSystem>(); m_Definitions = GetDefinitionQuery();
            m_Temps = GetEntityQuery(ComponentType.ReadOnly<Temp>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Icon>());
            m_Warned = GetEntityQuery(ComponentType.ReadOnly<Warning>(), ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<PrefabRef>(), ComponentType.Exclude<Temp>(), ComponentType.Exclude<Deleted>());
        }

        protected override void OnDestroy() { m_Planner.Stop(); m_Blame.Stop(); m_Joiner.Enabled = true; m_Strips.Dispose(); base.OnDestroy(); }

        protected override void OnStartRunning()
        {
            base.OnStartRunning(); applyAction.shouldBeEnabled = true; secondaryApplyAction.shouldBeEnabled = true; OptionsPage.Listening = true;
            if (m_City != MainThreadSystem.Number) { m_City = MainThreadSystem.Number; choice.left = new City(MainThreadSystem.Instance).Left; choice.angle = Math.Max(choice.LeastAngle, Math.Min(choice.MostAngle, choice.angle)); m_Placed = false; }
            m_Aim = null; m_AllWidths = null; m_Pointer = null; m_BuiltAt = null; m_Razed = false; Forget();
        }

        protected override void OnStopRunning() { Rest(); m_Grip = null; m_Making = null; m_OnSlope = false; m_Slope = null; m_SlopeOf = null; m_Razes = false; OptionsPage.Listening = false; m_Planner.Stop(); m_Joiner.Enabled = true; m_Steps.Clear(); Remade(); m_Taking = null; Laid = null; m_Aim = null; m_Preview = m_Ghost = null; m_Placed = false; Release(); base.OnStopRunning(); }
        /// <summary>Nothing is held or turned any more, whatever the buttons do. Without that a turn that was cut off kept the next preview away until the next right click, and a pull went on with another type that doesn't have that size.</summary>
        private void Release() { m_Dragged = m_Under = null; m_Grip = null; m_TurnFrom = null; m_Turned = m_Click = m_Still = false; }

        public override void InitializeRaycast()
        {
            if (m_Razes) { m_Bulldozer.InitializeRaycast(); return; }
            base.InitializeRaycast();
            m_ToolRaycastSystem.typeMask = TypeMask.Terrain | TypeMask.Net; m_ToolRaycastSystem.netLayerMask = Layer.Road; m_ToolRaycastSystem.raycastFlags |= RaycastFlags.SubElements;
        }

        private static float Now => UnityEngine.Time.realtimeSinceStartup;

        /// <summary>The plans are for something else from now on.</summary>
        private void Forget() { Changes(null); m_KindSaid = null; m_Patience.Stop(); m_Drawn = null; m_Reached = m_Else = null; m_Outline = null; m_Sketch.Forget(); m_SketchedAt = null; m_Wait.Stop(); m_Span.Stop(); m_Steady.Forget(); m_Apart.Forget(); m_ArrowsFrom = null; m_Planner.Stop(); m_Planner.ForgetMarks(); m_Marked = null; choice.LetGo(); choice.ForgetOwn(); choice.ForgetLanes(); m_Trials.Clear(); m_Steps.Clear(); Remade(); m_Taking = null; Laid = null; m_Old = null; m_Asked = null; Change(); }
        private void Change() { m_Changed = true; m_MovedAt = Now; }

        // ---- what the panels show and set ----

        private bool m_Advanced;
        /// <summary>A click has placed it: it stays there and can be shaped, and the Build button builds it. Until then it follows the pointer.</summary>
        internal bool Placed => m_Placed;
        /// <summary>The panel shows every setting instead of the few that matter most.</summary>
        internal bool Advanced => m_Advanced;
        /// <summary>The plan whose values the panel shows: until a question has its answer, the one before.</summary>
        internal Drawn Last => Plan ?? m_Old;
        /// <summary>How far a setting can go while the others stay, or null.</summary>
        internal double[] Marks(string name, out bool fresh) { fresh = false; return m_Placed ? m_Planner.Marks(name, out fresh) : null; }
        internal bool Searching => m_Planner.Waited || m_Aim != null && !Fresh;
        /// <summary>Its panel shows. Not while the interface is hidden: it runs on then, see StaySystem, but takes no clicks and keys.</summary>
        internal bool Active => m_ToolSystem.activeTool == this && !Hidden;
        private bool Hidden => (m_ToolRaycastSystem.raycastFlags & RaycastFlags.FreeCameraDisable) != 0;
        internal Aim Target => m_Aim;
        /// <summary>The plan to show. Where nothing fits it is the one that comes nearest: the game marks in red what it does not take, and it can be shaped like any other.</summary>
        internal Drawn Plan => m_Dragged != null ? m_Live : m_Trials.Now ?? (m_Relax ? null : m_Planner.Near);
        /// <summary>The plan that the handles and arrows are at: when there is none for the last change, the one before, so that there is a way back.</summary>
        private Drawn Shaped => !Fresh ? null : Plan ?? (Refused != null && Last != null && Last.aim.Near(m_Aim) ? Last : null);
        /// <summary>The plan is for the place and the settings that count now.</summary>
        internal bool Fresh => m_Aim != null && !m_Changed && !m_Cut && m_Aim.Same(m_Asked);
        internal bool Shown => Fresh && m_Preview != null && m_Preview == Plan && m_Frames >= 3;
        /// <summary>One that breaks rules can be built where the game takes it, as long as every road ends where it should.</summary>
        /// <summary>The game takes the plan, but it goes beyond this setting, which the player has locked: then it can't be built.</summary>
        internal string Over => Shown && GetAllowApply() && Plan.joined && Refused == null ? Limit(Plan) : null; // or the panel would name another reason than the text beside the mouse
        /// <summary>Nothing about the shape on the map will change by itself any more: it is not searched for, and nothing is dragged or gives way. Only such a one can be built.</summary>
        internal bool Settled => !m_Placed || Calm.s_Like != Calm.Like.Now || m_Dragged == null && !m_Relax && !m_Planner.Waited && m_Trials.Settled;
        internal bool Buildable => Settled && Shown && GetAllowApply() && Plan.joined && Limit(Plan) == null;
        /// <summary>The game takes the plan that is shown and draws it as any other, and still it can't be built: a road does not end where it should, or it goes beyond a lock. What the game itself refuses it marks in red.</summary>
        internal bool Barred => Settled && Shown && GetAllowApply() && !Buildable;
        /// <summary>
        /// The map shows only what will be there after Build, see ResultView.cs: whenever a shape is shown, also a red one. Until 1 January 2027 the old roads came back beside one that was red for 0.3 s, and the owner saw them
        /// "both as untouched and touched". A shape whose way is free again hides them before it is drawn, so nothing blinks.
        /// </summary>
        internal bool ShowsResult => !m_Razes && m_Taking == null && (m_Preview != null || m_Ghost != null || m_Bare != null);
        /// <summary>With lines instead of roads during a pull: the shape whose old roads are out of the way meanwhile. Only what goes is laid then, which costs little, and none of the new roads.</summary>
        private Drawn m_Bare;

        private JobHandle Bare(Drawn plan, JobHandle deps)
        {
            if (plan.remove.Count == 0 || !Alive(plan)) return Clear(deps);
            if (m_Bare != null && (m_Bare == plan || m_Bare.remove.Count == plan.remove.Count && new HashSet<Id>(m_Bare.remove).SetEquals(plan.remove))) { m_Bare = plan; applyMode = ApplyMode.None; return deps; }
            deps = Clear(deps); var cb = m_Barrier.CreateCommandBuffer(); foreach (var id in plan.remove) Definitions.Remove(EntityManager, cb, Definitions.To(id)); m_Bare = plan; return deps;
        }

        /// <summary>The preview that stands at rest with its traffic rules, for ResultArrowsSystem. Null rules: it has none, or still glides.</summary>
        internal void Ruling(out Drawn plan, out Rules rules, out bool realistic, out bool tidy) { plan = m_Preview; rules = m_Preview == null || m_Ghost != null || m_Bare != null ? null : m_Rules; realistic = choice.realistic; tidy = choice.tidy; }
        /// <summary>The arrows on the road were left out while something was pulled, so the same shape is laid once more afterwards.</summary>
        internal bool unmarked;
        private Drawn m_LimitOf;
        private string m_Limit;
        /// <summary>A lock that is set or opened starts a new search, so the answer holds for as long as the plan does.</summary>
        private string Limit(Drawn plan) { if (plan != m_LimitOf) { m_LimitOf = plan; m_Limit = Caution.Limit(plan, choice.Locked); } return m_Limit; }
        internal bool JustBuilt => m_BuiltAt != null;
        /// <summary>What has happened right here, as the name of a text, or null once the pointer has gone on. lost: zoned buildings that don't come back.</summary>
        internal string Done(out int lost) { lost = m_Lost; return m_BuiltAt == null ? null : m_Said ?? "BUILT"; }
        internal int Price => m_Price;
        internal int Zoned => m_Zoned;
        internal int Variant => choice.type == null && m_Trials.Plans.Count > 1 ? (choice.variant - 1) * Solving.kPlans + m_Trials.Which + 1 : choice.variant;
        internal string Tile => m_Prefab?.tile.title;
        internal string TileType => m_Prefab?.tile.type;
        internal Reason Refused { get { var r = Fresh ? m_Planner.Refused : null; return r == null || m_Relax || m_Dragged != null || m_Trials.Now != null ? null : choice.layers != 0 && choice.Layer != Last?.layers ? r.Ordered() : !choice.Lifts(Last) ? r.Lifted() : r; } }
        /// <summary>The bend of the side that is dragged, as in Choice, or null while its end was not pulled to the side.</summary>
        internal double? Bending => (m_Dragged?.knob == Drawn.kBend) && m_Bending ? m_BendNow : (double?)null;
        /// <summary>The angle between the two roads while the end of one is pulled to the side, or null.</summary>
        internal double? Swung => m_Dragged is Drawn.Handle h && !h.turns && Turns(h) && m_Bending ? choice.angle : (double?)null;
        /// <summary>The point under the pointer bends a side of a road.</summary>
        internal bool CanBend => (m_Dragged ?? m_Under)?.knob == Drawn.kBend;
        /// <summary>Pulled to the side it turns its leg, or its road.</summary>
        internal bool CanTurn => (m_Dragged ?? m_Under) is Drawn.Handle h && Turns(h);
        private bool Turns(Drawn.Handle h) => h.turns || Snap.s_Swings && Legs == Legs.Straight && h.Swings;
        /// <summary>The end under the pointer bends its whole side when it is pulled to the side.</summary>
        internal bool CanArc => (m_Dragged ?? m_Under) is Drawn.Handle h && Legs == Legs.Curve && m_Aim != null && choice.Bends(m_Aim, h);
        /// <summary>With Shift only the road beyond the ramps bends. The arm of a Y can't do that, there it only changes this end.</summary>
        internal bool CanLead => (m_Dragged ?? m_Under) is Drawn.Handle h && Legs == Legs.Curve && Plan != null && choice.Leads(Plan, m_Aim, h);
        internal string Knob => (m_Dragged ?? m_Under)?.knob;
        internal bool Dragging(out string knob, out double value) { knob = m_Dragged?.knob; value = 0; if (m_Dragged == null) return false; value = OverRamp ? m_Live != null && m_Live.pulls.TryGetValue(m_Dragged.Value.track, out var p) ? p.tightest : 0 : Dragged(); return true; }
        internal bool OverHandle => m_Under != null;
        /// <summary>A ramp itself is under the pointer, or it is dragged.</summary>
        internal bool OverRamp => (m_Dragged ?? m_Under)?.knob == Pull.kAside;
        /// <summary>The handle under the pointer, or the one that is dragged, is at the end of a road.</summary>
        /// <summary>It is a point of the line that says how far the roads look at the land.</summary>
        internal bool AtLook => (m_Dragged ?? m_Under)?.knob == Lookout.kSet;
        internal bool AtStub => (m_Dragged ?? m_Under)?.knob == Settings.kStub;
        /// <summary>The number for the text of an arrow at a road end: how high or deep it leads, or how far the end has to be pulled out first.</summary>
        internal int ArrowMetres => m_Over is Drawn.Arrow a ? a.off ? a.lacks : (int)Math.Round(Math.Abs(a.height ?? 0)) : m_Grey?.lacks ?? 0;
        /// <summary>Why the grey arrow under the pointer can't be clicked, or null.</summary>
        internal string OverGrey => m_Near == null ? null : m_Grey?.no;
        private Drawn.Arrow? m_Grey;
        internal bool OverArrow(out string text) { text = m_Over == null ? null : Reason.Arrow(m_Over.Value); return m_Over != null; }
        /// <summary>The handle under the pointer, or the one that is dragged, stands for its ramp alone.</summary>
        internal bool Alone => One(m_Dragged ?? m_Under);
        /// <summary>Whether this handle could stand for one ramp.</summary>
        internal bool CanAlone => (m_Dragged ?? m_Under)?.own != null;
        /// <summary>Only with Shift held. A size of its own from before doesn't count: a plain pull moves all of its kind (owner, 27 December 2026).</summary>
        private bool One(Drawn.Handle? h) => h?.own != null && m_Alone;

        /// <summary>From now on the sizes of the plan that is shown stay. Always true.</summary>
        private bool Hold(bool one = false) { var plan = Shaped; if (plan != null) choice.Hold(plan, one); return true; }

        internal void Set(string name, double v)
        {
            if (name == "bulldozer") { Bulldoze(v > 0.5); return; }
            // Undo knows only the interchange, and whoever clicks it now means what was bulldozed. What the pointer is on and the size of the panel change nothing; anything else goes on with the interchange.
            if (m_Razes) { if (name == "undo") return; if (name != "advanced" && !name.StartsWith(kPoint, StringComparison.Ordinal)) Bulldoze(false); }
            if (name == "undo") { Undo(); return; } if (name.StartsWith(kType, StringComparison.Ordinal)) { Enter(name.Substring(kType.Length), v); return; }
            // Until a click has placed it nothing is being shaped, so there is nothing to take back. To let it follow the pointer again is a change like any other.
            bool step = m_Placed && name != "advanced" && name != "build" && !(name == "placed" && v > 0.5) && !name.StartsWith(kPoint, StringComparison.Ordinal);
            if (step && Holding) return; if (step) Begin(name); Put(name, v); if (step) End(!m_Exact && Steps.Slides(name));
        }

        /// <summary>The slider that stopped last, because a ramp or road end with a size of its own can go no further. Until something else changes.</summary>
        private string m_Ended;
        /// <summary>The text for that, or null.</summary>
        internal string Ended => m_Ended == null || choice.Owned(m_Ended).Count == 0 ? null : m_Ended == Settings.kStub ? "END_LIMIT" : "RAMP_LIMIT";

        /// <summary>A point is held, or the right button turns the interchange. Until that is let go no other change counts: a second one would take the place of the first in what Undo knows.</summary>
        private bool Holding => m_Dragged != null || m_TurnFrom != null || m_Grip != null;

        private void Put(string name, double v)
        {
            bool on = v > 0.5; if (name.StartsWith(kPoint, StringComparison.Ordinal)) { string row = name.Substring(kPoint.Length); if (on) m_Pointed = row; else if (m_Pointed == row) m_Pointed = null; return; }
            if (name != "advanced") { m_Ended = null; m_Relax = false; choice.Settle(); var began = Shaped; if (began != null) choice.Starts(began); }
            // One setting changes and the others stay. While it still follows the pointer every place needs other sizes, so there they are free.
            if (m_Placed && (name == "angle" || name == "highway" || name == "swap" || name == "avenue" || name == "lanes" || name == "through" || name == "roadLanes" || name == "gap" || name == "elevation" || name == "bend" || name == "secondBend" || name == "rotation" || name.IndexOf(':') > 0)) Hold(); if (name != "advanced") By(name.Substring(name.IndexOf(':') + 1));
            if (m_Placed && (name == "lanes" || name == "through" || name == "roadLanes" || name == "highway" || name == "avenue")) choice.Lanes(Shaped);
            switch (name)
            {
                case "placed": if (on == m_Placed || on && !CanPlace) return; if (on && !Fresh) { m_Aim = Look(m_Aim.at); m_MovedAt = Now - kRest; } m_Placed = m_New = on; m_Tries = false; m_Pointed = null; m_Steady.Forget(); m_Apart.Forget(); m_ArrowsFrom = null; if (m_Dragged != null) Change(); m_Dragged = null; m_Under = null; if (!on) { m_Pointer = null; choice.LetGo(); m_Reached = m_Else = null; m_Wait.Stop(); } else Noted(name); return;
                case "advanced": m_Advanced = on; return;
                case "build": m_BuildNow = true; return;
                // The same plan is shown again, now with or without the signs for turns that nobody should make.
                case "tidy": choice.tidy = on; m_Preview = null; return; case "realistic": choice.realistic = on; m_Preview = null; return;
                case "variant":
                    // With all types there are several plans for one question: go through those first.
                    if (choice.type == null && m_Trials.Step((int)v)) return;
                    if (choice.variant + (int)v < 1) return; choice.variant += (int)v; choice.LetGo(); break;
                case "flip": choice.TurnOver(m_Aim, Last, m_Placed); m_Planner.ForgetMarks(); break;
                case "rotation": if (Tied) return; choice.rotation = Choice.Turn(v); break;
                case "angle": choice.angle = Math.Max(choice.LeastAngle, Math.Min(choice.MostAngle, v)); break;
                case "spokes": choice.spokes = (int)v; choice.LetGo(); choice.ForgetOwn(); m_Planner.ForgetMarks(); break;
                case "highway": Widen((int)v); break;
                case "swap": if (m_Aim != null && m_Aim.Uneven) choice.SwapSides(m_Aim); break;
                case "avenue": choice.avenue = on; break;
                case "lanes": choice.SetLanes((int)v, m_Aim); break;
                case "through": choice.through = (Through)Math.Max(0, Math.Min(2, (int)v)); break;
                case "roadLanes": choice.roadLanes = Math.Max(1, Math.Min(Choice.kRoads.Length, (int)v)); break;
                case "gap": choice.gap = v <= 0 ? (double?)null : Math.Min(80, v); break;
                case "elevation": double was = choice.elevation; choice.Raise(on, World.GetOrCreateSystemManaged<NetToolSystem>().elevationStep); if (choice.elevation == was) return; break;
                case "bend": case "secondBend": choice.Bend(name == "secondBend", v); break;
                case "compact": choice.compact = on; choice.LetGo(); break; case "flow": choice.flow = on; choice.LetGo(); break; case "low": choice.low = on; choice.LetGo(); break;
                case "size":
                    // The lock itself changes nothing: closed it holds what is there, and opened it only lets go of it.
                    if (v <= 0 && choice.Across != null) { choice.Across = null; if (m_Placed) Hold(); return; }
                    if (v > 0 && choice.Across == null && Fresh && !m_Planner.Waited && Plan is Drawn now && !now.Broken && Math.Abs(now.across - v) < 1) { choice.Lock(now); return; }
                    choice.Size(v <= 0 ? (double?)null : v); break;
                case "auto": choice.auto = on; if (!on || !choice.Holds) return; choice.LetGo(); break;
                case "others": if (!choice.Holds) return; choice.LetGo(); break;
                case "snapRoads": choice.snapRoads = on; Repoint(); break; case "snapEnds": choice.snapEnds = on; m_New = on; return; // what is joined stays
                case "legs": Legs = v < 0.5 ? Legs.Straight : Legs.Curve; m_HandlesOf = null; m_Under = null; return; // it counts from the next pull on
                case "reset": choice.FreeAll(m_Aim); break;
                case "preset":
                    var squares = Preset.Of(choice.IsMixed ? m_Prefab?.tile.type : choice.type?.name); if (v < 0 || v >= squares.Count || !Suits(squares[(int)v])) return;
                    choice.Take(squares[(int)v]); Show(choice.type.name); m_Planner.ForgetMarks(); break;
                // Only the land beside the roads changes, so the plan stays.
                case "fix:" + Ditch.kSides: choice.Fix(Ditch.kSides, v); return; case "free:" + Ditch.kSides: choice.Free(Ditch.kSides); return;
                default:
                    if (name.StartsWith("fix:", StringComparison.Ordinal)) { if (!choice.Slide(name.Substring(4), v, Last, out bool ended, m_Exact && !Whole(name.Substring(4)) ? Choice.kFine : 0)) return; if (ended) m_Ended = name.Substring(4); }
                    else if (name.StartsWith("free:", StringComparison.Ordinal)) choice.Free(name.Substring(5)); else return;
                    break;
            }
            // Where the change does not fit with the others as they are, those that the player has not set give way, only as much as needed: see Choice.Again.
            m_Relax = choice.Holds; Change(); m_SetAt = Now; m_Span.Begin(Now);
            if (name != "variant") m_MovedAt -= name == "rotation" ? 0 : kRest; // a click has rested already
            if (name == "highway" || name == "swap" || name == "avenue" || name == "lanes" || name == "through" || name == "roadLanes" || name == "compact" || name == "reset") Repoint();
        }

        /// <summary>Lights the tile of a type in the road menu, without starting anew as a click on it does. For two tiles that are one interchange.</summary>
        private void Show(string type)
        {
            var to = type == null ? Catalog.Tiles.First(t => t.type == null) : (choice.rural ? Catalog.Rural.FirstOrDefault(t => t.type == type) : null) ?? Catalog.Of(type); if (m_Prefab == null || to == null || m_Prefab.tile == to || !World.GetOrCreateSystemManaged<PrefabSystem>().TryGetPrefab(new PrefabID(nameof(InterchangePrefab), to.Prefab), out var p) || !(p is InterchangePrefab tile)) return;
            m_Prefab = tile; m_ToolSystem.EventPrefabChanged?.Invoke(tile);
        }

        // ---- taking back ----

        private readonly Steps m_Steps = new Steps();
        private const string kSwitch = "switch";
        /// <summary>Everything that the player has set and joined, and which of several solutions is shown.</summary>
        private string Told() => choice.Told() + "\n" + m_Placed + " " + m_Trials.Which + " " + m_Aim?.Told();

        /// <summary>Notes how everything is now, right before a change. plan: what is shown, if it is known already.</summary>
        private void Begin(string name, Drawn plan = null)
        {
            Changes(name == "drag" ? m_Dragged?.knob : name);
            m_Ended = null; m_New = m_Tries = false; m_Outline = null; m_Sketch.Forget(); m_SketchedAt = null; if (name != "drag") Noted(name); m_Follow = name != "arrow"; m_KindSaid = null; m_Reached = m_Else = null; m_Wait.Stop();
            var back = choice.Keep(); var aim = m_Aim; bool placed = m_Placed; string tile = m_Prefab?.tile.type; plan = plan ?? (Fresh ? m_Trials.Now : null); var plans = plan == null || plan != m_Trials.Now ? null : m_Trials.Plans.ToList();
            // The search may have found nothing that fits, and what came nearest was taken by the game all the same: then it is not among the plans, and without it nothing would come back.
            if (plans != null && !plans.Contains(plan)) plans.Insert(0, plan);
            m_Start = () =>
            {
                // The size lock comes back as it was, also where the size that was asked for had no room: what stands now is no new change that could move it (Choice.Stands).
                m_Lately = Settings.kSize; back(); choice.NoKin(); if (tile != null) Show(tile); m_Aim = aim; m_Placed = placed; m_Pointer = aim?.at; m_Dragged = m_Under = null; m_Reached = m_Else = null; m_Wait.Stop(); m_Over = null; m_TurnFrom = null; m_Grip = null; m_Turned = m_Relax = m_Click = false; m_KindSaid = null; m_ArrowsOf = m_Marked = null;
                m_Planner.Stop(); m_Planner.ForgetMarks(); m_Old = plan ?? m_Old; m_Trials.Clear(); Change(); m_MovedAt -= kRest;
                // What was shown comes back at once and is just the same. Where it was still searched for, or the city has changed, the search begins again.
                if (plans == null || !Alive(plan)) return; m_Asked = aim; m_Changed = m_Cut = false; m_Round = 0; m_Trials.Take(plans, true); m_Trials.Step(plans.IndexOf(plan) - m_Trials.Which);
            };
            m_Steps.Begin(name, Told(), m_Start);
        }
        /// <summary>A question that this tool has asked wrongly must not empty the map: then the last change is taken back, once, and the shape from before stays.</summary>
        private void Mend()
        {
            var no = m_Dragged != null || !m_Placed || !Fresh || m_Planner.Waited ? null : m_Planner.Refused; if (no?.said == null || !no.said.StartsWith("settings: ", StringComparison.Ordinal) || m_Start == null || m_Start == m_Mended) return;
            Mod.log.Warn("tool, a wrong question: " + no.said); m_Mended = m_Start; m_Start();
        }
        private Action m_Mended;
        /// <summary>Puts everything back to how it was right before the last change began.</summary>
        private Action m_Start;
        private void End(bool slides = false) => m_Steps.End(Told(), Now, slides);

        /// <summary>What Undo would take back now: "step" for the last change to what is being shaped, "built" for the interchange that was built last, or null for nothing.</summary>
        internal string Undoes => m_Razes || m_Grip != null || m_Dragged != null || m_TurnFrom != null || m_Taking != null ? null : m_Steps.Any ? "step" : !m_Placed && m_Undo.Last != null ? "built" : null;

        private void Undo()
        {
            m_Ended = null; Changes(null); string what = Undoes; if (what == "step") m_Steps.Back(); if (what != "built") return;
            var last = m_Undo.Last; m_Planner.Stop(); m_Aim = null; m_Pointer = null; m_BuiltAt = null; Forget(); m_Taking = last; m_Frames = 0;
        }

        private UndoSystem m_Undo;
        /// <summary>The game's own system that joins two roads of one type into one. While this tool shows something it is off: otherwise it joins new roads with old ones, and to take them back they would have to be cut again.</summary>
        private NodeReductionSystem m_Joiner;
        /// <summary>The interchange that is being taken back, and the roads that come back for it. That goes over some frames, as with everything that the game shows first.</summary>
        private UndoSystem.Entry m_Taking;
        internal List<UndoSystem.Old> Laid { get; private set; }
        /// <summary>Frames until the game's no to the way back is taken for good.</summary>
        private const int kPatience = 60;
        private string m_Said;
        private int m_Lost;

        /// <summary>The game refuses the way back and still shows why. For the test mode.</summary>
        partial void NotBack(ref string marked);
        /// <summary>The one that is taken back once more, on land that is as before it already. When the game refuses that too, the land goes back to how it was made.</summary>
        private UndoSystem.Entry m_Level;
        /// <summary>The interchange stays after all, also because the player picked something else meanwhile: its land comes back.</summary>
        private void Remade() { if (m_Level != null) m_Undo.Land(m_Level, true); m_Level = null; }
        /// <summary>In a build with GameTest: something is pulled, let go or changed, and a frame has gone by. For how long the player waits, see src/Test/Waiting.cs.</summary>
        partial void Noted(string what);
        partial void Timed();
        /// <summary>In a build with GameTest: what the game marks in a plan that it refuses, for the log.</summary>
        partial void Refusing(ref string marked);

        /// <summary>Asks the game for the city as it was, and builds that as soon as the game has worked it out. All of it or nothing.</summary>
        private JobHandle TakeBack(JobHandle deps)
        {
            var one = m_Taking; m_BuildNow = false; Action<string> end = said => { m_Taking = null; Laid = null; m_BuiltAt = one.plan.aim.at; m_Said = said; m_Lost = said == "UNDONE" ? one.zoned : 0; Change(); };
            if (Laid == null)
            {
                if (m_Level != null && ++m_Frames < kPatience) { applyMode = ApplyMode.None; return deps; } // until the game counts with the other heights
                deps = Clear(deps); var back = m_Undo.Lay(one, m_Barrier.CreateCommandBuffer(), new City(MainThreadSystem.Instance)); if (back == null) { m_Level = null; m_Undo.Forget(one); end("UNDO_GONE"); return deps; }
                Laid = back; m_Frames = 0; return deps;
            }
            applyMode = ApplyMode.None; if (++m_Frames < 6) return deps;
            // A refusal counts only when it stays: the game may still be at work on a large interchange.
            if (!GetAllowApply() && m_Frames < kPatience) return deps;
            if (!GetAllowApply())
            {
                // The old roads are laid on the land as it is now. Where that was raised or dug out for the interchange, the game may refuse them for it (owner, 29 December 2026: a Single point on raised land), so once more on the old land.
                string marked = ""; NotBack(ref marked); if (m_Level == null && m_Undo.Land(one, false)) { Mod.log.Info("Undo: the game refuses it" + marked + ", so once more with the land as it was before"); m_Level = one; Laid = null; m_Frames = 0; return Clear(deps); }
                Remade(); Mod.log.Warn($"Undo: the game refuses it{marked}, so {one.plan.type} stays"); end("UNDO_NOT"); return Clear(deps);
            }
            m_Level = null; m_Undo.Taken(one, Laid); applyMode = ApplyMode.Apply; m_Seed++; end("UNDONE"); return DestroyDefinitions(m_Definitions, m_Barrier, deps);
        }

        /// <summary>Looks again at what is under the same place.</summary>
        private void Repoint() { if (m_Aim != null) m_Aim = Again; }
        /// <summary>The same place looked at once more, after another setting.</summary>
        private Aim Again { get { var a = Look(m_Aim.at); return m_Aim.own ? a.Keep(m_Aim, choice) : a; } }

        private Aim Look(V p) => Aim.At(new City(MainThreadSystem.Instance), p, choice, m_Aim);

        // ---- each frame ----

        /// <summary>A fault closes the tool. Only for the test in the game, see src/Test.</summary>
        partial void Broke(Exception e);

        protected override JobHandle OnUpdate(JobHandle deps)
        {
            if (!MainThreadSystem.InCity || m_Prefab == null) { Rest(); m_Razes = false; return Clear(deps); }
            var all = System.Diagnostics.Stopwatch.StartNew(); Pace.Begin(); try { return Raze(ref deps) ? deps : Step(deps); }
            catch (Refusal e) { Mod.log.Warn("tool: " + e.Message); Forget(); return Clear(deps); }
            catch (Exception e) { Mod.log.Error(e, "tool"); Broke(e); Forget(); m_ToolSystem.activeTool = m_DefaultToolSystem; return Clear(deps); }
            finally { Pace.Lap("the shape"); Pace.Add(Pace.Part.Builder, all); }
        }

        /// <summary>Where the preview has traffic lights that the game would not put there, and where it has none of the game's own (dark). Null without a preview. For ResultLightsSystem.</summary>
        internal List<(P at, bool dark)> Lamps { get; private set; }
        private Drawn m_LampsOf; private HashSet<int> m_LampsOn, m_LampsOff;

        /// <summary>The same traffic lights as after Build. A shape that glides has those of the last one that stood still, until it stands still itself.</summary>
        private void Light(Drawn show, bool still, Func<P, P> move)
        {
            if (still || m_LampsOf == null || m_LampsOf != show && !(m_LampsOf.aim != null && show.aim != null && m_LampsOf.type == show.type && m_LampsOf.aim.Same(show.aim) && m_LampsOf.rotation == show.rotation)) { Rules.Lamps(show, still ? m_Rules : null, choice.realistic, choice.tidy, OtherMod.Traffic.On, out m_LampsOn, out m_LampsOff); m_LampsOf = show; }
            Lamps = m_LampsOn.Union(m_LampsOff).Where(i => i < m_LampsOf.nodes.Count).Select(i => (move(m_LampsOf.nodes[i].at), m_LampsOff.Contains(i))).ToList();
        }

        private JobHandle Clear(JobHandle deps) { m_Preview = m_Ghost = m_Bare = null; m_Making = null; unmarked = false; Land = null; Ditch = null; Banks = null; Lamps = null; m_Price = m_Zoned = 0; applyMode = ApplyMode.Clear; return DestroyDefinitions(m_Definitions, m_Barrier, deps); }

        private JobHandle Step(JobHandle deps)
        {
            if (m_Joiner.Enabled) m_Joiner.Enabled = false; if (m_Taking != null) return TakeBack(deps);
            // A pull on what "Best fit" found chose its type (see Choice.Drag), and taking that back gives it up again: the menu goes along once the mouse is free.
            if (m_Dragged == null && m_Prefab.tile.type == null != (choice.type == null)) Show(choice.type?.name);
            if (Sheet.Tight != OptionsPage.Tight)
            {
                Sheet.Tight = OptionsPage.Tight; m_Planner.ForgetMarks(); m_Marked = null; if (!Sheet.Tight) { choice.Raise(); Change(); } // what is shown stays when more is allowed
            }
            bool panel = (m_ToolRaycastSystem.raycastFlags & RaycastFlags.UIDisable) != 0, over = !panel && (m_ToolRaycastSystem.raycastFlags & RaycastFlags.DebugDisable) == 0; if (hand != null) { panel = false; over = true; } if (Hidden) { panel = true; over = false; }
            // On its way to a panel the pointer passes over the map. What the panels show and set is for the place where it rested last.
            if (panel && !m_OnPanel && !m_Placed && m_TurnFrom == null && m_Asked != null) { m_Aim = m_Asked; m_MovedAt = Now - kRest; if (Plan == null) m_Changed = true; }
            m_OnPanel = panel;
            bool hit = GetRaycastResult(out Entity _, out RaycastHit ray, out bool stale) && over; if (hand != null && (hit = hand.at != null)) ray.m_HitPosition = Definitions.To(hand.at.Value); var news = m_Planner.News(out bool done);
            // What is drawn already stays the same object, so that it is not drawn again.
            if (news != null && m_Preview != null) { int i = news.FindIndex(p => p.key == m_Preview.key); if (i >= 0) news[i] = m_Preview; }
            if (m_Dragged != null && m_LiveFor != null) { var got = news?[0] ?? m_Planner.Near; bool worse = Calm.s_Like == Calm.Like.Now && got != null && got.Broken && m_Live != null && !m_Live.Broken; bool evens = got != null && choice.Evens(got); if (evens) { Live(); got = null; worse = done = false; } if (got != null && choice.Outdone(got)) { got = null; m_Outdone = true; worse = false; } if (got != null && choice.Unfolds(got)) Live(); else if (worse) Refuse(); else if (got != null) { if (!m_Halves) m_Unbent = null; m_Live = got; Reached(); m_GoodSize = m_AskedSize; m_GoodBend = m_AskedBend; m_GoodBy = m_AskedBy; m_GoodEnd = m_AskedEnd; m_GoodTo = m_AskedTo; m_None = false; if (m_Halves) m_Stuck = done; if (done && choice.Learn(got)) Live(); } else if (done && (m_Planner.Refused != null || m_Outdone)) { if (choice.Unlearn(m_Planner.Refused?.said, true)) Live(); else if (!Gives()) Refuse(); } }
            else if (news != null || done && !m_Trials.Done) m_Trials.Take(news, done);
            if (stale) m_Bare = null; if (stale && m_Preview != null) { m_Preview = null; m_Changed = true; } // the city changed under it

            bool pressed = over && (hand?.Press() ?? applyAction.WasPressedThisFrame()); bool key = OptionsPage.FreezePressed && !Hidden && !Holding && Counts("key");
            if (m_Swallows && (m_Swallows = Pressed)) pressed = false; // that one was the bulldozer's
            // From here on a press is one that counts. The game may keep one with Shift or Ctrl for itself: see Drag.
            m_Twice = over && hand == null && (pressed || Beside()) && !Counts("map"); if (m_Twice) pressed = false;
            // A click and the key do the same, and the key also with the pointer over a panel, and back again. Only the Build button builds.
            if ((pressed && hit || key) && !m_Placed && CanPlace) { if (hit && !Fresh) m_Aim = Look(new V(ray.m_HitPosition.x, ray.m_HitPosition.z)); Set("placed", 1); pressed = false; }
            else if (key && m_Placed) Set("placed", 0);
            // A slope that is lit takes the click, as with the points: what was on the screen when it came. A point that is still sliding there after the camera has moved must not.
            if (pressed && hit && m_OnSlope && m_Placed && !Holding) Take(new V(ray.m_HitPosition.x, ray.m_HitPosition.z));
            Pace.Lap("answers"); if (m_Grip != null && m_Placed) { Drag(hit ? new V(ray.m_HitPosition.x, ray.m_HitPosition.z) : (V?)null); pressed = false; }
            else if (m_Placed) pressed = Drag(hit ? new V(ray.m_HitPosition.x, ray.m_HitPosition.z) : (V?)null, pressed && m_TurnFrom == null); else { m_Under = m_Early = m_Soon = null; m_Over = null; }
            Light(over && hit ? new V(ray.m_HitPosition.x, ray.m_HitPosition.z) : (V?)null, pressed); Turn(over); Point(hit, ray, pressed); if (m_Dragged != null && !m_Click && !m_Still && Calm.s_Like != Calm.Like.First) Follow(false); Ask();

            Pace.Lap("slopes and place"); Mend(); Timed(); Late(); if (choice.Switching && Fresh && !m_Planner.Waited) Switched();
            else if (m_Placed && m_Dragged == null && Fresh && !m_Planner.Waited && m_Trials.Done && (m_Trials.Now != null || m_Planner.Refused != null && !(m_Relax && choice.NewLanes) /* there other sizes give way first */) && choice.Evens(m_Trials.Now, true)) { Change(); m_MovedAt -= kRest; if (m_Wait.On && MayGoOn) m_Wait.Begin(Now); }
            else if (m_Relax && Fresh && !m_Planner.Waited) { m_Relax = !Firmly && choice.Again(m_Planner.Refused == null ? m_Trials.Now ?? m_Planner.Near : null, m_Planner.Refused?.said, !m_Wait.On && m_Span.Over(Now)); if (m_Relax) { Change(); m_MovedAt -= kRest; if ((choice.Grew || choice.Learnt) && m_Wait.On && MayGoOn) m_Wait.Begin(Now); } }
            // With "Auto change all" nothing is held, so Again has no say, and a ramp with a size of its own goes along here.
            else if (!m_Relax && !choice.Holds && m_Placed && m_Dragged == null && Fresh && !m_Planner.Waited && m_Trials.Done && (m_Trials.Now == null || m_Trials.Now != m_Learned)) { m_Learned = m_Trials.Now; if (m_Learned != null ? choice.Learn(m_Learned) : m_Planner.Refused != null && choice.Unlearn(m_Planner.Refused.said)) { Change(); m_MovedAt -= kRest; if (m_Learned != null && m_Wait.On && MayGoOn) m_Wait.Begin(Now); } }
            Connect(); Return(); Lock(); Weigh(); var why = Refused; if (why != null && why.said != m_Told) { m_Told = why.said; Mod.log.Info($"Nothing fits: {why.said ?? why.title}{(choice.Holds ? " (with the other sizes held)" : "")}"); }
            Pace.Lap("settings"); var plan = Fresh && !m_Turned ? Plan : null; Suit(); Mark(plan); Touch(plan); Pace.Lap("squares and ranges"); Paint(plan); Pace.Lap("drawing points");
            bool build = m_BuildNow && Shown && plan == m_Preview; m_BuildNow = false;
            if (build && Buildable)
            {
                applyMode = ApplyMode.Apply; m_BuiltAt = m_Aim.at; if (m_Rules != null) World.GetOrCreateSystemManaged<RulesSystem>().Add(plan, m_Rules, choice.realistic, choice.tidy); m_Said = null; UndoSystem.Entry note = null; try { note = m_Undo.Note(plan, new City(MainThreadSystem.Instance), m_Zoned); } catch (Exception e) { Mod.log.Error(e, "undo, before building"); }
                if (Ditch != null) try { if (!Ditch.Wet(choice.Sides, new City(MainThreadSystem.Instance).Water)) Digging.Dig(World, Ditch, choice.Sides, note?.land); } catch (Exception e) { Mod.log.Warn("tool, ditch: " + e); }
                if (m_BanksMade > 0) { Mod.log.Info(FormattableString.Invariant($"Banks: {(Banks == null ? 0 : Banks.Set.Count(x => x))} of {plan.roads.Count} roads on shaped land, worked out {m_BanksMade} times, {m_BanksSum / m_BanksMade:0.0} ms on average, at most {m_BanksMost:0.0} ms")); m_BanksMade = 0; m_BanksSum = m_BanksMost = 0; } if (Banks != null && Banks.Any) try { Digging.Dig(World, Banks, note?.land); } catch (Exception e) { Mod.log.Warn("tool, banks: " + e); } m_Seed++; Mod.log.Info($"Built: {plan.type}, {plan.roads.Count} roads, {plan.remove.Count} replaced");
                m_Placed = false; m_Preview = m_Ghost = null; m_Aim = null; Forget(); return DestroyDefinitions(m_Definitions, m_Barrier, deps);
            }
            if (Lines && (plan ?? Last) != null) return Bare(plan ?? Last, deps); if (m_Bare != null) deps = Clear(deps);
            // An end of a road that lies far from where it lay goes there in a glide. Only what is drawn glides: plan is worked out already. An end that is pulled itself stays at the pointer.
            var next = m_Patience.Now(plan, m_Dragged != null, Now); if (next != plan && next == m_Drawn) { applyMode = ApplyMode.None; return deps; } if (m_Dragged != null && plan != null && plan != m_Drawn) Calm.Live.jump = Math.Max(Calm.Live.jump, Calm.Jump(m_Drawn, plan)); m_Drawn = plan;
            var show = Calm.s_Glide && Calm.s_Like == Calm.Like.Now && plan != null && m_Placed && (m_Dragged == null || m_Snap == null) && m_Ghost == null && m_Preview != null ? m_Glide.Now(plan, m_Preview, Now) : plan; if (show == plan) m_Glide.Stop();
            // Other sides can have room elsewhere, so the game has to be told anew what lies on the ground.
            if (unmarked && m_Dragged == null && show == plan && plan == m_Preview) { unmarked = false; m_Preview = null; }
            if (show == m_Preview && show != null && (Banks == null || Banks.sides == choice.Sides) && (m_LandOf == Natural.Number || Natural.Number == 0 || show.remove.Count == 0))
            {
                m_Making = null; /* what is asked for is shown, so one that is still on its way is out of date */ applyMode = ApplyMode.None; if (show != plan) return deps; m_Frames++; if (m_Frames == 3 || m_Frames % 60 == 0) Count(); if (Shown && m_Frames >= 5 && !plan.Broken && m_Dragged == null) Judge(plan);
                return deps;
            }
            if (plan == null)
            {
                // Until this place has its own plan, the last one goes along with the pointer, as the game's own blueprint. At the same place it stays, so that
                // one sees what one shapes; one that breaks rules does only that.
                var ghost = Along(why); if (ghost == null) return Clear(deps);
                if (ghost == m_Preview && ghost.aim.Same(m_Aim) && ghost.rotation == choice.rotation) { applyMode = ApplyMode.None; return deps; } // it is drawn already
                Pace.Lap("the shape"); bool same = ghost == m_Ghost && (m_Aim.at - m_GhostAt).Length < 0.5 && choice.rotation == m_GhostTurn; if (same || m_Ghost != null && Now - m_GhostSince < kStep) { applyMode = ApplyMode.None; return deps; }
                deps = Clear(deps); var here = new City(MainThreadSystem.Instance); var move = ghost.To(m_Aim, choice.rotation); var moved = ghost.Moved(move); Land = LandOf(moved, here); Ditch = DitchOf(moved, here); Banks = BanksOf(moved, here); Pace.Lap("land of the shape"); Definitions.Write(EntityManager, m_Barrier.CreateCommandBuffer(), here, ghost, m_Seed, move); Pace.Lap("roads of the shape"); Light(ghost, false, move);
                m_Ghost = ghost; m_GhostMove = move; m_GhostAt = m_Aim.at; m_GhostTurn = choice.rotation; m_GhostSince = Now; return deps;
            }
            Making made = null;
            if ((m_Dragged != null || m_Grip != null || show != plan) && m_Preview != null && m_Ghost == null && Banks.For(show)) // the shape that stays when all is still comes at once
            {
                if (m_Making == null && Make(show) || m_Making != null && !m_Making.task.IsCompleted) { applyMode = ApplyMode.None; return deps; }
                made = m_Making; m_Making = null; if (made != null && (made.task.IsFaulted || !Alive(made.plan))) made = null; if (made != null) { show = made.plan; }
            }
            else m_Making = null;
            deps = Clear(deps);
            if (!Alive(plan)) { m_Changed = true; return deps; }
            var city = new City(MainThreadSystem.Instance); m_Rules = null;
            try { m_Rules = show != plan ? null : Rules.Of(plan, name => city.Named(name, out _), city.Left); } catch (Exception e) { Mod.log.Warn($"tool, rules of a plan that {(plan.Broken ? "does not fit" : "fits, it goes without them")}: {e}"); } // never worth losing the interchange: the tool would close
            if (made != null) { Land = made.land; m_LandOf = made.landOf; Ditch = null; Banks = made.task.Result; } else { Land = LandOf(show, city); Ditch = DitchOf(show, city); Banks = BanksOf(show, city); } Pace.Lap("land of the shape"); Definitions.Write(EntityManager, m_Barrier.CreateCommandBuffer(), city, show, m_Seed, p => p, choice.tidy ? m_Rules : null); Pace.Lap("roads of the shape"); Light(show, show == plan, p => p); m_Preview = show; m_Frames = 0; return deps;
        }

        /// <summary>While there is no plan for this place: the last one that goes along with the pointer or stays where it is, or null when none may.</summary>
        private Drawn Along(Reason why)
        {
            var ghost = m_Aim != null && why == null ? Plan ?? m_Old : null; return ghost == null || !(m_Aim.Free && ghost.aim.Free && !ghost.Broken) && !(ghost.aim.Same(m_Aim) && ghost.rotation == choice.rotation && Alive(ghost)) ? null : ghost;
        }

        /// <summary>The preview stands, and the game has said whether it takes it. When it took none of all plans, the search begins again elsewhere.</summary>
        private void Judge(Drawn plan)
        {
            bool fits = GetAllowApply(); if (fits && Ditch != null) { var city = new City(MainThreadSystem.Instance); if (m_Frames >= m_WetNext || choice.Sides != m_WetSides || Ditch != m_WetOf) { m_Wet = Ditch.Wet(choice.Sides, city.Water); m_WetOf = Ditch; m_WetSides = choice.Sides; m_WetNext = m_Frames + 60; if (m_Wet) Mod.log.Info(Ditch.raised ? "The raised land of this plan would lie in water" : "The ditch of this plan would fill with water"); } if (m_Wet) fits = false; }
            if (m_Placed && !m_Planner.Waited && !m_Changed) m_Known.Judged(choice, m_Asked, plan, fits);
            if (!m_Placed && fits && !plan.Broken && !m_Planner.Waited && !m_Changed) { m_Stood = plan; m_StoodFor = choice.Shaped(); }
            if (m_Trials.Judge(plan, fits) && !fits) { string marked = m_Wet && GetAllowApply() ? "; its raised land or ditch lies in water" : Signs(); Refusing(ref marked); Mod.log.Info($"The game refuses this plan{(Plan != plan ? ", so another one is shown" : "")}: {plan.type}, {string.Join(", ", plan.used.Select(u => FormattableString.Invariant($"{u.Key} {u.Value:0.#}")))}{marked}"); }
            // With all sizes held there is only one plan.
            if (!m_Trials.Stuck || m_Planner.Waited || choice.Holds || m_AskedFixed || m_Round >= kRounds) return;
            m_Round++; m_Trials.Again(); m_Planner.Start(choice.AskOn(m_Asked, m_Placed ? plan : null, false, kSeconds, m_Round), m_Asked, plan.rotation, m_Placed, null, choice.Like(m_Asked), placing: Lands(m_Placed ? plan : null), kept: m_Placed && choice.Holds && !choice.SaysOver, lands: Lies(m_Placed ? plan : null));
        }

        private bool Alive(Drawn plan) { var city = new City(MainThreadSystem.Instance); return plan.remove.All(city.Alive) && plan.nodes.All(n => n.joins == null || city.Alive(n.joins.Value)); }

        /// <summary>Not where nothing at all fits: there is nothing to shape there. While it is still searched for it can be placed.</summary>
        internal bool CanPlace => m_Aim != null && m_TurnFrom == null && !(Fresh && Plan == null && !m_Planner.Waited);

        /// <summary>Follows the pointer, and once placed it stays.</summary>
        private void Point(bool hit, RaycastHit ray, bool pressed)
        {
            // Where something was taken back the land is empty again: as soon as the pointer comes back from the panel the next one shows there.
            if (!hit) m_Off = true; else if (m_Off) { m_Off = false; if (m_Said == "UNDONE") m_BuiltAt = null; }
            if (!hit) { if (!m_Placed && m_TurnFrom == null && !m_OnPanel) { m_Aim = null; m_Pointer = null; } return; }
            var p = new V(ray.m_HitPosition.x, ray.m_HitPosition.z); if (Holding) return;
            if (m_BuiltAt != null) { if ((p - m_BuiltAt.Value).Length < kAway) return; m_BuiltAt = null; }
            float now = Now; bool moved = m_Pointer == null || (p - m_Pointer.Value).Length > 1.5;
            if (m_Placed)
            {
                m_Pointer = p; if (m_Aim != null) return; // a click beside the points must not move everything
                m_Aim = Look(p); if (!m_Aim.Same(m_Asked)) m_MovedAt = now - kRest; return;
            }
            if (moved) { m_Pointer = p; m_MovedAt = now; m_Aim = Look(p); }
        }

        private void Ask()
        {
            if (m_Aim == null) { Cut(); return; }
            if (Fresh || m_TurnFrom != null || m_Dragged != null || Now - m_MovedAt < kRest) { if (!Fresh) Cut(); return; }
            Found();
            if (m_Asked != null && !m_Aim.Same(m_Asked) && (m_Aim.at - m_Asked.at).Length > 2) { choice.LetGo(); m_Planner.ForgetMarks(); if (m_Aim.Joins(choice) != m_Asked.Joins(choice)) choice.ForgetOwn(); } // another place needs other sizes, and with the best type a road needs other types than a highway
            choice.between = choice.Between(m_Aim); m_Asked = m_Aim; m_Changed = m_Cut = false; m_Round = 0; m_Old = Plan ?? m_Old; m_Trials.Clear(); var shown = m_Placed && m_Old != null && m_Old.aim.Near(m_Aim) ? m_Old : null; var q = choice.AskOn(m_Aim, shown, false, m_Wait.Seconds(Now, kSeconds) + (First ? kMore * Calm.s_Wait.value : 0) /* see Late */); if (!m_Wait.On) q["seconds"] = m_Span.Seconds(Now, kSeconds, (bool?)q["nearest"] == true);
            if (m_Wait.On && (m_Reached != null || m_Home != null)) { q["nearest"] = false; if (m_Short || First) q["hurry"] = true; } // there is a shape to go back to, so one that doesn't fit is not looked for
            // A shape that was here before with the same settings comes back at once, for instance after a reset.
            var kept = shown == null && Keeps(m_Aim) ? m_Fixed : null; m_AskedFixed = kept != null;
            // With the size locked it is the same shape everywhere, or it is red.
            if (kept != null) { m_Planner.Start(choice.AskKept(m_Aim, kept, kSeconds, false), m_Aim, choice.rotation, true, null, null, choice.AskKept(m_Aim, kept, kSeconds, true), placing: true, kept: !choice.SaysOver); return; }
            m_Planner.Start(q, m_Aim, choice.rotation, shown != null, shown, choice.Like(m_Aim), m_Placed ? m_Known.Ask(choice, m_Aim) : null, shown == null ? choice.LikeAll(m_Aim) : null, m_Placed || m_Stood == null || choice.type?.name != m_Stood.type || choice.Shaped() != m_StoodFor ? null : Solving.Shape(m_Stood), (bool?)q["nearest"] == true && m_Aim.links.Count > 0 ? choice.type : null, Lands(shown), m_Placed && choice.Holds && !choice.SaysOver /* also after a red one, which isn't shown: without this the other road on top wasn't tried */, choice.Across == null && !choice.Fixed("reach", out _), Lies(shown));
        }

        /// <summary>
        /// At a new place, and after a change in the panel, one road of a Single point has to lie on the land, see Planner.Landed. Not after a pull or an arrow: what the player pulled stays as it is, and the heights that they set count.
        /// </summary>
        /* One that is red because both roads stand in the air is looked for anew after a pull too: with the other road on top, or steeper roads, it often comes down to the land. */
        /* A good shape that a pull took off the ground stays as it is when a size changes. Checked then, the other road came to lie on top, and the ends lay 200 m further out. */
        private bool Lands(Drawn shown) => shown == null || !(shown.inAir && !shown.Broken) && m_Lately != Choice.kArrow && (shown.inAir || m_SetAt >= m_LetGo && !Choice.Lines(m_Lately));
        /// <summary>Whether a pull or a size may not leave both roads in the air: not where they stood there already, and not for an arrow.</summary>
        private bool Lies(Drawn shown) => !(shown != null && shown.inAir && !shown.Broken) && (m_Dragged != null || m_Lately != Choice.kArrow);

        /// <summary>With the size locked: the shape that goes along with the pointer, all that was set for it, and whether the last question was for that one.</summary>
        private Drawn m_Fixed;
        private string m_FixedFor;
        private bool m_AskedFixed;
        /// <summary>What was changed last, also while a pull puts the choice back to how it was before.</summary>
        private string m_Lately;
        private void By(string name) { choice.By(name); m_Lately = name; }
        /// <summary>The size is locked and the last change only lines the interchange up: nothing else gives way for that.</summary>
        private bool Firmly => choice.Across != null && Choice.Lines(m_Lately);
        private bool Keeps(Aim aim) => choice.Across != null && m_Fixed != null && aim.star == null && aim.Joins(choice) == m_Fixed.aim.Joins(choice) && m_FixedFor == choice.Shaped();
        /// <summary>A shape stands: with the size locked that is the one to keep.</summary>
        private void Lock()
        {
            if (!choice.Locks || m_AskedFixed || m_Dragged != null || m_TurnFrom != null || m_Relax || !Fresh || m_Planner.Waited || !m_Trials.Settled) return; var plan = m_Trials.Now; if (plan == null || plan.Broken || plan == m_Fixed && m_FixedFor == choice.Shaped()) return;
            choice.Stands(plan, m_Lately); m_Fixed = plan; m_FixedFor = choice.Shaped();
        }
        /// <summary>It doesn't fit, and with the size locked nothing gives way for it.</summary>
        internal bool Sized => choice.Across != null && Refused != null && (m_AskedFixed || Firmly);

        /// <summary>The setting in the panel that the pointer is on or that is being changed, and the plan and the setting for which its stretches were looked up.</summary>
        private string m_Pointed, m_TouchedBy;
        private Drawn m_TouchedOf;
        private const string kPoint = "point:";

        /// <summary>Looks which stretches of the plan the setting under the pointer changes.</summary>
        private void Touch(Drawn plan)
        {
            if (m_Pointed == null || !m_Placed || plan == null || plan == m_TouchedOf && m_Pointed == m_TouchedBy || m_Planner.Waited || !m_Trials.Settled) return; m_TouchedOf = plan; m_TouchedBy = m_Pointed;
            var row = Sheet.Find(Solver.Find(plan.type), m_Pointed); if (row == null) return;
            if (plan.used.TryGetValue(row.name, out double now) || choice.Fixed(row.name, out now)) row = row.From(now); m_Planner.Touch(choice.AskAs(m_Aim, plan), plan, row);
        }

        /// <summary>Draws them. Green is what changes, also at the point that is held. Yellow is only what is in the way of a number, see Wrong.cs.</summary>
        private void DrawTouched(OverlayRenderSystem.Buffer b)
        {
            if (m_Pointed == null || !m_Placed || Last == null) return; var road = Touched.Place(m_Pointed);
            foreach (var c in road != null ? Touched.Whole(Last.roads, road) : m_Planner.Touched(m_Pointed) ?? new List<P[]>()) b.DrawCurve(s_Touched, Definitions.To(c, p => new P(p.Flat, p.y + 1)), 4f);
        }

        private Drawn m_Marked;
        private string m_Told;

        // ---- which squares fit ----

        private readonly Dictionary<Preset, bool> m_Suits = new Dictionary<Preset, bool>();
        private List<KeyValuePair<Preset, Preset.Shape>> m_Suiting; private string m_SuitsFor; private Aim m_SuitsAt; private float m_SuitsNext;
        /// <summary>Whether the square gives the shape on its icon with these lanes, this angle and all else that is set. Otherwise it is grey and can't be clicked (owner, 28 December 2026). Until that is known the last answer counts.</summary>
        internal bool Suits(Preset square) => square.Fits(choice, m_Aim) && !(m_Suits.TryGetValue(square, out bool fits) && !fits);

        /// <summary>While nothing else is looked for, looks which squares of the panel fit. The shape of one that is clicked later is known then.</summary>
        private void Suit()
        {
            if (!(m_Advanced || m_Placed) || m_Aim == null) return;
            if (m_Dragged != null || m_TurnFrom != null || m_Relax || m_Planner.Waited) { m_SuitsNext = Now + (m_Advanced ? 0 : 1); return; } // the next pull comes soon, and on a slow computer it had to wait for this
            if (Now < m_SuitsNext) return; m_SuitsNext = Now + 0.25f;
            string told = choice.Told(); if (told != m_SuitsFor || m_SuitsAt != m_Aim)
            {
                m_SuitsFor = told; m_SuitsAt = m_Aim; m_Suiting = Preset.Of(choice.IsMixed ? m_Prefab?.tile.type : choice.type?.name).Where(x => x.Fits(choice, m_Aim)).Select(x => new KeyValuePair<Preset, Preset.Shape>(x, choice.Like(x, m_Aim))).Where(x => x.Value != null).ToList();
            }
            bool open = false; foreach (var x in m_Suiting) { bool? fits = m_Planner.Suits(x.Value); if (fits != null) m_Suits[x.Key] = fits.Value; else open = true; } if (open) m_Planner.Suit(m_Suiting.Select(x => x.Value).ToList());
        }

        /// <summary>Once a plan stands, looks how far each setting can go from there.</summary>
        private void Mark(Drawn plan)
        {
            if (plan == null || plan.Broken || plan == m_Marked || m_Dragged != null || !m_Placed || m_Planner.Waited || m_Blame.Busy || !m_Trials.Settled) return; m_Marked = plan; var rows = new List<Row>();
            var recipe = Solver.Find(plan.type); if (recipe == null) return;
            foreach (var r in Sheet.Of(recipe.At(choice.Between(m_Aim))))
            {
                if (r.toggle || r.name == Ditch.kSides || !Sheet.Counts(r.name, m_Aim, recipe, n => plan.used.TryGetValue(n, out double set) ? set : 0)) continue; rows.Add(plan.used.TryGetValue(r.name, out double now) || choice.Fixed(r.name, out now) ? r.From(now) : r);
            }
            var main = Sheet.Few(recipe); m_Planner.Mark(choice.AskAs(m_Aim, plan), rows.OrderBy(r => main.Contains(r.name) ? 0 : 1).ToList()); // those that are in sight first
        }

        /// <summary>Ends a search for a place that the pointer has left. Back there it has to begin again.</summary>
        private void Cut() { if (!m_Planner.Waited) return; m_Planner.Stop(); m_Cut = true; }

        /// <summary>The plan of the question before, shown until there is a new one.</summary>
        private Drawn m_Old;

        /// <summary>It was placed, or the option switched on, and the ends close by were not looked at yet. And: some were joined, and there is no answer yet whether that can be built.</summary>
        private bool m_New, m_Tries;

        /// <summary>With the option on, the ends of an interchange that was just placed join open ends close by, once. Nothing else about it changes, Undo loosens them again, and where it would not fit nothing joins.</summary>
        private void Connect()
        {
            if (!m_Placed || !Fresh || m_Dragged != null || m_TurnFrom != null || m_Relax || m_Planner.Waited || !m_Trials.Done) return; // the search may be over already while its answer comes with the next frame
            if (m_Tries) { bool no = Plan == null || Plan.Broken || m_Trials.Stuck; if (no || m_Trials.Settled) m_Tries = false; if (no) m_Steps.Back(); return; }
            if (!m_New || !m_Trials.Settled) return; m_New = false; var plan = Plan; if (!choice.snapEnds || plan == null || m_Aim.own) return; // also a red one: a leg that lies on another road may only need to join it
            Begin("join", plan); var to = Snap.Close(new City(MainThreadSystem.Instance), choice, plan, m_Aim); if (to == m_Aim) return;
            By(Choice.kEnd); m_Aim = to; End(); m_Old = plan; m_Trials.Clear(); Change(); m_MovedAt -= kRest; m_Tries = true;
        }

        // ---- turning ----

        /// <summary>The player has joined it to roads that are there, so it can't turn as a whole.</summary>
        private bool Tied => m_Placed && m_Aim != null && m_Aim.links.Count > 0;

        private void Turn(bool over)
        {
            var mouse = InputManager.instance.mousePosition; var at = hand != null ? new float2((float)hand.turned, 0) : new float2(mouse.x, mouse.y);
            if (over && !Tied && !Holding && (hand != null ? hand.Turns() : secondaryApplyAction.WasPressedThisFrame() && Counts("turn"))) { m_TurnFrom = at; m_TurnedFrom = choice.rotation; m_Turned = false; if (m_Placed) { Begin("turn"); m_Relax = false; choice.Settle(); Hold(); By("turn"); } return; }
            if (m_TurnFrom == null) return; double by = at.x - m_TurnFrom.Value.x;
            if (Math.Abs(by) > 8) m_Turned = true; if (m_Turned) choice.rotation = Choice.Turn(m_TurnedFrom + by * 0.36);
            if (hand?.turning ?? secondaryApplyAction.IsPressed()) return;
            if (!m_Turned) choice.rotation = Choice.Turn(m_TurnedFrom + (m_Aim == null || m_Aim.Free ? 45 : 180)); // beside a highway there are only two sides
            m_TurnFrom = null; m_Turned = false; if (m_Placed) { End(); m_Relax = choice.Holds; } Change();
        }

        // ---- one click at a time ----

        private readonly Once m_Once = new Once();
        /// <summary>The button was pressed in this frame, but as the second click of a double one.</summary>
        private bool m_Twice;
        /// <summary>Whether a press right now counts, or is the second one of a double click. Every click and key of the mod asks this, once for each press. what: the button or key.</summary>
        internal bool Counts(string what)
        {
            var mouse = InputManager.instance.mousePosition; double scale = Screen.height / 1080.0; return m_Once.Counts(what, new V(mouse.x / scale, mouse.y / scale), Now, UnityEngine.Time.frameCount);
        }
        /// <summary>The left button was pressed together with Shift or Ctrl.</summary>
        private static bool Beside() { var keys = Keyboard.current; var button = Mouse.current?.leftButton; return keys != null && button != null && (keys.shiftKey.isPressed || keys.ctrlKey.isPressed) && button.wasPressedThisFrame; }

        // ---- the slopes ----

        /// <summary>The slopes that are shown, made when the pointer first needs them, the one under the pointer, and the one that is held, with how far beside its line it was taken.</summary>
        private Slope m_Slope; private object m_SlopeOf; private double m_SlopeSides; private int m_SlopeLand; private bool m_OnSlope; private Slope.Grip? m_Grip; private double m_GripBeside;
        internal bool OnSlope => m_OnSlope || m_Grip != null; internal bool HoldsSlope => m_Grip != null;

        private Slope Slopes()
        {
            object of = Banks != null && Banks.Any ? Banks : (object)Ditch; if (of == null || m_Preview == null) { m_Slope = null; m_SlopeOf = null; return null; } if (of == m_SlopeOf && m_SlopeSides == choice.Sides && m_SlopeLand == Natural.Number) return m_Slope; m_SlopeOf = of; m_SlopeSides = choice.Sides; m_SlopeLand = Natural.Number;
            var city = new City(MainThreadSystem.Instance); double wide(string n) => city.Named(n, out _)?.width ?? 12; var roads = m_Preview.roads; bool has(int i) => of is Banks b ? b.Shapes(i) : Ditch.roads.Contains(roads[i]); if (of is Banks banks && banks.Set.Count != roads.Count) return m_Slope = null;
            KeyValuePair<Curved, double> line(int i) { var c = roads[i].curve; return new KeyValuePair<Curved, double>(new Curved(c[0], c[1], c[2], c[3]), wide(roads[i].prefab) / 2); } var all = Enumerable.Range(0, roads.Count).ToList();
            return m_Slope = new Slope(of is Banks x ? x.Edges(Before(city)) : Ditch.Edges(choice.Sides, city.Ground, wide), all.Where(has).Select(line), all.Where(i => !has(i)).Select(line));
        }
        /// <summary>The land without what the old roads have done to it, where they go.</summary>
        private Func<V, double> Before(City city) => Land == null || Ditch != null ? (Func<V, double>)city.Ground : Land.Over(city.Ground);

        /// <summary>Lights the slope under the pointer when nothing else is there that can be taken, and takes it.</summary>
        private void Light(V? p, bool pressed)
        {
            if (m_Grip != null) return; m_OnSlope = false; if (p == null || !m_Placed || Holding || m_Under != null || m_Soon != null || m_Early != null || m_Near != null || m_Between || m_Over != null || m_Preview == null || !Shown || m_Relax || m_Planner.Waited) return;
            if (Slopes()?.At(p.Value) == null) return; m_OnSlope = true; if (pressed) Take(p.Value);
        }

        private void Take(V p)
        {
            var grip = Slopes()?.At(p); if (grip == null) return; m_Grip = grip; m_GripBeside = (p - grip.Value.foot).Dot(grip.Value.way) - grip.Value.wide; m_Under = m_Soon = m_Early = null; Begin("fix:" + Ditch.kSides);
        }

        /// <summary>The line of the held slope goes along with the pointer, and all others with it. Whole degrees, so that the land isn't worked out anew for each pixel. The solver isn't asked: the roads stay as they are.</summary>
        private void Drag(V? p)
        {
            var g = m_Grip.Value; if (p != null) { double v = Slope.Sides(g, (p.Value - g.foot).Dot(g.way) - m_GripBeside, Before(new City(MainThreadSystem.Instance))); if (v != choice.Sides) choice.Fix(Ditch.kSides, v); }
            m_Under = null; m_Over = null; if (hand?.held ?? applyAction.IsPressed()) return; m_Grip = null; End();
        }

        private static readonly Color s_Slope = new Color(1f, 0.9f, 0.62f, 0.95f);
        private void PaintSlopes(OverlayRenderSystem.Buffer b)
        {
            if (!OnSlope || m_Razes) return; var slopes = Slopes(); if (slopes != null) foreach (var e in slopes.edges) b.DrawLine(s_Slope, s_Slope, 0f, OverlayRenderSystem.StyleFlags.Projected, new Colossal.Mathematics.Line3.Segment(Definitions.To(e[0]), Definitions.To(e[1])), 2.5f, new float2(1f, 1f));
        }

        // ---- sizes on the map ----

        /// <summary>Takes hold of a handle, and lets go of it. False when the click is used up.</summary>
        private bool Drag(V? p, bool pressed)
        {
            // The game may keep a click with Shift or Ctrl for something else, so then the button itself counts too.
            var keys = Keyboard.current; var button = Mouse.current?.leftButton; if (hand != null) { keys = null; button = null; } if (m_Dragged == null) { m_Alone = hand?.alone ?? keys != null && keys.shiftKey.isPressed; m_Slow = hand?.other ?? keys != null && keys.ctrlKey.isPressed; }
            if (m_Dragged != null && m_Still && InputManager.instance.mousePosition is var pixel && math.distance(new float2(pixel.x, pixel.y), m_ClickAt) > kClick * Screen.height / 1080f) { m_Click = m_Still = false; m_Lag = m_HandAt - m_Pulled; } // it is a drag after all
            if (m_Still) m_GrabAt = Now; // a point that stands aside goes back to its road only when it is pulled
            if (p != null && m_Dragged != null) { m_Pointer = p; if ((p.Value - m_HandAt).Length > 0.01) m_HandMoved = Now; if (!m_Still) { V step = p.Value - m_HandAt; if (keys != null && keys.ctrlKey.isPressed) step *= kSlow; else if (m_Lag.Length > 0) { V more = m_Lag * Math.Min(1, kCatch * step.Length / m_Lag.Length); m_Lag -= more; step += more; } m_Hand += step; } m_HandAt = p.Value; }
            if (m_Dragged != null)
            {
                if (m_Live != null && m_Live != m_HandlesOf) { m_HandlesOf = m_Live; m_Handles = Points(m_Live); }
                if ((hand?.held ?? applyAction.IsPressed()) || (m_Alone || m_Slow) && button != null && button.isPressed) return false;
                if (m_Click) { m_Click = false; m_Dragged = null; Noted("click"); Switch(m_DragPlan, m_DragTrack); return false; }
                if (m_Still) { Noted("click"); m_Dragged = null; return false; }
                bool refused = m_None || m_Halves; Follow(true); if (m_LiveFor == null) { bool open = m_Away && m_Unanswered; m_Dragged = null; Noted("click"); if (open) { Change(); m_MovedAt -= kRest; m_Relax = choice.Holds; } return false; } if (Calm.s_Stays && Calm.s_Like == Calm.Like.Now) choice.Stays(); Noted("let go");
                // The last question of the drag goes on as one like any other. Until it has its answer the newest plan stays. What the held sizes do not allow makes them give way, as with a slider.
                var grabbed = m_Dragged.Value; bool stuck = m_Reached == null && !m_DragPlan.Broken && Calm.s_Like == Calm.Like.Now && (Calm.Stays(grabbed.knob) || grabbed.knob == Drawn.kBend || Bows && m_Snap.Link == null || m_Snap?.Link != null && m_Snap.Changed), firm = Calm.Firm(grabbed.knob, Alone, OverRamp ? 0 : Dragged() - grabbed.value); int steps = m_Steps.Count; bool bows = Bows && m_Snap.Link == null; m_Bow = !bows ? Joins(grabbed) : new Bow { end = grabbed, from = m_GoodTo, to = m_AskedTo, back = m_GoodEnd, tries = kTries };
                // Where all is set as before the pull, all looks as before it too: there is no step that Undo could take back.
                bool same = !m_DragPlan.Broken && m_Steps.Same(Told()); End(); if (same) { m_Bending = false; if (m_GrabKey != null) m_Apart.Drop(m_GrabKey); m_Start(); return false; }
                bool home = stuck || m_Reached == null || m_Reached == m_DragPlan; m_Halfway = m_Dragged is Drawn.Handle g && !bows && !choice.Single && g.own != null && g.knob != Settings.kStub && g.knob != Lookout.kSet ? (g, home ? g.value : m_GoodSize, m_AskedSize, home || Math.Abs(m_GoodSize - g.value) < Math.Abs(m_AskedSize - g.value) / 5 ? kTries : 0 /* a slow pull has tried the way already */, false) : ((Drawn.Handle, double, double, int, bool)?)null;
                m_Old = m_Live; m_Trials.Clear(); m_Dragged = null; m_Bending = false; if (m_GrabKey != null) m_Apart.Drop(m_GrabKey); Change(); m_MovedAt -= kRest; m_Relax = choice.Holds; m_Home = null; m_LetGo = Now; m_Short = Calm.Live.behind >= kGone && (!bows || refused) || bows && choice.Grows; m_Wait.Begin(Now);
                // Nothing fitted on the whole way of a ramp. If nothing fits now that it is let go either, all is as before the pull. Otherwise it would stay red, with a size of its own in the way of every other change.
                if (stuck) { m_Reached = m_DragPlan; m_Counted = m_Steps.Count > steps; m_CountedAs = "drag"; if (refused && firm) GoBack(); } else if (m_Reached == null) { m_Else = m_DragPlan; m_Counted = m_Steps.Count > steps; m_CountedAs = "drag"; } return false;
            }
            // While the next plan is searched for the points stay where they are, as the arrows do (owner, 29 December 2026: "the UI has to stop hiding the white parametric nodes").
            var plan = Shaped; var stood = plan ?? (m_HandlesOf != null && m_Aim != null && m_HandlesOf.aim.Near(m_Aim) && m_HandlesOf.rotation == choice.rotation && (choice.type == null || choice.type.name == m_HandlesOf.type) ? m_HandlesOf : null); if (stood != m_HandlesOf) { m_HandlesOf = stood; m_Handles = Points(stood); }
            Pace.Lap("answers"); Stand(plan); Pace.Lap("where arrows stand"); Spread(plan); Pace.Lap("sliding apart"); Pointed.Spot? on = null; bool back = pressed && Moves;
            // A click counts for what was on the screen when it came: that is the frame before. Otherwise for what will stand there in a moment.
            if (back) foreach (var places in new Func<string, V, V>[] { m_Apart.Before, m_Apart.Goal, m_Apart.At }) { Put(Camera.main, places); on = Light(plan, p); if (m_Near != null || Pointed.Take(m_Marks, m_Pointing, null) != null) break; }
            else on = Light(plan, p); Pace.Lap("at the pointer");
            if (back) m_Back = true; var eye = Camera.main; m_Under = m_Soon = null; bool taking = false;
            // A point that is taken meanwhile is held, and the pull begins when the plan is there, from where the button went down.
            if (m_Early != null && !((hand?.held ?? applyAction.IsPressed()) || (m_Alone || m_Slow) && button != null && button.isPressed)) m_Early = null;
            if (m_Early is Drawn.Handle waits)
            {
                m_Over = null; if (eye == null || plan == null) return false; m_Early = null; foreach (var h in m_Handles.Where(h => h.knob == waits.knob && h.own == waits.own && h.track == waits.track)) if (m_Under == null || (h.at.Flat - waits.at.Flat).Length < (m_Under.Value.at.Flat - waits.at.Flat).Length) m_Under = h;
                if (m_Under == null) return false; taking = true; p = m_EarlyFrom; if (m_Under.Value.track != null) m_Lit = Pointed.Thing(m_Under.Value.track);
            }
            else
            {
            if (Click(pressed)) return false; if (eye == null || m_Near != null || m_Between) return pressed;
            if (plan == null)
            {
                m_Soon = p == null ? null : Pointed.Take(m_Marks, m_Pointing, null);
                if (m_Soon != null && (pressed || (m_Alone || m_Slow) && !m_Twice && button != null && button.wasPressedThisFrame)) { m_Early = m_Soon; m_EarlyFrom = p.Value; m_EarlyAt = Pointer(eye); return false; }
                return pressed;
            }
            m_Under = Pointed.Take(m_Marks, m_Pointing, on != null && plan.can.Contains(on.Value.thing) ? on.Value.thing : null); if (m_Under?.track != null) m_Lit = Pointed.Thing(m_Under.Value.track);
            // The ramp itself can be taken anywhere.
            if (m_Under == null && on is Pointed.Spot spot && plan.can.Contains(spot.thing)) m_Under = new Drawn.Handle { knob = Pull.kAside, own = Solver.One(Pull.kAside, spot.thing), track = spot.thing, at = spot.at, perMetre = 1 };
            }
            if (taking) { } else if (m_Under == null || p == null || !pressed && !((m_Alone || m_Slow) && !m_Twice && button != null && button.wasPressedThisFrame)) return pressed;
            // The point that only offers to bend a ramp is no place of its own yet: a click on the road beside it holds the road right there, and the point comes along.
            if (m_Under.Value.knob == Pull.kAside && on is Pointed.Spot here && here.thing == m_Under.Value.track && !(plan.pulls.TryGetValue(here.thing, out var held) && Math.Abs(held.came) > 0.5)) m_Under = new Drawn.Handle { knob = Pull.kAside, own = m_Under.Value.own, track = here.thing, at = here.at, perMetre = 1 };
            m_Unanswered = m_Relax || m_Planner.Waited || !m_Trials.Done; m_Answer = m_Unanswered ? null : m_Planner.Keep(); m_AnswerFor = m_Asked; m_AnswerRound = m_Round;
            m_Pointer = p; m_DragFrom = (p.Value - plan.From(m_Under.Value)).Length; m_Hand = m_HandAt = p.Value; m_Lag = new V(); m_DragPlan = m_Live = plan; m_Wait.Stop(); m_Span.Stop(); Calm.Live.Begin(); m_LiveFor = null; m_LiveAt = 0; m_StraightAt = null; m_Relax = m_Bending = m_Longer = m_Halves = m_Stuck = m_None = m_Led = false;
            var taken = m_Under.Value; m_Pulled = p.Value; m_RotationWas = choice.rotation; m_AngleWas = choice.angle; if (taken.turns && taken.phase == null) { m_Spoke = choice.SpokeAt(Aim.Compass(taken.way) - m_Aim.First(choice)); m_SpokeFrom = choice.SpokeTurn(m_Spoke); } m_Snap = taken.knob == Settings.kStub ? new Snap(choice, plan, taken, m_Aim, Legs == Legs.Curve && m_Alone && !choice.Bends(m_Aim, taken), Legs) : null; m_BendFrom = m_BendNow = m_GoodBend = taken.knob == Drawn.kBend ? choice.BendOf(taken.Second, taken.Behind) : 0; m_WasLed = taken.leg != null && (choice.Led(taken) || choice.Bowed(taken)); m_GoodTo = m_AskedTo = m_HighTo = taken.at.Flat; m_Bowed = false; m_WhyNot = null; { var kept = choice.Keep(); var was = m_Aim; m_Origin = m_GoodEnd = m_AskedEnd = () => { kept(); m_Aim = was; }; } m_Away = m_Out = false; m_GoodSize = taken.value; m_GoodBy = m_AskedBy = new V(); m_Dragged = m_Under; m_DragTrack = taken.track; Grab(eye, taken); By(taken.leg != null || taken.turns || taken.knob == Drawn.kBend || taken.own != null && Choice.IsEnd(taken.own) ? Choice.kEnd : "drag"); m_Click = m_Slow && taken.track != null; m_ClickAt = taking ? m_EarlyAt : Pointer(eye); m_Still = hand == null; choice.Settle(); Begin("drag", plan); Noted("pull"); return false;
        }

        /// <summary>The point that was taken while there was no plan yet, the one that a click would take then, and where the pointer was then, on the ground and on the screen.</summary>
        private Drawn.Handle? m_Early, m_Soon; private V m_EarlyFrom; private float2 m_EarlyAt;

        /// <summary>Ctrl was held when a point on a ramp was pressed, and the pointer has not moved since: when it is let go now the ramp gets another kind.</summary>
        private bool m_Click;
        private bool m_Slow;
        private float2 m_ClickAt;
        /// <summary>The pointer is still within kClick pixels of where the button went down, so nothing moves: a hand that slips a little while it clicks changes nothing. The hand of the test in the game never slips.</summary>
        private bool m_Still;
        /// <summary>How far the pointer went before that. The pull catches up with it by this part of the way that it goes on, so that nothing jumps, and back at the start both are back.</summary>
        private V m_Lag;
        private const double kCatch = 0.25;
        private string m_DragTrack;
        private const float kClick = 6f;
        /// <summary>A ramp was asked for another kind and there was none: the text that says so, and the ramp.</summary>
        private string m_KindSaid, m_KindOf;

        private void Switch(Drawn plan, string ramp)
        {
            Begin(kSwitch); if (!choice.Switch(plan, ramp)) { m_KindSaid = "KIND_ONLY"; m_KindOf = ramp; return; }
            End(); m_Old = plan; m_Relax = true; Change(); m_MovedAt -= kRest;
        }

        /// <summary>The search for a ramp of another kind has ended. What fits stays, otherwise it goes on with what is left to try.</summary>
        private void Switched()
        {
            if (m_Planner.Refused == null) { choice.Settle(); m_Relax = false; if (choice.Holds && m_Trials.Now != null) choice.Hold(m_Trials.Now, false, true); return; }
            if (!choice.SwitchOn()) { m_Steps.Drop(kSwitch); m_Relax = false; m_KindSaid = "KIND_NONE"; m_KindOf = m_DragTrack; }
            Change(); m_MovedAt -= kRest;
        }

        /// <summary>Why a ramp did not get another kind. It stays until the next change, but over another ramp or point stands what that one does.</summary>
        internal string KindSaid => m_Under == null || m_Under.Value.track == m_KindOf ? m_KindSaid : null;
        /// <summary>The text about the next kind of the ramp under the pointer, or null.</summary>
        internal string Becomes => m_Dragged == null && m_Under?.track != null && Plan != null ? Choice.Becomes(m_HandlesOf, m_Under.Value.track) : null;

        private V m_Pulled;

        /// <summary>While a ramp itself is dragged. All of its kind bend with it, or with Shift only this one.</summary>
        private void FollowRamp(bool last)
        {
            if (!last && (m_LiveFor != null && m_Planner.Waited || Now - m_LiveAt < Calm.s_Ask.value)) return; var h = m_Dragged.Value; V by = m_Hand - m_Pulled; if (by.Length < 1 && m_LiveFor == null) return;
            string now = FormattableString.Invariant($"{by.x:0.0} {by.z:0.0}"); if (now == m_LiveFor && !last) return;
            // Let go where nothing can even be drawn, it goes back to where something could.
            if (last && m_None && now == m_LiveFor) by = m_GoodBy;
            m_LiveFor = now; m_LiveAt = Now; m_AskedBy = by; choice.TakeRamp(m_DragPlan, h.track, h.at.Flat, by, m_Alone); if (last) return;
            AskFor();
        }

        /// <summary>While something is dragged: the sizes may still give way for the last question.</summary>
        private bool m_Gives;
        /// <summary>Where the mouse was for the last question, and how often sizes have given way for it.</summary>
        private V m_AskedAt;
        private int m_Tried;
        /// <summary>From so many metres on the mouse has gone on.</summary>
        private const double kGone = 3;
        private void AskFor() { m_Gives = true; m_AskedAt = m_Hand; m_Tried = 0; Live(); }

        /// <summary>The last shape of the drag that fitted, and what brings the choice and the place back to how they were for it.</summary>
        private Drawn m_Reached;
        private Action m_BackTo;
        /// <summary>The pull is a step of its own for Undo.</summary>
        private bool m_Counted;
        private void Reached() { if (m_Live.Broken || Calm.s_Like != Calm.Like.Now || choice.Loses(m_Live)) return; var kept = choice.Keep(); var was = m_Aim; m_Reached = m_Live; m_BackTo = () => { kept(); m_Aim = was; }; }

        /// <summary>Let go where nothing fits, whatever gives way, it goes back to the last shape that did, instead of on to one that looks quite different and is red.</summary>
        private void Return()
        {
            if (m_Else != null && m_Dragged == null && !m_Relax && Fresh && !m_Planner.Waited && m_Trials.Done) { bool none = Plan == null || choice.Loses(Plan) || choice.Carried(m_Trials.Now); m_Else = null; if (none) { m_Reached = m_DragPlan; GoBack(); return; } }
            if (m_Dragged != null || m_Relax || !Fresh || m_Planner.Waited || !m_Trials.Done) return; bool loses = m_Trials.Now != null && choice.Loses(m_Trials.Now);
            if (m_Reached == null) { if (loses && m_Home != null && m_Trials.Now != m_Home) m_Trials.Take(new List<Drawn> { m_Home }, true); return; } if (m_Trials.Now != null && !m_Trials.Now.Broken && !loses && !choice.Carried(m_Trials.Now)) { m_Reached = null; return; }
            GoBack();
        }
        /// <summary>What was grabbed, where a pull that fits nowhere still shows its red shape: the end of a road, and an interchange that was red before. In the short time after letting go the search may not even find a red one. Then this comes back, so that the map never stays empty.</summary>
        private Drawn m_Else; private string m_CountedAs = "drag";
        private (Drawn.Handle of, double from, double size, int tries, bool on)? m_Halfway;
        private void GoBack()
        {
            if (m_Bow is Bow b)
            {
                // It bends as far as it can, as it would have in a slow pull. Where one curve doesn't fit all the way, it is tried with 70 % of the pull, then the half and a quarter, and with 60 % where the time leaves only one try: on a steep slope 60 to 70 % fits and the half does not (R's pull 195224). Where only the time ran out, the same place is tried once more: on a busy computer it stopped halfway otherwise, though all of it fits.
                bool spent = m_Wait.Spent(Now), late = !b.again && (spent || First && !m_Short) && MayGoOn, half = !late && !b.joined && (MayGoOn || spent && b.tries == kTries) /* on a slow computer once, however late it is, or the whole pull is lost */ && b.tries-- > 0 && (b.to - b.from).Length > kBowTo; if (late || half) { if (late) b.again = true; else b.to = b.from + (b.to - b.from) * (spent ? 0.6 : b.tries == 2 ? 0.7 : b.tries == 1 ? 0.5 / 0.7 : 0.5); m_Bow = b; b.back(); if (!b.joined) choice.Arch(m_DragPlan, b.end, From(b.end), b.to, b.end.value + (b.to - From(b.end)).Length - (b.end.at.Flat - From(b.end)).Length, m_Bowed ? null : (bool?)false); choice.Stays(); m_Relax = m_Short = false; m_Trials.Clear(); Change(); m_MovedAt -= kRest; m_Wait.Begin(Now); return; }
                m_Bow = null;
            }
            // A flick so far that ramps of one kind can't lie alike there: half of the way, then half of that. A slow pull would have stopped somewhere on it.
            if (m_Halfway is var (of, from, size, tries, on) && (on || choice.Differed) && tries > 0 && Math.Abs(size - from) > kNoGain && Now - m_LetGo < 2 * Calm.s_Wait.value /* what came before it took most of the first second */)
            {
                size = Math.Round((from + Settings.Within(of.own, size)) / 2, 3); m_Halfway = (of, from, size, tries - 1, true); choice.Drag(m_DragPlan, of, false, size); if (Calm.s_Stays) choice.Stays(); m_Relax = choice.Holds; m_Trials.Clear(); Change(); m_MovedAt -= kRest; m_Wait.Begin(Now); return;
            }
            m_Halfway = null;
            if (m_Reached == m_DragPlan) { if (m_Counted) m_Steps.Drop(m_CountedAs); m_Start(); return; }
            m_Short = false; var to = m_Home = m_Reached; m_Reached = null; m_BackTo(); bool stay = choice.OthersStay; string spared = choice.SparedFor; choice.Settle(); if (!choice.auto || choice.Single) { choice.Hold(to, false, true); if (stay) choice.EndsStay(to, choice.EndPulled); if (spared != null) choice.Spare(to, spared); } m_Old = to; m_Trials.Clear(); Change(); m_MovedAt -= kRest; m_Relax = choice.Holds;
        }

        /// <summary>A leg that was let go where nothing fits: its end, the last place that fitted and what brings that back, where it was asked to go, how often half of the way is still tried, and whether all of it was tried again.</summary>
        private struct Bow { public Drawn.Handle end; public V from, to; public Action back; public int tries; public bool again; public bool joined; }
        /// <summary>An end that was let go at another road, or the line of how far to look. It was shown that way, so its search goes on for a while too where only the time ran out: a Stack or Turbine came loose again on a busy computer, or lost the pull. There is no half of it.</summary>
        private Bow? Joins(Drawn.Handle end)
        {
            if (end.knob != Lookout.kSet && (m_Snap?.Link == null || !m_Snap.Changed)) return null; var kept = choice.Keep(); var aim = m_Aim; return new Bow { end = end, back = () => { kept(); m_Aim = aim; }, tries = kTries, joined = true };
        }
        private Bow? m_Bow;
        /// <summary>
        /// The first try after a leg was let go. It is a quick one, as those during the pull were: it finds the shape that they have shown already. The thorough one can need most of the second on a slow computer, and then the pull was lost.
        /// It comes second, where the quick one refuses.
        /// </summary>
        private bool First => m_Bow is Bow b && !b.again && !b.joined && b.tries == kTries;
        private const int kTries = 3; private const double kNoGain = 2; private const double kBowTo = 20;

        /// <summary>The time after letting go, and the shape that it went back to.</summary>
        private readonly Calm.Limit m_Wait = new Calm.Limit();
        private readonly Calm.Span m_Span = new Calm.Span();
        private double m_LetGo;
        /// <summary>A second try and each step of growing get a new second. So that they don't add up, none begins later than a little after the first one (owner: one second is the limit), and no pull takes much more than two.</summary>
        private bool MayGoOn => Now - m_LetGo < 1.2 * Calm.s_Wait.value;
        /// <summary>How much longer the first try of a pulled leg may take, as a part of the usual wait.</summary>
        private const double kMore = 0.7;
        private Drawn m_Home;
        /// <summary>The shape was still behind the mouse when it was let go. So the solver has mostly refused that place already, and a refusal should come quickly.</summary>
        private bool m_Short;

        /// <summary>Ends a search that goes on for too long after something was let go. First it goes back to the last shape that fitted, and when not even that is settled in time, that shape stays as it was drawn.</summary>
        private void Late()
        {
            if (!m_Wait.On || m_Dragged != null || m_Planner.Waited && !m_Planner.Busy /* its answer is there and counts from the next frame on */) return; bool busy = m_Relax || !Fresh || m_Planner.Waited; if (!busy && m_Reached == null)
            {
                // The way back can be refused too: a search near the last shape that fitted needs what only the one before it had. Then that shape stays as it was drawn, or the map would be empty.
                if (Plan == null && m_Home != null) { if (!m_Trials.Done) return; choice.Settle(); m_Trials.Take(new List<Drawn> { m_Home }, true); }
                m_Wait.Stop(); return;
            }
            if (!busy) return;
            if (m_Reached != null)
            {
                if (!m_Wait.Back(Now)) return;
                // On a slow computer the first try of a pulled leg goes on for a while. Stopping it only to ask the same once more would throw away what it has done, and the new one had to wait for it besides.
                if (m_Planner.Waited && m_Bow is Bow b && (First || b.joined && !b.again)) { b.again = true; m_Bow = b; m_Wait.Begin(Now - (1 - kMore) * Calm.s_Wait.value); return; }
                m_Planner.Stop(); GoBack(); return;
            }
            if (!m_Wait.Over(Now)) return; m_Relax = false; if (m_Home == null || !Fresh) return; m_Planner.Stop(); choice.Settle(); m_Trials.Take(new List<Drawn> { m_Home }, true); m_Wait.Stop();
        }

        private Drawn m_Learned;
        /// <summary>The last answer of a drag had others of its kind go further than the ramp that is pulled: see Choice.Outdone.</summary>
        private bool m_Outdone;

        /// <summary>A shape that is red already goes along as it is. Waiting for one that fits, the interchange would stand still for the whole pull.</summary>
        private void Live()
        {
            // On the way back, close to where the pull began, the shape from there is the one to stay near to, not one that a flick far out led to.
            var from = m_Out && (m_Hand - m_Pulled).Length < kClose ? m_DragPlan : m_Live; m_Outdone = false; m_Asked = m_Aim; m_Round = 0;
            var q = choice.AskOn(m_Aim, from, true, kLiveSeconds); if (choice.CanGive && !(Calm.Quick && from != null && from.Broken)) q["nearest"] = false; m_Planner.Start(q, m_Aim, choice.rotation, true, from, lands: Lies(m_DragPlan));
        }

        /// <summary>The pull has been this many metres away from where it began. Back within so many of it, all is again as it was then (R, 28 December 2026), and from some more on that shape is what the others stay near to.</summary>
        private bool m_Away, m_Out;
        private const double kGoneFar = 15, kHome = 3, kClose = 60;
        /// <summary>What brings the choice and the place back to how they were when the pull began.</summary>
        private Action m_Origin;
        /// <summary>The answer from before the pull, and what it was for. A shape that doesn't fit is only in there, so without it nothing would be on the map any more.</summary>
        private Action m_Answer;
        private Aim m_AnswerFor;
        private int m_AnswerRound;
        /// <summary>When the pull began the search was still going on. It has to be done again then.</summary>
        private bool m_Unanswered;
        /// <summary>The pointer is back where the pull began: then nothing is asked, and letting go there changes nothing.</summary>
        private bool Returned()
        {
            double by = (m_Hand - m_Pulled).Length; if (by > kGoneFar) m_Away = true; if (by > kClose) m_Out = true; if (!m_Away || by > kHome) return false; if (m_LiveFor == null) return true;
            m_Planner.Stop(); m_Answer?.Invoke(); m_Asked = m_AnswerFor; m_Round = m_AnswerRound; m_Origin(); m_Live = m_DragPlan; m_LiveFor = null; m_Reached = null; m_GoodSize = m_AskedSize = m_Dragged.Value.value; m_GoodBend = m_AskedBend = m_BendNow = m_BendFrom; m_GoodBy = m_AskedBy = new V(); m_GoodTo = m_AskedTo = m_HighTo = m_Dragged.Value.at.Flat;
            m_GoodEnd = m_AskedEnd = m_Origin; m_Longer = m_Bending = m_Halves = m_Stuck = m_None = m_Led = m_Bowed = false; m_WhyNot = null; return true;
        }

        /// <summary>After a question of a drag that nothing fits. False when there is nothing to draw either.</summary>
        private bool Gives()
        {
            if (!m_Gives) return false; if (Now - m_LiveAt > (m_Halves ? kNearerFor : Calm.s_Give.value) && !(m_Halves && m_Tried < kNearerTries && Now - m_LiveAt < Calm.s_Give.value)) { if (m_Halves) return false; m_None = false; m_Stuck = true; m_High = m_AskedSize; m_HighTo = m_AskedTo; m_WhyNot = m_Planner.Refused; return true; }
            // The mouse has gone on: what counts is where it is now, and that often fits at once. Where the size stays the same, as at its limit, the others give way in the next frame.
            if (Calm.Quick && m_Tried++ > 0 && (m_Hand - m_AskedAt).Length >= kGone) { m_AskedAt = m_Hand; m_None = false; return true; }
            m_Gives = !Firmly && choice.Again(null, m_Planner.Refused?.said); if (m_Gives) Live(); return m_Gives;
        }

        /// <summary>While a point is dragged, asks for the plan with the size that it has now, one question after the other. All else stays as it was when the drag began. last: only sets it.</summary>
        private void Follow(bool last)
        {
            if (m_Snap == null && Returned()) return; if (OverRamp) { FollowRamp(last); return; } if (m_Snap != null) { FollowEnd(last); return; }
            if (!last && (m_LiveFor != null && m_Planner.Waited || Now - m_LiveAt < Calm.s_Ask.value)) return; var h = m_Dragged.Value; double v = Dragged(); bool one = Alone, longer = Math.Abs(v - h.value) >= Choice.kFine / 2; if (!longer && !m_Bending && m_LiveFor == null) return;
            string now = FormattableString.Invariant($"{one} {v:0.0} {m_BendNow:0.00}"); if (now == m_LiveFor && !last) { if (!one && h.knob != Drawn.kBend) Nearer(h); return; }
            // Let go where nothing can even be drawn, it goes back to where something could.
            if (last && (m_None || m_Halves) && now == m_LiveFor) { v = m_GoodSize; m_BendNow = m_GoodBend; }
            m_Halves = m_Stuck = false; m_LiveFor = now; m_LiveAt = Now; m_AskedSize = v; m_AskedBend = m_BendNow;
            if (longer) m_Longer = true; choice.Drag(m_DragPlan, h, one, m_Longer ? v : (double?)null); if (h.knob == Drawn.kBend) choice.Bend(h.Second, h.Behind, m_BendNow);
            if (last) { if (choice.auto && !one) choice.LetGo(); return; }
            AskFor();
        }

        /// <summary>Nothing fits where the mouse rests, so places nearer to the last one that fitted are asked for: that they are, that there may be a better one yet, and the nearest that did not fit.</summary>
        private bool m_Halves, m_Stuck;
        private double m_High;
        /// <summary>It ends when so many metres lie between what fits and what doesn't, and each place gets so many seconds.</summary>
        private const double kNearerTo = 8, kNearerFor = 0.4;
        /// <summary>On a slow computer one answer alone can take that long. So often other sizes may give way all the same, or places that fit count as if they did not.</summary>
        private const int kNearerTries = 3;
        private void Refuse() { m_WhyNot = m_Planner.Refused; m_HighTo = m_AskedTo; m_High = m_AskedSize; m_Stuck = true; m_None = !m_Halves; }

        /// <summary>Half of the way each time. A slow pull would have come as far step by step, and a quick one must not end shorter.</summary>
        private void Nearer(Drawn.Handle h)
        {
            if (!Calm.Quick || !m_Stuck || Math.Abs(m_High - m_GoodSize) < kNearerTo) return; m_Halves = true; m_Stuck = false; m_LiveAt = Now; m_AskedSize = Math.Round((m_High + m_GoodSize) / 2, 1); choice.Drag(m_DragPlan, h, false, m_AskedSize); AskFor();
        }

        /// <summary>The end of a road that is dragged, and what brings the choice and the place back to how they were for the last question, and for the last one that gave something to draw.</summary>
        private Snap m_Snap;
        /// <summary>What the ends of roads do when they are pulled to the side. A habit of the player, so Reset and Undo leave it.</summary>
        internal Legs Legs = Legs.Curve;
        /// <summary>The end of a road is dragged, and its leg bends with everything beside it.</summary>
        private bool Bows => m_Dragged != null && m_Snap?.Bows == true;
        /// <summary>That leg is bent now.</summary>
        private bool m_Bowed;
        /// <summary>Where its end was asked to be, the last place that fitted, the nearest that did not, and what the solver said there.</summary>
        private V m_AskedTo, m_GoodTo, m_HighTo;
        private Reason m_WhyNot;
        /// <summary>Half of the way each time, as with a size: see Nearer.</summary>
        private void NearerEnd(Drawn.Handle h)
        {
            bool straight = Legs == Legs.Straight && !m_Snap.alone && !Turns(h); if (!Calm.Quick || !Bows && !straight || !m_Stuck || m_Snap.Link != null || (straight ? Math.Abs(m_High - m_GoodSize) : (m_HighTo - m_GoodTo).Length) < kNearerTo) return;
            m_Halves = true; m_Stuck = false; m_LiveAt = Now; V to = (m_HighTo + m_GoodTo) * 0.5; if (straight) m_AskedSize = Math.Round((m_High + m_GoodSize) / 2, 1); m_Aim = m_Snap.Put(); SetEnd(h, to, m_AskedSize, false);
            m_AskedTo = to; var kept = choice.Keep(); var aim = m_Aim; m_AskedEnd = () => { kept(); m_Aim = aim; }; AskFor();
        }
        /// <summary>The text that says why a leg does not bend any further, or null: a ramp there would be tighter than allowed, or something else has no room.</summary>
        /// <remarks>Only said once the search has found how far it goes. Past its limit an arm of a Narrow Y needs seconds for that, and who believed the text and let go lost most of the bend. Until then what was said before stays, unless the end has come after the pointer.</remarks>
        internal string Unbent { get { if (m_Dragged == null) return m_Unbent = null; if (!m_Planner.Busy || choice.Aside) m_Unbent = NoFurther; return m_Unbent; } }
        private string m_Unbent;
        private string NoFurther => !(Bows && m_Bowed) && m_Dragged?.knob != Drawn.kBend || Held || !(m_None || m_Halves || m_Stuck || choice.Aside) ? Short : m_WhyNot?.said != null && m_WhyNot.said.Contains(Warp.kSaid) ? "BEND_TIGHT" : "BEND_ROOM";
        /// <summary>The same for an end that comes to rest far from the pointer for another reason: whether it lacks length, or can't get further to the side.</summary>
        private string Short
        {
            get
            {
                if (m_Dragged == null || m_Snap == null || Held || m_LiveFor == null || m_Live == null || Now - m_HandMoved < kCalm) return null; var h = m_Dragged.Value; V at = From(h), to = h.at.Flat + (m_Hand - m_Pulled); if (Legs == Legs.Straight && !m_Snap.alone) { V way = Straightened(h).way; to = at + way * (to - at).Dot(way); }
                foreach (var e in m_Live.ends.Where(x => x.own == h.own)) { V tip = e.at.Flat; double more = (to - tip).Dot((tip - at) * (1 / Math.Max(1, (tip - at).Length))), off = (to - tip).Length; if (off > kShort) return Math.Abs(more) < 0.7 * off ? "BEND_ROOM" : more > 0 ? "LONGEST" : "SHORTEST"; } return null;
            }
        }
        /// <summary>So many metres, and it is not said before the pointer has held still for so many seconds: until then the shape only comes after it.</summary>
        private const double kShort = 40, kCalm = 0.4;
        private float m_HandMoved;
        /// <summary>The leg that is dragged was bent before, alone or with everything beside it.</summary>
        private bool m_WasLed;
        /// <summary>From where the end of a road counts that is pulled: see Drawn.From.</summary>
        private V From(Drawn.Handle h) => h.from ?? (m_DragPlan?.aim ?? m_Aim).at;
        /// <summary>The end of a leg that was bent and turns straight again, as if its road had been straight: else the turn would count from where the bend had led it.</summary>
        private Drawn.Handle Straightened(Drawn.Handle h)
        {
            if (Legs != Legs.Straight || h.turns || !m_WasLed && (!h.Curves || choice.BendOf(h.Second, h.Behind) == 0) && m_StraightAt == null) return h; V at = m_StraightAt ?? From(h) + h.way * (h.at.Flat - From(h)).Length * (h.from != null && (h.at.Flat - From(h)).Dot(h.way) < 0 ? -1 : 1); m_StraightAt = at; h.at = new P(at, h.at.y); return h;
        }
        private V? m_StraightAt;
        /// <summary>The points of a plan. Where roads stay straight there is none to bend them.</summary>
        private List<Drawn.Handle> Points(Drawn plan) => plan == null ? new List<Drawn.Handle>() : plan.Points().Concat(plan.sights.Where(h => h.own != null)).Where(h => Legs != Legs.Straight || h.knob != Drawn.kBend).ToList();
        private Action m_AskedEnd, m_GoodEnd;
        /// <summary>The leg that is dragged alone is bent now.</summary>
        private bool m_Led;
        internal bool Led => m_Dragged != null && m_Led && !Held;

        /// <summary>
        /// While the end of a road is dragged. It joins another road's open end close by, and then nothing but that changes: the length that it had on the way is forgotten. Otherwise it goes where the pointer is:
        /// sideways its leg bends with everything beside it (see Legs), and in or out it gets another length. Only this end moves (R, 29 December 2026). With Shift it is an S instead of one curve. A leg that can't bend that way bends alone with Shift, behind the interchange, and the rest stays. One that was joined comes loose alone.
        /// </summary>
        private void FollowEnd(bool last)
        {
            if (!last && ((m_Hand - m_Pulled).Length > kHome && m_LiveFor != null && m_Planner.Waited || Now - m_LiveAt < Calm.s_Ask.value)) return; var h = m_Dragged.Value; V to = h.at.Flat + (m_Hand - m_Pulled); m_Snap.To(new City(MainThreadSystem.Instance), to);
            if (h.joins == null && m_Snap.Link == null && Returned() || !last && m_LiveFor != null && m_Planner.Waited) return;
            double v = Dragged(); bool longer = m_Snap.Loosened || Math.Abs(v - h.value) >= Choice.kFine / 2 || (m_Snap.alone || m_Snap.Bows) && (to - h.at.Flat).Length >= 1, joined = m_Snap.Link != null; if (m_LiveFor == null && (joined ? !m_Snap.Changed : !longer && !m_Bending)) return;
            string now = joined ? "at " + m_Snap.Link.id : FormattableString.Invariant($"{v:0.0} {m_BendNow:0.00}{(m_Snap.Loosened || m_Snap.alone || m_Snap.Bows ? $" {to.x:0} {to.z:0}" : "")}"); if (now == m_LiveFor && !last) { NearerEnd(h); return; }
            // Let go where nothing can even be drawn, it goes back to where something could. Joined or come loose it stays so, and the sizes that were held make way.
            if (last && (m_None || m_Halves) && now == m_LiveFor && (!m_Snap.Changed || m_Halves)) { m_GoodEnd(); return; }
            m_Halves = m_Stuck = false; m_AskedTo = joined ? m_Snap.Link.at : to; m_LiveFor = now; m_LiveAt = Now; m_AskedSize = v; m_AskedBend = m_BendNow; m_Aim = m_Snap.Put();
            if (longer && !joined) m_Longer = true; SetEnd(h, to, v, joined); if (last) return;
            var kept = choice.Keep(); var aim = m_Aim; m_AskedEnd = () => { kept(); m_Aim = aim; }; AskFor();
        }

        /// <summary>Sets the choice for an end that is pulled to a place, after m_Snap.Put has given m_Aim. v: how long it gets.</summary>
        private void SetEnd(Drawn.Handle h, V to, double v, bool joined)
        {
            if (joined) { choice.Drag(m_DragPlan, h, false, null); m_Snap.GoRound(); if (m_Snap.Whole && !m_DragPlan.Broken) choice.EndsStay(m_DragPlan, h.own); return; } if (m_Snap.alone) { m_Led = choice.Lead(m_DragPlan, h, m_Aim.at, to, v); return; } // only this leg goes along
            m_Bowed = false; if (Legs == Legs.Straight && h.street != null) to = From(h) + h.way * (to - From(h)).Dot(h.way); if (m_Snap.Bows || h.street != null) { m_Bowed = choice.Arch(m_DragPlan, h, From(h), to, v, m_Alone); return; }
            choice.Drag(m_DragPlan, h, true, m_Longer ? v : (double?)null); if (m_WasLed) { choice.Unlead(h); choice.Unbow(h); if (m_Longer) choice.Fix(h.own, Choice.Lies(m_DragPlan, h, (to - From(h)).Dot(h.way), v), Choice.kFine); }
            if (Legs == Legs.Straight && h.Curves) choice.Bend(h.Second, h.Behind, 0);
            if (h.Swings) { if (m_Bending && Snap.s_Swings) choice.Swing(h.Second, m_RotationWas, m_AngleWas, m_BendNow); }
            else if (h.phase != null) { if (m_Bending) choice.GoRound(m_DragPlan, h, m_BendNow); }
            else if (h.turns && m_Bending) { choice.TurnSpoke(m_Spoke, m_SpokeFrom + m_BendNow); choice.between = choice.Between(m_Aim); }
        }

        /// <summary>The ramp that is pulled has no room to go on with the mouse, also not when other sizes give way.</summary>
        internal bool Stopped => m_Dragged != null && m_Snap == null && m_DragTrack != null && (m_None || Behind);
        /// <summary>An outer ramp that has no room further out is laid as far out as it can be, and that counts as an answer.</summary>
        private bool Behind => m_Dragged.Value.knob == Settings.kOuter && m_LiveFor != null && m_Live != null && m_Live.ramps.TryGetValue(m_Dragged.Value.own, out double at) && (Math.Abs(m_GoodSize - m_Dragged.Value.value) > kBehind && Math.Abs(at - m_GoodSize) > kBehind || Lags(m_GoodSize - m_Dragged.Value.value, at - m_Dragged.Value.value));
        /// <summary>It came less than half as far as it was asked to, and more than a little is missing.</summary>
        private static bool Lags(double asked, double came) => Math.Abs(asked - came) > kLags && came * Math.Sign(asked) < Math.Abs(asked) / 2;
        private const double kBehind = 5, kLags = 2.5;
        /// <summary>The ramp that is pulled is as small or as large as its setting goes, and the mouse is further on.</summary>
        internal bool AtEnd { get { if (!(m_Dragged is Drawn.Handle h) || m_Snap != null || h.own == null || h.knob == Drawn.kBend || h.knob == Settings.kStub || h.knob == Lookout.kSet || h.knob == Pull.kAside || !(Sheet.Find(choice.Shape, h.knob) is Row row)) return false; double to = Pulled(h); return Math.Abs(to - Within(row, to)) > kLags; } }
        /// <summary>The text about the end that is dragged or under the pointer: what it is joined to, or why it does not join what is close to it. Null when there is nothing to say.</summary>
        internal string Joined => m_Dragged != null ? m_Snap?.Link != null ? Unjoined ? m_Snap.Room() : "SNAPPED" : m_Snap?.No : m_Under?.joins != null ? "SNAP_HOLD" : null;
        /// <summary>It was asked to join and nothing fitted that way until now, also while other sizes are still given up for it.</summary>
        private bool Unjoined => m_None || m_Stuck && (m_Live == null || m_Live.snapped.All(x => x.own != m_Dragged.Value.own));
        /// <summary>The end that is dragged is joined to another road now.</summary>
        internal bool Held => m_Dragged != null && m_Snap?.Link != null;

        // ---- what the pointer is at ----

        /// <summary>The ramp, loop, ring or road that the pointer is at, as in Pointed, or null.</summary>
        private string m_Lit;
        private readonly Dictionary<string, double> m_Far = new Dictionary<string, double>();
        /// <summary>All points, on a screen 1080 high, and where the pointer is there. Only for what the pointer is at: they are drawn without it too.</summary>
        private readonly List<Pointed.Mark> m_Marks = new List<Pointed.Mark>();
        private V m_Pointing;
        /// <summary>The arrow nearest to the pointer, a grey one too, how far that is, and how far from its edge, in pixels of a screen 1080 high.</summary>
        private Drawn.Arrow? m_Near; private double m_NearFar = 1e9, m_NearEdge = 1e9;
        /// <summary>When the pointer was last on the ground. The game can lose it for a moment while it draws a new plan.</summary>
        private float m_HitAt = -100;
        private const float kBlink = 0.3f;
        /// <summary>The pointer is halfway between two things that can be clicked.</summary>
        private bool m_Between; private readonly List<double> m_ToEdges = new List<double>();
        private Drawn m_SpotsOf;
        private List<Pointed.Spot> m_Spots = new List<Pointed.Spot>();
        /// <summary>Finds what the pointer is at. The result is the place on a road right under it, or null.</summary>
        private Pointed.Spot? Light(Drawn plan, V? p)
        {
            // While a plan is searched for, the last one shows where the roads are.
            plan = plan ?? m_ArrowsOf; if (plan != m_SpotsOf) { m_SpotsOf = plan; m_Spots = plan == null ? new List<Pointed.Spot>() : Pointed.Spots(plan); }
            var eye = Camera.main; m_Near = null; m_Between = false; m_NearFar = m_NearEdge = 1e9; float scale = Screen.height / 1080f; float2 mouse = default(float2);
            if (eye != null && plan != null)
            {
                var lens0 = EyeMap.Of(eye); mouse = Pointer(eye); m_Pointing = new V(mouse.x / scale, mouse.y / scale); m_ToEdges.Clear(); foreach (var a in m_Arrows) { double d = Arrows3D.Far(a, lens0, mouse, out double half) / scale; m_ToEdges.Add(Math.Max(0, d - half / scale)); if (d < m_NearFar) { m_NearFar = d; m_NearEdge = Math.Max(0, d - half / scale); m_Near = a; } }
                m_Steady.Hold(m_Near, m_NearFar);
            }
            if (p != null) m_HitAt = Now; else if (Now - m_HitAt < kBlink) return null;
            if (eye == null || plan == null || p == null) { m_Lit = null; m_Marks.Clear(); return null; }
            var lens = EyeMap.Of(eye); float wide = 540f / math.tan(math.radians(eye.fieldOfView) / 2f); var pointer = new V(mouse.x / scale, mouse.y / scale);
            Func<P, KeyValuePair<V, double>> see = at => { var s = lens.At(at); return new KeyValuePair<V, double>(new V(s.x / scale, s.y / scale), s.z > 0 ? wide / s.z : 0); };
            var on = Pointed.Under(m_Spots, see, pointer, m_Far);
            m_Marks.Clear(); double flat = Math.Abs(lens.forward.y); for (int i = 0; i < m_Handles.Count; i++) { var h = m_Handles[i]; double metre = see(h.at).Value; if (metre > 0) m_Marks.Add(new Pointed.Mark { point = h, at = StandsAt(i).at, half = Pointed.kPoint * metre, high = Pointed.kPoint * metre * flat }); }
            m_Between = Pointed.Between(m_ToEdges.Concat(m_Marks.Select(x => x.Edge(pointer)))); if (m_Between) { m_Near = null; m_Lit = on?.thing; return on; }
            // On an arrow, a grey one too, it is not at the road or point behind it. Beside one a point that is nearer comes first.
            if (m_NearFar >= Steady.kNear || m_Marks.Any(x => x.Under(pointer) || (x.at - pointer).Length < m_NearEdge)) m_Near = null;
            if (m_Near != null) on = null; m_Lit = on?.thing; return on;
        }
        private static float Far(Camera eye, P at, float2 mouse) { var s = eye.WorldToScreenPoint(Definitions.To(at)); return s.z <= 0 ? 1e9f : math.distance(new float2(s.x, s.y), mouse); }

        /// <summary>The points that show while nothing is dragged, for the texts beside the pointer: they must not cover one. On a screen 1080 high, from its lower edge.</summary>
        internal IEnumerable<V> InSight => m_Placed && !m_Razes && m_Dragged == null ? m_Marks.Select(x => x.at).Concat(m_ArrowsAt) : Enumerable.Empty<V>();
        /// <summary>Where the pointer is on the screen.</summary>
        private float2 Pointer(Camera eye) { var p = hand?.On is P on ? eye.WorldToScreenPoint(Definitions.To(on)) : InputManager.instance.mousePosition; return new float2(p.x, p.y); }

        /// <summary>The arrows that take a road up or down. True when the click was for one of them.</summary>
        private bool Click(bool pressed)
        {
            var plan = m_ArrowsOf; m_Over = m_Grey = null; if (m_Near == null) return false; if (m_Near.Value.off) { m_Grey = m_Near; return pressed; } // it can go no further, and this click was still for the arrow
            m_Over = m_Near; if (!pressed) return false;
            Begin("arrow"); m_Relax = false; choice.Settle(); Hold(); By(Choice.kArrow); if (m_Over.Value.AtEnd) choice.Raise(m_Over.Value.ramp, m_Over.Value.height.Value, plan); else if (m_Over.Value.ramp != null) choice.Lift(m_Over.Value.ramp, m_Over.Value.to, plan.type); else choice.Order(m_Over.Value.to, plan.type); bool end = m_Over.Value.AtEnd; m_ArrowsOf = null; m_Relax = choice.Holds && !end; m_Over = null; End(); Change(); m_MovedAt -= kRest;
            if (end) { m_DragPlan = m_Else = plan; m_Counted = true; m_CountedAs = "arrow"; } return true; // only the height of that end changes, so no size gives way for it, and should another shape come the one from before stays
        }

        // ---- what overlaps slides apart while the camera rests ----

        private struct Seen { public V at; public P place; public double zoom; }
        private readonly Apart m_Apart = new Apart();
        private readonly Dictionary<string, Seen> m_Seen = new Dictionary<string, Seen>();
        private readonly Dictionary<string, double> m_Nearer = new Dictionary<string, double>();
        private readonly List<V> m_ArrowsAt = new List<V>();
        private List<Drawn.Handle> m_KeysOf; private List<string> m_Keys = new List<string>(); private Dictionary<Drawn.Handle, string> m_KeyOf = new Dictionary<Drawn.Handle, string>();
        private string[] m_KeyAt = new string[0];
        private int m_Times;
        /// <summary>The last change was that of a size and not a click on an arrow: points go with their roads.</summary>
        private bool m_Follow;

        /// <summary>Where a point is drawn: on the screen and on the map.</summary>
        private Seen StandsAt(int i) { if (m_KeysOf != m_Handles) return Stands(m_Handles[i]); return m_Seen.TryGetValue(m_KeyAt[i], out var s) ? s : new Seen { place = m_Handles[i].at, zoom = 1, at = OnScreen(m_Handles[i].at) }; }
        private Seen Stands(Drawn.Handle h) => m_KeyOf.TryGetValue(h, out var key) && m_Seen.TryGetValue(key, out var s) ? s : new Seen { place = h.at, zoom = 1, at = OnScreen(h.at) };
        private static V OnScreen(P p) { var eye = Camera.main; if (eye == null) return new V(-1e6, -1e6); var s = EyeMap.Of(eye).At(p); float scale = Screen.height / 1080f; return s.z > 0 ? new V(s.x / scale, s.y / scale) : new V(-1e6, -1e6); }

        /// <summary>A place on the map that is seen at this place of the screen. It is never lower than the true one, so that the ground doesn't hide it: down the screen it comes nearer to the eye. zoom: how much smaller it has to be for that.</summary>
        private static P OnMap(Camera eye, P real, V at, double nearer, out double zoom)
        {
            float scale = Screen.height / 1080f; Vector3 from = eye.transform.position, p = eye.ScreenToWorldPoint(new Vector3((float)at.x * scale, (float)at.z * scale, eye.WorldToScreenPoint(Definitions.To(real)).z)); zoom = nearer;
            if (p.y < real.y && from.y > real.y + 1) zoom *= (from.y - real.y) / (from.y - p.y); p = from + (p - from) * (float)zoom; return new P(new V(p.x, p.z), p.y);
        }

        /// <summary>For what the places were last worked out.</summary>
        private int m_SpreadBy; private Drawn m_SpreadOf; private List<Drawn.Handle> m_SpreadFor; private List<Drawn.Arrow> m_SpreadWith; private (bool follow, bool busy, bool wide) m_SpreadAs;
        private void Spread(Drawn plan)
        {
            var eye = Camera.main; if (m_KeysOf != m_Handles) { m_KeysOf = m_Handles; m_Keys = Apart.Keys(m_Handles); m_KeyOf = new Dictionary<Drawn.Handle, string>(); for (int i = 0; i < m_Handles.Count; i++) m_KeyOf[m_Handles[i]] = m_Keys[i]; m_KeyAt = m_Handles.Select(h => m_KeyOf[h]).ToArray(); }
            // While all rests nothing changes: neither the camera nor what there is to place.
            var from0 = plan ?? m_ArrowsOf; bool busy = !Fresh || m_Planner.Waited; int looks = eye == null ? 0 : EyeMap.Of(eye).Times; if (eye != null && hand == null && from0 != null && m_Apart.Quiet && looks == m_SpreadBy && from0 == m_SpreadOf && m_Handles == m_SpreadFor && m_Arrows == m_SpreadWith && m_Follow == m_SpreadAs.follow && busy == m_SpreadAs.busy && m_Advanced == m_SpreadAs.wide) { m_Apart.Pass(Now); return; }
            m_SpreadBy = looks; m_SpreadOf = from0; m_SpreadFor = m_Handles; m_SpreadWith = m_Arrows; m_SpreadAs = (m_Follow, busy, m_Advanced); m_ArrowsAt.Clear();
            // The test inside the game points at true places.
            m_Seen.Clear(); m_Things = new List<Apart.Thing>(); plan = plan ?? m_ArrowsOf; if (eye == null || plan == null || hand != null) return; var lens = EyeMap.Of(eye); double scale = Screen.height / 1080.0, wide = 540 / Math.Tan(eye.fieldOfView * Math.PI / 360); if (plan != m_SpotsOf) { m_SpotsOf = plan; m_Spots = Pointed.Spots(plan); }
            for (int i = 0; i < m_Arrows.Count; i++) { var a = m_Arrows[i]; a.moved = null; m_Arrows[i] = a; }
            Func<P, KeyValuePair<V, double>> see = at => { var s = lens.At(at); return new KeyValuePair<V, double>(new V(s.x / scale, s.y / scale), s.z > 0 ? wide / s.z : 0); };
            var things = Apart.Of(plan, m_Spots, m_Handles, m_Keys, m_Arrows, see, a => { var box = Arrows3D.Box(a, lens); for (int i = 0; i < 4; i++) box[i] /= scale; return box; }); Vector3 f = eye.transform.forward * (float)wide, u = eye.transform.up * (float)wide, from = eye.transform.position; double away = Math.Max(20, Vector3.Distance(from, Definitions.To(new P(plan.aim.at, plan.aim.ground)))), pixels = wide / away;
            m_Apart.Step(Now, new[] { f.x, f.y, f.z, u.x, u.y, u.z, from.x * pixels, from.y * pixels, from.z * pixels, wide }, things, m_Follow, busy, Apart.Covered(Screen.width / scale, m_Advanced), Screen.width / scale);
            var real = m_Arrows.GroupBy(Apart.Key).ToDictionary(g => g.Key, g => g.First().at); for (int i = 0; i < m_Handles.Count; i++) real[m_Keys[i]] = m_Handles[i].at;
            if (m_Times != m_Apart.Times)
            {
                // Before a hill they come nearer to the eye still.
                m_Times = m_Apart.Times; m_Nearer.Clear(); City city = null; foreach (var x in m_Apart.Goals) if (real.TryGetValue(x.Key, out var at) && (see(at).Key - x.Value).Length > 1) { city = city ?? new City(MainThreadSystem.Instance); double n = 1; for (int k = 0; k < 20; k++, n *= 0.95) { var p = OnMap(eye, at, x.Value, n, out _); if (p.y >= Math.Min(at.y, city.Ground(p.Flat) + 1)) { if (p.y > city.Ground(p.Flat)) break; } } m_Nearer[x.Key] = n; }
            }
            m_Things = things; m_Real = real; Put(eye, m_Apart.At);
        }

        private bool m_Back;
        private bool Moves => m_Things.Any(t => { V now = m_Apart.At(t.key, t.at); return (m_Apart.Before(t.key, t.at) - now).Length > 0.5 || (m_Apart.Goal(t.key, t.at) - now).Length > 0.5; });
        private List<Apart.Thing> m_Things = new List<Apart.Thing>(); private Dictionary<string, P> m_Real;
        /// <summary>Takes these places of the screen for all things: what is drawn there, and what a click there takes.</summary>
        private void Put(Camera eye, Func<string, V, V> places)
        {
            m_ArrowsAt.Clear(); foreach (var t in m_Things)
            {
                var at = m_Real[t.key]; V p = places(t.key, t.at); var s = new Seen { at = p, place = at, zoom = 1 };
                if ((p - t.at).Length > 0.05) { s.place = OnMap(eye, at, p, m_Nearer.TryGetValue(t.key, out double n) ? n : 1, out s.zoom); }
                m_Seen[t.key] = s;
            }
            for (int i = 0; i < m_Arrows.Count; i++) if (m_Seen.TryGetValue(Apart.Key(m_Arrows[i]), out var s)) { var a = m_Arrows[i]; a.moved = s.place.Equals(a.at) ? (P?)null : s.place; a.zoom = s.zoom; m_Arrows[i] = a; }
            foreach (var t in m_Things) if (!t.disc) { V p = m_Seen[t.key].at; foreach (double x in new[] { 0.1, 0.5, 0.9 }) foreach (double y in new[] { 0.3, 0.6, 0.95 }) m_ArrowsAt.Add(new V(p.x + t.left + (t.right - t.left) * x, p.z + t.down + (t.up - t.down) * y)); }
        }

        // A point that stood aside when it was taken goes back to its road quickly, and then with the pointer.
        private string m_GrabKey; private V m_GrabOff; private float m_GrabAt;
        private void Grab(Camera eye, Drawn.Handle h) { m_GrabKey = null; m_GrabOff = new V(); if (h.knob == Pull.kAside && !m_KeyOf.ContainsKey(h) || !m_KeyOf.TryGetValue(h, out m_GrabKey)) return; m_GrabOff = Stands(h).at - OnScreen(h.at); m_GrabAt = Now; }

        /// <summary>Puts the arrows on the map: those of the newest plan, while the next one is searched for too. Where they stand: Steady.</summary>
        private void Stand(Drawn plan)
        {
            if (plan != null) m_ArrowsFrom = plan; else if (m_ArrowsFrom != null && m_Aim != null && m_ArrowsFrom.aim.Near(m_Aim) && (choice.type == null || choice.type.name == m_ArrowsFrom.type)) plan = m_ArrowsFrom;
            int now = choice.layers != 0 ? choice.Layer : plan?.layers ?? 0; if (plan == m_ArrowsOf && now == m_ArrowsNow && m_ArrowsHeld == m_Steady.Held) return;
            m_ArrowsOf = plan; m_ArrowsNow = now; m_ArrowsHeld = m_Steady.Held; m_Arrows = plan?.Arrows(now) ?? new List<Drawn.Arrow>(); if (plan == null) return; m_Arrows.AddRange(plan.RampArrows(r => choice.Lifted(r, plan), m_Arrows)); m_Arrows.AddRange(plan.EndArrows()); var city = new City(MainThreadSystem.Instance);
            var near = new Blocked.Near(plan, city, choice.Fixed("highway_slope", out double steep) ? steep / 100 : 0); for (int i = 0; i < m_Arrows.Count; i++) if (m_Arrows[i].ramp == null && near.Why(m_Arrows[i].to) is string no) { var a = m_Arrows[i]; a.off = true; a.no = no; m_Arrows[i] = a; }
            m_Arrows = m_Steady.Place(m_Arrows.Select(a => { a.at = new P(a.at.Flat, Math.Max(a.at.y, city.Ground(a.at.Flat))); return a; }).ToList(), plan, now); // above a tunnel on the ground
        }

        /// <summary>The size while a handle is dragged: away from the middle makes it larger, in steps of 0.1 m.</summary>
        private double Dragged()
        {
            var h = m_Dragged.Value; var row = Sheet.Find(choice.Shape, h.knob);
            if (h.knob == Drawn.kBend) { double bend = m_BendFrom; m_DragPlan.Pull(h, h.at.Flat + (m_Hand - m_Pulled), ref bend, ref m_Bending); m_BendNow = Math.Round(Math.Max(-choice.MostBend, Math.Min(choice.MostBend, bend)), 2); return h.value; }
            if (h.knob == Settings.kStub)
            {
                // The end goes where the pointer is: sideways its side bends, and in or out it gets another length, both at once.
                V to = h.at.Flat + (m_Hand - m_Pulled); if (Legs == Legs.Straight && !Turns(h)) { h = Straightened(h); V at = From(h), way = h.from != null ? h.way : (h.at.Flat - at) * (1 / Math.Max(1, (h.at.Flat - at).Length)); double along = (to - at).Dot(way); to = at + way * (h.from != null ? along : Math.Max(1, along)); }
                else if (m_Snap?.alone != true && Turns(h))
                {
                    double by = m_DragPlan.Swing(Straightened(h), to, out double turn); if (h.phase != null && m_Bending) turn += 360 * Math.Round((m_BendNow - turn) / 360); /* it can go round more than once */ m_Bending |= turn != 0; m_BendNow = Math.Round(turn, 1); if (m_Snap != null) m_Snap.round = m_BendNow;
                    if (m_Bending && !m_Longer && Math.Abs(by) < kSteady && !Astray(h, to)) return h.value;
                }
                // How long a bent leg was asked to be says nothing about a straight one, so back in its line it counts from where the drag began.
                if (m_Snap?.Bows == true && !m_WasLed && (to - h.at.Flat).Length < 2) return h.value; // back where it was
                var live = m_Live; if (m_Snap?.Bows == true && !m_WasLed && live != null && live.ends.Any(e => e.own == h.own && Math.Abs((e.at.Flat - From(h)).Dot(new V(h.way.z, -h.way.x))) > 1)) live = null;
                return Within(row, m_DragPlan.Reach(h, to, live, live == null ? h.value : m_GoodSize));
            }
            else if (h.knob == Lookout.kSet) return Choice.Looks(m_DragPlan, h, true, h.value + (m_Hand - m_Pulled).Dot(h.way))[h.own];
            return Within(row, Pulled(h));
        }
        /// <summary>The size that a ramp is pulled to, also where its setting doesn't go that far.</summary>
        private double Pulled(Drawn.Handle h) => h.value + (h.pull is V side ? (m_Hand - m_Pulled).Dot(side) : (m_Hand - From(h)).Length - m_DragFrom) * h.perMetre;
        private static double Within(Row row, double v) => Math.Round(row == null ? v : Math.Max(row.Pulled, Math.Min(row.most, v)), 1);
        /// <summary>A road that is only swung keeps its length until the pointer is this many metres further in or out.</summary>
        private const double kSteady = 3;
        /// <summary>But not when its end came out this many metres from the pointer, because the swing made the road longer or shorter. Then it gets the length that it is pulled to.</summary>
        private const double kOff = 20;
        private bool Astray(Drawn.Handle h, V to) => m_Live != null && Math.Abs(m_DragPlan.Reach(h, to, m_Live, m_GoodSize) - m_GoodSize) >= kOff;
        /// <summary>The end of a road that is held can't get shorter, or longer.</summary>
        internal string AtLimit { get { var row = m_Dragged?.knob == Settings.kStub ? Sheet.Find(choice.Shape, Settings.kStub) : null; if (row == null || Held || m_Led) return null; double v = Dragged(); return v < row.least && v < (m_Live ?? m_DragPlan).ends.Where(e => e.own == m_Dragged.Value.own).Select(e => e.value).DefaultIfEmpty(row.least).First() - kSteady ? "SHORTEST" : v >= row.most ? "LONGEST" : null; } }

        // ---- lines on the ground ----

        private static readonly Color s_Thick = new Color(0.45f, 0.75f, 0.95f, 0.9f), s_ThickRoad = new Color(1f, 0.62f, 0.2f, 0.9f), s_Edge = new Color(0.08f, 0.14f, 0.2f, 0.95f);
        private static readonly Color s_Line = new Color(0.55f, 0.85f, 1f, 0.75f), s_Faint = new Color(0.55f, 0.85f, 1f, 0.3f), s_Road = new Color(1f, 0.62f, 0.2f, 0.85f), s_FaintRoad = new Color(1f, 0.62f, 0.2f, 0.4f), s_Past = new Color(1f, 0.4f, 0.35f, 0.5f), s_Handle = new Color(1f, 1f, 1f, 0.95f), s_Touched = new Color(0.3f, 1f, 0.35f, 0.95f), s_Hot = new Color(0.3f, 1f, 0.35f, 1f);

        private readonly Cross m_Cross = new Cross();

        /// <summary>The arrows and the line round it stay from frame to frame: see Strips.</summary>
        private Strips m_Strips; private readonly List<Arrows3D.Stood> m_Laid = new List<Arrows3D.Stood>();
        private void Paint(Drawn shown) { try { Paints(shown); } finally { m_Strips.Done(); } }
        private void Paints(Drawn shown)
        {
            if (m_Back) { m_Back = false; if (Camera.main != null) Put(Camera.main, m_Apart.At); }
            var aim = m_Aim; if (aim == null) return; bool rests = false; var b = m_Overlay.GetBuffer(out var before); before.Complete(); Pace.Lap("waiting to draw"); var ground = new float3((float)aim.at.x, (float)aim.ground, (float)aim.at.z);
            bool lines = Lines && (shown ?? Last) != null && (shown ?? Last).aim.Same(aim); if (lines) Thick(b, shown ?? Last); PaintDitch(b); PaintSlopes(b);
            if (shown == null && !lines)
            {
                // When nothing can be shown, the last one that was is only drawn in red lines, so that nobody takes it for an answer to what was set since.
                var last = Last; bool past = Refused != null;
                if (last != null && last != m_Ghost && last != m_Preview && (last.aim.Free ? past && aim.Free : last.aim.Same(aim))) { var to = last.To(aim, choice.rotation); foreach (var r in last.roads) b.DrawCurve(past ? s_Past : r.track.StartsWith("road", StringComparison.Ordinal) ? s_FaintRoad : s_Faint, Definitions.To(r.curve, to), 5f); }
                // One that goes away in this very frame no longer counts, or there would be nothing at all for a moment.
                bool stays = m_Dragged != null || Along(why: Refused) != null; if (stays && m_Ghost != null && (m_Turned || !m_Placed)) return; rests = stays && (m_Ghost != null || m_Preview != null && last == m_Preview);
                if (!rests) b.DrawCircle(s_Line, ground, 24f);
                // Highways are blue, and the normal road that crosses one is orange.
                if (!rests) foreach (var l in m_Cross.At(new City(MainThreadSystem.Instance), choice, aim, (long)Now))
                    b.DrawDashedLine(l.road ? s_Road : s_Line, new Colossal.Mathematics.Line3.Segment(ground, ground + new float3((float)l.way.x, 0f, (float)l.way.z) * 120f), 4f, 12f, 8f);
                // The cross stays while it is turned, and turns along ("something i don't like: The crosshair becomes invisible as you right click+drag to rotate", owner, 1 January 2027). The points and arrows come back with the next shape.
                if (m_Turned) return;
            }
            // Else nobody could tell on the map that it is no answer (owner's recording, 27 December 2026: an interchange at the open end of a highway).
            if (shown != null && Barred) foreach (var r in shown.roads) b.DrawCurve(s_Past, Definitions.To(r.curve, p => new P(p.Flat, p.y + 0.5)), Wide(r.prefab));
            // While the next one is searched for only the points and arrows are drawn, on the preview that stays.
            if (!rests) { DrawTouched(b); DrawWrong(b); Outlined(b); }
            Pace.Lap("drawing lines"); var eye = Camera.main;
            if (m_Placed && m_Dragged == null && eye != null) { Arrows3D.Lay(m_Arrows, eye, m_Over, m_Laid); m_Strips.Arrows(b, m_Laid); }
            Pace.Lap("drawing arrows"); if (!m_Placed || m_HandlesOf == null) return;
            var held = m_Dragged ?? m_Early ?? m_Under ?? m_Soon; Drawn.Handle? mine = null;
            // On the newest plan the point that is dragged is the one of the same ramp, or else the nearest for the same size.
            if (held != null) foreach (var h in m_Handles.Where(h => h.knob == held.Value.knob && h.own == held.Value.own)) if (mine == null || (h.at.Flat - held.Value.at.Flat).Length < (mine.Value.at.Flat - held.Value.at.Flat).Length) mine = h;
            var top = m_Strips.Top(b); Shine(top); Sighted(b); Pace.Lap("drawing the ring");
            for (int i = 0; i < m_Handles.Count; i++) if (m_Dragged == null || mine != null && mine.Value.at.Flat.Equals(m_Handles[i].at.Flat))
            {
                var h = m_Handles[i]; bool own = mine != null && mine.Value.at.Flat.Equals(h.at.Flat), hot = own || held != null && held.Value.knob == h.knob && !Alone; var at = Definitions.To(h.at) + new float3(0, 1f, 0); var spot = at; float size = 1;
                if (m_Dragged == null) { var seen = StandsAt(i); spot = Definitions.To(seen.place) + new float3(0, 1f, 0); size = (float)seen.zoom; }
                else if (own && eye != null && m_GrabOff.Length * (1 - Apart.Ease(Now - m_GrabAt)) is double left && left > 0.5) { spot = Definitions.To(OnMap(eye, h.at, OnScreen(h.at) + m_GrabOff * (left / m_GrabOff.Length), 1, out double zoom)) + new float3(0, 1f, 0); size = (float)zoom; }
                top.DrawCircle(new Color(0.1f, 0.15f, 0.2f, 0.9f), hot ? s_Hot : s_Handle, 1.5f * size, 0, new float2(0f, 1f), spot, 14f * size);
                if (m_Dragged == null || !own) continue;
                // How far the plan is still behind the pointer.
                V to = Asked(h);
                Calm.Live.behind = (to - h.at.Flat).Length; if (Calm.Live.behind < 3) continue; var there = at + new float3((float)(to.x - h.at.x), 0f, (float)(to.z - h.at.z));
                top.DrawDashedLine(s_Hot, new Colossal.Mathematics.Line3.Segment(at, there), 2f, 5f, 3f); top.DrawCircle(new Color(0.1f, 0.15f, 0.2f, 0.9f), s_Hot, 1.5f, 0, new float2(0f, 1f), there, 14f);
            }
        }

        /// <summary>Where a point of what is dragged should be now.</summary>
        private V Asked(Drawn.Handle h)
        {
            if (h.knob == Settings.kStub) return m_Dragged.Value.at.Flat + (m_Hand - m_Pulled); if (h.knob == Lookout.kSet) return h.at.Flat + h.way * (Dragged() - h.value); /* it stands beside its road and goes along it */ if (h.knob == Pull.kAside) return (m_DragPlan.pulls.TryGetValue(h.track, out var from) && Math.Abs(from.came) > 0.5 ? from.place : m_Dragged.Value.at.Flat) + (m_Hand - m_Pulled); var u = h.pull ?? h.at.Flat - m_DragPlan.aim.at; return h.at.Flat + (u.Length > 0.5 ? u * ((Dragged() - h.value) / h.perMetre / u.Length) : new V());
        }

        private readonly Outline m_Sketch = new Outline();
        private List<P[]> m_Outline;
        private float m_OutlineWide, m_OutlineAt;
        /// <summary>Where the mouse was for the last sketch, and what the lines are made from and were compared with.</summary>
        private V? m_SketchedAt;
        private object m_OutlineFrom, m_OutlineOn; private bool m_OutlineThere;
        private static readonly Color s_Outlined = new Color(0.45f, 0.85f, 1f, 0.95f);

        /// <summary>The question for where the mouse is now, with everything that a pull sets. The choice stays as the last question of the pull has set it.</summary>
        private string Sketched(Drawn.Handle h)
        {
            var kept = choice.Note(); var aim = m_Aim; bool led = m_Led, bowed = m_Bowed; try
            {
                V by = m_Hand - m_Pulled, to = h.at.Flat + by; if (OverRamp) { choice.TakeRamp(m_DragPlan, h.track, h.at.Flat, by, m_Alone); return Sketched(m_Aim); }
                double v = Dragged();
                if (m_Snap != null) { bool longer = m_Longer || Math.Abs(v - h.value) >= Choice.kFine / 2, was = m_Longer; m_Aim = m_Snap.Put(); m_Longer = longer; SetEnd(h, to, v, m_Snap.Link != null); m_Longer = was; }
                else { choice.Drag(m_DragPlan, h, Alone, h.knob == Drawn.kBend ? (double?)null : v); if (h.knob == Drawn.kBend) choice.Bend(h.Second, h.Behind, m_BendNow); }
                return Sketched(m_Aim);
            }
            finally { kept(); m_Aim = aim; m_Led = led; m_Bowed = bowed; }
        }
        private string Sketched(Aim aim) => choice.AskOn(aim, m_DragPlan, true, 1).ToString(Newtonsoft.Json.Formatting.None);

        /// <summary>What is pulled, at the mouse at once as thin lines. They fade when the solved shape lies there. The dashes show how it was.</summary>
        private void Outlined(OverlayRenderSystem.Buffer b)
        {
            if (!Calm.Outlined || !m_Placed) { m_Outline = null; m_OutlineFrom = null; return; } bool waits;
            if (m_Dragged != null)
            {
                if (m_Still || m_Click) return; var h = m_Dragged.Value; string track = h.track ?? m_DragTrack; if (!Outline.Has(h) || (m_Hand - m_Pulled).Length < 1) { m_Outline = null; m_OutlineFrom = null; return; }
                if (m_Sketch.Free && (m_SketchedAt == null || (m_Hand - m_SketchedAt.Value).Length > 0.5)) { m_SketchedAt = m_Hand; m_Sketch.Ask(Sketched(h)); }
                // One that comes later still shows where the mouse was. Without any the old shape bends.
                bool end = h.knob == Settings.kStub; V to = end ? EndAt(h) : Asked(h); var lines = m_Sketch.Lines; object from = lines ?? (object)m_DragPlan;
                if (lines != m_OutlineFrom || lines == null || end) { m_Outline = Outline.Of(lines, m_Live ?? m_DragPlan, h, track, to, end ? m_Snap?.alone == true || Alone || Bows : true); if (m_Outline == null && !end && h.knob != Drawn.kBend && Outline.Bent(m_DragPlan, track, h.at.Flat, to - h.at.Flat) is P[] bent) m_Outline = new List<P[]> { bent }; }
                if (from != m_OutlineFrom || m_Live != m_OutlineOn) { m_OutlineFrom = from; m_OutlineOn = m_Live; m_OutlineThere = lines != null && m_Outline != null && m_Live != null && Outline.Off(m_Outline, m_Live, Outline.Thing(h, track)) < Outline.kThere; }
                waits = !m_OutlineThere && (m_LiveFor == null || m_Planner.Waited || m_None || (m_Hand - m_AskedAt).Length >= kGone); string of = Outline.Thing(h, track), prefab = m_DragPlan.roads.FirstOrDefault(r => Outline.Of(r.track) == of)?.prefab; m_OutlineWide = prefab == null ? 10 : Wide(prefab);
            }
            else waits = m_Relax || !Fresh || m_Planner.Waited;
            if (m_Outline == null) return; if (waits) m_OutlineAt = Now; double left = 1 - (Now - m_OutlineAt) / Outline.kFade; if (left <= 0) { if (m_Dragged == null) { m_Outline = null; m_OutlineFrom = null; } return; }
            var c = s_Outlined; c.a *= (float)left; foreach (var line in m_Outline) foreach (var edge in Outline.Edges(Outline.Thin(line), m_OutlineWide)) for (int i = 1; i < edge.Length; i++) b.DrawLine(c, new Colossal.Mathematics.Line3.Segment(Definitions.To(edge[i - 1]) + new float3(0, 1f, 0), Definitions.To(edge[i]) + new float3(0, 1f, 0)), 1.2f);
        }
        /// <summary>Where the end that is pulled comes to lie: at the mouse, or at the road that it joins. One that is only swung stays as far out as it is in the newest shape.</summary>
        private V EndAt(Drawn.Handle h)
        {
            if (m_Snap?.Link != null) return m_Snap.Link.at; V to = Asked(h), at = m_Aim.at; if (m_Longer || !m_Bending || m_Snap?.alone == true || Bows || m_Live == null || (to - at).Length < 1) return to;
            foreach (var e in m_Live.ends) if (e.own == h.own) return at + (to - at) * ((e.at.Flat - at).Length / (to - at).Length); return to;
        }
        private float Wide(string prefab) { if (!m_Widths.TryGetValue(prefab, out float wide)) m_Widths[prefab] = wide = (float)(new City(MainThreadSystem.Instance).Named(prefab, out _)?.width ?? 12); return wide; }

        private static void Point(OverlayRenderSystem.Buffer b, P at, Color c) => b.DrawCircle(new Color(0.1f, 0.15f, 0.2f, 0.9f), c, 1.5f, 0, new float2(0f, 1f), Definitions.To(at) + new float3(0, 1f, 0), 14f);

        private static readonly Color s_Sight = new Color(0.55f, 0.85f, 1f, 0.55f), s_SightHot = new Color(0.55f, 0.85f, 1f, 0.95f); private object m_SightOf; private string m_SightAs; private V[] m_Ring; private List<float3> m_Sight = new List<float3>();
        /// <summary>
        /// The line round it up to which its roads follow the land (R, 29 December 2026: "the ring will tell us how far the solver looks out and by pulling it it will tell the solver how far to look"). While one of its points is held it is where the
        /// pointer asks for it, at once. While anything else is pulled it is hidden like the other points. It isn't there where no road of it can be set.
        /// </summary>
        private void Sighted(OverlayRenderSystem.Buffer b)
        {
            if (m_Razes || m_Dragged != null && m_Dragged.Value.knob != Lookout.kSet || m_HandlesOf.sights.All(h => h.own == null)) return; bool held = m_Dragged != null; Ring(held ? m_DragPlan : m_HandlesOf);
            var c = held || m_Under?.knob == Lookout.kSet ? s_SightHot : s_Sight; m_Strips.Line(m_Sight, c, () => { for (int i = 0; i < m_Sight.Count; i++) b.DrawLine(c, c, 0f, OverlayRenderSystem.StyleFlags.Projected, new Colossal.Mathematics.Line3.Segment(m_Sight[i], m_Sight[(i + 1) % m_Sight.Count]), 4f, new float2(1f, 1f)); });
        }

        /// <summary>The line of a plan as it is now, also while one of its points is held.</summary>
        private V[] Ring(Drawn plan)
        {
            string own = null, other = null; double far = 0, others = 0;
            if (m_Dragged != null && m_Dragged.Value.knob == Lookout.kSet) { own = m_Dragged.Value.own; foreach (var x in Choice.Looks(plan, m_Dragged.Value, Alone, Dragged())) if (x.Key == own) far = x.Value; else { other = x.Key; others = x.Value; } }
            string now = FormattableString.Invariant($"{own} {far:0} {other} {others:0}"); if (plan != m_SightOf || now != m_SightAs) { m_SightOf = plan; m_SightAs = now; var city = new City(MainThreadSystem.Instance); m_Ring = plan.Sight(own, far, other, others); m_Sight = m_Ring.Select(v => Definitions.To(new P(v, city.Ground(v)))).ToList(); }
            return m_Ring;
        }

        /// <summary>The same line for TreesView.cs, also where it isn't drawn: round the shape that follows the pointer too. Null where nothing is shaped.</summary>
        internal V[] Around
        {
            get
            {
                if (m_Razes || m_Taking != null) return null; var plan = m_Dragged != null ? m_DragPlan : m_HandlesOf; if (plan != null) return plan.sights.Count == 0 ? null : Ring(plan); if (m_Ghost == null || m_Ghost.sights.Count == 0) return null;
                if (m_GhostRingOf != m_GhostMove) { m_GhostRingOf = m_GhostMove; m_GhostRing = m_Ghost.Sight().Select(v => m_GhostMove(new P(v, 0)).Flat).ToArray(); } return m_GhostRing;
            }
        }
        /// <summary>How the shape that follows the pointer lies from where it was worked out.</summary>
        private Func<P, P> m_GhostMove, m_GhostRingOf;
        private V[] m_GhostRing;

        private static readonly Color s_Lit = new Color(1f, 1f, 1f, 0.35f), s_Was = new Color(1f, 1f, 1f, 0.6f);
        /// <summary>What the pointer is at gets a light line, and on an arrow the road that it is for. While a ramp is dragged there are dashes where it was.</summary>
        private void Shine(OverlayRenderSystem.Buffer b)
        {
            if (m_Dragged != null) { if (m_DragTrack != null) foreach (var r in m_DragPlan.roads.Where(r => r.track == m_DragTrack)) b.DrawDashedCurve(s_Was, Definitions.To(r.curve, p => new P(p.Flat, p.y + 1)), 1.5f, 8f, 6f); return; }
            if (m_Lit != null || m_Over != null) foreach (var r in m_HandlesOf.roads.Where(r => m_Over != null ? Pointed.Of(m_Over.Value, Pointed.Thing(r.track)) : Pointed.Thing(r.track) == m_Lit)) b.DrawCurve(s_Lit, Definitions.To(r.curve, p => new P(p.Flat, p.y + 1)), 3f);
        }

        /// <summary>A plan as ribbons as wide as its roads and at their heights, each with a darker one below it, so that they look like slabs.</summary>
        private void Thick(OverlayRenderSystem.Buffer b, Drawn plan)
        {
            City city = null;
            foreach (var r in plan.roads)
            {
                if (!m_Widths.TryGetValue(r.prefab, out float wide)) { city = city ?? new City(MainThreadSystem.Instance); m_Widths[r.prefab] = wide = (float)(city.Named(r.prefab, out _)?.width ?? 12); }
                bool road = r.track.StartsWith("road", StringComparison.Ordinal); var top = Definitions.To(r.curve, p => new P(p.Flat, p.y + 0.5)); var below = Definitions.To(r.curve, p => new P(p.Flat, p.y - 1.5));
                b.DrawCurve(s_Edge, below, wide); b.DrawCurve(s_Edge, road ? s_ThickRoad : s_Thick, 1f, 0, top, wide);
            }
        }

        // ---- what the preview costs ----

        private void Count()
        {
            int price = 0, zoned = 0; const TempFlags kPaid = TempFlags.Create | TempFlags.Delete | TempFlags.Modify | TempFlags.Replace | TempFlags.Upgrade | TempFlags.RemoveCost;
            using (var all = m_Temps.ToEntityArray(Allocator.Temp))
                foreach (var e in all)
                {
                    var t = EntityManager.GetComponentData<Temp>(e); if ((t.m_Flags & kPaid) != 0 && (t.m_Flags & TempFlags.Cancel) == 0) price += t.m_Cost;
                    if ((t.m_Flags & TempFlags.Delete) != 0 && EntityManager.HasComponent<Building>(e) && Grown(e)) zoned++;
                }
            using (var all = m_Warned.ToEntityArray(Allocator.Temp)) foreach (var e in all) if (Grown(e)) zoned++;
            m_Price = price; m_Zoned = zoned;
        }

        private bool Grown(Entity e) => EntityManager.HasComponent<PrefabRef>(e) && EntityManager.HasComponent<SpawnableBuildingData>(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab);
    }
}
