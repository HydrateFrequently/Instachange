using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// What a player does with the ends and the middle of a road since they bend it, and what has to come of it: ends pulled to the side, the middle point, the button Straight, Shift, big fast pulls to the extremes and back, a bent end
    /// that joins a road, and turning (owner, 28 December 2026: "it's often big mousemovements to the extremes that seem to break things the most"). It only says what to do next and judges what stands there then. The test in the game
    /// does it with the player's tool (Bowing.cs), and tests/stage.sh bows does the very same outside the game. Knows nothing of the game.
    /// </summary>
    internal sealed class Bows
    {
        /// <summary>
        /// One thing to do. fresh: a new one of this type is placed on empty land. aim: only shown at the pointer. place: placed. pull: from a point by way of some places, metres from there, each reached in so many seconds, and let go at the last.
        /// set: as the panel sends it. turn: the right button goes so many pixels to the side. road: a highway begins at a place and leads away. arrow: the one that takes this road end up (1) or down (-1). picture: of what stands there.
        /// </summary>
        public sealed class Act { public string kind, name; public P at; public V[] by; public V from, way; public double seconds, value; public bool alone; }

        /// <summary>What stands there after it. grabbed: the pointer found the point. said: what stood beside the pointer before it let go. wait: seconds from letting go until it was there.</summary>
        public sealed class Now { public Edits.State state; public IReadOnlyList<Drawn.Handle> handles; /* how it is turned, the angle between the roads, and how much the first road bends ahead and behind */ public double rotation, angle, ahead, behind; public bool grabbed; public string said; public double? wait; /* why that shape would not do where the interchange lies now, or null when it would. Only outside the game, which has hills */ public Func<Drawn, string> kept; public Drawn plan => state.plan;
            /// <summary>The settings change with the next pull, so what is needed of them is copied.</summary>
            public Now(Choice c) { rotation = c.rotation; angle = c.angle; ahead = c.BendOf(false, false); behind = c.BendOf(false, true); }
        }

        /// <summary>Another end may move by so many metres when one is pulled, one that is let go may lie so far beside the pointer, and a road that has to stay so far beside where it was.</summary>
        private const double kStays = 16 /* a small Cloverleaf or Turbine grows by one step for a bend */, kBeside = 25, kSame = 3;

        private readonly Func<Now> m_Now;
        private readonly Action<string, bool?, string> m_Say;

        /// <summary>say: what was looked at, whether it is good, null when a person has to look, and more in words.</summary>
        public Bows(Func<Now> now, Action<string, bool?, string> say) { m_Now = now; m_Say = say; }

        /// <summary>All cases, the ones first that break most.</summary>
        public static IEnumerable<KeyValuePair<string, Func<Bows, IEnumerable<Act>>>> All()
        {
            Func<string, string, Func<Bows, IEnumerable<Act>>, KeyValuePair<string, Func<Bows, IEnumerable<Act>>>> one = (type, what, script) => new KeyValuePair<string, Func<Bows, IEnumerable<Act>>>(type + ", " + what, script);
            foreach (string t in new[] { "Turbine", "Stack", "Cloverstack", "Cloverleaf", "Three flyovers and a loop", "Diamond" }) yield return one(t, "flicked to the extremes and back", b => b.Flicks(t));
            yield return one("Stack", "red, flicked and back", b => b.Red("Stack", "max_height", 10));
            foreach (string t in new[] { "Turbine", "Stack", "Cloverleaf", "Diamond", "Trumpet" }) yield return one(t, "road ends pulled to the side", b => b.Side(t));
            foreach (string t in new[] { "Turbine", "Cloverleaf", "Diamond", "Single point (SPUI)" }) yield return one(t, "the middle of a road", b => b.Middle(t));
            foreach (string t in new[] { "Cloverleaf", "Semi-directional T" }) yield return one(t, "Straight", b => b.Straight(t));
            foreach (string t in new[] { "Turbine", "Stack", "Semi-directional T" }) yield return one(t, "road ends right after the last ramp", b => b.Short(t));
            foreach (string t in new[] { "Trumpet", "Diamond" }) yield return one(t, "a pulled end goes into a tunnel", b => b.Under(t));
            foreach (string t in new[] { "Cloverleaf", "Stack", "Diamond" }) yield return one(t, "one curve, and with Shift an S", b => b.Shapes(t));
            foreach (string t in new[] { "Cloverleaf", "Turbine" }) yield return one(t, "one end alone with Shift", b => b.Alone(t));
            foreach (string t in new[] { "Cloverleaf", "Stack" }) yield return one(t, "a bent end joins a road", b => b.Join(t));
            foreach (string t in new[] { "Turbine", "Cloverleaf", "Diamond" }) yield return one(t, "turned before and after it is placed", b => b.Turned(t));
        }

        // ---- small things ----

        private static Act Fresh(string type) => new Act { kind = "fresh", name = type };
        /// <summary>Whether it can be judged at all: one that does not fit from the start, on land that is too steep for it, says nothing here.</summary>
        private bool Begins(Now n) { if (n.plan == null) Is("it can be placed", false, Why(n)); else if (!n.state.good) m_Say("it can be placed", null, "it does not fit there: " + Why(n)); return n.plan != null && n.state.good; }
        private static Act Set(string name, double v) => new Act { kind = "set", name = name, value = v };
        private static Act Picture(string what) => new Act { kind = "picture", name = what };
        private static Act Pull(Drawn.Handle h, V by, double seconds = 0.5, bool alone = false) => new Act { kind = "pull", at = h.at, by = new[] { by }, seconds = seconds, alone = alone };
        private static V Unit(V v) => v * (1 / Math.Max(1e-6, v.Length));
        private static V Aside(V way) => new V(way.z, -way.x);
        private static string N(double v) => v.ToString("0", System.Globalization.CultureInfo.InvariantCulture);

        private void Is(string what, bool ok, string detail = null) => m_Say(what, ok, detail);
        /// <summary>The mod itself stops its search after a second and takes the best that it has, so a little more is for a person to look at.</summary>
        private void InTime(string what, double wait) => m_Say(what + ": it is there within a second", wait <= Edits.kPull ? true : wait <= 1.5 * Edits.kPull ? (bool?)null : false, wait.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " s");
        private string Why(Now n) => n.state.refused ?? (n.plan == null ? "there is no shape" : n.plan.Broken ? string.Join(", ", n.plan.breaks.Take(2)) : "the game does not take it");
        private static Drawn.Handle End(Now n, bool second = false) => n.handles.FirstOrDefault(h => h.knob == Settings.kStub && h.Swings && h.Second == second);
        private static Drawn.Handle Find(Now n, string own) => n.handles.FirstOrDefault(h => h.knob == Settings.kStub && h.own == own);
        private static Drawn.Handle Of(Drawn d, string own) => d.ends.Concat(d.snapped).FirstOrDefault(e => e.own == own);

        /// <summary>It was caught, and what is there now fits and came in time.</summary>
        private bool Fits(string what, Now n)
        {
            if (!n.grabbed) { m_Say(what, null, "the pointer does not find it"); return false; } bool ok = n.state.good && n.state.placed; Is(what + ": it fits", ok, ok ? null : Why(n));
            if (n.wait is double w) InTime(what, w); return ok;
        }

        /// <summary>The end is where it was let go, unless the pointer said that it goes no further.</summary>
        private void At(string what, Now n, string own, V to)
        {
            var e = Of(n.plan, own); double off = e.own == null ? 1e6 : (e.at.Flat - to).Length; if (off <= kBeside || e.own == null || string.IsNullOrEmpty(n.said)) Is(what + ": it is where the pointer let go", off <= kBeside, N(off) + " m off"); else m_Say(what + ": it is where the pointer let go", true, $"{N(off)} m off, and the pointer said {n.said}");
        }

        /// <summary>The other ends stay, nothing turns, and no ramp of a kind differs from the others.</summary>
        private void Rest(string what, Now was, Now n, string own, double stays = kStays)
        {
            var off = was.plan.ends.Where(e => e.own != own).Select(e => { var o = Of(n.plan, e.own); return new { e.own, off = o.own == null ? 1e6 : (o.at.Flat - e.at.Flat).Length }; }).OrderByDescending(x => x.off).FirstOrDefault(); if (off != null) Is(what + ": the other ends stay", off.off <= Math.Max(stays, kBeside + (n.plan.across - was.plan.across) / 2) /* a pull that needs more room makes all of it grow, and then each end goes out by half of that */, $"{off.own} by {N(off.off)} m");
            Is(what + ": no road turns", n.rotation == was.rotation && n.angle == was.angle); string uneven = Edits.Uneven(was.plan, n.plan); Is(what + ": right turns and loops stay alike", uneven == null, uneven);
        }

        /// <summary>The same as before, with nothing for Undo.</summary>
        private void Same(string what, Now was, Now n) { var bad = n.plan == null ? new List<string> { "there is no shape" } : Edits.Back(was.state, n.state); if (n.state.steps != was.state.steps) bad.Add($"{n.state.steps - was.state.steps} steps for Undo"); Is(what, bad.Count == 0, string.Join("; ", bad)); }

        /// <summary>Undo until as many steps are left as before, and all has to be as it was then.</summary>
        private IEnumerable<Act> Back(string what, Now was)
        {
            for (int i = 0; i < 12 && m_Now().state.steps > was.state.steps; i++) yield return Set("undo", 1); Same(what + ": Undo brings all back", was, m_Now());
        }

        /// <summary>Where each ramp reaches furthest out along a road, as metres to the side of it.</summary>
        private static Dictionary<string, V> Far(Drawn d, V u, V at) => d.roads.Where(r => r.track != "A+" && r.track != "A-" && r.track[0] != 'B' && !r.track.StartsWith("road", StringComparison.Ordinal)).GroupBy(r => r.track).ToDictionary(g => g.Key, g => g.SelectMany(r => r.curve).Select(p => p.Flat - at).OrderByDescending(p => p.Dot(u)).First());

        /// <summary>How far the middle of a road's piece lies from the same road now, the most of all that are chosen.</summary>
        private static double Off(Drawn was, Drawn now, Func<string, bool> which, out string most, Func<V, V> to = null)
        {
            double r = 0; most = null; foreach (var road in was.roads.Where(x => which(x.track)))
            {
                V q = new Curved(road.curve[0], road.curve[1], road.curve[2], road.curve[3]).At(0.5).Flat; if (to != null) q = to(q); double off = 1e6; foreach (var x in now.roads.Where(x => x.track == road.track)) off = Math.Min(off, new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]).Distance(q, out _));
                if (off > r) { r = off; most = road.track; }
            }
            return r;
        }

        // ---- the cases ----

        /// <summary>Each kind of point and the middle of a road, far out both ways and back to the start without letting go: nothing may have changed. Then let go at the extreme, which may give anything that stands and comes in time, and Undo.</summary>
        private IEnumerable<Act> Flicks(string type)
        {
            yield return Fresh(type); var was = m_Now(); if (!Begins(was)) yield break; int red = 0, all = 0;
            foreach (var x in was.handles.Where(h => h.own != null || h.knob == Drawn.kBend).GroupBy(h => h.knob).Select(g => g.First()).ToList()) foreach (double far in new[] { 900.0, -1500 })
            {
                var h = m_Now().handles.FirstOrDefault(y => y.knob == x.knob && y.own == x.own && y.bend == x.bend); if (h.knob == null) { m_Say(x.knob, null, "it has no point any more"); break; } string what = $"{x.knob} by {N(far)} m"; bool road = h.knob == Settings.kStub || h.knob == Drawn.kBend;
                V way = Unit(h.at.Flat - was.plan.aim.at), by = (road ? Aside(way) : way) * far; yield return new Act { kind = "pull", at = h.at, by = new[] { by, by * 0.5, new V() }, seconds = 0.15 }; var n = m_Now(); if (!n.grabbed) { m_Say(what, null, "the pointer does not find it"); continue; } Same(what + " and back", was, n);
                h = n.handles.FirstOrDefault(y => y.knob == x.knob && y.own == x.own && y.bend == x.bend); if (h.knob == null) continue; yield return Pull(h, by, 0.2); n = m_Now(); if (!n.grabbed) continue; all++; if (!n.state.good) red++; bool there = n.plan != null && n.state.placed && n.state.rests; Is(what + ", let go there: something stands and it rests", there, there ? n.said : Why(n));
                if (n.wait is double w) InTime(what + ", let go there", w); if (n.plan != null && !n.state.good) Is(what + ", let go there: it still fits", false, Why(n)); foreach (var a in Back(what, was)) yield return a;
            }
            m_Say("big fast pulls", all > 0 ? true : (bool?)null, $"{all}, {red} of them did not fit"); yield return Picture("after all flicks");
        }

        /// <summary>One that does not fit stands there as well after a pull out and back. On 28 December 2026 it was gone from the map then.</summary>
        private IEnumerable<Act> Red(string type, string size, double to)
        {
            yield return Fresh(type); yield return Set("fix:" + size, to); var was = m_Now(); if (was.plan == null || !was.plan.Broken) { m_Say("it is red", null, was.plan == null ? "there is no shape: " + Why(was) : "it fits all the same, so this says nothing"); yield break; }
            foreach (var x in was.handles.Where(h => h.knob == Settings.kOuter || h.knob == Settings.kStub || h.knob == Drawn.kBend).GroupBy(h => h.knob).Select(g => g.First()).ToList())
            {
                V way = Unit(x.at.Flat - was.plan.aim.at), by = (x.knob == Settings.kOuter ? way : Aside(way)) * 900; yield return new Act { kind = "pull", at = x.at, by = new[] { by, by * 0.5, new V() }, seconds = 0.15 }; var n = m_Now(); if (!n.grabbed) { m_Say(x.knob, null, "the pointer does not find it"); continue; }
                Is(x.knob + " and back: it still stands there", n.plan != null && n.state.placed, n.plan == null ? "the map is empty" : null); if (n.plan == null) { yield return Set("elevation", 1); yield return Set("undo", 1); }
            }
        }

        /// <summary>One end of each road to the side, a little and then far: that side bends, its ramps go along, and nothing else moves.</summary>
        private IEnumerable<Act> Side(string type)
        {
            yield return Fresh(type); foreach (bool second in new[] { false, true })
            {
                var was = m_Now(); if (!Begins(was)) yield break; var h = End(was, second); if (h.knob == null) continue; V from = h.at.Flat, at = was.plan.aim.at, u = Unit(from - at), side = Aside(u); string own = h.own; bool reached = true;
                foreach (double by in new[] { 60.0, 200 })
                {
                    string what = $"{own} {N(by)} m to the side"; h = Find(m_Now(), own); V to = from + side * by; if (h.knob == null) { Is(what + ": it has a point", false); reached = false; break; } yield return Pull(h, to - h.at.Flat); var n = m_Now(); if (!Fits(what, n)) { reached = false; break; } At(what, n, own, to); Rest(what, was, n, own); reached = string.IsNullOrEmpty(n.said);
                }
                if (reached && !second)
                {
                    var before = Far(was.plan, u, at); var least = Far(m_Now().plan, u, at).Where(x => before.TryGetValue(x.Key, out V b) && b.Dot(u) > 250 && x.Value.Dot(u) > 250).Select(x => (x.Value - before[x.Key]).Dot(side)).ToList(); if (least.Count > 0) Is("the ramps on that side go along", least.Min() >= 5, $"at least {N(least.Min())} m");
                }
                yield return Picture(own + " to the side"); foreach (var a in Back(own, was)) yield return a;
            }
        }

        /// <summary>The middle point bends the whole of its side, then the slider the whole road, and right turns stay alike.</summary>
        private IEnumerable<Act> Middle(string type)
        {
            yield return Fresh(type); var was = m_Now(); if (!Begins(was)) yield break; var h = was.handles.FirstOrDefault(x => x.knob == Drawn.kBend && !x.Second); if (h.knob == null) { Is("a road has a point in its middle", false); yield break; }
            yield return Pull(h, Aside(Unit(h.at.Flat - was.plan.aim.at)) * 120); var n = m_Now(); if (!Fits("the middle 120 m to the side", n)) yield break; double bend = h.Behind ? n.behind : n.ahead; Is("the road bends", Math.Abs(bend) >= 0.2, bend.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " in 1 / km");
            var off = was.plan.ends.Where(e => e.leg[0] != 'A').Select(e => (Of(n.plan, e.own).at.Flat - e.at.Flat).Length).DefaultIfEmpty(0).Max(); Is("the other road stays", off <= 40 + Math.Max(0, n.plan.across - was.plan.across) / 2, N(off) + " m"); // its ends go out as far as the small start has to grow yield return Picture("the middle pulled");
            foreach (double by in new[] { 1.4, -1.4, 0 })
            {
                yield return Set("bend", by); n = m_Now(); string what = "bend " + by.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); Is(what + ": it fits", n.state.good, n.state.good ? null : Why(n)); if (n.plan == null) break;
                var l = n.plan.ramps.Where(x => x.Key.StartsWith(Settings.kOuter + "@", StringComparison.Ordinal)).Select(x => x.Value).ToList(); if (l.Count > 1) Is(what + ": the right turns are alike", l.Max() - l.Min() <= 2, $"{N(l.Min())} to {N(l.Max())} m out");
            }
            foreach (var a in Back("the middle", was)) yield return a;
        }

        /// <summary>With Straight an end only gets longer or shorter, wherever it is pulled.</summary>
        private IEnumerable<Act> Straight(string type)
        {
            yield return Fresh(type); yield return Set("legs", 0); var was = m_Now(); if (!Begins(was)) yield break; Is("no point to bend a road", was.handles.All(h => h.knob != Drawn.kBend)); V at = was.plan.aim.at;
            foreach (var e in was.plan.ends.ToList())
            {
                var h = Find(m_Now(), e.own); if (h.knob == null) { m_Say(e.own, null, "it has no point"); continue; } V u = Unit(e.at.Flat - at); yield return Pull(h, u * 80 + Aside(u) * 200); var n = m_Now(); if (!Fits(e.own, n)) break;
                double off = n.plan.ends.Select(x => { V v = Unit(Of(was.plan, x.own).at.Flat - at); return Math.Abs((x.at.Flat - at).Dot(Aside(v)) - (Of(was.plan, x.own).at.Flat - at).Dot(Aside(v))); }).Max(); Is(e.own + ": all roads stay in their line", off <= 1, N(off) + " m beside it"); Is(e.own + ": no road turns", n.rotation == was.rotation && n.angle == was.angle);
            }
            yield return Picture("straight"); foreach (var a in Back("Straight", was)) yield return a; yield return Set("legs", 1);
        }

        /// <summary>The arrows at an end that was pulled out take it up to a bridge, and down into a cutting and a tunnel, and the game has to take that (owner, 29 December 2026: "i'd rather have it able to end underground from the start"). Nothing else moves.</summary>
        private IEnumerable<Act> Under(string type)
        {
            yield return Fresh(type); var n = m_Now(); if (!Begins(n)) yield break; var h = End(n, type != "Diamond"); if (h.own == null) h = End(n); if (h.own == null) { Is("there is a road end to pull", false); yield break; }
            yield return Pull(h, Unit(h.at.Flat - n.plan.aim.at) * 500, 0.8); n = m_Now(); if (!Fits("pulled out", n)) yield break; var was = n.plan; string own = h.own; Func<Now, double> high = x => { var e = Of(x.plan, own); return e.at.y - was.aim.ground; };
            foreach (var step in new[] { (up: 1.0, to: "up"), (up: -1.0, to: "down again"), (up: -1.0, to: "into a cutting"), (up: -1.0, to: "into a tunnel") })
            {
                double before = high(n); yield return new Act { kind = "arrow", name = own, value = step.up }; n = m_Now(); if (!Fits(step.to, n)) yield break; double now = high(n); Is(step.to + ": it goes there", (now - before) * step.up > 3, $"from {N(before)} to {N(now)} m");
                double most = n.plan.ends.Where(e => e.own != own).Max(e => (e.at.Flat - Of(was, e.own).at.Flat).Length); Is(step.to + ": nothing else moves", most < 0.6, N(most) + " m");
            }
            Is("it ends in a tunnel", high(n) < -10, N(high(n)) + " m"); yield return Picture("ends in a tunnel"); yield return new Act { kind = "build" };
        }

        /// <summary>A new highway ends where its last ramp joins, also up on a bridge (owner, 29 December 2026), and so it can be built: the game has to take ends that hang in the air, and two directions at different heights.</summary>
        private IEnumerable<Act> Short(string type)
        {
            yield return Fresh(type); var n = m_Now(); if (!Begins(n)) yield break; var all = n.plan.rests as Newtonsoft.Json.Linq.JObject; if (all == null || all.Count == 0) { Is("it says where its roads end", false); yield break; }
            // Of each direction: where it ends, and as far as something needs it.
            string most = null; double past = -1e6; foreach (var e in all.Properties()) { double[] v = e.Value.Select(x => (double)x).ToArray(); double by = Math.Max(v[2] - v[0], v[1] - v[3]); if (by > past) { past = by; most = e.Name; } } Is("each road ends right after its last ramp", past <= 5, $"{most} goes on for {N(past)} m");
            double high = n.plan.ends.Max(e => e.at.y - n.plan.aim.ground); m_Say("the highest end", true, N(high) + " m above the middle's ground"); yield return Picture("short road ends"); yield return new Act { kind = "build" };
        }

        /// <summary>An end pulled to the side bends its side in one curve and points twice as far aside as it lies; with Shift in an S that ends in the direction in which it began (owner, 29 December 2026). The S is built.</summary>
        private IEnumerable<Act> Shapes(string type)
        {
            yield return Fresh(type); var was = m_Now(); if (!Begins(was)) yield break; var first = End(was); if (first.knob == null) { Is("there is an end to pull", false); yield break; } string own = first.own; V at = was.plan.aim.at, u = first.way, side = Aside(u); double far = (first.at.Flat - at).Length; V to = first.at.Flat + side * (far * 0.25);
            foreach (bool shift in new[] { false, true })
            {
                string what = shift ? "with Shift" : "a plain pull"; var h = Find(m_Now(), own); if (h.knob == null) { Is(what + ": it has a point", false); yield break; } yield return Pull(h, to - h.at.Flat, 0.5, shift); var n = m_Now(); if (!Fits(what, n)) yield break; At(what, n, own, to); Rest(what, was, n, own);
                double turned = Turned(n.plan, own, u, side); if (shift) Is("with Shift it is an S", Math.Abs(turned) <= 10 /* on a short leg it is not quite one, or it would be too tight */, N(turned) + " degrees at its end"); else Is("a plain pull is one curve", turned >= 20, N(turned) + " degrees at its end"); yield return Picture(shift ? "an S" : "one curve"); if (!shift) foreach (var a in Back(what, was)) yield return a;
            }
            yield return new Act { kind = "build" };
        }
        /// <summary>By how many degrees a road's end points to that side of the way in which it left the crossing.</summary>
        private static double Turned(Drawn d, string own, V u, V side)
        {
            var e = Of(d, own); if (e.own == null) return double.NaN; var tip = d.roads.Where(r => r.track[0] == e.leg[0] && r.track.Length == 2 || r.track == "road").SelectMany(r => new[] { new[] { r.curve[0], r.curve[1] }, new[] { r.curve[3], r.curve[2] } }).OrderBy(x => (x[0].Flat - e.at.Flat).Length).First();
            V on = tip[0].Flat - tip[1].Flat; return Math.Atan2(on.Dot(side), on.Dot(u)) * 180 / Math.PI;
        }

        /// <summary>An end is pulled out and to the side with Shift: only this end goes there, and a ramp that is pulled after that leaves it bent.</summary>
        private IEnumerable<Act> Alone(string type)
        {
            yield return Fresh(type); var was = m_Now(); if (!Begins(was)) yield break; var h = End(was); if (h.knob == null) { Is("there is an end to pull", false); yield break; } string own = h.own; V u = Unit(h.at.Flat - was.plan.aim.at), by = u * 200 + Aside(u) * 120, to = h.at.Flat + by;
            yield return Pull(h, by, 0.5, true); var n = m_Now(); if (!Fits("with Shift", n)) yield break; At("with Shift", n, own, to); Rest("with Shift", was, n, own); yield return Picture("one end alone");
            var p = n.handles.FirstOrDefault(x => x.own != null && x.knob != Settings.kStub && x.knob != Drawn.kBend); if (p.knob != null) { var then = n; yield return Pull(p, Unit(p.at.Flat - n.plan.aim.at) * 15); n = m_Now(); if (Fits("a ramp pulled after that", n)) { double moved = (Of(n.plan, own).at.Flat - Of(then.plan, own).at.Flat).Length; Is("a ramp pulled after that: the end stays bent", moved <= 40, N(moved) + " m"); } }
            foreach (var a in Back("Shift", was)) yield return a;
        }

        /// <summary>An end is bent to the side, and from there pulled on to a road that ends nearby and leads away at another angle.</summary>
        private IEnumerable<Act> Join(string type)
        {
            yield return Fresh(type); var was = m_Now(); if (!Begins(was)) yield break; var h = End(was); if (h.knob == null) { Is("there is an end to pull", false); yield break; } string own = h.own; V from = h.at.Flat, u = Unit(from - was.plan.aim.at), side = Aside(u), to = from + side * 150 + u * 150;
            double a = 25 * Math.PI / 180; yield return new Act { kind = "road", from = to, way = u * Math.Cos(a) + side * Math.Sin(a) }; yield return Fresh(type); was = m_Now(); h = was.plan == null ? default : Find(was, own); if (h.knob == null) { Is("it can be placed beside a road", false, Why(was)); yield break; } Is("nothing joins by itself", was.plan.snapped.Count == 0);
            yield return Pull(h, from + side * 120 - h.at.Flat); var bent = m_Now(); if (!Fits("the end bent", bent)) yield break; h = Find(bent, own); if (h.knob == null) { Is("the bent end has a point", false); yield break; }
            yield return Pull(h, to - h.at.Flat, 0.8); var n = m_Now(); if (!Fits("pulled to the road", n)) yield break; Is("it is joined", n.plan.snapped.Count == 1, $"{n.plan.snapped.Count} joined ends, the pointer said {n.said ?? "nothing"}"); if (n.plan.snapped.Count == 1) { double off = (n.plan.snapped[0].at.Flat - to).Length; Is("it ends where the road begins", off <= 1, off.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m off"); }
            Rest("pulled to the road", bent, n, own); yield return Picture("joined"); yield return new Act { kind = "build" };
        }

        /// <summary>The right button turns it before it is placed and after, and the slider once it is placed. A bent road turns along in its shape.</summary>
        private IEnumerable<Act> Turned(string type)
        {
            const double kPixels = 160, kDegrees = 0.36; yield return Fresh(type); yield return new Act { kind = "aim", name = type }; var was = m_Now(); if (was.plan == null) { Is("it is shown at the pointer", false, Why(was)); yield break; } double r = was.rotation; Func<double, double, bool> near = (x, y) => { double d = Math.Abs(Choice.Turn(x - y)); return Math.Min(d, 360 - d) < 1.5; };
            yield return new Act { kind = "turn", value = kPixels }; var n = m_Now(); Is("the right button turns it before it is placed", near(n.rotation, r + kPixels * kDegrees), $"{N(r)} to {N(n.rotation)} degrees"); yield return new Act { kind = "place" }; n = m_Now(); if (!n.state.placed || n.plan == null) { Is("it can be placed", false, Why(n)); yield break; } Is("placed it stays turned", near(n.rotation, r + kPixels * kDegrees), N(n.rotation) + " degrees");
            var start = n; var h = End(n); if (h.knob == null) { Is("there is an end to pull", false); yield break; } V at = n.plan.aim.at; yield return Pull(h, Aside(Unit(h.at.Flat - at)) * 150); was = m_Now(); if (!Fits("an end pulled to the side", was)) yield break; r = was.rotation;
            double from = 0; foreach (double by in new[] { 40.0, 130 }) { yield return Set("rotation", r + by); n = m_Now(); if (Around($"the slider by {N(by)} degrees", was, n, by - from)) { was = n; from = by; } }
            yield return new Act { kind = "turn", value = -100 }; n = m_Now(); Is("the right button turns it once it is placed", near(n.rotation, r + 130 - 100 * kDegrees), N(n.rotation) + " degrees"); Around("the right button", was, n, 130 - 100 * kDegrees - from); yield return Picture("turned"); foreach (var a in Back("turned", start)) yield return a;
        }

        /// <summary>All ends and roads lie where the turn takes them. True where the land did not take the shape as it was: from there on the new one counts.</summary>
        private bool Around(string what, Now was, Now n, double by)
        {
            Is(what + ": it fits", n.state.good, n.state.good ? null : Why(n)); if (n.plan == null) return false; V at = was.plan.aim.at; double a = by * Math.PI / 180; Func<V, V> to = p => { V v = p - at; return at + new V(v.x * Math.Cos(a) + v.z * Math.Sin(a), v.z * Math.Cos(a) - v.x * Math.Sin(a)); };
            double ends = was.plan.ends.Max(e => { var o = Of(n.plan, e.own); return o.own == null ? 1e6 : (o.at.Flat - to(e.at.Flat)).Length; }); if (ends > 6 && n.kept?.Invoke(was.plan) is string why) { m_Say(what + ": another size", null, "the one before would not do there: " + why); return true; } Is(what + ": the ends turn along", ends <= 6, N(ends) + " m off"); double off = Off(was.plan, n.plan, t => true, out string most, to); Is(what + ": the roads keep their shape", off <= kStays, off > 0 ? $"{most} by {N(off)} m" : null); return false;
        }
    }
}
