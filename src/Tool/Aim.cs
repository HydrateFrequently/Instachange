using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// What the player points at: a highway that is there, a crossing of two, or a place on free land.
    /// </summary>
    internal sealed class Aim
    {
        /// <summary>How near the pointer has to be to a highway, and how near a second one to that place.</summary>
        private const double kNear = 45, kAvenue = 20, kCrossing = 90, kAlong = 150;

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
        private double m_Way, m_SecondWay;
        /// <summary>
        /// An open end that the player has pulled the end of a new road to. end: which one, as in Drawn.Handle.End. road: a normal road, and avenue: one that the highway of a service interchange runs into.
        /// on: the direction in which it goes on there, as an angle of the solver. An Aim is never changed once it was asked for, so each change gives a new one.
        /// </summary>
        public sealed class Link { public Id id; public string end; public V at; public double on, y; public bool road, avenue;
            /// <summary>The leg that bends into it with everything beside it, or null: so the arm of a Y joins and stays an arm. Its name is not always that of its end: with traffic on the left the two arms change places.</summary>
            public string leg;
            /// <summary>How many degrees lay between the two arms of the Y when this one was joined.</summary>
            public double? arms;
            /// <summary>For the open end of a road that is there: from where on what is new bends, see Drawn.Handle.root. Null for all others.</summary>
            public double? root; }
        public IReadOnlyList<Link> links { get; private set; } = new Link[0];
        /// <summary>Ends were joined or loosened here, so no others join by themselves.</summary>
        public bool own { get; private set; }
        /// <summary>What the player had set for the lanes when the types were taken from the plan. They stay until that changes.</summary>
        private string m_For;
        private static string For(Choice c) => $"{c.lanes} {c.avenueLanes} {c.through} {c.one} {c.turned} {c.Joins}";
        /// <summary>Between the two directions of a highway that is there, or null.</summary>
        private double? m_Gap;
        /// <summary>The road type for new highways, or null for the usual. For highways that are there it is what the player wants instead, and null leaves them as they are. Of new ones the second is like the first where nothing else is said.</summary>
        public string prefab, secondPrefab;
        /// <summary>For those with more lanes one way: these run against the direction of a new one. Of one that is there they run towards the half of the compass that begins in the south, and not the one from the north.</summary>
        public bool turned, secondTurned;
        /// <summary>What the highway can be here, and what it is now or will be, or null where it is none.</summary>
        public IReadOnlyList<Width> widths { get; private set; } = new Width[0];
        public Width width { get; private set; }
        /// <summary>The highway has more lanes one way. Which way: along the road from the south, or a new one's own direction.</summary>
        public bool Uneven => width != null && width.Uneven;
        /// <summary>The slider for the highway counts here. An avenue has one of its own.</summary>
        public bool TakesWidth(Choice c) => star == null && width != null && !c.Many(this) && !c.OnAvenue(this) && !IsAvenue;
        private bool m_Both, m_SecondBoth;
        /// <summary>The highway here has both directions on one road, and another such road runs right beside it.</summary>
        public bool doubled;
        /// <summary>What the highway or avenue that is there is like, for the lanes that the player sets for it, and its lanes in each direction. Of two highways the wider one counts. Null where nothing is there.</summary>
        public string there; public int thereLanes;
        /// <summary>The two-way highway that is there, or null, and its step on the slider. Of two the one with more lanes.</summary>
        private string thereOne;
        public Width thereWidth { get; private set; }
        /// <summary>The road types of the first and the second highway that are there, or null. Only for the shape in the open: at the place itself the roads are just there.</summary>
        private string m_Like, m_LikeSecond;
        /// <summary>It is a highway on one two-way road, or an avenue.</summary>
        public bool TwoWay { get; private set; }
        public bool IsAvenue { get; private set; }
        /// <summary>The type of the normal road that crosses the highway, or null for the usual, and the most lanes in each direction that it can have in this city.</summary>
        public string road;
        public int roadMost;

        /// <summary>The place of a spiral: it stands alone, so there is no second road, no angle and no road to bend.</summary>
        private bool m_Alone;

        /// <summary>On free land and joined to nothing: then a plan can be moved along with the pointer.</summary>
        public bool Free => star == null && highway == null && links.Count == 0;

        /// <summary>What meets here. The tile that takes the best type asks for that of a road where one crosses the highway.</summary>
        public string Joins(Choice c) => star != null || c.Many(this) ? "star" : crossing != null ? "road" : c.Joins;

        private static bool Single(Choice c) => c.Joins == Spiral.kJoins;

        /// <summary>last: where it pointed before, or null. Between the two directions of a highway the one that was taken stays until the pointer is well over the middle, because the whole interchange turns around with it.</summary>
        public static Aim At(ICity city, V p, Choice choice, Aim last = null) => Where(Paired.Of(city), p, choice, last).Facing(choice, last);
        private static Aim Where(Paired city, V p, Choice choice, Aim last)
        {
            var a = Look(city, p, choice, last); var all = Width.All(city); a.widths = a.there == null || a.TwoWay ? all : all.Where(w => w.one == null).ToList(); // a pair of roads stays one
            if (a.star != null || a.IsAvenue || choice.OnAvenue(a) || a.widths.Count == 0) return a; Func<string, Width> of = name => name == null ? null : a.widths[Width.Of(a.widths, city.Named(name, out _))];
            if (a.there != null) a.thereWidth = of(a.thereOne) ?? Width.Apart(a.widths, a.thereLanes); a.width = a.there == null ? of(a.prefab) : choice.Moved(a) == null ? a.thereWidth : of(a.prefab ?? a.secondPrefab) ?? a.thereWidth; return a;
        }

        private static Aim Look(Paired city, V p, Choice choice, Aim last)
        {
            var many = choice.snapRoads && (choice.type == null || choice.type.spokes > 0) ? Many(city, p) : null; if (many != null) return many;
            var over = choice.snapRoads && (choice.type == null || choice.Joins == "road") ? Crossed(city, p, choice) : null; if (over != null) return over;
            var a = new Aim { at = p, ground = city.Ground(p), m_Alone = Single(choice) }; if (choice.Joins == "road") a.Road(city, choice.roadLanes);
            if (choice.snapRoads && !a.m_Alone)
            {
                var one = Highways(city, p, kNear).Select(x => Line(city, x.Key, x.Value)).FirstOrDefault(m => m != null);
                if (one != null && last?.highway != null && Math.Cos((Compass(one.dir) - last.m_Way) * Math.PI / 180) < -0.7 && Math.Abs((p - one.centre).Cross(one.dir)) < kOver)
                    one = Highways(city, p, kNear).Select(x => Line(city, x.Key, x.Value)).FirstOrDefault(m => m != null && Math.Cos((Compass(m.dir) - last.m_Way) * Math.PI / 180) > 0.7 && (m.centre - one.centre).Length < kNear) ?? one;
                // An avenue can run through where a road crosses it. The pointer has to be on it, because there are many in a city.
                bool avenue = one == null && choice.Joins == "road"; if (avenue) one = Highways(city, p, kAvenue, Avenue).Select(x => Line(city, x.Key, x.Value, true)).FirstOrDefault(m => m != null);
                if (one != null)
                {
                    a.highway = one.mine.edge.id; a.m_Both = one.Both; a.t = city.Place(one.mine.edge.id, one.mine.t); a.at = one.centre; a.ground = city.Ground(a.at); a.m_Way = Compass(one.dir); a.doubled = one.Both && !avenue && Highways(city, one.centre, kDoubled, s => Fast(s) && s.Both && !s.id.Equals(one.mine.edge.id)).Any(x => (x.Key.curve.At(x.Value).Flat - one.centre).Length > kApart && Math.Abs(x.Key.curve.Along(x.Value).Dot(one.dir)) > 0.94); if (!one.Both) a.m_Gap = Math.Max(8, Math.Min(80, one.Gap));
                    Mainline two = null; if (choice.Joins == "cross") { two = Highways(city, one.centre, kCrossing).Select(x => Line(city, x.Key, x.Value)).FirstOrDefault(m => m != null && Math.Abs(m.dir.Dot(one.dir)) < 0.6); a.second = two?.mine.edge.id; a.m_SecondBoth = two != null && two.Both; if (two != null) a.m_SecondWay = Compass(two.dir); }
                    if (a.second != null) a.Order(city, one, two);
                    a.Lanes(city, choice, one, two); return a;
                }
            }
            if (choice.OnAvenue(a)) a.prefab = Broad(city, choice.avenueLanes); else if (choice.one != null) { a.prefab = Single(city, choice.one, choice.LanesAt(a)); a.turned = choice.turned; } if (a.prefab != null) return a;
            a.prefab = Prefab(city, choice.HighwayLanes);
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
        private void Order(ICity city, Mainline one, Mainline two)
        {
            m_Apart = Choice.Turn(Compass(two.dir) - Compass(one.dir)) % 180; double cross = one.dir.Cross(two.dir); if (Math.Abs(cross) > 0.1) at = one.centre + one.dir * ((two.centre - one.centre).Cross(two.dir) / cross);
            if (Compass(two.dir) % 180 >= Compass(one.dir) % 180) return; second = one.mine.edge.id; highway = two.mine.edge.id; t = Paired.Of(city).Place(two.mine.edge.id, two.mine.t); m_SecondBoth = one.Both; m_Both = two.Both; m_Way = Compass(two.dir); m_SecondWay = Compass(one.dir);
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
                var a = new Aim { at = street.at, ground = city.Ground(street.at), highway = f.Item3.id, t = Paired.Of(city).Place(f.Item3.id, f.Item4), crossing = f.Item2.id, m_Both = line.Both, m_Way = Compass(line.dir) }; a.Lanes(city, choice, line, null); return a;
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

        /// <summary>The two-way highway of this name, or the most like it that the city has. Null when it has none.</summary>
        private static string Single(ICity city, string name, int most)
        {
            var all = Width.All(city).Where(w => w.one != null).ToList(); return all.Any(w => w.one == name) || city.Roads.Any(r => r.name == name) ? name : all.OrderBy(w => Math.Abs(w.more - most)).ThenBy(w => w.less).FirstOrDefault()?.one;
        }

        /// <summary>The avenue with so many lanes in each direction, or the one with the nearest number, or null when the city has none yet.</summary>
        private static string Broad(ICity city, int lanes) => Enumerable.Range(Choice.kLeastLanes, Choice.kRoads.Length - 1).Where(n => city.Roads.Any(r => r.name == Choice.kRoads[n - 1])).OrderBy(n => Math.Abs(n - lanes)).Select(n => Choice.kRoads[n - 1]).FirstOrDefault();

        /// <summary>From and up to so many metres another two-way highway is beside this one, and not the next piece of it.</summary>
        private const double kApart = 8, kDoubled = 60;

        /// <summary>So many metres over the middle of a highway it turns around.</summary>
        private const double kOver = 6;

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
        internal static Mainline Line(ICity city, Segment s, double t, bool avenue = false, bool end = false) { try { return new Mainline(city, s.id, t, "highway", avenue, end ? Mainline.kNearEnd : Mainline.kNear); } catch (Refusal) { return null; } }

        /// <summary>Reads the lanes of what is there. Its road type changes only where the player has moved the slider. The two are as they were found; by now they may count the other way round (Order).</summary>
        private void Lanes(ICity city, Choice choice, Mainline one, Mainline two)
        {
            Func<Mainline, int> each = m => m == null ? 0 : m.Both ? Math.Max(m.mine.edge.ahead, m.mine.edge.back) : m.mine.edge.type.lanes, less = m => m.Both ? Math.Min(m.mine.edge.ahead, m.mine.edge.back) : each(m);
            Func<Mainline, string> kind = m => m == null ? "" : !m.mine.edge.type.highway ? "avenue" : m.Both ? "two-way" : "one-way", like = m => m == null ? "0" : kind(m) + (less(m) != each(m) ? less(m) + "+" : "") + each(m);
            thereLanes = Math.Max(each(one), each(two)); IsAvenue = kind(one) == "avenue"; TwoWay = kind(one) == "two-way" && kind(two) != "one-way"; there = string.Join(" ", new[] { like(one), like(two) }.OrderBy(x => x, StringComparer.Ordinal));
            bool swapped = !highway.Value.Equals(one.mine.edge.id); if (swapped) { var o = one; one = two; two = o; } Func<Mainline, string> now = m => m?.mine.edge.type.name; m_Like = now(one); m_LikeSecond = now(two); if (TwoWay) thereOne = now(each(two) > each(one) ? two : one);
            // The wider direction of one that is there, by the half of the compass that it leads to. One that is even has none, and then it is as on a new road to the north.
            Func<Mainline, bool> south = m => m != null && m.Both && less(m) != each(m) && Compass(m.dir) >= 180 == m.mine.edge.ahead > m.mine.edge.back; bool turns = choice.Turns(this); turned = south(one) != turns; secondTurned = two != null && south(two) != turns;
            if (!(choice.Moved(this) is int n)) return; bool step = choice.Step(this, out string road); var to = road == null ? null : city.Named(road, out _);
            Func<Mainline, string> type = m => { if (m == null) return null; string t = step && kind(m) != "avenue" ? to != null && TwoWay ? to.Most == each(m) && to.lanes == each(m) + less(m) ? m.mine.edge.type.name : road : Prefab(city, Math.Max(Choice.kLeastLanes, n)) : Kind(city, kind(m), n); return t == m.mine.edge.type.name && !turns ? null : t; }; prefab = type(one); secondPrefab = type(two);
        }

        /// <summary>The road type for a highway or avenue that is there with another number of lanes in each direction. A two-way highway stays one while the game has it that wide.</summary>
        private static string Kind(ICity city, string kind, int lanes)
        {
            if (kind == "avenue") return Broad(city, lanes);
            return (kind == "two-way" ? Width.All(city).FirstOrDefault(w => w.one != null && w.less == lanes && w.more == lanes)?.one : null) ?? Prefab(city, Math.Max(Choice.kLeastLanes, lanes));
        }

        /// <summary>The road type for new highways with so many lanes, or the one with the nearest number.</summary>
        private static string Prefab(ICity city, int lanes)
        {
            string name = $"Highway Oneway - {lanes} lane{(lanes > 1 ? "s" : "")}"; var known = city.Roads.FirstOrDefault(r => r.name == name); if (known != null) return known.name;
            return city.Cheap().Where(r => r.highway && r.oneway && r.lanes >= Choice.kLeastLanes && !r.Bridge).OrderBy(r => Math.Abs(r.lanes - lanes)).FirstOrDefault()?.name;
        }

        /// <summary>Picks the unlocked road with so many lanes in each direction, or the one with the nearest number.</summary>
        private void Road(ICity city, int lanes)
        {
            var known = Enumerable.Range(1, Choice.kRoads.Length).Where(n => city.Roads.Any(r => r.name == Choice.kRoads[n - 1])).ToList(); if (known.Count == 0) return;
            roadMost = known.Last(); road = Choice.kRoads[known.OrderBy(n => Math.Abs(n - lanes)).First() - 1];
        }

        // ---- open ends ----

        /// <summary>The same place where the open ends of other roads count as the player's own, so that each can be loosened: the roads keep their types. plan: the one that is shown for it.</summary>
        public Aim Own(Drawn plan, Choice c) { var r = (Aim)MemberwiseClone(); r.own = true; if (!own) r.m_For = For(c); return r; }
        public Aim With(Link link) { var r = Without(link.end); r.links = r.links.Concat(new[] { link }).ToArray(); return r; }
        public Aim Without(string end) { var r = (Aim)MemberwiseClone(); r.own = true; r.links = links.Where(l => l.end != end).ToArray(); return r; }
        /// <summary>This place was looked at again, after another setting: what the player has joined stays, as far as it is still the same kind of road.</summary>
        public Aim Keep(Aim was, Choice c)
        {
            // The streets that a type adds are new also where everything else is there.
            if (was.own && star == null && Equals(highway, was.highway) && Equals(second, was.second) && Equals(crossing, was.crossing) && (second != null || crossing != null) && was.links.Any(l => l.root != null || c.Joins == "road" && Sides.Is(l.end))) { var k = (Aim)MemberwiseClone(); k.own = true; k.links = was.links.Where(l => l.root != null || c.Joins == "road" && Sides.Is(l.end)).ToArray(); return k; }
            if (!was.own || star != null || second != null || crossing != null || !Equals(highway, was.highway)) return this;
            var r = (Aim)MemberwiseClone(); r.own = true; r.m_For = For(c); if (r.m_For == was.m_For) { r.prefab = was.prefab; r.width = was.width; } if (r.prefab == was.prefab) r.secondPrefab = was.secondPrefab; r.links = was.links.Where(l => l.road == (c.Joins == "road" && l.end[0] != 'A') && l.avenue == (l.end[0] == 'A' && c.OnAvenue(this))).ToArray(); return r;
        }

        /// <summary>Whether the roads that make this place are still there. Of a junction of many only another look can tell.</summary>
        public bool Stands(ICity city) => star == null && new[] { highway, second, crossing }.All(x => x == null || city.Alive(x.Value)) && links.All(l => city.Alive(l.id));
        /// <summary>The same place without the ends that are gone.</summary>
        public Aim Left(ICity city) { var r = (Aim)MemberwiseClone(); r.links = links.Where(l => city.Alive(l.id)).ToArray(); return r; }
        /// <summary>The highway that gave this place its direction is gone, and now there is free land. What it gave becomes the player's own, so that the interchange doesn't turn.</summary>
        public void Give(Choice c, Aim now)
        {
            if (highway == null || now.highway != null || now.star != null) return; double way = Along(c); bool other = Math.Cos((way - m_Way % 180) * Math.PI / 180) < 0; c.rotation = way;
            if (m_Apart != null) c.angle = Math.Max(c.LeastAngle, Math.Min(c.MostAngle, m_Apart.Value)); if (there == null || IsAvenue) return;
            // It stays as wide as it is shown, and one road for both directions stays one, with the extra lanes on the same side (see turned: here it counts from the half of the compass, there from the way of the new highway).
            if (width == null) { c.SetLanes(thereLanes, false); return; } c.SetWidth(width, null); c.turned = width.Uneven && turned != other;
        }

        public static double Compass(V way) => Choice.Turn(90 - Math.Atan2(way.z, way.x) * 180 / Math.PI);

        /// <summary>The direction from which the spokes count, on the compass.</summary>
        public double First(Choice c) => highway == null ? c.rotation : Along(c);
        /// <summary>The way that the interchange faces on a highway that is there: of its two directions the one nearer to m_Faced, which turns with the rotation. Counted from the north, a highway that bends through north
        /// turned it round, and so did a turn by one degree (owner, 30 December 2026: a T that "kept reverting to becoming mirrored").</summary>
        private double Along(Choice c) => Nearer(m_Faced + c.rotation - m_FacedAt);
        /// <summary>Square to it both are as near. There it is always the same one, whichever carriageway the pointer is on, and so it is some degrees to both sides, because roads are seldom quite straight.</summary>
        private double Nearer(double to) => Choice.Turn(to + Choice.Turn(m_Way - to + kSquare) % 180 - kSquare);
        private const double kSquare = 84;
        private double m_Faced, m_FacedAt;
        /// <summary>From place to place along highways it goes on facing the same way, and keeps what was turned so far. From free land it takes the side nearer to its rotation there.</summary>
        private Aim Facing(Choice c, Aim last)
        {
            m_FacedAt = m_Faced = c.rotation; if (last?.highway != null) { double was = last.Along(c); m_Faced = Nearer(was) + last.m_Faced + c.rotation - last.m_FacedAt - was; } return this;
        }

        /// <summary>The angle between two highways that are there.</summary>
        private double? m_Apart;
        /// <summary>By how many degrees the crossing is off a right angle: that of the highways that are there, or the one that the player has set.</summary>
        public static double Slant(Aim aim, Choice c) => Math.Abs(Crossing(aim, c) - 90);
        private static double Crossing(Aim aim, Choice c) => aim?.m_Apart ?? c.angle;

        private static readonly string[] s_Kept = { "junction", "type", "seconds", "settings", "flip", "swapped", "bend_radius", "bend_behind_radius", "second_bend_radius", "second_bend_behind_radius", "ramps_follow", "crossing_road", "prefab", "second_prefab", "carriageway_gap" }; // the sides of uneven ones follow below
        /// <summary>A question for this place, as one for the same interchange alone in the open, always at the same spot and turned the same way: with the angle and the lanes that it has here.</summary>
        public JObject Open(JObject q, Choice c)
        {
            var o = new JObject(q.Properties().Where(x => s_Kept.Contains(x.Name)).Select(x => new JProperty(x.Name, x.Value.DeepClone()))); double? to = (double?)q["second_heading_deg"], from = (double?)q["heading_deg"] ?? (highway == null ? (double?)null : m_Way % 180);
            o["at"] = new JArray(0, 0); o["heading_deg"] = 0; if (!Single(c)) o["second_heading_deg"] = Math.Round(Choice.Turn(to != null && from != null ? to.Value - from.Value : Crossing(this, c)), 2);
            if (o["prefab"] == null && m_Like != null) o["prefab"] = m_Like; if (o["second_prefab"] == null && m_LikeSecond != null && m_LikeSecond != m_Like) o["second_prefab"] = m_LikeSecond; if (turned) o["prefab_turned"] = true; if (secondTurned || turned && second == null) o["second_prefab_turned"] = true; if (m_Gap != null) o["carriageway_gap"] = Math.Round(Math.Max(20, Math.Min(80, m_Gap.Value)), 1); return o;
        }

        /// <summary>Whether the player's angle and lanes count here, or the highways that are there have both already.</summary>
        public bool TakesAngle => TakesSecondBend && links.All(l => l.end[0] == 'A');
        /// <summary>Whether the first road and the second one can bend: only new ones that do not run into an open end.</summary>
        public bool TakesBend => star == null && highway == null && !m_Alone;
        /// <summary>Whether the first highway can be laid as the arms of a Y: only a new one that joins nothing, or bends into what it joins.</summary>
        public bool TakesArms => TakesBend && links.All(l => l.end[0] != 'A' || l.leg != null);
        public bool TakesSecondBend => star == null && second == null && crossing == null && !m_Alone;
        public bool TakesLanes(Choice c) => star == null && (there != null ? !c.Many(this) : prefab != null && (c.Joins != "road" || c.through != Through.Single));

        /// <summary>Puts the place into a question.</summary>
        public void Tell(JObject q, Choice c)
        {
            // In a question a bend is a radius, above 0 to the left.
            Func<double, double> radius = b => b == 0 ? 0 : Math.Round(-1000 / b, 1);
            foreach (bool second in new[] { false, true })
            {
                if (!(second ? TakesSecondBend : TakesBend) || star != null || c.Many(this) || Single(c)) continue; string name = second ? "second_bend" : "bend"; double ahead = c.BendOf(second, false);
                if (ahead != 0) q[name + "_radius"] = radius(ahead); if (c.Split(second)) q[name + "_behind_radius"] = radius(c.BendOf(second, true)); if (ahead != 0 || c.Split(second)) q["ramps_follow"] = true;
            }
            double along; if (star != null) { q["star"] = new JArray(Math.Round(at.x, 1), Math.Round(at.z, 1)); return; }
            if (c.Many(this))
            {
                if (road != null) q["crossing_road"] = road; bool there = highway != null; along = First(c);
                if (there) { q["highway"] = highway.Value.ToString(); q["t"] = Math.Round(t, 4); } else { q["at"] = new JArray(at.x, at.z); if (c.gap != null || c.Joins == Spiral.kJoins) q["carriageway_gap"] = c.GapAt(this); if (prefab != null) q["prefab"] = prefab; }
                q["spokes"] = new JArray(c.Spokes().Where(s => !there || s.Value).Select(s => new JObject { ["heading_deg"] = Math.Round(Choice.Turn(along + s.Key), 2), ["road"] = s.Value })); return;
            }
            if (road != null) q["crossing_road"] = road;
            if (highway != null)
            {
                q["highway"] = highway.Value.ToString(); q["t"] = Math.Round(t, 4);
                if (prefab != null) { q["prefab"] = prefab; if (turned != m_Way >= 180) q["prefab_turned"] = true; } if (second != null && secondPrefab != null) { q["second_prefab"] = secondPrefab; if (secondTurned != m_SecondWay >= 180) q["second_prefab_turned"] = true; }
                if (crossing != null) { q["existing_road"] = crossing.Value.ToString(); var added = Legs(c).Where(l => l.root != null || Sides.Is(l.end)).ToList(); if (added.Count > 0) q["legs"] = Told(added); return; }
                if (second != null) { q["second_highway"] = second.Value.ToString(); var added = Legs(c).Where(l => l.root != null).ToList(); if (added.Count > 0) q["legs"] = Told(added); return; }
                // Which way the traffic runs on the carriageway that is nearer must not matter.
                along = Along(c);
                q["second_heading_deg"] = Math.Round(Choice.Turn(along + c.angle), 2); Join(q, c, m_Gap ?? kGap);
            }
            else
            {
                q["at"] = new JArray(at.x, at.z); along = c.rotation; q["heading_deg"] = Math.Round(along, 2);
                if (!Single(c)) q["second_heading_deg"] = Math.Round(Choice.Turn(along + c.angle), 2);
                if (c.gap != null) q["carriageway_gap"] = c.gap.Value; Join(q, c, c.Joins == Spiral.kJoins ? c.GapAt(this) : c.gap ?? kGap); if (secondPrefab != null && prefab != null) q["second_prefab"] = secondPrefab;
            }
            // A new highway that meets one that is there is like that one.
            if (highway == null && prefab != null) { q["prefab"] = prefab; if (turned) q["prefab_turned"] = true; }
        }

        /// <summary>Between the two directions of a new highway, when nobody says it.</summary>
        private const double kGap = 24;
        /// <summary>Puts the ends that the player has joined into a question. A leg could change the gap of its whole highway, so that is given: only the leg itself follows.</summary>
        private void Join(JObject q, Choice c, double gap)
        {
            var mine = Legs(c); if (mine.Count == 0) return; q["legs"] = Told(mine, c.Joins == Spiral.kJoins); q["carriageway_gap"] = Math.Round(gap, 2);
        }

        /// <summary>What is joined to ends that this type has.</summary>
        private List<Link> Legs(Choice c) => links.Where(l => !Sides.Is(l.end) || Sides.Has(c.type?.name, l.end)).ToList();
        private static JArray Told(List<Link> legs, bool all = false) => new JArray(legs.Select(l => { var o = new JObject { [l.road ? "road" : "highway"] = l.id.ToString() }; if (all || Sides.Is(l.end)) o["end"] = l.end; return o; }));

        /// <summary>An arm of a Y stays an arm only where it bends into its road, also after a Reset. Where its end goes to says that road, so these numbers only have to be there.</summary>
        public void Bend(JObject settings, Recipe type)
        {
            // The highways that are there hold the arms as far apart as they were. After a Reset or in another type of Y they would go back to the angle that it begins with, and where that was too far off nothing could be drawn at all.
            var knob = type?.knobs.FirstOrDefault(k => k.name == RampSolver.Ends.kArms); var held = links.LastOrDefault(l => l.leg != null && l.arms != null && l.end[0] == 'A');
            if (knob != null && knob.usual < 179.5 && held != null && settings[knob.name] == null && Math.Abs(held.arms.Value - knob.usual) > 0.5) settings[knob.name] = held.arms.Value;
            foreach (var l in links.Where(x => x.root != null)) if (settings[Settings.kLedFrom + "@" + l.leg] == null) settings[Settings.kLedFrom + "@" + l.leg] = l.root.Value;
            foreach (var l in links.Where(x => x.leg != null && x.root == null && x.end[0] == 'A')) if (settings[Settings.kBentAhead + "@" + l.leg] == null) { settings[Settings.kBentAhead + "@" + l.leg] = 100; settings[Settings.kBentAside + "@" + l.leg] = 0; settings[Settings.kBentWas + "@" + l.leg] = 30; }
        }

        /// <summary>
        /// Other questions for when nothing at all can be drawn with what is joined here, as after another type was picked: first the same with the arms of a Y or T as far apart as the roads that are there hold them, or nearly straight.
        /// alone: without what is joined, for a shape that is shown in red. Null where nothing is joined.
        /// </summary>
        public List<JObject> Instead(JObject asked, Recipe type, out JObject alone)
        {
            var r = new List<JObject>(); alone = null; if (star != null || links.Count == 0) return r; var knob = type?.knobs.FirstOrDefault(k => k.name == RampSolver.Ends.kArms); var set = (JObject)asked["settings"];
            if (knob != null && links.Any(l => l.end[0] == 'A' && l.root == null))
            {
                double held = links.LastOrDefault(l => l.leg != null && l.arms != null && l.end[0] == 'A')?.arms ?? kOpen; if (set[knob.name] == null || Math.Abs((double)set[knob.name] - held) > 0.5) { var q = (JObject)asked.DeepClone(); q["settings"][knob.name] = held; r.Add(q); }
            }
            alone = (JObject)asked.DeepClone(); alone.Remove("legs"); alone.Remove("road_ends"); var s = (JObject)alone["settings"]; foreach (var l in links.Where(x => x.leg != null)) foreach (string x in new[] { Settings.kBentAhead, Settings.kBentAside, Settings.kBentWas, Settings.kBentShape, Settings.kLedFrom }) s.Remove(x + "@" + l.leg);
            return r;
        }
        /// <summary>So far apart the arms of a narrow Y or a fork can still bend into a highway that goes straight on.</summary>
        private const double kOpen = 150;

        /// <summary>The same place with whatever is joined there: a plan for one can still be shaped at the other.</summary>
        public bool Near(Aim o) => o != null && star == o.star && Equals(highway, o.highway) && Equals(second, o.second) && Equals(crossing, o.crossing) && (at - o.at).Length < 5;

        /// <summary>What the player has joined, as text, to see whether something has changed.</summary>
        public string Told() => own ? "joined " + string.Join(" ", links.Select(l => " " + l.end + " " + l.id).OrderBy(l => l, StringComparer.Ordinal)) : "";

        /// <summary>The same place, as far as a plan for it is concerned.</summary>
        public bool Same(Aim o)
        {
            if (ReferenceEquals(this, o)) return true;
            if (star != null || o?.star != null) return o != null && star == o.star && (at - o.at).Length < 5;
            if (o != null && crossing != null && o.crossing != null) return (at - o.at).Length < 5 && prefab == o.prefab && (prefab == null || turned == o.turned); // the same crossing can be found from any road at it
            if (o != null && second != null && o.second != null) return (at - o.at).Length < 15 && prefab == o.prefab && secondPrefab == o.secondPrefab && (prefab == null || turned == o.turned) && (secondPrefab == null || secondTurned == o.secondTurned);
            if (o == null || !Equals(crossing, o.crossing) || !Equals(highway, o.highway) || !Equals(second, o.second) || prefab != o.prefab || prefab != null && turned != o.turned || road != o.road || secondPrefab != o.secondPrefab || !links.Select(l => l.end + l.id).OrderBy(l => l, StringComparer.Ordinal).SequenceEqual(o.links.Select(l => l.end + l.id).OrderBy(l => l, StringComparer.Ordinal))) return false;
            return (at - o.at).Length < 2;
        }
    }
}
