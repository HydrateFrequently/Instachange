using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.UI.Binding;
using Game.Input;
using Game.Prefabs;
using Game.UI;
using Game.UI.Localization;
using Game.UI.Tooltip;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RampSolver;
using Unity.Mathematics;

namespace Instachange
{
    /// <summary>The bridge to the panels in src/UI: one text with everything they show, and one trigger for everything they set. It also adds the tab once the roads are there.</summary>
    public partial class PanelSystem : UISystemBase
    {
        private const string kGroup = "instachange";
        private InterchangeTool m_Tool;
        private CleanTool m_Clean;
        private ValueBinding<string> m_State;
        private int m_Frame;
        /// <summary>The last error that was written to the log: the same one in every frame would fill it.</summary>
        private string m_Wrong;

        protected override void OnCreate()
        {
            base.OnCreate(); m_Tool = World.GetOrCreateSystemManaged<InterchangeTool>(); m_Clean = World.GetOrCreateSystemManaged<CleanTool>();
            AddBinding(m_State = new ValueBinding<string>(kGroup, "state", "{}"));
            AddBinding(new TriggerBinding<string, double>(kGroup, "set", Set));
            // A button, a tick or a lock. Sliders and what the pointer is at report many times in a row, so those use "set".
            AddBinding(new TriggerBinding<string, double>(kGroup, "click", (name, value) => { if (m_Tool.Counts("panel")) Set(name, value); }));
        }

        private void Set(string name, double value) { if (m_Tool.Active) { m_Tool.Set(name, value); m_Frame = 0; } else if (m_Clean.Active) { m_Clean.Set(name, value); m_Frame = 0; } }

        protected override void OnUpdate()
        {
            base.OnUpdate(); var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                if (m_Clean.Active) { if (m_Frame++ % 4 == 0) m_State.Update(m_Clean.State()); return; }
                if (!m_Tool.Active) { if (m_State.value != "{}") m_State.Update("{}"); m_Frame = 0; return; }
                if (m_Frame++ % (Rests ? kSeldom : 4) != 0) return; string now = State(); if (now != m_State.value) m_ChangedAt = UnityEngine.Time.realtimeSinceStartup; m_State.Update(now);
            }
            catch (Exception e) { if (m_Wrong != e.Message) { m_Wrong = e.Message; Mod.log.Error(e, "panel"); } } // the panel keeps what it showed last
            finally { if (m_Tool.Active) Pace.Add(Pace.Part.Panel, watch); }
        }

        /// <summary>To write down all that the panel shows takes some milliseconds. While an interchange only stands there, with the pointer at rest and nothing new for this many seconds, it is done in every so many frames.</summary>
        private const float kRests = 1; private const int kSeldom = 24; private float m_ChangedAt; private UnityEngine.Vector3 m_Mouse;
        private bool Rests
        {
            get
            {
                float now = UnityEngine.Time.realtimeSinceStartup; var mouse = InputManager.instance.mousePosition; if (!mouse.Equals(m_Mouse) || !m_Tool.Placed || m_Tool.Searching || m_Tool.Dragging(out _, out _)) { m_Mouse = mouse; m_ChangedAt = now; }
                return now - m_ChangedAt > kRests;
            }
        }

