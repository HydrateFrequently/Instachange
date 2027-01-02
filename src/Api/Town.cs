using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using RampSolver;

// What this folder needs to know of the game, without any of its types: so all of it can be tested outside the game, with a city made of numbers.
// src/Mod/City.cs is the real one. Places are metres in the city, x to the east and z to the north, y is the height.

namespace Instachange
{
    /// <summary>One of the game's entities, as text "index:version". Only valid in the running city.</summary>
    internal struct Id : IEquatable<Id>
    {
        public readonly int index, version;
        public Id(int index, int version) { this.index = index; this.version = version; }
        private const int kMost = 16384 * 8192; // the game looks this number up in a fixed table without a check

        public static bool Read(string s, out Id id)
        {
            var p = (s ?? "").Split(':'); id = default;
            if (p.Length != 2 || !int.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out int i) || !int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out int v) || i >= kMost) return false;
            id = new Id(i, v); return true;
        }

        public bool Equals(Id o) => index == o.index && version == o.version;
        public override bool Equals(object o) => o is Id i && Equals(i);
        public override int GetHashCode() => index * 397 ^ version;
        public override string ToString() => index.ToString(CultureInfo.InvariantCulture) + ":" + version.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>What a road type is like.</summary>
    internal sealed class RoadType
    {
        /// <summary>
        /// Whether a power line hangs on pylons, so that a road has to go under it. By what the game says of its type: the High-voltage Line reaches from 15.5 to 38 m, the Low-voltage Ground Cable from 6 to 7 m though it lies in the ground, and a road
        /// may lie on that one at any depth (R's log, 30 December 2026). The cables and pipes in a street are parts of the street and no lines of their own.
        /// </summary>
        internal static bool Overhead(string name, double below, double above) => above > 3 && below > 10 && name.IndexOf("cable", StringComparison.OrdinalIgnoreCase) < 0;
        public string name;
        public bool road, highway, oneway;
        public int lanes;
        /// <summary>From border to border; how far it reaches over and under its line; its longest bridge piece, 0 for unknown; half the width of its pillars.</summary>
        public double width = 8, above = 5, below = -1, bridge, pillar = 2.5;
        public double cost;
        /// <summary>
        /// One of the game's plain roads, by its name. A player's city can have more: bridges and harbor roads of an expansion, or roads of other mods. They can be the cheapest of their kind, and then a roundabout or a service road was made of them (issue 46, 1 January 2027).
        /// Those are taken only where a question names them, where they are there already, or where nothing plain would do.
        /// </summary>
        public bool Plain => !Bridge && s_Plain.Any(p => name.StartsWith(p, StringComparison.Ordinal));
        private static readonly string[] s_Plain = { "Highway Oneway", "Highway Twoway", "Small Road", "Medium Road", "Large Road", "XL Road", "Alley", "Gravel Road" };
        /// <summary>One of the few that are known by their whole name. The name of a bridge can begin like that of a plain road.</summary>
        public bool Known => oneway && highway && name == $"Highway Oneway - {lanes} lane{(lanes > 1 ? "s" : "")}" || s_Known.Contains(name);
        private static readonly string[] s_Known = { "Small Road", "Small Road Oneway", "Medium Road", "Medium Road Oneway", "Large Road", "Large Road Oneway", "XL Road Divided" };
        /// <summary>How far down the list it comes where the player has named none.</summary>
        public int Rank => Known ? 0 : Plain ? 1 : Bridge ? 3 : 2;
        /// <summary>A road that is a bridge all along.</summary>
        public bool Bridge => name != null && name.IndexOf("bridge", StringComparison.OrdinalIgnoreCase) >= 0;
        /// <summary>A normal two-way road with at least two lanes in each direction.</summary>
        public bool Avenue => road && !highway && !oneway && lanes >= 4;
        /// <summary>For a two-way road: how far from its middle the middle of the lanes of one direction lies. Lanes are 4 m wide on a highway and 3 m on others,
        /// and the game's road with four each way has them 1 m farther out. Read from the game's files on 2026-12-25.</summary>
        public double Aside => highway ? lanes / 2 * 2 : lanes / 2 * 1.5 + (lanes >= 8 ? 1 : 0);
        /// <summary>For a two-way road whose lanes the city knows one by one: those along the road as it is drawn and those against it, and how far from its middle the middle of each group lies. Otherwise 0.</summary>
        public int along, against;
        public double alongAt, againstAt;
        /// <summary>It has more lanes in one direction than in the other, so it matters which way it is laid.</summary>
        public bool Uneven => !oneway && along > 0 && against > 0 && along != against;
        /// <summary>The lanes of one direction, and how far from the middle they lie. turned: the road is laid the other way round.</summary>
        public int Lanes(bool turned) => Uneven ? turned ? against : along : lanes / 2;
        public double Beside(bool turned) => Uneven ? turned ? againstAt : alongAt : Aside;
        /// <summary>The lanes of its wider direction.</summary>
        public int Most => Math.Max(Lanes(false), Lanes(true));
        /// <summary>Takes them from the places of all lanes across the road, each with whether its traffic runs back.</summary>
        public void Split(IEnumerable<KeyValuePair<double, bool>> all)
        {
            var on = all.Where(l => !l.Value).Select(l => l.Key).ToList(); var other = all.Where(l => l.Value).Select(l => l.Key).ToList(); if (oneway || on.Count == 0 || other.Count == 0) return;
            along = on.Count; against = other.Count; alongAt = Math.Abs(on.Average()); againstAt = Math.Abs(other.Average());
        }
        /// <summary>Which of the game's flags for one side of a road it can have.</summary>
        public uint sides;
    }

    /// <summary>A cubic Bézier curve with heights. Lengths and distances are those on the map.</summary>
    internal sealed class Curved
    {
        public readonly P a, b, c, d;
        public Curved(P a, P b, P c, P d) { this.a = a; this.b = b; this.c = c; this.d = d; }

        public P At(double t)
        {
            double u = 1 - t, i = u * u * u, j = 3 * u * u * t, k = 3 * u * t * t, l = t * t * t;
            return new P(a.Flat * i + b.Flat * j + c.Flat * k + d.Flat * l, a.y * i + b.y * j + c.y * k + d.y * l);
        }

        /// <summary>The direction along the curve, with length 1.</summary>
        public V Along(double t)
        {
            double u = 1 - t; var v = (b.Flat - a.Flat) * (u * u) + (c.Flat - b.Flat) * (2 * u * t) + (d.Flat - c.Flat) * (t * t);
            if (v.Length < 0.003) v = d.Flat - a.Flat;
            double l = v.Length; return l < 1e-6 ? new V(0, 1) : v * (1 / l);
        }

        public double Length { get { double r = 0; var was = a.Flat; for (int i = 1; i <= 32; i++) { var q = At(i / 32.0).Flat; r += (q - was).Length; was = q; } return r; } }

        public Curved Raised(double by) => new Curved(new P(a.Flat, a.y + by), new P(b.Flat, b.y + by), new P(c.Flat, c.y + by), new P(d.Flat, d.y + by));

        /// <summary>How far a place is from the curve, and where on it that is.</summary>
        public double Distance(V p, out double t)
        {
            const int n = 32; int best = 0; double near = 1e18;
            for (int i = 0; i <= n; i++) { double d = (At(i / (double)n).Flat - p).Length; if (d < near) { near = d; best = i; } }
            double lo = Math.Max(0, best - 1) / (double)n, hi = Math.Min(n, best + 1) / (double)n;
            for (int i = 0; i < 40; i++) { double x = lo + (hi - lo) / 3, y = hi - (hi - lo) / 3; if ((At(x).Flat - p).Length < (At(y).Flat - p).Length) hi = y; else lo = x; }
            t = (lo + hi) / 2; return (At(t).Flat - p).Length;
        }
    }

    /// <summary>A road or railway between two nodes. The curve runs from start to end, and so does the traffic of a one-way road.</summary>
    internal sealed class Segment
    {
        public Id id, start, end;
        public RoadType type;
        public Curved curve;
        /// <summary>Part of a building. And: a railway or tramway, which may be on a road too.</summary>
        public bool owned, track;
        /// <summary>As it is built, or 0 when that is not known.</summary>
        public double width;
        /// <summary>For a two-way road: the lanes from start to end and those back, and how far to the right of its line the middle of each group lies,
        /// seen from start to end. City gives them as they are built.</summary>
        public int ahead, back;
        public double aheadAt, backAt;
        /// <summary>A highway or an avenue with both directions on one road. A road with one lane each way is a street and no such thing, nor is one with a tramway.</summary>
        public bool Both => (type.highway || type.Avenue && !track) && !type.oneway && ahead > 0 && back > 0;

        /// <summary>Works them out from the places of all lanes across the road, each with whether its traffic runs back. Without any, half of them run each way.</summary>
        public void Lanes(IList<KeyValuePair<double, bool>> lanes, bool left)
        {
            if (!type.road || type.oneway) return;
            var on = lanes.Where(l => !l.Value).ToList(); var other = lanes.Where(l => l.Value).ToList();
            if (on.Count > 0 && other.Count > 0) { ahead = on.Count; back = other.Count; aheadAt = on.Average(l => l.Key); backAt = other.Average(l => l.Key); }
            else { ahead = type.Lanes(false); back = type.Lanes(true); aheadAt = type.Beside(false); backAt = -type.Beside(true); }
            aheadAt = Math.Abs(aheadAt) * (left ? -1 : 1); backAt = Math.Abs(backAt) * (left ? 1 : -1); // each direction keeps to its side
        }
    }

    internal sealed class Node
    {
        public Id id;
        public P at;
        /// <summary>Where a road leaves the map.</summary>
        public bool border;
        /// <summary>One of the game's own roundabouts, which is a single node.</summary>
        public bool roundabout;
        /// <summary>The roads that end here.</summary>
        public readonly List<Id> ends = new List<Id>();
    }

    /// <summary>The game's flags for turns that may not be made.</summary>
    internal struct TurnFlags { public uint left, right, straight; }

    /// <summary>The loaded city. Only to be used inside IGame.Read.</summary>
    internal interface ICity
    {
        /// <summary>Another number after another city was loaded.</summary>
        int Number { get; }
        /// <summary>Traffic keeps left.</summary>
        bool Left { get; }
        bool Alive(Id id);
        /// <summary>The road or railway with this id, or null when it is something else or gone.</summary>
        Segment Segment(Id id);
        Node Node(Id id);
        /// <summary>Roads and railways whose box touches this one.</summary>
        List<Segment> Near(V from, V to);
        /// <summary>Power lines on pylons whose box touches this one, with their course on the ground. A pylon stands at each end of a piece.</summary>
        List<Curved> Wires(V from, V to);
        /// <summary>Cables and pipes in the ground whose box touches this one, without those that are part of a street.</summary>
        List<Curved> Buried(V from, V to);
        double Ground(V p);
        /// <summary>The surface of the water, or null on land.</summary>
        double? Water(V p);
        /// <summary>The road types that can be built now.</summary>
        IReadOnlyList<RoadType> Roads { get; }
        /// <summary>A road type by name, also one that is not unlocked yet, or null.</summary>
        RoadType Named(string name, out bool locked);
        TurnFlags Turns { get; }
    }

    internal interface IGame
    {
        /// <summary>Runs f where the city may be read. The task fails with a Refusal when no city is loaded.</summary>
        Task<T> Read<T>(Func<ICity, T> f);
    }

    /// <summary>Why something cannot be done: a code for programs and a sentence for people.</summary>
    internal sealed class Refusal : Exception
    {
        public readonly string code;
        public Refusal(string code, string text) : base(text) { this.code = code; }
    }

    internal static class RoadTypes
    {
        /// <summary>The road type with this name when it is unlocked, otherwise the cheapest of the game's plain ones like it, then the cheapest of all, or null.</summary>
        public static RoadType One(this ICity city, string name, Func<RoadType, bool> like)
        {
            var known = city.Roads.FirstOrDefault(r => r.name == name); if (known != null && like(known)) return known;
            return city.Cheap().FirstOrDefault(like);
        }

        /// <summary>The known and plain ones first, then other roads, and at last bridges. Of each the cheapest first.</summary>
        public static IEnumerable<RoadType> Cheap(this ICity city) => city.Roads.OrderBy(r => r.Rank).ThenBy(r => r.cost);

        /// <summary>The road type of a question. Fails when there is none or it is locked.</summary>
        public static RoadType Need(this ICity city, string name, string what)
        {
            var r = city.Named(name, out bool locked);
            if (r == null) throw new Refusal("question", $"{what}: there is no road type \"{Question.Cut(name)}\".");
            if (locked) throw new Refusal("locked", $"{what}: \"{r.name}\" is not unlocked yet in this city.");
            return r;
        }

        /// <summary>The one-way highway for each direction of an interchange that parts a two-way highway with so many lanes in one direction. Null when there is none.</summary>
        public static RoadType Pair(this ICity city, int lanes)
        {
            int n = Math.Max(1, lanes); return city.One($"Highway Oneway - {n} lane{(n > 1 ? "s" : "")}", k => k.highway && k.oneway && k.lanes == n) ?? city.Cheap().Where(k => k.highway && k.oneway && k.lanes > 0 && !k.Bridge).OrderBy(k => Math.Abs(k.lanes - n)).FirstOrDefault();
        }

        /// <summary>The one-way highway like this one with so many lanes, or null.</summary>
        public static RoadType Wider(this ICity city, RoadType k, int lanes)
        {
            const double kLane = 4; string name = System.Text.RegularExpressions.Regex.Replace(k.name, @"\d+ lanes?", lanes.ToString(CultureInfo.InvariantCulture) + (lanes > 1 ? " lanes" : " lane")); // from "1 lane" to "2 lanes": without the s no name was the same, and any highway with two lanes was taken, also a bridge (issue 46)
            return city.Roads.Where(o => o.name == name).Concat(city.Cheap().Where(o => o.name.IndexOf("highway", StringComparison.OrdinalIgnoreCase) >= 0))
                .FirstOrDefault(o => o.highway && o.oneway && o.lanes == lanes && (k.Bridge || !o.Bridge) && (o.name == name || Math.Abs(o.width - k.width - (lanes - k.lanes) * kLane) < 1.5));
        }
    }
}
