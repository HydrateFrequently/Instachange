using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using RampSolver;
using UnityEngine;
using OverlayRenderSystem = Game.Rendering.OverlayRenderSystem;

namespace Instachange
{
    /// <summary>
    /// Why a shape is red, and the numbers behind it (owner, 28 December 2026): a number can be typed into the panel; one that doesn't fit gets a red box, those that are in its way yellow ones, and their stretches of
    /// road the same colours on the map. A typed one that doesn't fit changes nothing: the last good shape stays, and the panel names the nearest number that fits.
    /// </summary>
    public partial class InterchangeTool
    {
        // ---- why ----

        /// <summary>What the game marks in the preview, by its names for errors.</summary>
        partial void Kinds(ref List<string> kinds);
        /// <summary>Where it marks a shape that it can't make.</summary>
        partial void Folded(ref List<V> at);
        /// <summary>So near such a mark a bridge that begins at a ramp is what it means.</summary>
        private const double kMeant = 40;
        private Reason m_GameSays, m_LiveSays;
        private Drawn m_GameOf, m_LiveOf;
        private int m_GameAt;
        /// <summary>The game says yes or no only some frames after a plan is shown, and its marks may come later still.</summary>
        private const int kSaid = 5, kLook = 30;

        /// <summary>What is wrong with the red shape on the map, at rest as well as during a pull, whoever refuses it. Null when it isn't red, or while that isn't known yet.</summary>
        internal Reason Why
        {
            get
            {
                if (m_Dragged != null) { if (m_Live != m_LiveOf) { m_LiveOf = m_Live; m_LiveSays = m_Live == null || !m_Live.Broken ? null : Reason.Of(m_Live.worst); } return m_LiveSays ?? TheGame(m_Live); }
                // Where the solver only knows that nothing fits, the game's marks on what is shown say more.
                var r = Refused; if (r == null || r.title == "no_fit" && r.said == null && Settled) r = (Settled ? TheGame(Plan) : null) ?? r;
                return r != null && m_Aim != null && m_Aim.doubled && s_Doubled.Contains(r.title) ? Reason.Doubled(r) : r;
            }
        }
        /// <summary>What a second highway beside this one can be the cause of.</summary>
        private static readonly string[] s_Doubled = { "no_fit", "in_the_way", "too_close", "game_shape", "game_no" };
        private Reason TheGame(Drawn plan)
        {
            if (plan == null || !Shown || m_Frames < kSaid) return null; if (GetAllowApply()) return plan.joined || m_Dragged != null ? null : Reason.Loose;
            if (plan != m_GameOf || m_Frames >= m_GameAt) { m_GameOf = plan; m_GameAt = m_Frames + kLook; var kinds = new List<string>(); Kinds(ref kinds); m_GameSays = Reason.Game(kinds); GameMarks = kinds.Count > 0;
                // It marks the same joint as two roads that overlap too, so this comes before the others.
                if (plan.weak.Count > 0) { var at = new List<V>(); Folded(ref at); if (at.Any(x => plan.weak.Any(w => (w - x).Length < kMeant))) m_GameSays = Reason.Bridge(m_GameSays); } } return m_GameSays;
        }
        /// <summary>The game names its errors beside the mouse itself. Whether it does so now.</summary>
        internal bool GameMarks { get; private set; }
        /// <summary>The game says what is wrong beside the mouse, so nothing of ours has to.</summary>
        internal bool GameTells => Shown && !GetAllowApply() && GameMarks;
        /// <summary>Why a pull goes no further, where the solver has said more than that nothing fits.</summary>
        internal string Stops => m_Dragged != null && Stopped && m_WhyNot?.title is string t && t != "no_fit" ? t : null;

        // ---- the numbers ----

        /// <summary>A number that doesn't fit. typed: the shape on the map is the one from before. last: it was tried with all else let go too. out: it is beyond what the setting can be at all.</summary>
        internal sealed class Number { public string name; public double value; public Reason why; public bool typed, beyond, last; public double least, most; }
        /// <summary>The one that doesn't fit now, or null. Its name is null where a shape is red and no number was changed last.</summary>
        internal Number Wrong { get; private set; }
        internal double? Fitting => m_Blame.Nearest;
        internal IReadOnlyList<string> InTheWay => Wrong == null ? s_None : m_Blame.Ways;
        internal bool Blaming => m_Blame.Busy;
        private static readonly string[] s_None = new string[0];
        private readonly Blame m_Blame = new Blame();

        private const string kType = "type:", kFix = "fix:";
        /// <summary>Numbers of the panel that are no settings of the solver. Every other name is one of those.</summary>
        private static readonly string[] s_Own = { "size", "angle", "gap", "highway", "lanes", "roadLanes", "bend", "secondBend", "spokes" };

