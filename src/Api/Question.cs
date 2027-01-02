using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>A question as docs/interface.md describes it, read without the city. All that is wrong with it is collected, so that one answer names it all.</summary>
    internal sealed class Question
    {
        /// <summary>A highway that the leg runs into, or a normal road that the crossing road runs into, or a direction and a gap.</summary>
        public sealed class Leg { public Id? highway, road; public double heading, gap;
            /// <summary>For a road: the end of a street that the type adds by itself, as "second_street_ahead", or null for the road that crosses. See Sides. For a highway: which end of a Spiral, or null for the nearest.</summary>
            public string end; }
        /// <summary>A road that is decided but not in the city yet.</summary>
        public sealed class Planned { public Curved curve; public double width; }

        /// <summary>One leg of a place where many meet: a compass direction, and whether it is a normal road and not a highway.</summary>
        public sealed class Direction { public double heading; public bool road; }

        /// <summary>In the solver's words: cross, end, road or star.</summary>
        public string joins;
        /// <summary>A junction that is there, whose roads are the legs of the interchange, or their directions.</summary>
        public V? star;
        public readonly List<Direction> spokes = new List<Direction>();
        public Id? highway, second, existing;
        public double t = 0.5;
        public V? at;
        /// <summary>Compass directions in degrees.</summary>
        public double? heading, secondHeading;
        public double bend, secondBend;
        /// <summary>The ramps bend along with a road that bends, instead of being laid anew beside it. Left out they are laid as in 0.1.0, for other mods; the tool always asks for it.</summary>
        public bool rampsFollow;
        /// <summary>The same for the part behind the crossing alone, or null where it bends like the rest.</summary>
        public double? bendBehind, secondBendBehind;
        public string type, prefab, secondPrefab, crossingRoad, ringRoad;
        /// <summary>See Mainline.goesOn. either: nobody said it, so it is tried without and then with it.</summary>
        public bool goesOn, either;
        public readonly List<KeyValuePair<string, double[]>> settings = new List<KeyValuePair<string, double[]>>();
        public double? gap;
        public readonly List<Leg> legs = new List<Leg>();
        public bool keepRoads = true, diagnostics, nearest;
        /// <summary>The interchange as its mirror image on the same roads: see Site.flipped.</summary>
        public bool flip;
        /// <summary>For a two-way highway with more lanes one way: it is laid against the direction of the highway.</summary>
        public bool prefabTurned, secondTurned;
        public double lookAround = 600, seconds = 40;
        public readonly List<Planned> planned = new List<Planned>();
        public V[] inside;
        /// <summary>The same entry of the plan whose bridges are to stay as they are, or null.</summary>
        public string[] swapped, levelOrder;
        /// <summary>The same entry of the plan that is shown now: its new roads end where they do there. moving: that plan is being changed, so its roads may end on a bridge for now. See Plan.Trim.</summary>
        public Dictionary<string, double[]> rests;
        /// <summary>With them: no road ends nearer to the crossing than it did, also where nothing needs that length any more.</summary>
        public bool endsStay;
        public bool moving;
        public double aside = RightTurns.kFar;
        /// <summary>See Site.still.</summary>
        public HashSet<string> still;
        /// <summary>The same entry of that plan: its right turns keep their shapes and move nothing else. See Site.turns.</summary>
        public Dictionary<string, double[]> turns, homes;
        /// <summary>Asked while something is dragged or sizes give way: when nothing fits, a short reason will do.</summary>
        public bool hurry;
        /// <summary>See Site.firstFit.</summary>
        public bool firstFit;
        /// <summary>See Site.onGround.</summary>
        public bool onGround;
        /// <summary>See Site.steep.</summary>
        public bool steep;
        /// <summary>See Site.steepStreet.</summary>
        public bool steepStreet;
        /// <summary>See Site.onLand.</summary>
        public bool onLand;
        /// <summary>See Site.holds.</summary>
        public bool holds;
        /// <summary>The second road passes under the first one, which stays as it is, in an open cutting: see Limits.cut.</summary>
        public bool cutting;
        /// <summary>See Site.anyTurns.</summary>
        public bool anyTurns;
        /// <summary>See Site.alike.</summary>
        public bool alike;
        /// <summary>See Site.asFound.</summary>
        public bool asFound;
        /// <summary>See Site.beginAt.</summary>
        public Dictionary<string, double> beginAt;

        public readonly List<Refusal> problems = new List<Refusal>();

        private static readonly string[] s_Names = { "junction", "highway", "t", "second_highway", "at", "heading_deg", "second_heading_deg", "bend_radius", "second_bend_radius", "bend_behind_radius", "second_bend_behind_radius", "type", "settings", "prefab", "second_prefab", "prefab_turned", "second_prefab_turned",
            "crossing_road", "existing_road", "ring_road", "carriageway_gap", "legs", "keep_roads", "look_around", "planned", "inside", "seconds", "diagnostics", "nearest", "star", "spokes", "swapped", "level_order", "flip", "road_ends", "ends_stay", "ramps_follow", "moving", "hurry", "first_fit", "on_ground", "steep", "steep_street", "on_land", "holds_line", "goes_on", "cutting", "any_turns", "as_found", "begin_at", "right_turns", "right_turns_aside", "right_turns_stay" };
        private const double kFar = 30000; // the map is 57 km wide

        /// <summary>The names whose values cannot be used, so that nothing else complains about them.</summary>
        private readonly HashSet<string> m_Wrong = new HashSet<string>();
        public bool Wrong(string name) => m_Wrong.Contains(name);

        public static string Cut(string s, int most = 60) => s != null && s.Length > most ? s.Substring(0, most) + "..." : s;
        public static string Word(string joins) => joins == "cross" ? "highway_crosses" : joins == "end" ? "highway_ends" : joins == "star" ? "roads_meet" : joins == Spiral.kJoins ? "highway_climbs" : "road_crosses";
        private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        /// <summary>What f gives, or null when it is refused: then the reason is one more problem, and the reading goes on.</summary>
        public T Try<T>(Func<T> f) where T : class { try { return f(); } catch (Refusal e) { problems.Add(e); return null; } }

        private void Bad(string text) => problems.Add(new Refusal("question", text));
        private static bool None(JToken t) => t == null || t.Type == JTokenType.Null;

        public static Question Read(string json)
        {
            var q = new Question(); JObject o;
            try
            {
                using (var r = new JsonTextReader(new StringReader(json ?? "")) { MaxDepth = 32, DateParseHandling = DateParseHandling.None }) { o = JObject.Load(r); if (r.Read()) throw new JsonReaderException("text after the object"); }
            }
            catch (JsonException e) { q.Bad("The question is not a JSON object: " + e.Message); return q; }

            q.Names(o, s_Names, "");
            string junction = q.Text(o, "junction");
            q.joins = junction == "highway_crosses" ? "cross" : junction == "highway_ends" ? "end" : junction == "road_crosses" ? "road" : junction == "roads_meet" ? "star" : junction == "highway_climbs" ? Spiral.kJoins : null;
            if (q.joins == null && !q.Wrong("junction")) q.Bad("\"junction\" is highway_crosses, highway_ends, highway_climbs, road_crosses or roads_meet.");
            q.highway = q.Entity(o, "highway"); q.second = q.Entity(o, "second_highway"); q.existing = q.Entity(o, "existing_road"); q.t = q.Number(o, "t", 0, 1) ?? 0.5;
            bool first = !None(o["highway"]), second = !None(o["second_highway"]), legs = !None(o["legs"]) && !(o["legs"] is JArray l0 && !l0.Any(x => !(x is JObject leg) || !None(leg["highway"]))); // whether a leg may give the directions: only one that runs into a highway
            if (second && q.joins != null && q.joins != "cross") q.Bad("second_highway is only for highway_crosses. A highway that ends is built from the interchange outwards: give second_heading_deg.");
            bool there = !None(o["existing_road"]); if (there && q.joins != null && q.joins != "road") q.Bad("existing_road is only for road_crosses.");
            if (there && !first) q.Bad("existing_road: give also \"highway\", the id of a segment of the highway that it crosses.");
            if (there && !None(o["crossing_road"])) q.Bad("existing_road: a road that is there keeps its own type; leave out crossing_road.");
            bool climbs = q.joins == Spiral.kJoins; if (climbs) foreach (string name in new[] { "highway", "second_heading_deg", "bend_radius", "second_bend_radius" }) if (!None(o[name])) q.Bad($"{name} is not for highway_climbs: it is new on free land. Give at and heading_deg, and the phases of its legs as settings.");
            bool many = q.joins == "star", drawn = !None(o["star"]); q.Spokes(o, many);
            if (!None(o["at"])) q.at = q.Place(o["at"], "at"); else if (many && drawn) { }
            else if (!first) q.Bad("Give \"highway\", the id of a segment of a highway that is there, or \"at\" [x, z] and \"heading_deg\" for a new one.");
            q.heading = q.Number(o, "heading_deg", -3600, 3600); q.secondHeading = q.Number(o, "second_heading_deg", -3600, 3600);
            if (!many && !first && !legs && None(o["heading_deg"])) q.NoHeading();
            if (!many && !climbs && !second && !there && !legs && None(o["second_heading_deg"])) q.NoSecondHeading();
            q.bend = q.Bend(o, "bend_radius"); q.secondBend = q.Bend(o, "second_bend_radius");
            if (!None(o["bend_behind_radius"])) q.bendBehind = q.Bend(o, "bend_behind_radius"); if (!None(o["second_bend_behind_radius"])) q.secondBendBehind = q.Bend(o, "second_bend_behind_radius");
            q.prefab = q.Text(o, "prefab"); q.secondPrefab = q.Text(o, "second_prefab"); q.crossingRoad = q.Text(o, "crossing_road"); q.ringRoad = q.Text(o, "ring_road");
            q.prefabTurned = q.Switch(o, "prefab_turned", false); q.secondTurned = q.Switch(o, "second_prefab_turned", false);
            q.gap = q.Number(o, "carriageway_gap", 8, 80);
            q.keepRoads = q.Switch(o, "keep_roads", true); q.diagnostics = q.Switch(o, "diagnostics", false); q.nearest = q.Switch(o, "nearest", false); q.flip = q.Switch(o, "flip", false); q.moving = q.Switch(o, "moving", false); q.endsStay = q.Switch(o, "ends_stay", false); q.rampsFollow = q.Switch(o, "ramps_follow", false); q.hurry = q.Switch(o, "hurry", false); q.firstFit = q.Switch(o, "first_fit", false); q.onGround = q.Switch(o, "on_ground", false); q.steep = q.Switch(o, "steep", false); q.steepStreet = q.Switch(o, "steep_street", false); q.onLand = q.Switch(o, "on_land", o["highway"] == null); q.holds = q.Switch(o, "holds_line", false); q.goesOn = q.Switch(o, "goes_on", false); q.either = o["goes_on"] == null; q.cutting = q.Switch(o, "cutting", false); q.anyTurns = q.Switch(o, "any_turns", false); q.alike = !q.Switch(o, "any_turns", true); q.asFound = q.Switch(o, "as_found", false);
            if (!None(o["swapped"])) { if (o["swapped"] is JArray w && w.All(x => x.Type == JTokenType.String)) q.swapped = w.Select(x => (string)x).ToArray(); else q.Bad("swapped: a list of texts, as a plan has it."); }
            if (!None(o["level_order"])) { if (o["level_order"] is JArray l && l.All(x => x.Type == JTokenType.String)) q.levelOrder = l.Select(x => ((string)x).Replace(' ', '_')).ToArray(); else q.Bad("level_order: a list of the names of ramps, as in ramp_levels."); }
            if (!None(o["road_ends"])) { if (o["road_ends"] is JObject e && e.Properties().All(x => x.Value is JArray a && a.Count == 4 && a.All(v => v.Type == JTokenType.Integer || v.Type == JTokenType.Float))) q.rests = e.Properties().ToDictionary(x => x.Name, x => x.Value.Select(v => (double)v).ToArray()); else q.Bad("road_ends: as a plan has it, four numbers for each road."); }
            if (!None(o["begin_at"])) { if (o["begin_at"] is JObject b && b.Properties().All(x => x.Value.Type == JTokenType.Integer || x.Value.Type == JTokenType.Float)) q.beginAt = b.Properties().ToDictionary(x => x.Name, x => (double)x.Value); else q.problems.Add(new Refusal("begin_at", "has to be sizes by their names, as in settings_used")); }
            if (!None(o["right_turns"])) { if (o["right_turns"] is JObject e && e.Properties().All(x => x.Value is JArray a && (a.Count == Corner.kNumbers || a.Count == 2 * Corner.kNumbers) && a.All(v => v.Type == JTokenType.Integer || v.Type == JTokenType.Float))) { Func<IEnumerable<JProperty>, int, Dictionary<string, double[]>> part = (l, from) => l.ToDictionary(x => x.Name, x => x.Value.Skip(from).Take(Corner.kNumbers).Select(v => (double)v).ToArray()); q.turns = part(e.Properties(), 0); q.homes = part(e.Properties().Where(x => ((JArray)x.Value).Count > Corner.kNumbers), Corner.kNumbers); } else q.Bad($"right_turns: as a plan has it, {Corner.kNumbers} or {2 * Corner.kNumbers} numbers for each ramp."); }
            if (!None(o["right_turns_stay"])) { if (o["right_turns_stay"] is JArray l && l.All(x => x.Type == JTokenType.String && q.turns != null && q.turns.ContainsKey((string)x))) q.still = new HashSet<string>(l.Select(x => (string)x)); else q.Bad("right_turns_stay: a list of names that are in right_turns."); }
            q.lookAround = q.Number(o, "look_around", 100, 1200) ?? 600; q.seconds = q.Number(o, "seconds", 0.1, 3600) ?? 40; q.aside = q.Number(o, "right_turns_aside", 0, 300) ?? RightTurns.kFar;

            q.type = q.Text(o, "type"); List<Recipe> types = null;
            if (q.joins != null && !q.Wrong("type"))
            {
                types = Solver.Types(q.joins, q.type);
                if (types.Count == 0) { q.Bad($"There is no type \"{Cut(q.type)}\" for {Word(q.joins)}. Types: {string.Join("; ", Solver.Recipes.Where(r => Solver.Suits(r, q.joins) && !r.drawn).Select(r => r.name))}."); types = null; }
            }
            q.Settings(o["settings"], types);
            q.Legs(o["legs"], first && (second || q.joins == "road"), there);
            q.Roads(o["planned"]);
            if (!None(o["inside"]))
            {
                if (!(o["inside"] is JArray l) || l.Count < 3) q.Bad("inside: a list of at least three places [x, z].");
                else { var places = l.Select((p, i) => q.Place(p, $"inside[{i}]")).ToList(); if (places.All(p => p != null)) q.inside = places.Select(p => p.Value).ToArray(); }
            }
            return q;
        }

        public void NoHeading() => Bad("Give \"heading_deg\", the compass direction of the new highway: 0 is north, 90 east.");
        public void NoSecondHeading() => Bad("Give \"second_heading_deg\": the compass direction, seen from the crossing, in which the second road lies (0 north, 90 east). For highway_ends that is the side it comes from.");

        private void Names(JObject o, string[] known, string where)
        {
            foreach (var p in o.Properties()) if (Array.IndexOf(known, p.Name) < 0) Bad($"{where}there is no \"{Cut(p.Name)}\" in a question. Known here: {string.Join(", ", known)}.");
        }

        private string Text(JObject o, string name)
        {
            var t = o[name]; if (None(t)) return null;
            if (t.Type == JTokenType.String && ((string)t).Trim().Length > 0) return (string)t;
            m_Wrong.Add(name); Bad($"{name}: a text is needed."); return null;
        }

        private Id? Entity(JObject o, string name, string where = "")
        {
            var t = o[name]; if (None(t)) return null;
            if (t.Type == JTokenType.String && Id.Read((string)t, out var id)) return id;
            m_Wrong.Add(where + name); Bad($"{where}{name}: \"{Cut(t.ToString(Formatting.None).Trim('"'), 40)}\" is not an id. It looks like \"123:4\"."); return null;
        }

        /// <summary>A number, also when it comes as text, or null.</summary>
        private static double? Value(JToken t)
        {
            double v;
            try { if (t.Type != JTokenType.Integer && t.Type != JTokenType.Float && t.Type != JTokenType.String) return null; if (!double.TryParse(Convert.ToString(((JValue)t).Value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return null; }
            catch (Exception e) when (e is FormatException || e is InvalidCastException || e is OverflowException) { return null; }
            return double.IsNaN(v) || double.IsInfinity(v) ? (double?)null : v;
        }

        private double? Number(JObject o, string name, double least, double most, string where = "")
        {
            var t = o[name]; if (None(t)) return null;
            var v = Value(t); if (v != null && v >= least && v <= most) return v;
            m_Wrong.Add(where + name); Bad($"{where}{name}: a number from {N(least)} to {N(most)} is needed."); return null;
        }

        private bool Switch(JObject o, string name, bool usual)
        {
            var t = o[name]; if (None(t)) return usual; if (t.Type == JTokenType.Boolean) return (bool)t;
            Bad($"{name}: true or false is needed."); return usual;
        }

        private double Bend(JObject o, string name)
        {
            var t = o[name]; if (None(t)) return 0; var v = Value(t); if (v != null && (v == 0 || Math.Abs(v.Value) >= 150)) return v.Value;
            Bad($"{name}: at least 150 m, above 0 for a bend to the left, below 0 to the right, 0 for straight."); return 0;
        }

        private V? Place(JToken t, string name)
        {
            if (t is JArray l && l.Count == 2 && Value(l[0]) is double x && Value(l[1]) is double z && Math.Abs(x) <= kFar && Math.Abs(z) <= kFar) return new V(x, z);
            m_Wrong.Add(name); Bad($"{name}: a place is [x, z], in metres."); return null;
        }

        private void Settings(JToken t, List<Recipe> types)
        {
            if (None(t)) return;
            if (!(t is JObject o)) { Bad("settings: an object is needed, with a number or [from, to] for each name."); return; }
            var general = new HashSet<string>(RampSolver.Settings.Generals().Select(g => g.name)); var scratch = new Site();
            foreach (var p in o.Properties())
            {
                if (None(p.Value)) continue;
                var v = (p.Value is JArray l ? l.Select(Value) : new[] { Value(p.Value) }).ToList();
                string wrong = RampSolver.Settings.Set(scratch, Cut(p.Name), v.Any(x => x == null) ? null : v.Select(x => x.Value).ToArray());
                if (wrong != null) { Bad($"settings: {wrong}."); continue; }
                if (types != null && !general.Contains(p.Name) && !p.Name.StartsWith(RampSolver.Settings.kStub + "@", StringComparison.Ordinal) && !p.Name.StartsWith(EndHeight.kSet + "@", StringComparison.Ordinal) && p.Name != Lookout.kSet && !p.Name.StartsWith(Lookout.kSet + "@", StringComparison.Ordinal) && !types.Any(r => RampSolver.Settings.Has(r, p.Name)))
                {
                    var with = Solver.Recipes.Where(r => !r.drawn && Solver.Suits(r, joins) && r.knobs.Any(k => k.name == p.Name)).Select(r => r.name).ToList();
                    Bad($"settings: {p.Name} belongs to {(with.Count > 0 ? string.Join("; ", with) : "types for another junction")}, and not to {(type == null ? "the types that are tried without \"type\"" : string.Join("; ", types.Select(r => r.name)))}."); continue;
                }
                settings.Add(new KeyValuePair<string, double[]>(p.Name, v.Select(x => x.Value).ToArray()));
            }
        }

        /// <summary>What belongs to roads_meet.</summary>
        private void Spokes(JObject o, bool many)
        {
            bool drawn = !None(o["star"]), given = !None(o["spokes"]);
            if (!many) { if (joins != null && (drawn || given)) Bad((drawn ? "star" : "spokes") + " is only for roads_meet."); return; }
            foreach (string name in new[] { "second_highway", "existing_road", "legs", "heading_deg", "second_heading_deg", "bend_radius", "second_bend_radius", "bend_behind_radius", "second_bend_behind_radius" }) if (!None(o[name])) Bad($"{name} is not for roads_meet.");
            if (drawn) { star = Place(o["star"], "star"); foreach (string name in new[] { "highway", "at", "spokes" }) if (!None(o[name])) Bad($"star: the roads of the junction say all; leave out {name}."); return; }
            if (!(o["spokes"] is JArray l)) { Bad("Give \"star\", a place [x, z] at a junction that is there, or \"spokes\", a list of {\"heading_deg\", \"road\"}."); return; }
            for (int i = 0; i < l.Count; i++)
            {
                string where = $"spokes[{i}]: "; if (!(l[i] is JObject x)) { Bad($"{where}{{\"heading_deg\", \"road\"}} is needed."); continue; }
                Names(x, new[] { "heading_deg", "road" }, where); double? h = Number(x, "heading_deg", -3600, 3600, where); if (None(x["heading_deg"])) Bad($"{where}give \"heading_deg\", the compass direction in which it lies.");
                bool road = Switch(x, "road", false); if (h != null) spokes.Add(new Direction { heading = h.Value, road = road });
            }
            int n = l.Count + (None(o["highway"]) ? 0 : 2); if (n < Star.kLeast || n > Star.kMost) Bad($"spokes: {Star.kLeast} to {Star.kMost} legs are needed, and these are {n}.");
        }

        private void Legs(JToken t, bool allThere, bool roadThere)
        {
            if (None(t)) return;
            if (!(t is JArray l)) { m_Wrong.Add("legs"); Bad("legs: a list is needed, each {\"highway\"}, {\"road\"} or {\"heading_deg\", \"gap\"}."); return; }
            if (allThere && l.Any(x => !(x is JObject o) || None(o["road"]) && None(o["highway"]))) Bad("legs: a highway that is there keeps its own gap; give legs only for new highways.");
            for (int i = 0; i < l.Count; i++)
            {
                string where = $"legs[{i}]: ";
                if (!(l[i] is JObject o)) { m_Wrong.Add("legs"); Bad($"{where}{{\"highway\"}}, {{\"road\"}} or {{\"heading_deg\", \"gap\"}} is needed."); continue; }
                int before = problems.Count; Names(o, new[] { "highway", "road", "end", "heading_deg", "gap" }, where);
                if (!None(o["road"]))
                {
                    var id = Entity(o, "road", where); string end = None(o["end"]) ? null : (string)o["end"]; if (o.Count > (end == null ? 1 : 2)) Bad($"{where}\"road\" stands alone, or with \"end\"."); else if (end != null && !Sides.Has((type ?? "").TrimStart('='), end)) Bad($"{where}\"end\" is the name of an end of a street that the type adds by itself, as in the plan's \"ends\"."); else if (joins != null && joins != "road") Bad($"{where}\"road\" is only for road_crosses.");
                    if (problems.Count > before) m_Wrong.Add("legs"); else legs.Add(new Leg { road = id, end = end }); continue;
                }
                var leg = new Leg { highway = Entity(o, "highway", where), end = None(o["end"]) ? null : Text(o, "end") }; if (joins == Spiral.kJoins && None(o["highway"])) Bad($"{where}for highway_climbs give \"highway\", and \"end\" for the end that runs into it."); else if (leg.end != null && (joins != Spiral.kJoins || leg.end != Spiral.kBridge && !Enumerable.Range(1, Spiral.kMost).Any(n => leg.end == Spiral.kLeg + n))) Bad($"{where}\"end\" is only for highway_climbs: \"{Spiral.kBridge}\", or \"{Spiral.kLeg}\" and the number of the leg.");
                double? h = Number(o, "heading_deg", -3600, 3600, where), g = Number(o, "gap", 0, 100, where);
                if (!None(o["highway"]) ? !None(o["heading_deg"]) || !None(o["gap"]) : None(o["heading_deg"]) || None(o["gap"])) Bad($"{where}give either \"highway\", or \"heading_deg\" and \"gap\".");
                if (problems.Count > before) { m_Wrong.Add("legs"); continue; }
                leg.heading = h ?? 0; leg.gap = g ?? 0; legs.Add(leg);
            }
        }

        private void Roads(JToken t)
        {
            if (None(t)) return;
            if (!(t is JArray l)) { Bad("planned: a list is needed, each {\"curve\", \"width\"}."); return; }
            for (int i = 0; i < l.Count; i++)
            {
                string where = $"planned[{i}]: ";
                if (!(l[i] is JObject o)) { Bad($"{where}{{\"curve\", \"width\"}} is needed."); continue; }
                Names(o, new[] { "curve", "width" }, where); var w = Number(o, "width", 1, 200, where); if (None(o["width"])) Bad($"{where}give \"width\", in metres.");
                var p = (o["curve"] as JArray)?.Select(x => (x as JArray)?.Select(Value).ToArray()).ToArray();
                if (p == null || p.Length != 4 || p.Any(x => x == null || x.Length != 3 || x.Any(v => v == null || Math.Abs(v.Value) > kFar))) { Bad($"{where}curve is a list of four points [x, y, z]."); continue; }
                var c = p.Select(x => new P(new V(x[0].Value, x[2].Value), x[1].Value)).ToArray(); if (w != null) planned.Add(new Planned { curve = new Curved(c[0], c[1], c[2], c[3]), width = w.Value });
            }
        }
    }
}
