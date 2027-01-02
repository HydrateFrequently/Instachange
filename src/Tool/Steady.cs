using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// What stands still for the player's hand. The arrows that take roads up and down keep their places, whatever the plan does, also while a new one is searched for, so that the same arrow can be clicked
    /// again and again. They only move when they are no longer beside their road, and never while the pointer is at them.
    /// </summary>
    internal sealed class Steady
    {
        // How it feels. Pixels are those of a screen 1080 high.
        /// <summary>So near the pointer is at an arrow or a point, and so far it may go from an arrow before that ends.</summary>
        public const float kNear = 22f, kLeaves = 60f;
        /// <summary>A place that is not further than this from its road, in metres, is still good, and one that a point to drag or another arrow has come closer to than this is not.</summary>
        private const double kBeside = 25, kFree = 10;

        private struct Stand { public P at; public double room; }
        private readonly Dictionary<string, Stand> m_Places = new Dictionary<string, Stand>();

        /// <summary>The place whose arrows the pointer is at, or null. They stand still.</summary>
        public string Held { get; private set; }

        /// <summary>An arrow up and an arrow down of the same road share their place.</summary>
        public static string Key(Drawn.Arrow a) => a.ramp ?? (a.first ? "first" : "second");

        public void Forget() { m_Places.Clear(); Held = null; }

        /// <summary>There are always two for a road: the one that can go no further is grey. now: the order of the roads.</summary>
        private static IEnumerable<Drawn.Arrow> Pairs(List<Drawn.Arrow> arrows, int now)
        {
            foreach (var g in arrows.GroupBy(Key)) { var a = g.First(); foreach (var x in g) yield return x; if (g.Count() < 2) yield return new Drawn.Arrow { first = a.first, up = !a.up, ramp = a.ramp, at = a.at, off = true, height = a.height, to = a.ramp == null ? now : a.up ? a.to - 1 : a.to + 1 }; }
        }

        /// <summary>The arrows of the newest plan, at the places where they were as far as that is right.</summary>
        public List<Drawn.Arrow> Place(List<Drawn.Arrow> arrows, Drawn plan, int layers)
        {
            var points = plan.Points().Select(h => h.at.Flat).ToList(); var spots = Pointed.Spots(plan); var now = new Dictionary<string, P>();
            foreach (var g in arrows.GroupBy(Key).OrderBy(g => g.Key == Held ? 0 : 1))
            {
                var want = g.First().at; if (!m_Places.TryGetValue(g.Key, out var stood)) { now[g.Key] = want; continue; } var was = stood.at; if (g.Key == Held) { now[g.Key] = was; continue; } if (was.Flat.Equals(want.Flat)) { now[g.Key] = want; continue; }
                // Beside its road still, clear of the points and of the other arrows: then only its height changes.
                var road = spots.Where(s => Pointed.Of(g.First(), s.thing)).OrderBy(s => (s.at.Flat - was.Flat).Length).ToList();
                bool good = road.Count > 0 && (road[0].at.Flat - was.Flat).Length < kBeside && points.All(p => (p - was.Flat).Length > kFree) && now.Values.All(p => (p.Flat - was.Flat).Length > kFree); now[g.Key] = good ? new P(was.Flat, Math.Max(road[0].at.y, want.y)) : want;
            }
            // What has no arrow for a moment, because it can go no further, keeps its place for when it has.
            foreach (var x in now)
            {
                double room = now.Where(o => o.Key != x.Key).Select(o => (o.Value.Flat - x.Value.Flat).Length).DefaultIfEmpty(1e9).Min(); m_Places[x.Key] = new Stand { at = x.Value, room = x.Key == Held && m_Places.TryGetValue(x.Key, out var had) ? had.room : room };
            }
            return Pairs(arrows, layers).Select(a => { var s = m_Places[Key(a)]; a.at = s.at; a.room = s.room; return a; }).ToList();
        }

        /// <summary>The arrow nearest to the pointer, or null, and how far it is, in pixels of a screen 1080 high.</summary>
        public void Hold(Drawn.Arrow? nearest, double far) { string key = nearest == null ? null : Key(nearest.Value); Held = far < kNear || key == Held && far < kLeaves ? key : null; }
    }
}