        private string State()
        {
            var t = m_Tool; var c = t.choice; var plan = t.Plan; var aim = t.Target; var why = t.Why; var wrong = t.Wrong; var ways = t.InTheWay; bool dragging = t.Dragging(out string knob, out double value);
            var o = new JObject
            {
                ["placed"] = t.Placed, ["bulldozer"] = t.Bulldozing, ["placeable"] = t.CanPlace, ["key"] = OptionsPage.FreezeKey, ["undo"] = t.Undoes, ["done"] = t.Done(out int lost), ["lost"] = lost, ["type"] = c.type?.name, ["mixed"] = c.IsMixed, ["found"] = c.type == null && plan != null ? Catalog.Title(Catalog.Of(plan.type)?.title ?? plan.type, plan.flipped) : null,
                ["place"] = aim == null ? (t.JustBuilt ? "built" : "none") : aim.Free ? "free" : aim.links.Count > 0 ? aim.highway != null ? "crossing" : "joined" : aim.star != null || aim.second != null || aim.crossing != null ? "crossing" : aim.highway != null ? "highway" : "ends",
                ["searching"] = t.Searching, ["refused"] = why?.title, ["missing"] = why?.missing ?? 0, ["advice"] = why?.advice, ["a"] = why?.a, ["b"] = why?.b, ["past"] = why != null && plan == null && t.Last != null, ["near"] = why != null && plan != null, ["others"] = t.Refused != null && c.Holds, ["sized"] = t.Sized, ["ready"] = t.Buildable, ["over"] = t.Over, ["ended"] = t.Ended, ["overLocked"] = t.Over != null && c.Locked(t.Over) != null, ["variant"] = t.Variant,
                ["rotation"] = Math.Round(c.rotation), ["angle"] = Math.Round(c.angle, 1), ["leastAngle"] = c.LeastAngle, ["mostAngle"] = c.MostAngle, ["lanes"] = c.LanesAt(aim), ["leastLanes"] = c.LeastLanesAt(aim), ["mostLanes"] = c.MostLanesAt(aim), ["avenue"] = c.avenue, ["left"] = c.left, ["widths"] = new JArray(t.Widths.Select(w => new JObject { ["text"] = w.Text, ["icon"] = w.Icon })), ["width"] = t.WidthAt, ["uneven"] = aim == null ? c.one != null && t.Widths.Count > 0 && t.Widths[t.WidthAt].Uneven : aim.Uneven, ["turned"] = aim?.turned ?? c.turned, ["hasWidth"] = aim == null || aim.TakesWidth(c), ["onAvenue"] = c.OnAvenue(aim) || aim != null && aim.IsAvenue, ["roadLanes"] = c.roadLanes, ["roadMost"] = c.Joins != "road" || aim?.crossing != null ? 0 : aim?.roadMost ?? Choice.kRoads.Length, ["gap"] = Math.Round(c.GapAt(aim), 1), ["leastGap"] = c.LeastGap(aim), ["elevation"] = c.elevation, ["lowest"] = Limits.kLowest, ["highest"] = Limits.kHighest, ["joins"] = aim?.Joins(c) ?? c.Joins,
                ["compact"] = c.compact, ["flow"] = c.flow, ["low"] = c.low, ["tidy"] = c.tidy, ["realistic"] = c.realistic, ["snapRoads"] = c.snapRoads, ["snapEnds"] = c.snapEnds, ["legs"] = (int)t.Legs, ["anyFixed"] = c.Changed(aim) || c.Holds, ["auto"] = c.auto, ["advanced"] = t.Advanced, ["holds"] = c.Holds, ["spokes"] = c.spokes, ["many"] = c.Many(aim), ["leastSpokes"] = c.LeastSpokes, ["mostSpokes"] = Choice.kMostSpokes, ["hasSpokes"] = c.TakesSpokes(aim), ["hasAngle"] = (aim == null || aim.TakesAngle) && !c.Many(aim), ["hasLanes"] = aim == null || aim.TakesLanes(c), ["hasGap"] = aim == null || aim.Free,
                ["bend"] = c.bend, ["bendSplit"] = c.Split(false), ["secondBendSplit"] = c.Split(true), ["secondBend"] = c.secondBend, ["mostBend"] = c.MostBend, ["hasBend"] = (aim == null || aim.TakesBend) && !c.Many(aim), ["hasSecondBend"] = (aim == null || aim.TakesSecondBend) && !c.Many(aim)
            };
            if (plan != null && t.Fresh) o["plan"] = new JObject { ["values"] = new JArray(Caution.Value.Of(plan, c.Locked).Select(v => new JObject { ["text"] = v.text, ["setting"] = v.setting, ["value"] = v.text == "GRADE" ? Math.Round(v.value, 1) : Math.Round(v.value), ["usual"] = Math.Round(v.usual, 1), ["most"] = Math.Round(v.most, 1), ["state"] = v.state, ["unit"] = v.text == "GRADE" ? "%" : "m" })), ["clear"] = Caution.Clear(plan), ["cautions"] = new JArray(Caution.Of(plan, n => c.Fixed(n, out _)).Select(x => new JObject { ["text"] = x.text, ["limit"] = x.limit })), ["price"] = t.Shown ? t.Price : 0, ["zoned"] = t.Shown ? t.Zoned : 0 };
            // The slider shows what came out, and until then what was asked for.
            var last = t.Last; if (plan != null && t.Fresh && (c.type == null || plan.type == c.type.name)) c.Saw(plan.across); var ends = c.Ends; double across = plan != null && t.Fresh ? plan.across : c.Across ?? last?.across ?? ends[0];
            o["size"] = new JObject { ["value"] = Math.Round(across), ["least"] = ends[0], ["most"] = ends[1], ["fixed"] = c.Across != null };
            // Where that size has no room, the slider goes to what came out, and the panel says why.
            if (plan != null && t.Fresh && t.Placed && !t.Searching && c.Across is double asked && Math.Abs(plan.across - asked) > Math.Max(20, asked * 0.03)) o["size"]["missed"] = asked;
            var rows = new JArray(); var main = Sheet.Few(c.type, c.Layer, c.elevation); var advised = why?.Settings();
            Func<string, double> now = n => c.Fixed(n, out double set) || last != null && last.used.TryGetValue(n, out set) ? set : c.type?.knobs.FirstOrDefault(k => k.name == n)?.usual ?? 0;
            foreach (var r in Sheet.Of(c.Shape))
            {
                if (!Sheet.Counts(r.name, aim, c.type, now)) continue;
                bool held = c.Fixed(r.name, out double v); if (!held && !c.Held(r.name, out v)) v = last != null && last.used.TryGetValue(r.name, out double used) ? used : c.Unset(r); if (dragging && knob == r.name && !t.Alone) v = value;
                var row = new JObject { ["name"] = r.name, ["section"] = r.section, ["unit"] = r.unit, ["least"] = r.least, ["most"] = r.most, ["step"] = r.step, ["toggle"] = r.toggle, ["value"] = Math.Round(r.name == Settings.kStub ? Math.Max(r.least, v) : v, 1), ["fixed"] = held || c.Owned(r.name).Count > 0, ["main"] = main.Contains(r.name), ["advised"] = advised?.Contains(r.name) == true || ways.Contains(r.name), ["idle"] = r.name.StartsWith("lane_", StringComparison.Ordinal) && aim?.second == null && c.LanesAt(aim) < 3 };
                var reach = t.Marks(r.name, out bool fresh); if (reach != null && !r.toggle) { row["from"] = Math.Round(reach[0], 1); row["to"] = Math.Round(reach[1], 1); row["fresh"] = fresh; }
                rows.Add(row);
            }
            if (wrong != null)
            {
                var x = new JObject { ["name"] = wrong.name, ["value"] = Math.Round(wrong.value, 2), ["typed"] = wrong.typed, ["why"] = wrong.why?.title, ["missing"] = wrong.why?.missing ?? 0, ["busy"] = t.Blaming }; if (wrong.beyond) { x["least"] = Math.Round(wrong.least, 1); x["most"] = Math.Round(wrong.most, 1); } else if (t.Fitting is double fits) x["nearest"] = Math.Round(fits, 2);
                o["wrong"] = x; o["ways"] = new JArray(ways);
            }
            var squares = Preset.Of(c.IsMixed ? t.TileType : c.type?.name); if (squares.Count > 0) o["presets"] = new JArray(squares.Select(x => new JObject { ["name"] = x.name, ["icon"] = x.IconIn(c.flip), ["on"] = c.Is(x) && t.Suits(x), ["off"] = !t.Suits(x), ["square"] = !x.Square(c, aim) }));
            o["mirror"] = Preset.Mirror(c.Joins, c.left, c.flip); o["rows"] = rows; return o.ToString(Formatting.None);
        }
    }

    /// <summary>What stands beside the pointer. The price and the game's own errors are there already.</summary>
    public partial class InterchangeTooltips : TooltipSystemBase
    {
        private InterchangeTool m_Tool;
        private CleanTool m_Clean;
        private readonly StringTooltip m_Main = new StringTooltip { path = "instachange" }, m_Kind = new StringTooltip { path = "instachangeKind", color = TooltipColor.Info }, m_Note = new StringTooltip { path = "instachangeNote", color = TooltipColor.Warning }, m_Size = new StringTooltip { path = "instachangeSize" }, m_Bend = new StringTooltip { path = "instachangeBend" }, m_Reason = new StringTooltip { path = "instachangeReason", color = TooltipColor.Info };
        /// <summary>What the panel calls a number, as `called` in Instachange.mjs.</summary>
        private static LocalizedString Named(string name, string joins, bool avenue)
        {
            bool road = joins == "road", end = joins == "end"; string id = null;
            switch (name)
            {
                case "size": id = "SIZE"; break; case "gap": id = "GAP"; break; case "angle": id = "ANGLE"; break; case "spokes": id = "SPOKES"; break; case "roadLanes": id = "ROAD_LANES"; break;
                case "highway": id = "HIGHWAY"; break; case "lanes": id = avenue ? "AVENUE_LANES" : "LANES"; break;
                case "bend": id = road ? "BEND_HIGHWAY" : end ? "BEND_THROUGH" : "BEND_FIRST"; break; case "secondBend": id = road ? "BEND_ROAD" : end ? "BEND_ENDING" : "BEND_SECOND"; break;
            }
            return LocalizedString.Id(id != null ? $"{Catalog.kText}[{id}]" : $"{Catalog.kSetting}[{name}]");
        }
        /// <summary>The setting that doesn't fit: its name in red (owner, 28 December 2026: "omit the 'doesn't fit' since red communicates bad"), and below it the reason. Without a setting only the reason.</summary>
        private void Red(string why)
        {
            var t = m_Tool; m_Main.color = TooltipColor.Error; m_Main.icon = null; string name = t.Wrong?.name; if (name == null) { m_Main.value = Say(why); AddMouseTooltip(m_Main); return; }
            m_Main.value = Named(name, t.choice.Joins, t.choice.OnAvenue(t.Target) || t.Target != null && t.Target.IsAvenue);
            AddMouseTooltip(m_Main); m_Reason.value = Say(why); AddMouseTooltip(m_Reason);
        }

        /// <summary>The lines of Hints.</summary>
        private readonly List<StringTooltip> m_Hints = new List<StringTooltip>();

        protected override void OnCreate() { base.OnCreate(); m_Tool = World.GetOrCreateSystemManaged<InterchangeTool>(); m_Clean = World.GetOrCreateSystemManaged<CleanTool>(); }

        private static LocalizedString Say(string id) => LocalizedString.Id($"{Catalog.kText}[{id}]");
        private static LocalizedString Say(string id, int n) => new LocalizedString($"{Catalog.kText}[{id}]", null, new Dictionary<string, ILocElement> { ["N"] = LocalizedString.Value(n.ToString()) });

        private string m_Wrong;
        private TooltipUISystem m_All; private readonly Aside m_Aside = new Aside();
        private readonly TooltipGroup m_Beside = new TooltipGroup { path = "instachangeBeside" };
        /// <summary>The game puts all texts below the pointer, to the right. Where a point to drag is there, they go to another side: the price too, which was added before.</summary>
        private void Move()
        {
            if (!m_Tool.Active || !InputManager.instance.mouseOnScreen) return; var points = m_Tool.InSight.ToList(); m_All = m_All ?? World.GetOrCreateSystemManaged<TooltipUISystem>(); var texts = m_All.mouseGroup.children; if (points.Count == 0 || texts.Count == 0) return;
            var mouse = InputManager.instance.mousePosition; double scale = UnityEngine.Screen.height / 1080.0; var c = m_Aside.Of(new V(mouse.x / scale, mouse.y / scale), texts.Any(x => x is StringTooltip) ? kWide : kPrice, kRow * texts.Count, points, UnityEngine.Screen.width / scale); if (!c.left && !c.above) return;
            m_Beside.children = texts.ToList(); texts.Clear(); m_Beside.horizontalAlignment = c.left ? TooltipGroup.Alignment.End : TooltipGroup.Alignment.Start; m_Beside.verticalAlignment = c.above ? TooltipGroup.Alignment.End : TooltipGroup.Alignment.Start;
            m_Beside.position = math.round(new float2(mouse.x + (float)((c.left ? -Aside.kSide : c.above ? Aside.kSide : 0) * scale), UnityEngine.Screen.height - mouse.y + (float)((c.above ? -Aside.kAbove : Aside.kBelow) * scale))); AddGroup(m_Beside);
        }
        /// <summary>About how large they are, measured on the owner's recording: a line with a sentence, one with the price, and how high a line is.</summary>
        private const double kWide = 300, kPrice = 85, kRow = 27;

        protected override void OnUpdate() { var watch = System.Diagnostics.Stopwatch.StartNew(); try { Tell(); Move(); if (m_Tool.Active) Pace.Add(Pace.Part.Texts, watch); } catch (Exception e) { if (m_Wrong != e.Message) { m_Wrong = e.Message; Mod.log.Error(e, "tooltip"); } } }

        private void Tell()
        {
            if (m_Clean.Active)
            {
                if (m_Clean.OnPanel) return; string says = m_Clean.Says(out int n); m_Main.color = TooltipColor.Info; m_Main.icon = says == "CLEAN_READY" ? "Media/Mouse/LMB.svg" : null; m_Main.value = Say(says, n); AddMouseTooltip(m_Main); return;
            }
            var t = m_Tool; if (!t.Active || t.Bulldozing) return; // the game tells what it would tear down
            if (t.OnSlope) { m_Size.value = Say("SLOPE", (int)Math.Round(t.choice.Sides)); AddMouseTooltip(m_Size); if (!t.HoldsSlope) { m_Note.value = Say("DRAG_SLOPE"); AddMouseTooltip(m_Note); } return; }
            if (t.Dragging(out string knob, out double value))
            {
                if (!t.GameTells && t.Why is Reason red) Red(red.title);
                if (t.Joined is string end) { m_Kind.value = Say(end); AddMouseTooltip(m_Kind); if (t.Held) return; }
                if (t.Stopped || t.AtEnd) { m_Kind.value = Say(t.Stopped ? "NO_ROOM" : "RAMP_LIMIT"); AddMouseTooltip(m_Kind); } if (t.Stops is string stops) { m_Note.value = Say(stops); AddMouseTooltip(m_Note); }
                if (t.OverRamp) { if (value > 0) { m_Size.value = Say("PULLED", (int)value); AddMouseTooltip(m_Size); } return; }
                if (t.Unbent is string stopped) { if (t.Joined == null) { m_Kind.value = Say(stopped); AddMouseTooltip(m_Kind); } return; } // why it does not join says more, and both have the same place
                if (t.Led) { m_Size.value = Say("LED"); AddMouseTooltip(m_Size); return; }
                if (t.Swung == null && t.AtLimit is string most) { m_Size.value = Say(most); AddMouseTooltip(m_Size); return; }
                if (t.Swung is double turned) { m_Size.value = Say("SWUNG", (int)Math.Round(turned)); AddMouseTooltip(m_Size); return; }
                if (t.Bending is double curve) { m_Bend.value = Math.Abs(curve) < 0.1 ? Say("BEND_NONE") : Say("BEND_SIDE", (int)Math.Round(100 / Math.Abs(curve)) * 10); AddMouseTooltip(m_Bend); return; }
                string unit = Sheet.Find(t.choice.type, knob)?.unit, size = value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + (unit == "°" ? "°" : unit == "%" ? " %" : " m");
                m_Size.value = new LocalizedString($"{Catalog.kText}[{(!t.Alone ? "SIZED" : t.AtStub || t.AtLook ? "SIZED_STUB" : "SIZED_ONE")}]", null, new Dictionary<string, ILocElement> { ["NAME"] = LocalizedString.Id($"{Catalog.kSetting}[{knob}]"), ["N"] = LocalizedString.Value(size) }); AddMouseTooltip(m_Size);
                return;
            }
            if (t.OverArrow(out string way)) { m_Main.color = TooltipColor.Info; m_Main.icon = "Media/Mouse/LMB.svg"; m_Main.value = Say(way, t.ArrowMetres); AddMouseTooltip(m_Main); return; }
            if (t.OverGrey is string grey) { m_Main.color = TooltipColor.Info; m_Main.icon = null; m_Main.value = Say(grey, t.ArrowMetres); AddMouseTooltip(m_Main); return; }
            if (t.KindSaid is string only) { m_Kind.value = Say(only); AddMouseTooltip(m_Kind); return; }
            if (!t.OverRamp && t.Joined is string to) { m_Main.color = TooltipColor.Info; m_Main.icon = null; m_Main.value = Say(to); AddMouseTooltip(m_Main); return; }
            if (t.OverRamp || t.OverHandle || t.CanBend)
            {
                int n = 0; foreach (string id in Hints.Of(t.OverRamp, t.CanBend && !t.CanAlone, t.AtStub, t.CanAlone, t.CanTurn, t.Becomes, t.CanArc, t.CanLead, t.AtLook))
                {
                    if (n == m_Hints.Count) m_Hints.Add(new StringTooltip { path = "instachangeHint" + n, color = TooltipColor.Info }); var hint = m_Hints[n++];
                    hint.value = id == "DRAG_THIS" ? new LocalizedString($"{Catalog.kText}[{id}]", null, new Dictionary<string, ILocElement> { ["NAME"] = LocalizedString.Id($"{Catalog.kSetting}[{t.Knob}]") }) : Say(id); AddMouseTooltip(hint);
                }
                return;
            }
            var why = t.Why; bool near = why != null && t.Plan != null; if (near && (t.Placed && t.Buildable || t.GameTells && (t.Placed || t.Refused == null))) return; // the game says what is wrong
            string code = why?.title; int missing = why?.missing ?? 0; m_Main.color = code != null ? TooltipColor.Error : TooltipColor.Info; m_Main.icon = null;
            if (t.Target == null) m_Main.value = Say(t.Done(out _) ?? "POINT");
            else if (code != null) m_Main.value = Say(code);
            else if (t.Buildable) { if (t.Placed) return; m_Main.value = Say("PIN"); m_Main.icon = "Media/Mouse/LMB.svg"; }
            else if (t.Shown && !t.Searching) return; // the game says what is wrong
            else m_Main.value = Say("SEARCHING");
            if (t.Target != null && code != null) Red(code); else AddMouseTooltip(m_Main); if (near && !t.Placed) { m_Note.value = Say("PIN"); AddMouseTooltip(m_Note); }
            else if (code != null && missing > 0) { m_Note.value = Say("MISSING", missing); AddMouseTooltip(m_Note); }
            else if (t.Shown && t.Zoned > 0) { m_Note.value = Say("ZONED", t.Zoned); AddMouseTooltip(m_Note); }
        }
    }
}
