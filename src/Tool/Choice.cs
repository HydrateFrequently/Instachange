using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// What the end of a road does when it is pulled to the side (owner, 28 December 2026, after the road tool's own row of modes). Straight: nothing, it only gets longer or shorter, and no leg can be bent.
    /// Curve: its whole side bends from the crossing on, and the ramps follow. With Shift only the road beyond the ramps bends.
    /// </summary>
    internal enum Legs { Straight, Curve }

    /// <summary>What a new road that runs through is: a highway of two one-way roads, a highway on one two-way road, or an avenue. The last only where a normal road crosses it.</summary>
    internal enum Through { Highway, Single, Avenue }

    /// <summary>What the player has picked and set: everything of a question except the place. Knows nothing of the game.</summary>
    internal sealed class Choice
    {
        public const int kLeastLanes = 2, kMostLanes = 5;
        /// <summary>The game's normal two-way roads by their lanes in each direction, from one on.</summary>
        public static readonly string[] kRoads = { "Small Road", "Medium Road", "Large Road", "XL Road Divided" };

        /// <summary>The type, or null for the best one.</summary>
        public Recipe type;
        /// <summary>Compass direction of a new first highway, and the angle to the second one. For what is there only the angle counts, and the rotation says the side, see Aim.Along.</summary>
        public double rotation, angle = 90;
        public int lanes = kUsualLanes;
        /// <summary>The two-way road that a new highway is, or null for a one-way road for each direction, and the lanes of its wider direction.</summary>
        public string one { get; private set; }
        private int m_OneLanes = 1;
        /// <summary>A new two-way highway with more lanes one way has them against its direction, and not along it.</summary>
        public bool turned;
        /// <summary>Where a normal road crosses it, an avenue runs through in place of a highway.</summary>
        public bool avenue;
        /// <summary>The tile is one that begins on the usual two-way highway.</summary>
        public bool rural { get; private set; }
        private void SetRural(bool on) { rural = on; one = null; if (on) through = Through.Single; }
        /// <summary>The usual two-way highway: a lane each way.</summary>
        internal const string kOne = "Highway Twoway - 2 lanes";
        public Through through
        {
            get => avenue ? Through.Avenue : one != null ? Through.Single : Through.Highway;
            set { avenue = value == Through.Avenue; if (value == Through.Highway) one = null; else if (value == Through.Single && one == null) { one = kOne; m_OneLanes = 1; } }
        }
        /// <summary>The lanes in each direction of an avenue.</summary>
        public int avenueLanes = kUsualRoad;
        /// <summary>Whether the lanes are those of a new avenue at this place.</summary>
        public bool OnAvenue(Aim aim) => Joins == "road" && through == Through.Avenue && aim?.highway == null;
        /// <summary>A new highway is one two-way road here.</summary>
        public bool OnOne(Aim aim) => one != null && aim?.there == null && !OnAvenue(aim);
        public void SetLanes(int to, bool avenue) { if (!avenue) one = null; if (avenue) avenueLanes = Math.Max(kLeastLanes, Math.Min(kRoads.Length, to)); else lanes = Math.Max(LeastLanes, Math.Min(kMostLanes, to)); }
        /// <summary>A spiral can also be one of ramps, with one lane each way.</summary>
        private int LeastLanes => Joins == Spiral.kJoins ? 1 : kLeastLanes;
        /// <summary>The lanes of a new highway, also right after a spiral with one lane each way.</summary>
        internal int HighwayLanes => Math.Max(LeastLanes, lanes);
        /// <summary>The lanes that the player has set for a road that is there, and what that road was like (Aim.there). It keeps its own until the slider is moved, and any other road does all the same.</summary>
        private string m_Was; private int m_Moved;
        /// <summary>The step of the slider that was picked for it (null after SetLanes, which leaves a two-way road one as long as the game has it that wide), and whether its wider direction is to be the other one.</summary>
        private bool m_MovedStep, m_Turn; private string m_MovedOne;
        /// <summary>The lanes in each direction that the player wants instead of those that are there, or null to leave the road as it is.</summary>
        public int? Moved(Aim aim) => aim?.there != null && aim.there == m_Was ? m_Moved : (int?)null;
        /// <summary>For a road that is there: whether a step was picked for it, and the two-way road of that step, or null for a road for each direction.</summary>
        public bool Step(Aim aim, out string two) { two = m_MovedOne; return Moved(aim) != null && m_MovedStep; }
        /// <summary>The wider direction of the road that is there is to be the other one.</summary>
        public bool Turns(Aim aim) => Moved(aim) != null && m_Turn;
        /// <summary>Picks a step for the highway: for the one that is there, or for a new one.</summary>
        public void SetWidth(Width to, Aim aim)
        {
            if (aim?.there == null) { one = to.one; if (to.one != null) m_OneLanes = to.more; else lanes = to.more; return; }
            if (m_Was != aim.there) m_Turn = false; m_Was = aim.there; m_MovedStep = true; m_MovedOne = to.one; m_Moved = to.more;
            if (!m_Turn && aim.thereWidth != null && to.one == aim.thereWidth.one && to.more == aim.thereWidth.more) m_Was = null; // back at what is there: nothing is set
        }
        /// <summary>Gives the extra lanes to the other direction.</summary>
        public void SwapSides(Aim aim)
        {
            if (aim?.there == null) { turned = !turned; return; } if (aim.width == null) return;
            bool turn = !Turns(aim); SetWidth(aim.width, aim); m_Turn = turn; m_Was = aim.there; m_MovedStep = true; m_MovedOne = aim.width.one; m_Moved = aim.width.more; if (!turn) SetWidth(aim.width, aim);
        }
        /// <summary>The lanes in each direction as the slider shows them: those of the road that is there, or of a new one.</summary>
        public int LanesAt(Aim aim) => aim?.there != null ? Moved(aim) ?? aim.thereLanes : OnAvenue(aim) ? avenueLanes : OnOne(aim) ? m_OneLanes : HighwayLanes;
        /// <summary>A two-way highway can have one lane in each direction.</summary>
        /// <summary>The narrowest middle gap that a new highway with these lanes has room for, as the slider begins, see Place.Apart: five lanes need 26 m. A gap that was set to less stays set, and counts again with fewer lanes.</summary>
        public double LeastGap(Aim aim) => Joins == Spiral.kJoins ? Math.Ceiling(4 * LanesAt(aim) + 4 + Place.Seam(LanesAt(aim))) : Math.Max(kLeastGap, OnAvenue(aim) ? 0 : 4 * LanesAt(aim) + 6);
        /// <summary>The middle gap that is built. The two directions of a spiral begin as near each other as the game takes them, see Place.Seam.</summary>
        public double GapAt(Aim aim) => Math.Max(gap ?? (Joins == Spiral.kJoins ? 0 : kUsualGap), LeastGap(aim));
        private const double kLeastGap = 20, kUsualGap = 24;
        public int LeastLanesAt(Aim aim) => aim != null && aim.TwoWay ? 1 : LeastLanes;
        public int MostLanesAt(Aim aim) => aim != null && aim.IsAvenue || OnAvenue(aim) ? kRoads.Length : kMostLanes;
        /// <summary>The next road that is there keeps its lanes again.</summary>
        public void ForgetLanes() => m_Was = null;
        public void SetLanes(int to, Aim aim)
        {
            to = Math.Max(LeastLanesAt(aim), Math.Min(MostLanesAt(aim), to)); if (aim?.there == null) SetLanes(to, OnAvenue(aim)); else { m_Was = to == aim.thereLanes ? null : aim.there; m_Moved = to == aim.thereLanes ? 0 : to; m_MovedStep = m_Turn = false; m_MovedOne = null; } // back at what is there: nothing is set
        }
        /// <summary>Lanes in each direction of a normal road that crosses a highway.</summary>
        public int roadLanes = kUsualRoad;
        /// <summary>Between the two directions of new highways, or null for the usual.</summary>
        public double? gap;
        /// <summary>So much higher, or lower, the whole interchange lies, in metres.</summary>
        public double elevation;
        /// <summary>One step up or down, as with the roads of the game: to the next multiple of the step.</summary>
        public void Raise(bool up, double step)
        {
            if (!(step > 0)) step = 10; double to = up ? Math.Floor(elevation / step + 1.00001) * step : Math.Ceiling(elevation / step - 1.00001) * step; elevation = Math.Round(Math.Max(Limits.kLowest, Math.Min(Limits.kHighest, to)), 2);
        }
        /// <summary>How much new highways bend, in 1 / km: 2 is a radius of 500 m. Above 0 to the right, 0 is straight. The second one is seen from the crossing.</summary>
        public double bend => m_Bends[0];
        public double secondBend => m_Bends[1];
        /// <summary>The bends from the crossing on, of the first road and the second, and then those of the parts behind it. Along the road, so an S has two with different signs.</summary>
        private readonly double[] m_Bends = new double[4];
        public double BendOf(bool second, bool behind) => m_Bends[(second ? 1 : 0) + (behind ? 2 : 0)];
        /// <summary>The two sides of the road bend differently.</summary>
        public bool Split(bool second) => BendOf(second, true) != BendOf(second, false);
        public bool compact = true, flow = true, low = true;
        /// <summary>What an interchange gets when it is built (see Rules): only the ways that are meant at its junctions, and who gives way, lights and speeds.</summary>
        public bool tidy = true, realistic = true;
        /// <summary>Whether to use highways under the pointer, and whether the ends of an interchange that was just placed join open ends close by without being pulled. The owner wants that off from the start (27 December 2026).</summary>
        public bool snapRoads = true, snapEnds;
        /// <summary>Another number gives other solutions.</summary>
        public int variant = 1;

        /// <summary>What the player has fixed: the general settings for all types, the sizes for each type of its own.</summary>
        private readonly Dictionary<string, double> m_General = new Dictionary<string, double>();
        private readonly Dictionary<string, Dictionary<string, double>> m_Sizes = new Dictionary<string, Dictionary<string, double>>();

        /// <summary>How large the whole interchange should be, in metres, for each type of its own. The empty name is for the tile that takes the best type.</summary>
        private readonly Dictionary<string, double> m_Across = new Dictionary<string, double>();
        /// <summary>The same for the type that is picked, or null for what suits best.</summary>
        public double? Across
        {
            get => m_Across.TryGetValue(type?.name ?? "", out double v) ? v : (double?)null;
            set
            {
                if (value == null || double.IsNaN(value.Value)) { m_Across.Remove(type?.name ?? ""); return; }
                var ends = Ends; m_Across[type?.name ?? ""] = Math.Max(ends[0], Math.Min(ends[1], Math.Round(value.Value / 10) * 10));
            }
        }

        /// <summary>The least and the most of the slider for that. Other numbers of legs than four take less or more room.</summary>
        public double[] Ends { get { var r = Usual; string of = type?.name ?? ""; return new[] { m_Least.TryGetValue(of, out double least) ? Math.Min(r[0], least) : r[0], m_Most.TryGetValue(of, out double most) ? Math.Max(r[1], most) : r[1] }; } }
        /// <summary>A plan that is smaller or larger than the slider goes makes it longer, so that its knob never stands beside the true size. It stays so until everything is reset, because a slider that gets shorter under the hand would jump.</summary>
        public void Saw(double across)
        {
            if (!(across > 0)) return; var r = Ends; double least = Math.Floor(across / 10) * 10, most = Math.Ceiling(across / 10) * 10; if (least < r[0]) m_Least[type?.name ?? ""] = least; if (most > r[1]) m_Most[type?.name ?? ""] = most;
        }
        private readonly Dictionary<string, double> m_Least = new Dictionary<string, double>(), m_Most = new Dictionary<string, double>();
        private double[] Usual => type != null && type.spokes > 0 && (m_Star || spokes != kUsualSpokes) && s_Many.TryGetValue(type.name, out var r) ? new[] { Sheet.Tight ? Math.Round(r[0] * 0.067) * 10 : r[0], r[1] } : Sheet.Across(type);
        private static readonly Dictionary<string, double[]> s_Many = new Dictionary<string, double[]> { { "Pinavia", new double[] { 850, 1700 } }, { "Roundabout, three levels", new double[] { 480, 840 } }, { "Roundabout, two levels", new double[] { 480, 780 } } };
        /// <summary>Whether the last question was about a junction of many roads that is there.</summary>
        private bool m_Star;

        /// <summary>Whether everything that the player has not fixed may change with each setting. Otherwise the sizes of the plan that is shown are held.</summary>
        public bool auto;
        private string m_HeldType;
        private Dictionary<string, double> m_Held;
        /// <summary>The right turns come along as they are shown, so the places that were held for them don't count.</summary>
        private bool m_Along;
        public bool Holds => m_Held != null;
        /// <summary>
        /// Keeps the sizes of a plan for the next questions, except where the player fixes another value. ramps: also where the outer ramps run, for a
        /// change of one ramp alone. That holds the others even when all may change, and so does always.
        /// </summary>
        public void Hold(string planType, IDictionary<string, double> used, IDictionary<string, double> ramps = null, bool always = false)
        {
            if (auto && ramps == null && !always) { LetGo(); return; }
            Firm(); Together(); m_BackTurns = null; m_Here = null; m_Spaced = false; m_HeldType = planType; m_Swapped = null; m_Held = new Dictionary<string, double>(used); if (ramps != null) foreach (var x in ramps) if (Settings.Places(x.Key) && !x.Key.StartsWith(Settings.kInside, StringComparison.Ordinal)) m_Held[x.Key] = x.Value;
        }
        /// <summary>
        /// For a point that is dragged on the map: everything as this plan has it, also where its outer ramps run. They make way only where they have to.
        /// Then, with a size for the point, that one: of one ramp, or of all of its kind. Only Shift moves one ramp alone (owner, 27 December 2026). All go by as much, so what
        /// one was changed alone before stays between them. The outer ramps can lie at different distances anyway. The end of a road always goes alone, and the other ends stay where they are (R, 29 December 2026); all of them together have their slider.
        /// </summary>
        public void Drag(Drawn plan, Drawn.Handle h, bool one, double? to)
        {
            if (h.knob == Lookout.kSet) { Look(plan, h, one, to); return; }
            Hold(plan, true, true); if (h.knob == Settings.kStub) { one = true; m_Held?.Remove(Solver.One(Settings.kSwings, "around")); EndsStay(plan, h.own); } // where its road lies differently the ramp around a loop has to be free to come in again
            m_Rest = null; m_Single = null; m_Swung = m_Round = false; m_Kin = null; m_LanesWas = null; if (to == null) { m_KinFor = null; return; } Chooses(plan, h.knob);
            if (one) m_KinFor = null; else Along("drag " + h.knob + " " + plan.key.GetHashCode(), h.knob, plan);
            // It stops at the tightest bend that the player allows, as it does at the end of its slider: below that nothing fits.
            if (h.knob.EndsWith("_radius", StringComparison.Ordinal) && h.knob != "ring_radius" && m_General.TryGetValue(h.knob == "loop_radius" ? "least_loop_radius" : "least_ramp_radius", out double tight)) to = Math.Max(to.Value, tight);
            // The bend and the straights of a right turn that got wider by itself (see Ends.Split) belong together.
            if (one && h.own != null && m_Held != null && plan.ramps.TryGetValue(h.own.Replace("outer_radius@", "lead@"), out double straight)) m_Held[h.own.Replace("outer_radius@", "lead@")] = straight;
            if (one) { if (h.knob == kSweep) Pulled(h.own, to.Value); else Fix(h.own, h.knob == Settings.kOuter ? Math.Max(1, to.Value) : to.Value, kFine); if (h.knob == Settings.kOuter) { Lies(plan, h.own); if (to.Value < h.value) Stop(h.own, h.value, to.Value, true); } m_Single = h.own; m_Kin = Kin(plan); m_Pull = Math.Round(to.Value - h.value, 3); return; }
            // From the sizes of the plan where the drag began, not from those of the question before.
            var all = new Dictionary<string, double>(); bool alone = h.own != null && m_Own.ContainsKey(h.own); double by = to.Value - h.value;
            if (h.knob == Settings.kOuter) { foreach (var x in plan.ramps) if (x.Key.StartsWith(Settings.kOuter + "@", StringComparison.Ordinal) && Alike.Together(plan, h.own, x.Key)) all[x.Key] = x.Value; Spare(plan, h.own); }
            else
            {
                if (!alone) { all[h.knob] = h.value; if (h.own != null) m_Held?.Remove(h.own); } else if (plan.used.TryGetValue(h.knob, out double usual)) all[h.knob] = usual;
                foreach (string own in m_Own.Keys.Where(k => k.StartsWith(h.knob + "@", StringComparison.Ordinal)))
                {
                    double? was = own == h.own ? h.value : plan.used.TryGetValue(own, out double v) || plan.ramps.TryGetValue(own, out v) ? v : plan.ends.Concat(plan.snapped).Where(e => e.own == own).Select(e => (double?)e.value).FirstOrDefault(); if (was != null) all[own] = was.Value;
                }
            }
            // Where the first of them reaches the end of its slider all stop, or the difference would be lost.
            // For an outer ramp 0 m means that it may run anywhere: with one of them there, only the others would be held, and folded in alone.
            var row = Sheet.Find(Shape, h.knob); double least = row == null ? 0 : h.knob == Settings.kOuter ? Math.Max(1, row.least) : row.Pulled; if (row != null) foreach (double was in all.Values) if (was >= least && was <= row.most) by = Math.Max(least - was, Math.Min(row.most - was, by));
            foreach (var x in all) if (x.Key.StartsWith(kSweep, StringComparison.Ordinal)) Pulled(x.Key, x.Value + by); else Fix(x.Key, x.Value + by, kFine);
            Keeps(h.knob, h.value + by, plan.used);
            if (h.knob == Settings.kOuter && h.value > 1) Grow(plan, h.own, (h.value + by) / h.value);
            StayIn();
            if (h.knob == Settings.kOuter) foreach (var x in all) { Lies(plan, x.Key); if (by < 0) Stop(x.Key, x.Value, x.Value + by, x.Key == h.own); }
        }
        /// <summary>
        /// How far out a road follows the land (see Lookout): both ends of it go by as much, or with Shift only this one, as with all other points. It is about the place and not a size of the interchange, so all sizes and road ends stay.
        /// </summary>
        private void Look(Drawn plan, Drawn.Handle h, bool one, double? to)
        {
            Hold(plan, true, true); EndsStay(plan, Settings.kStub + h.own.Substring(h.own.IndexOf('@'))); m_Rest = null; m_Single = null; m_Swung = false; m_Kin = null; m_KinFor = null; m_LanesWas = null; if (to == null) return;
            if (to > h.value && !plan.Broken) m_LookWas = plan.ends.Select(e => new KeyValuePair<string, double>(e.own, (e.at.Flat - plan.aim.at).Length)).Concat(plan.remove.Distinct().Select(id => new KeyValuePair<string, double>(id.ToString(), 0))).GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.First().Value);
            foreach (var x in Looks(plan, h, one, to.Value)) m_Own[x.Key] = x.Value;
        }
        /// <summary>What such a pull asks for, by the names of the ends.</summary>
        internal static Dictionary<string, double> Looks(Drawn plan, Drawn.Handle h, bool one, double to)
        {
            var other = one ? null : plan.Across(h); double by = to - h.value; var all = new List<Drawn.Handle> { h }; if (other != null) all.Add(other.Value);
            // Each stops at its own limit: a near end at 100 m kept the far one from coming in.
            return all.ToDictionary(x => x.own, x => Math.Round(x.value + Math.Max(Math.Min(0, Lookout.kLeast - x.value), Math.Min(Math.Max(0, Lookout.kMost - x.value), by)), 1));
        }
        /// <summary>"Best fit" has no sizes of its own. As soon as one of the shape that it found is pulled, the player has chosen that type, and the size counts for it. Sizes that were set for the type earlier are not in the shape that is shown, so they go.</summary>
        private void Chooses(Drawn plan, string knob)
        {
            if (type != null || Sheet.IsGeneral(knob) || knob == Drawn.kBend) return; var found = Solver.Find(plan.type); if (found == null || found.drawn) return;
            m_Sizes.Remove(found.name); m_Across.Remove(found.name); if (Across is double size) m_Across[found.name] = size; type = found;
        }

        // ---- one ramp among those of its kind ----

        /// <summary>The value of every size on the map in a plan, by its name for one ramp.</summary>
        private static Dictionary<string, double> Kin(Drawn plan) => plan.Handles().Where(h => h.own != null && h.knob != null && h.own.StartsWith(h.knob + "@", StringComparison.Ordinal) && !IsEnd(h.own)).GroupBy(h => h.own).ToDictionary(g => g.Key, g => g.First().value);
        /// <summary>
        /// The right turns that a pull of others leaves where they are, by their sizes, with how far out they lie, and their shapes as text: see Alike.Together. They keep exactly their shape. Where the pulled ones have no room beside them the pull
        /// stops, or a size that they don't depend on gives way, so nothing moves them without a word (owner, 30 December 2026: "the long ones shouldn't be affected"). Null when all go together, and from a red shape, where everything may move.
        /// </summary>
        private Dictionary<string, double> m_Spared;
        /// <summary>Where the pulled ones lay then.</summary>
        private Dictionary<string, double> m_SparedKin;
        private string m_SparedTurns, m_SparedFor; private double m_SparedBend;
        /// <summary>Which size or ramp was pulled when others were left where they are, or null.</summary>
        internal string SparedFor => m_Spared == null ? null : m_SparedFor;
        private void Together() { m_Spared = null; m_SparedTurns = null; }
        internal void Spare(Drawn plan, string pulled)
        {
            Together(); m_SparedFor = pulled; if (pulled == null || plan.Broken || plan.turns == null) return;
            var stay = plan.ramps.Where(x => x.Key.StartsWith(Settings.kOuter + "@", StringComparison.Ordinal) && !Alike.Together(plan, pulled, x.Key) && plan.turns[Ramp(x.Key)] != null).ToDictionary(x => x.Key, x => x.Value); if (stay.Count == 0) return;
            m_Spared = stay; m_SparedKin = plan.ramps.Where(x => x.Key.StartsWith(Settings.kOuter + "@", StringComparison.Ordinal) && !stay.ContainsKey(x.Key)).ToDictionary(x => x.Key, x => x.Value); plan.used.TryGetValue("outer_radius", out m_SparedBend); m_SparedTurns = new JObject(stay.Keys.Select(x => new JProperty(Ramp(x), plan.turns[Ramp(x)].DeepClone()))).ToString(Newtonsoft.Json.Formatting.None);
        }
        private static string Ramp(string own) => own.Substring(own.IndexOf('@') + 1);
        /// <summary>One of them lies elsewhere, so this is no shape for this pull. Nor is one where one of the pulled kind goes further than another one, or where two that lay alike no longer do: only Shift makes a difference.</summary>
        private bool Strays(Drawn plan)
        {
            if (m_Spared == null || plan == null || plan.type != (type?.name ?? m_HeldType)) return false; if (m_Spared.Any(x => !plan.ramps.TryGetValue(x.Key, out double at) || Math.Abs(at - x.Value) > kStray)) return true;
            // All of a kind go by the same: where one of them has no room the pull stops, whether that is the one in the hand or another one.
            var kin = m_SparedKin.Where(x => plan.ramps.ContainsKey(x.Key)).Select(x => new { was = x.Value, by = plan.ramps[x.Key] - x.Value }).ToList(); if (kin.Count > 1 && kin.Max(x => x.by) - kin.Min(x => x.by) > kTogether) return true;
            return kin.Any(x => kin.Any(y => Math.Abs(x.was - y.was) < kStray && Math.Abs(x.by - y.by) > kUnlike));
        }
        private const double kTogether = 8, kUnlike = 3;
        /// <summary>So many metres are only rounding.</summary>
        private const double kStray = 1;
        /// <summary>Asks for them in exactly their shape. Where they were put by the player counts again with the next change.</summary>
        private void Stay(JObject q)
        {
            if (m_Spared == null) return; var turns = q["right_turns"] as JObject ?? new JObject(); foreach (var x in JObject.Parse(m_SparedTurns).Properties()) turns[x.Name] = x.Value; q["right_turns"] = turns; q["right_turns_stay"] = new JArray(m_Spared.Keys.Select(Ramp));
            var s = (JObject)q["settings"]; if (m_SparedBend > 0) foreach (string own in m_Spared.Keys) { string bend = own.Replace(Settings.kOuter, "outer_radius"); if (s[bend] == null) s[bend] = m_SparedBend; } // their shape is told in parts of it, and the one of all may give way
            foreach (string own in m_Spared.Keys) foreach (string what in s_Laid) s.Remove(own.Replace(Settings.kOuter, what));
        }
        private static readonly string[] s_Laid = { Settings.kOuter, Settings.kOuterRun, Settings.kInside, Settings.kOuterMost };

        /// <summary>For a pull of one ramp alone: how it and its kind lay when that began, and by how much it was asked to change.</summary>
        private Dictionary<string, double> m_Kin;
        private double m_Pull;
        /// <summary>It has to stand out by at least this part of the pull, and by a metre.</summary>
        private const double kStandsOut = 0.1;
        /// <summary>
        /// Other ramps make room for the one that is pulled alone, but none of its kind may go as far as that one the same way: then the player would have moved the others (review of 0.2.0: a Turbine's right turn
        /// that was pulled outward ended nearest to the middle). It also has to come nearer to the mouse. Such a shape doesn't count as one that fits.
        /// </summary>
        public bool Outdone(Drawn plan)
        {
            if (Carried(plan)) return true; if (!Single || plan == null || m_Kin == null || m_Pull == 0 || !m_Kin.TryGetValue(m_Single, out double was)) return false;
            var now = Kin(plan); if (!now.TryGetValue(m_Single, out double at)) return false; string knob = m_Single.Substring(0, m_Single.IndexOf('@') + 1); double way = Math.Sign(m_Pull), least = Math.Max(1, kStandsOut * Math.Abs(m_Pull)), own = way * (at - was);
            least = Math.Min(least, Math.Abs(m_Pull) / 2); if (m_Firm != null && (own < least || Math.Abs(was + m_Pull - at) >= Math.Abs(m_Pull))) return true;
            return now.Any(x => x.Key != m_Single && x.Key.StartsWith(knob, StringComparison.Ordinal) && m_Kin.TryGetValue(x.Key, out double before) && way * (x.Value - before) > (m_Firm != null ? own - least : Math.Max(own, 1)));
        }

        /// <summary>For a change of one size of all ramps: what it is, how all lay when it began, the sizes of single ramps then, and how far those went along since.</summary>
        private string m_KinFor;
        /// <summary>That size is not where the right turns lie.</summary>
        private bool m_Other;
        private Dictionary<string, double> m_KinWas, m_OwnWas, m_WentAlong = new Dictionary<string, double>();
        /// <summary>With them along nothing fitted, so they stay for this step of the change. Whether that was during the pull. And how often it was asked once more.</summary>
        private bool m_Stay, m_StayMoving;
        private int m_Tried;
        /// <summary>For a slider: where all of them lay when it was taken, and those with a size of their own.</summary>
        private double m_SetFrom;
        private Dictionary<string, double> m_SetOwn;
        private int m_Times;
        /// <summary>
        /// A change of one size can move the ramps of another one: larger loops push the outer ramps out. One of those with a size of its own stayed behind, and the difference that the player made with Shift was gone.
        /// So it goes along by as much as its kind (owner, 27 December 2026: these differences are kept). How far that is only the answer says, see Learn.
        /// </summary>
        private void Along(string what, string knob, Drawn plan)
        {
            if (m_KinFor != what) { m_KinFor = what; m_Other = knob != Settings.kOuter; m_SetOwn = null; m_KinWas = Kin(plan); m_UsedWas = new Dictionary<string, double>(plan.used); m_InWas = m_KinWas.Where(x => Inside(plan, x.Key)).ToDictionary(x => x.Key, x => x.Value); m_InAt = m_InWas.ToDictionary(x => x.Key, x => Loop(plan)); m_StaysIn = new Dictionary<string, double>(); m_StaysAt = new Dictionary<string, double>(); m_KinEven = !plan.Broken; m_OwnWas = m_Own.Where(x => m_KinWas.ContainsKey(x.Key) && !x.Key.StartsWith(knob + "@", StringComparison.Ordinal)).ToDictionary(x => x.Key, x => x.Value); m_WentAlong = new Dictionary<string, double>(); m_Stay = false; }
            m_Evened = new Dictionary<string, double>(); m_Evening = 0; m_Times = m_Deeper = m_Tried = 0; m_Stay = m_Retried = false; // each step of a pull tries it anew
        }
        private Dictionary<string, double> m_UsedWas;
        /// <summary>The right turns that ran inside their loops when this change began, with the last place where they did. And those that stay there, because further out there is none.</summary>
        private Dictionary<string, double> m_InWas, m_StaysIn = new Dictionary<string, double>();
        /// <summary>The size of the loops at those places.</summary>
        private Dictionary<string, double> m_InAt, m_StaysAt = new Dictionary<string, double>();
        private int m_Deeper;
        private static double Loop(Drawn plan) => plan.used.TryGetValue("loop_radius", out double loop) ? loop : 0;
        private static bool Inside(Drawn plan, string own) => own.StartsWith(Settings.kOuter + "@", StringComparison.Ordinal) && plan.ramps.TryGetValue(own.Replace(Settings.kOuter, Settings.kInside), out double lies) && lies == 1;
        /// <summary>
        /// All right turns go outward, and one that was pulled inside its loop with Shift finds no place further out there. The solver then lays it around the outside, next to the others, and the difference is gone (third review of 0.2.0: 196 to 236 m).
        /// So it stays at the last place inside. True when it has to be asked again for that.
        /// </summary>
        public bool Unfolds(Drawn plan)
        {
            if (m_KinFor == null || m_InWas == null || m_InWas.Count == 0 || plan == null || plan.Broken) return false; var now = Kin(plan); bool more = false, deeper = false; double loop = Loop(plan);
            foreach (string own in m_InWas.Keys.ToList())
            {
                if (!m_Own.ContainsKey(own) || !now.TryGetValue(own, out double at)) continue; if (Inside(plan, own)) { m_InWas[own] = at; m_InAt[own] = loop; continue; }
                // Smaller loops leave less room inside, in proportion. On a busy computer a loop gets smaller in few large steps, and then the last place inside is long gone. It also goes in as far as the others do.
                double to = m_InWas[own] * Less(loop, m_InAt[own]); if (Went(plan, now, own, out double all)) to = Math.Min(to, m_KinWas[own] + all);
                if (m_StaysIn.TryGetValue(own, out double stays)) { stays *= Less(loop, m_StaysAt[own]); if (to > stays - 0.5) { if (m_Deeper >= 3) continue; to = stays * 0.96; deeper = true; } } // not even there: further in
                m_StaysIn[own] = to; m_StaysAt[own] = loop; more = true;
            }
            if (deeper) m_Deeper++;
            if (more) StayIn(); return more;
        }
        /// <summary>By how much the others of its kind changed since this began: the middle one of those that run on the same side of their loops as then.</summary>
        private bool Went(Drawn plan, Dictionary<string, double> now, string own, out double all)
        {
            string kind = own.Substring(0, own.IndexOf('@') + 1); var by = now.Where(x => x.Key != own && x.Key.StartsWith(kind, StringComparison.Ordinal) && Alike.Together(plan, own, x.Key) && m_KinWas.ContainsKey(x.Key) && Inside(plan, x.Key) == m_InWas.ContainsKey(x.Key)).Select(x => x.Value - m_KinWas[x.Key]).OrderBy(x => x).ToList();
            all = by.Count > 0 ? by[(by.Count - 1) / 2] : 0; return by.Count > 0;
        }
        private static double Less(double loop, double was) => loop > 0 && was > loop ? loop / was : 1;
        /// <summary>When the loops get larger again there is more room as well.</summary>
        private void StayIn() { foreach (var x in m_StaysIn) if (m_Own.TryGetValue(x.Key, out double asked) && x.Value / (Fixed("loop_radius", out double loop) ? Less(m_StaysAt[x.Key], loop) : 1) is double most && asked > most) { Fix(x.Key, most, kFine); m_Own[x.Key.Replace(Settings.kOuter, Settings.kInside)] = 1; } }
        private const string kSpace = "around";
        /// <summary>The space that is held is no longer the one that is shown.</summary>
        private bool m_Spaced;
        /// <summary>
        /// The space between a loop and the ramp around it is counted from the loop, so with that space held the ramp would go along with every change of the loop, though there is room (owner, 28 December 2026: "pushing shouldn't occur untill they are about to collide").
        /// So the space changes instead and the ramp stays, until the space is as small as it may be. used: the sizes when the change began. A space that the player has set stays.
        /// </summary>
        private void Keeps(string knob, double value, IDictionary<string, double> used)
        {
            const string kLoop = "loop_radius"; if (knob != kLoop || m_Held == null || used == null || !m_Held.ContainsKey(kSpace) || Fixed(kSpace, out _) || !used.TryGetValue(kLoop, out double loop) || !used.TryGetValue(kSpace, out double space)) return;
            var k = Solver.Find(type?.name ?? m_HeldType)?.At(between).knobs.FirstOrDefault(x => x.name == kSpace); if (k == null) return; m_Spaced = true; m_Held[kSpace] = Math.Max(Math.Min(k.least, space), Math.Min(Math.Max(k.to, space), space + (loop - value) * k.loops));
        }
        /// <summary>Whether single ramps have to go along further, or back, for this answer. Then they are set so, and it has to be asked again.</summary>
        public bool Learn(Drawn plan)
        {
            if (Unfolds(plan)) return true;
            // In a pull the place from its beginning can be the one that doesn't fit, because the others are far from there by now. This answer says where they are, so it is tried once more from it.
            if (m_Stay && m_StayMoving && m_Moving && !m_Retried && Loses(plan)) { m_Retried = true; m_Stay = m_StayMoving = false; m_Times = 0; }
            if (m_Stay && m_StayMoving && !m_Moving) { m_Stay = m_StayMoving = false; m_Times = 0; } // given up during the pull, where time is short. Once it is let go there is more
            if (m_KinFor == null || m_Stay || m_OwnWas.Count == 0 || plan == null || plan.Broken || m_Times >= 2) return false; var now = Kin(plan); bool more = false;
            foreach (var own in m_OwnWas)
            {
                if (!m_Own.TryGetValue(own.Key, out double asked) || !now.TryGetValue(own.Key, out double at)) continue; string kind = own.Key.Substring(0, own.Key.IndexOf('@') + 1); if (m_StaysIn.ContainsKey(own.Key) || !Went(plan, now, own.Key, out double all)) continue;
                // One that lies like most of its kind has no difference to keep. It is pushed as they are, and comes back with them.
                if (Math.Abs(Lay(plan, own.Key) - m_KinWas[own.Key]) <= 1) continue;
                double went = at - m_KinWas[own.Key]; if (Math.Abs(all - went) <= 1) continue;
                double to = m_KinWas[own.Key] + all; if (Math.Abs(to - asked) <= 0.5 || !Fix(own.Key, to, kFine)) continue; m_WentAlong[own.Key] = all; more = true;
            }
            if (more) m_Times++; return more;
        }
        private bool m_Retried;
        /// <summary>
        /// Ramps of one kind that lay alike when a plain change began, and don't in this shape, with their values now. Each of them only makes room where it has to: a flyover that was pulled far out pushed two of the three long right turns of
        /// Three loops and a flyover 141 m outward, and the third one stayed (31 December 2026). But only Shift makes a difference.
        /// </summary>
        private List<KeyValuePair<string, double>> Unlike(Drawn plan)
        {
            var r = new List<KeyValuePair<string, double>>(); var were = m_LanesWas ?? (m_KinFor == null || !m_KinEven || Single ? null : m_KinWas); if (were == null || plan == null || plan.Broken || plan.type != (type?.name ?? m_HeldType)) return r; var now = Kin(plan).Where(x => were.ContainsKey(x.Key)).ToList();
            foreach (var x in now) if (now.Any(y => y.Key != x.Key && Sort(y.Key) == Sort(x.Key) && Alike.Together(plan, x.Key, y.Key) && Lay(were, x.Key, y.Key) && Math.Abs(x.Value - y.Value) > kUnlike + kNone * Math.Max(Math.Abs(x.Value), Math.Abs(y.Value)))) r.Add(x);
            return r;
        }
        /// <summary>Whether two ramps lay alike before the change. After a pull they may lie 1 or 2 m apart, which was nobody's wish unless one of them has a size of its own, by Shift.</summary>
        private bool Lay(Dictionary<string, double> were, string a, string b)
        {
            double apart = Math.Abs(were[a] - were[b]); if (apart < kStray || m_LanesWas == null) return apart < kStray; bool one = m_Own.TryGetValue(a, out double x), two = m_Own.TryGetValue(b, out double y);
            return apart < kUnlike && one == two && (!one || Math.Abs(x - y) < kStray);
        }
        /// <summary>For the last question ramps of one kind lay differently.</summary>
        internal bool Differed => m_LanesWas == null && m_Evening > 0;
        private static string Sort(string own) => own.Substring(0, own.IndexOf('@'));
        /// <summary>Such a part of a size is no difference: ramps that each find their own place end up that far apart, and nobody sees it.</summary>
        private const double kNone = 0.005;
        /// <summary>Whether the change began at a shape that fits. In a red one ramps may lie anywhere.</summary>
        private bool m_KinEven;
        /// <summary>Where the others of a kind have to go along with one that made room, by their names.</summary>
        private Dictionary<string, double> m_Evened = new Dictionary<string, double>(); private int m_Evening;
        /// <summary>The places where ramps of a kind lay in the answers to this change, in the order in which all of the kind are asked for there.</summary>
        private Dictionary<string, double[]> m_Places = new Dictionary<string, double[]>();
        /// <summary>Where the ramps lay when the lanes were changed, null after any other change.</summary>
        private Dictionary<string, double> m_LanesWas;
        /// <summary>The last change was one of the lanes.</summary>
        internal bool NewLanes => m_LanesWas != null;
        /// <summary>The lanes change, and plan is the shape before that. Ramps that lie alike in it stay alike, after By.</summary>
        public void Lanes(Drawn plan) { m_LanesWas = plan == null || plan.Broken ? null : Kin(plan); m_Evened = new Dictionary<string, double>(); m_Evening = 0; }
        /// <summary>
        /// True when ramps of one kind lie differently in this shape and it is worth asking once more, with all of them where one of them lies: first the one that went furthest, then the others, also where one got in the next answer.
        /// If they differ even then it is no shape for this change, see Carried. New lanes always come: there the one that moved least is first, and where no place fits the shape from before that is asked for again.
        /// rests: nothing is held any more, and a refused answer (null) leads to the next place too.
        /// </summary>
        public bool Evens(Drawn plan, bool rests = false)
        {
            bool lanes = m_LanesWas != null, none = plan == null || plan.Broken; const int most = 3; var were = m_LanesWas ?? m_KinWas; if (m_Evening > most || none && (!rests || m_Evening == 0) || m_KinFor == null && !lanes) return false;
            var unlike = Unlike(plan); if (!none && unlike.Count == 0) return false; if (m_Evening == 0) { m_Evened = new Dictionary<string, double>(); m_Places.Clear(); }
            foreach (var kind in unlike.GroupBy(x => Sort(x.Key)))
            {
                var places = m_Places.TryGetValue(kind.Key, out var had) ? had.ToList() : new List<double>(); foreach (var x in kind.OrderBy(x => Math.Abs(x.Value - were[x.Key]) * (lanes ? 1 : -1))) if (!places.Any(y => Math.Abs(x.Value - y) < kStray)) places.Add(x.Value); m_Places[kind.Key] = places.ToArray();
                foreach (var x in were.Where(x => Sort(x.Key) == kind.Key && kind.Any(y => Lay(were, x.Key, y.Key) && Alike.Together(plan, x.Key, y.Key)))) m_Evened[x.Key] = places[0];
            }
            if (m_Evening < most && m_Places.Values.Any(x => x.Length > m_Evening)) { foreach (string own in m_Evened.Keys.ToList()) { var places = m_Places[Sort(own)]; m_Evened[own] = places[Math.Min(m_Evening, places.Length - 1)]; } m_Evening++; return true; }
            if (!lanes) return false; m_Evening = most + 1; m_Evened.Clear(); return true;
        }
        /// <summary>
        /// In this shape a ramp is no longer as far from the others of its kind as the player put it with Shift, though the change was one of another size. Such a shape may show on the way, but it is not one to stay with or
        /// to go back to: on a busy computer the time ran out before the next question, and the difference was gone (29 December 2026). One that stays inside its loop because there is no place further out doesn't count.
        /// </summary>
        public bool Loses(Drawn plan)
        {
            if (m_KinFor == null || m_OwnWas == null || m_OwnWas.Count == 0 || plan == null || plan.Broken) return false; var now = Kin(plan);
            // Where right turns are of two kinds a pulled pair can jump back together, and beside each other nothing shows that. So it counts from where they were put: a pull at a loop ends before that.
            if (m_KinFor.StartsWith("drag ", StringComparison.Ordinal) && m_OwnWas.Keys.Any(own => m_Own.ContainsKey(own) && !m_StaysIn.ContainsKey(own) && now.TryGetValue(own, out double at) && at < m_KinWas[own] - kBackIn && m_KinWas.Keys.Any(x => x.StartsWith(Settings.kOuter + "@", StringComparison.Ordinal) && !Alike.Together(plan, own, x)))) return true;
            return m_OwnWas.Keys.Any(own => m_Own.ContainsKey(own) && !m_StaysIn.ContainsKey(own) && now.TryGetValue(own, out double at) && Went(plan, now, own, out double all) && Math.Abs(all - (at - m_KinWas[own])) > 2 && Math.Abs(Lay(plan, own) - m_KinWas[own]) > 1);
        }
        /// <summary>So many metres further in than it was put is another place, as with the end of a road.</summary>
        private const double kBackIn = 16;
        /// <summary>Where most of its kind lay when the change began.</summary>
        private double Lay(Drawn plan, string own)
        {
            string kind = own.Substring(0, own.IndexOf('@') + 1); var kin = m_KinWas.Where(x => x.Key.StartsWith(kind, StringComparison.Ordinal)).ToList(); var mine = kin.Where(x => Alike.Together(plan, own, x.Key)).ToList();
            if (mine.Count < kin.Count && mine.Count > 1) mine.RemoveAll(x => x.Key == own); // of two there is no middle one: what counts is the other one
            var lay = mine.Select(x => x.Value).OrderBy(x => x).ToList(); return lay[(lay.Count - 1) / 2];
        }
        /// <summary>The last question again is only to take single ramps along.</summary>
        public bool Learnt { get; private set; }
        /// <summary>That change is over, or was taken back.</summary>
        public void NoKin() { m_KinFor = null; m_Kin = null; m_LanesWas = null; }
        /// <summary>
        /// Nothing fits with the single ramps along. True when they were, and are back now, or when it has to be asked once more. said: why nothing fits, or null when the time ran out. That says nothing about the room, so on a busy
        /// computer it is asked more often. late: there is no time left for that.
        /// </summary>
        public bool Unlearn(string said, bool moving = false, bool late = false)
        {
            if (m_KinFor == null || m_WentAlong.Count == 0) return false;
            if (!moving && !late && m_Tried++ < (said == null ? 3 : 1)) return true;
            foreach (string own in m_WentAlong.Keys) if (m_Own.ContainsKey(own)) m_Own[own] = m_OwnWas[own]; m_WentAlong.Clear(); m_Stay = true; m_StayMoving = moving; return true;
        }

        /// <summary>How many times as far out the right turns are pulled, all alike, until the left turns went along with them. 1 at other times.</summary>
        private double m_Grows = 1;
        /// <summary>The sizes of a Turbine's left turns when the pull of its right turns began, and how far behind the exit the right turns split off. That grows too, or they would no longer reach around larger left turns.</summary>
        private Dictionary<string, double> m_Lefts;
        /// <summary>Those of them that hold because the player has pulled a left turn, with that value, and not because they were set in the panel.</summary>
        private Dictionary<string, double> m_Pulled = new Dictionary<string, double>();
        /// <summary>
        /// Right turns that share their exits with a Turbine's left turns lie right beside those: further out there is no room for them alone, only a few metres. So the left turns grow with them, and the
        /// whole Turbine keeps its shape, as when a left turn is pulled. Inward the right turns first go as far as they can alone, then the left turns get smaller with them (chosen by the owner, 27 December 2026). What the player has set in the panel stays.
        /// One that runs around the outside, as on curved highways, has room of its own and moves alone.
        /// </summary>
        private void Grow(Drawn plan, string own, double by)
        {
            m_Grows = 1; m_Lefts = null; var lies = plan.turns?[own.Substring(own.IndexOf('@') + 1)]; if (by == 1 || lies == null || !Corner.Beside(lies.Select(x => (double)x).ToArray()) || !plan.used.ContainsKey(kSweep) || Fixed(kSweep, out _) && !WasPulled(kSweep)) return;
            m_Lefts = plan.used.Concat(plan.ramps).Where(x => (x.Key == kSweep || x.Key == "split" || x.Key.StartsWith(kSweep + "@", StringComparison.Ordinal)) && (!Fixed(x.Key, out _) || WasPulled(x.Key))).GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.First().Value);
            GoAlong(1); m_Grows = by; if (by > 1) GoAlong(by);
        }
        private bool WasPulled(string name) => m_Pulled.TryGetValue(name, out double to) && Fixed(name, out double now) && now == to;
        private bool GoAlong(double by)
        {
            m_Grows = 1; var knobs = m_Lefts == null ? null : Solver.Find(type?.name ?? m_HeldType)?.At(between).knobs; if (knobs == null) return false;
            foreach (var x in m_Lefts) { var knob = knobs.FirstOrDefault(k => k.name == x.Key.Split('@')[0]); if (knob == null) continue; double to = Math.Max(knob.least, Math.Min(knob.to, x.Value * by)); if (WasPulled(x.Key)) Pulled(x.Key, to); if (m_Held != null && m_Held.ContainsKey(x.Key)) m_Held[x.Key] = Math.Round(to, 3); }
            return by != 1;
        }
        private void Pulled(string name, double to) { if (Fix(name, to, kFine) && Fixed(name, out double now)) m_Pulled[name] = now; }
        private const string kSweep = "sweep_size";
        /// <summary>An outer ramp that is pulled inward stops where it has no room any more, and doesn't jump out again. Others of its kind that are stuck already may stay where they were.</summary>
        private void Stop(string own, double was, double to, bool taken) { if (m_Held != null) m_Held[own.Replace(Settings.kOuter, Settings.kOuterMost)] = Math.Round(Math.Max(taken ? 0 : was + 1, to + kSpare), 2); }
        private const double kSpare = 10;
        /// <summary>How an outer ramp lay when the pull began. With that the same place gives the same shape, however the mouse got there.</summary>
        private void Lies(Drawn plan, string own) { own = own.Replace(Settings.kOuter, Settings.kInside); if (plan.ramps.TryGetValue(own, out double was)) m_Own[own] = was; else m_Own.Remove(own); }

        // ---- round the circles ----

        /// <summary>
        /// The end of a leg or of the bridge of a spiral is pulled round the circles, by so many degrees clockwise from where it was in that plan. A leg can go on past a full turn: then it leaves one turn lower. The bridge has only one turn, and
        /// where it goes on past that all legs count one turn more or less, so they stay where they are.
        /// </summary>
        public void GoRound(Drawn from, Drawn.Handle h, double by)
        {
            if (left != flip) by = -by; double start = from.used[Spiral.kStart]; int n = (int)from.used[Spiral.kLegs]; const double kLeast = Spiral.kFirst, kMost = Spiral.kLast, kAll = 360; m_Round = true;
            if (h.phase != Spiral.kStart) { Fix(h.phase, Math.Max(start + kLeast, Math.Min(kMost, from.used[h.phase] + by)), kFine); return; }
            var legs = Enumerable.Range(1, n).ToDictionary(i => Spiral.kPhase + i, i => from.used[Spiral.kPhase + i]); double to = Math.Min(start + by, legs.Values.Min() - kLeast); if (to < 0 && legs.Values.Max() + kAll > kMost) to = 0;
            double turns = Math.Floor(to / kAll); foreach (var x in legs) if (turns != 0 || Fixed(x.Key, out _)) Fix(x.Key, x.Value - turns * kAll, kFine); Fix(Spiral.kStart, Math.Min(359.9, to - turns * kAll), kFine);
        }
        /// <summary>A leg goes round: where that takes it past another one, or a turn further, all of them can end somewhere else.</summary>
        private bool m_Round;

        // ---- one leg alone ----

        private static readonly string[] s_Led = { Settings.kLedFrom, Settings.kLedAhead, Settings.kLedAside, Settings.kLedWas }, s_Bowed = { Settings.kBentAhead, Settings.kBentAside, Settings.kBentWas, Settings.kBentShape }, s_Legged = s_Led.Concat(s_Bowed).ToArray();
        /// <summary>So far to the side of its road a leg has to be pulled to bend, in metres. Closer to it, it is straight.</summary>
        private const double kStraight = 10;
        /// <summary>Whether one leg can be bent without the rest: a new one, at a crossing of two roads or where one ends, and not the arm of a Y, which would become a T.</summary>
        public bool Leads(Drawn plan, Aim aim, Drawn.Handle h) => h.knob == Settings.kStub && h.leg != null && !h.turns && aim.star == null && aim.crossing == null && !Many(aim) && h.street == null && (h.First ? aim.highway == null && !(plan.used.TryGetValue(RampSolver.Ends.kArms, out double arms) && arms < 179.5) : aim.second == null);
        /// <summary>Whether a leg can be bent with everything beside it: the same, and the arm of a Y as well.</summary>
        public bool Bends(Aim aim, Drawn.Handle h) => h.knob == Settings.kStub && h.leg != null && !h.turns && aim.star == null && !Many(aim) && (h.street != null || aim.crossing == null && (h.First ? aim.highway : aim.second) == null);
        /// <summary>This leg was bent alone.</summary>
        public bool Led(Drawn.Handle h) => m_Own.ContainsKey(Settings.kLedAside + "@" + h.leg);
        /// <summary>It lies on its road again.</summary>
        public void Unlead(Drawn.Handle h) { foreach (string x in s_Led) m_Own.Remove(x + "@" + h.leg); }
        /// <summary>This leg was bent with everything beside it.</summary>
        public bool Bowed(Drawn.Handle h) => m_Own.ContainsKey(Settings.kBentAside + "@" + h.leg);
        public void Unbow(Drawn.Handle h) { if (h.root != null) m_Own.Remove(Settings.kLedFrom + "@" + h.leg); foreach (string x in s_Bowed) m_Own.Remove(x + "@" + h.leg); }
        /// <summary>The last change moved the end of one road, so the others end where they did.</summary>
        private bool m_EndsStay;
        /// <summary>Where the ends lay when that leg was taken, and of which type: from there each place of a pull counts, or they would wander off with a quick one, step by step.</summary>
        private string m_RestsWere, m_RestsOf;
        private JToken Rests(Drawn shown) => m_EndsStay && m_RestsWere != null && m_RestsOf == shown.type ? JObject.Parse(m_RestsWere) : shown.rests.DeepClone();
        /// <summary>From now on only this end moves.</summary>
        internal void EndsStay(Drawn plan, string own) { m_EndsStay = true; m_RestsWere = plan.rests?.ToString(Newtonsoft.Json.Formatting.None); m_RestsOf = plan.type; m_EndsWere = plan.Broken ? null /* a red one has its ends anywhere, and they jump with each step: that is no reason not to show it */ : plan.ends.Concat(plan.snapped).GroupBy(e => e.own).ToDictionary(g => g.Key, g => new Dictionary<string, double> { ["x"] = g.First().at.x, ["z"] = g.First().at.z }); m_EndPulled = own; }
        /// <summary>Whether one end is pulled and the others stay.</summary>
        internal bool OthersStay => m_EndsStay; internal string EndPulled => m_EndPulled;
        private Dictionary<string, Dictionary<string, double>> m_EndsWere; private string m_EndPulled;
        /// <summary>One end is pulled, and for that the interchange got so different that another one went further than this (R, 29 December 2026: "Can't have that. makes the whole thing useless."). Then it doesn't count as one that fits, and the end that is pulled stops earlier. A few metres it may grow, or a small one couldn't bend at all.</summary>
        private const double kCarried = 16;
        internal bool Carried(Drawn plan) => Longer(plan) || Strays(plan) || m_LanesWas == null && Unlike(plan).Count > 0 || m_EndsStay && !m_Round && m_EndsWere != null && plan != null && plan.type == m_RestsOf && plan.ends.Concat(plan.snapped).Any(e => e.own != m_EndPulled && m_EndsWere.TryGetValue(e.own, out var was) && (e.at.Flat - new V(was["x"], was["z"])).Length > kCarried && !(m_EndPulled != null && m_EndPulled.Contains("@A_") && RampSolver.Sides.Is(e.End)) /* streets beside a highway go along with it */);
        /// <summary>The ring was pulled out: how far each open end lay from the middle then, and by their ids the roads that were replaced. It is only a limit and makes no road longer (R, 30 December 2026), also not a highway under a street that lies on more of the land now.</summary>
        private Dictionary<string, double> m_LookWas;
        private bool Longer(Drawn plan) => m_EndsStay && m_LookWas != null && plan != null && plan.type == m_RestsOf && (plan.remove.Any(id => !m_LookWas.ContainsKey(id.ToString())) || plan.ends.Any(e => m_LookWas.TryGetValue(e.own, out double was) && (e.at.Flat - plan.aim.at).Length > was + 3));
        /// <summary>No leg bends so far that its end lies at a larger angle to it, seen from the crossing: 50 degrees. A curve has turned twice as far there.</summary>
        private const double kAside = 50 * Math.PI / 180;
        /// <summary>A road goes on at least so many metres after the last thing that needs it.</summary>
        private const double kLeastEnd = 30;
        /// <summary>A street that bends by itself is so long at least from where it begins to: see Sides.</summary>
        private const double kLeastBend = 52;

        /// <summary>The leg that was bent last was pulled further to the side than it can go.</summary>
        internal bool Aside { get; private set; }

        /// <summary>
        /// One leg follows the pointer with everything beside it: its road and the ramps there bend, the other legs stay (R, 28 December 2026). Close to its road it lies on that again and only gets longer or shorter.
        /// at: the crossing, to: where its end is pulled to, length: how long it has to be when it is straight, twice: it bends in an S and not in one curve (R, 29 December 2026: "normal curve for bend and shift for the s-type thingy"), or null as it is. One that is an S already stays one without Shift too, or its road would jump aside: Reset or pulling it straight ends that. True when it bends.
        /// </summary>
        public bool Arch(Drawn plan, Drawn.Handle h, V at, V to, double length, bool? twice = false)
        {
            if (twice == false && m_Own.TryGetValue(Settings.kBentShape + "@" + h.leg, out double shape) && shape == Settings.kDouble) twice = true;
            Aside = false; V v = to - at; bool was = Led(h) || Bowed(h) || h.joins != null; V out1 = h.at.Flat - at; double far = v.Length, side = was || h.bend == null || BendOf(h.Second, h.Behind) != 0 ? Math.Abs(plan.Arc(h, to) - (h.bend == null ? 0 : BendOf(h.Second, h.Behind))) / 1000 * far * far / 2 : Math.Abs(v.Dot(new V(out1.z, -out1.x))) / Math.Max(1, out1.Length), least = h.street != null ? Math.Max(kLeastBend, h.needs + kLeastEnd) : Needs(plan, h, at, was, 0) + kLeastEnd;
            // One that counts from behind the last ramp can lie before that place as well. There it can't bend, so close to its line it is straight.
            if (h.street != null) { double ahead = v.Dot(h.way); if (ahead < least) side = Math.Abs(v.Dot(new V(h.way.z, -h.way.x))); 
                // It is led to its place there too, and not by its length: that counts from the last ramp, which may move a little, and the end was 15 to 65 m off then.
                if (side < kStraight) { Drag(plan, h, true, null); Unlead(h); m_Own.Remove(h.own); Bow(plan, h, h.way * Math.Min(Settings.kLedFar, ahead), twice); return false; }
            }
            if (side < kStraight) { if (!was) { Drag(plan, h, true, Math.Abs(length - h.value) < kFine / 2 ? (double?)null : length); return false; } Drag(plan, h, true, null); Unlead(h); Unbow(h); Fix(h.own, Lies(plan, h, far, length), kFine); return false; }
            Drag(plan, h, true, null); double most = Settings.kLedFar; if (h.street != null && v.Dot(h.way) < least) v += h.way * (least - v.Dot(h.way)); far = v.Length; /* the nearest place that it can bend to */ double turned = Math.Atan2(v.Dot(new V(h.way.z, -h.way.x)), v.Dot(h.way)), off = Math.Max(-kAside, Math.Min(kAside, turned)) * Math.Min(1, far / least); // pulled into the middle it lies straight again
            if (off != turned || far < least || far > most) v = (h.way * Math.Cos(off) + new V(h.way.z, -h.way.x) * Math.Sin(off)) * Math.Max(least, Math.Min(most, far));
            Aside = Math.Abs(turned) > kAside + 0.02 && far >= least; Unlead(h); m_Own.Remove(h.own); Bow(plan, h, v, twice); return true;
        }
        /// <summary>
        /// How long the end of a leg that was bent has to be, once it is straight again, to end so far from the crossing. Of a bent leg only the usual stub is known as its length, however far out it was pulled: from that it fell back to
        /// just behind the ramps, 100 m in R's session of 30 December 2026, and came out again with the next answer. length: what counts where the plan does not say how far the interchange needs the road,
        /// and for all types but those in s_Counts: on a Narrow Y the end came out 450 m beside the mouse, and a Fork had no plan.
        /// </summary>
        internal static double Lies(Drawn plan, Drawn.Handle h, double far, double length) { if (h.root != null) return far - h.needs; double needs = h.street != null ? h.needs : plan.type != null && s_Counts.Contains(plan.type) ? plan.Needs(h.End) : 0; return needs > 0 ? far - needs : length; }
        /// <summary>The types where that is checked, bent and joined: a pulled end lies as far out as Drawn.Needs and its length say. Another one belongs here only once the check of pulled road ends has passed for it (ALL=1).</summary>
        internal static readonly HashSet<string> s_Counts = new HashSet<string> { "Single point (SPUI)", "Diamond" };
        private void Bow(Drawn plan, Drawn.Handle h, V v, bool? twice = null)
        {
            EndsStay(plan, h.own); string end = "@" + h.leg; m_Own[Settings.kBentAhead + end] = Math.Round(v.Dot(h.way), 1); m_Own[Settings.kBentAside + end] = Math.Round(v.Dot(new V(h.way.z, -h.way.x)), 1);
            if (h.root != null) m_Own[Settings.kLedFrom + end] = h.root.Value; m_Own[Settings.kBentWas + end] = Usually(plan); if (twice != null || !m_Own.ContainsKey(Settings.kBentShape + end)) m_Own[Settings.kBentShape + end] = twice == true ? Settings.kDouble : Settings.kCurve;
        }
        /// <summary>The same for a leg that runs into another road at a place.</summary>
        public void ArchInto(Drawn plan, Drawn.Handle h, V at, V to) { Unlead(h); m_Own.Remove(h.own); Bow(plan, h, to - at); }
        /// <summary>How long the ends of roads usually are now.</summary>
        private double Usually(Drawn plan) => Fixed(Settings.kStub, out double usual) || Held(Settings.kStub, out usual) || plan.used.TryGetValue(Settings.kStub, out usual) ? Math.Max(30, usual) : Sheet.Find(Shape, Settings.kStub)?.usual ?? 30;

        /// <summary>Where the ends of bent legs were before the middle of their road was pulled, how much that was bent then, and where they went: from there every pull counts, so back is exactly back.</summary>
        private Dictionary<string, double> m_BowWas = new Dictionary<string, double>();
        /// <summary>The middle of a road is bent, and the end of its leg goes along when that was bent as well. bend: how much it was bent until now.</summary>
        private void Along(bool second, bool behind, double bend, double to)
        {
            foreach (string key in m_Own.Keys.Where(k => k.StartsWith(Settings.kBentAhead + "@", StringComparison.Ordinal)).ToList())
            {
                string leg = key.Substring(key.IndexOf('@') + 1), side = Settings.kBentAside + "@" + leg; if (RampSolver.Sides.Is(leg) || leg[0] != 'A' != second || (!second || Joins != "end") && leg.EndsWith("_behind", StringComparison.Ordinal) != behind || !m_Own.TryGetValue(side, out double aside)) continue; double ahead = m_Own[key];
                Func<string, double> was = x => m_BowWas.TryGetValue(leg + x, out double v) ? v : double.NaN; if (!(was("ahead now") == ahead && was("aside now") == aside && was("bend now") == bend)) { m_BowWas[leg + "ahead"] = ahead; m_BowWas[leg + "aside"] = aside; m_BowWas[leg + "bend"] = bend; }
                double x0 = was("ahead"), z0 = was("aside"), far = Math.Sqrt(x0 * x0 + z0 * z0); Func<double, V> end = b => { double k = (behind ? -b : b) / 1000; return Math.Abs(k) < 1e-9 ? new V(far, 0) : new V(Math.Sin(k * far) / k, (1 - Math.Cos(k * far)) / k); }; V goes = new V(x0, z0) + end(to) - end(was("bend")); double out1 = goes.Length; if (out1 > Settings.kLedFar) goes = goes * (Settings.kLedFar / out1);
                m_BowWas[leg + "ahead now"] = m_Own[key] = Math.Round(goes.x, 1); m_BowWas[leg + "aside now"] = m_Own[side] = Math.Round(goes.z, 1); m_BowWas[leg + "bend now"] = to;
            }
        }
        /// <summary>One leg alone stays straight as far as the interchange needs it, also when it runs into another road. See Settings.kLedFrom.</summary>
        public void Straight(Drawn plan, Drawn.Handle h, V at) { bool led = Led(h) || h.joins != null; m_Own.TryGetValue(Settings.kLedFrom + "@" + h.leg, out double kept); Unlead(h); m_Own.Remove(h.own); m_Own[Settings.kLedFrom + "@" + h.leg] = Needs(plan, h, at, led, kept); }
        /// <summary>How far from the crossing the interchange needs a leg: a straight one is that long without its stub. For one that is bent or joined the plan says it, and it was so far at least when it was bent.</summary>
        private static double Needs(Drawn plan, Drawn.Handle h, V at, bool led, double kept) => Math.Round(Math.Max(30, Math.Min(Settings.kLedFar, led ? Math.Max(kept, plan.Needs(h.End) - h.level) : (h.at.Flat - at).Length - h.value - h.level)), 1);

        /// <summary>One leg alone follows the pointer while everything else stays (Shift): close to its road it only gets longer or shorter, and else it bends from where the interchange no longer needs it.
        /// at: the crossing, to: where its end is pulled to, length: how long it has to be when it is straight. True when it bends.</summary>
        public bool Lead(Drawn plan, Drawn.Handle h, V at, V to, double length)
        {
            Hold(plan, true, true); EndsStay(plan, h.own); m_Rest = null; bool led = Led(h) || h.joins != null; m_Own.TryGetValue(Settings.kLedFrom + "@" + h.leg, out double kept); V v = to - at, line = led ? h.way : (h.at.Flat - at) * (1 / Math.Max(1, (h.at.Flat - at).Length)); Unlead(h); if (v.Length > Settings.kLedFar) v = v * (Settings.kLedFar / v.Length);
            // A leg that is bent with everything beside it only bends that way further where it goes on straight.
            if (Bowed(h)) { V lies = h.way * m_Own[Settings.kBentAhead + "@" + h.leg] + new V(h.way.z, -h.way.x) * m_Own[Settings.kBentAside + "@" + h.leg]; if (Math.Abs(v.Dot(new V(lies.z, -lies.x))) < kStraight * lies.Length) { Bow(plan, h, v); return false; } led = true; }
            if (Math.Abs(v.Dot(new V(line.z, -line.x))) < kStraight) { Fix(h.own, led ? Lies(plan, h, v.Length, length) : length, kFine); return false; }
            m_Own.Remove(h.own); string end = "@" + h.leg; double from = Needs(plan, h, at, led, kept);
            m_Own[Settings.kLedFrom + end] = from; m_Own[Settings.kLedAhead + end] = Math.Round(v.Dot(h.way), 1); m_Own[Settings.kLedAside + end] = Math.Round(v.Dot(new V(h.way.z, -h.way.x)), 1);
            m_Own[Settings.kLedWas + end] = Usually(plan); return true;
        }
        /// <summary>The same for a plan, with its bridges as well. one: for a change of one ramp alone.</summary>
        public void Hold(Drawn plan, bool one = false, bool always = false) { m_EndsStay = false; m_LookWas = null; m_RestsWere = null; Return(plan); Starts(plan); foreach (string x in m_Own.Keys.Where(x => x.StartsWith(Settings.kOuter + "@", StringComparison.Ordinal) && plan.ramps.ContainsKey(x)).ToList()) Lies(plan, x); Hold(plan.type, plan.used, one ? plan.ramps : null, always); m_Steep = plan.steeper; if (m_Held == null) return; foreach (var x in plan.ramps) if (x.Key.StartsWith(Settings.kSwings + "@", StringComparison.Ordinal)) m_Held[x.Key] = x.Value; m_Swapped = plan.swapped; if (plan.tighter) m_Held[Settings.kTight] = 2; }
        private string[] m_Swapped;
        /// <summary>The change begins at a shape that doesn't fit, or whose right turns differ already. Then they may differ after it too, where nothing else has room. One that is red only on the way doesn't count.</summary>
        private bool m_Any;
        /// <summary>A change begins at this shape.</summary>
        public void Starts(Drawn plan) { m_Any = plan.Broken || plan.turns != null && Crossings.Differ(plan.type, plan.turns.Properties().Select(x => x.Value.ToObject<double[]>())); }
        /// <summary>After a reset nothing of the shape before counts.</summary>
        private bool m_Fresh;
        /// <summary>Sizes of one ramp alone, by names of Solver.One. They belong to the interchange that is being shaped, so the next one begins without them.</summary>
        private readonly Dictionary<string, double> m_Own = new Dictionary<string, double>();
        public void ForgetOwn() { m_Own.Clear(); Order(0, null); if (IsMixed) type = m_Tile; IsMixed = false; Settle(); }

        // ---- the mirror image ----

        /// <summary>The interchange as its mirror image (see RampSolver.Site.flipped). It stays for the next one, as the rotation does.</summary>
        public bool flip { get; private set; }
        /// <summary>Puts the sizes back that were held at the last flip, and the question right after it without them.</summary>
        private Action m_Before;
        private string m_After;
        /// <summary>The only place where the held sizes count, or null for everywhere.</summary>
        private Aim m_Here;

        /// <summary>
        /// Flips it: loops, ramps, their levels and the road ends change sides, with every size of the plan. New roads go along, those that are there stay. Every name stays with its ramp,
        /// so of what the player has set only where along its traffic a ramp was pulled or moved has to change. A second time gives exactly what was there before, also where the mirror image needed other sizes. plan: what is shown, or null.
        /// shaping: it is being shaped, so the sizes are held at other places too. Otherwise the next place gets its own again.
        /// </summary>
        public void TurnOver(Aim aim, Drawn plan, bool shaping)
        {
            Settle();
            if (m_Before != null && m_After == Bare(aim)) m_Before();
            else
            {
                // With the sizes that it was asked for the mirror image comes out the same. Those that were chosen are held.
                if (m_Held == null && plan != null) Hold(plan, true, true); var held = m_Held == null ? null : new Dictionary<string, double>(m_Held); string of = m_HeldType; var swapped = m_Swapped;
                m_Before = () => { m_Held = held == null ? null : new Dictionary<string, double>(held); m_HeldType = of; m_Swapped = swapped; };
            }
            foreach (string name in m_Own.Keys.ToList()) m_Own[name] = Math.Round(Pull.Turned(name, m_Own[name]), 4); // a ramp that was pulled goes along with its traffic
            foreach (string x in s_Legged) { string on = x + "@A_ahead", back = x + "@A_behind"; bool has = m_Own.TryGetValue(on, out double v), had = m_Own.TryGetValue(back, out double w); m_Own.Remove(on); m_Own.Remove(back); if (has) m_Own[back] = v; if (had) m_Own[on] = w; } // the legs of the first highway change places
            flip = !flip; bool many = aim != null && Many(aim);
            if (many) TurnSpokesOver();
            else
            {
                if (aim == null || aim.TakesAngle) angle = Math.Max(LeastAngle, Math.Min(MostAngle, 180 - angle));
                if (aim == null || aim.TakesBend) { double ahead = m_Bends[0]; m_Bends[0] = m_Bends[2]; m_Bends[2] = ahead; }
                if (aim == null || aim.TakesSecondBend) foreach (int i in new[] { 1, 3 }) m_Bends[i] = 0 - m_Bends[i];
            }
            m_After = Bare(aim); m_Here = shaping ? null : aim;
        }

        private string Bare(Aim aim)
        {
            if (aim == null) return null; var held = m_Held; string of = m_HeldType; var swapped = m_Swapped; LetGo(); string r = Ask(aim, 1).ToString(Newtonsoft.Json.Formatting.None); m_Held = held; m_HeldType = of; m_Swapped = swapped; return r;
        }

        /// <summary>Each leg that was turned gives that to the one that lies in its place in the mirror, where all have one.</summary>
        private void TurnSpokesOver()
        {
            if (m_Turns == null) return; var now = m_Turns; m_Turns = null; var usual = Spokes();
            foreach (double about in new[] { 180.0, 0 })
            {
                var to = usual.Select(s => usual.FindIndex(o => o.Value == s.Value && Apart(o.Key, about - s.Key) < 0.1)).ToList(); if (to.Contains(-1)) continue;
                m_Turns = new double[now.Length]; for (int i = 0; i < now.Length; i++) m_Turns[to[i]] = 0 - now[i]; return;
            }
            m_Turns = now;
        }

        // ---- one ramp of another kind ----

        /// <summary>The player has given single ramps another kind, so the type is one of Mixed. As with the sizes of one ramp the next interchange begins with the tile's own type again.</summary>
        public bool IsMixed { get; private set; }
        private Recipe m_Tile;
        /// <summary>While a new kind is looked for: the types that are still to be tried, and how it was before. Null at other times.</summary>
        private Queue<string> m_Next;
        private Action m_Back;
        private bool m_Loose;
        public bool Switching => m_Next != null;

        /// <summary>Gives one ramp of a plan the next kind that there is for it (see Mixed.Next). Everything else keeps its size. False when there is none.</summary>
        public bool Switch(Drawn plan, string ramp)
        {
            var names = Mixed.Next(plan.type, plan.used, ramp); if (names.Count == 0) return false;
            Settle(); Hold(plan.type, plan.used); var was = type; var tile = m_Tile; bool mixed = IsMixed; var held = m_Held; string heldType = m_HeldType; var own = new Dictionary<string, double>(m_Own);
            m_Back = () => { type = was; m_Tile = tile; IsMixed = mixed; m_Held = held; m_HeldType = heldType; m_Own.Clear(); foreach (var x in own) m_Own[x.Key] = x.Value; };
            bool turbine = Solver.Find(plan.type).knobs.Any(k => k.name == "sweep_size") && !Solver.Find(plan.type).knobs.Any(k => k.name == "sweep_swing"); double? across = Across; Dictionary<string, double> set = null; if (was != null) m_Sizes.TryGetValue(was.name, out set); string mine = "@" + ramp.Replace(' ', '_');
            m_Next = new Queue<string>(names); m_Take = name =>
            {
                m_Back(); Firm(); if (!mixed) m_Tile = was; type = Solver.Find(name); IsMixed = true; m_Loose = false; Across = across;
                // The swing of a Turbine is that of its sweeps, which have their own name beside flyovers.
                Func<string, string> now = n => n == "swing" && turbine ? "sweep_swing" : n; Func<string, bool> stays = n => Settings.Has(type, now(n));
                m_HeldType = null; m_Held = held?.Where(x => stays(x.Key) && !x.Key.EndsWith(mine, StringComparison.Ordinal)).ToDictionary(x => now(x.Key), x => x.Value);
                m_Sizes[name] = (set ?? new Dictionary<string, double>()).Where(x => stays(x.Key)).ToDictionary(x => now(x.Key), x => x.Value);
                foreach (string x in m_Own.Keys.Where(x => !stays(x) || x.EndsWith(mine, StringComparison.Ordinal)).ToList()) m_Own.Remove(x);
            };
            m_Take(m_Next.Dequeue()); return true;
        }
        private Action<string> m_Take;

        /// <summary>After a refusal: the same kind where the other sizes give way as far as they have to, then the next kind. When all are refused everything is as it was, and the answer is false.</summary>
        public bool SwitchOn()
        {
            if (m_Next == null) return false; if (!m_Loose && Holds) { m_Loose = true; m_Firm = m_Held; m_Step = Parts.Length; m_Part = 1; m_Swapped = null; return true; }
            if (m_Next.Count > 0) { m_Take(m_Next.Dequeue()); return true; }
            m_Back(); Firm(); Settle(); return false;
        }
        /// <summary>The kind that is there now stays.</summary>
        public void Settle() { m_Next = null; m_Back = null; m_Take = null; m_Loose = false; if (m_Firm != null) { m_Held = m_Firm; m_Swapped = m_FirmSwapped; } Firm(); }

        /// <summary>The text that says what a ramp becomes, or null when it has only one kind.</summary>
        public static string Becomes(Drawn plan, string ramp)
        {
            var names = ramp == null ? null : Mixed.Next(plan.type, plan.used, ramp); if (names == null || names.Count == 0) return null;
            switch (Mixed.Kind(Mixed.Of(names[0], null), ramp)) { case 'L': return "KIND_LOOP"; case 'F': return "KIND_FLYOVER"; case 'S': return "KIND_SWEEP"; default: return ramp.StartsWith("loop", StringComparison.Ordinal) ? "KIND_RAMP" : "KIND_LOOP"; }
        }

        /// <summary>Which of the two roads lies on top, or in a tunnel (see Layers), or 0 for what is usual. As with the sizes of one ramp the next interchange begins without it.</summary>
        public int layers { get; private set; }
        /// <summary>The same as the solver takes it where the whole interchange is raised or lowered.</summary>
        public int Layer => Layers.With(layers, elevation);
        /// <summary>The type whose roads were put in another order: it stays, also with the tile that takes the best one.</summary>
        private string m_OrderType;
        public void Order(int to, string planType) { layers = to; m_Swapped = null; m_OrderType = to == 0 ? null : planType; if (to != 0) Free(kOver); if (Joins == "end") foreach (string own in Owned(Stack.kLevel)) { m_Own.Remove(own); m_Held?.Remove(own); } }
        /// <summary>
        /// Puts one ramp on a level (see Stack.kLevel). It belongs to the interchange that is being shaped, like the sizes of one ramp. Where the second highway
        /// ends, its ramps are what crosses the first one, so another order of the two takes the levels away again.
        /// </summary>
        public void Lift(string ramp, int to, string planType) { m_Own[ramp] = to; string name = ramp.Substring(ramp.IndexOf('@') + 1); m_LevelOrder = string.Join(" ", new[] { name }.Concat(Order().Where(x => x != name))); if (layers == 0) m_OrderType = planType; }
        /// <summary>The ramps whose arrows were pressed, the last one first: where two of them can't both have their level, that one has it and the other gives way there (Site.levelOrder).</summary>
        private string m_LevelOrder;
        private IEnumerable<string> Order() => (m_LevelOrder ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Where(x => m_Own.ContainsKey(Stack.kLevel + "@" + x));
        /// <summary>Puts one road end on a height above the ground, see EndHeight. Nothing else moves for it.</summary>
        public void Raise(string end, double height, Drawn plan) { Hold(plan, true, true); m_Own[end] = height; EndsStay(plan, Settings.kStub + end.Substring(end.IndexOf('@'))); }
        /// <summary>The level that a ramp was put on, for the arrows of a plan. One that gave way in it counts from where it lies, unless its arrow was the last one.</summary>
        public int? Lifted(string ramp, Drawn plan) => plan.gave.Contains(ramp) && Stack.kLevel + "@" + Order().FirstOrDefault() != ramp ? null : Lifted(ramp);
        public int? Lifted(string ramp) => m_Own.TryGetValue(ramp, out double v) ? (int)v : (int?)null;
        /// <summary>Whether a plan has every ramp on the level that it was put on. One that crosses nothing any more has none, and one that gave way to a later one counts as well.</summary>
        public bool Lifts(Drawn plan) => !Owned(Stack.kLevel).Any() || plan != null && Owned(Stack.kLevel).All(k => !plan.levels.TryGetValue(k, out var l) || l[0] == (int)m_Own[k] || plan.gave.Contains(k));
        /// <summary>Holds a ramp so many metres aside of where it would run (see Pull), and everything else as the plan has it. It belongs to the interchange that is being shaped.</summary>
        public void PullRamp(Drawn plan, string ramp, double at, double aside)
        {
            Hold(plan, true, true); string name = "@" + ramp.Replace(' ', '_'); if (Math.Abs(aside) < 1) { m_Own.Remove(Pull.kAt + name); m_Own.Remove(Pull.kAside + name); return; }
            m_Own[Pull.kAt + name] = Math.Round(Math.Max(Pull.kFirst, Math.Min(Pull.kLast, at)), 4); m_Own[Pull.kAside + name] = Math.Round(Math.Max(-Pull.kMost, Math.Min(Pull.kMost, aside)), 1);
        }
        /// <summary>Moves a ramp as a whole, so many metres to the right and ahead of where it would run, both seen from its middle. Where it is pulled it stays pulled.</summary>
        public void MoveRamp(Drawn plan, string ramp, double aside, double ahead)
        {
            Hold(plan, true, true); if (Math.Abs(aside) < 1 && Math.Abs(ahead) < 1) { m_Own.Remove(Solver.One(Pull.kMoveAside, ramp)); m_Own.Remove(Solver.One(Pull.kMoveAhead, ramp)); return; }
            m_Own[Solver.One(Pull.kMoveAside, ramp)] = Math.Round(Math.Max(-Pull.kMost, Math.Min(Pull.kMost, aside)), 1); m_Own[Solver.One(Pull.kMoveAhead, ramp)] = Math.Round(Math.Max(-Pull.kMost, Math.Min(Pull.kMost, ahead)), 1);
        }
        /// <summary>
        /// The player has taken a ramp and gone that way with it. plan: how it was then. from: where on the ramp it was taken. A ramp that is held already goes along by as much, wherever it was taken.
        /// Brought back close to where it would run by itself, it does that again. All of its kind bend alike and what was different between them stays, unless it is alone: that is Shift (owner, 27 December 2026).
        /// </summary>
        public void TakeRamp(Drawn plan, string ramp, V from, V by, bool alone)
        {
            double? near; double at; bool held = plan.pulls.TryGetValue(ramp, out var p) && Math.Abs(p.came) > 0.5; if (held) { near = p.at; from = p.place; } else { plan.Through(ramp, from, left, null, out at, out _); near = at; }
            plan.Through(ramp, from + by, left, near, out at, out double aside); if (p != null && Math.Abs(aside) < kBack) aside = 0; PullRamp(plan, ramp, at, aside); m_Single = alone ? ramp : null; if (alone) return;
            double more = aside - (held ? p.aside : 0);
            foreach (var x in Alike.Of(plan, ramp))
            {
                bool was = plan.pulls.TryGetValue(x.ramp, out var q) && Math.Abs(q.aside) >= 1; bool same = !was || held && Math.Abs(q.at - x.At(p.at)) < 0.02;
                PullRamp(plan, x.ramp, same ? x.At(at) : q.at, (was ? q.aside : 0) + x.Aside(more));
            }
            Spare(plan, ramp); // only now, because holding the plan forgets it
        }
        /// <summary>All of a ramp goes that way. No gesture does this now: Shift had it until 27 December 2026.</summary>
        public void TakeWhole(Drawn plan, string ramp, V by) { plan.Along(ramp, by, left, out double right, out double ahead); if (plan.pulls.ContainsKey(ramp) && new V(right, ahead).Length < kBack) right = ahead = 0; MoveRamp(plan, ramp, right, ahead); }
        private const double kBack = 4;
        /// <summary>The ramp runs again as if it had never been pulled or moved.</summary>
        public void LetRampGo(string ramp) { foreach (string what in new[] { Pull.kAt, Pull.kAside, Pull.kMoveAside, Pull.kMoveAhead }) m_Own.Remove(Solver.One(what, ramp)); }
        /// <summary>The setting of one type that says the same.</summary>
        private const string kOver = "road_over";
        /// <summary>The ramps that have this size for themselves. They keep it when the size of all is set.</summary>
        public List<string> Owned(string name) => m_Own.Keys.Where(k => k.StartsWith(name + "@", StringComparison.Ordinal) || name == "outer_radius" && k.StartsWith(Settings.kOuter, StringComparison.Ordinal)).ToList();
        /// <summary>How steep the sides of a ditch are, in degrees.</summary>
        public double Sides => Fixed(Ditch.kSides, out double v) ? v : Ditch.kUsual;
        public void LetGo() { Firm(); Together(); m_BackTurns = null; m_Here = null; m_Held = null; m_Swapped = null; m_HeldType = null; }

        // ---- sizes that give way ----

        /// <summary>How far the held sizes may change, as a part of themselves, one step after the other. With 1 they may go anywhere.</summary>
        private static readonly double[] s_Parts = { 0.2, 0.5, 1 }, s_Quick = { 0.5, 1, 0.5, 1 };
        /// <summary>For quick pulls: in so many steps first only one size alone gives way. That is answered in hundredths of a second, and mostly it is enough. A search through all of them takes up to a second.</summary>
        private const int kAlone = 2;
        /// <summary>For a ramp that is pulled alone the others may go only this part of the usual way.</summary>
        private double Room => Single ? Calm.s_Room.value / 100 : 1;
        private static double[] Parts => Calm.Quick ? s_Quick : s_Parts;
        /// <summary>The next question is such a one.</summary>
        private bool m_First;
        /// <summary>The last question was for a change that is not over yet.</summary>
        private bool m_Moving;
        private int m_Step;
        private double m_Part;
        /// <summary>The sizes as they were held before they gave way, or null.</summary>
        private Dictionary<string, double> m_Firm;
        private string[] m_FirmSwapped;
        /// <summary>The first step that found a plan, though one with steep slopes, or -1.</summary>
        private int m_Fits = -1;
        /// <summary>The plan that is held has steep slopes itself, so another one with them is no worse.</summary>
        private bool m_Steep;
        /// <summary>
        /// A pull is over. Shapes with steeper slopes than usual are taken now as they were on the way: gentler ones would take other sizes, and right turns would jump by hundreds of metres to a place that nobody chose.
        /// </summary>
        public void Stays() { m_Steep = true; }
        /// <summary>Whether the last question had the right turns that are shown, and whether they are laid anew because nothing fitted with them.</summary>
        private bool m_Went, m_Free;
        /// <summary>A road's end is pulled around. A size that gives way then isn't brought back towards its value before the road lies still.</summary>
        private bool m_Swung;
        /// <summary>
        /// All sizes were let go to be looked for anew, by a reset or for another size of the whole. Then the shape that is shown says nothing about the next one: with its right turns a reset Turbine came out half as
        /// large again as it was before, and the search took twice as long.
        /// </summary>
        private bool m_Anew;
        private void Firm() { m_Free = m_First = m_Anew = m_Fresh = m_Freed = false; m_Step = 0; m_Part = 0; m_Grown = 0; m_Small = null; m_High = 0; m_Firm = null; m_FirmSwapped = null; m_Fits = -1; }
        /// <summary>While sizes give way, nobody needs to see what comes nearest to a try on the way.</summary>
        private bool Giving => m_Firm != null;
        /// <summary>Sizes are held that have not tried to give way yet.</summary>
        public bool CanGive => m_Step >= 0 && (m_Held != null || m_Firm != null);
        /// <summary>
        /// The last change was a pull of one ramp alone, with Shift. While that ramp has room no other one moves, also where it only fits with steeper slopes than usual. Where it has none, first the right turns beside it are laid anew, and then other sizes give way as after any other change (owner, 27 December 2026: "Other ramps make room").
        /// </summary>
        public bool Single => m_Single != null;
        /// <summary>The last change was a pull of outer ramps inward. Those stop at their limit too: with other sizes the whole interchange would grow or collapse.</summary>
        private bool Inward => Calm.s_Like == Calm.Like.Now && m_Held != null && m_Held.Keys.Any(x => x.StartsWith(Settings.kOuterMost + "@", StringComparison.Ordinal));
        /// <summary>When nothing fits now, the right turns are laid anew first, before any other size gives way.</summary>
        public bool TurnsFirst => m_Went && !SingleTurn;
        private bool SingleTurn => Single && (m_Single.StartsWith("outer_", StringComparison.Ordinal) || m_Single.StartsWith("right", StringComparison.Ordinal) || m_Single.IndexOf("@right", StringComparison.Ordinal) >= 0);
        /// <summary>The ramp that was pulled, or its size, or null.</summary>
        private string m_Single;
        /// <summary>The setting that was changed last, and the sizes before the others gave way for it: while the same one moves on they go back as soon as they can.</summary>
        private string m_By;
        /// <summary>What the tool calls a click at a level arrow.</summary>
        internal const string kArrow = "arrow";
        /// <summary>The change is a click at an arrow. Then two steps of Again are left out. After a pull they stay: there that saved no time, and pulls feel right to the owner as they are.</summary>
        private bool Clicked => Calm.Quick && m_By == kArrow && !m_Moving;
        private Dictionary<string, double> m_Rest;
        private string[] m_RestSwapped;
        /// <summary>The right turns that belong to those sizes, as text. With the ones of the shape that had given way, the player's own came back with far too wide right turns (29 December 2026). m_BackTurns: for as long as they are asked for.</summary>
        private string m_RestTurns, m_FirmTurns, m_SeenTurns, m_BackTurns;
        /// <summary>For the last change other sizes had to give way.</summary>
        public bool Gave => m_Rest != null;
        /// <summary>Before each change, with the plan held: name says what is changed.</summary>
        public void By(string name)
        {
            m_Single = null; m_Kin = null; m_LanesWas = null; if (m_KinFor != "set " + name) m_KinFor = null;
            if (name == m_By && m_Rest != null && m_Held != null) { m_Held = new Dictionary<string, double>(m_Rest); m_Swapped = m_RestSwapped; m_BackTurns = m_RestTurns; } else { m_Rest = null; m_BackTurns = null; } m_By = name;
        }

        /// <summary>
        /// After an answer with held sizes: whether to ask again, because these let go now. When nothing fits with them, or a road only with steeper slopes than usual,
        /// they give way step by step, only as much as needed: the solver stays as near to them as it can. What the player has set stays, and with slopes set by the player a steep road is
        /// what was asked for. When nothing helps, all is as it was at the end. plan: the best one, or null. said: why there is none. late: the time for this change is used up, so no further step is tried.
        /// </summary>
        public bool Again(Drawn plan, string said, bool late = false)
        {
            m_Grew = Learnt = false;
            if (m_Step < 0 || m_Held == null && m_Firm == null || Calm.s_Like == Calm.Like.First) return false; // 0.1.0 had no sizes that give way
            if (Outdone(plan))
            {
                // What was shown on the way had moved the others along, and from there the search finds only more of that. So once more from how all lay before.
                if (!late && m_Firm != null && m_Held != m_Firm) { m_Held = m_Firm; m_Swapped = m_FirmSwapped; m_First = false; m_Step = 0; m_Part = 0; m_Fits = -1; return true; }
                plan = null;
            }
            if (plan != null ? Learnt = Learn(plan) : Unlearn(said, late: late)) return true;
            if (plan == null && m_Firm == null && Grow(said)) return true; // before anything else is laid anew, because after letting go there is time for only one or two searches
            // First without the right turns that go along: then those are laid anew, also with other radii, before any other size gives way for them.
            if (plan == null && TurnsFirst) { m_Went = false; m_Free = true; return true; }
            if (Single && plan == null && Calm.s_Room.value <= 0) return false;
            if (plan == null && Inward && m_Grows != 1 && GoAlong(m_Grows)) return true;
            if (Inward || Single && plan != null && m_Firm == null) return false;
            if (plan == null && m_Firm == null && MoveOut(said)) return true;
            // Steep from the last step, it would only be asked for once more, and the answer would be the same.
            bool latest = Clicked && m_Fits < 0 && m_Step == Parts.Length;
            if (plan != null && (!plan.steeper || m_Steep || latest || m_Step > Parts.Length || Caution.s_Slopes.Any(n => Fixed(n, out _)))) { if (m_Firm != null) { m_Rest = m_Firm; m_RestSwapped = m_FirmSwapped; m_RestTurns = m_FirmTurns; Hold(plan, false, true); } return false; }
            if (plan != null && m_Fits < 0) m_Fits = m_Step; // steep, but better than nothing
            if (m_Firm == null)
            {
                if (plan == null && m_Small != null) m_Held = m_Small;
                m_Firm = m_Held; m_FirmSwapped = m_Swapped; m_FirmTurns = m_SeenTurns;
                // First as it is shown now. Mostly that takes the change as well, and then nothing else moves. Otherwise the sizes give way from there.
                if (m_Seen != null && m_Seen.Any(x => m_Firm.TryGetValue(x.Key, out double was) && Math.Abs(was - x.Value) > 0.05 && !(m_Spaced && x.Key == kSpace)))
                {
                    m_Held = m_Firm.ToDictionary(x => x.Key, x => m_Seen.TryGetValue(x.Key, out double now) && !(m_Spaced && x.Key == kSpace) ? now : x.Value); m_Swapped = m_SeenSwapped; return true;
                }
            }
            if (Calm.Quick && m_Step == 0 && !m_Moving) m_Step = 1; // once it is let go, only time counts: the second step finds all that the first one does
            if (Clicked && m_Step == kAlone) m_Step++; // all at once, half as far: where that fits the next step finds it too
            if (late && m_Step < Parts.Length) m_Step = Parts.Length; // the best step so far, or as it was
            // It lies on the land with no size near its own: a little more room rarely helps, and each try took up to 2 s. So at once with all the room there is, in which what a smaller step would find lies as well.
            if (plan == null && said != null && (said.StartsWith(Planner.kInAir, StringComparison.Ordinal) || said.StartsWith(Planner.kOnWalls, StringComparison.Ordinal)) && m_Step < Parts.Length - 1) m_Step = Parts.Length - 1;
            if (m_Step < Parts.Length) { m_First = Calm.Quick && m_Step < kAlone; m_Part = Parts[m_Step++] * Room; if (m_Part >= 1 && !m_First) m_Swapped = null; return true; }
            if (m_Fits > 0 && m_Step == Parts.Length) { m_Step++; m_First = Calm.Quick && m_Fits <= kAlone; m_Part = Parts[Math.Min(m_Fits, Parts.Length) - 1] * Room; m_Swapped = m_Part >= 1 && !m_First ? null : m_FirmSwapped; return true; }
            m_Held = m_Firm; m_Swapped = m_FirmSwapped; Firm(); m_Step = -1; return true;
        }

        /// <summary>A held size as the question has it: the number, or from where to where it may go, with the number to stay near to in the middle.</summary>
        private JToken Give(string name, double value)
        {
            var k = m_Part <= 0 || name.IndexOf('@') >= 0 ? null : Solver.Find(type?.name ?? m_HeldType)?.At(between).knobs.FirstOrDefault(x => x.name == name); if (k == null) return value;
            // A spiral with other legs or lanes often needs a wider circle or another height: with one leg it has less way to come down, and many pass over each other.
            bool spiral = k.preset && !k.hard && !k.silent && Joins == Spiral.kJoins; if ((k.whole || k.preset) && (m_Part < 1 || k.preset && !spiral)) return value;
            if (m_Part >= 1) return new JArray(Math.Min(value, k.least), value, Math.Max(value, k.to)); double by = m_Part * Math.Max(Math.Abs(value), (k.to - k.from) / 4); return new JArray(Math.Max(Math.Min(value, k.least), value - by), value, Math.Min(Math.Max(value, k.to), value + by));
        }

        public bool Held(string name, out double value) { value = 0; return m_Held != null && m_Held.TryGetValue(name, out value); }

        // ---- spokes ----

        /// <summary>How many roads meet, for a type that takes other numbers than four.</summary>
        public const int kUsualSpokes = 4, kMostSpokes = 6;
        /// <summary>Two neighbours can be turned to so many degrees from each other.</summary>
        private const double kApart = 30;
        private int m_Spokes = kUsualSpokes;
        public int spokes { get => Math.Max(LeastSpokes, m_Spokes); set { m_Spokes = Math.Max(LeastSpokes, Math.Min(kMostSpokes, value)); m_Turns = null; } }
        /// <summary>With both highways running through there are four already.</summary>
        public int LeastSpokes => type != null && type.spokes > 0 && type.name.EndsWith("three levels", StringComparison.Ordinal) ? 4 : 3;
        /// <summary>By how much each spoke was turned from its usual direction, or null.</summary>
        private double[] m_Turns;
        /// <summary>Whether this place gets as many legs as were chosen: on free land, and beside a highway that is there where one runs through. Elsewhere the roads that are there say it. Four of them are the usual crossing, with its own settings.</summary>
        public bool Many(Aim aim) => TakesSpokes(aim) && spokes != kUsualSpokes;
        public bool TakesSpokes(Aim aim) => type != null && type.spokes > 0 && (aim == null || aim.star == null && (aim.Free || type.joins == "road" && aim.Plain)) && !((type.joins == "road" ? through != Through.Highway : one != null) && (aim == null || aim.Free)); // more legs than four need a road for each direction

        /// <summary>The legs, clockwise from the first highway: in degrees from it, and whether each is a normal road.</summary>
        public List<KeyValuePair<double, bool>> Spokes()
        {
            var r = new List<KeyValuePair<double, bool>>(); int n = spokes; Action<bool, double[]> add = (road, at) => { foreach (double x in at) r.Add(new KeyValuePair<double, bool>(x, road)); };
            if (type.joins == "road") { add(false, new double[] { 0, 180 }); add(true, n == 3 ? new double[] { 90 } : n == 4 ? new double[] { 90, 270 } : n == 5 ? new double[] { 60, 120, 270 } : new double[] { 60, 120, 240, 300 }); }
            else if (LeastSpokes == 4) { add(false, new double[] { 0, 180, 90, 270 }); add(true, n == 4 ? new double[0] : n == 5 ? new double[] { 45 } : new double[] { 45, 225 }); }
            else add(false, Enumerable.Range(0, n).Select(i => 360.0 * i / n).ToArray());
            r.Sort((x, y) => x.Key.CompareTo(y.Key)); if (m_Turns != null && m_Turns.Length == r.Count) r = r.Select((x, i) => new KeyValuePair<double, bool>(x.Key + m_Turns[i], x.Value)).ToList(); return r;
        }

        /// <summary>One of the two roads swings by so many degrees, clockwise, from how it lay, as far as the type allows. The other one stays.</summary>
        public void Swing(bool second, double rotationWas, double angleWas, double by)
        {
            m_Swung = true; angle = Math.Round(Math.Max(LeastAngle, Math.Min(MostAngle, second ? angleWas + by : angleWas - by)), 1); rotation = second ? rotationWas : Turn(rotationWas + angleWas - angle);
        }

        /// <summary>The number of the spoke that lies nearest to a direction, in degrees from the first highway.</summary>
        public int SpokeAt(double at) { var l = Spokes(); return Enumerable.Range(0, l.Count).OrderBy(i => Apart(l[i].Key, at)).First(); }
        private static double Apart(double x, double y) { double d = Turn(x - y); return Math.Min(d, 360 - d); }
        public double SpokeTurn(int number) => m_Turns != null && number < m_Turns.Length ? m_Turns[number] : 0;
        /// <summary>Turns one spoke from its usual direction, as far as its neighbours leave room.</summary>
        public void TurnSpoke(int number, double to)
        {
            var now = Spokes(); if (m_Turns == null || m_Turns.Length != now.Count) m_Turns = new double[now.Count]; double usual = now[number].Key - m_Turns[number], before = now[(number + now.Count - 1) % now.Count].Key - (number == 0 ? 360 : 0), after = now[(number + 1) % now.Count].Key + (number == now.Count - 1 ? 360 : 0);
            m_Turns[number] = Math.Round(Math.Max(before + kApart, Math.Min(after - kApart, usual + to)) - usual, 1);
        }

        /// <summary>The least angle between two legs of what is asked for: a type whose size depends on it has other ends for its sizes then.</summary>
        public double between = 90;
        /// <summary>The type with the sizes that suit this place.</summary>
        public Recipe Shape => type?.At(between);
        public double Between(Aim aim)
        {
            if (aim?.star != null) return aim.between; if (type == null || !Many(aim)) return 90; var l = Spokes(); return Enumerable.Range(0, l.Count).Min(i => Turn(l[(i + 1) % l.Count].Key - l[i].Key));
        }

        public string Joins => type?.joins ?? "cross";
        public static double Turn(double degrees) { degrees %= 360; return degrees < 0 ? degrees + 360 : degrees; }

        /// <summary>Whether the city drives on the left.</summary>
        public bool left;
        /// <summary>The solver counts the angle of a highway that ends from the way in, and sees a city that drives on the left in a mirror (see Place.Angle).</summary>
        private bool Turned => (Joins == "end") != left != flip;
        /// <summary>The angles at which the type works, clockwise from the first highway to the second.</summary>
        public double LeastAngle => type == null ? 60 : Runs ? type.through[0] : Math.Max(90 - Aslant, Turned ? 180 - type.most : type.least);
        public double MostAngle => type == null ? 120 : Runs ? type.through[1] : Math.Min(90 + Aslant, Turned ? 180 - type.least : type.most);
        /// <summary>A fork at a highway that is there: that one runs through, so the new one can leave it at other angles than between two arms, and begins on a slant.</summary>
        private bool Runs => m_Runs && type?.through != null;
        private bool m_Runs;
        private const double kBranch = 50;
        private void Branches(Aim aim)
        {
            if (type?.through == null || m_Runs == !aim.TakesArms) return; m_Runs = !aim.TakesArms; angle = m_Runs ? kBranch : Math.Max(LeastAngle, Math.Min(MostAngle, 90));
        }
        /// <summary>How far the third highway of a Y may lie from the middle between the other two: not so far that it comes close to one of them.</summary>
        private double Aslant { get { var k = type.knobs.FirstOrDefault(x => x.name == RampSolver.Ends.kArms); if (k == null) return 90; if (!Fixed(k.name, out double arms) && !Held(k.name, out arms)) arms = k.usual; return arms / 2 - 10; } }

        /// <summary>The sharpest bends offered. With 2, a radius of 500 m, a road already turns by more than a right angle inside the interchange. Flyovers and the ring of a Pinavia need wider ones.</summary>
        private static readonly Dictionary<string, double> s_Bends = new Dictionary<string, double> { { "Pinavia", 1 }, { "Evenly split Y", 0.4 }, { "Narrow Y", 0.4 }, { "Fork", 0.4 }, { "Stack", 1.4 }, { "Cloverstack", 1.4 }, { "Three flyovers and a loop", 1.4 } };
        public double MostBend => type != null && s_Bends.TryGetValue(type.name, out double most) ? most : 2;
        /// <summary>Sets one of the two bends. Nearly straight counts as straight, so that the slider finds its middle.</summary>
        public void Bend(bool second, double to) { Bend(second, false, to); Bend(second, true, to); }
        /// <summary>Bends one side of a road alone.</summary>
        public void Bend(bool second, bool behind, double to)
        {
            to = double.IsNaN(to) || Math.Abs(to) < 0.1 ? 0 : Math.Round(Math.Max(-MostBend, Math.Min(MostBend, to)), 2); Along(second, behind, BendOf(second, behind), to); m_Bends[(second ? 1 : 0) + (behind ? 2 : 0)] = to;
        }

        /// <summary>rural: with the tile of a small highway, which a new one begins as. The next tile takes only what the player has picked on the slider.</summary>
        public void Pick(Recipe recipe, bool rural = false)
        {
            if (rural) { avenue = false; if (!this.rural) SetRural(true); } else if (this.rural) { this.rural = false; if (one == kOne) one = null; }
            LetGo(); ForgetOwn(); ForgetLanes(); m_Turns = null; flip = false; m_Runs = false; type = recipe; m_Square = Preset.Start(type?.name); if (type != null) foreach (var k in type.knobs.Where(k => k.preset)) Free(k.name); // a tile always begins as what its picture shows
            variant = 1; angle = Math.Max(LeastAngle, Math.Min(MostAngle, angle)); foreach (bool second in new[] { false, true }) foreach (bool behind in new[] { false, true }) Bend(second, behind, BendOf(second, behind));
        }

        /// <summary>
        /// Shapes the interchange as one of the squares: all sizes of the type start anew, also those that were locked or belong to one ramp, and only what makes the square is set. Lanes, angle, curves, the general
        /// settings, the mirror image and the road ends stay. The square can belong to the other tile of the same interchange, and then the type is that one.
        /// </summary>
        public void Take(Preset to)
        {
            var ends = m_Own.Where(x => IsEnd(x.Key)).ToList(); LetGo(); ForgetOwn(); foreach (var x in ends) m_Own[x.Key] = x.Value;
            if (type?.name != to.type) type = Solver.Recipes.First(r => r.name == to.type);
            m_Sizes.Remove(type.name); m_Relock |= Across != null; Across = null; variant = 1; foreach (var x in to.sizes) Fix(x.Key, x.Value); angle = Math.Max(LeastAngle, Math.Min(MostAngle, angle)); m_Square = to;
        }
        /// <summary>The square that was clicked last, or null. Its shape stays while the interchange follows the pointer over other land (owner, 27 December 2026), until the player shapes it otherwise.</summary>
        private Preset m_Square;
        /// <summary>
        /// A size that is still as the clicked square brought it. The player chose a look, not this number, so when nothing fits after a change it gives way as others do. Otherwise a flyover of the Stack through the
        /// middle could not be pulled at all, because its straights and its swing are both at their end there.
        /// </summary>
        private bool Lent(string name, double value) => m_Square != null && !IsMixed && type?.name == m_Square.type && m_Square.sizes.TryGetValue(name, out double v) && Math.Abs(v - value) < 1e-6;
        /// <summary>Such a size that has given way in this plan is no longer what is asked for.</summary>
        private void Return(Drawn plan)
        {
            if (m_Square == null || type?.name != plan.type || !m_Sizes.TryGetValue(type.name, out var l)) return;
            foreach (var x in m_Square.sizes) if (l.TryGetValue(x.Key, out double set) && Lent(x.Key, set) && plan.used.TryGetValue(x.Key, out double now) && Math.Abs(now - set) > 0.05) l.Remove(x.Key);
        }
        /// <summary>The general settings of the square that was clicked last (see Preset.rules), or null.</summary>
        private IReadOnlyDictionary<string, double> Rules => m_Square != null && !IsMixed && type?.name == m_Square.type ? m_Square.rules : null;
        /// <summary>What a general setting is while the player hasn't set it: that of the square, or the usual one.</summary>
        public double Unset(Row row) => Rules != null && Rules.TryGetValue(row.name, out double v) ? v : row.usual;
        /// <summary>The sizes come from a square: none are held from a plan, and what makes the square is still set. Others may be set beside it.</summary>
        private bool Shapes => m_Square != null && m_Held == null && m_Firm == null && !IsMixed && type?.name == m_Square.type && Across == null && m_Own.Keys.All(IsEnd) && (m_Square.sizes.Count == 0 || m_Sizes.TryGetValue(type.name, out var l) && m_Square.sizes.All(x => l.TryGetValue(x.Key, out double v) && Math.Abs(v - x.Value) < 1e-6));
        /// <summary>
        /// The question for the shape on the icon of the square that was clicked: the same interchange alone on open, level land. The plan for this place stays as near to it as the land lets it, see Planner.Start.
        /// Null when no square was clicked, and at a junction of many roads, which has no such shape.
        /// </summary>
        public Preset.Shape Like(Aim aim)
        {
            if (!Shapes || aim == null || aim.star != null || Many(aim)) return null; var q = aim.Open(Ask(aim, 8), this); var s = (JObject)q["settings"]; s["variant"] = variant; foreach (string own in m_Own.Keys) s.Remove(own);
            if (!aim.TakesArms && type != null && type.knobs.Any(k => k.name == RampSolver.Ends.kArms)) s[RampSolver.Ends.kArms] = 180; // the highway that is there goes straight on, so a Y is a T here and gets the curves of a small T
            var start = m_Square.Starts ? m_Square : null; if (start != null) s.Remove(Settings.kTight); // tight bends are for where the player asks for less, or nothing else fits
            // The search for the smallest takes half a second that the player waits for. With other lanes or limits, or a crossing that is hardly slanted, what is near to the icon is as small or nearly (measured with all types: at most 8 % larger).
            // Where a highway ends a few degrees count already: 464 instead of 392 m for a Trumpet at 83 degrees.
            double slanted = type?.joins == "highway_ends" ? 0.5 : 8;
            return new Preset.Shape { question = q.ToString(Newtonsoft.Json.Formatting.None), icon = m_Square.shape, start = start, search = start != null && (Aim.Slant(aim, this) > slanted || gap != null || !aim.Free || avenueLanes != kUsualRoad || roadLanes != kUsualRoad || through != Through.Highway || type != null && m_Sizes.TryGetValue(type.name, out var set) && set.Count > 0) };
        }
        /// <summary>For the best type: how each type begins, by its name. Null when a type is picked, or a size of the whole.</summary>
        public Dictionary<string, Preset.Shape> LikeAll(Aim aim)
        {
            if (type != null || Across != null || m_Held != null || m_Firm != null || aim == null || aim.star != null) return null; var r = new Dictionary<string, Preset.Shape>(); var back = Note();
            try { foreach (var x in Solver.Types(Question.Word(aim.Joins(this)), null)) { type = x; m_Sizes.Remove(x.name); m_Across.Remove(x.name); m_Square = Preset.Start(x.name); var like = Like(aim); if (like != null) r[x.name] = like; } } finally { back(); }
            return r;
        }

        // ---- the lock on the size ----

        /// <summary>The locked size is what came out of the other settings, not a number that was asked for: by type.</summary>
        private Dictionary<string, double> m_Came = new Dictionary<string, double>();
        private bool Came => Across is double a && m_Came.TryGetValue(type?.name ?? "", out double v) && v == a;
        /// <summary>A square was clicked while the size was locked. The lock stays, and holds what the square brings.</summary>
        private bool m_Relock;
        /// <summary>The size is locked, or will be as soon as there is a shape.</summary>
        public bool Locks => Across != null || m_Relock;
        /// <summary>
        /// Locks the size as a plan has it. While it is locked the whole shape stays wherever it goes (owner, 29 December 2026: "A lock on the size really locks it to that size UNLESS the user made input that would require the size to shift").
        /// </summary>
        public void Lock(Drawn plan)
        {
            string of = type?.name ?? ""; bool came = Across == null || Came; m_Across[of] = plan.across; if (came) m_Came[of] = plan.across; else m_Came.Remove(of); m_Relock = false;
        }
        /// <summary>A shape stands after a change. With a lock on the size, that one counts from now on: what was changed needed another size. Not for a number that was asked for and has no room.</summary>
        public void Stands(Drawn plan, string by) { if (m_Relock || Across != null && by != Settings.kSize && !Lines(by)) Lock(plan); }
        /// <summary>Such a change only lines the interchange up: it was turned or raised, or the end of a road was pulled or joined. With a lock on the size nothing gives way for that.</summary>
        public static bool Lines(string by) => by == kEnd || by == "turn" || by == "rotation" || by == "elevation";
        internal const string kEnd = "end";
        /// <summary>All that shapes the interchange, as text: not where and how it lies.</summary>
        public string Shaped() => string.Join("\n", s_Fields.Where(f => !s_Own.Contains(f.Name) && !s_Lies.Contains(f.Name)).Select(f => f.Name + " " + Text(f.GetValue(this))));
        private static readonly HashSet<string> s_Lies = new HashSet<string> { nameof(rotation), nameof(elevation), nameof(snapRoads), nameof(snapEnds), nameof(tidy), nameof(realistic), nameof(auto) };
        /// <summary>The question for the same shape at another place. first: also with the bridges as they are there; without, the land may ask for others.</summary>
        public JObject AskKept(Aim aim, Drawn plan, double seconds, bool first)
        {
            var q = AskAs(aim, plan); q.Remove("road_ends"); if (!first) q.Remove("swapped"); q["seconds"] = seconds; q["nearest"] = !first; ((JObject)q["settings"]).Remove(Settings.kSize); if (q["cutting"] != null) { q.Remove("cutting"); ((JObject)q["settings"]).Remove("layers"); } return q; // at another place the street may lie on top again
        }
        /// <summary>The player has said which of the two roads of a Single point goes over the other, or how the two lie.</summary>
        public bool SaysOver => layers != 0 || m_Own.ContainsKey("road_over") || type != null && m_Sizes.TryGetValue(type.name, out var set) && set.ContainsKey("road_over");
        /// <summary>The same as if that square were clicked now. Nothing changes.</summary>
        public Preset.Shape Like(Preset square, Aim aim) { var back = Note(); try { Take(square); return Like(aim); } finally { back(); } }
        /// <summary>The interchange is shaped as this square and nothing of its shape is set beside that.</summary>
        public bool Is(Preset p) => !IsMixed && type?.name == p.type && layers == 0 && (Across == null || Came) && m_Own.Keys.All(IsEnd) && p.rules.All(x => !m_General.TryGetValue(x.Key, out double set) || Math.Abs(set - x.Value) < 1e-6) && (m_Sizes.TryGetValue(type.name, out var l) ? l.Count == p.sizes.Count && p.sizes.All(x => l.TryGetValue(x.Key, out double v) && Math.Abs(v - x.Value) < 1e-6) : p.sizes.Count == 0);
        /// <summary>A size of one road end, not of the interchange.</summary>
        internal static bool IsEnd(string own) { int at = own.IndexOf('@'); string name = at < 0 ? own : own.Substring(0, at); return name == Settings.kStub || name == EndHeight.kSet || name == Lookout.kSet || s_Legged.Contains(name); }

        private Dictionary<string, double> Of(string name)
        {
            if (Sheet.IsGeneral(name)) return m_General;
            if (type == null || !type.knobs.Any(k => k.name == name)) return null;
            if (!m_Sizes.TryGetValue(type.name, out var l)) m_Sizes[type.name] = l = new Dictionary<string, double>();
            return l;
        }

        /// <summary>What the player has locked this setting to, or null.</summary>
        public double? Locked(string name) => Fixed(name, out double v) ? v : (double?)null;
        public bool Fixed(string name, out double value) { if (name.IndexOf('@') > 0 || name == Settings.kOuter) return m_Own.TryGetValue(name, out value); var l = Of(name); value = 0; return l != null && l.TryGetValue(name, out value); }
        /// <summary>Sizes that are dragged go in steps of this, finer than those of the sliders.</summary>
        public const double kFine = 0.1;
        /// <summary>Fixes a setting. step: finer or coarser than usual. False when the type has none with this name.</summary>
        public bool Fix(string name, double value, double step = 0)
        {
            int one = name.IndexOf('@'); var row = Sheet.Find(Shape, one < 0 ? name : name.Substring(0, one)); if (row == null || double.IsNaN(value) || double.IsInfinity(value)) return false;
            m_Pulled.Remove(name); if (step <= 0) step = row.step; value = Math.Round(Math.Round(Math.Max(row.Pulled, Math.Min(row.most, value)) / step) * step, 3); if (one >= 0 || name == Settings.kOuter) { m_Own[name] = value; return true; }
            if (name == kOver) Order(0, null); Of(name)[name] = value; if (name == RampSolver.Ends.kArms) angle = Math.Max(LeastAngle, Math.Min(MostAngle, angle)); return true;
        }
        /// <summary>
        /// A setting that is changed in the panel. Where some have a size of their own these go by as much as all others, as when all are pulled on the map (see Drag): what was changed alone stays different by as much
        /// (owner, 27 December 2026). A road end that is joined to another road stays there. step: as in Fix. shown: the plan the change begins from, or null. ended: it stops before the value, because one of those can go no further.
        /// </summary>
        public bool Slide(string name, double value, Drawn shown, out bool ended, double step = 0)
        {
            if (!Slides(name, value, shown, step, out ended)) return false; if (m_KinFor == "set " + name && Fixed(name, out double now)) Keeps(name, now, m_UsedWas); return true;
        }
        private bool Slides(string name, double value, Drawn shown, double step, out bool ended)
        {
            ended = false; bool first = m_KinFor != "set " + name; if (shown != null && !shown.Broken) Along("set " + name, name, shown); var row = Sheet.Find(Shape, name); if (row == null || row.toggle || name.IndexOf('@') >= 0 || double.IsNaN(value)) return Fix(name, value, step);
            var own = m_Own.Where(x => x.Key.StartsWith(name + "@", StringComparison.Ordinal) && !m_Own.ContainsKey(x.Key.Replace(name + "@", Settings.kLedFrom + "@")) && !(shown != null && shown.snapped.Any(e => e.own == x.Key))).ToList();
            double was = 0; if (own.Count == 0 || !Fixed(name, out was) && !Held(name, out was) && !(shown != null && shown.used.TryGetValue(name, out was))) return Fix(name, value, step);
            // From how they lie in the plan where this slider was taken, not from what was asked for: larger loops may have pushed them all further.
            if (m_KinFor == "set " + name)
            {
                if (first) { var kin = m_KinWas.Where(x => x.Key.StartsWith(name + "@", StringComparison.Ordinal) && !m_Own.ContainsKey(x.Key)).Select(x => x.Value).OrderBy(x => x).ToList(); m_SetFrom = kin.Count > 0 ? kin[kin.Count / 2] : was; m_SetOwn = own.ToDictionary(x => x.Key, x => m_KinWas.TryGetValue(x.Key, out double lies) ? lies : x.Value); }
                if (m_SetOwn != null && own.All(x => m_SetOwn.ContainsKey(x.Key))) { was = m_SetFrom; own = m_SetOwn.Where(x => own.Any(y => y.Key == x.Key)).ToList(); }
            }
            // Where the first of them reaches the end of its slider all stop, or the difference would be lost.
            double by = value - was; foreach (double x in own.Select(x => x.Value).Concat(new[] { was })) if (x >= row.least && x <= row.most) by = Math.Max(row.least - x, Math.Min(row.most - x, by));
            if (!Fix(name, was + by, step)) return false; Fixed(name, out double now); foreach (var x in own) Fix(x.Key, x.Value + now - was, kFine); ended = Math.Abs(now - Math.Max(row.least, Math.Min(row.most, value))) > row.step * 0.51; return true;
        }

        /// <summary>
        /// A dogbone needs its ends further apart than two roundabouts, the more the gentler it bends. Where a held distance is refused for that, it becomes the least
        /// one that the refusal names, and nothing else moves. False when the refusal is about something else, or the player has set the distance.
        /// </summary>
        public bool MoveOut(string said)
        {
            const string kName = "road_distance"; var m = System.Text.RegularExpressions.Regex.Match(said ?? "", kName + @" has to be at least (\d+) m"); if (!m.Success || Fixed(kName, out _) || !Held(kName, out double now)) return false;
            double to = double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) + 1; if (to <= now) return false; m_Held[kName] = to; return true; // it is told in whole metres
        }
        /// <summary>
        /// A type begins as small as it can be, with its loops at the least that real roads have (owner, 29 December 2026: "as small as can be, because room is usually the most important factor, and you can then size it up"). Where the
        /// end of a road is pulled aside such a loop gets too tight. Then it becomes just so much wider as the refusal names, and nothing else moves. False when it is about something else, or the player has set that size.
        /// </summary>
        private bool Grow(string said)
        {
            if (said == null) return false; bool end = m_Own.Keys.Any(x => x.StartsWith(Settings.kBentAhead, StringComparison.Ordinal)); string[] names; double by; var culture = System.Globalization.CultureInfo.InvariantCulture;
            var m = System.Text.RegularExpressions.Regex.Match(said, Warp.kSaid + @" (\d+) m where the road bends, and needs ([\d.]+) m");
            if (m.Success) { names = Held("loop_radius", out _) ? new[] { "loop_radius", "outer_radius" } /* the right turns lie around the loops */ : new[] { "turn_radius", "slip_radius", "road_distance" }; by = Math.Max(1.01, double.Parse(m.Groups[2].Value, culture) / Math.Max(1, double.Parse(m.Groups[1].Value, culture) - 0.5)); }
            // The ramps of a Turbine cross each other so often that a bent road leaves some no way to climb. All of it a little wider gives them that.
            else if (end && (said.Contains("too steep") || said.Contains(" above the ground at ")) && Held("sweep_size", out _))
            {
                names = new[] { "sweep_size", "outer_radius", "swing_radius", "split" }; by = 1.08;
                // On a hill it can stand too high at any size. When a wider one doesn't come down, the others won't either, and each would only be waited for.
                var over = System.Text.RegularExpressions.Regex.Match(said, @" is (\d+) m above the ground at "); double high = over.Success ? double.Parse(over.Groups[1].Value, culture) : 0; if (m_Grown > 0 && high > 0 && m_High > 0 && high >= m_High) return false; m_High = high;
            }
            else return false;
            var to = new Dictionary<string, double>(); var knobs = Solver.Find(type?.name ?? m_HeldType)?.At(between).knobs; if (knobs == null) return false;
            foreach (string name in names) if (!Fixed(name, out _) && Held(name, out double now) && knobs.FirstOrDefault(x => x.name == name) is Knob k) { double next = Math.Min(now * by, Math.Max(now, k.to)); if (next > now + 0.05) to[name] = next; }
            if (to.Count == 0 || m_Grown >= kGrows) return false; if (m_Grown++ == 0) m_Small = new Dictionary<string, double>(m_Held); m_Grew = true; foreach (var x in to) m_Held[x.Key] = x.Value; return true;
        }
        /// <summary>How often it has grown for this question, and how often it may.</summary>
        private int m_Grown;
        /// <summary>The held sizes before it grew. Where growing did not help, they count again: the next change began from a larger shape that had been turned down (29 December 2026).</summary>
        private Dictionary<string, double> m_Small;
        /// <summary>How high above the ground the last refusal found a ramp, or 0.</summary>
        private double m_High;
        /// <summary>A type whose ramps cross so often that a bent road mostly needs it to grow. Then a refusal should come quickly.</summary>
        public bool Grows => Held("sweep_size", out _) && !Fixed("sweep_size", out _);
        /// <summary>Whether the last call of Again let it grow. The search for that begins anew, so it gets its own time.</summary>
        public bool Grew => m_Grew;
        private bool m_Grew;
        private const int kGrows = 5;
        public void Free(string name)
        {
            Of(name)?.Remove(name); m_Held?.Remove(name);
            m_Freed = m_Held != null;
            foreach (string own in Owned(name)) { m_Own.Remove(own); m_Held?.Remove(own); }
            if (name == Settings.kStub) foreach (string own in s_Legged.Concat(new[] { EndHeight.kSet }).SelectMany(Owned).ToList()) m_Own.Remove(own);
        }
        /// <summary>The whole is to get another size, or null for what suits best.</summary>
        public void Size(double? metres) { LetGo(); Across = metres; m_Anew = true; }
        /// <summary>
        /// "Reset all": lets go of everything that is fixed for this type, and every row that shapes it goes back to where it began, those without a lock too (owner, 28 December 2026: "reset all never resets
        /// crossing angle"). Roads that are there keep what they have, and so does a road that was joined to one: aim. Where it stands and which way it is turned are not its shape, and Prefer, Snapping and the traffic rules are habits, so they stay.
        /// </summary>
        public void FreeAll(Aim aim = null)
        {
            LetGo(); NoKin(); ForgetOwn(); ForgetLanes(); flip = false; m_Square = Preset.Start(type?.name); m_General.Clear(); if (type != null) m_Sizes.Remove(type.name); gap = null; m_Turns = null; Array.Clear(m_Bends, 0, 4); Across = null; m_Least.Clear(); m_Most.Clear(); elevation = 0; m_Anew = m_Fresh = true;
            lanes = kUsualLanes; avenueLanes = roadLanes = kUsualRoad; turned = false; if (aim == null || aim.links.Count == 0) { through = Through.Highway; SetRural(rural); } if (Tied(aim)) return; m_Spokes = kUsualSpokes; angle = Start;
        }
        private static bool Tied(Aim aim) => aim != null && aim.links.Count > 0 && !aim.TakesAngle;
        /// <summary>The crossing angle that a new interchange has: square, or as near to it as the type goes.</summary>
        private double Start => Math.Max(LeastAngle, Math.Min(MostAngle, 90));
        private const int kUsualLanes = 3, kUsualRoad = 2;
        /// <summary>Whether "Reset all" would change something.</summary>
        public bool Changed(Aim aim) => AnyFixed || m_Was != null || lanes != kUsualLanes || avenueLanes != kUsualRoad || roadLanes != kUsualRoad || (avenue || one != (rural ? kOne : null) || turned) && (aim == null || aim.links.Count == 0) || !Tied(aim) && (m_Spokes != kUsualSpokes || Math.Abs(angle - Start) > 0.01);
        /// <summary>After tight bends were switched off: every size that lies below the realistic ones goes up to the least of those.</summary>
        public void Raise()
        {
            LetGo(); Action<Dictionary<string, double>, Recipe> raise = (l, of) =>
            {
                foreach (string name in l.Keys.ToList()) { int one = name.IndexOf('@'); var row = Sheet.Find(of, one < 0 ? name : name.Substring(0, one)); if (row != null && l[name] < row.Pulled) l[name] = row.least; }
            };
            raise(m_Own, Shape); foreach (var x in m_Sizes) raise(x.Value, x.Key == type?.name ? Shape : Solver.Find(x.Key));
            m_Least.Clear(); m_Most.Clear();
            foreach (string name in m_Across.Keys.ToList()) m_Across[name] = Math.Max(m_Across[name], name == (type?.name ?? "") ? Ends[0] : Sheet.Across(name == "" ? null : Solver.Find(name))[0]);
        }
        public bool AnyFixed => IsMixed || flip || m_General.Count > 0 || m_Own.Count > 0 || layers != 0 || elevation != 0 || m_Turns != null || gap != null || m_Bends.Any(b => b != 0) || Across != null || type != null && m_Sizes.TryGetValue(type.name, out var l) && l.Count > 0;

        /// <summary>
        /// The same for a place where a plan is shown and being shaped: its road ends stay, and when other sizes have to give way they go on from what is shown (see Again), so that nothing jumps back and forth.
        /// moving: the change is not over yet.
        /// </summary>
        public JObject AskOn(Aim aim, Drawn shown, bool moving, double seconds, int round = 0)
        {
            var q = Follow(aim, shown, moving, seconds, round);
            // From a good shape with right turns of one kind no plain change leads to one where they differ. A reset, a square, another type and another place begin a new one, and with Shift one ramp may differ.
            if (Calm.s_Like == Calm.Like.Now && shown != null && !m_Any && !m_Fresh && !Single && !(Shapes && !moving) && shown.aim.Near(aim) && shown.type == (type?.name ?? m_HeldType ?? shown.type)) q["any_turns"] = false;
            if (m_EndsStay && q["road_ends"] != null) q["ends_stay"] = true; return q;
        }
        private JObject Follow(Aim aim, Drawn shown, bool moving, double seconds, int round)
        {
            // An outer ramp that was put on a level inside the loops, and was pulled out again, crosses nothing any more: with the end of the pull its level is gone.
            if (!moving && shown != null) foreach (string own in Owned(Stack.kLevel).Where(x => x.StartsWith(Stack.kLevel + "@right", StringComparison.Ordinal) && !shown.levels.ContainsKey(x)).ToList()) m_Own.Remove(own);
            if (Shapes && !moving)
            {
                // The shape before a square has no say in what comes: with its right turns, or begun at its sizes, something between the two came out. Only its road ends stay. See Like.
                m_Went = false; m_Seen = null; m_SeenSwapped = null; var f = Ask(aim, seconds, round); if (!m_Fresh /* after a reset not even those: longer ones would stay */ && shown?.rests != null && shown.aim.Near(aim) && shown.flipped == flip) f["road_ends"] = Rests(shown); return f;
            }
            m_Went = false; m_Seen = null; m_SeenSwapped = null; if (Calm.s_Like != Calm.Like.Now || shown == null || !shown.aim.Near(aim) || shown.flipped != flip) return Ask(aim, seconds, round);
            if (m_Anew) { var whole = Ask(aim, seconds, round); if (Across != null) Begins(whole, aim, shown); return whole; }
            if (shown.type == m_HeldType) { m_Seen = new Dictionary<string, double>(shown.used); foreach (var x in shown.ramps) if (Settings.Places(x.Key)) m_Seen[x.Key] = x.Value; if (shown.tighter) m_Seen[Settings.kTight] = 2; m_SeenSwapped = shown.swapped; }
            // Bridges change only where they have to, and not back again at once.
            if (moving && m_Seen != null && m_Swapped != null) m_Swapped = shown.swapped;
            m_Moving = moving; var turns = m_BackTurns != null ? JObject.Parse(m_BackTurns) : shown.turns; m_SeenTurns = shown.type == (type?.name ?? m_HeldType) ? turns?.ToString(Newtonsoft.Json.Formatting.None) : null; m_Along = Calm.s_Turns && !m_Free && turns != null && turns.Count > 0 && shown.type == (type?.name ?? m_HeldType); var q = Ask(aim, seconds, round); if (m_Along) { q["right_turns"] = turns.DeepClone(); if (!Calm.s_Aside.Usual) q["right_turns_aside"] = Calm.s_Aside.value; } m_Went = m_Along; m_Along = false; if (shown.type == (type?.name ?? m_HeldType)) Stay(q); if (shown.rests != null) q["road_ends"] = Rests(shown); if (!m_Fresh && shown.type == (type?.name ?? m_HeldType ?? shown.type)) Under(q, shown); if (shown.steeper && !shown.tighter && shown.type == "Single point (SPUI)") q["steep"] = true; else if (shown.steepStreet) q["steep_street"] = true; if (shown.type == (type?.name ?? m_HeldType)) { if (shown.onLand) q["on_land"] = true; else if (q["highway"] == null && Solver.Grounded(Solver.Find(shown.type))) q["on_land"] = false; } if (shown.goesOn && shown.type == (type?.name ?? m_HeldType) && q["highway"] != null) q["goes_on"] = true; if (moving) q["moving"] = true; if (m_Any) q["any_turns"] = true; if (moving || Giving) q["hurry"] = true; if (m_First) q["first_fit"] = true; if (moving && m_Swung && Calm.Quick) q["as_found"] = true; if (auto && m_Held == null && !Giving && shown.type == (type?.name ?? m_HeldType)) q["begin_at"] = JObject.FromObject(shown.used); else if (m_Freed && !Giving) Begins(q, aim, shown); return q;
        }
        /// <summary>A street that the tool let pass under the road that is there stays below, until the player gives another order. Its height is no size, so it goes with the plan as steeper slopes do.</summary>
        private void Under(JObject q, Drawn plan)
        {
            var s = (JObject)q["settings"]; if (!plan.cutting || layers != 0 || s["layers"] != null) return; s["layers"] = Layers.kSecondDitch; s.Remove(kOver); q["cutting"] = true;
        }
        /// <summary>The search may begin at the shape that is shown, and then a short one will do. Not where roads are joined: there it has to bring several shapes, because not each goes with those roads.</summary>
        private void Begins(JObject q, Aim aim, Drawn shown) { if (aim.Free && shown.type == (type?.name ?? m_HeldType)) q["begin_at"] = JObject.FromObject(shown.used); }
        /// <summary>One size was let go, and the others stay.</summary>
        private bool m_Freed;
        /// <summary>The sizes and bridges of the plan that is shown, or null.</summary>
        private Dictionary<string, double> m_Seen;
        private string[] m_SeenSwapped;

        /// <summary>The question for a place. seconds: how long to look. round: above 0 it looks elsewhere, because the game refused all that came before.</summary>
        public JObject Ask(Aim aim, double seconds, int round = 0)
        {
            if (m_Here != null && !m_Here.Same(aim)) LetGo(); Branches(aim);
            var q = new JObject { ["junction"] = Question.Word(aim.Joins(this)), ["seconds"] = seconds, ["nearest"] = round == 0 && !Giving }; string name = type?.name ?? m_HeldType ?? m_OrderType; if (name != null) q["type"] = "=" + name;
            m_Star = aim.star != null; aim.Tell(q, this); if (flip) q["flip"] = true; if (m_Swapped != null) q["swapped"] = new JArray(m_Swapped); var first = Order().ToArray(); if (first.Length > 1) q["level_order"] = new JArray(first);
            var s = new JObject { ["compact"] = Weight(compact), ["flow"] = Weight(flow), ["low"] = Weight(low), ["variant"] = variant + 1000 * round, [Settings.kToGround] = 0 }; // for a player roads may end on a bridge; left out it would be 1, for other mods
            if (Across != null) s[Settings.kSize] = Across.Value; if (Sheet.Tight) s[Settings.kTight] = 1; if (elevation != 0) s["elevation"] = elevation;
            if (Rules != null) foreach (var x in Rules) s[x.Key] = x.Value;
            foreach (var x in m_General) if (x.Key != Ditch.kSides) s[x.Key] = x.Value;
            if (m_Held != null) foreach (var x in m_Held) if (m_Part <= 0 && !m_Along && !(m_Free && Calm.Quick) || !x.Key.StartsWith(Settings.kOuter, StringComparison.Ordinal)) s[x.Key] = Give(x.Key, x.Value);
            if (type != null && m_Sizes.TryGetValue(type.name, out var sizes)) foreach (var x in sizes) s[x.Key] = m_Firm != null && m_Step >= kAlone && Lent(x.Key, x.Value) ? Give(x.Key, x.Value) : x.Value;
            foreach (var x in m_Own) s[x.Key] = Settings.Within(x.Key, x.Value);
            // A right turn that runs outside its loop stays outside while another size changes. With a word about it a larger loop folds it in, and then the others no longer lie as they did. Beside sweeps the word is what keeps it where it lies.
            if (m_Other && m_KinFor != null && m_InWas != null && m_UsedWas != null && m_UsedWas.ContainsKey("loop_radius")) foreach (string own in m_Own.Keys.Where(x => x.StartsWith(Settings.kInside + "@", StringComparison.Ordinal) && !m_InWas.ContainsKey(x.Replace(Settings.kInside, Settings.kOuter)) && m_Own[x] < 1.5)) s.Remove(own);
            if (!Calm.s_Inside) foreach (string own in m_Own.Keys.Where(x => x.StartsWith(Settings.kInside + "@", StringComparison.Ordinal))) s.Remove(own);
            // The setting of one type is an order too, and as one it keeps the lower road on the ground.
            int order = layers != 0 ? layers : Fixed(kOver, out double over) ? over > 0 ? Layers.kSecondOver : Layers.kFirstOver : 0; if (order != 0) { s["layers"] = order; s.Remove(kOver); }
            if (s[Crossings.kExits] != null && s[Crossings.kEntries] == null && type != null && type.knobs.Any(k => k.name == Crossings.kEntries)) s[Crossings.kEntries] = 1; // for the player these are two ticks, and one never changes the other
            if (m_KinFor != null || m_LanesWas != null) foreach (var x in m_Evened) s[x.Key] = Settings.Within(x.Key, x.Value);
            if (!Sheet.Tight) s.Remove(Settings.kTight); aim.Bend(s, type); q["settings"] = s;
            // Seven legs and more need another layout of the circles than fewer: looking near the old one took all of the time.
            if (Joins == Spiral.kJoins && m_Held != null && (double?)(s[Spiral.kLegs] as JValue) is double want && want > Spiral.kSure - 1 && m_Held.TryGetValue(Spiral.kLegs, out double had) && Math.Abs(had - want) > 0.5) s.Remove(Spiral.kShape);
            // A leg that is not there any more is joined to nothing.
            if (q["legs"] is JArray legs && Joins == Spiral.kJoins && ((double?)s[Spiral.kLegs] ?? type?.knobs.FirstOrDefault(k => k.name == Spiral.kLegs)?.usual) is double many) { foreach (var l in legs.Where(l => l["end"] is JToken e && (string)e != Spiral.kBridge && int.Parse(((string)e).Substring(Spiral.kLeg.Length)) > many + 0.5).ToList()) l.Remove(); if (legs.Count == 0) q.Remove("legs"); }
            return q;
        }

        /// <summary>The question for a place that is only looked at: nothing that is kept for the next one changes with it.</summary>
        public JObject Look(Aim aim)
        {
            var held = m_Held; string of = m_HeldType; var swapped = m_Swapped; var here = m_Here; bool star = m_Star, runs = m_Runs; double was = angle; if (here != null && !here.Same(aim)) { m_Held = null; m_HeldType = null; m_Swapped = null; }
            m_Here = null; try { return Ask(aim, 1); } finally { m_Held = held; m_HeldType = of; m_Swapped = swapped; m_Here = here; m_Star = star; m_Runs = runs; angle = was; }
        }

        /// <summary>The same question with every size as a plan has it.</summary>
        public JObject AskAs(Aim aim, Drawn plan)
        {
            var q = Ask(aim, 1); q["type"] = "=" + plan.type; Under(q, plan); if (plan.tighter && Sheet.Tight) q["settings"][Settings.kTight] = 2; if (plan.swapped != null) q["swapped"] = new JArray(plan.swapped); if (plan.rests != null) q["road_ends"] = plan.rests.DeepClone(); if (plan.turns != null && plan.turns.Count > 0) q["right_turns"] = plan.turns.DeepClone(); foreach (var x in plan.used) if (q["settings"]["layers"] == null || x.Key != kOver) q["settings"][x.Key] = x.Value; foreach (var x in plan.ramps) if (x.Key.StartsWith(Settings.kSwings + "@", StringComparison.Ordinal)) q["settings"][x.Key] = x.Value; return q;
        }

        // ---- taking back ----

        private static readonly System.Reflection.FieldInfo[] s_Fields = typeof(Choice).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        /// <summary>What is held or worked out for the plan that is shown: no change of the player's.</summary>
        private static readonly HashSet<string> s_Own = new HashSet<string> { nameof(m_Held), nameof(m_EndsStay), nameof(m_Spared), nameof(m_SparedKin), nameof(m_SparedTurns), nameof(m_SparedFor), nameof(m_SparedBend), nameof(m_LookWas), nameof(m_RestsWere), nameof(m_RestsOf), nameof(m_EndsWere), nameof(m_EndPulled), nameof(m_Any), nameof(m_Fresh), nameof(m_Along), nameof(m_Grows), nameof(m_Small), nameof(m_Lefts), nameof(m_Pulled), nameof(m_Went), nameof(m_Free), nameof(m_Round), nameof(m_Anew), nameof(m_Freed), nameof(m_Swung), nameof(m_First), nameof(m_Moving), nameof(m_HeldType), nameof(m_Swapped), nameof(m_Here), nameof(m_Before), nameof(m_After), nameof(m_Next), nameof(m_Back), nameof(m_Take), nameof(m_Loose), nameof(m_Step), nameof(m_Part), nameof(m_Firm), nameof(m_Seen), nameof(m_SeenSwapped), nameof(m_Least), nameof(m_Most), nameof(m_By), nameof(m_Single), nameof(m_Kin), nameof(m_Pull), nameof(m_KinFor), nameof(m_KinWas), nameof(m_KinEven), nameof(m_Evened), nameof(m_Evening), nameof(m_LanesWas), nameof(m_Places), nameof(m_OwnWas), nameof(m_UsedWas), nameof(m_InWas), nameof(m_Other), nameof(m_StaysIn), nameof(m_InAt), nameof(m_StaysAt), nameof(m_Deeper), nameof(m_Spaced), nameof(m_WentAlong), nameof(m_Stay), nameof(m_Tried), nameof(m_StayMoving), nameof(m_Times), nameof(m_SetFrom), nameof(m_SetOwn), nameof(m_Rest), nameof(m_RestSwapped), nameof(m_RestTurns), nameof(m_FirmTurns), nameof(m_SeenTurns), nameof(m_BackTurns), nameof(m_FirmSwapped), nameof(m_Fits), nameof(m_Steep), nameof(m_Star), nameof(m_Came), nameof(m_Relock), nameof(m_Grown), nameof(m_High), nameof(m_Grew), nameof(between), nameof(left) };

        internal static bool Passing(string field) => s_Own.Contains(field);

        /// <summary>Notes everything as it is now. What it returns puts all of it back, as often as it is called. A new field needs nothing here, unless it is of a kind that Copy does not know: a test says so.</summary>
        public Action Keep()
        {
            Settle(); return Note();
        }
        /// <summary>The same while sizes give way: nothing of that search is ended.</summary>
        internal Action Note()
        {
            var was = s_Fields.Select(f => Copy(f.GetValue(this))).ToArray();
            return () => { for (int i = 0; i < s_Fields.Length; i++) s_Fields[i].SetValue(this, Copy(was[i])); };
        }

        /// <summary>Everything that the player has set, as text, to see whether something has changed.</summary>
        public string Told() => string.Join("\n", s_Fields.Where(f => !s_Own.Contains(f.Name)).Select(f => f.Name + " " + Text(f.GetValue(this))));

        internal static object Copy(object o)
        {
            switch (o)
            {
                case double[] a: return a.Clone();
                case Dictionary<string, double> d: return new Dictionary<string, double>(d);
                case Dictionary<string, double[]> d: return d.ToDictionary(x => x.Key, x => (double[])x.Value.Clone());
                case Dictionary<string, Dictionary<string, double>> d: return d.ToDictionary(x => x.Key, x => new Dictionary<string, double>(x.Value));
                case null: case string _: case ValueType _: case string[] _: case Recipe _: case Aim _: case Preset _: case Delegate _: return o; // nobody changes one of these
                default: throw new NotSupportedException("Choice can't keep a " + o.GetType());
            }
        }

        /// <summary>Whether Copy knows this kind.</summary>
        internal static bool Keeps(Type t) => t.IsValueType || typeof(Delegate).IsAssignableFrom(t) || new[] { typeof(double[]), typeof(string[]), typeof(string), typeof(Recipe), typeof(Aim), typeof(Preset), typeof(Dictionary<string, double>), typeof(Dictionary<string, double[]>), typeof(Dictionary<string, Dictionary<string, double>>) }.Contains(t);

        private static string Text(object o)
        {
            switch (o)
            {
                case Recipe r: return r.name;
                case Preset p: return p.name;
                case double[] a: return string.Join(" ", a.Select(x => Text(x)));
                case Dictionary<string, double> d: return string.Join(" ", d.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + Text(x.Value)));
                case Dictionary<string, Dictionary<string, double>> d: return string.Join(" ", d.Where(x => x.Value.Count > 0).OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "(" + Text(x.Value) + ")"));
                default: return Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        /// <summary>With nothing preferred, all three count again.</summary>
        private double Weight(bool on) => on || !compact && !flow && !low ? 1 : 0.1;
    }

    /// <summary>One setting as the panel shows it.</summary>
    internal sealed class Row
    {
        public string name, section, unit; public double least, most, usual, step = 1; public bool toggle;
        /// <summary>The least that a pull on the map can ask for. Only the end of a road can be pulled further in than its slider goes: then its two directions may end at different heights.</summary>
        public double Pulled => name == Settings.kStub ? Settings.kShortest : least;
        /// <summary>The same with another usual value. The rows of the general settings are there only once, so they must not be changed.</summary>
        public Row Tick() { var r = (Row)MemberwiseClone(); r.most = 1; r.toggle = true; return r; }
        public Row From(double value) { var r = (Row)MemberwiseClone(); r.usual = value; return r; }
    }

    /// <summary>The settings of a type, in the order and sections of the panel. The numbers come from the solver, so a new type needs nothing here.</summary>
    internal static class Sheet
    {
        /// <summary>Whether sizes may go below those of real roads. The player switches it on in the game's options.</summary>
        public static volatile bool Tight;

        private static readonly string[] s_Joints = { "ramp_lanes", "ramp_end_lanes", "lane_drop", "lane_back", "joint_angle", "extra_lane", "entry_lane", "joint_length" }, s_Legs = { "leg_length", "leg_to_ground", "leg_radius" }, s_Slopes = { "ramp_slope", "highway_slope", "road_slope", "max_height", "clearance", "clearance_existing", "max_cutting", Ditch.kSides },
            s_Limits = { "least_ramp_radius", "least_loop_radius", "longest_span", "pillar_gap", "weave_distance" };
        private static readonly Dictionary<string, Row> s_General = Generals();

        /// <summary>The sizes that change most of what one sees, the most telling first.</summary>
        private static readonly string[] s_Main = { Ends.kArms, Spiral.kHeight, Spiral.kLegs, Spiral.kRadius, "loop_radius", "cd_roads", "frontage_ramps", "between_streets", "street_distance", "roundabouts", "open_corner", "sweep_size", "flyover_radius", "left_radius", "ring_size", "ring_roundness", "dogbone", "ring_radius", "turn_radius", "road_distance", "reach", "entry_radius", "cross_angle", "loop_stretch", "flyover_lead", "sweep_roundness", "slip_radius", "spread", "outer_radius" };

        /// <summary>
        /// The few settings of the simple view: up to three sizes and the highest road. Where two highways cross, the outer ramps go around the others,
        /// so there the bend of the outer ramps changes next to nothing.
        /// </summary>
        public static HashSet<string> Few(Recipe type, int layers = 0, double elevation = 0)
        {
            var r = new HashSet<string> { "max_height" };
            if (type != null) r.UnionWith(s_Main.Where(n => type.knobs.Any(k => k.name == n) && (n != "outer_radius" || type.joins != "cross")).Take(3));
            return r;
        }

        /// <summary>Whether a setting changes anything here. now: the value of another setting of the type, as it was set or came out.</summary>
        public static bool Counts(string name, Aim aim, Recipe type, Func<string, double> now)
        {
            if (name == "lane_back" && now("lane_drop") <= 0) return false; // no lane that could come back
            if (type != null && type.Idle(name, now)) return false; double arms = type != null && type.knobs.Any(k => k.name == Ends.kArms) ? now(Ends.kArms) : 0;
            // The highways of a Y all end there, so no lane can go on through it.
            if (name.StartsWith("lane_", StringComparison.Ordinal) && arms > 0 && arms < Ends.kThrough && (aim == null || aim.TakesArms)) return false;
            // On a highway that is there it is always the T.
            if (arms <= 0) return true; if (aim != null && !aim.TakesArms) { if (name == Ends.kArms) return false; arms = 180; }
            return name == "outside" || name == "around_radius" ? arms < Ends.kNarrow : name != "swing" && name != "lead" || arms < Ends.kNarrow || arms >= Ends.kThrough;
        }

        /// <summary>From where to where the slider for the whole interchange goes: what each type can be at a right angle, or somewhat less at the large end where it could go on for kilometres.</summary>
        private static readonly Dictionary<string, double[]> s_Across = new Dictionary<string, double[]>
        {
            { "Cloverleaf", new double[] { 780, 2000 } }, { "Cloverleaf with C-D roads", new double[] { 1320, 2500 } }, { "Three loops and a flyover", new double[] { 1250, 2500 } }, { "Cloverstack", new double[] { 680, 2000 } }, { "Three flyovers and a loop", new double[] { 890, 2000 } }, { "Stack", new double[] { 870, 1400 } },
            { "Turbine", new double[] { 540, 2000 } }, { "Pinavia", new double[] { 1000, 1650 } }, { "Roundabout, three levels", new double[] { 480, 840 } }, { "Roundabout, two levels", new double[] { 700, 780 } },
            { "Trumpet", new double[] { 380, 1500 } }, { "Trumpet, other way round", new double[] { 380, 1500 } }, { "Semi-directional T", new double[] { 480, 1800 } }, { "Full Y", new double[] { 290, 740 } }, { "Evenly split Y", new double[] { 330, 780 } }, { "Narrow Y", new double[] { 700, 1700 } }, { "Fork", new double[] { 250, 900 } }, { "Spiral", new double[] { 390, 680 } },
            { "Diamond", new double[] { 460, 1040 } }, { "Diamond with frontage roads", new double[] { 520, 1240 } }, { "Split diamond", new double[] { 580, 1900 } }, { "Double roundabout", new double[] { 490, 1040 } }, { "Dogbone", new double[] { 470, 1040 } }, { "Half diamond", new double[] { 230, 520 } }, { "Single point (SPUI)", new double[] { 320, 810 } },
            { "Road cloverleaf", new double[] { 800, 1080 } }, { "Diverging diamond", new double[] { 520, 1040 } },
            { "Folded diamond", new double[] { 370, 580 } }, { "Folded diamond, other side", new double[] { 370, 580 } }, { "Partial cloverleaf A", new double[] { 740, 1080 } },
            { "Partial cloverleaf A, two ramps a side", new double[] { 740, 1080 } }, { "Partial cloverleaf B", new double[] { 740, 1080 } }
        };
        private static double[] Usual(Recipe type) => type != null && s_Across.TryGetValue(type.name, out var known) ? known : new double[] { type == null ? 480 : 300, 2000 };
        /// <summary>The least that real roads allow, also while tight bends are.</summary>
        public static double Realistic(Recipe type) => Usual(type)[0];
        /// <summary>The least and the most of that slider. Without a type it is for the crossing of two highways. A new type works without a line above, only with a slider that is too long.</summary>
        public static double[] Across(Recipe type)
        {
            var r = Usual(type);
            return !Tight ? r : new[] { type == null ? 320 : s_Tightest.TryGetValue(type.name, out double least) ? least : Math.Round(r[0] * 0.07) * 10, r[1] };
        }
        /// <summary>The same small end with tight bends.</summary>
        private static readonly Dictionary<string, double> s_Tightest = new Dictionary<string, double>
        {
            { "Cloverleaf", 440 }, { "Cloverleaf with C-D roads", 960 }, { "Three loops and a flyover", 900 }, { "Cloverstack", 580 }, { "Three flyovers and a loop", 760 }, { "Stack", 620 }, { "Turbine", 420 }, { "Pinavia", 790 }, { "Roundabout, three levels", 320 }, { "Roundabout, two levels", 320 },
            { "Trumpet", 240 }, { "Trumpet, other way round", 240 }, { "Semi-directional T", 340 }, { "Full Y", 210 }, { "Evenly split Y", 230 }, { "Narrow Y", 530 }, { "Fork", 180 }, { "Spiral", 350 }, { "Diamond", 230 }, { "Diamond with frontage roads", 320 }, { "Split diamond", 380 }, { "Double roundabout", 380 }, { "Dogbone", 260 }, { "Half diamond", 120 }, { "Single point (SPUI)", 260 },
            { "Folded diamond", 310 }, { "Folded diamond, other side", 310 }, { "Partial cloverleaf A", 620 }, { "Partial cloverleaf A, two ramps a side", 620 }, { "Partial cloverleaf B", 620 }, { "Road cloverleaf", 610 }, { "Diverging diamond", 370 }
        };

        public static Row General(string name) => s_General[name];
        public static bool IsGeneral(string name) => s_General.ContainsKey(name);

        private static Dictionary<string, Row> Generals()
        {
            var r = new Dictionary<string, Row>(); var all = Settings.Generals().ToDictionary(g => g.name);
            foreach (var part in new[] { Tuple.Create("joints", s_Joints), Tuple.Create("legs", s_Legs), Tuple.Create("slopes", s_Slopes), Tuple.Create("limits", s_Limits) })
                foreach (string n in part.Item2)
                {
                    // The solver knows nothing of this one: it only shapes the land beside the roads.
                    if (n == Ditch.kSides) { r[n] = new Row { name = n, section = part.Item1, unit = "°", least = Ditch.kLeast, most = Ditch.kMost, usual = Ditch.kUsual }; continue; }
                    var g = all[n]; bool toggle = g.least == 0 && g.most == 1; string unit = toggle || n == "ramp_lanes" || n == "ramp_end_lanes" || n == "lane_drop" ? "" : n == "joint_angle" ? "°" : n.EndsWith("_slope", StringComparison.Ordinal) ? "%" : "m";
                    r[n] = new Row { name = n, section = part.Item1, unit = unit, least = n == Settings.kStub ? g.usual : g.least, most = g.most, usual = g.usual, step = unit == "%" || n == "pillar_gap" ? 0.5 : g.most > 500 ? 10 : 1, toggle = toggle };
                }
            return r;
        }

        /// <summary>The sizes of a type first, then what holds for all.</summary>
        public static List<Row> Of(Recipe type)
        {
            var r = new List<Row>();
            if (type != null) foreach (var k in type.knobs.Where(k => !k.silent))
                r.Add(new Row { name = k.name, section = "shape", unit = k.whole ? "" : k.about.StartsWith("degrees", StringComparison.Ordinal) ? "°" : k.about.StartsWith("percent", StringComparison.Ordinal) ? "%" : "m", least = Tight ? k.Tightest : k.least, most = k.to, usual = k.usual, toggle = k.whole && k.least == 0 && k.to == 1 });
            /* the sides of the land are pulled on the map, see Slope */ r.AddRange(s_General.Values.Where(x => x.name != Ditch.kSides && (x.name != "road_slope" && x.name != "ramp_end_lanes" || type?.joins == "road") && (x.name != "ramp_lanes" || type?.name != "Pinavia")).Select(x => x.name == "lane_drop" && type != null && type.joins != "cross" ? x.Tick() : x)); return r; // the ring of a Pinavia needs its own lanes. Only one highway runs through a T or past a road, so there a lane ends or it does not: as a slider from 0 to 1 it looked like a number of lanes (owner, 28 December 2026)
        }

        /// <summary>Where the outer ramps run is only set on the map, so it has no line in the panels.</summary>
        private static readonly Row s_Outer = new Row { name = Settings.kOuter, section = "shape", unit = "m", least = 0, most = 3000 };

        public static Row Find(Recipe type, string name) => name == Ditch.kSides ? General(name) : name == Settings.kOuter && type != null && Settings.Has(type, name) ? s_Outer : Of(type).FirstOrDefault(r => r.name == name);
    }
}
