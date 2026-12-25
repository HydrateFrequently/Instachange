using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// A plan of the solver as roads with road types, joined to what is there: one entry of "plans" in an answer. Cutting a plan into roads changes
    /// it, so this is made once for each plan and kept.
    /// </summary>
    internal sealed class Finished
    {
        /// <summary>The highways that are left stand out so far at most beyond what the interchange needs.</summary>
        private const double kArm = 60;

        public JObject json;
        /// <summary>Why the plan does not go with the roads that are there, or null.</summary>
        public string why;
        /// <summary>What has to be there still when the plan is built.</summary>
        public readonly List<Id> needs = new List<Id>();

        private sealed class Joined { public P at; public Id? node; }
        private sealed class Road { public Bit bit; public RoadType type; public P a, b, c, d; }

        public static Finished Of(Place place, Recipe recipe, Plan plan, bool diagnostics)
        {
            var r = new Finished(); r.why = r.Make(place, recipe, plan, diagnostics); return r;
        }

        private string Make(Place place, Recipe recipe, Plan plan, bool diagnostics)
        {
            // Existing highways are replaced from node to node. Which carriageway a track is, its place says: a type may have turned the highway round.
            var own = new Dictionary<string, Old>();
            foreach (var t in plan.tracks.Where(t => t.kind == Kind.Main && t.floor != null))
            {
                var at = t.At(t.first + t.Length / 2, out double h);
                var o = place.old.Where(x => { x.line.At(x.line.Nearest(at), out double g); return Math.Cos(g - h) > 0.5; }).OrderBy(x => (x.line.At(x.line.Nearest(at), out _) - at).Length).FirstOrDefault();
                if (o != null) own[t.name] = o;
            }
            plan.Trim(kArm, (t, s, way) =>
            {
                if (!own.TryGetValue(t.name, out var o)) return s;
                double best = 1e9;
                foreach (var n in o.nodes) { var v = place.Local(n.Value.Flat); double x = (t.Nearest(place.left ? new V(-v.x, v.z) : v) - s) * way; if (x >= 0 && x < best) best = x; }
                return s + way * (best < 1e9 ? best : 0);
            }, (t, s) =>
            {
                if (!own.TryGetValue(t.name, out var o)) return 0;
                var at = t.At(s, out double h); return (o.line.At(o.line.Nearest(at), out _) - at).Dot(V.Right(h));
            });
            string near = Short(place, plan); if (near != null) return near;
            var cut = new Pieces(plan, place.most); var posts = diagnostics ? PostList.Of(cut) : null;
            if (place.left) { cut.Mirror(); if (posts != null) foreach (var p in posts) p.at.x = -p.at.x; }
            var joints = diagnostics ? Looks.Of(plan, cut) : null;

            // Everything into the city, with the precision that the game has.
            Func<P, P> world = p => new P(new V((float)(p.x + place.origin.x), (float)(p.z + place.origin.z)), (float)p.y);
            var nodes = cut.nodes.Select(n => new Joined { at = world(n) }).ToList(); var roads = new List<Road>(); var used = new Dictionary<Old, List<int>>(); int met = 0;
            Action<Road, bool, Id, P> join = (x, start, id, at) =>
            {
                // The road is moved to the node with its handle, so that it keeps its direction there.
                if (start) { x.b = Moved(x.b, x.a, at); x.a = at; } else { x.c = Moved(x.c, x.d, at); x.d = at; }
                var n = nodes[start ? x.bit.from : x.bit.to]; n.at = at; n.node = id;
            };
            foreach (var b in cut.bits)
            {
                bool second = b.track.StartsWith("B", StringComparison.Ordinal); var same = second ? place.second : place.highway;
                var type = b.kind == Kind.Main ? place.Highway(second, b.lanes) ?? same : b.ring ? place.ring : b.kind == Kind.Ramp ? place.Ramp(b.lanes) ?? place.ramp : place.road != null && b.twoWay ? place.road : place.ring;
                if (type == null) return "this city has no one-way road unlocked for the roundabout";
                var x = new Road { bit = b, type = type, a = world(b.a), b = world(b.b), c = world(b.c), d = world(b.d) }; roads.Add(x);
                if (b.kind != Kind.Main) continue;
                foreach (bool start in new[] { true, false })
                {
                    int node = start ? b.from : b.to; if (cut.bits.Count(o => o.from == node || o.to == node) > 1) continue; // only the ends of what is new
                    if (own.TryGetValue(b.track, out var o2))
                    {
                        var place2 = (start ? x.a : x.d).Flat; int i = o2.nodes.FindIndex(n => (n.Value.Flat - place2).Length < 9); if (i < 0) continue;
                        if (!used.TryGetValue(o2, out var at)) used[o2] = at = new List<int>();
                        at.Add(i); join(x, start, o2.nodes[i].Key, o2.nodes[i].Value);
                    }
                    else
                        // Traffic leaves the interchange where a new road ends, and comes in where one begins.
                        foreach (var m in place.meets) if (m.leaves != start && (m.at.Flat - (start ? x.a : x.d).Flat).Length <= 6) { met++; join(x, start, m.node, m.at); break; }
                }
            }
            if (met < place.meets.Count) return "a leg does not end at the highway that it should run into: " + string.Join(", ", place.meets.Select(m => m.highway).Distinct());
            var remove = new List<Id>();
            foreach (var o in own.Values.Distinct())
            {
                if (!used.TryGetValue(o, out var at) || at.Count < 2) return "the highway is not free for long enough on both sides of the middle, or its two directions do not run side by side";
                for (int i = at.Min(); i < at.Max(); i++) remove.Add(o.edges[i]);
            }
            needs.AddRange(remove); needs.AddRange(nodes.Where(n => n.node != null).Select(n => n.node.Value));

            int order = Layers.Of(plan); var size = plan.Size; var count = new Dictionary<string, int>();
            json = new JObject
            {
                ["type"] = recipe.name, ["about"] = recipe.about,
                ["size_m"] = new JArray((int)Math.Round(size.x), (int)Math.Round(size.z)), ["across_m"] = (int)Math.Round(plan.across), ["highest_road_m"] = (int)Math.Round(plan.Top), ["tightest_ramp_m"] = (int)Math.Round(plan.Ramps.Min(t => t.radius)),
                ["steeper"] = plan.limits.rampSlope > place.site.limits.rampSlope + 1e-9, ["weaves"] = recipe.weaves, ["layers"] = order,
                ["settings_used"] = new JObject(plan.used.Select(u => new JProperty(u.Key, u.Value))), ["ramp_settings"] = new JObject(plan.ramps.Select(u => new JProperty(u.Key, Math.Round(u.Value, 1)))),
                ["nodes"] = new JArray(nodes.Select(n => { var o = new JObject { ["at"] = At(n.at) }; if (n.node != null) o["joins"] = n.node.Value.ToString(); return o; })),
                ["roads"] = new JArray(roads.Select(x =>
                {
                    count.TryGetValue(x.bit.track, out int k); count[x.bit.track] = ++k;
                    return new JObject
                    {
                        ["prefab"] = x.type.name, ["from"] = x.bit.from, ["to"] = x.bit.to, ["curve"] = new JArray(At(x.a), At(x.b), At(x.c), At(x.d)), ["flags"] = Flags(place, x.bit, x.type),
                        ["name"] = FormattableString.Invariant($"{x.bit.track}\t{k}/{cut.bits.Count(o => o.track == x.bit.track)}")
                    };
                })),
                ["remove"] = new JArray(remove.Select(e => e.ToString())), ["lights"] = new JArray(cut.lights.Distinct())
            };
            if (!diagnostics) return null;
            json["joints"] = new JArray(joints.Select(j => new JObject { ["ramp"] = j.ramp, ["road"] = j.host, ["leaves"] = j.leaves, ["at"] = At(world(j.at)), ["angle_deg"] = j.angle, ["angle_after_30_m_deg"] = j.later, ["ramp_slope_pct"] = j.rampSlope, ["road_slope_pct"] = j.hostSlope, ["slopes_apart_pct"] = j.slopeOff, ["heights_apart_m"] = j.step, ["ramp_piece_m"] = j.length }));
            json["posts"] = new JArray(posts.Select(p => new JObject { ["road"] = p.track, ["at"] = At(world(p.at)), ["between_nodes"] = p.between, ["room_m"] = p.room }));
            return null;
        }

        private static P Moved(P handle, P from, P to) => new P(handle.Flat + to.Flat - from.Flat, handle.y + to.y - from.y);

        private static JArray At(P p) => new JArray(new JValue((float)p.x), new JValue((float)p.y), new JValue((float)p.z));

        /// <summary>The turns that a road may not make at its ends, as the game marks them: for its end on its right side, for its start on its left, and
        /// the other way round where traffic keeps left.</summary>
        private static JObject Flags(Place place, Bit b, RoadType road)
        {
            var f = place.turns; Func<Turning, uint> side = t => (((t & Turning.Left) != 0 ? f.left : 0) | ((t & Turning.Right) != 0 ? f.right : 0) | ((t & Turning.Straight) != 0 ? f.straight : 0)) & road.sides;
            uint end = side(b.banTo), start = side(b.banFrom);
            return new JObject { ["general"] = 0, ["left"] = place.left ? end : start, ["right"] = place.left ? start : end };
        }

        /// <summary>Why a leg does not end before the highway that it should meet, or null.</summary>
        private static string Short(Place place, Plan plan)
        {
            foreach (var s in place.stumps)
            {
                double far = plan.tracks.Where(t => t.kind == Kind.Main).SelectMany(t => new[] { t.p[0], t.p[t.Count - 1] }).Where(p => p.Length > 1 && p.Dot(s.way) / p.Length > 0.8).Select(p => p.Dot(s.way)).DefaultIfEmpty(0).Max();
                if (far > s.far - 20) return FormattableString.Invariant($"its leg is {far:0} m long, and the highway {s.highway} that it should meet begins {s.far:0} m from the crossing");
            }
            return null;
        }
    }
}