        /// <summary>The number that was changed last, and what it was when the shape was good, or null.</summary>
        private string m_By; private double? m_From;
        /// <summary>The number that was typed, while the search for it goes on.</summary>
        private Number m_Typed;
        /// <summary>A typed number is taken as it is, and not in the steps of its slider.</summary>
        private bool m_Exact;

        private bool IsRed => m_Placed && m_Dragged == null && m_TurnFrom == null && Fresh && Settled && !Buildable && (Plan == null ? Refused != null : Shown && m_Frames >= kSaid);
        private bool Good => m_Placed && Fresh && Plan != null && !Plan.Broken && !m_Trials.Stuck;

        private Row RowOf(string name) => s_Own.Contains(name) ? null : Sheet.Find(choice.Shape, name);

        /// <summary>From where to where a number can be typed. The same as for its slider.</summary>
        private bool Ends(string name, out double least, out double most)
        {
            least = most = 0; var row = RowOf(name); if (row != null) { least = row.least; most = row.most; return !row.toggle; }
            switch (name)
            {
                case "size": least = choice.Ends[0]; most = choice.Ends[1]; return true;
                case "angle": least = choice.LeastAngle; most = choice.MostAngle; return true;
                case "gap": least = choice.LeastGap(m_Aim); most = 80; return true;
                case "lanes": least = choice.LeastLanesAt(m_Aim); most = choice.MostLanesAt(m_Aim); return true;
                case "highway": least = 0; most = Widths.Count - 1; return most > 0;
                case "roadLanes": least = 1; most = Choice.kRoads.Length; return true;
                case "bend": case "secondBend": most = choice.MostBend; least = -most; return true;
                case "spokes": least = choice.LeastSpokes; most = Choice.kMostSpokes; return true;
                default: return false;
            }
        }
        private bool Whole(string name) => name == "highway" || name == "lanes" || name == "roadLanes" || name == "spokes" || RowOf(name) is Row r && r.unit == "";

        private double? Value(string name)
        {
            switch (name)
            {
                case "size": return choice.Across ?? Last?.across; case "angle": return choice.angle; case "gap": return choice.GapAt(m_Aim); case "highway": return WidthAt; case "lanes": return choice.LanesAt(m_Aim); case "roadLanes": return choice.roadLanes; case "bend": return choice.bend; case "secondBend": return choice.secondBend; case "spokes": return choice.spokes;
                default: return choice.Fixed(name, out double v) || Last != null && Last.used.TryGetValue(name, out v) ? v : RowOf(name) is Row r && Sheet.IsGeneral(name) ? choice.Unset(r) : (double?)null;
            }
        }

        /// <summary>What the highway can be here, from the smallest to the largest, and which of them it is.</summary>
        internal IReadOnlyList<Width> Widths => m_Aim != null ? m_Aim.widths : m_AllWidths ?? (m_AllWidths = Width.All(new City(MainThreadSystem.Instance)));
        private IReadOnlyList<Width> m_AllWidths;
        internal int WidthAt { get { var all = Widths; if (m_Aim?.width != null) return Math.Max(0, all.ToList().IndexOf(m_Aim.width)); int i = all.ToList().FindIndex(w => choice.one != null ? w.one == choice.one : w.one == null && w.more == choice.lanes); return Math.Max(0, i); } }
        private void Widen(int to) { var all = Widths; if (all.Count > 0) choice.SetWidth(all[Math.Max(0, Math.Min(all.Count - 1, to))], m_Aim); }

        /// <summary>Only for a question: sets a number in the choice and nothing else.</summary>
        private void Give(string name, double v)
        {
            switch (name)
            {
                case "size": choice.Size(v); break; case "angle": choice.angle = v; break; case "gap": choice.gap = v; break; case "highway": Widen((int)v); break; case "lanes": choice.SetLanes((int)v, m_Aim); break; case "roadLanes": choice.roadLanes = (int)v; break; case "spokes": choice.spokes = (int)v; break;
                case "bend": case "secondBend": choice.Bend(name == "secondBend", v); break; default: choice.Slide(name, v, Last, out _, Whole(name) ? 0 : Choice.kFine); break;
            }
        }

        /// <summary>Before a change in the panel or on the map: which number it is, and what it was. Null for one that is no number.</summary>
        private void Changes(string name)
        {
            m_Typed = null; Wrong = null; m_Blame.Forget(); if (name != null && name.StartsWith(kFix, StringComparison.Ordinal)) name = name.Substring(kFix.Length); if (name != null && (name.IndexOf(':') >= 0 || !Ends(name, out _, out _))) name = null;
            if (Good) m_From = name == null ? null : Value(name); else if (name != m_By) m_From = null; m_By = name;
        }

