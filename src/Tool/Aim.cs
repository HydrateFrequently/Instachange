using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// What the player points at: a highway that is there, a crossing of two, or a place on free land, perhaps with open ends of highways around it.
    /// </summary>
    internal sealed class Aim
    {
        /// <summary>How near the pointer has to be to a highway, how near a second one to that place, and where open ends are looked for.</summary>
        private const double kNear = 45, kAvenue = 20, kCrossing = 90, kFrom = 150, kTo = 700, kAlong = 150;

        public V at;
        /// <summary>Height of the ground there.</summary>
        public double ground;
        public Id? highway, second;
        /// <summary>A normal road that crosses the highway already, on the same level or on a bridge. The interchange takes the place of that crossing.</summary>
        public Id? crossing;
        public double t = 0.5;
        /// <summary>A junction of three roads or more that is there: how many. The interchange takes its place, and each road becomes a leg. between: the least angle between two of them.</summary>
        public int? star;
        public double between = 90;
        /// <summary>One highway with a road for each direction, and nothing else.</summary>
        public bool Plain => star == null && highway != null && second == null && crossing == null && !m_Both;
        /// <summary>The direction of the highway that is there.</summary>
        private double m_Way;
        /// <summary>Open ends that the new highways run into, and the compass directions that they give.</summary>
        public List<Id> legs { get; private set; } = new List<Id>();
        /// <summary>
        /// An open end that the player has pulled the end of a new road to. end: which one, as in Drawn.Handle.End. road: a normal road, and avenue: one that the highway of a service interchange runs into.
        /// on: the direction in which it goes on there, as an angle of the solver. An Aim is never changed once it was asked for, so each change gives a new one.
        /// </summary>
        public sealed class Link { public Id id; public string end; public V at; public double on; public bool road, avenue; }
        public IReadOnlyList<Link> links { get; private set; } = new Link[0];
        /// <summary>The player has joined or loosened ends here, so no others are looked for.</summary>
        public bool own { get; private set; }
        /// <summary>The second road lies the other way than the angle says: open ends that were found by themselves gave its direction before.</summary>
        private bool m_Over;
        /// <summary>What the player had set for the lanes when the types were taken from the plan. They stay until that changes.</summary>
        private string m_For;
        private static string For(Choice c) => $"{c.lanes} {c.avenueLanes} {c.through} {c.Joins}";
        /// <summary>Between the two directions of a highway that is there, or null.</summary>
        private double? m_Gap;
        public double? heading, secondHeading;
        /// <summary>The road type for new highways, or null for the usual. For highways that are there it is what the player wants instead, and null leaves them as they are. Of new ones the second is like the first where nothing else is said.</summary>
        public string prefab, secondPrefab;
        private bool m_Both, m_SecondBoth;
        /// <summary>What the highway or avenue that is there is like, for the lanes that the player sets for it, and its lanes in each direction. Of two highways the wider one counts. Null where nothing is there.</summary>
        public string there; public int thereLanes;
        /// <summary>It is a highway on one two-way road, or an avenue.</summary>
        public bool TwoWay { get; private set; }
        public bool IsAvenue { get; private set; }
        /// <summary>The type of the normal road that crosses the highway, or null for the usual, and the most lanes in each direction that it can have in this city.</summary>
        public string road;
        public int roadMost;

        /// <summary>On free land and joined to nothing: then a plan can be moved along with the pointer.</summary>
        public bool Free => star == null && highway == null && legs.Count == 0 && links.Count == 0;

        /// <summary>What meets here. The tile that takes the best type asks for that of a road where one crosses the highway.</summary>
        public string Joins(Choice c) => star != null || c.Many(this) ? "star" : crossing != null ? "road" : c.Joins;

        /// <summary>quick: without looking for open ends, which reads a large piece of the city.</summary>
        public static Aim At(ICity city, V p, Choice choice, bool quick = false)
        {
            var many = choice.snapRoads && (choice.type == null || choice.type.spokes > 0) ? Many(city, p) : null; if (many != null) return many;
            var over = choice.snapRoads && (choice.type == null || choice.Joins == "road") ? Crossed(city, p, choice) : null; if (over != null) return over;
            var a = new Aim { at = p, ground = city.Ground(p) }; if (choice.Joins == "road") a.Road(city, choice.roadLanes);
            if (choice.snapRoads)
            {
                var one = Highways(city, p, kNear).Select(x => Line(city, x.Key, x.Value)).FirstOrDefault(m => m != null);
                // An avenue can run through where a road crosses it. The pointer has to be on it, because there are many in a city.
                bool avenue = one == null && choice.Joins == "road"; if (avenue) one = Highways(city, p, kAvenue, Avenue).Select(x => Line(city, x.Key, x.Value, true)).FirstOrDefault(m => m != null);
                if (one != null)
                {
                    a.highway = one.mine.edge.id; a.m_Both = one.Both; a.t = one.mine.t; a.at = one.centre; a.ground = city.Ground(a.at); a.m_Way = Compass(one.dir); if (!one.Both) a.m_Gap = Math.Max(8, Math.Min(80, one.Gap));
                    Mainline two = null; if (choice.Joins == "cross") { two = Highways(city, one.centre, kCrossing).Select(x => Line(city, x.Key, x.Value)).FirstOrDefault(m => m != null && Math.Abs(m.dir.Dot(one.dir)) < 0.6); a.second = two?.mine.edge.id; a.m_SecondBoth = two != null && two.Both; }
                    if (a.second != null) a.Order(one, two);
                    a.Lanes(city, choice, one, two); return a;
                }
            }
            if (choice.snapEnds && !quick) a.Ends(city, choice);
            if (choice.Joins == "road" && choice.through != Through.Highway) { a.prefab = Single(city, choice); if (a.prefab != null) return a; }
            if (a.legs.Count == 0) a.prefab = Prefab(city, choice.lanes);
            return a;
        }

        /// <summary>
        /// A junction near the pointer where other roads meet than two that cross: three, five or more, or four that do not lie on two straight lines. Null when there is none. At least
        /// one of them has to be a highway.
        /// </summary>
        private static Aim Many(ICity city, V p)
        {
            if (Highways(city, p, kCrossing).Count == 0) return null; Star s; try { s = Star.Read(city, p, Place.kReach); s.Into(new Site()); } catch (Refusal) { return null; }
            if ((s.at - p).Length > kCrossing || s.legs.All(l => l.road)) return null; var way = s.legs.Select(l => l.heading).ToList();
            // Two highways, or a highway and a road, that run straight through are a crossing like any other: all types are for those.
            if (way.Count == 4 && Straight(s.legs[0], s.legs[2]) && Straight(s.legs[1], s.legs[3])) return null;
            return new Aim { at = s.at, ground = city.Ground(s.at), star = way.Count, between = s.legs.Select((l, i) => Choice.Turn((way[(i + 1) % way.Count] - way[i]) * 180 / Math.PI)).Min() };
        }

        private static bool Straight(Star.Leg a, Star.Leg b) => a.road == b.road && a.Both == b.Both && Math.Cos(a.heading - b.heading) < -0.9;

        /// <summary>At a crossing of two highways the place is the crossing, and which one is the first must not depend on the pointer: it would turn the order of the roads round while the player sets it.</summary>
        private void Order(Mainline one, Mainline two)
        {
            m_Apart = Choice.Turn(Compass(two.dir) - Compass(one.dir)) % 180; double cross = one.dir.Cross(two.dir); if (Math.Abs(cross) > 0.1) at = one.centre + one.dir * ((two.centre - one.centre).Cross(two.dir) / cross);
            if (Compass(two.dir) % 180 >= Compass(one.dir) % 180) return; second = one.mine.edge.id; highway = two.mine.edge.id; t = two.mine.t; m_SecondBoth = one.Both; m_Both = two.Both; m_Way = Compass(two.dir);
        }

        /// <summary>
        /// The place where a normal road crosses a highway already, for a pointer on that road not far from there, or on the highway beside it. Null when there is none,
        /// or when two highways cross and the pointer is not on the road.
        /// </summary>
        private static Aim Crossed(ICity city, V p, Choice choice)
        {
            // Mostly the pointer is on neither, and then the city is only read right around it.
            var on = Highways(city, p, kAvenue, Street.Suits).Select(x => x.Key.id).ToList(); bool fast = Highways(city, p, kNear).Count > 0; if (on.Count == 0 && !fast) return null;
            var far = new V(kAlong, kAlong); var all = city.Near(p - far, p + far); var highways = all.Where(Fast).ToList(); if (highways.Count == 0) return null;
            var found = new List<Tuple<double, Segment, Segment, double>>();
            foreach (var s in all.Where(Street.Suits)) foreach (var h in highways) if (Meet(s, h, out V at, out double t)) { double d = (at - p).Length; if (d <= (on.Count > 0 ? kAlong : kCrossing)) found.Add(Tuple.Create(d, s, h, t)); }
            foreach (var f in found.OrderBy(f => f.Item1))
            {
                var line = Line(city, f.Item3, f.Item4); if (line == null) continue; Street street; try { street = new Street(city, f.Item2.id, line, "", Place.kReach); } catch (Refusal) { continue; }
                bool mine = on.Any(street.old.edges.Contains); if (!mine && (!fast || f.Item1 > kCrossing)) continue;
                // Two highways that cross beside it are the better place for the best type, unless the road itself is pointed at.
                if (!mine && choice.type == null && Highways(city, line.centre, kCrossing).Select(x => Line(city, x.Key, x.Value)).Any(m => m != null && Math.Abs(m.dir.Dot(line.dir)) < 0.6)) return null;
                var a = new Aim { at = street.at, ground = city.Ground(street.at), highway = f.Item3.id, t = f.Item4, crossing = f.Item2.id, m_Both = line.Both, m_Way = Compass(line.dir) }; a.Lanes(city, choice, line, null); return a;
            }
            return null;
        }

        /// <summary>Whether a road and a highway cross, and where: at a node that they share, or one above the other. t: the place on the highway.</summary>
        private static bool Meet(Segment road, Segment highway, out V at, out double t)
        {
            foreach (bool first in new[] { true, false }) { var n = first ? highway.start : highway.end; if (!n.Equals(road.start) && !n.Equals(road.end)) continue; t = first ? 0 : 1; at = highway.curve.At(t).Flat; return true; }
            const int k = 12; at = default; t = 0; double lo = 1e9, hi = -1e9, left = 1e9, right = -1e9; var a = Enumerable.Range(0, k + 1).Select(i => road.curve.At(i / (double)k).Flat).ToArray();
            foreach (var v in a) { lo = Math.Min(lo, v.z); hi = Math.Max(hi, v.z); left = Math.Min(left, v.x); right = Math.Max(right, v.x); }
            var h = highway.curve; var c = new[] { h.a, h.b, h.c, h.d }; if (c.Max(q => q.x) < left || c.Min(q => q.x) > right || c.Max(q => q.z) < lo || c.Min(q => q.z) > hi) return false;
            var b = Enumerable.Range(0, k + 1).Select(i => h.At(i / (double)k).Flat).ToArray(); for (int i = 1; i <= k; i++) for (int j = 1; j <= k; j++) if (Street.Cross(a[i - 1], a[i], b[j - 1], b[j], out at)) { h.Distance(at, out t); return true; }
            return false;
        }

        /// <summary>A highway, and no ramp: with one lane in one direction it is one.</summary>
        internal static bool Fast(Segment s) => !s.owned && s.type.highway && (s.type.oneway ? s.type.lanes >= 2 : s.Both);

        internal static bool Avenue(Segment s) => !s.owned && !s.type.highway && s.Both;

        /// <summary>The two-way road that a new highway closes into, or null when the city has none of that kind yet.</summary>
        private static string Single(ICity city, Choice c)
        {
            if (c.through == Through.Single) return city.Roads.Where(r => r.highway && !r.oneway && r.lanes == 2).OrderBy(r => r.name == "Highway Twoway - 2 lanes" ? 0 : 1).ThenBy(r => r.cost).FirstOrDefault()?.name;
            return Enumerable.Range(Choice.kLeastLanes, Choice.kRoads.Length - 1).Where(n => city.Roads.Any(r => r.name == Choice.kRoads[n - 1])).OrderBy(n => Math.Abs(n - c.avenueLanes)).Select(n => Choice.kRoads[n - 1]).FirstOrDefault();
        }

        /// <summary>Highways, or what is asked for, within some metres, the nearest first, with the place on them.</summary>
        private static List<KeyValuePair<Segment, double>> Highways(ICity city, V p, double near, Func<Segment, bool> kind = null)
        {
            var far = new V(near, near); var r = new List<Tuple<double, Segment, double>>();
            foreach (var s in city.Near(p - far, p + far))
            {
                if (!(kind ?? Fast)(s)) continue;
                double d = s.curve.Distance(p, out double t); if (d <= near) r.Add(Tuple.Create(d, s, t));
            }
            return r.OrderBy(x => x.Item1).Select(x => new KeyValuePair<Segment, double>(x.Item2, x.Item3)).ToList();
        }

        /// <summary>The highway with both its directions, or null when it has only one.</summary>
        internal static Mainline Line(ICity city, Segment s, double t, bool avenue = false) { try { return new Mainline(city, s.id, t, "highway", avenue); } catch (Refusal) { return null; } }

        /// <summary>Reads the lanes of what is there. Its road type changes only where the player has moved the slider. The two are as they were found; by now they may count the other way round (Order).</summary>
        private void Lanes(ICity city, Choice choice, Mainline one, Mainline two)
        {
            Func<Mainline, int> each = m => m == null ? 0 : m.Both ? Math.Max(m.mine.edge.ahead, m.mine.edge.back) : m.mine.edge.type.lanes; Func<Mainline, string> kind = m => m == null ? "" : !m.mine.edge.type.highway ? "avenue" : m.Both ? "two-way" : "one-way";
            thereLanes = Math.Max(each(one), each(two)); IsAvenue = kind(one) == "avenue"; TwoWay = kind(one) == "two-way" && kind(two) != "one-way"; there = string.Join(" ", new[] { kind(one) + each(one), kind(two) + each(two) }.OrderBy(x => x, StringComparer.Ordinal));
            if (!(choice.Moved(this) is int n)) return; bool swapped = !highway.Value.Equals(one.mine.edge.id);
            Func<Mainline, string> type = m => { if (m == null) return null; string t = Kind(city, kind(m), n); return t == m.mine.edge.type.name ? null : t; }; prefab = type(swapped ? two : one); secondPrefab = type(swapped ? one : two);
        }

        /// <summary>The road type for a highway or avenue that is there with another number of lanes in each direction. A two-way highway stays one while the game has it that wide.</summary>
        private static string Kind(ICity city, string kind, int lanes)
        {
            if (kind == "avenue") return Enumerable.Range(Choice.kLeastLanes, Choice.kRoads.Length - 1).Where(n => city.Roads.Any(r => r.name == Choice.kRoads[n - 1])).OrderBy(n => Math.Abs(n - lanes)).Select(n => Choice.kRoads[n - 1]).FirstOrDefault();
            var both = kind == "two-way" ? city.Roads.Where(r => r.highway && !r.oneway && r.lanes == 2 * lanes).OrderBy(r => r.name == $"Highway Twoway - {2 * lanes} lanes" ? 0 : 1).ThenBy(r => r.cost).FirstOrDefault() : null; return both?.name ?? Prefab(city, Math.Max(Choice.kLeastLanes, lanes));
        }

        /// <summary>The road type for new highways with so many lanes, or the one with the nearest number.</summary>
        private static string Prefab(ICity city, int lanes)
        {
            string name = $"Highway Oneway - {lanes} lane{(lanes > 1 ? "s" : "")}"; var known = city.Roads.FirstOrDefault(r => r.name == name); if (known != null) return known.name;
            return city.Roads.Where(r => r.highway && r.oneway && r.lanes >= Choice.kLeastLanes).OrderBy(r => Math.Abs(r.lanes - lanes)).ThenBy(r => r.cost).FirstOrDefault()?.name;
        }

        /// <summary>Picks the unlocked road with so many lanes in each direction, or the one with the nearest number.</summary>
        private void Road(ICity city, int lanes)
        {
            var known = Enumerable.Range(1, Choice.kRoads.Length).Where(n => city.Roads.Any(r => r.name == Choice.kRoads[n - 1])).ToList(); if (known.Count == 0) return;
            roadMost = known.Last(); road = Choice.kRoads[known.OrderBy(n => Math.Abs(n - lanes)).First() - 1];
        }

        // ---- open ends ----

        private void Ends(ICity city, Choice choice)
        {
            string joins = choice.Joins; bool avenue = choice.OnAvenue(this);
            var found = new List<Tuple<double, V, Id>>(); var far = new V(kTo, kTo);
            foreach (var s in city.Near(at - far, at + far))
            {
                if (avenue ? !Avenue(s) : !Fast(s)) continue;
                foreach (bool start in new[] { true, false })
                {
                    var n = city.Node(start ? s.start : s.end); if (n.border || n.ends.Count != 1) continue;
                    var v = n.at.Flat - at; double d = v.Length; if (d < kFrom || d > kTo) continue;
                    var u = v * (1 / d); var away = s.curve.Along(start ? 0 : 1) * (start ? 1 : -1); if (away.Dot(u) < 0.8) continue; // it has to come towards the place
                    found.Add(Tuple.Create(d, u, s.id));
                }
            }
            // The nearest in each direction: the other carriageway ends beside it.
            var ways = new List<KeyValuePair<V, Id>>();
            foreach (var f in found.OrderBy(f => f.Item1)) if (ways.All(w => w.Key.Dot(f.Item2) < 0.7) && city.Segment(f.Item3) is Segment s && Line(city, s, 0.5, avenue) != null) ways.Add(new KeyValuePair<V, Id>(f.Item2, f.Item3));
            if (ways.Count == 0) return;
            // Two that face each other are the highway that runs through.
            int first = Enumerable.Range(0, ways.Count).Where(i => ways.Any(o => o.Key.Dot(ways[i].Key) < -0.9)).DefaultIfEmpty(0).First(); var way = ways[first].Key;
            heading = Compass(way); legs.Add(ways[first].Value);
            foreach (var w in ways)
            {
                double c = w.Key.Dot(way); if (w.Value.Equals(ways[first].Value)) continue;
                if (c < -0.9) { legs.Add(w.Value); continue; }
                if (joins == "road" || Math.Abs(c) > 0.5 || secondHeading != null && (joins == "end" || Math.Abs(Math.Cos((Compass(w.Key) - secondHeading.Value) * Math.PI / 180)) < 0.9)) continue;
                legs.Add(w.Value); secondHeading = secondHeading ?? Compass(w.Key);
            }
        }

        /// <summary>
        /// The same place where the open ends that were found by themselves are the player's own, so that each can be loosened: the directions that they gave are set in the choice, and the
        /// roads keep their types. plan: the one that is shown for it.
        /// </summary>
        public Aim Own(Drawn plan, Choice c)
        {
            var r = (Aim)MemberwiseClone(); r.own = true; if (!own) r.m_For = For(c); if (own || heading == null) return r;
            double along = heading.Value, across = secondHeading ?? Choice.Turn(along + c.angle + (c.Flipped ? 180 : 0)), apart = Choice.Turn(across - along);
            c.Bend(false, 0); if (secondHeading != null) c.Bend(true, 0); c.rotation = along; c.angle = Math.Round(apart % 180, 2); c.spokes = Choice.kUsualSpokes; r.m_Over = apart >= 180; r.heading = r.secondHeading = null; r.legs = new List<Id>();
            // A two-way highway may be parted around the interchange. What it is, the ends that it joins say.
            Func<char, string> kind = way => { var both = plan.snapped.Where(h => h.End[0] == way).Select(h => h.twoWay).Distinct().ToList(); return both.Count == 1 && both[0] != null ? both[0] : plan.roads.Where(x => x.track == way + "+").GroupBy(x => x.prefab).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault(); };
            if (c.Joins != "road" || c.through == Through.Highway || prefab == null)
            {
                r.prefab = kind('A') ?? prefab; r.secondPrefab = c.Joins == "road" ? null : kind('B'); if (r.secondPrefab == r.prefab) r.secondPrefab = null;
                int lanes = r.prefab == null || r.prefab.Contains("Twoway") ? 0 : r.prefab.Where(char.IsDigit).Select(x => x - '0').FirstOrDefault(); if (lanes >= Choice.kLeastLanes) c.SetLanes(lanes, false);
            }
            r.m_For = For(c);
            r.links = plan.snapped.Select(h => new Link { id = h.joins.Value, end = h.End, at = h.at.Flat, on = Math.Atan2(h.at.Flat.z - at.z, h.at.Flat.x - at.x), road = c.Joins == "road" && !h.First, avenue = h.First && c.OnAvenue(this) }).ToArray(); return r;
        }
        public Aim With(Link link) { var r = Without(link.end); r.links = r.links.Concat(new[] { link }).ToArray(); return r; }
        public Aim Without(string end) { var r = (Aim)MemberwiseClone(); r.own = true; r.links = links.Where(l => l.end != end).ToArray(); return r; }
        /// <summary>This place was looked at again, after another setting: what the player has joined stays, as far as it is still the same kind of road.</summary>
        public Aim Keep(Aim was, Choice c)
        {
            if (!was.own || star != null || second != null || crossing != null || heading != null || !Equals(highway, was.highway)) return this;
            var r = (Aim)MemberwiseClone(); r.own = true; r.m_Over = was.m_Over; r.m_For = For(c); if (r.m_For == was.m_For) r.prefab = was.prefab; if (r.prefab == was.prefab) r.secondPrefab = was.secondPrefab; r.links = was.links.Where(l => l.road == (c.Joins == "road" && l.end[0] != 'A') && l.avenue == (l.end[0] == 'A' && c.OnAvenue(this))).ToArray(); return r;
        }

        public static double Compass(V way) => Choice.Turn(90 - Math.Atan2(way.z, way.x) * 180 / Math.PI);

        /// <summary>The direction from which the spokes count, on the compass.</summary>
        public double First(Choice c) => highway == null ? c.rotation : (m_Way >= 180 ? m_Way - 180 : m_Way) + (c.Flipped ? 180 : 0);

        /// <summary>The angle between two highways that are there.</summary>
        private double? m_Apart;
        /// <summary>By how many degrees the crossing is off a right angle: that of the highways that are there, or the one that the player has set.</summary>
        public static double Slant(Aim aim, Choice c) => Math.Abs(Crossing(aim, c) - 90);
        private static double Crossing(Aim aim, Choice c) => aim?.m_Apart ?? (aim?.secondHeading == null || aim.heading == null && aim.highway == null ? c.angle : Choice.Turn(aim.secondHeading.Value - (aim.heading ?? aim.m_Way)) % 180);

        private static readonly string[] s_Kept = { "junction", "type", "seconds", "settings", "flip", "swapped", "bend_radius", "bend_behind_radius", "second_bend_radius", "second_bend_behind_radius", "crossing_road", "prefab", "second_prefab", "carriageway_gap" };
        /// <summary>A question for this place, as one for the same interchange alone in the open, always at the same spot and turned the same way: with the angle and the lanes that it has here.</summary>
        public JObject Open(JObject q, Choice c)
        {
            var o = new JObject(q.Properties().Where(x => s_Kept.Contains(x.Name)).Select(x => new JProperty(x.Name, x.Value.DeepClone()))); double? to = (double?)q["second_heading_deg"], from = (double?)q["heading_deg"] ?? (highway == null ? (double?)null : m_Way % 180);
            o["at"] = new JArray(0, 0); o["heading_deg"] = 0; o["second_heading_deg"] = Math.Round(Choice.Turn(to != null && from != null ? to.Value - from.Value : Crossing(this, c)), 2);
            if (o["prefab"] == null && there != null) o["prefab"] = there; if (m_Gap != null) o["carriageway_gap"] = Math.Round(Math.Max(20, Math.Min(80, m_Gap.Value)), 1); return o;
        }

        /// <summary>Whether the player's angle and lanes count here, or the highways that are there have both already.</summary>
        public bool TakesAngle => TakesSecondBend && links.All(l => l.end[0] == 'A');
        /// <summary>Whether the first road and the second one can bend: only new ones that do not run into an open end.</summary>
        public bool TakesBend => star == null && highway == null && heading == null;
        /// <summary>Whether the first highway can be laid as the arms of a Y: only a new one that joins nothing.</summary>
        public bool TakesArms => TakesBend && links.All(l => l.end[0] != 'A');
        public bool TakesSecondBend => star == null && second == null && crossing == null && secondHeading == null;
        public bool TakesLanes(Choice c) => star == null && (there != null ? !c.Many(this) : prefab != null && (c.Joins != "road" || c.through != Through.Single));

        /// <summary>Puts the place into a question.</summary>
        public void Tell(JObject q, Choice c)
        {
            // In a question a bend is a radius, above 0 to the left.
            Func<double, double> radius = b => b == 0 ? 0 : Math.Round(-1000 / b, 1);
            foreach (bool second in new[] { false, true })
            {
                if (!(second ? TakesSecondBend : TakesBend) || star != null || c.Many(this)) continue; string name = second ? "second_bend" : "bend"; double ahead = c.BendOf(second, false);
                if (ahead != 0) q[name + "_radius"] = radius(ahead); if (c.Split(second)) q[name + "_behind_radius"] = radius(c.BendOf(second, true));
            }
            double along; if (star != null) { q["star"] = new JArray(Math.Round(at.x, 1), Math.Round(at.z, 1)); return; }
            if (c.Many(this))
            {
                if (road != null) q["crossing_road"] = road; bool there = highway != null; along = First(c);
                if (there) { q["highway"] = highway.Value.ToString(); q["t"] = Math.Round(t, 4); } else { q["at"] = new JArray(at.x, at.z); if (c.gap != null) q["carriageway_gap"] = c.gap.Value; if (prefab != null) q["prefab"] = prefab; }
                q["spokes"] = new JArray(c.Spokes().Where(s => !there || s.Value).Select(s => new JObject { ["heading_deg"] = Math.Round(Choice.Turn(along + s.Key), 2), ["road"] = s.Value })); return;
            }
            if (road != null) q["crossing_road"] = road;
            if (highway != null)
            {
                q["highway"] = highway.Value.ToString(); q["t"] = Math.Round(t, 4);
                if (prefab != null) q["prefab"] = prefab; if (second != null && secondPrefab != null) q["second_prefab"] = secondPrefab;
                if (crossing != null) { q["existing_road"] = crossing.Value.ToString(); return; }
                if (second != null) { q["second_highway"] = second.Value.ToString(); return; }
                // Which way the traffic runs on the carriageway that is nearer must not matter, so the angle counts from the half of the compass that begins in the north.
                along = m_Way; if (along >= 180) along -= 180;
                q["second_heading_deg"] = Math.Round(Choice.Turn(along + c.angle + (c.Flipped ? 180 : 0)), 2); Join(q, c, m_Gap ?? kGap);
            }
            else
            {
                q["at"] = new JArray(at.x, at.z); along = heading ?? c.rotation; q["heading_deg"] = Math.Round(along, 2);
                q["second_heading_deg"] = Math.Round(secondHeading ?? Choice.Turn(along + c.angle + (heading != null && c.Flipped || m_Over ? 180 : 0)), 2);
                if (legs.Count > 0) q["legs"] = new JArray(legs.Select(l => new JObject { ["highway"] = l.ToString() }));
                if (c.gap != null && legs.Count == 0) q["carriageway_gap"] = c.gap.Value; Join(q, c, c.gap ?? kGap); if (secondPrefab != null && prefab != null) q["second_prefab"] = secondPrefab;
            }
            // A new highway that meets one that is there is like that one.
            if (highway == null && prefab != null) q["prefab"] = prefab;
        }

        /// <summary>Between the two directions of a new highway, when nobody says it.</summary>
        private const double kGap = 24;
        /// <summary>Puts the ends that the player has joined into a question. A leg could change the gap of its whole highway, so that is given: only the leg itself follows.</summary>
        private void Join(JObject q, Choice c, double gap)
        {
            if (links.Count == 0) return; q["legs"] = new JArray(links.Select(l => new JObject { [l.road ? "road" : "highway"] = l.id.ToString() })); q["carriageway_gap"] = Math.Round(gap, 2);
        }

        /// <summary>The same place with whatever is joined there: a plan for one can still be shaped at the other.</summary>
        public bool Near(Aim o) => o != null && star == o.star && Equals(highway, o.highway) && Equals(second, o.second) && Equals(crossing, o.crossing) && (at - o.at).Length < 5;

        /// <summary>What the player has joined, as text, to see whether something has changed.</summary>
        public string Told() => own ? "joined " + m_Over + string.Join(" ", links.Select(l => " " + l.end + " " + l.id).OrderBy(l => l, StringComparer.Ordinal)) : "";

        /// <summary>The same place, as far as a plan for it is concerned.</summary>
        public bool Same(Aim o)
        {
            if (star != null || o?.star != null) return o != null && star == o.star && (at - o.at).Length < 5;
            if (o != null && crossing != null && o.crossing != null) return (at - o.at).Length < 5 && prefab == o.prefab; // the same crossing can be found from any road at it
            if (o != null && second != null && o.second != null) return (at - o.at).Length < 15 && prefab == o.prefab && secondPrefab == o.secondPrefab;
            if (o == null || !Equals(crossing, o.crossing) || !Equals(highway, o.highway) || !Equals(second, o.second) || prefab != o.prefab || road != o.road || !legs.SequenceEqual(o.legs) || m_Over != o.m_Over || secondPrefab != o.secondPrefab || !links.Select(l => l.end + l.id).OrderBy(l => l, StringComparer.Ordinal).SequenceEqual(o.links.Select(l => l.end + l.id).OrderBy(l => l, StringComparer.Ordinal))) return false;
            return (at - o.at).Length < 2;
        }
    }
}
