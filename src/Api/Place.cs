using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// The place of a question, read from the city in one go: everything that solving, and turning plans into roads, needs. After that nothing asks
    /// the city any more, except whether the roads that a plan joins or replaces are still there.
    /// </summary>
    internal sealed class Place
    {
        /// <summary>How far the land is read, and how far a highway is followed. A leg runs into a highway that ends nearer than kMeet.</summary>
        public const double kReach = 1400, kCell = 40;
        private const double kMeet = 1300;

        /// <summary>The open end of a highway that a leg runs into.</summary>
        public struct Meet { public Id node; public P at; /* where the curve ends: beside the node when the highway has both directions on one road */ public P end; public bool leaves; public Id highway; /* a normal road, with both directions on it */ public bool road; /* a two-way highway, its type */ public RoadType both; /* the road splits here, before a highway of two one-way roads */ public Halved split; }
        /// <summary>A highway too far away for that: its direction from the crossing and how far away it begins, as the solver sees it.</summary>
        public struct Far { public V way; public double far; public Id highway; }

        /// <summary>As the solver sees it: around 0,0, and in a mirror where traffic keeps left.</summary>
        public Site site = new Site { tries = 120 };
        public string joins, type;
        /// <summary>See Question.rests.</summary>
        public Dictionary<string, double[]> rests; public bool moving, endsStay;
        public V origin;
        public bool left;
        public int city;
        /// <summary>Compass directions in degrees: of the first highway, and of the second road seen from the crossing.</summary>
        public double heading, secondHeading;
        public RoadType highway, second, ramp, road, ring;
        /// <summary>What the two directions of the road become where it parts, as at a diverging diamond, or null where there is no road.</summary>
        public RoadType way;
        /// <summary>The types above with another number of lanes, by that number, or null where there is none.</summary>
        private RoadType[] m_Highway, m_Second, m_Ramp;
        /// <summary>The two-way roads that the two highways are and stay, or null for a road in each direction. Types that can't be built on one part it around the interchange, and a new one closes again at both ends.</summary>
        public RoadType single, secondSingle;
        /// <summary>Whether each of them is laid against the direction of its highway. Only for one with more lanes one way.</summary>
        public bool turned, secondTurned;
        private bool m_Whole, m_SecondWhole;
        /// <summary>The most lanes that the highway can get.</summary>
        public int most;
        public TurnFlags turns;
        public readonly List<Meet> meets = new List<Meet>();
        public readonly List<Far> stumps = new List<Far>();
        /// <summary>The carriageways that are there.</summary>
        public readonly List<Old> old = new List<Old>();
        /// <summary>The normal road that crosses the highway already and is replaced around the crossing, or null.</summary>
        public Street street;

        /// <summary>Of a place where many roads meet: what is there for each road of a plan, by its name, the road types of the legs, by the names of the legs, and the roads that go in any case.</summary>
        public readonly Dictionary<string, Old> named = new Dictionary<string, Old>();
        private readonly Dictionary<string, RoadType> m_Named = new Dictionary<string, RoadType>();
        public readonly List<Id> gone = new List<Id>();

        /// <summary>The type of a highway of a plan with so many lanes. track: its name there, A+ or B- or that of a leg.</summary>
        public RoadType Highway(string track, int lanes)
        {
            bool isSecond = track.StartsWith("B", StringComparison.Ordinal); if (m_Named.TryGetValue(track.Substring(0, 1), out var own)) return m_Wide.TryGetValue(own.name, out var all) ? With(all, lanes) ?? own : own;
            return With(isSecond ? m_Second : m_Highway, lanes) ?? (isSecond ? second : highway);
        }
        /// <summary>The type of a highway that is one two-way road in a plan.</summary>
        public RoadType Both(string track) => track[0] == 'B' ? secondSingle : single;
        /// <summary>Whether it is laid against the direction of its highway.</summary>
        public bool Turned(string track) => track[0] == 'B' ? secondTurned : turned;
        /// <summary>The type of a normal road of a plan.</summary>
        public RoadType Road(string track) => m_Named.TryGetValue(track, out var own) ? own : road;
        private readonly Dictionary<string, RoadType[]> m_Wide = new Dictionary<string, RoadType[]>();
        public RoadType Ramp(int lanes) => With(m_Ramp, lanes);
        private static RoadType With(RoadType[] all, int lanes) => lanes >= 0 && lanes < all.Length ? all[lanes] : null;

        /// <summary>A highway of it changes its type or lanes on the way: see Mainline.goesOn.</summary>
        public bool changes, goesOn;
        public V Local(V p) => p - origin;

        /// <summary>
        /// Where the legs of an interchange at this place lie, before there is a plan: what the player sees at the pointer. Read as for solving, from the same question, but without the land and what is in
        /// the way, so it is quick. Null when something is wrong.
        /// </summary>
        public static List<Leg> Legs(Question q, ICity city)
        {
            if (q.problems.Count > 0) return null; Place p; try { p = Read(q, city, true); } catch (Refusal) { return null; } if (p == null) return null;
            var site = p.site; site.flipped = q.flip; if (site.road == null && p.street != null) site.road = p.street.Line; if (p.left) site = site.Mirrored();
            var r = Leg.Of(site, p.type == null ? null : Solver.Types(p.joins, p.type).FirstOrDefault()); if (p.left) foreach (var l in r) l.way = new V(-l.way.x, l.way.z); return r;
        }

        /// <summary>Reads the city. Null when something is wrong; then q.problems says all of it. lines: only as far as the lines of the roads, see Legs.</summary>
        public static Place Read(Question q, ICity there, bool lines = false)
        {
            // Where a highway on one road has too little room to bend before it splits, it splits a little nearer to the highway that it joins.
            int before = q.problems.Count; var p = Read(q, there, lines, false, out bool tight); if (!tight) return p; q.problems.RemoveRange(before, q.problems.Count - before); return Read(q, there, lines, true, out _);
        }
        /// <summary>near: see Halved.kNear. tight: a road that splits was refused because it would bend too tightly before that.</summary>
        private static Place Read(Question q, ICity there, bool lines, bool near, out bool tight)
        {
            tight = false; var city = Paired.Of(there);
            var p = new Place { m_Near = near, goesOn = q.goesOn, joins = q.joins, type = q.type, left = city.Left, city = city.Number, turns = city.Turns }; if (q.joins == "star") return q.problems.Count > 0 ? null : q.Try(() => p.Star(q, city, lines));
            // First what stands on its own, so that everything that is wrong with it comes in one answer.
            Mainline one = q.highway == null ? null : q.Try(() => new Mainline(city, q.highway.Value, city.Place(q.highway.Value, q.t), "highway", q.joins == "road") { goesOn = q.goesOn });
            Mainline two = q.second == null ? null : q.Try(() => new Mainline(city, q.second.Value, 0.5, "second_highway") { goesOn = q.goesOn });
            if (one != null && q.existing != null) { p.street = q.Try(() => new Street(city, q.existing.Value, one, "existing_road", kReach)); p.changes |= p.street?.changes == true; }
            // A two-way road stays what it is, or becomes the two-way road that is asked for. Only a one-way type parts it into two roads.
            bool open = one != null && one.Both, open2 = two != null && two.Both; Func<RoadType, RoadType> parts = r => city.Pair(r.Most) ?? throw new Refusal("locked", "This city has no one-way highway unlocked yet.");
            Func<RoadType, bool, bool> both = (r, avenue) => !r.oneway && (r.lanes >= 2 && r.lanes % 2 == 0 || r.Uneven) && (r.highway || avenue && r.Avenue);
            RoadType mine = q.prefab == null ? null : q.Try(() =>
            {
                var r = city.Need(q.prefab, "prefab"); if (!both(r, q.joins == "road") || q.highway != null && !open) return OneWay(r, "prefab"); p.single = r; return parts(r);
            }), other = q.secondPrefab == null || q.joins == "road" ? null : q.Try(() =>
            {
                var r = city.Need(q.secondPrefab, "second_prefab"); if (!both(r, false) || q.second != null && !open2) return OneWay(r, "second_prefab"); p.secondSingle = r; return parts(r);
            });
            p.turned = q.prefabTurned; p.secondTurned = q.secondTurned;
            if (open && q.prefab == null) p.single = one.mine.edge.type; if (open2 && q.secondPrefab == null) p.secondSingle = two.mine.edge.type;
            p.ramp = q.Try(() => city.One("Highway Oneway - 1 lane", k => k.highway && k.oneway && k.lanes == 1) ?? throw new Refusal("locked", "This city has no one-lane highway ramp unlocked yet."));
            if (q.joins == "road") p.road = q.Try(() =>
            {
                if (q.existing != null) return p.street?.type; if (q.crossingRoad == null) return city.One("Medium Road", k => !k.highway && !k.oneway && k.lanes >= 2 && k.lanes <= 4) ?? throw new Refusal("locked", "This city has no normal two-way road with 2 to 4 lanes unlocked yet.");
                var r = city.Need(q.crossingRoad, "crossing_road"); return !r.oneway && !r.highway ? r : throw new Refusal("question", $"crossing_road: \"{r.name}\" is not a normal two-way road.");
            });
            RoadType round = q.ringRoad == null ? null : q.Try(() => { var r = city.Need(q.ringRoad, "ring_road"); return r.oneway ? r : throw new Refusal("question", $"ring_road: \"{r.name}\" is a two-way road, and a roundabout needs a one-way one."); });
            if (p.street != null) p.origin = p.street.at; else if (one != null) p.origin = one.centre; else if (q.at != null) p.origin = q.at.Value;
            var ends = new List<End>(); bool known = one != null || q.highway == null && q.at != null; int before = q.problems.Count;
            if (known) foreach (var l in q.legs) if (l.highway != null) { var e = q.Try(() => p.Open(there, l.highway.Value)); if (e != null) ends.Add(e); }
            bool all = known && q.problems.Count == before && !q.Wrong("legs"); // otherwise the bad leg may be the one that gives the direction
            // What was not said, the highways that the legs run into say: the directions and the road types.
            double? first = one != null ? Math.Atan2(one.dir.z, one.dir.x) : q.heading != null ? Math.PI / 2 - q.heading.Value * Math.PI / 180 : Heading(ends, null);
            double? next = p.street != null ? p.street.heading : q.secondHeading != null ? Math.PI / 2 - q.secondHeading.Value * Math.PI / 180 : q.joins == Spiral.kJoins ? first : first == null ? null : Heading(ends, first);
            if (all && q.legs.Count > 0)
            {
                if (first == null && q.highway == null && !q.Wrong("highway") && !q.Wrong("heading_deg")) q.NoHeading();
                else if (first != null && next == null && q.second == null && !q.Wrong("second_heading_deg") && !q.Wrong("second_highway")) q.NoSecondHeading();
            }
            if (one != null && two != null) q.Try<object>(() => { Mainline.Through(one, two, kReach); p.origin = p.Cross(one, two); return null; });
            else if (two != null && q.at != null) q.Try<object>(() =>
            {
                // The new highway crosses the one that is there on its middle line.
                var line = two.Line(two.mine, kReach).line.Beside("", (p.left ? 1 : -1) * two.Gap / 2, false); var at = line.At(line.Nearest(p.origin), out _); double off = (at - p.origin).Length;
                if (off > 60) throw new Refusal("place", FormattableString.Invariant($"second_highway: {q.second} runs {off:0} m from \"at\" and does not cross the new highway there. Give a place on it."));
                p.origin = at; return null;
            });
            p.Lead(q, ends, first, next);
            if (q.joins == Spiral.kJoins)
            {
                // The highway is like the one that its bridge runs into, or its last leg. Ramps run into any.
                Func<string, double?> given = name => q.settings.Where(s => s.Key == name && s.Value.Length > 0).Select(s => (double?)s.Value[0]).FirstOrDefault(); string last = Spiral.kLeg + Spiral.Last(given); var like = q.prefab != null ? null : q.legs.Where(x => x.end == Spiral.kBridge).Concat(q.legs.Where(x => x.end == last)).Select(x => ends.FirstOrDefault(e => e.id.Equals(x.highway))).FirstOrDefault(e => e != null);
                if (like != null && like.both != null) { p.single = like.both; if (like.both.Uneven) p.turned = (q.legs.Any(x => x.end == Spiral.kBridge && like.id.Equals(x.highway)) ? like.home : like.away) != like.both.Lanes(false); mine = mine ?? parts(like.both); } else if (like != null) mine = like.type;
            }
            else if (first != null)
            {
                // Between the ends of two-way roads of one kind the new one is such a road too.
                Func<bool, RoadType> same = along => { var l = ends.Where(e => Beside(e.way, first.Value) == along).Select(e => e.both).Distinct().ToList(); return l.Count == 1 && l[0] != null && (l[0].lanes % 2 == 0 || l[0].Uneven) ? l[0] : null; };
                // One with more lanes one way goes on as the first of them does.
                Func<bool, double?, bool> against = (along, way) => ends.Where(e => Beside(e.way, first.Value) == along && e.both != null && e.both.Uneven && way != null).Take(1).Any(e => Ahead(e, way.Value) != e.both.Lanes(false));
                if (one == null && q.prefab == null && same(true) is RoadType s1) { p.single = s1; p.turned = against(true, first); mine = mine ?? parts(s1); } if (two == null && q.secondPrefab == null && q.joins != "road" && same(false) is RoadType s2) { p.secondSingle = s2; p.secondTurned = against(false, next); other = other ?? parts(s2); }
                mine = mine ?? ends.Where(e => Beside(e.way, first.Value) && e.type != null).Select(e => e.type).FirstOrDefault(); other = other ?? ends.Where(e => !Beside(e.way, first.Value) && e.type != null).Select(e => e.type).FirstOrDefault();
                // One with both directions on one road only says it when nothing else does.
                mine = mine ?? ends.Where(e => Beside(e.way, first.Value)).Select(e => e.pair).FirstOrDefault(t => t != null);
            }
            Func<Mainline, RoadType> pair = m => city.Pair(Math.Max(m.mine.edge.ahead, m.mine.edge.back)) ?? throw new Refusal("locked", "This city has no one-way highway unlocked yet.");
            p.highway = open ? mine ?? q.Try(() => pair(one)) : one != null ? mine ?? one.mine.edge.type : mine ?? (q.highway != null || q.prefab != null ? null : q.Try(() => city.Need("Highway Oneway - 3 lanes", "prefab")));
            if (q.problems.Count > 0) return null;
            p.heading = Compass(first.Value); p.secondHeading = Compass(two != null ? Math.Atan2(two.dir.z, two.dir.x) : next.Value);
            p.second = open2 ? other ?? q.Try(() => pair(two)) : two != null ? other ?? two.mine.edge.type : other ?? p.highway; if (q.problems.Count > 0) return null;
            if (two == null && other == null && q.joins != "road" && p.single != null && p.single.highway) { p.secondSingle = p.single; p.secondTurned |= p.turned; } // a new highway is like the one that it meets
            // Where it runs into anything else than such a road it is one road only at its ends.
            Func<RoadType, bool, bool, double?, bool> fits = (r, turned, along, way) => r != null && q.legs.All(l => l.highway != null || l.road != null) && ends.Where(e => Beside(e.way, first.Value) == along).All(e => Goes(r, e) || along && open && Splits(r, e) || e.both != null && e.both.lanes == r.lanes && (!r.Uneven && !e.both.Uneven || way != null && Ahead(e, way.Value) == r.Lanes(turned)));
            p.m_Whole = q.joins == Spiral.kJoins ? p.single != null : fits(p.single, p.turned, true, first); p.m_SecondWhole = q.joins == "cross" && fits(p.secondSingle, p.secondTurned, false, next);

            if (p.m_Whole) foreach (var e in ends.Where(e => Beside(e.way, first.Value) && (Goes(p.single, e) || open && Splits(p.single, e)))) q.Try<object>(() => { p.Into(city, e, p.single, false); return null; });
            if (q.problems.Count > 0) return null;

            p.ring = round ?? (q.joins == "road" ? null : city.Wider(p.ramp, 2)) ?? city.One("Medium Road Oneway", k => k.oneway && !k.highway && k.lanes == 2); // a street where a road meets a highway, a highway between highways
            p.Ways(city); p.Widths(city); p.Limits();
            if (two == null && q.joins == "end") p.secondTurned = !p.secondTurned; // where a new highway ends, its line runs towards the other one, and not along its heading
            p.Lines(q, city, one, two, first, next, ends);
            Given(q, p.site);
            if (q.problems.Count > 0) return null; p.Led(q); if (lines) return p;
            foreach (var h in new[] { p.site.a, p.site.b }) if (h != null && q.joins != Spiral.kJoins && !h.stays && h.whole == null && h.one > 0) p.site.limits.legToGround = 1; // side by side, so at one height. One that is one road all along has only one height, so like any other it may end on a bridge; where it has to part: see Site.Parted
            p.Land(city); var lim = p.site.limits;
            foreach (var x in p.m_Loose) x.Key.middle = Mainline.Longer(x.Key.middle, x.Value[0], x.Value[1], p.site.real ?? p.site.land, Math.Min(0.035, lim.highwaySlope), lim.dig);
            if (p.street != null) p.site.road = p.street.Road(p.site.real ?? p.site.land, Math.Min(0.05, lim.roadSlope), lim.dig);
            p.Further(q); tight = p.m_Tight && !near; if (q.problems.Count > 0) return null; p.Rest(q, city); return p;
        }

        /// <summary>What a question that leaves "leg_to_ground" out gets: ends on the ground, where another mod can go on building, as in 0.1.0. The tool sends 0 itself, see Choice.Ask.</summary>
        internal const double kToGround = 1;

        /// <summary>The settings of a question.</summary>
        private static void Given(Question q, Site site)
        {
            site.limits.legToGround = kToGround;
            foreach (var s in q.settings) { string wrong = Settings.Set(site, s.Key, s.Value); if (wrong != null) q.problems.Add(new Refusal("question", $"settings: {wrong}.")); }
        }

        /// <summary>A one-way street with the lanes that the road has in one direction, or the next wider one, or else the widest.</summary>
        private void Ways(ICity city)
        {
            if (road == null) return; int need = Math.Max(1, road.lanes / 2);
            foreach (int rank in new[] { 0, 1, 3 }) foreach (int n in Enumerable.Range(need, 7 - need).Concat(Enumerable.Range(1, need).Reverse())) if (way == null) way = city.One("Medium Road Oneway", k => k.oneway && !k.highway && k.lanes == n && k.Rank <= rank);
        }

        /// <summary>The road types with other numbers of lanes, for extra lanes.</summary>
        private void Widths(ICity city)
        {
            Func<RoadType, RoadType[]> wide = t => Enumerable.Range(0, 9).Select(n => n == t.lanes ? t : n < 1 ? null : city.Wider(t, n)).ToArray();
            m_Highway = wide(highway); m_Second = wide(second); m_Ramp = Enumerable.Range(0, 9).Select(n => n == 1 ? ramp : n < 1 ? null : city.Wider(ramp, n)).ToArray(); foreach (var t in m_Named.Values.Distinct()) if (t.highway) m_Wide[t.name] = wide(t);
            for (int n = most = highway.lanes; n <= 6; n++) if (n == highway.lanes || With(m_Highway, n) != null) most = n; else break;
        }

        /// <summary>What passes through, the outline, and the mirror.</summary>
        private void Rest(Question q, ICity city)
        {
            Through(q, city); site.swapped = q.swapped; site.levelOrder = q.levelOrder; site.flipped = q.flip; rests = q.rests; moving = q.moving; endsStay = q.endsStay; site.hurry = q.hurry; site.firstFit = q.firstFit; site.onGround = q.onGround; site.steep = q.steep; site.steepStreet = q.steepStreet; site.onLand = q.onLand; site.holds = q.holds; site.anyTurns = q.anyTurns; site.alike = q.alike; site.anew = !q.alike && q.rests == null && q.turns == null && !q.moving && !q.hurry && !q.firstFit; site.asFound = q.asFound; site.beginAt = q.beginAt; site.turns = q.turns; site.homes = q.homes; site.still = q.still; site.aside = q.aside; site.moving = q.moving;
            if (q.inside != null) { site.inside = q.inside.Select(Local).ToArray(); site.mustStayInside = true; }
            // So far as in the world; the solver knows only traffic on the right.
            if (!left) return;
            for (int i = 0; i < stumps.Count; i++) { var s = stumps[i]; s.way = new V(-s.way.x, s.way.z); stumps[i] = s; }
            site = site.Mirrored(); foreach (var o in old) o.line = o.line.Mirrored();
        }

        /// <summary>A place where three roads or more meet: drawn there, or given by directions, also around a highway that is there.</summary>
        private Place Star(Question q, ICity city, bool lines)
        {
            Mainline one = q.highway == null ? null : new Mainline(city, q.highway.Value, q.t, "highway"); if (one != null && one.Both) throw new Refusal("place", $"highway: {q.highway} has both directions on one road. Spokes can only be added to a highway with a road for each direction.");
            var given = q.prefab == null ? null : OneWay(city.Need(q.prefab, "prefab"), "prefab"); highway = one?.mine.edge.type ?? given ?? city.Need("Highway Oneway - 3 lanes", "prefab");
            road = q.crossingRoad == null ? city.One("Medium Road", k => !k.highway && !k.oneway && k.lanes >= 2 && k.lanes <= 4) : city.Need(q.crossingRoad, "crossing_road"); if (road == null || road.oneway || road.highway) throw new Refusal("question", "crossing_road: a normal two-way road is needed.");
            double wide = Math.Max(q.gap ?? 24, Apart(highway)); var star = q.star != null ? Instachange.Star.Read(city, q.star.Value, kReach) : Instachange.Star.New(one?.centre ?? q.at.Value, q.spokes.Select(s => new KeyValuePair<double, bool>(s.heading, s.road)), given ?? highway, road, wide);
            if (one == null) star.Into(site); origin = star.at;
            if (one != null)
            {
                site.a = Existing(city, one, "A", highway, one.Gap); named["A+"] = old[0]; named["A-"] = old[1]; m_Named["A"] = highway; star.Around(site, Math.Atan2(one.dir.z, one.dir.x));
            }
            foreach (var l in star.legs)
            {
                m_Named[l.name] = l.type; if (l.off == null) continue;
                if (l.road) named[l.name] = l.off; else { named[l.name + "+"] = l.off; named[l.name + "-"] = l.on ?? l.off; }
            }
            for (int half = 1; half <= 2 && one == null; half++)
            {
                var pair = star.legs.Where(l => l.half == half).ToList(); string name = half == 1 ? "A" : "B"; if (pair.Count == 0) continue; m_Named[name] = pair.OrderByDescending(l => l.lanes).First().type; if (pair[0].off == null) continue;
                if (pair[0].Both) named[name + "+"] = named[name + "-"] = Instachange.Star.Whole(pair[1].off, pair[0].off, true); else { named[name + "+"] = Instachange.Star.Whole(pair[1].on, pair[0].off, false); named[name + "-"] = Instachange.Star.Whole(pair[0].on, pair[1].off, false); }
            }
            if (one == null) { highway = star.legs.Where(l => !l.road).Select(l => l.type).OrderByDescending(t => t.lanes).FirstOrDefault() ?? throw new Refusal("place", "star: only normal roads meet here. At least one highway is needed."); if (q.star != null) road = star.legs.Where(l => l.road).Select(l => l.type).OrderByDescending(t => t.width).FirstOrDefault() ?? road; }
            foreach (var o in named.Values.Distinct()) { Taken(city, o); if (old.Contains(o)) continue; for (int i = 0; i < o.line.Count; i++) o.line.p[i] -= origin; old.Add(o); }
            gone.AddRange(star.gone); foreach (var e in gone) m_Skip.Add(e); foreach (var n in star.nodes) foreach (var e in city.Node(n).ends) m_Skip.Add(e);
            heading = Compass(site.a != null ? site.a.middle.heading[site.a.middle.Index(0)] : star.legs[0].heading); secondHeading = heading + 90; second = m_Named.TryGetValue("B", out var b) ? b : highway;
            ramp = city.One("Highway Oneway - 1 lane", k => k.highway && k.oneway && k.lanes == 1) ?? throw new Refusal("locked", "This city has no one-lane highway ramp unlocked yet.");
            if (q.ringRoad != null) { ring = city.Need(q.ringRoad, "ring_road"); if (!ring.oneway) throw new Refusal("question", $"ring_road: \"{ring.name}\" is a two-way road, and a roundabout needs a one-way one."); }
            else ring = (star.legs.Any(l => l.road) ? null : city.Wider(ramp, 2)) ?? city.One("Medium Road Oneway", k => k.oneway && !k.highway && k.lanes == 2);
            Ways(city); Widths(city); Limits();
            Given(q, site); if (q.problems.Count > 0) return null; if (lines) return this;
            Land(city); foreach (var x in m_Loose) x.Key.middle = Longer(x.Key.middle, x.Value[0], x.Value[1]); foreach (var x in m_Loose) foreach (int way in new[] { 1, -1 }) if (x.Value[way > 0 ? 1 : 0]) Mark(x.Key.middle, "A", x.Key.there.SelectMany(t => new[] { t.p[0], t.p[t.Count - 1] }).OrderByDescending(v => x.Key.middle.Nearest(v) * way).First());
            foreach (var l in star.legs.Where(l => l.loose && l.line != null)) { var s = site.spokes.FirstOrDefault(x => (x.highway?.middle ?? x.road)?.name == l.name); V at = l.line.Select(p => p.Flat).OrderByDescending(p => (p - origin).Length).First(); if (l.half > 0) Mark((l.half == 1 ? site.a : site.b).middle, l.half == 1 ? "A" : "B", at - origin); else Mark(s?.highway?.middle ?? s?.road, l.name, at - origin); }
            star.Longer(site, Longer); Rest(q, city); return this;
        }

        /// <summary>
        /// An open end of a road that is there, on which the interchange lies. The road stays as it is, and from its end on, or from the last ramp behind that, what is new goes on: straight, to where the end was pulled, or into another road
        /// (R, 31 December 2026: "connecting one of the legs of a t is not possible here"). line: the middle of the whole road with that. leg: the name of the end in the settings, and way: 1 when it lies ahead along the line. last: how far from the crossing the old road ends.
        /// from: how far from the crossing the new part may begin to bend, or null when nobody said it.
        /// </summary>
        internal sealed class Loose { public string road, leg; public int way; public double last; public double? from; public Track line; }
        private void Mark(Track line, string road, V at) { if (line != null) site.oldEnds.Add(new OldEnd { at = line.At(line.Nearest(at), out _), road = road }); }
        internal readonly List<Loose> loosened = new List<Loose>();
        /// <summary>The highways and roads that legs of a road which is there run into.</summary>
        private readonly List<KeyValuePair<Highway, Stump>> m_Into = new List<KeyValuePair<Highway, Stump>>();

        /// <summary>Lays the new part behind the open ends of roads that are there as it was asked for: see Loose. The land has to be known.</summary>
        private void Further(Question q)
        {
            foreach (var h in new[] { site.a, site.b }) if (h != null && m_Loose.TryGetValue(h, out var open)) foreach (int way in new[] { 1, -1 }) if (open[way > 0 ? 1 : 0])
            {
                // Both directions of it end there; the middle between those two places is the end.
                var ends = (h.there ?? new[] { m_Line[h] }).Select(t => { V one = t.p[0], two = t.p[t.Count - 1]; double a = h.middle.Nearest(one) * way, b = h.middle.Nearest(two) * way; return a > b ? one : two; }).ToList(); double last = ends.Max(v => h.middle.Nearest(v) * way);
                Further(q, h.middle.name, way, last, () => h.middle, t => h.middle = t, m_Into.Where(x => x.Key == h).Select(x => x.Value).ToList(), h.stumps, Math.Min(0.035, site.limits.highwaySlope), site.limits.highwaySlope);
            }
            if (street != null) foreach (int way in new[] { 1, -1 }) if (way > 0 ? street.old.looseLast : street.old.looseFirst)
                Further(q, "road", way, site.road.Nearest(Local(street.old.nodes[way > 0 ? street.old.nodes.Count - 1 : 0].Value.Flat)) * way, () => site.road, t => { t.floor = t.y.ToArray(); site.road = t; }, site.roadEnds, null, Math.Min(0.05, site.limits.roadSlope), site.limits.roadSlope);
            foreach (var o in loosened) o.line = o.road == "road" ? site.road : (o.road == "A" ? site.a : site.b).middle;
            foreach (var s in m_Into.Select(x => x.Value).Concat(street != null ? site.roadEnds : new List<Stump>())) if (!m_Met.Contains(s)) q.problems.Add(new Refusal("question", $"legs: {s.id} doesn't lie before an open end of the road that is there, and that goes on by itself."));
        }
        private readonly HashSet<Stump> m_Met = new HashSet<Stump>();

        private void Further(Question q, string road, int way, double last, Func<Track> line, Action<Track> lay, List<Stump> all, List<Stump> met, double gentle, double steep)
        {
            if (last < 5) return; var was = line(); bool ahead = way > 0; site.oldEnds.Add(new OldEnd { at = was.At(way * last, out _), road = road });
            var o = new Loose { road = road, way = way, leg = road + (ahead ? "_ahead" : "_behind"), last = last, from = Led(q, Settings.kLedFrom, road, ahead) }; loosened.Add(o);
            var into = all.Where(s => s.way != 0 ? s.way == way : was.Nearest(s.at) * way > 0).ToList(); double? on = Led(q, Settings.kBentAhead, road, ahead), aside = Led(q, Settings.kBentAside, road, ahead), usual = Led(q, Settings.kBentWas, road, ahead); foreach (var s in into) m_Met.Add(s); if (into.Count == 0 && (on == null || aside == null || usual == null)) return;
            if (into.Count > 1) { q.problems.Add(new Refusal("place", $"legs: {into[0].id} and {into[1].id} lie on the same side of the crossing, and a leg can only run into one of them.")); return; }
            // Counted from there, so that all in front of it stays as it is.
            double from = was.Station(was.Index(way * Math.Max(last, o.from ?? 0))); V at = was.At(from, out double h); if (!ahead) h += Math.PI;
            // Before a highway its last metres are taken for the way over into that, see Into, so it can begin nearer than the highway does.
            if (into.Count == 1 && (into[0].at - at).Dot(V.Along(h)) < 20) { q.problems.Add(new Refusal("place", $"legs: there is too little room between the open end of the road that is there and {into[0].id}.")); return; } var rest = was.Part(was.first, was.Last); rest.first -= from; Track now; const double kOn = 700, kPast = 20;
            if (into.Count == 1)
            {
                // An avenue bends as tightly as any other normal road. Where that is still too tight it begins to bend earlier, up to the last ramp, but never on the old road.
                bool soft = road == "road" || (road == "B" ? secondSingle : single)?.highway == false; now = null; double first = way * from; for (double less = 0; now == null; less += 20)
                {
                    double begin = Math.Max(last, first - Math.Min(less, Sides.kRamp)); if (less > 0) { from = was.Station(was.Index(way * begin)); rest = was.Part(was.first, was.Last); rest.first -= from; }
                    if (Warp.Into(rest, way, into[0], kPast, out now, soft)) break; now = null;
                    if (less >= Sides.kRamp || begin <= last) { m_Tight = !soft && m_Splits.Any(x => x.type.highway && x.Splits); q.problems.Add(new Refusal("place", $"legs: the road would bend too tightly to run into {into[0].id}.")); return; }
                }
                met?.Add(into[0]);
            }
            else if (!Warp.Bend(rest, way, at + V.Along(h) * on.Value + V.Right(h) * aside.Value, Led(q, Settings.kBentShape, road, ahead) ?? 0, kOn, out now, out double far, road == "road")) { site.goals.Add(new Goal { at = rest.At(way * far, out _), was = usual.Value, road = road }); return; }
            else site.goals.Add(new Goal { at = now.At(way * far, out _), was = usual.Value, road = road });
            now.first += from; now.width = was.width; now.lanes = was.lanes; now.begin = was.begin; now.end = was.end; string no = Heights(was, now, way, from, into.FirstOrDefault(), gentle, steep); if (no != null) { q.problems.Add(new Refusal("place", $"legs: {no}.")); return; } lay(now);
        }

        /// <summary>The heights of a road that goes on from a place: with the land, as one does behind an open end (see Mainline.Longer), and at last as high as the road that it runs into. Null, or why it can't.</summary>
        private string Heights(Track was, Track now, int way, double from, Stump into, double gentle, double steep)
        {
            var land = site.real ?? site.land; int n = now.Count, first = now.Index(from), count = way > 0 ? n - 1 - first : first; double step = now.step, begin = was.Height(from); var y = new double[n];
            for (int i = 0; i < n; i++) if ((i - first) * way <= 0) y[i] = was.Height(now.Station(i)); var go = new double[count + 1]; go[0] = begin;
            for (int k = 1; k <= count; k++) { double g = land(now.p[first + way * k]); go[k] = Math.Max(g - site.limits.dig, Math.Max(go[k - 1] - gentle * step, Math.Min(go[k - 1] + gentle * step, g))); }
            if (into != null)
            {
                // The last metres climb as that road does.
                const double kSame = 30; double all = now.Nearest(into.at) * way - from * way, end = (into.rightY + into.leftY) / 2, grade = Math.Max(-steep, Math.Min(steep, into.grade)), same = Math.Min(kSame, all / 4), level = end - grade * same, most = 0.9 * steep;
                if (Math.Abs(level - begin) > most * (all - same)) return FormattableString.Invariant($"{into.id} lies {Math.Abs(end - begin):0} m {(end > begin ? "higher" : "lower")} than the open end, and {all:0} m of road is too short for that");
                for (int k = 0; k <= count; k++) { double left = all - k * step; go[k] = left <= same ? end - grade * left : Math.Max(level - most * (left - same), Math.Min(level + most * (left - same), go[k])); }
            }
            const int kSmooth = 6; for (int k = 1; k <= count; k++) { int c = Math.Min(kSmooth, Math.Min(k, count - k)); double sum = 0; for (int j = k - c; j <= k + c; j++) sum += go[j]; y[first + way * k] = sum / (2 * c + 1); }
            now.y = y; return null;
        }

        private Track Longer(Track line, bool first, bool last) => !first && !last ? line : Mainline.Longer(line, first, last, site.real ?? site.land, Math.Min(0.035, line.kind == Kind.Road ? site.limits.roadSlope : site.limits.highwaySlope), site.limits.dig);

        private static double Compass(double heading) => ((90 - heading * 180 / Math.PI) % 360 + 360) % 360;

        /// <summary>That a type does not take this angle, in the directions of the question. The solver counts the angle of a highway that ends from the
        /// way in, and sees a place with traffic on the left in a mirror, so its own number would only confuse. Null when the type takes it.</summary>
        public string Angle(Recipe r)
        {
            bool turned = joins == "end" != left != site.flipped; var takes = r.Angles(site); double from = turned ? 180 - takes[1] : takes[0], to = turned ? 180 - takes[0] : takes[1], off = ((secondHeading - heading) % 180 + 180) % 180;
            if (off > from - 0.02 && off < to + 0.02) return null;
            Func<double, double> compass = x => Math.Round((heading + x) % 360, 1) % 360;
            return FormattableString.Invariant($"{r.name} fits when the second road lies at {compass(from):0.#} to {compass(to):0.#} degrees on the compass, or at {compass(from + 180):0.#} to {compass(to + 180):0.#}, and this one lies at {Math.Round(secondHeading, 1) % 360:0.#}");
        }

        private static RoadType OneWay(RoadType r, string what) => r.highway && r.oneway && r.lanes > 0 ? r : throw new Refusal("question", $"{what}: \"{r.name}\" is not a one-way highway type, such as Highway Oneway - 3 lanes.");

        /// <summary>What the road types allow: pillars, bridge pieces and heights as the game has them.</summary>
        private void Limits()
        {
            var l = site.limits; if (road != null) site.roadWidth = road.width;
            if (ring != null) l.ringWidth = Clamp(ring.width, 8, 24);
            if (way != null) { l.wayWidth = way.width; l.wayLanes = way.lanes; l.wayAside = road.Aside; }
            l.border = Clamp(highway.width - highway.lanes * l.lane, 2, 8);
            if (ramp.bridge > 0 && highway.bridge > 0) l.bridge = Math.Min(l.bridge, Math.Min(ramp.bridge, highway.bridge));
            l.pillar = Math.Max(l.pillar, Math.Max(ramp.pillar, Math.Max(highway.pillar, single?.highway == true ? single.pillar : 0)) + 1);
            l.clear = Clamp(Math.Ceiling(new[] { highway, second, single, secondSingle }.Max(t => t?.above ?? 0) - ramp.below + 1.5 - 1e-4), 11, 14); // the game's numbers are not quite round
        }

        /// <summary>How far apart the middles of the two directions of a new highway lie at least. Nearer than 1.5 m beside each other they count as roads that cross (Levels.Meetings), and then one was lifted
        /// over the other: with five lanes, 24 m wide, at the usual gap of 24 m (owner, 28 December 2026).</summary>
        internal static double Apart(RoadType type) => type.width + 2;
        /// <summary>
        /// The same for the two directions of a spiral. A ramp joins each of them on the side of the other, as an extra lane of 4 m, and a bridge is half a metre wider on each side than the road on the ground. With 1 m
        /// between them the game marked most of the circles as overlapping, with 3 m still every extra lane (owner, 1 January 2027: "the default cannot be that tight"). Five lanes are the widest highway: none is added there.
        /// </summary>
        internal static double Seam(int lanes) => lanes < 5 ? 6 : 2;

        private static double Clamp(double v, double least, double most) => Math.Max(least, Math.Min(most, v));

        /// <summary>Roads that belong to the interchange, and do not pass through.</summary>
        private readonly HashSet<Id> m_Skip = new HashSet<Id>();

        /// <summary>The two roads, as they lie in the world.</summary>
        private void Lines(Question q, ICity city, Mainline one, Mainline two, double? first, double? next, List<End> ends)
        {
            bool climbs = q.joins == Spiral.kJoins; double apart = climbs ? highway.width + Seam(highway.lanes) : Apart(highway), gap = q.gap ?? (climbs ? apart : one != null && !one.Both ? Clamp(one.Gap, 8, 80) : 24);
            site.a = One(one != null ? Existing(city, one, "A", highway, gap) : RampSolver.Highway.Bent("A", new V(), first.Value, q.bend, 1500, highway.lanes, Math.Max(gap, apart), q.bendBehind), single, turned, q.prefab == null, one, m_Whole);
            if (climbs) { Climbs(q, ends); return; }
            if (two != null) site.b = One(Existing(city, two, "B", second, gap), secondSingle, secondTurned, q.secondPrefab == null, two, m_SecondWhole);
            else
            {
                bool towards = joins == "end"; double h = next.Value + (towards ? Math.PI : 0);
                var b = RampSolver.Highway.Bent("B", new V(), h, towards ? -q.secondBend : q.secondBend, 1500, second.lanes, Math.Max(gap, Apart(second)), towards ? (double?)null : q.secondBendBehind); // of one that ends there is only one side
                if (street != null) Taken(city, street.old); // its line follows once the land is known
                else if (joins == "road") { b.middle.name = "road"; b.middle.kind = Kind.Road; site.road = b.middle; } else site.b = One(b, secondSingle, secondTurned, true, null, m_SecondWhole);
            }
            site.ends = joins == "end"; Legs(q, city, ends);
        }

        /// <summary>Makes a highway one two-way road, all along or, where that does not go, only behind the interchange. h: with a road in each direction. there: the road that it is now, if any, and keeps: it stays that road.</summary>
        private static Highway One(Highway h, RoadType type, bool turned, bool keeps, Mainline there, bool all)
        {
            if (type == null) return h; bool same = there != null && there.mine.edge.type == type, asIs = same && keeps; var e = there?.mine.edge;
            var w = new Whole { width = same && e.width > 0 ? e.width : type.width, ahead = asIs ? e.ahead : type.Lanes(turned), back = asIs ? e.back : type.Lanes(!turned), aheadAt = asIs ? Math.Abs(e.aheadAt) : type.Beside(turned), backAt = asIs ? Math.Abs(e.backAt) : type.Beside(!turned), lane = type.highway ? 4 : 3, street = !type.highway, lanes = h.lanes, gap = h.gap };
            if (!all) { if (!h.stays || h.loose) w.Close(h); return h; }
            h.whole = w; h.lanes = Math.Max(w.ahead, w.back); h.gap = w.aheadAt + w.backAt; return h;
        }

        /// <summary>A road that is there is not in its own way, and roads that join at its last nodes belong to it.</summary>
        private void Taken(ICity city, Old o)
        {
            foreach (var e in o.edges) m_Skip.Add(e); foreach (var n in new[] { o.nodes[0], o.nodes[o.nodes.Count - 1] }) foreach (var e in city.Node(n.Key).ends) m_Skip.Add(e);
        }

        /// <summary>A highway that is there. Its middle line is worked out from one carriageway; the two have to run side by side. type and gap: of the two
        /// carriageways that take the place of a highway with both directions on one road, or of a pair that gets other lanes.</summary>
        private Highway Existing(ICity city, Mainline m, string name, RoadType type, double gap)
        {
            foreach (var w in m.Ways)
            {
                var o = m.Line(w, kReach); changes |= m.changes; for (int i = 0; i < o.line.Count; i++) o.line.p[i] -= origin;
                Taken(city, o); old.Add(o);
            }
            if (m.Both)
            {
                var l = old[old.Count - 1].line; var on = l.Part(l.first, l.Last); on.name = name; on.first = 0; on.first = -on.Nearest(new V());
                var both = new Highway { middle = on, lanes = type.lanes, gap = Math.Max(gap, Apart(type) /* the game refuses roads that touch */), stays = true };
                // It can end here as well, and then what is new goes on from there: as this one road, or as two that close into it again.
                var o = old[old.Count - 1]; o.looseFirst = Mainline.Loose(city, o.nodes[0].Key); o.looseLast = Mainline.Loose(city, o.nodes[o.nodes.Count - 1].Key); if (!o.looseFirst && !o.looseLast) return both;
                double at = o.line.Nearest(new V()); o.middle = o.nodes.FindIndex(n => o.line.Nearest(Local(n.Value.Flat)) > at); both.loose = true; m_Loose.Add(both, new[] { o.looseFirst, o.looseLast }); m_Line.Add(both, o.line); return both;
            }
            var middle = old[old.Count - 2].line.Beside(name, (left ? 1 : -1) * m.Gap / 2, false); middle.first = 0; middle.first = -middle.Nearest(new V());
            // Only as far as both of them run freely: a ramp of the next interchange can end one of them earlier.
            if (!m.Crossed) { var other = old[old.Count - 1].line; double lo = middle.Nearest(other.p[other.Count - 1]), hi = middle.Nearest(other.p[0]); if (lo > middle.first + 5 || hi < middle.Last - 5) middle = middle.Part(Math.Max(lo, middle.first), Math.Min(hi, middle.Last)) ?? middle; }
            var h = new Highway { middle = middle, lanes = type.lanes, gap = m.Gap + (type.lanes - m.mine.edge.type.lanes) * site.limits.lane, there = new[] { old[old.Count - 2].line, old[old.Count - 1].line }, stays = true /* the inner lanes run straight on */ };
            // A highway can end here, and a crossing that was drawn to show where the interchange goes can be short: where both directions end loosely, the new highway goes on. It joins nothing there.
            Old a = old[old.Count - 2], b = old[old.Count - 1]; Func<Old, bool, bool> loose = (o, first) => Mainline.Loose(city, o.nodes[first ? 0 : o.nodes.Count - 1].Key); bool begins = loose(a, true) && loose(b, false), ends = loose(a, false) && loose(b, true); // the middle line runs along the first one
            if (!begins && !ends) return h;
            foreach (var o in new[] { a, b }) { o.looseFirst = o == a ? begins : ends; o.looseLast = o == a ? ends : begins; double here = o.line.Nearest(new V()); o.middle = o.nodes.FindIndex(n => o.line.Nearest(Local(n.Value.Flat)) > here); }
            h.loose = true; m_Loose.Add(h, new[] { begins, ends }); return h;
        }

        /// <summary>Highways that are there and go on past their first or their last place.</summary>
        private readonly Dictionary<Highway, bool[]> m_Loose = new Dictionary<Highway, bool[]>();

        /// <summary>Those of them with both directions on one road, each with that road.</summary>
        private readonly Dictionary<Highway, Track> m_Line = new Dictionary<Highway, Track>();

        /// <summary>Where the middle lines of two highways cross.</summary>
        private V Cross(Mainline one, Mainline two)
        {
            // Not where one carriageway of each crosses: that lies 10 to 20 m to one side, and there no interchange and its mirror image have the same sizes.
            Func<Mainline, Track> middle = m => m.Line(m.mine, kReach).line.Beside("", (left ? 1 : -1) * m.Gap / 2, false); Track a = middle(one), b = middle(two); double best = 1e9; var at = one.centre;
            for (int i = 0; i < a.Count; i++) for (int k = 0; k < b.Count; k++)
            {
                double d = (a.p[i] - b.p[k]).Length; if (d >= best) continue; best = d; V u = V.Along(a.heading[i]), v = V.Along(b.heading[k]); double det = u.Cross(v), s = Math.Abs(det) < 0.2 ? 0 : (b.p[k] - a.p[i]).Cross(v) / det;
                at = Math.Abs(det) < 0.2 || Math.Abs(s) > 20 ? (a.p[i] + b.p[k]) * 0.5 : a.p[i] + u * s;
            }
            if (best > 60) throw new Refusal("place", FormattableString.Invariant($"The two highways do not cross within {kReach:0} m of the segments given: the nearest they come is {best:0} m."));
            return at;
        }

        // ---- legs ----

        private sealed class End { public Id id; public RoadType type, both, pair; /* the two-way road that it is, and what its two directions are where they are roads of their own */ public Halved split; public bool led; public int side; /* way is the direction of the leg that the question bends to it, not that of the place, and side which side of its road that is */ public V tip; /* where the highway ends, also when a road goes over into it before that */ public double way, far; public int away, home; /* its lanes away from the interchange and towards it */ public Stump stump; public Id right, left; public P rightAt, leftAt, rightEnd, leftEnd; public int rightLanes, leftLanes; public RoadType rightType, leftType; public readonly List<Id> edges = new List<Id>(); }

        /// <summary>Whether a direction from the crossing lies along a highway with a heading, one way or the other.</summary>
        private static bool Beside(double way, double heading) => Math.Abs(Math.Cos(way - heading)) > 0.7;

        /// <summary>The lanes that such a road has along a heading.</summary>
        private static int Ahead(End e, double heading) => Math.Cos(e.way - heading) > 0 ? e.away : e.home;

        /// <summary>The direction of the highways that legs run into, or null. along: the first highway's heading, for the second one's.</summary>
        private static double? Heading(List<End> ends, double? along)
        {
            var mine = ends.Where(e => along == null || !Beside(e.way, along.Value)).ToList(); if (mine.Count == 0) return null;
            var v = V.Along(mine[0].way); var over = mine.FirstOrDefault(e => Math.Cos(e.way - mine[0].way) < -0.7); if (over != null) v = v - V.Along(over.way);
            return Math.Atan2(v.z, v.x);
        }

        /// <summary>A leg that the question bends to one of these highways runs into that one, however far to the side it lies. By its direction from the crossing alone it would belong to the road that crosses, from 45 degrees on: so the third leg of a T could not
        /// turn into a highway beside it (R, 31 December 2026: "connecting one of the legs of a t is not possible here"). first, next: the headings of the two roads.</summary>
        private void Lead(Question q, List<End> ends, double? first, double? next)
        {
            foreach (string road in new[] { "A", "B" }) foreach (int way in new[] { 1, -1 })
            {
                double? heading = road == "A" ? first : next; if (heading == null || road == "B" && way > 0 && joins == "end" || !(Led(q, Settings.kBentAhead, road, way > 0) is double ahead) || !(Led(q, Settings.kBentAside, road, way > 0) is double aside) || Led(q, Settings.kLedFrom, road, way > 0) != null) continue;
                // A road that ends goes out where its heading points, though that side is called behind. The arms of a Y lie closer together than their road.
                double straight = heading.Value + (way < 0 && !(road == "B" && joins == "end") ? Math.PI : 0), half = road == "A" && joins == "end" ? (180 - Spread(q)) / 2 * Math.PI / 180 : 0;
                foreach (double h in new[] { straight + half, straight - half }) { V to = V.Along(h) * ahead + V.Right(h) * aside; foreach (var e in ends) if (!e.led && (e.tip - to).Length < kSamePlace) { e.way = h; e.led = true; e.side = way; } }
            }
        }
        /// <summary>The same for the open end of a highway that is there, which counts from a place behind it: see Further.</summary>
        private void Lead(Question q, End e)
        {
            if (e == null || e.led) return; foreach (var h in new[] { site.a, site.b }) if (h != null && m_Loose.TryGetValue(h, out var open)) foreach (int way in new[] { 1, -1 })
            {
                string road = h.middle.name; if (!open[way > 0 ? 1 : 0] || !(Led(q, Settings.kLedFrom, road, way > 0) is double from) || !(Led(q, Settings.kBentAhead, road, way > 0) is double ahead) || !(Led(q, Settings.kBentAside, road, way > 0) is double aside)) continue;
                V at = h.middle.At(way * from, out double goes), was = h.middle.At(0, out double leaves); if (way < 0) { goes += Math.PI; leaves += Math.PI; } if ((at + V.Along(goes) * ahead + V.Right(goes) * aside - e.tip).Length < kSamePlace) { e.way = leaves; e.led = true; e.side = way; return; }
            }
        }
        /// <summary>How far the end of a bent leg may lie from the highway that it runs into, in the question.</summary>
        private const double kSamePlace = 5;

        /// <summary>A highway that a leg is to run into: whichever of its segments was given, the end that is nearest to the crossing counts.</summary>
        private End Open(ICity city, Id id)
        {
            var m = new Mainline(city, id, 0.5, "legs", joins == "road", Mainline.kNearEnd); var e = new End { id = id, type = m.mine.edge.type }; var s = e.stump = new Stump { id = id.ToString() };
            if (m.Both) return Single(city, m, e);
            var outward = new V(); double climb = 0; bool open = true, hasRight = false, hasLeft = false; Id rightmost = default, leftmost = default;
            foreach (var o in m.Ways.Select(w => m.Line(w, kReach)))
            {
                e.edges.AddRange(o.edges); var l = o.line; int n = l.Count - 1; bool starts = (l.p[0] - origin).Length < (l.p[n] - origin).Length; var node = o.nodes[starts ? 0 : o.nodes.Count - 1]; var last = o.edges[starts ? 0 : o.edges.Count - 1];
                int i = starts ? 0 : n, k = starts ? Math.Min(n, 2) : Math.Max(0, n - 2); var d = l.p[k] - l.p[i]; outward += d * (1 / Math.Max(0.1, d.Length)); climb += (l.y[k] - l.y[i]) / Math.Max(0.1, d.Length) / 2;
                open &= city.Node(node.Key).ends.Count == 1; var p = Local(node.Value.Flat);
                // Where a carriageway begins, traffic goes away from the interchange: on the right, or on the left in a city that drives there.
                if (starts != left) { s.right = p; s.rightY = node.Value.y; e.right = node.Key; e.rightAt = node.Value; rightmost = last; e.rightType = city.Segment(last).type; e.rightLanes = e.rightType.lanes; hasRight = true; } else { s.left = p; s.leftY = node.Value.y; e.left = node.Key; e.leftAt = node.Value; leftmost = last; e.leftType = city.Segment(last).type; e.leftLanes = e.leftType.lanes; hasLeft = true; }
            }
            if (!hasRight || !hasLeft || outward.Length < 1.9) throw new Refusal("place", $"legs: the two directions of the highway {id} do not end side by side.");
            s.heading = Math.Atan2(outward.z, outward.x); s.grade = climb; s.at = e.tip = (s.right + s.left) * 0.5; e.far = s.at.Length; e.way = Math.Atan2(s.at.z, s.at.x);
            double apart = (s.right - s.left).Dot(V.Along(s.heading));
            if (Math.Abs(apart) > 25) throw new Refusal("place", FormattableString.Invariant($"legs: of the highway {id}, segment {(apart > 0 ? leftmost : rightmost)} reaches {Math.Abs(apart):0} m nearer to the interchange than {(apart > 0 ? rightmost : leftmost)}, the end of the other direction: make them end side by side."));
            if (!open) throw new Refusal("place", $"legs: the highway {id} does not end towards the interchange, other roads go on from there: give one with an open end.");
            return e;
        }

        /// <summary>The same for a highway with both directions on one road: they end at one node, each beside its middle.</summary>
        private End Single(ICity city, Mainline m, End e)
        {
            var o = m.Line(m.mine, kReach); int n = o.nodes.Count - 1; bool starts = (Local(o.nodes[0].Value.Flat)).Length < (Local(o.nodes[n].Value.Flat)).Length; var node = o.nodes[starts ? 0 : n]; var s = e.stump;
            if (city.Node(node.Key).ends.Count != 1) throw new Refusal("place", $"legs: the highway {e.id} does not end towards the interchange, other roads go on from there: give one with an open end.");
            var l = o.line; int i = starts ? 0 : l.Count - 1, k = starts ? Math.Min(l.Count - 1, 2) : Math.Max(0, l.Count - 3); var v = o.ways[starts ? 0 : n] * (starts ? 1 : -1);
            s.heading = Math.Atan2(v.z, v.x); s.grade = (l.y[k] - l.y[i]) / Math.Max(0.1, (l.p[k] - l.p[i]).Length);
            // What goes away from the interchange is on the right, or on the left in a city that drives there.
            int away = starts ? o.ahead : o.back, back = starts ? o.back : o.ahead; double awayAt = starts ? o.aheadAt : -o.backAt, backAt = starts ? o.backAt : -o.aheadAt; Func<double, P> beside = x => new P(node.Value.Flat + V.Right(s.heading) * x, node.Value.y);
            e.edges.AddRange(o.edges); e.right = e.left = node.Key; e.rightAt = e.leftAt = node.Value; e.rightEnd = beside(left ? backAt : awayAt); e.leftEnd = beside(left ? awayAt : backAt); s.rightLanes = left ? back : away; s.leftLanes = left ? away : back;
            s.right = Local(e.rightEnd.Flat); s.left = Local(e.leftEnd.Flat); s.rightY = s.leftY = node.Value.y; s.at = e.tip = Local(node.Value.Flat); e.far = s.at.Length; e.way = Math.Atan2(s.at.z, s.at.x); e.type = null; e.both = m.mine.edge.type; e.pair = city.Pair(Math.Max(away, back)); e.away = away; e.home = back;
            return e;
        }

        /// <summary>Whether an avenue or a street goes over into a highway there: see Into.</summary>
        private static bool Goes(RoadType r, End e) => !r.highway && !r.Uneven && (e.both != null ? e.both.highway : e.type != null && e.type.highway);

        /// <summary>Whether a highway that is there on one road stays that up to a highway with a road for each direction, and splits only just before it: see Into. It was laid as two roads all through the interchange before, so joining it far out moved everything, and a Turbine
        /// had no room for its ramps any more.</summary>
        private static bool Splits(RoadType r, End e) => r.highway && !r.oneway && !r.Uneven && e.both == null && e.type != null && e.type.highway;

        /// <summary>
        /// A normal two-way road that runs into a highway stays what it is up to there (R, 30 December 2026: "Split just before the highway"). Just before it, its lanes end or begin one by one, and where the highway is two one-way roads
        /// it splits, and a one-way road of the highway's own type goes to each of the two nodes: see Halved. crosses: it is the road that crosses, whose line runs to the node itself.
        /// </summary>
        private void Into(ICity city, End e, RoadType r, bool crosses)
        {
            var s = e.stump; V u = V.Along(s.heading), right = V.Right(s.heading); double aside = r.Beside(false), y = (s.rightY + s.leftY) / 2, grade = s.grade; V at = s.at;
            var steps = Halved.Steps(city, r, e.both != null ? e.both.Most : Math.Max(e.rightLanes, e.leftLanes)); double back = steps.Count * Halved.kStep;
            if (e.both == null || steps.Count > 0)
            {
                if (e.both == null)
                {
                    var last = steps.Count > 0 ? steps[steps.Count - 1] : r; double over = Math.Max(Math.Abs((s.right - s.at).Dot(right) - Halved.Aside(last, e.rightType, site.limits.lane)), Math.Abs((s.at - s.left).Dot(right) - Halved.Aside(last, e.leftType, site.limits.lane)));
                    back += m_Near && r.highway ? Math.Max(Halved.kNear, 2 * over / Halved.kNearAngle) : Math.Max(Halved.kLeast, 2 * over / Halved.kAngle);
                }
                grade = Clamp(grade, -Halved.kSlope, Halved.kSlope); at = s.at - u * back; y -= grade * back;
                if (at.Dot(s.at) <= 0 || at.Length < 20) throw new Refusal("place", FormattableString.Invariant($"legs: the highway {e.id} ends {s.at.Length:0} m from the crossing, and a road needs {back:0} m to go over into it."));
                V place = at + origin; e.split = new Halved { at = new P(new V((float)place.x, (float)place.z), (float)y), way = u, back = back, grade = s.grade, start = grade, type = r, steps = steps, right = e.right, left = e.left, rightAt = e.rightAt, leftAt = e.leftAt, rightType = e.rightType, leftType = e.leftType };
                m_Splits.Add(e.split); e.right = e.left = default; e.rightAt = e.leftAt = e.split.at;
            }
            int lanes = r.Lanes(false); V beside = crosses ? new V() : right * aside; e.stump = new Stump { id = s.id, at = at, right = at + beside, left = at - beside, rightY = y, leftY = y, heading = s.heading, grade = grade, rightLanes = crosses ? 0 : lanes, leftLanes = crosses ? 0 : lanes };
            e.rightEnd = new P(e.stump.right + origin, y); e.leftEnd = new P(e.stump.left + origin, y); if (!e.led) e.way = Math.Atan2(at.z, at.x); e.far = at.Length;
        }

        /// <summary>The setting of one leg of a road (see Settings.kLedFrom), or null. ahead: the one that goes in the direction of that road.</summary>
        private static double? Led(Question q, string setting, string road, bool ahead)
        {
            string name = setting + "@" + road + (ahead ? "_ahead" : "_behind"); foreach (var s in q.settings) if (s.Key == name) return s.Value[0]; return null;
        }

        /// <summary>Bends the legs that the player led away from their road alone. Not one that runs into a road that is there, nor one that is there itself.</summary>
        private void Led(Question q)
        {
            // The ends of streets that a type adds bend by themselves. One that runs into a road which is there is known already.
            foreach (var s in q.settings.Where(s => s.Key.StartsWith(Settings.kBentAhead + "@", StringComparison.Ordinal)))
            {
                string end = s.Key.Substring(s.Key.IndexOf('@') + 1); if (!Sides.Is(end) || site.sides.Any(x => x.end == end)) continue; Func<string, double?> of = name => q.settings.Where(x => x.Key == name + "@" + end).Select(x => (double?)x.Value[0]).FirstOrDefault();
                if (of(Settings.kBentAside) is double aside && of(Settings.kBentWas) is double was) site.sides.Add(new SideEnd { end = end, ahead = s.Value[0], aside = aside, was = was, shape = of(Settings.kBentShape) ?? 0 });
            }
            site.arms = Arms(q);
            foreach (string name in new[] { "A", "B", "road" })
            {
                var h = name == "A" ? site.a : site.b; if (name == "road" ? site.road == null || street != null : h == null || h.stays) continue;
                foreach (int way in new[] { 1, -1 })
                {
                    Bent(q, name, way); double? ahead = Led(q, Settings.kLedAhead, name, way > 0), aside = Led(q, Settings.kLedAside, name, way > 0), from = Led(q, Settings.kLedFrom, name, way > 0), was = Led(q, Settings.kLedWas, name, way > 0); if (ahead == null || aside == null || from == null || was == null) continue;
                    var bent = site.bends.FirstOrDefault(b => b.road == name && b.way == way); var middle = bent?.line ?? (name == "road" ? site.road : h.middle); V at = middle.At(0, out _), to = middle.At(way * 400, out _) - at; if ((name == "road" ? site.roadEnds : h.stumps).Any(s => s.On(way, at, to)) || name == "B" && way > 0 && site.ends) continue;
                    V end = Stumps.Lead(ref middle, way, from.Value, ahead.Value, aside.Value, name == "road"); if (bent != null) { bent.line = middle; site.goals.RemoveAll(g => g.leg == name + way); } else if (name == "road") site.road = middle; else h.middle = middle; site.goals.Add(new Goal { at = end, was = was.Value, road = name });
                }
                if (q.rampsFollow && ((name == "A" ? q.bend : q.secondBend) != 0 || (name == "A" ? q.bendBehind : q.secondBendBehind) is double behind && behind != 0)) Warp.Whole(site, name);
            }
        }

        /// <summary>How many degrees lie between the arms of a Y, or 180 for all else.</summary>
        private double Arms(Question q)
        {
            return joins != "end" || site.a == null || site.a.stays || site.a.stumps.Any(s => !s.bent) ? 180 : Spread(q);
        }
        private static double Spread(Question q)
        {
            foreach (var s in q.settings) if (s.Key == Ends.kArms && s.Value.Length == 1) return Math.Min(180, s.Value[0]);
            return Math.Min(180, Solver.Find((q.type ?? "").TrimStart('='))?.knobs.FirstOrDefault(k => k.name == Ends.kArms)?.usual ?? 180);
        }

        /// <summary>Bends a leg that the player bent with everything beside it, unless it runs into a road that is there: see Runs.</summary>
        private void Bent(Question q, string road, int way)
        {
            double? ahead = Led(q, Settings.kBentAhead, road, way > 0), aside = Led(q, Settings.kBentAside, road, way > 0), was = Led(q, Settings.kBentWas, road, way > 0); if (ahead == null || aside == null || was == null || Joined(road, way) || road == "B" && way > 0 && site.ends) return;
            V? end = Warp.Pull(site, road, way, ahead.Value, aside.Value, Led(q, Settings.kBentShape, road, way > 0) ?? 0); if (end != null) { site.goals.Add(new Goal { at = end.Value, was = was.Value, leg = road + way, road = road }); site.bends[site.bends.Count - 1].was = was.Value; }
        }
        /// <summary>Whether this leg runs into a road that is there.</summary>
        private bool Joined(string road, int way)
        {
            var h = road == "A" ? site.a : site.b; var middle = road == "road" ? site.road : h.middle; V at = middle.At(0, out _), to = middle.At(way * 400, out _) - at; return (road == "road" ? site.roadEnds : h.stumps).Any(s => s.way == 0 && road == "A" && site.arms < 180 ? Warp.SideOf(site, road, s.at) == way : s.On(way, at, to));
        }

        /// <summary>The legs of a road run into others that are there: those that the player bent with everything beside them, all along, and the rest only behind the interchange. Null, or why they can't.</summary>
        private string Runs(Question q, string road, List<Stump> into)
        {
            double keepAhead = Led(q, Settings.kLedFrom, road, true) ?? 0, keepBehind = Led(q, Settings.kLedFrom, road, false) ?? 0; var h = road == "A" ? site.a : site.b; var middle = road == "road" ? site.road : h.middle; V at = middle.At(0, out _);
            if (road == "A") site.arms = Arms(q); foreach (int side in new[] { 1, -1 }) if ((side < 0 || road != "B" || !site.ends) && Led(q, Settings.kBentAhead, road, side > 0) is double ahead && Led(q, Settings.kBentAside, road, side > 0) is double aside) { V there = Warp.Asked(site, road, side, ahead, aside); foreach (var s in into) if ((s.at - there).Length < kSamePlace) s.way = side; } Func<Stump, int> way = s => s.way != 0 ? s.way : Warp.SideOf(site, road, s.at); Func<List<Stump>, string> join = l =>
            {
                if (l.Count == 0) return null; if (road == "road") return Stumps.Join(ref site.road, l, keepAhead, keepBehind); h.keepAhead = keepAhead; h.keepBehind = keepBehind; return Stumps.Join(h, l);
            };
            var all = into.Where(s => Led(q, Settings.kBentAhead, road, way(s) > 0) != null).ToList(); if (all.Count < into.Count) site.arms = 180; if (all.GroupBy(way).Any(g => g.Count() > 1 || into.Count(s => way(s) == g.Key) > 1)) all.Clear();
            string no = join(into.Except(all).ToList()); if (no != null) return no;
            foreach (var s in all) { int on = way(s); if (!Warp.Join(site, road, on, s)) { if (road == "A" && site.arms < 180) return "the arm of the Y would bend too tightly to get there"; if (!((s.at - at).Dot(middle.At(on * 400, out _) - at) > 0)) return $"the leg would bend too tightly to run into {s.id}"; no = join(new List<Stump> { s }); if (no != null) return no; } else if (road != "road") { s.bent = true; h.stumps.Add(s); } } return null;
        }

        /// <summary>The ends of a spiral that run into highways that are there. Which of them the highway itself takes and which its ramps, the solver knows.</summary>
        private void Climbs(Question q, List<End> ends)
        {
            foreach (var leg in q.legs)
            {
                var end = ends.First(e => e.id.Equals(leg.highway.Value)); if (end.far > kMeet) { q.problems.Add(new Refusal("place", FormattableString.Invariant($"legs: the highway {end.id} begins {end.far:0} m away, and {kMeet:0} m is the most."))); continue; }
                if (leg.end != null && site.a.stumps.Any(s => s.leg == leg.end) || meets.Any(m => m.highway.Equals(end.id))) { q.problems.Add(new Refusal("question", $"legs: {leg.end ?? end.id.ToString()} is there twice.")); continue; }
                foreach (var e in end.edges) m_Skip.Add(e); end.stump.leg = leg.end; site.a.stumps.Add(end.stump); if (end.both == null) { end.rightEnd = end.rightAt; end.leftEnd = end.leftAt; }
                meets.Add(new Meet { node = end.right, at = end.rightAt, end = end.rightEnd, leaves = !left, highway = end.id, both = end.both }); meets.Add(new Meet { node = end.left, at = end.leftAt, end = end.leftEnd, leaves = left, highway = end.id, both = end.both });
            }
        }

        /// <summary>Where each leg ends: at the highway that it runs into, or with the gap that was given.</summary>
        private void Legs(Question q, ICity city, List<End> ends)
        {
            if (q.settings.Any(s => s.Key.StartsWith(Settings.kBentAhead + "@A", StringComparison.Ordinal))) site.arms = Arms(q);
            var wide = new Dictionary<Highway, List<double>>(); var into = new Dictionary<Highway, List<Stump>>(); double least = Math.Max(highway.width, second.width);
            foreach (var leg in q.legs.Where(l => l.road != null)) q.Try<object>(() => { RoadEnd(city, leg.road.Value, leg.end); return null; });
            if (site.roadEnds.Count > 0 && street == null) { string no = Runs(q, "road", site.roadEnds.ToList()); if (no != null) q.problems.Add(new Refusal("place", $"legs: {no}.")); }
            foreach (var leg in q.legs.Where(l => l.road == null))
                q.Try<object>(() =>
                {
                    var end = leg.highway == null ? null : ends.First(e => e.id.Equals(leg.highway.Value)); string name = end == null ? FormattableString.Invariant($"towards {leg.heading:0} degrees") : "into " + end.id;
                    // A highway with both directions on one road asks for no gap: its leg keeps its own, and closes it at the end.
                    Lead(q, end); bool one = end != null && end.stump.One; double heading = end?.way ?? (90 - leg.heading) * Math.PI / 180, gap = one ? 0 : end?.stump.Gap ?? leg.gap;
                    if (end != null) foreach (var e in end.edges) m_Skip.Add(e);
                    if (!one && (gap < least - 0.5 || gap > 100)) throw new Refusal(end == null ? "question" : "place", FormattableString.Invariant($"legs: the gap of the leg {name} is {gap:0.#} m; it can be {least:0.#} to 100 m."));
                    // Leg keeps the gap, so it is asked only for highways that are new.
                    var h = site.Leg(heading, gap) ?? throw new Refusal("question", $"legs: no highway of this interchange runs {name}.");
                    if (h.stays && (end == null || !m_Loose.TryGetValue(h, out var open) || !open[V.Along(heading).Dot(V.Along(h.middle.heading[h.middle.Index(0)])) > 0 ? 1 : 0])) throw new Refusal("question", $"legs: the highway that runs {name} is there and keeps its own gap; give legs only for new highways.");
                    if (h.stays && end.far > kMeet) throw new Refusal("place", FormattableString.Invariant($"legs: the highway {end.id} begins {end.far:0} m away, and {kMeet:0} m is the most."));
                    if (!one && !h.stays) { if (!wide.TryGetValue(h, out var l)) wide[h] = l = new List<double>(); l.Add(gap); } if (end == null) return null;
                    if (end.far > kMeet) { stumps.Add(new Far { way = V.Along(end.way), far = end.far, highway = end.id }); return null; }
                    if (one)
                    {
                        // The outer lanes end on the way, so the middle of a carriageway that has them lies farther out.
                        var r = V.Right(end.stump.heading) * (site.limits.lane / 2); end.stump.right += r * (h.lanes - end.stump.rightLanes); end.stump.left -= r * (h.lanes - end.stump.leftLanes); end.stump.at = (end.stump.right + end.stump.left) * 0.5;
                    }
                    else
                    {
                        // With another number of lanes the inner ones run straight on, and the outer ones begin or end at the node.
                        // Where there is room they do so one by one before it: see Narrow.
                        end.rightEnd = end.rightAt; end.leftEnd = end.leftAt; var aside = V.Right(end.stump.heading) * (site.limits.lane / 2); int right = h.lanes - end.rightLanes, less = h.lanes - end.leftLanes; string track = h == site.a ? "A" : "B";
                        if (right != 0) { end.stump.right += aside * right; end.rightEnd = new P(end.rightAt.Flat + aside * right, end.rightAt.y); } if (less != 0) { end.stump.left -= aside * less; end.leftEnd = new P(end.leftAt.Flat - aside * less, end.leftAt.y); }
                        if ((right != 0 || less != 0) && Enumerable.Range(1, 9).All(n => n < Math.Min(h.lanes, Math.Min(end.rightLanes, end.leftLanes)) || n > Math.Max(h.lanes, Math.Max(end.rightLanes, end.leftLanes)) || Highway(track, n)?.lanes == n)) { end.stump.rightInto = end.rightLanes; end.stump.leftInto = end.leftLanes; }
                    }
                    if (!into.TryGetValue(h, out var s)) into[h] = s = new List<Stump>(); if (end.led) end.stump.way = end.side; s.Add(end.stump);
                    meets.Add(new Meet { node = end.right, at = end.rightAt, end = end.rightEnd, leaves = !left, highway = end.id, both = end.both, split = end.split }); meets.Add(new Meet { node = end.left, at = end.leftAt, end = end.leftEnd, leaves = left, highway = end.id, both = end.both, split = end.split }); return null;
                });
            // In the middle something between them, when nobody said what.
            if (q.gap == null) foreach (var w in wide) w.Key.gap = Clamp(w.Value.Average(), Math.Max(Apart(highway), Apart(second)), Math.Max(least, 40));
            foreach (var h in into) if (h.Key.stays) m_Into.AddRange(h.Value.Select(s => new KeyValuePair<Highway, Stump>(h.Key, s))); else { string no = Runs(q, h.Key == site.a ? "A" : "B", h.Value); if (no != null) q.problems.Add(new Refusal("place", $"legs: {no}.")); }
        }

        /// <summary>The open end of a normal road that the crossing road runs into: of the segment that was given, the one that is nearest to the crossing.</summary>
        private void RoadEnd(ICity city, Id id, string side = null)
        {
            Action<Stump> ends = s => { if (side == null) site.roadEnds.Add(s); else site.sides.Add(new SideEnd { end = side, into = s }); }; bool one = side != null && !Sides.Whole(side);
            if (!city.Alive(id)) throw new Refusal("place", $"legs: {id} is not there any more. Look at the area again.");
            var e = city.Segment(id); if (e != null && !Street.Goes(e) && e.type.highway && !e.owned && road != null && !one && !old.Any(o => o.edges.Contains(id)) /* not the highway that it crosses */)
            {
                var to = Open(city, id); if (Goes(road, to))
                {
                    if (to.far > kMeet) throw new Refusal("place", FormattableString.Invariant($"legs: the highway {id} begins {to.far:0} m away, and {kMeet:0} m is the most."));
                    Into(city, to, road, true); ends(to.stump); foreach (var x in to.edges) m_Skip.Add(x); meets.Add(new Meet { node = to.right, at = to.rightAt, end = to.rightAt, highway = id, road = true, both = to.both, split = to.split }); return;
                }
            }
            if (e == null || !(Street.Goes(e) || one && Street.One(e))) throw new Refusal("place", $"legs: {id} is no normal two-way road that the crossing road can run into.");
            var open = new[] { true, false }.Where(x => Mainline.Loose(city, x ? e.start : e.end)).OrderBy(x => Local(e.curve.At(x ? 0 : 1).Flat).Length).ToList(); if (open.Count == 0) throw new Refusal("place", $"legs: the road {id} has no open end.");
            bool start = open[0]; var n = city.Node(start ? e.start : e.end); V at = Local(n.at.Flat), way = e.curve.Along(start ? 0 : 1) * (start ? 1 : -1); double t = Math.Min(1, 10 / Math.Max(1, e.curve.Length)); P further = e.curve.At(start ? t : 1 - t);
            if (at.Length > kMeet) throw new Refusal("place", FormattableString.Invariant($"legs: the road {id} begins {at.Length:0} m away, and {kMeet:0} m is the most."));
            ends(new Stump { id = id.ToString(), at = at, right = at, left = at, rightY = n.at.y, leftY = n.at.y, heading = Math.Atan2(way.z, way.x), grade = (further.y - n.at.y) / Math.Max(0.1, (further.Flat - n.at.Flat).Length) });
            m_Skip.Add(id); foreach (var x in city.Node(start ? e.end : e.start).ends) m_Skip.Add(x); meets.Add(new Meet { node = n.id, at = n.at, end = n.at, highway = id, road = true });
        }

        // ---- the land and what passes through ----

        private void Land(ICity city)
        {
            int m = (int)(kReach / kCell); var y = new double[2 * m + 1, 2 * m + 1]; double by = site.limits.raise; var to = by == 0 ? null : new double[2 * m + 1, 2 * m + 1];
            for (int i = 0; i <= 2 * m; i++) for (int k = 0; k <= 2 * m; k++) { var p = origin + new V((i - m) * kCell, (k - m) * kCell); var w = city.Water(p); y[i, k] = w != null ? w.Value + 3 : city.Ground(p); if (to != null) to[i, k] = y[i, k] + (w != null ? Math.Max(0, by) : by); } // nothing goes down into the water
            Func<double[,], Func<V, double>> read = y2 => v =>
            {
                double x = Clamp(v.x / kCell + m, 0, 2 * m - 1e-6), z = Clamp(v.z / kCell + m, 0, 2 * m - 1e-6); int i = (int)x, k = (int)z; x -= i; z -= k;
                return (y2[i, k] * (1 - x) + y2[i + 1, k] * x) * (1 - z) + (y2[i, k + 1] * (1 - x) + y2[i + 1, k + 1] * x) * z;
            };
            site.land = read(y); if (to != null) site.Raise(read(to));
        }

        private void Through(Question q, ICity city)
        {
            if (q.cutting) { site.limits.cut = RampSolver.Limits.kCut; if (q.keepRoads) Buried(city, new V(q.lookAround, q.lookAround)); }
            if (q.keepRoads)
            {
                // A Spiral passes over no road, and its joined ends reach far out.
                bool spiral = q.joins == Spiral.kJoins; double far = spiral ? Math.Max(q.lookAround, kSpiral) : q.lookAround; var r = new V(far, far);
                foreach (var e in city.Near(origin - r, origin + r).Where(e => e.width > 0 && !m_Skip.Contains(e.id)).OrderBy(e => (e.curve.At(0.5).Flat - origin).Length).Take(spiral ? 1000 : 200))
                {
                    var c = e.curve; if (c.Length < 8) continue;
                    if (c.a.y < city.Ground(c.a.Flat) - 8 && c.d.y < city.Ground(c.d.Flat) - 8) continue; // a tunnel
                    Pass("existing " + e.id, c, 8, e.width, false, spiral);
                }
            }
            if (q.keepRoads) Wires(city, new V(q.lookAround, q.lookAround));
            for (int i = 0; i < q.planned.Count; i++)
            {
                // Shorter than 8 m it is no road, and farther away than the highways are drawn it is in nobody's way.
                var c = q.planned[i].curve; double l = c.Length; if (l < 8 || c.Distance(origin, out _) > 1700) continue;
                Pass("planned " + (i + 1), c, Math.Max(8, (int)Math.Ceiling(l / 25)), q.planned[i].width);
            }
            Halves(q, city);
        }

        private readonly List<Halved> m_Splits = new List<Halved>(); private bool m_Near, m_Tight;
        /// <summary>What lies in the way of the pieces before a highway, or null: see Halved. The same for every plan, because these pieces are.</summary>
        public string blocked;

        /// <summary>
        /// Looks along those pieces for what is there, however far out they lie. The solver doesn't know them. What is in their way it doesn't get to see either: its own roads go on a little past the place where they are cut, and there they
        /// climbed over it, and the reason was then that the road is too short or too high.
        /// </summary>
        private void Halves(Question q, ICity city)
        {
            foreach (var piece in m_Splits.SelectMany(s => s.Pieces(site.limits.lane)))
            {
                var c = new Curved(piece.Key[0], piece.Key[1], piece.Key[2], piece.Key[3]); double half = piece.Value.width / 2; int n = Math.Max(4, (int)Math.Ceiling(c.Length / 4)); var at = Enumerable.Range(0, n + 1).Select(i => c.At(i / (double)n)).ToList(); var margin = new V(30, 30);
                V low = new V(at.Min(p => p.x), at.Min(p => p.z)) - margin, high = new V(at.Max(p => p.x), at.Max(p => p.z)) + margin;
                Action<string, Curved, double, Func<double, bool>> look = (name, o, wide, hits) =>
                {
                    int m = Math.Max(2, (int)Math.Ceiling(o.Length / 4)); for (int k = 0; k <= m; k++) { P x = o.At(k / (double)m); foreach (var p in at) if ((p.Flat - x.Flat).Length < half + wide / 2 && hits(p.y - x.y)) { site.through.RemoveAll(t => t.name == name); blocked = blocked ?? FormattableString.Invariant($"the last piece before the highway runs into {name} at {Local(p.Flat)}"); return; } }
                };
                const double kNear = 1; Func<double, bool> close = off => off > -(site.limits.clear - kNear) && off < Math.Max(site.limits.clear, site.limits.clearFixed) - kNear;
                if (q.keepRoads)
                {
                    foreach (var e in city.Near(low, high)) if (e.width > 0 && !m_Skip.Contains(e.id) && !(e.curve.a.y < city.Ground(e.curve.a.Flat) - 8 && e.curve.d.y < city.Ground(e.curve.d.Flat) - 8)) look("existing " + e.id, e.curve, e.width, close);
                    foreach (var w in city.Wires(low, high))
                    {
                        Func<P, bool> buried = p => p.y < city.Ground(p.Flat) - kBuried; if (w.Length < 8 || buried(w.a) && buried(w.At(0.5)) && buried(w.d)) continue;
                        look("existing 1 power line", w.Raised(kUnderWire), 1, off => off > 0); foreach (var end in new[] { w.a, w.d }) if (!buried(end)) look("existing 1 pylon", new Curved(end, end, end, end), kPylon, off => true);
                    }
                }
                for (int i = 0; i < q.planned.Count; i++) look("planned " + (i + 1), q.planned[i].curve, q.planned[i].width, close);
            }
        }

        /// <summary>The game refuses a road under a power line from about 10 m above the ground on: 155 of 155 places in one session of 29 December 2026, and next to none lower down. Measured with the high-voltage line only. It also refuses one that comes within 7 m of the middle of a pylon.</summary>
        private const double kUnderWire = 9.5, kPylon = 14;
        /// <summary>A line that lies this far below the land is a cable and keeps nothing away. It is of the same type as one on pylons, which the player only laid lower: near one of those every Single point on a highway was red, and the nearest one, with all of it in the air, was built (R, 30 December 2026).</summary>
        private const double kBuried = 3;

        private void Wires(ICity city, V r)
        {
            var poles = new List<V>(); Func<P, bool> buried = p => p.y < city.Ground(p.Flat) - kBuried;
            foreach (var c in city.Wires(origin - r, origin + r).OrderBy(c => (c.At(0.5).Flat - origin).Length).Take(60))
            {
                if (c.Length < 8 || buried(c.a) && buried(c.At(0.5)) && buried(c.d)) continue; Pass("wire " + site.through.Count, c.Raised(kUnderWire), 4, 1);
                foreach (var end in new[] { c.a, c.d })
                {
                    if (buried(end) || poles.Any(o => (o - end.Flat).Length < 5)) continue; poles.Add(end.Flat); V on = c.Along(0.5) * 1.5;
                    Pass("pylon " + site.through.Count, new Curved(new P(end.Flat - on, end.y), new P(end.Flat - on * (1 / 3.0), end.y), new P(end.Flat + on * (1 / 3.0), end.y), new P(end.Flat + on, end.y)), 4, kPylon);
                }
            }
        }

        /// <summary>What lies in the ground, for a street that is to pass through it: cables, pipes and tunnels. The cables and pipes in a street belong to the street.</summary>
        private void Buried(ICity city, V r)
        {
            foreach (var c in city.Buried(origin - r, origin + r).OrderBy(c => (c.At(0.5).Flat - origin).Length).Take(150)) if (c.Length >= 2) Pass("a cable or pipe", c, Math.Max(1, (int)Math.Ceiling(c.Length / 20)), 1, true);
            foreach (var e in city.Near(origin - r, origin + r).Where(e => e.width > 0 && !m_Skip.Contains(e.id) && e.curve.a.y < city.Ground(e.curve.a.Flat) - 8 && e.curve.d.y < city.Ground(e.curve.d.Flat) - 8).Take(60)) if (e.curve.Length >= 8) Pass("a tunnel", e.curve.Raised(kTunnelTop), 8, e.width, true);
        }
        /// <summary>So far a tunnel reaches over its road.</summary>
        private const double kTunnelTop = 7;

        private const double kSpiral = 1300;
        private void Pass(string name, Curved c, int parts, double width, bool buried = false, bool under = false)
        {
            var pts = Enumerable.Range(0, parts + 1).Select(i => c.At(i / (double)parts)).ToList();
            var t = Track.Through(name, Kind.Fixed, pts.Select(p => Local(p.Flat)).ToList(), 5, pts.Select(p => p.y).ToList()); t.width = width; (buried ? site.buried : under ? site.under : site.through).Add(t);
        }
    }
}