        /// <summary>A number that was typed. It counts as one that the player has set, like a slider that was moved, and it is one change with one search, however far away it lies.</summary>
        private void Enter(string name, double v)
        {
            if (Holding || double.IsNaN(v) || double.IsInfinity(v) || !Ends(name, out double least, out double most)) return; if (Whole(name)) v = Math.Round(v);
            if (v < least - 1e-6 || v > most + 1e-6) { Changes(null); m_Ended = null; Wrong = new Number { name = name, value = v, typed = true, beyond = true, least = least, most = most }; return; }
            bool good = Good; int steps = m_Steps.Count; string was = Told(); m_Exact = true; try { Set(s_Own.Contains(name) ? name : kFix + name, v); } finally { m_Exact = false; }
            // Where the shape was red already, it goes on from red to red: there is no good one to keep.
            if (good && m_Placed && Told() != was && m_Steps.Count > steps) m_Typed = new Number { name = name, value = v, typed = true };
        }

        /// <summary>Each frame: whether what was typed fits, and what is in the way of a number that doesn't.</summary>
        private void Weigh()
        {
            if (Dragging(out string knob, out _)) { Stuck(knob); return; }
            if (m_Typed != null)
            {
                if (!m_Placed || !Fresh || m_TurnFrom != null || m_Relax || m_Planner.Waited || !m_Trials.Done) return; bool no = Plan == null || Plan.Broken && !Buildable && (m_Frames >= kSaid || !Shown) || m_Trials.Stuck;
                if (!no) { if (m_Trials.Settled && Shown && m_Frames > kSaid) m_Typed = null; return; }
                if (Plan != null && !Shown) return; var not = m_Typed; m_Typed = null; not.why = Why; bool solver = m_Planner.Refused != null; var from = m_From; m_Steps.Back(); Wrong = not; Mod.log.Info($"Typed, and it doesn't fit: {not.name} {not.value:0.##}, {not.why?.said}"); if (solver && !not.last) Seek(not.name, not.value, from, null, not.why); return;
            }
            if (Wrong != null && Wrong.typed) { if (m_Blame.Loose) Loosen(); return; } if (!IsRed) { if (Wrong != null && Fresh && Settled) { Wrong = null; m_Blame.Forget(); } return; } if (Wrong != null) return;
            string over = Over; Wrong = new Number { name = m_By == over ? null : m_By, value = m_By == null ? 0 : Value(m_By) ?? 0, why = Why }; if (over != null) m_Blame.Is(over); else if (Refused != null) Seek(m_By, Wrong.value, m_From, null, Wrong.why); else m_Blame.Forget();
        }

        /// <summary>A typed number found no room beside the sizes as they were, not even where those gave way, but it does fit in another shape. What the player has not set gives way by itself, so that shape is taken.</summary>
        private void Loosen()
        {
            var no = Wrong; if (Holding) return; string name = no.name; bool own = s_Own.Contains(name); Begin(own ? name : kFix + name); m_Exact = true; try { Give(name, no.value); } finally { m_Exact = false; }
            if (name == "highway" || name == "lanes") Repoint(); choice.Size(choice.Across); m_Relax = false; End(); m_Typed = new Number { name = name, value = no.value, typed = true, last = true }; Change(); m_SetAt = Now; m_Span.Begin(Now); m_MovedAt -= kRest;
        }

        /// <summary>A pull that goes no further, once the pointer rests: the size that it asks for is the number that doesn't fit.</summary>
        private void Stuck(string knob)
        {
            bool stuck = (m_None || m_Stuck || m_Halves) && m_LiveFor != null && RowOf(knob) != null && knob != Settings.kStub; if (!stuck) { if (Wrong != null && !m_Planner.Waited) { Wrong = null; m_Blame.Forget(); } return; }
            double asked = Dragged(); if (Wrong != null) { Wrong.value = asked; if (m_BlamedAt is double at && Math.Abs(at - asked) < 0.5) return; }
            Wrong = new Number { name = knob, value = asked, why = m_WhyNot }; if (m_Planner.Waited || Now - m_HandMoved < kRests || Now - m_LiveAt < kRests) return; m_BlamedAt = asked; Seek(knob, asked, null, m_GoodSize, null);
        }
        private double? m_BlamedAt;
        private const double kRests = 0.6;

        // ---- on the map ----

        private static readonly Color s_Bad = new Color(1f, 0.3f, 0.25f, 0.95f), s_Way = new Color(1f, 0.85f, 0.1f, 0.95f);

