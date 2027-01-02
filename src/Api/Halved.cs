using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// How a normal two-way road goes over into a highway (R, 30 December 2026). It ends a little before it. From there its lanes end or begin one by one, on a short piece for each number of lanes, and before a highway with a road
    /// for each direction it splits into the two. The interchange sees only the place where this begins.
    /// </summary>
    internal sealed class Halved
    {
        /// <summary>So many metres before the highway it splits at least, and so far each half turns away at most, in radians: the game's own interchanges have 11 to 22 degrees on each side. All of it is no steeper than this.</summary>
        public const double kLeast = 100, kAngle = 0.2, kSlope = 0.04;
        /// <summary>The same for a highway that has too little room to bend before it splits.</summary>
        public const double kNear = 80, kNearAngle = 0.25;
        /// <summary>The metres with each number of lanes.</summary>
        public const double kStep = 40;
        /// <summary>The place where it begins, the way on from there, how far before the highway it lies, and how much a metre climbs at the highway and at that place.</summary>
        public P at; public V way; public double back, grade, start;
        /// <summary>The road itself, and after it the road type of each short piece.</summary>
        public RoadType type; public List<RoadType> steps = new List<RoadType>();
        /// <summary>The two nodes of the highway, to the right and to the left as seen going away from the interchange, and what goes on from there. For a highway on one two-way road both are its node, and there are no types.</summary>
        public Id right, left; public P rightAt, leftAt; public RoadType rightType, leftType;
        public bool Splits => rightType != null;

        /// <summary>How far beside the middle of the road the middle of a one-way road begins, so that its inner lanes run straight on.</summary>
        public static double Aside(RoadType road, RoadType to, double lane) => Math.Max(lane / 2, road.Beside(false) + (to.lanes - road.Lanes(false)) * lane / 2);

        private static P At(V v, double h) => new P(new V((float)v.x, (float)v.z), (float)h);

        /// <summary>The pieces as they lie in the city, each going away from the interchange: first straight ones with fewer or more lanes, then, where it splits, the one-way roads to the right and to the left. Each of those begins beside the
        /// middle of the road, turns away from it in one bend, and comes in along the highway.</summary>
        public List<KeyValuePair<P[], RoadType>> Pieces(double lane)
        {
            var r = new List<KeyValuePair<P[], RoadType>>(); var beside = V.Right(Math.Atan2(way.z, way.x)); var road = type; P a = at;
            for (int i = 0; i < steps.Count; i++)
            {
                // The last one goes to the node of the highway where that is one road.
                bool last = !Splits && i == steps.Count - 1; P d = last ? rightAt : At(a.Flat + way * kStep, a.y + start * kStep); double third = (d.Flat - a.Flat).Length / 3;
                r.Add(new KeyValuePair<P[], RoadType>(new[] { a, At(a.Flat + way * third, a.y + start * third), At(d.Flat - way * third, d.y - (last ? grade : start) * third), d }, road = steps[i])); a = d;
            }
            if (Splits) foreach (int side in new[] { 1, -1 })
            {
                var to = side > 0 ? rightType : leftType; P d = side > 0 ? rightAt : leftAt; V from = a.Flat + beside * (side * Aside(road, to, lane)); double third = (d.Flat - from).Dot(way) / 3; V turn = d.Flat - way * (third * 1.5);
                r.Add(new KeyValuePair<P[], RoadType>(new[] { At(from, a.y), At(from + (turn - from) * (2.0 / 3), a.y + start * third), At(d.Flat - way * third, d.y - grade * third), d }, to));
            }
            return r;
        }

        private static readonly string[] s_Roads = { "Small Road", "Medium Road", "Large Road", "XL Road Divided" };
        /// <summary>The roads between this one and one with so many lanes in each direction, one lane at a time. A number that the city has no road for is left out.</summary>
        public static List<RoadType> Steps(ICity city, RoadType from, int lanes)
        {
            var r = new List<RoadType>(); if (from.highway) return r; /* no street in the middle of a highway */ int now = from.Lanes(false), to = Math.Max(1, Math.Min(s_Roads.Length, lanes)), way = Math.Sign(to - now);
            for (int n = now + way; way != 0 && (to - n) * way >= 0; n += way) { var t = city.Roads.FirstOrDefault(x => x.name == s_Roads[Math.Min(n, s_Roads.Length) - 1]); if (t != null && !t.highway && !t.oneway && t.Lanes(false) == n) r.Add(t); }
            return r;
        }
    }
}
