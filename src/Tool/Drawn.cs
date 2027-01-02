using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>One plan of an answer, ready to be drawn and built, with the aim that it was made for.</summary>
    internal sealed class Drawn
    {
        public sealed class Road
        {
            public string prefab, track; public int from, to; public P[] curve; public uint general, left, right;
            /// <summary>It has more lanes one way, and is laid in the game from its last point to its first one, so that they run as the plan needs it.</summary>
            public bool against;
            /// <summary>The nodes and the curve as it is laid.</summary>
            public int First => against ? to : from;
            public int Last => against ? from : to;
            public P[] Laid => against ? new[] { curve[3], curve[2], curve[1], curve[0] } : curve;
            /// <summary>Its lanes along the curve, or against it.</summary>
            public int Lanes(RoadType type, bool back) => type.Lanes(back != against);
        }
        public sealed class Joint { public P at; public Id? joins; }
        /// <summary>A place on the map where a size can be dragged. perMetre: what one metre away from the middle adds to it.</summary>
        public struct Handle
        {
            public string knob; public P at; public double value, perMetre;
            /// <summary>The name of this size for this ramp alone, or null where there is only one such ramp.</summary>
            public string own;
            /// <summary>The direction in which the size gets larger, where that is not away from the middle.</summary>
            public V? pull;
            /// <summary>The ramp or road that it is on.</summary>
            public string track;
            /// <summary>For the end of a road: the entry of the question that bends this side of it, and the direction in which the road leaves the crossing. Null where it can't bend.</summary>
            public string bend; public V way;
            /// <summary>The same entry for every end, also where a road has no point to bend it.</summary>
            public string side;
            /// <summary>Which leg it ends, by the direction of its road: see Settings.kLedFrom.</summary>
            public string leg;
            /// <summary>For the end of a street that the type adds by itself (see Sides): that street, and the place from where on it bends and from which its length and its side count. Null for all others: those count from the crossing.</summary>
            public string street; public V? from;
            /// <summary>For such an end: how far from there the interchange needs its street, and whether traffic only leaves there (1), only comes in (-1), or both (0).</summary>
            public double needs; public int traffic;
            /// <summary>For the open end of a road that is there, which counts and bends in the same way (street is then the letter of that highway, or "road"): how far from the crossing that place lies, see Settings.kLedFrom, and where the old road ends.</summary>
            public double? root; public V? old;
            /// <summary>For the end of a leg of a place where many meet: pulled to the side, it turns the leg. Never for a leg that lies on a road that is there: that road says where it goes.</summary>
            public bool turns;
            /// <summary>For the end of a road of a spiral: the setting that says how far round it lies, counted over all turns. Pulled to the side, it goes round.</summary>
            public string phase;
            /// <summary>The direction in which such a road goes on there. It passes the middle at the side, on the circle that it leaves.</summary>
            public V goes;
            /// <summary>Of one that is joined, how far beside the middle its road would pass without its bend.</summary>
            public double aside;
            /// <summary>The end of a road that can turn as a whole when it is pulled to the side.</summary>
            public bool Swings => Curves && !still && joins == null;
            /// <summary>The end of a road whose side can bend when it is pulled to the side, all the way from the crossing. What it does is for the player to choose: see Legs.</summary>
            public bool Curves => bend != null && knob == Settings.kStub;
            /// <summary>The other end of its road is joined to one that is there, so this one can't turn it.</summary>
            public bool still;
            /// <summary>For how far a road looks: it was there before, and may be built anew no further than this.</summary>
            public bool there;
            /// <summary>So many metres it goes on only because it did so in the plan that was shown. A pull inwards takes them away.</summary>
            public double level;
            /// <summary>The road that this end of a road is joined to, or null while it is free.</summary>
            public Id? joins;
            /// <summary>The type of that road, where it is a two-way highway.</summary>
            public string twoWay;
            /// <summary>Which end of a road it is, as "A_ahead", and whether that is the first road.</summary>
            public string End => own.Substring(own.IndexOf('@') + 1);
            public bool First => End[0] == 'A';
            public bool Second => street != null || (bend ?? side ?? "").StartsWith("second", StringComparison.Ordinal);
            public bool Behind => street == null && (bend ?? side ?? "").IndexOf("behind", StringComparison.Ordinal) > 0;
        }

        /// <summary>An arrow on the map that takes one of the two roads up or down. to: the order of the roads after that (see Layers).
        /// ramp: the setting of one ramp that it takes over or under one more road instead (see Stack); then to is the level after that.</summary>
        public struct Arrow
        {
            public bool first, up; public int to; public P at; public string ramp;
            /// <summary>At a road end that the player pulled: so high above the ground it lies after that. ramp is then the setting EndHeight.kSet of that end.</summary>
            public double? height;
            /// <summary>Why a grey one at a road end can't be clicked, as an id of a text, and by how many metres the end has to go out for it.</summary>
            public string no; public int lacks;
            /// <summary>The street at whose end it stands, where the type adds that one by itself.</summary>
            public string street;
            public bool AtEnd => ramp != null && ramp.StartsWith(EndHeight.kSet + "@", StringComparison.Ordinal);
            /// <summary>It can go no further that way: grey, so that the place of the other one stays plain.</summary>
            public bool off;
            /// <summary>Metres to the next place with arrows (see Solid.Scale).</summary>
            public double room;
            /// <summary>Where it is drawn while it stands beside its true place (see Apart), and how many times as large, because that is nearer to the eye.</summary>
            public P? moved; public double zoom;
            /// <summary>Where the road lies after that, as in Layers.Level. A ramp that passes over nothing any more stays down.</summary>
            public int Level => AtEnd ? height > 1 ? Layers.kOnBridge : height > -1 || height == null ? Layers.kOnGround : height > -12 ? Layers.kInDitch : Layers.kInTunnel : ramp == null ? Layers.Level(to, first) : to > 0 ? Layers.kOnBridge : Layers.kOnGround;
            public bool Same(Arrow o) => first == o.first && up == o.up && ramp == o.ramp;
        }

        public Aim aim;
        /// <summary>Compass direction of the first highway when it was asked for.</summary>
        public double rotation;
        public string type;
        /// <summary>The whole plan as text. Two plans with the same one are the same.</summary>
        public string key;
        public double width, depth, top, tight;
        /// <summary>The steepest grades, tightest bends and the greatest height, by the names of the settings that limit them.</summary>
        public readonly Dictionary<string, double> extremes = new Dictionary<string, double>();
        /// <summary>How far it reaches along the first highway or beside it, whichever is more: what the size slider sets.</summary>
        public double across;
        public bool steeper, steepStreet, onLand, goesOn, weaves;
        /// <summary>The tool let the new street pass under the road that is there in a cutting, without being asked. Then it stays below while sizes change: see Choice.Under.</summary>
        public bool cutting;
        /// <summary>Both roads stand in the air where they cross: see Planner.Checked. A shape can get there by a pull, which isn't checked for it.</summary>
        public bool inAir;
        /// <summary>It has joints and extra lanes that are shorter than on real roads: see RampSolver.Site.Tighter.</summary>
        public bool tighter;
        /// <summary>It is a mirror image: its ramps have the names from before that, so "off A+" leads onto the highway.</summary>
        public bool flipped;
        /// <summary>Which of the two roads lies on top, as in Layers, or 0 when they do not cross.</summary>
        public int layers;
        /// <summary>So much higher, or lower, the whole lies than it would by itself.</summary>
        public double elevation;
        public readonly Dictionary<string, double> used = new Dictionary<string, double>();
        /// <summary>Sizes of one ramp alone as they came out, by names of Solver.One.</summary>
        public readonly Dictionary<string, double> ramps = new Dictionary<string, double>();
        /// <summary>Its bridges, as the answer has them: given back with the next question they stay.</summary>
        public string[] swapped;
        /// <summary>The ramps that gave way at a crossing to one whose arrow was pressed later, as in levels.</summary>
        public readonly HashSet<string> gave = new HashSet<string>();
        /// <summary>Where its new roads end, as the answer has it: given back with the next question they stay there.</summary>
        public JToken rests;
        /// <summary>The shapes of its right turns, as the answer has them: given back with the next question they keep them.</summary>
        public JObject turns;
        /// <summary>By the setting of each ramp that crosses other roads: over how many of them it passes now, at least and at most (see Stack).</summary>
        public readonly Dictionary<string, int[]> levels = new Dictionary<string, int[]>();
        /// <summary>The ramps that can be pulled aside as a whole, and those that are: see Pull. Without a pull the line is null, and the ramp runs as it is drawn.</summary>
        public readonly HashSet<string> can = new HashSet<string>();
        /// <summary>Where a highway that is there begins to be a bridge right at a ramp, so that the game may refuse the shape. See Levels.Splits.</summary>
        public readonly List<V> weak = new List<V>();
        public readonly Dictionary<string, Pulled> pulls = new Dictionary<string, Pulled>();
        public sealed class Pulled { public double at, aside, came; public int tightest; public V place; public V[] without; public V move, ahead; }
        /// <summary>The codes of the rules that it breaks, the worst first: then it is what comes nearest where nothing fits. See Nearest.</summary>
        public readonly List<string> breaks = new List<string>();
        /// <summary>The same as the solver says them.</summary>
        public readonly List<string> faults = new List<string>();
        /// <summary>The worst of them as the answer has it: code, text, missing_m.</summary>
        public JToken worst;
        public bool Broken => breaks.Count > 0;
        /// <summary>Whether all its ends meet the roads that they should.</summary>
        public bool joined = true;
        /// <summary>The ends of its roads that belong to nothing else: the setting of each, how long it is, and where it ends.</summary>
        public readonly List<Handle> ends = new List<Handle>();
        /// <summary>The same for those that are joined to open ends of roads that are there.</summary>
        public readonly List<Handle> snapped = new List<Handle>();
        /// <summary>How far out each side of it follows the land, see Lookout. Those with a name of their own can be pulled.</summary>
        public readonly List<Handle> sights = new List<Handle>();
        /// <summary>The line through them, as places on the map. own, far: with this one pulled there already, or null.</summary>
        public V[] Sight(string own = null, double far = 0, string other = null, double othersFar = 0) => sights.Count == 0 ? new V[0] : new Lookout(sights.Select(h => new KeyValuePair<double, double>(Math.Atan2(h.way.z, h.way.x), h.own != null && h.own == own ? far : h.own != null && h.own == other ? othersFar : h.value))).line.Select(v => aim.at + v).ToArray();
        /// <summary>The other end of the same road, or null where that has none. A street between roundabouts has a part that comes in, and one that goes out at its other end.</summary>
        public Handle? Across(Handle h)
        {
            bool ahead = h.own.EndsWith("_ahead", StringComparison.Ordinal); string road = h.own.Substring(0, h.own.LastIndexOf('_')); if (road.EndsWith("_in", StringComparison.Ordinal)) road = road.Substring(0, road.Length - 3) + "_out"; else if (road.EndsWith("_out", StringComparison.Ordinal)) road = road.Substring(0, road.Length - 4) + "_in";
            string to = road + (ahead ? "_behind" : "_ahead"); foreach (var x in sights) if (x.own == to) return x; return null;
        }
        /// <summary>Where the extra lanes of the highways begin and end.</summary>
        public readonly List<Handle> lanes = new List<Handle>();
        public readonly List<Joint> nodes = new List<Joint>();
        public readonly List<Road> roads = new List<Road>();
        public readonly List<Id> remove = new List<Id>();
        public readonly List<int> lights = new List<int>();
        /// <summary>Nodes where the game would put traffic lights by itself, and no traffic meets.</summary>
        public readonly List<int> dark = new List<int>();

        public static Drawn Of(JToken p, Aim aim, double rotation)
        {
            var d = new Drawn { aim = aim, rotation = rotation, key = p.ToString(Newtonsoft.Json.Formatting.None), type = (string)p["type"], width = (double)p["size_m"][0], depth = (double)p["size_m"][1], across = (double)p["across_m"], top = (double)p["highest_road_m"], tight = (double)p["tightest_ramp_m"], steeper = (bool)p["steeper"], steepStreet = (bool?)p["steep_street"] ?? false, onLand = (bool?)p["on_land"] ?? false, goesOn = (bool?)p["goes_on"] ?? false, cutting = (bool?)p["cutting"] ?? false, inAir = (double?)p["air_m"] > ((double?)p["air_most_m"] ?? 1.5), tighter = (bool?)p["tighter"] ?? false, weaves = (bool)p["weaves"], flipped = (bool?)p["flipped"] ?? false, layers = (int?)p["layers"] ?? 0, elevation = (double?)p["elevation_m"] ?? 0 };
            foreach (var u in (JObject)p["settings_used"]) d.used[u.Key] = (double)u.Value;
            if (p["extremes"] is JObject extremes) foreach (var u in extremes) d.extremes[u.Key] = (double)u.Value; d.extremes["max_height"] = d.top;
            d.swapped = p["swapped"]?.Select(x => (string)x).ToArray(); d.rests = p["road_ends"]; d.turns = p["right_turns"] as JObject;
            if (p["ramp_settings"] is JObject own) foreach (var u in own) d.ramps[u.Key] = (double)u.Value;
            if (p["ramp_levels"] is JObject levels) foreach (var u in levels) d.levels[Solver.One(Stack.kLevel, u.Key)] = u.Value.Select(x => (int)x).ToArray(); if (p["levels_gave"] is JArray gave) foreach (var u in gave) d.gave.Add(Solver.One(Stack.kLevel, (string)u));
            if (p["weak_at"] is JArray weak) d.weak.AddRange(weak.Select(x => Place(x).Flat));
            if (p["can_pull"] is JArray can) d.can.UnionWith(can.Select(x => (string)x));
            if (p["ramp_pulls"] is JObject pulls) foreach (var u in pulls) d.pulls[u.Key] = new Pulled { at = (double)u.Value[RampSolver.Pull.kAt], aside = (double)u.Value[RampSolver.Pull.kAside], came = (double)u.Value["came"], tightest = (int)u.Value["tightest_m"], place = Flat(u.Value["at"]), move = new V((double)u.Value[RampSolver.Pull.kMoveAside], (double)u.Value[RampSolver.Pull.kMoveAhead]), ahead = Flat(u.Value["ahead"]), without = u.Value["without"].Select(Flat).ToArray() };
            foreach (var n in p["nodes"]) { var j = new Joint { at = Place(n["at"]) }; if (n["joins"] != null && Id.Read((string)n["joins"], out var id)) j.joins = id; d.nodes.Add(j); }
            foreach (var r in p["roads"])
            {
                string name = (string)r["name"] ?? ""; int tab = name.IndexOf('\t'); var f = r["flags"];
                d.roads.Add(new Road { prefab = (string)r["prefab"], track = tab < 0 ? name : name.Substring(0, tab), from = (int)r["from"], to = (int)r["to"], curve = r["curve"].Select(Place).ToArray(), general = (uint)f["general"], left = (uint)f["left"], right = (uint)f["right"], against = (bool?)r["against"] ?? false });
            }
            if (p["breaks"] is JArray broken) { d.breaks.AddRange(broken.Select(b => (string)b["code"])); d.faults.AddRange(broken.Select(b => (string)b["text"])); d.joined = (bool)p["joined"]; d.worst = broken.FirstOrDefault(); }
            foreach (var e in p["ends"] ?? new JArray()) d.ends.Add(new Handle
            {
                knob = Settings.kStub, own = (string)e["setting"], value = (double)e["length_m"], level = (double?)e["level_m"] ?? 0, perMetre = 1, at = Place(e["at"]),
                bend = (Place(e["at"]).Flat - (aim?.at ?? new V())).Length < kNear ? null : Bends(aim, (string)e["bend"]), side = (string)e["bend"], leg = (string)e["leg"], phase = (string)e["phase"], goes = e["goes_deg"] == null ? new V() : V.Along((90 - (double)e["goes_deg"]) * Math.PI / 180), street = (string)e["track"], from = e["from"] == null ? (V?)null : Place(e["from"]).Flat, needs = (double?)e["needs_m"] ?? 0, traffic = (int?)e["traffic"] ?? 0, root = (double?)e["from_m"], old = e["open_end"] == null ? (V?)null : Place(e["open_end"]).Flat, turns = e["bend"] == null && e["from"] == null && aim?.star == null && (aim?.highway == null || !((string)e["setting"]).Contains("@A_")), way = V.Along((90 - (double)e["heading_deg"]) * Math.PI / 180)
            });
            foreach (var e in p["ends"] ?? new JArray()) if (e["height_m"] != null) d.EndArrows(e, d.ends.First(h => h.own == (string)e["setting"]));
            foreach (var e in p["joined_ends"] ?? new JArray()) if (Id.Read((string)e["joins"], out var to)) d.snapped.Add(new Handle { knob = Settings.kStub, own = (string)e["setting"], value = (double)e["length_m"], perMetre = 1, at = Place(e["at"]), bend = (Place(e["at"]).Flat - (aim?.at ?? new V())).Length < kNear ? null : Bends(aim, (string)e["bend"]), side = (string)e["bend"], leg = (string)e["leg"], phase = (string)e["phase"], turns = e["phase"] != null, aside = (double?)e["aside_m"] ?? 0, goes = e["goes_deg"] == null ? new V() : V.Along((90 - (double)e["goes_deg"]) * Math.PI / 180), street = (string)e["track"], from = e["from"] == null ? (V?)null : Place(e["from"]).Flat, needs = (double?)e["needs_m"] ?? 0, traffic = (int?)e["traffic"] ?? 0, root = (double?)e["from_m"], old = e["open_end"] == null ? (V?)null : Place(e["open_end"]).Flat, joins = to, twoWay = (string)e["two_way"], way = V.Along((90 - (double)e["heading_deg"]) * Math.PI / 180) });
            for (int i = 0; i < d.ends.Count; i++) { var h = d.ends[i]; h.still = d.snapped.Any(s => s.End[0] == h.End[0]); d.ends[i] = h; }
            foreach (var l in p["lanes"] ?? new JArray()) { P at = Place(l["at"]); V away = Place(l["away"]).Flat - at.Flat; d.lanes.Add(new Handle { knob = (bool)l["entry"] ? kEntry : kLane, track = (string)l["ramp"], value = (double)l["length_m"], perMetre = 1, at = at, pull = away * (1 / Math.Max(1e-6, away.Length)) }); }
            var taken = d.Points().Select(h => h.at.Flat).ToList();
            foreach (var l in p["lookout"] ?? new JArray())
            {
                double heading = (double)l["heading_deg"], far = (double)l["far_m"]; d.sights.Add(new Handle { knob = Lookout.kSet, own = (string)l["setting"], there = (bool?)l["there"] ?? false, value = far, perMetre = 1, at = l["beside"] == null ? Place(l["at"]) : Clear(taken, l["beside"].Select(Place).ToArray()), way = V.Along((90 - heading) * Math.PI / 180) });
            }
            foreach (var r in p["remove"]) if (Id.Read((string)r, out var id)) d.remove.Add(id);
            d.lights.AddRange(p["lights"].Select(l => (int)l)); if (p["no_lights"] is JArray dark) d.dark.AddRange(dark.Select(l => (int)l)); return d;
        }

        /// <summary>The first of these places that no other point is near, or the one with the most room.</summary>
        private static P Clear(List<V> taken, P[] places)
        {
            const double kRoom = 30; Func<P, double> room = at => Math.Min(kRoom, taken.Select(v => (v - at.Flat).Length).DefaultIfEmpty(kRoom).Min()); var best = places.OrderByDescending(room).First(); taken.Add(best.Flat); return best;
        }

        /// <summary>The place from which the end of a road counts: the crossing, or for a street that the type adds where that begins to bend.</summary>
        public V From(Handle h) => h.from ?? aim.at;
        /// <summary>How far out a place lies for the end of a road. Behind the last ramp the end can lie before the place that it counts from, and there it is less than nothing.</summary>
        public double Out(Handle h, V to) { V v = to - From(h); return h.from != null && v.Dot(h.way) < 0 ? -v.Length : v.Length; }

        private static string Bends(Aim aim, string name) => aim != null && name != null && (name.StartsWith("second", StringComparison.Ordinal) ? aim.TakesSecondBend : aim.TakesBend) ? name : null;

        /// <summary>How far from the crossing the interchange still needs the road towards one of its ends, as "A_ahead", or 0 when that is not known. Each direction has its own number (see Plan.Stub), and the larger counts.</summary>
        public double Needs(string end)
        {
            bool ahead = end.EndsWith("_ahead", StringComparison.Ordinal) != flipped; if (Sides.Is(end)) return ends.Concat(snapped).Where(e => e.End == end).Select(e => e.needs).FirstOrDefault(); string road = end.Substring(0, end.IndexOf('_')); double far = 0; if (!(rests is JObject all)) return 0;
            foreach (var x in all) if (x.Key == road || x.Key == road + "+" || x.Key == road + "-") far = Math.Max(far, ahead != x.Key.EndsWith("-", StringComparison.Ordinal) ? (double)x.Value[1] : -(double)x.Value[0]); return Math.Round(far, 1);
        }

        /// <summary>Pulling the end of a road less than this many metres to the side, or a thirtieth of how far out it is, leaves its bend alone.</summary>
        private const double kSide = 10;
        /// <summary>An end so near to the crossing has no room for a bend.</summary>
        private const double kNear = 100;

        /// <summary>The same for a leg that turns: by how much longer it gets, and by how many degrees it turns, clockwise. Less than a few metres to the side is nothing. An end that was joined can lie
        /// beside the line of its road, so there it counts from that line.</summary>
        public double Swing(Handle h, V to, out double turn, bool exact = false)
        {
            if (h.phase != null) { V to2 = to - aim.at; double side = Side(h, null), far = Out(side, to); V lies = h.goes * far + new V(h.goes.z, -h.goes.x) * side; turn = Math.Atan2(to2.x * lies.z - to2.z * lies.x, to2.Dot(lies)) * 180 / Math.PI; if (!exact && Math.Abs(turn) * Math.PI / 180 * to2.Length < kSide) turn = 0; return far - Out(Side(h, null), h.at.Flat); }
            V now = to - From(h), was = h.joins != null ? h.way * now.Length : h.at.Flat - From(h); turn = Math.Atan2(now.x * was.z - now.z * was.x, now.Dot(was)) * 180 / Math.PI; if (!exact && Math.Abs(turn) * Math.PI / 180 * now.Length < kSide) turn = 0; return now.Length - was.Length;
        }

        /// <summary>How far along its road, from beside the middle, the end of a road of a spiral lies when it is at a place: it goes round until its road leads there.</summary>
        private double Out(double side, V to) { double far = (to - aim.at).Length; return Math.Sqrt(Math.Max(1, far * far - side * side)); }
        /// <summary>How far beside the middle the road of such an end lies. live: the newest plan of this drag: where the circles found their place anew, that is different there.</summary>
        private double Side(Handle h, Drawn live)
        {
            if (live != null) foreach (var e in live.ends) if (e.own == h.own && e.phase != null) return (e.at.Flat - live.aim.at).Cross(e.goes);
            // One that is joined bends to its road, so where it lies there says nothing.
            if (h.joins != null) return h.aside;
            return (h.at.Flat - aim.at).Cross(h.goes);
        }

        /// <summary>
        /// How long the end of a road has to be to reach as far out as it is pulled. live: the newest plan of this drag, and length: how long the end was asked to be there. Where the end came out
        /// there tells how far off it still is, because its place depends on the ramps as well.
        /// </summary>
        public double Reach(Handle h, V to, Drawn live, double length)
        {
            var now = (live ?? this).ends.Where(e => e.own == h.own).Select(e => (V?)e.at.Flat).FirstOrDefault(); if (now == null) { now = h.at.Flat; length = h.value; }
            // Asked to be shorter than it can be, it counts from the shortest, or it would stay there for a while when the mouse goes out again.
            else length = Math.Max(length, (live ?? this).ends.First(e => e.own == h.own).value);
            double off = h.phase != null ? Out(Side(h, null), to) - Out(Side(h, live), now.Value) : Out(h, to) - Out(h, now.Value); return Math.Abs(off) < kReached ? length : length + off;
        }
        private const double kReached = 0.5;

        /// <summary>
        /// What pulling the end of a road does. Outwards makes it longer, sideways bends its side of the road: the end goes along on a curve from the crossing.
        /// to: where it is pulled to. bend: how much its side bends now, as in Choice, and from then on. bends: it was pulled to the side already. The result is by how much longer it gets.
        /// </summary>
        public double Pull(Handle h, V to, ref double bend, ref bool bends)
        {
            Func<V, double[]> arc = p => { var v = p - From(h); double d = Math.Max(1, v.Length), a = Math.Max(-kMostTurn, Math.Min(kMostTurn, Math.Atan2(v.Dot(new V(h.way.z, -h.way.x)), v.Dot(h.way)))); return new[] { 2 * Math.Sin(a) / d, Math.Abs(a) < 1e-6 ? d : d * a / Math.Sin(a), d }; };
            var was = arc(h.at.Flat); var now = arc(to); double longer = now[1] - was[1], turn = now[0] - was[0], side = Math.Abs(turn) * now[2] * now[2] / 2; if (h.bend == null) return (to - From(h)).Length - (h.at.Flat - From(h)).Length;
            if (side < Math.Min(kSide, now[2] / 30) && !bends) return longer; bends = true; bend += (h.Behind ? -1000 : 1000) * turn; return Math.Abs(longer) < side / 2 ? 0 : longer;
        }

        /// <summary>How much the side of a road that leaves the crossing at this end bends, as in Choice, when it goes in one curve from the crossing to a place.</summary>
        public double Arc(Handle h, V to) { V v = to - From(h); double d = Math.Max(1, v.Length), a = Math.Max(-kMostTurn, Math.Min(kMostTurn, Math.Atan2(v.Dot(new V(h.way.z, -h.way.x)), v.Dot(h.way)))); return (h.Behind ? -1000 : 1000) * 2 * Math.Sin(a) / d; }
        /// <summary>No end is pulled further round than this, in radians from the direction in which its road leaves the crossing.</summary>
        private const double kMostTurn = 1.4;

        // ---- pulling a ramp ----

        /// <summary>A ramp is pulled no further along itself than this from where it was taken, as a part of its length: on a loop the nearest place could else be on the other side.</summary>
        private const double kAlong = 0.2;
        /// <summary>How a ramp would run without a pull, in the direction of its traffic.</summary>
        internal V[] Without(string ramp)
        {
            if (pulls.TryGetValue(ramp, out var p)) return p.without; var r = new List<V>();
            foreach (var x in roads.Where(x => x.track == ramp)) { var c = new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]); int n = Math.Max(2, (int)(c.Length / 5)); for (int i = r.Count == 0 ? 0 : 1; i <= n; i++) r.Add(c.At(i / (double)n).Flat); }
            return r.ToArray();
        }

        /// <summary>
        /// The settings that take a ramp through a place: where along it, and how far aside. near: where along it it was taken, or null to find that. The nearest place of the ramp as it would run without says both.
        /// </summary>
        public void Through(string ramp, V to, bool left, double? near, out double at, out double aside)
        {
            var line = Without(ramp); at = near ?? 0.5; aside = 0; if (line.Length < 2) return; var far = new double[line.Length]; for (int i = 1; i < far.Length; i++) far[i] = far[i - 1] + (line[i] - line[i - 1]).Length; double all = far[far.Length - 1], best = 1e18;
            double from = Math.Max(RampSolver.Pull.kFirst, near == null ? 0 : near.Value - kAlong), most = Math.Min(RampSolver.Pull.kLast, near == null ? 1 : near.Value + kAlong);
            for (int i = 1; i < line.Length; i++)
            {
                V u = line[i] - line[i - 1]; double l = u.Length; if (l < 1e-6 || far[i] < from * all || far[i - 1] > most * all) continue; u = u * (1 / l);
                double s = Math.Max(Math.Max(0, from * all - far[i - 1]), Math.Min(Math.Min(l, most * all - far[i - 1]), (to - line[i - 1]).Dot(u))); V off = to - (line[i - 1] + u * s); if (off.Length >= best) continue;
                best = off.Length; at = (far[i - 1] + s) / all; aside = off.Dot(new V(u.z, -u.x)) >= 0 ? best : -best;
            }
            if (left) aside = -aside;
        }

        /// <summary>The settings that move a ramp as a whole, when the pointer has gone that way since it was taken. How far it was moved before counts as well.</summary>
        public void Along(string ramp, V by, bool left, out double aside, out double ahead)
        {
            V way; aside = ahead = 0; if (pulls.TryGetValue(ramp, out var p)) { way = p.ahead; aside = p.move.x; ahead = p.move.z; }
            else { var line = Without(ramp); if (line.Length < 2) return; double all = 0, so = 0; for (int k = 1; k < line.Length; k++) all += (line[k] - line[k - 1]).Length; int i = 1; while (i < line.Length - 1 && (so += (line[i] - line[i - 1]).Length) < all / 2) i++; way = line[i] - line[i - 1]; way = way * (1 / Math.Max(1e-6, way.Length)); }
            double right = by.Dot(new V(way.z, -way.x)); aside += left ? -right : right; ahead += by.Dot(way);
        }

        private static V Flat(JToken t) => new V((double)t[0], (double)t[1]);
        private static P Place(JToken t) => new P(new V((double)t[0], (double)t[2]), (double)t[1]);

        /// <summary>The same plan at another place on free land, turned with the player's rotation: what is shown until that place has its own.</summary>
        public Func<P, P> To(Aim there, double turned)
        {
            if (there == null || !aim.Free || !there.Free) return p => p;
            double d = (turned - rotation) * Math.PI / 180, c = Math.Cos(d), s = Math.Sin(d), up = there.ground - aim.ground; V from = aim.at, to = there.at;
            if (d == 0 && up == 0 && (to - from).Length == 0) return p => p;
            return p => { var v = p.Flat - from; return new P(to + new V(v.x * c + v.z * s, v.z * c - v.x * s), p.y + up); };
        }

        /// <summary>The same roads in the same city, to be changed a little and drawn. See Glide.</summary>
        public Drawn OnlyRoads()
        {
            var d = new Drawn { aim = aim, rotation = rotation, type = type, layers = layers, elevation = elevation, flipped = flipped }; d.nodes.AddRange(nodes); d.roads.AddRange(roads); d.remove.AddRange(remove); d.lights.AddRange(lights); d.dark.AddRange(dark); return d;
        }

        /// <summary>The same roads at another place: only for asking where they lie.</summary>
        public Drawn Moved(Func<P, P> move) { var d = new Drawn { layers = layers, elevation = elevation, type = type }; d.roads.AddRange(roads.Select(r => new Road { prefab = r.prefab, track = r.track, from = r.from, to = r.to, curve = r.curve.Select(move).ToArray(), against = r.against })); return d; }

        // ---- handles ----

        /// <summary>Which ramps show a size, by the beginning of their names.</summary>
        private static readonly Dictionary<string, string[]> s_On = new Dictionary<string, string[]>
        {
            { "outer_radius", new[] { "right" } }, { "sweep_size", new[] { "left" } }, { "flyover_radius", new[] { "left" } }, { "left_radius", new[] { "left" } }, { "around_radius", new[] { "left across", "right across" } }, { "loop_radius", new[] { "loop", "left" } },
            { "ring_radius", new[] { "ring", "dogbone" } }, { "ring_roundness", new[] { "ring" } }, { "reach", new[] { "off ", "on " } }, { "turn_radius", new[] { "off left", "on left" } }, { "slip_radius", new[] { "off right", "on right" } }, { "cd_gap", new[] { Collector.kName } }, { "cd_lead", new[] { Collector.kName } }, { "spiral_radius", new[] { "A" } }, { "climb_height", new[] { "A" } }
        };

        /// <summary>Where the sizes of the plan can be dragged: one place on each ramp, one on each piece of a ring, and one at the end of each road.</summary>
        public List<Handle> Handles() => Handles(false);
        /// <summary>All that the player can hold: the same, and on each ramp the place where it can be bent, also before it was.</summary>
        public List<Handle> Points() => Handles(true);
        private List<Handle> Handles(bool all)
        {
            var r = new List<Handle>(); var tracks = roads.GroupBy(x => x.track).ToDictionary(g => g.Key, g => g.ToList()); var other = new Dictionary<int, Func<double, P?>>();
            foreach (var u in used)
            {
                if (!s_On.TryGetValue(u.Key, out var starts)) continue;
                foreach (string start in starts)
                {
                    var on = tracks.Where(t => t.Key.StartsWith(start, StringComparison.Ordinal) && Fits(u.Key, start, t.Value) && Turns(u.Key, t.Key)).OrderBy(t => t.Key, StringComparer.Ordinal).Select(t => t.Value).ToList(); if (on.Count == 0) continue;
                    foreach (var t in on)
                    {
                        var h = On(u.Key, u.Value, t); h.track = t[0].track; if (!u.Key.StartsWith("ring", StringComparison.Ordinal) && t[0].track != "loop" && u.Key != Spiral.kRadius && u.Key != Spiral.kHeight /* both directions wind down together */) { h.own = Solver.One(u.Key, t[0].track); if (used.TryGetValue(h.own, out double alone)) h.value = alone; if (ramps.TryGetValue(h.own, out alone)) h.value = alone; }
                        // An outer ramp that goes around others is moved by where it runs: its bend follows from that.
                        if (u.Key == "outer_radius" && ramps.TryGetValue(Solver.One(Settings.kOuter, t[0].track), out double way)) { h.knob = Settings.kOuter; h.own = Solver.One(Settings.kOuter, t[0].track); h.value = way; }
                        if (h.knob != "reach" && u.Key != Collector.Lead.name && u.Key != Collector.Gap.name) other[r.Count] = by => Along(t, Long(t) / 2 + by); r.Add(h);
                    }
                    if (u.Key == "loop_radius") break; // "left" is for the types whose loops have no name of their own
                }
            }
            // Where a ramp is held.
            foreach (var u in pulls) if (Math.Abs(u.Value.came) > 0.5 && tracks.TryGetValue(u.Key, out var held)) r.Add(new Handle { knob = RampSolver.Pull.kAside, own = Solver.One(RampSolver.Pull.kAside, u.Key), track = u.Key, value = u.Value.aside, perMetre = 1, at = new P(u.Value.place, held.SelectMany(x => { var c = new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]); return Enumerable.Range(0, 9).Select(i => c.At(i / 8.0)); }).OrderBy(q => (q.Flat - u.Value.place).Length).First().y) });
            // Until then it can be taken there as well: nothing the player can hold comes only with the first drag. Taken elsewhere on its road, the point goes there.
            if (all) foreach (var t in tracks.Where(t => can.Contains(t.Key) && !(pulls.TryGetValue(t.Key, out var u) && Math.Abs(u.came) > 0.5)).OrderBy(t => t.Key, StringComparer.Ordinal))
            {
                double full = Long(t.Value), way = full * (Outer(t.Value) ? 1 - kHold : kHold); if (full < kHoldFrom || !(Along(t.Value, way) is P at)) continue;
                other[r.Count] = by => Along(t.Value, way + by); r.Add(new Handle { knob = RampSolver.Pull.kAside, own = Solver.One(RampSolver.Pull.kAside, t.Key), track = t.Key, perMetre = 1, at = at });
            }
            r.AddRange(Junctions(tracks)); r.AddRange(lanes); foreach (var b in Bends(0)) { string bend = b.bend, track = b.track; other[r.Count] = by => Bends(by).Where(x => x.bend == bend && x.track == track).Select(x => (P?)x.at).FirstOrDefault(); r.Add(b); } r.AddRange(ends); r.AddRange(snapped);
            // No point lies on another one: then the one that can stand elsewhere goes along its road. First those that bend a road: it is long and straight, and ramps have little room.
            foreach (var x in other.OrderBy(x => r[x.Key].knob == kBend ? 0 : 1).ThenBy(x => x.Key).ToList())
            {
                Func<P, double> free = at => r.Where((_, i) => i != x.Key).Select(o => (o.at.Flat - at.Flat).Length).DefaultIfEmpty(1e9).Min(); double now = free(r[x.Key].at); if (now >= kClear) continue;
                foreach (double by in s_Aside) if (x.Value(by) is P at && free(at) is double room && room > now + 1) { now = room; var h = r[x.Key]; h.at = at; r[x.Key] = h; if (room >= kClear) break; }
            }
            return r;
        }

        /// <summary>So many metres are between two points, which are 14 m wide. A point that is nearer to another one tries so many metres along its road.</summary>
        private const double kClear = 24;
        private static readonly double[] s_Aside = { 4, -4, 8, -8, 12, -12, 18, -18, 24, -24, 32, -32, 40, -40 };

        /// <summary>Where a ramp that was never pulled is held: so much of its way from the end that is farther out, so that an exit and an entry look like mirror images. A shorter ramp has no such point.</summary>
        private const double kHold = 0.27, kHoldFrom = 120;
        private bool Outer(List<Road> track) { if (aim == null) return false; double from = (track[0].curve[0].Flat - aim.at).Length, to = (track[track.Count - 1].curve[3].Flat - aim.at).Length; return to > from * 1.05 + 1; }

        private static double Long(List<Road> track) => track.Sum(x => Long(x));
        /// <summary>So many metres along a ramp, or null beyond its ends.</summary>
        private static P? Along(List<Road> track, double way) { if (way < 0) return null; foreach (var x in track) { double l = Long(x); if (way <= l) return new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]).At(l > 0 ? way / l : 0); way -= l; } return null; }

        internal const string kLane = "extra_lane", kEntry = "entry_lane", kJunction = "road_distance", kBend = "bend";

        /// <summary>Where ramps meet the crossing road: pulled along that, all of them go. One point for each side of the highway.</summary>
        private IEnumerable<Handle> Junctions(Dictionary<string, List<Road>> tracks)
        {
            if (aim == null || !used.TryGetValue(kJunction, out double value)) yield break;
            foreach (string side in new[] { "A+", "A-" })
            {
                var t = tracks.Where(x => x.Key.EndsWith(" " + side, StringComparison.Ordinal) && (x.Key.StartsWith("off", StringComparison.Ordinal) || x.Key.StartsWith("on", StringComparison.Ordinal))).OrderByDescending(x => x.Key.Contains("right")).ThenBy(x => x.Key, StringComparer.Ordinal).FirstOrDefault(); if (t.Value == null) continue;
                P at = t.Key.StartsWith("off", StringComparison.Ordinal) ? t.Value[t.Value.Count - 1].curve[3] : t.Value[0].curve[0]; V away = at.Flat - aim.at; if (away.Length < 1) continue; yield return new Handle { knob = kJunction, track = t.Key, value = value, perMetre = 1, at = at, pull = away * (1 / away.Length) };
            }
        }

        /// <summary>Halfway out on each side of a road that can bend. It always bends that side, whatever its end does (see Legs).</summary>
        /// <param name="by">So many metres further out than halfway.</param>
        private IEnumerable<Handle> Bends(double by)
        {
            Func<string, string> line = name => roads.Any(r => r.track == name + "+-") ? name + "+-" : name + "+";
            foreach (var e in ends.Where(e => e.bend != null))
            {
                double half = (e.at.Flat - aim.at).Length / 2; bool second = e.Second; P best = default(P); double near = 1e9;
                foreach (var x in roads.Where(x => Pointed.Thing(x.track) is string t && (second ? t == "B" || t == "road" : t == "A"))) for (int i = 0, n = by == 0 ? 4 : Math.Max(4, (int)Long(x)); i <= n; i++) { P p = new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]).At(i / (double)n); V v = p.Flat - aim.at; double off = (v - (e.at.Flat - aim.at) * (0.5 + by / 2 / Math.Max(1, half))).Length; if (off < near) { near = off; best = p; } }
                if (near < Math.Max(40, half * 0.5)) yield return new Handle { knob = kBend, track = second ? roads.Any(r => r.track.StartsWith("road", StringComparison.Ordinal)) ? "road" : line("B") : line("A"), bend = e.bend, way = e.way, at = best, perMetre = 1 };
            }
        }

        /// <summary>What the arrows at the road ends lead to: see Finished. A road end that nobody pulled has none.</summary>
        private readonly List<Arrow> m_EndArrows = new List<Arrow>();
        /// <summary>The longest that an end can be pulled out: see leg_length.</summary>
        private static readonly double kLongest = Settings.Generals().First(g => g.name == Settings.kStub).most;
        private void EndArrows(JToken e, Handle h)
        {
            foreach (bool up in new[] { true, false })
            {
                if (!(e[up ? "up" : "down"] is JObject w)) return; string no = (string)w["no"];
                m_EndArrows.Add(new Arrow { ramp = EndHeight.kSet + "@" + h.End, first = h.First, up = up, height = (double?)w["to_m"], off = no != null, no = no == "high" ? "HIGHEST" : no == "deep" ? "DEEPEST" : no == "steep" ? (bool?)w["full"] == true || h.value + ((int?)w["lacks_m"] ?? 0) - 10 > kLongest ? "END_FULL" : "END_STEEP" : no == "road" ? "END_ROAD" : null, lacks = (int?)w["lacks_m"] ?? 0 });
            }
        }

        /// <summary>The arrows at the ends of roads that were pulled: a little inward from the point there, in the middle between the two directions.</summary>
        public List<Arrow> EndArrows()
        {
            return m_EndArrows.Select(a =>
            {
                var h = ends.First(e => e.End == a.ramp.Substring(a.ramp.IndexOf('@') + 1)); V to = h.at.Flat - h.way * Math.Min(kAtEnd, (h.at.Flat - From(h)).Length / 2);
                var near = roads.Where(x => (h.street != null ? x.track == h.street : Pointed.Of(a, Pointed.Thing(x.track)))).GroupBy(x => x.track).Select(g => g.SelectMany(x => { var c = new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]); int n = 1 + (int)(Long(x) / 5); return Enumerable.Range(0, n + 1).Select(i => c.At(i / (double)n)); }).OrderBy(q => (q.Flat - to).Length).First()).Where(q => (q.Flat - to).Length < kAtEnd).ToList();
                a.street = h.street; a.at = near.Count == 0 ? h.at : new P(new V(near.Average(q => q.x), near.Average(q => q.z)), near.Max(q => q.y)); return a;
            }).ToList();
        }
        private const double kAtEnd = 60;

        /// <summary>The arrows at both roads. now: the order from which they lead on. Each stands beside the crossing where the sizes leave most room.</summary>
        public List<Arrow> Arrows(int now)
        {
            var r = new List<Arrow>(); var can = Solver.Find(type)?.layers; if (can != null && used.TryGetValue("dogbone", out double open) && open > 0) can = can.Where(l => l != Layers.kSecondTunnel).ToArray(); if (layers == 0 || can == null) return r; if (elevation != 0) can = can.Where(l => Layers.With(l, elevation) == l).ToArray(); var taken = Points().Select(h => h.at.Flat).ToList();
            foreach (bool first in new[] { true, false })
            {
                int up = Layers.Step(now, first, true, can), down = Layers.Step(now, first, false, can); if (up == 0 && down == 0) continue;
                var line = roads.Where(x => first ? x.track[0] == 'A' && Pointed.Highway(x.track) : x.track[0] == 'B' && Pointed.Highway(x.track) || x.track.StartsWith("road", StringComparison.Ordinal)).SelectMany(x => { var c = new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]); int n = 1 + (int)(Long(x) / 2); return Enumerable.Range(0, n + 1).Select(i => new { x.track, at = c.At(i / (double)n) }); }).ToList();
                double best = -1e9; P spot = default(P);
                // Where a highway ends further out, beside that end.
                foreach (double most in new[] { 180.0, 500 }) if (best < -1e8) foreach (var a in line)
                {
                    double far = (a.at.Flat - aim.at).Length; if (far < 60 || far > most) continue;
                    // In the middle between the two directions.
                    var p = a.at; var other = line.Where(o => o.track != a.track && (o.at.Flat - a.at.Flat).Length < 60).OrderBy(o => (o.at.Flat - a.at.Flat).Length).FirstOrDefault(); if (other != null && !a.track.StartsWith("road", StringComparison.Ordinal)) p = new P((p.Flat + other.at.Flat) * 0.5, Math.Max(p.y, other.at.y));
                    double next = taken.Select(t => (t - p.Flat).Length).DefaultIfEmpty(60).Min(), room = Math.Min(60, next) - 5 * Math.Max(0, kLeast - next) - 0.2 * far; if (room > best) { best = room; spot = p; }
                }
                if (best < -1e8) continue; taken.Add(spot.Flat);
                if (up > 0) r.Add(new Arrow { first = first, up = true, to = up, at = spot }); if (down > 0) r.Add(new Arrow { first = first, to = down, at = spot });
            }
            return r;
        }

        /// <summary>
        /// The arrows at the ramps that cross other roads, and next to it those that are for a road. asked: the level that a ramp was put on, or null.
        /// A ramp is highest halfway, so they stand there, or as near to it as the points to drag and the other arrows leave room,
        /// and not where it passes over or under another road, so that it is plain which of the two they are for.
        /// </summary>
        public List<Arrow> RampArrows(Func<string, int?> asked, List<Arrow> others)
        {
            var r = new List<Arrow>(); var taken = Points().Select(h => h.at.Flat).Concat(others.Select(a => a.at.Flat)).ToList(); var names = roads.Select(q => q.track).Distinct().ToDictionary(t => t, t => Solver.One(Stack.kLevel, t));
            var near = roads.SelectMany(q => { string name = names[q.track]; var c = new Curved(q.curve[0], q.curve[1], q.curve[2], q.curve[3]); int n = 1 + (int)(Long(q) / 10); return Enumerable.Range(0, n).Select(i => new { name, at = c.At((i + 0.5) / n).Flat }); }).ToList();
            foreach (var x in levels.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                int now = asked(x.Key) ?? x.Value[0]; bool up = now < x.Value[2], down = now > x.Value[1]; if (!up && !down) continue;
                var line = new List<P>(); foreach (var road in roads.Where(q => names[q.track] == x.Key)) { var c = new Curved(road.curve[0], road.curve[1], road.curve[2], road.curve[3]); int n = 1 + (int)(Long(road) / 5); for (int i = 0; i < n; i++) line.Add(c.At((i + 0.5) / n)); }
                if (line.Count == 0) continue; int half = line.Count / 2, end = line.Count / (line.Count < 20 ? 8 : 5); double best = -1e9, near1 = 0; P spot = line[half]; var beside = near.Where(o => o.name != x.Key).Select(o => o.at).ToList();
                for (int wide = 0; wide < 2 && (wide == 0 || near1 < kTight); wide++, end /= 2) for (int i = end; i < line.Count - end; i++) { double next = taken.Select(t => (t - line[i].Flat).Length).DefaultIfEmpty(kRoom).Min(), room = 2 * Math.Min(kRoom, next) - 5 * Math.Max(0, kLeast - next) - 0.1 * 5 * Math.Abs(i - half); room -= Math.Max(0, kBeside - beside.Select(o => (o - line[i].Flat).Length).DefaultIfEmpty(kBeside).Min()); if (room > best) { best = room; spot = line[i]; near1 = next; } } // on a short ramp also nearer to its ends
                taken.Add(spot.Flat); if (up) r.Add(new Arrow { ramp = x.Key, up = true, to = now + 1, at = spot }); if (down) r.Add(new Arrow { ramp = x.Key, to = now - 1, at = spot });
            }
            return r;
        }
        /// <summary>With so many metres to the next thing that can be clicked, an arrow has room enough.</summary>
        private const double kRoom = 32, kBeside = 40;
        /// <summary>Nearer than this a click could mean either of the two.</summary>
        private const double kLeast = 23, kTight = 20;

        /// <summary>Loops, flyovers and sweeps can have the same names. Where the type does not tell them apart: a loop turns by far more than half a circle.</summary>
        private bool Fits(string knob, string start, List<Road> track)
        {
            if (knob == "reach") return !track[0].track.StartsWith(start + "left", StringComparison.Ordinal) && !track[0].track.StartsWith(start + "right", StringComparison.Ordinal);
            char kind = start == "left" ? Mixed.Kind(Mixed.Of(type, used), track[0].track) : '\0'; if (kind != '\0') return knob == (kind == 'L' ? "loop_radius" : kind == 'F' ? "flyover_radius" : "sweep_size");
            if (start != "left" || knob != "loop_radius" && knob != "flyover_radius") return true;
            return Math.Abs(Turned(track)) > kLoop == (knob == "loop_radius");
        }

        /// <summary>Whether a ramp has a size. turned: by how much it turns.</summary>
        internal static bool Shows(string knob, string track, double turned)
        {
            if (knob.StartsWith("swing", StringComparison.Ordinal)) return track.StartsWith("left", StringComparison.Ordinal) && turned <= kLoop;
            return s_On.TryGetValue(knob, out var starts) && starts.Any(s => track.StartsWith(s, StringComparison.Ordinal) && (s != "left" || knob != "loop_radius" && knob != "flyover_radius" || turned > kLoop == (knob == "loop_radius")));
        }

        /// <summary>Between the arms of a narrow Y the ramps that go around on the outside have a bend of their own. In a wider one they bend as the other turns.</summary>
        private bool Turns(string knob, string track)
        {
            if (!track.EndsWith(" across", StringComparison.Ordinal)) return true; bool around = used.TryGetValue(Ends.kArms, out double arms) && arms < Ends.kNarrow && (track.StartsWith("left", StringComparison.Ordinal) || used.TryGetValue("outside", out double both) && both > 0.5);
            return around == (knob == "around_radius");
        }

        /// <summary>By how much a loop turns at least, and no other ramp.</summary>
        internal const double kLoop = 3.7;
        internal static double Turned(List<Road> track)
        {
            double r = 0;
            foreach (var x in track)
            {
                var c = new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]);
                for (int i = 0; i < 8; i++) { V a = c.Along(i / 8.0), b = c.Along((i + 1) / 8.0); r += Math.Atan2(a.x * b.z - a.z * b.x, a.Dot(b)); }
            }
            return r;
        }

        private Handle On(string knob, double value, List<Road> track)
        {
            // At the end on the highway for the reach, otherwise in the middle of the ramp.
            if (knob == "reach") { bool off = track[0].track.StartsWith("off", StringComparison.Ordinal) != flipped; return new Handle { knob = knob, value = value, perMetre = PerMetre(knob), at = off ? track[0].curve[0] : track[track.Count - 1].curve[3] }; }
            if (knob == Collector.Lead.name) return new Handle { knob = knob, value = value, perMetre = PerMetre(knob), at = flipped ? track[track.Count - 1].curve[3] : track[0].curve[0] }; // where it leaves the highway
            double all = track.Sum(x => Long(x)), half = all / 2; V? pull = null;
            if (knob == Collector.Gap.name)
            {
                // In the middle it lies at the crossing, so before that, and pulled to the side: away from the highway, which is on its left where traffic keeps right.
                half = all * (flipped ? 0.68 : 0.32); double to = half; foreach (var x in track) { double l = Long(x); if (to > l) { to -= l; continue; } var c = new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]); V way = c.Along(to / l), out_ = new V(way.z, -way.x); pull = out_.Dot(c.At(to / l).Flat - aim.at) < 0 ? out_ * -1 : out_; break; }
            }
            foreach (var x in track) { double l = Long(x); if (half <= l) { var at = new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]).At(l > 0 ? half / l : 0); return new Handle { pull = pull, knob = knob, value = value, perMetre = PerMetre(knob, value, at), at = at }; } half -= l; }
            return new Handle { knob = knob, value = value, perMetre = PerMetre(knob), at = track[track.Count - 1].curve[3] };
        }

        /// <summary>Most sizes are metres. A ring gets rounder when its corner is pulled in: from a square one to a circle that is about 0.4 of what the ring is larger than the bend at its corners.
        /// A sweep reaches further out halfway than where it crosses the highways, and all of it grows alike.</summary>
        private double PerMetre(string knob, double value, P at) => knob == "sweep_size" && Calm.s_Like != Calm.Like.First ? Math.Min(1, value / Math.Max(1, (at.Flat - (aim?.at ?? new V())).Length)) : PerMetre(knob);
        private double PerMetre(string knob) => knob == "ring_roundness" && used.TryGetValue("ring_size", out double size) ? -100 / Math.Max(30, 0.41 * (size - 115)) : 1;

        private static double Long(Road x) => new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]).Length;
    }
}