        /// <summary>The stretches of the numbers in the way, and of a typed one that doesn't fit. Where the shape itself is red already, more red would say nothing.</summary>
        private void DrawWrong(OverlayRenderSystem.Buffer b)
        {
            if (Wrong == null || Last == null) return; Action<string, Color, float> draw = (n, c, wide) => { foreach (var r in m_Blame.Roads(n) ?? new List<P[]>()) b.DrawCurve(c, Definitions.To(r, p => new P(p.Flat, p.y + 1.2)), wide); };
            // Yellow is wider and lies below, so that both show where a stretch is both.
            foreach (string n in InTheWay) draw(n, s_Way, 7f); if (Wrong.name != null && (Wrong.typed || m_Dragged != null)) draw(Wrong.name, s_Bad, 4f);
        }

        private const int kSteps = 16, kWays = 12;
        /// <summary>For so many seconds each question is looked at.</summary>
        private const double kEach = 2;

        /// <summary>Looks which of the other numbers are in the way of this one. from: what it was when it fitted, or null. known: the nearest value that fits, where a pull has found it.</summary>
        private void Seek(string name, double v, double? from, double? known, Reason why)
        {
            var back = choice.Note(); var aim = m_Aim; var shown = Last; var ways = new List<Blame.Way>(); var steps = new List<Blame.Step>();
            // All that the player has not set may go anywhere in these questions, so what is found is what the numbers themselves stand in the way of.
            Func<double, Action, JObject> ask = (to, change) => { try { if (name != null) Give(name, to); change?.Invoke(); choice.Size(choice.Across); var q = choice.AskOn(name == "highway" || name == "lanes" ? Again : aim, shown, false, kEach); q["nearest"] = false; q["hurry"] = true; q["first_fit"] = true; return q; } finally { back(); } };
            foreach (var x in Others(name, why)) if (ways.Count < kWays) ways.Add(new Blame.Way { name = x.Key, question = ask(v, x.Value) });
            if (name != null && from is double f) for (int i = 1; i < kSteps; i++) { double to = f + (v - f) * i / kSteps; to = Whole(name) ? Math.Round(to) : Math.Round(to, name == "bend" || name == "secondBend" ? 2 : Math.Abs(v - f) < kSteps ? 1 : 0); if ((to - f) * (v - to) > 0 && (steps.Count == 0 || steps[steps.Count - 1].value != to)) steps.Add(new Blame.Step { value = to, question = ask(to, null) }); }
            // Everything that the answers need is read here: they come on another thread.
            var plan = Last; if (plan == null) return; var full = choice.AskAs(aim, plan); var rows = ways.Select(w => w.name).Append(name).Where(n => n != null && RowOf(n) != null).Distinct().ToDictionary(n => n, n => plan.used.TryGetValue(n, out double now) || choice.Fixed(n, out now) ? RowOf(n).From(now) : RowOf(n));
            m_Blame.Start(name, ask(v, null), ways, steps, known ?? from, (n, stop) => rows.TryGetValue(n, out var row) ? Blame.Look(full, plan, row, stop) : System.Threading.Tasks.Task.FromResult(Touched.Place(n) is Func<string, bool> of ? Touched.Whole(plan.roads, of) : new List<P[]>()));
        }

        /// <summary>The other numbers that the player has set, and the limits that the reason speaks of, each with what lets it go.</summary>
        private IEnumerable<KeyValuePair<string, Action>> Others(string name, Reason why)
        {
            Func<string, Action, KeyValuePair<string, Action>> one = (n, a) => new KeyValuePair<string, Action>(n, a); var said = why?.Settings() ?? s_None;
            foreach (var r in Sheet.Of(choice.Shape).OrderBy(r => said.Contains(r.name) ? 0 : 1).ToList())
            {
                if (r.name == name || r.name == Ditch.kSides) continue; bool limit = r.section == "slopes" || r.section == "limits", set = choice.Fixed(r.name, out _) || choice.Owned(r.name).Count > 0; if (!set && !(limit && said.Contains(r.name))) continue;
                if (limit) { double loose = r.name.StartsWith("least_", StringComparison.Ordinal) || r.name.StartsWith("clearance", StringComparison.Ordinal) || r.name == "weave_distance" || r.name == "pillar_gap" ? r.least : r.most; yield return one(r.name, () => choice.Fix(r.name, loose)); }
                else yield return one(r.name, () => choice.Free(r.name));
            }
            if (choice.Across != null && name != "size") yield return one("size", () => choice.Size(null)); if (choice.gap != null && name != "gap") yield return one("gap", () => choice.gap = null);
            if (choice.bend != 0 && name != "bend") yield return one("bend", () => choice.Bend(false, 0)); if (choice.secondBend != 0 && name != "secondBend") yield return one("secondBend", () => choice.Bend(true, 0));
            if (m_Aim != null && m_Aim.TakesAngle && name != "angle" && Math.Abs(choice.angle - 90) > 1) yield return one("angle", () => choice.angle = Math.Max(choice.LeastAngle, Math.Min(choice.MostAngle, 90)));
        }
    }
}
